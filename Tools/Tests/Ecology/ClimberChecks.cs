#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Place a band on known ledges, and let the normal tick do the rest.
        internal void Climbers(double x,double z,int size,uint herd,FaunaAge? only=null)
        {
            Tick(0,false);
            Only(Array.Empty<uint>());
            uint rng=herd|1;
            for(int seat=0;seat<size;seat++)
            for(int trial=0;trial<400;trial++)
            {
                double e=x+(Sample(ref rng)-.5f)*34,n=z+(Sample(ref rng)-.5f)*34;
                if(!Ledge(e,n,out float y,out var up) || up.y<.80f || OverlapsRock(e,n,1.2f) || Occupied(e,n,0,1.6f)) continue;
                bool kid=seat>=size-2;
                float life=14*(.9f+.2f*Sample(ref rng)), age=kid?.35f+.4f*Sample(ref rng):life*(.24f+.5f*seat/size);
                var p=new FaunaContact {Species=FaunaKinds.Ledgehorn,Herd=herd,Seat=(byte)seat,Rank=seat,Id=herd*131u+(uint)seat+1,
                    Male=seat%3==1,LifespanYears=life,FullScale=seat%3==1?1.08f:.94f,FamilySize=size,Sentinel=seat==2,
                    Born=game.EcologyTime-FaunaPopulation.YearSeconds*age};
                FaunaPopulation.Grow(ref p,game.EcologyTime);
                Introduce(p,e,n,y,up,Sample(ref rng)*Tau);
                (animals[Count-1].homeX,animals[Count-1].homeZ)=(x,z);
                break;
            }
        }
        internal void Startle(Vector2 away) { for(int i=0;i<Count;i++) animals[i].shove=away; }
        // A family that is larger than life, for the measure.
        internal void Flock(double x,double z,int size,uint herd)
        {
            Tick(0,false);
            Only(Array.Empty<uint>());
            uint rng=herd|1;
            for(int seat=0;seat<size;seat++)
            for(int trial=0;trial<200;trial++)
            {
                double e=x+(Sample(ref rng)-.5f)*40,n=z+(Sample(ref rng)-.5f)*40;
                if(!Support(e,n,out float y,out var up) || Occupied(e,n,0,4)) continue;
                var p=new FaunaContact {Species=0,Herd=herd,Seat=(byte)(seat%FaunaPopulation.Seats(0))};
                if(!FaunaPopulation.Profile(ref p,LifeClock.Now)) continue;
                p.Id+=(uint)seat*977;
                Introduce(p,e,n,y,up,Sample(ref rng)*Tau);
                break;
            }
        }
        internal void Dismiss(int i=-1) => Remove(i<0?Count-1:i);
        // A hunter that is only a place, for those who watch it.
        internal void Prowl(double x,double z)
        {
            TryFloor(x,z,out float y);
            var p=new FaunaContact {Species=FaunaPopulation.Riftstalker,Herd=77};
            while(!FaunaPopulation.Profile(ref p,1000)) p.Seat++;
            Introduce(p,x,z,y,Vector3.up,0);
        }
        internal bool Airborne(int i) => animals[i].hop.span>0;
        internal bool Flying(int i) => animals[i].hop.span>0 && animals[i].hop.age<animals[i].hop.span && animals[i].hop.gather<=0;
        internal float GroundOf(int i) => animals[i].ground;
        internal static float Steepness(double x,double z)
        {
            const double span=1.2;
            return OceanWorld.TryFloor(x-span,z,out float a) && OceanWorld.TryFloor(x+span,z,out float b) && OceanWorld.TryFloor(x,z-span,out float c) && OceanWorld.TryFloor(x,z+span,out float d)
                ? Mathf.Atan(Mathf.Sqrt((a-b)*(a-b)+(c-d)*(c-d))/(2*(float)span))*Mathf.Rad2Deg : 0;
        }
    }

    public static partial class RunChecks
    {
        // The land as the seed made it, on the triangles that the game streams.
        // Corners are kept, so that a probe costs about what a streamed one does.
        static readonly Dictionary<(int,int,int),float> corners=new();
        static float Corner(int x,int z)
        {
            var key=(OceanWorld.World,x,z);
            if(!corners.TryGetValue(key,out float y)) corners[key]=y=OceanWorld.IntactHeight(x*(double)OceanWorld.Spacing,z*(double)OceanWorld.Spacing);
            return y;
        }
        static bool Seeded(double east,double north,out float ground)
        {
            int x=(int)Math.Floor(east/OceanWorld.Spacing),z=(int)Math.Floor(north/OceanWorld.Spacing);
            float u=(float)(east/OceanWorld.Spacing-x),v=(float)(north/OceanWorld.Spacing-z),right=Corner(x+1,z),top=Corner(x,z+1);
            if(u+v<=1) { float o=Corner(x,z); ground=o+u*(right-o)+v*(top-o); }
            else { float o=Corner(x+1,z+1); ground=o+(1-u)*(top-o)+(1-v)*(right-o); }
            return ground>=-OpenOcean.Draft;
        }

        // Boulders of a known pattern, one to about 200 square metres.
        static bool Boulder(double east,double north,float radius)
        {
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            {
                int x=(int)Math.Floor(east/14)+i,z=(int)Math.Floor(north/14)+j;
                uint h=OceanWorld.SiteSeed(OceanWorld.World,x*7+3,z*5+1);
                double dx=east-(x+(h&255)/255.0)*14,dz=north-(z+(h>>8&255)/255.0)*14,size=.5+(h>>16&255)/255.0*1.1+radius;
                if(dx*dx+dz*dz<size*size) return true;
            }
            return false;
        }

        // A place where steep faces and flat shelves lie side by side.
        internal static (double east,double north) Crag(int world,uint seed)
        {
            var random=new System.Random((int)seed+world*7919);
            for(int trial=0;trial<400000;trial++)
            {
                if(corners.Count>200000) corners.Clear();
                double x=(random.NextDouble()-.5)*1.4*OceanWorld.Radius,z=(random.NextDouble()-.5)*2*Math.PI*OceanWorld.Radius;
                if(FaunaField.Steepness(x,z)<41) continue;
                int steep=0,shelf=0,dry=0;
                for(int i=-5;i<=5;i++)
                for(int j=-5;j<=5;j++)
                {
                    double e=x+i*5,n=z+j*5;
                    if(!OceanWorld.TryFloor(e,n,out float y) || y<3) continue;
                    dry++;
                    float slope=FaunaField.Steepness(e,n);
                    if(slope>40) steep++; else if(slope<24) shelf++;
                }
                if(dry==121 && steep>22 && shelf>14) return (x,z);
            }
            throw new InvalidOperationException("No crag on world "+world);
        }

        sealed class Bare : IDisposable
        {
            readonly OceanWorld.HeightProbe floor=OceanWorld.FloorProbe;
            readonly Func<double,double,float,bool> rock=OceanWorld.RockProbe;
            readonly int world=OceanWorld.World;
            public Bare() { corners.Clear(); OceanWorld.FloorProbe=Seeded; OceanWorld.RockProbe=Boulder; }
            public void Dispose() { corners.Clear(); (OceanWorld.FloorProbe,OceanWorld.RockProbe)=(floor,rock); OceanWorld.World=world; }
        }

        [EcologyCheck]
        static void ClimberBody()
        {
            Movement(FaunaKinds.Ledgehorn);
            const float dt=1f/60;
            var build=FaunaBuild.All[FaunaKinds.Ledgehorn];
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            Vector3 Pivot(string name) => Array.Find(bones,b=>b.Name==name).Pivot;
            string[] watched={"head","muzzle","earL","tail4","pelvis","frontHoofL","rearHoofR","frontCannonL","rearCannonR"};
            var last=new Vector3[watched.Length];
            var body=(ClimberMotion)build.Pose(bones,build,7);
            var p=new FaunaContact {Species=FaunaKinds.Ledgehorn,Id=7,Scale=1,Normal=Vector3.up,Up=Vector3.up,Forward=Vector3.forward,Travel=Vector2.up};
            var acts=new[]{FaunaAct.Stand,FaunaAct.Display,FaunaAct.Rear,FaunaAct.Clash,FaunaAct.Shove,FaunaAct.Lick,FaunaAct.Call,FaunaAct.Watch,FaunaAct.Lie,FaunaAct.Walk};
            float jolt=0,rear=0;
            string part="";
            for(int k=0;k<60*30;k++)
            {
                float t=k*dt;
                int turn=(int)(t/2)%acts.Length;
                if(p.Act!=acts[turn]) (p.Act,p.ActAge)=(acts[turn],0);
                p.ActAge+=dt;
                if(t>20)
                {
                    // One leap after another, uphill and down.
                    float u=(t-20)%2.2f;
                    p.Air.z=u<.35f?.15f*u/.35f:u>1.55f && u<1.85f?.3f*Mathf.Sin(Mathf.PI*(u-1.55f)/.3f):Mathf.MoveTowards(p.Air.z,0,dt*1.2f);
                    p.Leap=u<.35f?0:Mathf.Min(1,Mathf.Min((u-.35f)/.16f,Mathf.Max(0,(1.6f-u)/.16f)));
                    p.Air.w=u<.35f || u>1.6f?Mathf.MoveTowards(p.Air.w,0,dt*260):Mathf.Lerp(48,-52,(u-.35f)/1.25f);
                }
                p.AdvanceStride(dt);
                body.Advance(in p,t);
                for(int i=0;i<watched.Length;i++)
                {
                    var at=body.Posed(watched[i],Pivot(watched[i]));
                    if(!float.IsFinite(at.sqrMagnitude)) throw new InvalidOperationException($"{watched[i]} lost at {t:F2} s");
                    if(k>0 && Vector3.Distance(at,last[i])>jolt) (jolt,part)=(Vector3.Distance(at,last[i]),$"{watched[i]} at {t:F2} s in {p.Act}");
                    last[i]=at;
                }
                if(p.Act==FaunaAct.Rear) rear=Mathf.Max(rear,last[5].y);
            }
            Check(jolt<.30f && rear>.30f,$"LEDGEHORN moves at most {jolt*100:F1} cm in a frame through every act, {part}. Rearing lifts a fore hoof {rear*100:F0} cm");
        }

        [EcologyCheck]
        static void Leaps()
        {
            static bool Near(float a,float b) => Mathf.Abs(a-b)<.001f;
            Check(Near(Bound.Up(1.8f),3) && Near(Bound.Across(1.8f),7) && Near(Bound.Up(.8f),6) && Near(Bound.Across(.8f),14),
                "limits are 3 m up and 7 m across at 1.8 m/s2, 6 and 14 at 0.8");
            using var bare=new Bare();
            foreach(int world in new[]{0,3})
            {
                OceanWorld.World=world;
                float gravity=Orbit.GravityAt(0),highest=0,widest=0,miss=0,low=float.MaxValue,crest=0;
                int tried=0,landed=0;
                var random=new System.Random(world+5);
                for(uint site=1;landed<1000;site++)
                {
                    var (x,z)=Crag(world,site);
                    for(int k=0;k<4000 && landed<1000;k++)
                    {
                        double e=x+(random.NextDouble()-.5)*50,n=z+(random.NextDouble()-.5)*50;
                        if(!FaunaField.Ledge(e,n,out float from,out _) || Boulder(e,n,1.1f)) continue;
                        float way=(float)random.NextDouble()*2*Mathf.PI,far=1+(float)random.NextDouble()*1.2f*Bound.Across(gravity);
                        double le=e+Math.Sin(way)*far,ln=n+Math.Cos(way)*far;
                        if(!FaunaField.Ledge(le,ln,out float land,out _) || Boulder(le,ln,1.1f)) continue;
                        tried++;
                        float g=Orbit.GravityAt(from);
                        if(!Bound.Find(g,e,n,from,le,ln,land,OceanWorld.TryFloor,OceanWorld.OverlapsRock,out var v,out float span)) continue;
                        landed++;
                        highest=Mathf.Max(highest,(land-from)/Bound.Up(g));
                        widest=Mathf.Max(widest,far/Bound.Across(g));
                        crest=Mathf.Max(crest,v.y*v.y/(2*g)/Bound.Up(g));
                        // Fly it in uneven frames, the way the game does.
                        double px=e,pz=n;
                        float y=from,t=0,vy=v.y;
                        while(t<span)
                        {
                            float step=Mathf.Min(span-t,.008f+.03f*(float)random.NextDouble());
                            px+=v.x*step; pz+=v.z*step; y+=(vy-.5f*g*step)*step; vy-=g*step; t+=step;
                            if(t<span-.05f*span && t>.05f*span)
                            {
                                if(!OceanWorld.TryFloor(px,pz,out float floor)) throw new InvalidOperationException("A leap left the ground map");
                                low=Mathf.Min(low,y-floor);
                                if(floor<-OpenOcean.Draft) throw new InvalidOperationException("A leap crossed open water");
                            }
                        }
                        miss=Mathf.Max(miss,Mathf.Max(Mathf.Abs(y-land),(float)Math.Sqrt((px-le)*(px-le)+(pz-ln)*(pz-ln))));
                    }
                }
                Check(landed==1000 && miss<.03f && low>-.08f && highest<=1.001f && widest<=1.001f && crest<=1.001f && Bound.Across(gravity)>6.5f,
                    $"{OceanWorld.Name(world)} at {gravity:F2} m/s2: 1000 of {tried} leaps land within {miss*1000:F1} mm, use up to {highest:P0} of {Bound.Up(gravity):F1} m up and {widest:P0} of {Bound.Across(gravity):F1} m across, and pass {low*100:F0} cm over the ground at worst");
            }
        }

        // Ten minutes in the life of a band, with a fright in the middle.
        [EcologyCheck]
        static IEnumerator ClimberBand(Expedition game)
        {
            // Only Vesper has Ledgehorns. Leaps still tests leaps under Rime gravity.
            const int world=0;
            bool running=game.enabled;
            game.enabled=false;
            double latitude=game.Latitude,angle=game.SurfaceAngle,altitude=game.Altitude;
            int original=OceanWorld.World;
            double epoch=BinarySystem.Time;
            using(var bare=new Bare())
            using(var field=new FaunaField(game))
            {
                OceanWorld.World=world;
                // This band has no atlas route. Improvise picks a new destination every
                // 170 s, so pin both the crag and the early rut turn with a reachable bed.
                BinarySystem.Reset(3060);
                var (x,z)=Crag(world,2);
                OceanWorld.TryFloor(x,z,out float ground);
                game.Local.ManualEntry((x+70)/OceanWorld.Radius,z/OceanWorld.Radius,ground+90,Vector3.zero);
                field.Climbers(x,z,9,21);
                int start=field.Count,leaps=0,rests=0,clashes=0;
                var steep=new Dictionary<(int,int),bool>();
                // Metres to the nearest ground over 40 degrees, on a 2 m grid.
                float Away(double e,double n)
                {
                    int cx=(int)Math.Floor(e/2),cz=(int)Math.Floor(n/2);
                    for(int ring=0;ring<=32;ring++)
                    for(int i=-ring;i<=ring;i++)
                    for(int j=-ring;j<=ring;j++)
                    {
                        if(Math.Max(Math.Abs(i),Math.Abs(j))!=ring) continue;
                        if(!steep.TryGetValue((cx+i,cz+j),out bool cliff)) steep[(cx+i,cz+j)]=cliff=FaunaField.Steepness((cx+i)*2+1,(cz+j)*2+1)>40;
                        if(cliff) return ring*2;
                    }
                    return 99;
                }
                // GroundOf follows the body through a leap. Measure the terrain beneath it.
                float MeanGround()
                {
                    float sum=0;
                    for(int i=0;i<field.Count;i++)
                    {
                        var p=field[i];
                        if(!OceanWorld.TryFloor(p.East,p.North,out float y)) throw new InvalidOperationException($"No ground below {p.Id}");
                        sum+=y;
                    }
                    return sum/field.Count;
                }
                float farthest=0,jump=0,sink=0,before=0,peak=float.NegativeInfinity,safest=0;
                var last=new Dictionary<uint,(double e,double n,float y,bool air)>();
                var clock=System.Diagnostics.Stopwatch.StartNew();
                long spent=0;
                for(int tick=0;tick<12000;tick++)
                {
                    if(tick is >=6000 and <6040) field.Startle(new Vector2(.6f,.8f));
                    if(tick==6000) before=MeanGround();
                    long mark=clock.ElapsedTicks;
                    Advance(field);
                    spent+=clock.ElapsedTicks-mark;
                    // The families that belong here are not part of this.
                    for(int i=field.Count-1;i>=0;i--) if(field[i].Species!=FaunaKinds.Ledgehorn) field.Dismiss(i);
                    // The band can climb over a shelf and descend to the cliff on its far side.
                    if(tick is >=6000 and <6500) peak=Mathf.Max(peak,MeanGround());
                    for(int i=0;i<field.Count;i++)
                    {
                        var p=field[i];
                        float y=field.GroundOf(i);
                        bool air=field.Flying(i);
                        if(!float.IsFinite(y)) throw new InvalidOperationException("A climber left the world");
                        if(!air && (!FaunaField.Ledge(p.East,p.North,out float floor,out _) || Mathf.Abs(floor-y)>.03f || Boulder(p.East,p.North,.3f)))
                            throw new InvalidOperationException($"{p.Id} stands in the air, water or rock at tick {tick}: {y:F2} over {floor:F2}, act {p.Act}");
                        if(last.TryGetValue(p.Id,out var was))
                        {
                            float d=(float)Math.Sqrt((p.East-was.e)*(p.East-was.e)+(p.North-was.n)*(p.North-was.n));
                            jump=Mathf.Max(jump,d);
                            if(air && !was.air) leaps++;
                        }
                        last[p.Id]=(p.East,p.North,y,air);
                        sink=Mathf.Max(sink,p.Air.z);
                        if(p.Rest>.9f) rests++;
                        if(p.Act==FaunaAct.Clash && p.ActAge<.04f) clashes++;
                        if(tick%10==0) farthest=Mathf.Max(farthest,Away(p.East,p.North));
                        if(tick==6499) safest=Mathf.Max(safest,Away(p.East,p.North));
                    }
                    if(tick%600==0) yield return null;
                }
                double cost=spent*1000.0/System.Diagnostics.Stopwatch.Frequency/12000;
                Check(start>=7 && field.Count==start && farthest<=60 && jump<.55f && leaps>10 && sink<=.4f && rests>0 && clashes>0,
                    $"{start} climbers on {OceanWorld.Name(world)} make {leaps} leaps in ten minutes, never step more than {jump*100:F0} cm in a tick, sink {sink*100:F0} cm at most, stay within {farthest:F0} m of ground over 40 degrees, rest {rests/20f:F0} animal seconds and meet horn on horn {clashes} times. The field takes {cost:F2} ms a tick");
                Check(peak>before && safest<=8,$"after a fright the band climbs {peak-before:F1} m and is within {safest:F0} m of the cliff at 25 s");
            }
            BinarySystem.Reset(epoch);
            OceanWorld.World=original;
            game.Local.ManualEntry(latitude,angle,altitude,Vector3.zero);
            game.enabled=running;
            yield return null;
        }

        // Fourteen climbers on a cliff against fourteen Reedharts on a lawn, minds,
        // feet and joints together, over the same bare ground.
        [EcologyCheck]
        static IEnumerator ClimberCost(Expedition game)
        {
            bool running=game.enabled;
            game.enabled=false;
            double latitude=game.Latitude,angle=game.SurfaceAngle,altitude=game.Altitude;
            var spent=new double[2];
            var posed=new double[2];
            using(var bare=new Bare())
            for(int kind=0;kind<2;kind++)
            {
                using var field=new FaunaField(game);
                var (x,z)=kind==1?Crag(0,3):Lawn(0,3);
                OceanWorld.TryFloor(x,z,out float ground);
                game.Local.ManualEntry((x+70)/OceanWorld.Radius,z/OceanWorld.Radius,ground+90,Vector3.zero);
                if(kind==1) field.Climbers(x,z,14,21); else field.Flock(x,z,14,21);
                int size=field.Count;
                var build=FaunaBuild.All[kind==1?FaunaKinds.Ledgehorn:FaunaKinds.Reedhart];
                using var rig=new FaunaRig(build);
                rig.MeshAt(0);
                var poser=build.Pose?.Invoke(rig.Skeleton,build,7)??new FaunaMotion(rig.Skeleton,build,7);
                var rows=new Vector4[rig.Skeleton.Length*3];
                var watch=new System.Diagnostics.Stopwatch();
                for(int k=0;k<2400;k++)
                {
                    for(int i=field.Count-1;i>=0;i--) if(field[i].Herd!=21) field.Dismiss(i);
                    BinarySystem.Advance(1/30.0);
                    if(k==300) watch.Restart();
                    if(k>=300) watch.Start();
                    field.Tick(1/30f,false);
                    watch.Stop();
                    if(k%600==0) yield return null;
                }
                spent[kind]=watch.Elapsed.TotalMilliseconds/2100*14/size;
                var p=field[0];
                watch.Restart();
                for(int k=0;k<14000;k++) { p.Phase+=.1f; poser.Advance(in p,k/60f); poser.Write(rows); }
                posed[kind]=watch.Elapsed.TotalMilliseconds/1000;
            }
            Check(spent[1]+posed[1]<=1.10*(spent[0]+posed[0]),
                $"14 climbers take {spent[1]:F2} ms to think and walk and {posed[1]:F2} ms to pose, 14 Reedharts {spent[0]:F2} and {posed[0]:F2} ms, a ratio of {(spent[1]+posed[1])/(spent[0]+posed[0]):F2}");
            game.Local.ManualEntry(latitude,angle,altitude,Vector3.zero);
            game.enabled=running;
        }

        // Meadow with room for a town.
        static (double east,double north) Lawn(int world,uint seed)
        {
            var random=new System.Random((int)seed+world*104729);
            for(int trial=0;trial<200000;trial++)
            {
                if(corners.Count>200000) corners.Clear();
                double x=(random.NextDouble()-.5)*1.4*OceanWorld.Radius,z=(random.NextDouble()-.5)*2*Math.PI*OceanWorld.Radius;
                bool good=true;
                for(int i=-3;i<=3 && good;i++)
                for(int j=-3;j<=3 && good;j++)
                    good=OceanWorld.TryFloor(x+i*18,z+j*18,out float y) && y>3 && FaunaField.Steepness(x+i*18,z+j*18)<16;
                if(good) return (x,z);
            }
            throw new InvalidOperationException("No lawn on world "+world);
        }

        // One town through a quiet hour, two alarms and the way back.
        [EcologyCheck]
        static IEnumerator Colony(Expedition game)
        {
            bool running=game.enabled;
            game.enabled=false;
            double latitude=game.Latitude,angle=game.SurfaceAngle,altitude=game.Altitude;
            var build=FaunaBuild.All[FaunaKinds.Stonepip];
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            var reel=PipMotion.Of(bones);
            string[] watched={"head","tail4","frontHoofL","rearHoofR"};
            var rest=Array.ConvertAll(watched,w=>Array.Find(bones,b=>b.Name==w).Pivot);
            using(var bare=new Bare())
            {
                const float tick=1f/60;
                // Early in the season of births, so that there are litters too.
                while(LifeClock.Season(0x7f,LifeClock.Now,out float through)!=LifeSeason.Birth || through>.2f) BinarySystem.Advance(60);
                double x=0,z=0;
                for(uint seed=2;seed<60;seed++)
                {
                    (x,z)=Lawn(0,seed);
                    game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,90,Vector3.zero);
                    if(SolarSystem.Observe(game).Direction.y>.4f) break;
                }
                OceanWorld.TryFloor(x,z,out float ground);
                // The ship stands 60 m off, or flies as it is told.
                (double e,double n,float y,float power) ship=(x+60,z,ground+2.5f,0);
                using var early=new FaunaField(game);
                using var late=new FaunaField(game);
                var site=new LifeSite {East=x,North=z,Height=ground};
                void Go(FaunaField field,float dt) => field.Colonies.Tick(null,dt,false,ship.e,ship.n,ship.y,x+60,z,Quaternion.identity,ship.power,false,default);
                early.Colonies.Settle(site);
                Go(early,.01f);
                early.Colonies.Settle(site);
                Go(early,.9f);
                Check(early.Colonies.Count==1,"a town is laid out where its site is");
                var town=early.Colonies[0];
                int young=0;
                for(int i=0;i<town.pips;i++) if(town.pip[i].litter>0) young++;
                bool sized=young>=6 && young%6==0 && town.burrows is >=4 and <=12 && town.holes>=town.burrows*2 && town.holes<=60 && town.pips is >=15 and <=60;
                float farthest=0,step=0,jolt=0;
                int up=0,down=0,seen=0;
                var last=new Vector2[ColonyField.Most];
                var joints=new Vector3[ColonyField.Most*watched.Length];
                string part="";
                void Look(bool measure)
                {
                    for(int i=0;i<town.pips;i++)
                    {
                        ref var p=ref town.pip[i];
                        float near=float.MaxValue;
                        for(int h=0;h<town.holes;h++) near=Mathf.Min(near,(town.hole[h]-p.at).magnitude);
                        farthest=Mathf.Max(farthest,near);
                        if(measure && p.sink<.99f) step=Mathf.Max(step,(p.at-last[i]).magnitude);
                        last[i]=p.at;
                        ColonyField.Pose(town,in p,reel);
                        var way=Quaternion.AngleAxis(p.heading*Mathf.Rad2Deg,Vector3.up);
                        for(int k=0;k<watched.Length;k++)
                        {
                            var at=new Vector3(0,-.28f*p.sink*p.scale*4,0)+way*(reel.Posed(watched[k],rest[k])*p.scale);
                            float d=(at-joints[i*watched.Length+k]).magnitude;
                            // Against the body, which has its own limit above.
                            if(measure && p.sink<.9f && d>jolt) (jolt,part)=(d,$"{watched[k]} of {i}, {p.mode} rise {p.rise:F2} sink {p.sink:F2} moving {p.moves}");
                            joints[i*watched.Length+k]=at;
                        }
                        reel.Write(new Vector4[bones.Length*3]);
                        seen++;
                        if(p.sink>=1) down++; else if(p.rise>.9f) up++;
                    }
                }
                Look(false);
                for(int k=0;k<60*240;k++) { BinarySystem.Advance(tick); Go(early,tick); Look(true); if(k%900==0) yield return null; }
                Check(sized && farthest<=25 && step<.12f && jolt<.10f && up>0 && down>0,
                    $"{town.pips} pips, {young} of them young, in {town.burrows} burrows with {town.holes} holes: never more than {farthest:F1} m from a hole, {step*100:F0} cm in a step, a joint {jolt*100:F0} cm against the body ({part}). {100f*up/seen:F0} percent upright, {100f*down/seen:F0} percent underground");

                // Somebody who arrives four minutes later sees the same thing.
                late.Colonies.Settle(site);
                Go(late,.01f);
                late.Colonies.Settle(site);
                Go(late,1e-4f);
                for(int k=0;k<3 && late.Colonies.Count==0;k++) Go(late,.9f);
                Go(early,1e-4f);
                Go(late,1e-4f);
                float differ=0;
                for(int i=0;i<town.pips;i++) differ=Mathf.Max(differ,(late.Colonies[0].pip[i].at-town.pip[i].at).magnitude+Mathf.Abs(late.Colonies[0].pip[i].sink-town.pip[i].sink));
                Check(late.Colonies[0].pips==town.pips && differ<.001f,$"a town entered late agrees with one watched for four minutes to {differ*1000:F2} mm");

                // The ship comes over low.
                int calls=early.Colonies.Calls;
                ship=(x+30,z,ground+45,20);
                float gone=0;
                for(int k=0;k<600 && gone==0;k++)
                {
                    BinarySystem.Advance(tick); Go(early,tick); Look(true);
                    int above=0;
                    for(int i=0;i<town.pips;i++) if(town.pip[i].sink<1) above++;
                    if(above==0) gone=(k+1)*tick;
                }
                Check(gone is >0 and <=4 && early.Colonies.Calls==calls+1,$"a low ship empties the town in {gone:F1} s after one whistle");
                ship=(x+60,z,ground+2.5f,0);
                float first=0,half=0;
                int most=0,before=0;
                for(int k=0;k<60*150;k++)
                {
                    BinarySystem.Advance(tick); Go(early,tick); Look(true);
                    int above=0;
                    for(int i=0;i<town.pips;i++) if(town.pip[i].mode is not (ColonyField.Mode.Under or ColonyField.Mode.Bolting)) above++;
                    most=Mathf.Max(most,above-before);
                    before=above;
                    if(first==0 && above>0) first=(k+1)*tick;
                    if(half==0 && above>town.pips/2) half=(k+1)*tick;
                    if(k%900==0) yield return null;
                }
                Check(first is >30 and <60 && half is >45 and <130 && most==1,$"the first nose shows after {first:F0} s, half the town is out after {half:F0} s, never two at once");

                // A hunter walks past, and every face follows it.
                int faces=0,wrong=0;
                calls=early.Colonies.Calls;
                for(int k=0;k<60*30;k++)
                {
                    float t=k*tick;
                    var hunter=new Vector2(-46+3.0f*t,town.reach+24);
                    BinarySystem.Advance(tick);
                    while(early.Count>0) early.Dismiss();
                    early.Prowl(x+hunter.x,z+hunter.y);
                    Go(early,tick);
                    Look(true);
                    if(t is <8 or >22 || !town.ground) continue;
                    for(int i=0;i<town.pips;i++)
                    {
                        var p=town.pip[i];
                        if(p.mode!=ColonyField.Mode.Upright || p.rise<.95f) continue;
                        var to=hunter-p.at;
                        if(Mathf.Abs(Mathf.DeltaAngle(p.heading*Mathf.Rad2Deg,Mathf.Atan2(to.x,to.y)*Mathf.Rad2Deg))>12) wrong++;
                        faces++;
                    }
                }
                Check(faces>8000 && wrong<.05f*faces && early.Colonies.Calls==calls+1,$"a hunter at 24 m draws {faces/(60*14f):F0} upright faces, {1-wrong/(float)faces:P0} of the time within 12 degrees of it, after one run of chirps");
                Check(jolt<.10f,$"no joint moves more than {jolt*100:F0} cm against the body in a frame through both alarms, {part}");

                // Sixty animals must cost next to nothing.
                while(early.Count>0) early.Dismiss();
                for(int k=0;k<60;k++) Go(early,tick);
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                var watch=System.Diagnostics.Stopwatch.StartNew();
                const int rounds=3000;
                for(int k=0;k<rounds;k++) { BinarySystem.Advance(tick); Go(early,tick); }
                double mind=watch.Elapsed.TotalMilliseconds/rounds;
                bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
                var rows=new Vector4[bones.Length*3];
                watch.Restart();
                for(int k=0;k<rounds;k++) for(int i=0;i<town.pips;i++) { ColonyField.Pose(town,in town.pip[i],reel); reel.Write(rows); }
                double body=watch.Elapsed.TotalMilliseconds/rounds;
                Check(bytes<2048,$"{town.pips} pips think in {mind*1000:F0} us and are posed in {body*1000:F0} us a frame in the editor, with {bytes/(double)rounds:F1} bytes a frame");
            }
            game.Local.ManualEntry(latitude,angle,altitude,Vector3.zero);
            game.enabled=running;
        }
    }
}
#endif
