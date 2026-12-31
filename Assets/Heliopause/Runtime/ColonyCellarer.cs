using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class LifeTown
    {
        internal readonly struct Door
        {
            // Metres below the lip, metres of sand above the lid.
            internal readonly float Depth,Plug;
            internal Door(float ground,float earlier)
            {
                bool open=Mild(ground,earlier);
                Plug=!open && (ground<=45 || earlier>45)?.30f:0;
                Depth=open?.40f:.02f+Plug;
            }
        }

        // They wait for the thaw in the morning, and in the evening go in while
        // the ground is still warm enough to move on. Earlier is 15 minutes ago.
        internal static bool Mild(float ground,float earlier) => ground<=45 && ground>=(ground>=earlier?5:12);

        internal static float Sand(double east,double north,float height,double time) =>
            WorldClimate.Celsius(Home,east/RadiusOf(Home),north/RadiusOf(Home),height,height,time);
        internal float Sand(double time) => Sand(East,North,Height,time);
        internal bool Warming(double time) => Sand(time)>=Sand(time-900);
        internal bool Awake(double time) => Alive && Mild(Sand(time),Sand(time-900));

        internal Door At(Mouth mouth,double now) => new(Sand(mouth.East,mouth.North,mouth.Height,now),
            Sand(mouth.East,mouth.North,mouth.Height,now-900));

        // Ask the same column and the same pay rule as a drill. Loose sand can
        // cover rock completely at this depth and still carry heavy beach grains.
        internal readonly struct Spoil
        {
            internal readonly Matter Ore;
            internal readonly float Grade,Depth;

            internal Spoil(double x,double z,float surface,float soil,float placer,float sand,NativeArray<Lode> bodies)
            {
                (Ore,Grade,Depth)=(Matter.Air,0,0);
                for(int i=0;i<=8;i++)
                {
                    float depth=2+i*.25f;
                    var ore=Lode.At(x,surface-depth,z,surface,surface-soil,false,placer,bodies,out float grade,sand);
                    if(ore>=Matter.Quartz && (Ore==Matter.Air || grade>Grade)) (Ore,Grade,Depth)=(ore,grade,depth);
                }
            }
        }

        Spoil? sample;
        internal Spoil Crumbs()
        {
            return sample??=GritAt(East,North);
        }

        internal static Spoil GritAt(double east,double north)
        {
            var layers=Strata.Layers(Home,east,north);
            var near=new List<Lode>();
            Strata.Near(Home,east,north,1,near);
            using var bodies=new NativeArray<Lode>(near.ToArray(),Allocator.Temp);
            return new Spoil(east,north,layers.x,layers.y,Strata.Placer(Home,east,north,layers.x),
                Strata.Sand(Home,east,north,layers.x),bodies);
        }
    }

    internal sealed partial class ColonyField
    {
        readonly List<LifeTown> cellars=new();
        readonly Matrix4x4[] lids=new Matrix4x4[10];
        Mesh rim,disc,sand,vent,ruin,grain;
        MaterialPropertyBlock pigment;
        float nextLook;
        double lookedEast,lookedNorth;
        uint lookedSeed;
        readonly Dictionary<uint,CellarerCrowd> crowds=new();
        readonly List<LifeTown> distant=new();
        readonly List<uint> gone=new();
        readonly List<Visitor> visitors=new();
        readonly Dictionary<int,(double east,double north,double moved)> tracks=new();
        readonly List<Vector3> ring=new();
        readonly Matrix4x4[] skins=new Matrix4x4[CellarerCrowd.Most];
        CellarerCrowd.Beam[] beams=new CellarerCrowd.Beam[4];
        CellarerCrowd sounding;
        int sounder,lamps;
        int tapping;
        float strike=1;
        CellarerAudio knocks;
        Mesh skin;
        MaterialPropertyBlock husk;
        float nextDistant,sunCheck;
        bool night;
        Vector3 sunlight;

        // A player or a ship that a town can notice, in metres of the globe.
        struct Visitor { internal int peer; internal double east,north,moved; internal bool walks,flies; internal float height; }

        void ClearCellars()
        {
            LifeTown.Placed.Clear();
            cellars.Clear();
            ClearGardens();
            chimneys.Clear();
            swarms.Clear();
            if(silver) Object.Destroy(silver);
            if(plume) Object.Destroy(plume);
            silver=plume=null;
            crowds.Clear();
            tracks.Clear();
            ring.Clear();
            sounding=null;
            nextDistant=sunCheck=0;
            if(trayMesh) Object.Destroy(trayMesh);
            ClearTwins();
            if(homeRim) Object.Destroy(homeRim);
            if(warmSand) Object.Destroy(warmSand);
            if(skin) Object.Destroy(skin);
            skin=null;
            nextLook=0;
            foreach(var mesh in new[]{rim,disc,sand,vent,ruin,grain}) if(mesh) Object.Destroy(mesh);
            rim=disc=sand=vent=ruin=grain=null;
        }

        // The open throat ends just above the terrain triangle.
        static Mesh MouthRim() => Burrows.Lathe("Cellarer mouth",
                new[]{0,.045f,.050f,.056f,.08f,.125f,.20f,.26f},
                new[]{.005f,.007f,.044f,.052f,.054f,.042f,.016f,-.012f},
                (r,_)=>new Color(r<2?1:r==2?.52f:0,r==7?1:r==6?.32f:0,0,1),28,.045f);

        void Shape()
        {
            PrepareSoil();
            soil.SetVector(SoilId,Earth(Ochre));
            soil.SetFloat("_BurrowHeight",.004f);
            rim=MouthRim();
            disc=Burrows.Lathe("Grit lid",new[]{0,.027f,.033f,.035f},new[]{0,.002f,.006f,0},
                (r,_)=>new Color(r==3?.65f:.18f,0,0,1),24,.02f);
            sand=Burrows.Lathe("Sand seal",new[]{0,.045f,.075f,.125f,.15f},
                new[]{.036f,.049f,.059f,.047f,.024f},(r,_)=>new Color(r==0?.32f:0,0,0,1),28,.018f);
            vent=Burrows.Lathe("Cellarer chimney",
                new[]{0,.038f,.04f,.065f,.11f,.21f,.39f,.55f,.68f},
                new[]{.30f,.31f,.39f,.40f,.38f,.31f,.16f,.055f,-.025f},
                (r,_)=>new Color(r<2?1:r==2?.55f:0,r==8?1:r==7?.24f:0,0,1),36,.016f);
            ruin=Burrows.Lathe("Fallen shaft",new[]{0,.075f,.14f,.21f,.27f},
                new[]{.003f,.009f,.026f,.014f,-.01f},
                (r,_)=>new Color(r==0?.7f:r==1?.46f:0,r==4?1:r==3?.4f:0,0,1),21,.16f);
            grain=Burrows.Lathe("Ore crumb",new[]{0,.008f,.015f,.012f,0},
                new[]{.016f,.013f,.003f,-.009f,-.015f},(_,_)=>Color.black,6,.17f);
        }

        static Matrix4x4 Surface(double x,double z,float y,Vector3 up,Expedition game)
        {
            var p=new Vector3((float)(x-game.Latitude*Radius),y-game.Local.Position.y,
                (float)ImpactField.Wrap(z-game.SurfaceAngle*Radius));
            var inverse=Quaternion.Inverse(game.Rotation);
            return Matrix4x4.TRS(inverse*p,inverse*Quaternion.FromToRotation(Vector3.up,up),Vector3.one);
        }

        static double RangeSquared(double x,double z)
        {
            z=ImpactField.Wrap(z);
            return x*x+z*z;
        }

        void Visit(int peer,double east,double north,float height,Vector3 facing,double now)
        {
            north=ImpactField.Wrap(north);
            // A step is half a metre. To turn on the spot is none.
            if(!tracks.TryGetValue(peer,out var track) || track.moved>now ||
                RangeSquared(east-track.east,north-track.north)>.5*.5) track=(east,north,now);
            tracks[peer]=track;
            visitors.Add(new Visitor {peer=peer,east=east,north=north,moved=track.moved,walks=true});
            // The work light comes on by itself in the dark. See GroundHand.
            if(night) Shine(east,north,height+1.5f,facing,30,.77f);
        }

        void Shine(double east,double north,float height,Vector3 facing,float range,float narrow)
        {
            if(lamps==beams.Length) System.Array.Resize(ref beams,2*lamps);
            beams[lamps++]=new(east,north,new Vector2(facing.x,facing.z),range,narrow,height);
        }

        void Hull(double east,double north,float height,Quaternion turn,bool powered,bool lights)
        {
            visitors.Add(new Visitor {east=east,north=ImpactField.Wrap(north),height=height,flies=powered});
            if(night && lights) Shine(east,north,height,turn*Vector3.forward,45,.5f);
        }

        // Everybody works out the same alarm from where all the players are, so
        // no message is needed. One far from me may be at a town that I walk to next.
        void Alarms(float dt,double now)
        {
            visitors.Clear();
            lamps=0;
            double east=game.Latitude*Radius,north=game.SurfaceAngle*Radius;
            if((sunCheck-=dt)<=0)
            {
                sunCheck=1;
                sunlight=SolarSystem.Surface(World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,now).Direction;
                night=sunlight.y<.02f;
            }
            Hull(east,north,game.Local.Position.y,game.Rotation,game.Output>.01f || game.Local.Velocity.sqrMagnitude>1,game.systems && game.systems.IsOn("Landing"));
            if(game.Outside)
            {
                var feet=game.Rotation*game.transform.position;
                Visit(-1,east+feet.x,north+feet.z,game.Local.Position.y+feet.y,game.Rotation*game.eyes.transform.forward,now);
            }
            int own=visitors.Count;
            if(game.Crew is {Active:true} crew)
                foreach(var pilot in crew.Pilots)
                {
                    if(pilot.Peer==crew.LocalPeer || pilot.Frame.Lost) continue;
                    if(crew.Pilot(pilot.Aboard) is not {} captain) continue;
                    ref var frame=ref captain.Frame;
                    if(frame.World!=World || frame.Orbit || frame.InTransfer || frame.Lost) continue;
                    double e=frame.Latitude*Radius,n=frame.Longitude*Radius;
                    if(RangeSquared(e-east,n-north)>3000*3000) continue;
                    if(pilot==captain) Hull(e,n,(float)frame.Altitude,frame.Rotation,frame.Output>.01f || frame.Velocity.sqrMagnitude>1,frame.Lights);
                    if(!pilot.Frame.Outside) continue;
                    var feet=frame.Rotation*pilot.Frame.Feet;
                    Visit(pilot.Peer,e+feet.x,n+feet.z,(float)frame.Altitude+feet.y,frame.Rotation*(pilot.Frame.Facing*Vector3.forward),now);
                }

            foreach(var town in cellars) Meet(town,now);
            if((nextDistant-=dt)<=0)
            {
                nextDistant=.8f;
                for(int i=own;i<visitors.Count;i++)
                {
                    if(!LifeTown.Around(visitors[i].east,visitors[i].north,100,distant)) nextDistant=0;
                    foreach(var town in distant) Meet(town,now);
                }
            }
            gone.Clear();
            foreach(var (seed,crowd) in crowds)
            {
                if(System.Math.Abs(now-crowd.Seen)>5) { gone.Add(seed); continue; }
                foreach(var v in visitors)
                {
                    if(v.flies) crowd.Ship(v.east,v.north,v.height,now);
                    if(v.walks) crowd.Walker(v.east,v.north,v.moved);
                }
                crowd.Step(now,dt,new System.ReadOnlySpan<CellarerCrowd.Beam>(beams,0,lamps));
            }
            foreach(uint seed in gone) crowds.Remove(seed);
        }

        bool InShade(LifeTown town,Vector2 at)
        {
            double e=town.East+at.x,n=town.North+at.y;
            if(night || !TryFloor(e,n,out float y)) return false;
            var back=Quaternion.Inverse(game.Rotation);
            var origin=Surface(e,n,y+.12f,Vector3.up,game).GetPosition();
            return Physics.Raycast(origin,back*sunlight,60,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                !Homes.Occupied(Ochre,e,n,.1f) && Dry(e,n,out _,out _);
        }

        void Meet(LifeTown town,double now)
        {
            if(!town.Alive) return;
            bool moved=Tend(town,now).Displaced(now);
            if(!crowds.TryGetValue(town.Seed,out var crowd) || crowd.Displaced!=moved)
                crowds[town.Seed]=crowd=new CellarerCrowd(town,moved) {Shaded=InShade};
            (crowd.Town,crowd.Seen)=(town,now);
        }

        // One voice for all towns. The mouth nearest to the danger knocks first.
        void Knock(float dt)
        {
            foreach(var crowd in crowds.Values)
            {
                if(crowd.Call is not {} signal) continue;
                // A foot alarm can occupy the voice when the heat warning falls due.
                if(signal!=CellarerAudio.Signal.Heat) crowd.Call=null;
                if(!cellars.Contains(crowd.Town)) continue;
                knocks??=new CellarerAudio(game.weather.transform);
                var before=(sounding,sounder);
                (sounding,sounder)=(crowd,crowd.Caller);
                Ring();
                if(knocks.Call(signal,ring)) { crowd.Call=null; continue; }
                (sounding,sounder)=before;
            }
            if(sounding!=null && !cellars.Contains(sounding.Town)) sounding=null;
            Ring();
            knocks?.Tick(game,dt);
            strike+=dt;
            if(knocks is {HeatMouth:>=0})
            {
                tapping=knocks.HeatMouth;
                strike=0;
            }
        }

        void Ring()
        {
            ring.Clear();
            if(sounding==null) return;
            var mouths=sounding.Town.Mouths;
            for(int i=0;i<sounding.Mouths.Length;i++)
            {
                var m=mouths[(sounder+i)%mouths.Length];
                ring.Add(Surface(m.East,m.North,m.Height,Vector3.up,game).GetPosition());
            }
        }

        // The mound round a mouth, as Shape turns it.
        static float Lip(float d) => d<.08f?Lerp(.044f,.054f,d/.08f):d<.125f?Lerp(.054f,.042f,(d-.08f)/.045f):
            d<.20f?Lerp(.042f,.016f,(d-.125f)/.075f):Lerp(.016f,0,(d-.20f)/.04f);

        void Folk(CellarerCrowd crowd,FaunaModels models,Vector3 eye)
        {
            var town=crowd.Town;
            var inverse=Quaternion.Inverse(game.Rotation);
            int carried=0;
            for(int i=0;i<crowd.Seats.Length;i++)
            {
                ref readonly var s=ref crowd.Seats[i];
                if(s.Under) continue;
                double e=town.East+s.At.x,n=town.North+s.At.y;
                if(!Dry(e,n,out float y,out var up)) continue;
                y+=Lip((s.At-crowd.Mouths[crowd.Nearest(s.At)]).magnitude);
                var frame=Surface(e,n,y,up,game);
                var at=frame.GetPosition();
                float range=(at-eye).sqrMagnitude;
                if(range>45*45 || !GeometryUtility.TestPlanesAABB(frustum,new Bounds(at,Vector3.one*.6f))) continue;
                var normal=inverse*up;
                var way=Bearing(s.Heading);
                var forward=Vector3.ProjectOnPlane(inverse*new Vector3(way.x,0,way.y),normal).normalized;
                float lift=s.Pitch*Deg2Rad;
                var pose=new FaunaContact {
                    Species=FaunaKinds.Cellarer,Herd=town.Seed,Id=town.Seed+(uint)i,Scale=1,FullScale=1,Maturity=1,Vitality=1,
                    Position=at-normal*s.Depth,Normal=normal*Cos(lift)-forward*Sin(lift),Forward=forward*Cos(lift)+normal*Sin(lift),
                    Up=inverse*Vector3.up,Dead=s.Mode==CellarerCrowd.Mode.Dead,Act=s.Act,ActAge=s.Age,Speed=s.Speed,Phase=s.Phase
                };
                models.Draw(in pose,range<16*16);
                if(s.Carries)
                    skins[carried++]=Matrix4x4.TRS(at+forward*.185f+normal*.042f,
                        Quaternion.LookRotation(forward,normal)*Quaternion.Euler(28,50*i,14),Vector3.one);
            }
            if(carried==0) return;
            if(!skin) skin=Burrows.Lathe("Shed skin",new[]{0,.018f,.027f,.021f,0},new[]{.004f,.009f,.016f,.003f,-.003f},(_,_)=>Color.black,11,.22f);
            var pale=render;
            pale.matProps=husk??=new MaterialPropertyBlock();
            husk.SetVector(SoilId,new Vector4(.60f,.43f,.22f,1));
            Graphics.RenderMeshInstanced(pale,skin,0,skins,carried);
        }

        internal bool TryCrowd(LifeTown town,out CellarerCrowd crowd) => crowds.TryGetValue(town.Seed,out crowd);

        internal void Cellars(float dt,FaunaModels models)
        {
            var eye=game.eyes.transform.position;
            var offset=game.Rotation*eye;
            double x=game.Latitude*Radius+offset.x,z=game.SurfaceAngle*Radius+offset.z;
            if((nextLook-=dt)<=0 || lookedSeed!=Seed(World) || RangeSquared(x-lookedEast,z-lookedNorth)>16*16)
            {
                (lookedEast,lookedNorth,lookedSeed)=(x,z,Seed(World));
                nextLook=LifeTown.Around(x,z,280,chimneys)?.8f:0;
                cellars.Clear();
                foreach(var town in chimneys)
                    if(RangeSquared(town.East-x,town.North-z)<100*100) cellars.Add(town);
                Leave();
            }
            double now=game.EcologyTime;
            Alarms(dt,now);
            Knock(dt);
            double elapsed=GritInterval(now,dt);
            if(cellars.Count==0) return;
            if(!rim) Shape();
            GeometryUtility.CalculateFrustumPlanes(game.eyes,frustum);
            bool any=false;
            foreach(var crowd in crowds.Values)
            {
                if(!cellars.Contains(crowd.Town)) continue;
                if(!any) models.Look(game.eyes);
                any=true;
                Folk(crowd,models,eye);
                Founders(crowd,models,dt);
            }
            if(any) models.Flush();
            Gardens(eye);
            foreach(var town in cellars)
            {
                if(town.Alive && !LifeTown.Placed.Contains(town)) DrawTray(town,x,z,now);
                int mouths=0,caps=0,filled=0;
                crowds.TryGetValue(town.Seed,out var home);
                for(int i=0;i<town.Mouths.Length;i++)
                {
                    var m=town.Mouths[i];
                    if(RangeSquared(m.East-x,m.North-z)>40*40 ||
                        !Dry(m.East,m.North,out float y,out var up)) continue;
                    var frame=Surface(m.East,m.North,y,up,game);
                    if(!GeometryUtility.TestPlanesAABB(frustum,new Bounds(frame.GetPosition(),Vector3.one*.6f))) continue;
                    shown[mouths++]=frame;
                    if(!town.Alive) continue;
                    if(home is {Displaced:true} && i!=0) { stopped[filled++]=frame; continue; }
                    var door=town.At(m,now);
                    float lid=home?.Lid(i)??0;
                    // The sentry strikes from below without opening the seal.
                    float lift=home!=null && home==sounding && i==tapping && strike<.18f?
                        .012f*Sin(PI*strike/.18f):0;
                    if(door.Plug>0) stopped[filled++]=frame*Matrix4x4.Translate(Vector3.up*(door.Plug-.30f+lift));
                    // It comes up to 2 cm below the edge out of the dark of the throat.
                    else if(lid>0) lids[caps++]=frame*Matrix4x4.Translate(Vector3.up*(Lerp(-.006f,.032f,lid)+lift));
                }
                if(mouths>0)
                {
                    Graphics.RenderMeshInstanced(render,town.Alive?rim:ruin,0,shown,mouths);
                    if(caps>0) Graphics.RenderMeshInstanced(render,disc,0,lids,caps);
                    if(filled>0) Graphics.RenderMeshInstanced(render,sand,0,stopped,filled);
                }
                if(!Heart(town,out var heart)) continue;
                bool standing=town.Alive && !gardens[town.Seed].Lost(now);
                if(standing) TickGrit(town,heart,eye,now,elapsed);
                if(!GeometryUtility.TestPlanesAABB(frustum,new Bounds(heart.GetPosition(),Vector3.one*1.6f))) continue;
                shown[0]=standing?heart:heart*Matrix4x4.Scale(Vector3.one*2.5f);
                Graphics.RenderMeshInstanced(render,standing?vent:ruin,0,shown,1);
                if(!standing || (heart.GetPosition()-eye).sqrMagnitude>20*20) continue;
                var spoil=town.Crumbs();
                if(spoil.Ore<Matter.Quartz) continue;
                // A fresh load comes up through the throat and rolls down the slope.
                // Keep the settled scatter identical for late visitors.
                float delivery=(float)(((now+town.Seed%30)%30+30)%30);
                for(int i=0;i<shown.Length;i++)
                {
                    float r=.10f+.43f*Roll(town.Seed,901,(uint)i);
                    float height=Flank(r);
                    var direction=Bearing(Tau*Roll(town.Seed,902,(uint)i));
                    var turn=Quaternion.identity;
                    if(i<3)
                    {
                        float age=delivery-i*.14f;
                        if(delivery>29) height-=.05f*SmoothStep(0,1,delivery-29);
                        else if(age<1)
                        {
                            float push=Clamp01(age/.3f),roll=Clamp01((age-.3f)/.7f);
                            r=.07f*push+SmoothStep(0,r-.07f,roll);
                            height=Lerp(.31f,.416f,push)+.022f*Sin(PI*push);
                            if(roll>0) height=Min(.416f,Flank(r)+.016f*(1-roll));
                            turn=Quaternion.AngleAxis(720*roll,new Vector3(direction.y,0,-direction.x));
                        }
                    }
                    var p=direction*r;
                    shown[i]=heart*Matrix4x4.TRS(new Vector3(p.x,height,p.y),turn,
                        Vector3.one*(.8f+.9f*Roll(town.Seed,903,(uint)i)));
                }
                var chips=render;
                chips.matProps=pigment??=new MaterialPropertyBlock();
                chips.matProps.SetVector(SoilId,OreEye.Tint(spoil.Ore).linear);
                Graphics.RenderMeshInstanced(chips,grain,0,shown,shown.Length);
            }
        }

        bool Heart(LifeTown town,out Matrix4x4 heart)
        {
            heart=default;
            if(!Dry(town.East,town.North,out float y,out var up)) return false;
            heart=Surface(town.East,town.North,y,up,game);
            return true;
        }

        static float Flank(float r) => r<.21f? .38f-.7f*(r-.11f):
            r<.39f? .31f-(r-.21f)*(.15f/.18f):.16f-(r-.39f)*(.105f/.16f);

        internal bool Chimney(Ray ray,float limit,out float distance,out Matter ore,out float grade)
        {
            distance=Min(limit,12);
            ore=Matter.Air;
            grade=0;
            if(World!=Ochre || lookedSeed!=Seed(World)) return false;
            foreach(var town in cellars)
            {
                if(!town.Alive || gardens.TryGetValue(town.Seed,out var garden) && garden.Lost(game.EcologyTime) || !Heart(town,out var heart)) continue;
                var local=heart.inverse;
                var aim=new Ray(local.MultiplyPoint3x4(ray.origin),local.MultiplyVector(ray.direction));
                if(!new Bounds(Vector3.up*.2f,new Vector3(1.16f,.44f,1.16f)).IntersectRay(aim,out float start)) continue;
                for(float d=start;d<distance && d<start+1.8f;d+=.01f)
                {
                    var p=aim.GetPoint(d);
                    float r=Sqrt(p.x*p.x+p.z*p.z);
                    if(r>.55f || p.y<0 || p.y>Min(.4f,Flank(r))+.016f) continue;
                    var spoil=town.Crumbs();
                    (distance,ore,grade)=(d,spoil.Ore,spoil.Grade);
                    break;
                }
            }
            return ore>=Matter.Quartz;
        }
    }
}
