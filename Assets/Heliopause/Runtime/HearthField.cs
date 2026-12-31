using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using static Heliopause.OceanWorld;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        internal HearthField Hearths { get; private set; }
        void Tend(float dt,bool draw)
        {
            if(HasKeepers(World) && !game.InOrbit && !game.Route.Active && !game.Lost && game.OverGround<630)
                (Hearths??=new HearthField(game)).Tick(dt,draw,flora);
            else if(Hearths!=null)
            {
                Hearths.Dispose();
                Hearths=null;
            }
        }
    }

    // Keepers follow local solar time. A crew shares the clock, the terrain
    // journal and the observers. No second population runs on a joining client.
    internal sealed partial class HearthField : IDisposable
    {
        internal struct Contact
        {
            internal Vector3 Position,Forward;
            internal uint Id,HomeSeed;
            internal KeeperPose Pose;
            internal double East,North;
            internal float Speed;
            internal bool Mending;
            internal string ThatchcurlActivity;
            internal string Name;
            internal string Activity => ThatchcurlActivity??(Mending?"MENDING THATCH":Pose switch {
                KeeperPose.Watch=>"VENT WATCH", KeeperPose.Flee=>"RETURNING TO COVER",
                KeeperPose.Rake=>"RAKING MOSS", KeeperPose.Carry=>"CARRYING MOSS",
                KeeperPose.Plug=>"CLOSING THE HEARTH", KeeperPose.Hop=>"HOPPING",
                KeeperPose.Sit or KeeperPose.Hold=>"SITTING UP", _=>"RESTING"
            });
        }
        // Two homes, each with eight keepers and up to three curls per old ring.
        internal const int ScanCapacity=2*(8+4*3);
        readonly Contact[] contacts=new Contact[ScanCapacity];
        int curlCount;
        internal int ScanCount => Count+curlCount;
        internal int Count { get; private set; }
        internal Contact this[int index]=>contacts[index];

        struct Outing
        {
            internal int member;
            internal Vector3 last,heading;
            internal bool active,loaded;
            internal double time,alarmed,still;
            internal float watched,retreat;
            internal int mode;
        }

        sealed class Home
        {
            internal readonly HearthRange site;
            internal bool placed;
            internal LifeSite aim;
            internal float expires;
            internal readonly HearthShell shell;
            internal readonly (double time,int count)[] census=new (double,int)[4];
            internal readonly Outing[] outings=new Outing[8];
            internal readonly (Vector3 p,double until)[] drops=new (Vector3,double)[8];
            internal readonly Mesh[] coats=new Mesh[3];
            internal Mesh paths,support,ruins,young;
            internal MeshCollider bud;
            internal MeshCollider collider;
            internal MaterialPropertyBlock props;
            Light[] lamps;
            internal Vector3 root;
            internal Quaternion inverse;
            internal float distance,snow,heat=1,hour,temperature,glow;
            internal double lastSample=double.NegativeInfinity;
            internal readonly HearthWound wound=new();
            internal readonly Vector3[] vents=new Vector3[3];

            internal Home(HearthRange range)
            {
                site=range;
                for(int i=0;i<census.Length;i++) census[i].time=double.NaN;
                shell=new HearthShell(range);
                for(int i=0;i<3;i++) vents[i]=shell.Vent(i);
            }

            // One weak spill per throat, shared by all of the shelves. A
            // passing boot or a keeper can pick up their colour in the dark.
            internal void LightVents(float energy)
            {
                if(energy<=0)
                {
                    if(lamps!=null)
                        foreach(var lamp in lamps) if(lamp && lamp.enabled) lamp.enabled=false;
                    return;
                }
                lamps??=new Light[vents.Length];
                for(int k=0;k<lamps.Length;k++)
                {
                    if(!lamps[k])
                    {
                        var light=new GameObject("Nightlamp glow") { hideFlags=HideFlags.HideAndDontSave }.AddComponent<Light>();
                        light.type=LightType.Point;
                        light.range=.46f;
                        light.color=new Color(.20f,1,.77f);
                        light.shadows=LightShadows.None;
                        light.transform.SetParent(collider.transform,false);
                        light.transform.localPosition=vents[k]-Vector3.up*.10f;
                        lamps[k]=light;
                    }
                    if(!lamps[k].enabled) lamps[k].enabled=true;
                    lamps[k].intensity=.024f*energy;
                }
            }

            internal void Drop()
            {
                LightVents(0);
                if(bud) bud.enabled=false;
                if(collider)
                {
                    collider.enabled=false;
                    Object.Destroy(collider.gameObject);
                }
                foreach(var mesh in coats) if(mesh) Object.Destroy(mesh);
                if(paths) Object.Destroy(paths);
                if(ruins) Object.Destroy(ruins);
                if(support) Object.Destroy(support);
                if(young) Object.Destroy(young);
            }

            // A cut already travels in the terrain journal, complete with its
            // timestamp. Reconstruct the damaged site on crew join or resume.
            internal void Check(double now)
            {
                float before=heat;
                bool changed=wound.Read(site,shell,GroundLog.Order);
                heat=wound.Heat(now);
                if(!changed && (heat>0)==(before>0)) return;
                if(ruins) { Object.Destroy(ruins); ruins=null; }
                if(paths) { Object.Destroy(paths); paths=null; }
                if(bud && !site.Relic(4,out _))
                {
                    bud.enabled=false;
                    Object.Destroy(bud);
                    Object.Destroy(young);
                    bud=null;
                    young=null;
                }
            }
        }

        readonly Expedition game;
        readonly Home[] homes=new Home[2];
        readonly HashSet<long> paths=new();
        internal int Active { get; private set; }
        internal HearthRange Site(int index) => homes[index].site;
        uint seed;
        double east,north,seenX=double.NaN,seenZ;
        float height;
        KeeperArt art;
        Material thatch;
        HearthSteam breath;
        readonly HearthSound sound=new();
        internal HearthField(Expedition game) => this.game=game;

        // A quarter-metre footprint keeps the moss off frequently used paths.
        static long Square(double x,double z) => (long)Math.Floor(x*4)<<32 | (uint)(int)Math.Floor(z*4);
        internal bool Worn(double x,double z) => paths.Count!=0 && paths.Contains(Square(x,z));

        void Trace()
        {
            paths.Clear();
            for(int j=0;j<Active;j++)
            {
                var s=homes[j].site;
                for(int i=0;i<8;i++)
                {
                    float length=s.Length(i);
                    for(float m=0;m<length;m+=.11f)
                    {
                        var p=s.Trail(i,m);
                        paths.Add(Square(s.East+p.x,s.North+p.z));
                    }
                }
            }
        }

        internal int PlacedCount
        {
            get
            {
                int n=0;
                for(int i=0;i<Active;i++) if(homes[i].placed) n++;
                return n;
            }
        }

        internal bool Placement(int index,out LifeSite aim)
        {
            aim=homes[index].aim;
            return homes[index].placed;
        }

        // Reserve one of the two normal survey slots. A distant wild home
        // returns on the next survey when the placement leaves the field.
        internal bool Settle(HearthRange site,in LifeSite aim,bool guest=false)
        {
            // The two visible slots need not include every nearby wild site.
            if(!guest)
            {
                int cx=(int)Math.Floor(site.East/HearthRange.Step),cz=(int)Math.Floor(site.North/HearthRange.Step);
                for(int i=cx-1;i<=cx+1;i++) for(int j=cz-1;j<=cz+1;j++)
                {
                    var wild=HearthRange.FamilyAt(i,j);
                    if(wild==null || LandingSite.Clear(wild.East,wild.North,wild.Radius+.6f)) continue;
                    double dx=wild.East-site.East,dz=wild.North-site.North;
                    if(dx*dx+dz*dz<200*200 || wild.Seed==site.Seed) return false;
                }
            }
            int far=-1;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(h.placed && h.site.Seed==site.Seed) return false;
                double dx=h.site.East-site.East,dz=h.site.North-site.North;
                if(!guest && h.placed && dx*dx+dz*dz<200*200) return false;
                if(!h.placed && (far<0 || h.distance>homes[far].distance)) far=i;
            }
            if(Active==homes.Length)
            {
                if(far<0) return false;
                homes[far].Drop();
                homes[far]=homes[--Active];
            }
            homes[Active++]=new Home(site){placed=true,aim=aim,expires=guest?Time.unscaledTime+2:float.PositiveInfinity};
            Trace();
            return true;
        }

        internal bool RemoveHome(uint key)
        {
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(!h.placed || h.site.Seed!=key) continue;
                h.Drop();
                homes[i]=homes[--Active];
                homes[Active]=null;
                seenX=double.NaN;
                Trace();
                return true;
            }
            return false;
        }

        internal void FollowHomes(Span<uint> keys,ReadOnlySpan<LifeSite> aims)
        {
            for(int i=Active-1;i>=0;i--)
            {
                var h=homes[i];
                if(!h.placed) continue;
                int index=keys.IndexOf(h.site.Seed);
                if(index<0) RemoveHome(h.site.Seed);
                else
                {
                    h.expires=Time.unscaledTime+2;
                    keys[index]=0;
                }
            }
            for(int i=0;i<keys.Length;i++)
            {
                if(keys[i]==0) continue;
                var site=HearthRange.Planted(aims[i],keys[i]);
                if(site!=null) Settle(site,aims[i],true);
            }
        }

        internal uint AimedHome(Ray ray,float limit)
        {
            uint key=0;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(!h.placed) continue;
                var s=h.site;
                void Hit(Vector3 center,Vector3 size)
                {
                    if(!new Bounds(center,size).IntersectRay(ray,out float d) || d>limit) return;
                    key=s.Seed;
                    limit=d;
                }
                Hit(h.root+h.inverse*Vector3.up*(s.Rise*.5f),new Vector3(2*s.Radius,s.Rise+.3f,2*s.Radius));
                for(int slot=0;slot<5;slot++)
                    if(s.Relic(slot,out var p))
                        Hit(h.root+h.inverse*p,slot==4?new Vector3(4,2,4):new Vector3(13,.5f,13));
                for(int j=0;j<ScanCount;j++)
                    if(contacts[j].HomeSeed==s.Seed)
                        Hit(contacts[j].Position,Vector3.one*(contacts[j].ThatchcurlActivity==null ? .45f : .2f));
            }
            return key;
        }

        void Survey(double x,double z)
        {
            uint nextSeed=Seed(2);
            if(seed!=nextSeed)
            {
                Clear();
                seed=nextSeed;
            }
            for(int i=Active-1;i>=0;i--)
                if(homes[i].placed && Time.unscaledTime>homes[i].expires) RemoveHome(homes[i].site.Seed);
            if(Math.Abs(x-seenX)<55 && Math.Abs(z-seenZ)<55) return;
            (seenX,seenZ)=(x,z);
            int cx=(int)Math.Floor(x/HearthRange.Step),cz=(int)Math.Floor(z/HearthRange.Step);
            HearthRange first=null,second=null;
            double a=610*610,b=a;
            for(int i=cx-1;i<=cx+1;i++) for(int j=cz-1;j<=cz+1;j++)
            {
                var s=HearthRange.FamilyAt(i,j);
                if(s==null || LandingSite.Clear(s.East,s.North,s.Radius+.6f)) continue;
                double dx=s.East-x,dz=s.North-z,d=dx*dx+dz*dz;
                if(d<a) { second=first; b=a; first=s; a=d; }
                else if(d<b) { second=s; b=d; }
            }
            bool changed=false;
            for(int i=Active-1;i>=0;i--)
            {
                var s=homes[i].site;
                if(homes[i].placed)
                {
                    double dx=s.East-x,dz=s.North-z;
                    if(dx*dx+dz*dz<610*610 || float.IsFinite(homes[i].expires)) continue;
                }
                else if(s==first || s==second && PlacedCount==0) continue;
                homes[i].Drop();
                homes[i]=homes[--Active];
                homes[Active]=null;
                changed=true;
            }
            void Add(HearthRange site)
            {
                if(site==null || Active>=homes.Length) return;
                for(int i=0;i<Active;i++) if(homes[i].site==site) return;
                homes[Active++]=new Home(site);
                changed=true;
            }
            Add(first);
            Add(second);
            if(changed) Trace();
        }

        void Clear()
        {
            for(int i=0;i<Active;i++) { homes[i].Drop(); homes[i]=null; }
            Active=Count=curlCount=0;
            glints?.Dispose();
            glints=null;
            seenX=double.NaN;
            paths.Clear();
        }

        public void Dispose()
        {
            Clear();
            art?.Dispose();
            breath?.Dispose();
            sound.Dispose();
            if(thatch) Object.Destroy(thatch);
        }

        internal void Tick(float dt,bool draw,FloraField moss=null)
        {
            Count=curlCount=0;
            east=game.Latitude*Radius;
            north=game.SurfaceAngle*Radius;
            height=game.Local.Position.y;
            var observer=game.weather.GroundObserver;
            Survey(east+observer.x,north+observer.y);
            double now=game.EcologyTime;
            float earshot=36;
            Vector3 source=default;
            float soundFlow=0;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                var s=h.site;
                h.inverse=Quaternion.Inverse(game.Rotation);
                h.root=h.inverse*new Vector3((float)(s.East-east),s.Height-height,(float)(s.North-north));
                h.distance=(game.eyes.transform.position-h.root).magnitude;
                h.Check(now);
                if(h.distance>690)
                {
                    h.LightVents(0);
                    if(h.collider) h.collider.enabled=false;
                    if(h.bud) h.bud.enabled=false;
                    continue;
                }
                h.hour=s.Hour(now);
                h.temperature=WorldClimate.Celsius(2,s.East/Radius,s.North/Radius,s.Height,s.Height,now);
                h.glow=h.heat*SmoothStep(0,1,(h.hour-161)/6)*SmoothStep(0,1,(308-h.hour)/3);
                h.snow=Clamp01(game.weather.Snow?.On(s.East,s.North,s.Height,Vector3.up).depth??0);
                if(h.heat>0 && h.distance<75)
                {
                    if(!h.collider)
                    {
                        var go=new GameObject("Keeper hearth") {hideFlags=HideFlags.HideAndDontSave};
                        h.collider=go.AddComponent<MeshCollider>();
                        h.collider.sharedMesh=h.support=h.shell.Support();
                        if(s.Relic(4,out _))
                        {
                            h.bud=go.AddComponent<MeshCollider>();
                            h.bud.sharedMesh=h.young=HearthRelics.Ruins(s,footing:true);
                        }
                    }
                    h.collider.transform.SetPositionAndRotation(h.root,h.inverse);
                    h.collider.enabled=true;
                }
                else if(h.collider) h.collider.enabled=false;
                if(h.bud) h.bud.enabled=h.collider.enabled;

                h.LightVents(draw && h.distance<9?h.glow*h.heat*(1-SmoothStep(0,1,InverseLerp(6,9,h.distance))):0);
                if(draw) DrawHome(h,now);
                if(h.heat<=0) continue;
                if(h.distance<10)
                    for(int k=0;k<3;k++)
                    {
                        var vent=h.root+h.inverse*h.vents[k];
                        float range=(vent-game.eyes.transform.position).sqrMagnitude;
                        if(range>=earshot) continue;
                        earshot=range;
                        source=vent;
                        soundFlow=h.heat*s.Breath(k,now);
                    }
                if(h.distance<205) Family(i,h,now,dt,draw);
            }
            if(draw) DrawGlints(now,moss);
            if(soundFlow>0) sound.Hiss(game,source,soundFlow,dt);
            else sound.Quiet();
        }

        Material Thatch => thatch ? thatch : thatch=new Material(Resources.Load<Shader>("Hearth")) {hideFlags=HideFlags.HideAndDontSave};

        void DrawHome(Home h,double now)
        {
            int level=h.distance<65?0:h.distance<215?1:2;
            var p=h.props??=new MaterialPropertyBlock();
            var s=h.site;
            var a=Vector4.zero;
            var b=Vector4.zero;
            for(int j=0;j<4;j++) { a[j]=s.Plug(j,h.hour); b[j]=s.Plug(j+4,h.hour); }
            p.SetVector("_GateA",a);
            p.SetVector("_GateB",b);
            p.SetVector("_ThroatA",h.vents[0]);
            p.SetVector("_ThroatB",h.vents[1]);
            p.SetVector("_ThroatC",h.vents[2]);
            p.SetVector("_HearthState",new Vector4(h.snow,h.glow,h.heat,level==2?0:1));
            var cut=h.wound.At;
            p.SetVector("_Wound",new Vector4(cut.x,cut.y,cut.z,h.wound.Hole(now)));
            var pose=Matrix4x4.TRS(h.root,h.inverse,Vector3.one);
            var render=new RenderParams(Thatch) { layer=FloraField.Scenery, matProps=p, receiveShadows=true,
                shadowCastingMode=level==0?ShadowCastingMode.On:ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off };
            if(h.heat<=0)
            {
                if(level<2)
                {
                    h.ruins??=HearthRelics.Ruins(s,true);
                    if(h.ruins.vertexCount>0) Graphics.RenderMesh(render,h.ruins,0,pose);
                }
                return;
            }
            Graphics.RenderMesh(render,h.coats[level]??=h.shell.Body(level),0,pose);
            if(level==0)
            {
                render.shadowCastingMode=ShadowCastingMode.Off;
                Graphics.RenderMesh(render,h.paths??=h.shell.Tracks(),0,pose);
            }
            if(level<2)
            {
                render.shadowCastingMode=ShadowCastingMode.Off;
                h.ruins??=HearthRelics.Ruins(s);
                if(h.ruins.vertexCount>0) Graphics.RenderMesh(render,h.ruins,0,pose);
                breath??=new HearthSteam();
                float burst=h.wound.Burst(now);
                if(burst>0) breath.Draw(h.root+h.inverse*cut,h.inverse,burst,0,3,now);
                for(int i=0;i<3;i++)
                {
                    float flow=h.heat*s.Breath(i,now);
                    breath.Draw(h.root+h.inverse*h.vents[i],h.inverse,flow,h.glow,i,now);
                }
            }
        }

        float Nearest(Home h,Vector3 p)
        {
            var to=h.root+h.inverse*p;
            float d=game.Outside?(game.transform.position-to).sqrMagnitude:float.PositiveInfinity;
            if(game.Output>.01f || game.Local.Velocity.sqrMagnitude>1) d=Min(d,to.sqrMagnitude*.25f);
            var crew=game.Crew;
            if(crew!=null && crew.Active)
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || !pilot.Heard || pilot.Frame.Lost) continue;
                var captain=crew.Pilot(pilot.Aboard);
                if(captain==null) continue;
                ref var f=ref captain.Frame;
                if(f.World!=2 || f.Orbit || f.InTransfer || f.Lost) continue;
                var delta=new Vector3((float)(f.Latitude*Radius-h.site.East),(float)f.Altitude-h.site.Height,
                    (float)CrewMortality.LongitudeDelta(f.World,f.Longitude*Radius-h.site.North))-p;
                if(pilot.Frame.Outside) d=Min(d,(delta+f.Rotation*pilot.Frame.Feet).sqrMagnitude);
                if(f.Output>.01f || f.Velocity.sqrMagnitude>1) d=Min(d,delta.sqrMagnitude*.25f);
            }
            return Sqrt(d);
        }

        // A fright changes the trip, never the home's timetable. Wait in
        // refusal at the mouth rather than walking back through a visitor.
        bool Warn(Home h,int k,double now,ref Outing trip,ref float at,ref KeeperPose pose,ref float amount)
        {
            float d=Nearest(h,h.site.Trail(k,trip.mode==0?at:trip.watched));
            if(trip.mode==0 && d<25)
            {
                sound.Alarm(game,h.root+h.inverse*h.site.Trail(k,at),h.site.Seed+(uint)k);
                trip.loaded=pose is KeeperPose.Carry or KeeperPose.Hold;
                trip.mode=1;
                trip.still=now;
                trip.watched=at;
            }
            if(trip.mode==1)
            {
                if(d<10 && now-trip.still<600)
                {
                    if(trip.loaded) h.drops[k]=(h.site.Trail(k,trip.watched-.16f),now+175);
                    trip.mode=2;
                    trip.alarmed=now;
                    trip.retreat=trip.watched;
                }
                else if(d>27 || now-trip.still>=600)
                {
                    var eye=h.root+h.inverse*(h.site.Trail(k,trip.watched)+Vector3.up*.18f);
                    if(Lit(game.Trike?.Frame.Beam,eye) || Lit(game.Drover?.Frame.Beam,eye))
                    {
                        at=trip.watched;
                        pose=trip.loaded?KeeperPose.Carry:KeeperPose.Sit;
                        amount=0;
                    }
                    else trip.mode=3;
                }
                else
                {
                    at=trip.watched;
                    pose=trip.loaded?KeeperPose.Carry:KeeperPose.Sit;
                    amount=0;
                }
            }
            if(trip.mode==2)
            {
                float elapsed=Max(0,(float)(now-trip.alarmed));
                trip.watched=at=Max(-.86f,trip.retreat-2*elapsed);
                pose=KeeperPose.Flee;
                amount=Repeat(elapsed/.56f,1);
                if(elapsed>148)
                {
                    at=trip.watched=Min(.12f,-.86f+.36f*(elapsed-148));
                    pose=KeeperPose.Sit;
                    if(d>=25 || now-trip.still>600) trip.mode=3;
                }
            }
            if(trip.mode==3)
            {
                float step=(float)(now-trip.time)*.72f;
                if(Abs(at-trip.watched)>step)
                {
                    at=trip.watched=MoveTowards(trip.watched,at,step);
                    pose=KeeperPose.Hop;
                    amount=Repeat((float)(now%60)/.57f,1);
                }
                else if(d>27) trip.mode=0;
            }
            return at>-.47f;
        }

        static bool Lit(Light beam,Vector3 point)
        {
            if(!beam || !beam.isActiveAndEnabled) return false;
            Vector3 v=point-beam.transform.position;
            return v.sqrMagnitude<beam.range*beam.range && Vector3.Angle(beam.transform.forward,v)<beam.spotAngle*.5f &&
                !Physics.Linecast(beam.transform.position,point,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        static bool Blocked(HearthRange site,Vector3 p)
        {
            double x=site.East+p.x,z=site.North+p.z;
            return OverlapsRock(x,z,.19f) || GroundLedger.Open(x,z) &&
                Abs(GroundLedger.Top(x,z,site.Height+p.y)-(site.Height+p.y))>.14f;
        }

        static Vector3 Approach(HearthRange site,int k,float metres)
        {
            var p=site.Trail(k,metres);
            var axis=site.Trail(k,metres+.5f)-site.Trail(k,metres-.5f);
            var side=Vector3.Cross(Vector3.up,axis).normalized;
            for(int i=1;i<=16 && Blocked(site,p);i++)
            {
                p=site.Trail(k,metres)+side*((i%2==0?-1:1)*.32f*((i+1)/2));
                p.y=site.Ground(p.x,p.z);
            }
            return p;
        }

        void Family(int index,Home h,double now,float dt,bool draw)
        {
            var s=h.site;
            int watch=-1;
            if(h.hour>=154 || h.hour<=2)
            {
                for(int i=0;i<3;i++)
                    if(watch<0 || s.Breath(i,now)>s.Breath(watch,now)) watch=i;
                if(s.Breath(watch,now)<=.1f) watch=-1;
            }
            // When a cutter opens the roof an off-shift member works the
            // breach. Reserve an unused slot. Sealed mouths remain sealed.
            int repair=-1,mender=0;
            if(h.wound.Mending(now) && h.hour>14 && h.hour<148 && Nearest(h,h.wound.At)>10)
            {
                int occupied=0;
                for(int k=0;k<8;k++)
                {
                    if(s.Keeper(k,now,h.hour,h.temperature,out _,out _,out _,out int id)) occupied|=1<<id;
                    else if(repair<0) repair=k;
                }
                while((occupied&(1<<mender))!=0) mender++;
            }
            for(int k=0;k<8;k++)
            {
                ref var trip=ref h.outings[k];
                var drop=h.drops[k];
                if(draw && drop.until>now && drop.until-now<=175 && !Blocked(s,drop.p))
                {
                    var ground=h.root+h.inverse*drop.p;
                    float distance=(game.eyes.transform.position-ground).magnitude;
                    if(distance<28) (art??=new KeeperArt()).Drop(ground,h.inverse,distance,
                        Clamp01((float)(drop.until-now)/5));
                }
                float at=0,amount=0;
                int member;
                KeeperPose pose;
                int slot=index*8+k;
                Vector3 p,heading;
                bool onWatch=k==watch;
                bool mending=k==repair;
                if(onWatch || mending) trip=default;
                if(mending)
                {
                    member=mender;
                    pose=KeeperPose.Plug;
                    amount=(float)(now%2.3/2.3);
                    heading=Vector3.ProjectOnPlane(h.wound.At,Vector3.up).normalized;
                    if(heading.sqrMagnitude<.5f) heading=Vector3.forward;
                    p=h.wound.At-.30f*heading;
                    p.y=h.shell.Surface(p)+.028f;
                    heading=(h.wound.At-p).normalized;
                }
                else if(onWatch)
                {
                    member=((int)(now/900)%14+14)%14;
                    pose=KeeperPose.Watch;
                    amount=InverseLerp(.10f,1,s.Breath(k,now));
                    p=h.vents[k]-Vector3.up*Lerp(.50f,.24f,amount);
                    heading=Vector3.ProjectOnPlane(p,Vector3.up).normalized;
                }
                else
                {
                    if(!s.Keeper(k,now,h.hour,h.temperature,out at,out pose,out amount,out member))
                    {
                        trip=default;
                        continue;
                    }
                    if(member!=trip.member || now<trip.time || now-trip.time>5)
                        trip=new Outing { member=member,time=now };
                    if(!Warn(h,k,now,ref trip,ref at,ref pose,ref amount))
                    {
                        trip.time=now;
                        trip.active=false;
                        continue;
                    }
                    p=Approach(s,k,at);
                    if(Blocked(s,p)) { trip.active=false; continue; }
                    if(TryFloor(s.East+p.x,s.North+p.z,out float ground))
                        p.y=ground-s.Height+.008f;
                    heading=(s.Trail(k,at+.34f)-s.Trail(k,at-.34f)).normalized;
                    if(pose is KeeperPose.Flee or KeeperPose.Carry or KeeperPose.Hold) heading=-heading;
                }
                if(heading.sqrMagnitude<.2f) heading=Vector3.forward;
                float speed=0;
                double elapsed=now-trip.time;
                if(trip.active && elapsed>=0 && elapsed<.65 && !onWatch && !mending && trip.member==member)
                {
                    float limit=pose==KeeperPose.Flee?2:pose==KeeperPose.Carry?s.CarryLimit:1;
                    p=Vector3.MoveTowards(trip.last,p,limit*(float)elapsed);
                    heading=Vector3.RotateTowards(trip.heading,heading,Max(.002f,dt)*5,0);
                    if(elapsed>.0001) speed=(p-trip.last).magnitude/(float)elapsed;
                }
                trip.time=now;
                trip.active=true;
                trip.member=member;
                trip.heading=heading;
                trip.last=p;
                var foot=h.root+h.inverse*p;
                var turn=h.inverse*Quaternion.LookRotation(heading,Vector3.up);
                var centre=foot+h.inverse*Vector3.up*(onWatch?.32f:.16f);
                float range=(game.eyes.transform.position-centre).magnitude;
                if(range>140 || at<-.17f && !onWatch || onWatch && amount<.24f) continue;
                bool lamp=Lit(game.Trike?.Frame.Beam,centre) || Lit(game.Drover?.Frame.Beam,centre);
                if(lamp && !onWatch && !mending && pose!=KeeperPose.Flee)
                {
                    if(trip.mode==0)
                    {
                        trip.loaded=pose is KeeperPose.Carry or KeeperPose.Hold;
                        trip.mode=1;
                        trip.watched=at;
                        trip.still=now;
                    }
                    pose=trip.loaded?KeeperPose.Carry:KeeperPose.Sit;
                }
                uint id=unchecked((s.Seed*31u+(uint)member+1u)|0x80000000u);
                contacts[Count++]=new Contact {Position=centre,Forward=turn*Vector3.forward,Id=id,HomeSeed=s.Seed,Pose=pose,Name="Hearthkeeper",
                    Speed=speed,East=s.East+p.x,North=s.North+p.z,Mending=mending};
                if(draw)
                {
                    art??=new KeeperArt();
                    art.Draw(slot,foot,turn,range,id,pose,(float)(now%900),amount,h.snow,lamp,onWatch?h.glow:0);
                }
            }
        }

        internal float Warmth(Vector3 feet)
        {
            float best=0;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if((feet-h.root).sqrMagnitude>16*16) continue;
                foreach(var vent in h.vents)
                {
                    var d=game.Rotation*(feet-h.root)-vent;
                    if(d.y<-.4f || d.y>1) continue;
                    best=Max(best,h.heat*InverseLerp(1.12f,.27f,new Vector2(d.x,d.z).magnitude));
                }
            }
            return best;
        }

        internal bool Read(Ray ray,float limit,out int keeper,out float range,out string detail)
        {
            keeper=-1;
            range=limit;
            detail=null;
            for(int i=0;i<Count;i++)
            {
                var d=contacts[i].Position-ray.origin;
                float t=Vector3.Dot(d,ray.direction);
                if(t<=0 || t>=range || (d-t*ray.direction).sqrMagnitude>.049f) continue;
                keeper=i;
                range=t;
                detail=contacts[i].Activity;
            }
            RaycastHit nearest=default;
            Home target=null;
            bool bud=false;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(!h.collider || !h.collider.enabled) continue;
                if(h.collider.Raycast(ray,out var hit,range+.035f))
                {
                    nearest=hit;
                    target=h;
                    range=hit.distance;
                    bud=false;
                }
                if(h.bud && h.bud.Raycast(ray,out hit,range+.015f))
                {
                    target=h;
                    range=hit.distance;
                    bud=true;
                }
            }
            if(target==null) return keeper>=0;
            keeper=-1;
            if(bud)
            {
                detail="Young heap, not yet warm";
                return true;
            }
            if((nearest.point-target.root-target.inverse*target.wound.At).magnitude<target.wound.Hole(game.EcologyTime))
            {
                detail="Breach in the thatch";
                return true;
            }
            foreach(var vent in target.vents)
                if((nearest.point-target.root-target.inverse*vent).sqrMagnitude<.20f)
                {
                    detail=target.glow>.2f?"Nightlamps glowing in the vent":"Warm air vent";
                    return true;
                }
            detail=target.heat<.85f?"Cooling peat":target.hour>154?"Mouths sealed for the night":"Thatch over warm peat";
            return true;
        }
    }
}
