#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;
using Object=UnityEngine.Object;
using Kind=Heliopause.GroundBed.Kind;

namespace Heliopause
{
    // Tyre tracks and boot prints on every kind of ground. Copied beside the
    // runtime by Look/render.sh. HELIOPAUSE_LOOK_VIEWS=rut-checks measures
    // them, rut-cost times them, rut-ride rides through the game, rut-beds
    // photographs them, rut-turns goes the awkward ways, rut-weather rains on
    // them and rut-drive looks back along a drive.
    public static partial class RutChecks
    {
        static Expedition game;
        static string only;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Func<int,IEnumerator> frames;

        static bool Wanted(string label) => Array.IndexOf(only.Split(','),label)>=0;
        static double East => game.Latitude*OceanWorld.Radius;
        static double North => game.SurfaceAngle*OceanWorld.Radius;

        static void Require(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException("Track check failed: "+label);
            Debug.Log("LOOK rut PASS "+label);
        }

        static void Log(FormattableString text) => Debug.Log("LOOK rut "+FormattableString.Invariant(text));

        public static IEnumerator Run(Expedition owner,string views,Func<string,Vector3,Vector3,float,IEnumerator> photograph,Func<int,IEnumerator> wait)
        {
            (game,only,shot,frames)=(owner,views,photograph,wait);
            game.GetComponent<CharacterController>().enabled=false;
            if(Wanted("rut-wide") || Wanted("rut-checks")) Wide();
            if(Wanted("rut-checks")) yield return Checks();
            if(Wanted("rut-checks") || Wanted("rut-ride")) yield return Ride();
            if(Wanted("rut-cost")) yield return Costs();
            if(only.Contains("rut-bed")) yield return Beds();
            if(Wanted("rut-drive")) yield return Drive();
            if(Wanted("rut-survey")) yield return Survey();
            if(Wanted("rut-turns")) yield return Turns();
            if(Wanted("rut-weather")) yield return Weather();
            if(only.StartsWith("crush",StringComparison.Ordinal)) yield return Crush();
            if(only.StartsWith("dent",StringComparison.Ordinal)) yield return Dents();
        }

        static IEnumerator Park(LandingSite site)
        {
            game.enabled=false;
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear sky unavailable");
            game.enabled=true;
            yield return frames(50);
        }

        static IEnumerator Arrive(int world,uint seed)
        {
            OceanWorld.World=world;
            yield return Park(LandingSite.Find(seed));
        }

        // Highest terrain under a point of the ship frame.
        static readonly RaycastHit[] hits=new RaycastHit[16];
        static bool Find(float x,float z,out RaycastHit ground)
        {
            ground=default;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var at=Quaternion.Inverse(game.Rotation)*new Vector3(x,40,z);
            int n=Physics.RaycastNonAlloc(at,-up,hits,90,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;
            for(int i=0;i<n;i++)
                if(GroundBed.Terrain(hits[i].collider) && hits[i].distance<nearest) nearest=(ground=hits[i]).distance;
            return nearest<90;
        }

        static Quaternion Level => Quaternion.Inverse(game.Rotation);

        // The vehicle's own steering geometry, on terrain that carries it.
        sealed class Rig
        {
            internal Vector2 rear;
            internal float yaw,steer,speed,throttle,cargo,lift,dt=1f/60;
            internal long ticks;
            internal int steps,slot;
            internal Vector3 clear;
            internal Vector3 Position { get; private set; }
            internal Quaternion Rotation { get; private set; }

            internal Rig(Vector2 centre,float degrees)
            {
                yaw=degrees;
                rear=centre-Ahead*TrikeModel.HalfBase;
            }

            internal Vector2 Ahead => new(Mathf.Sin(yaw*Mathf.Deg2Rad),Mathf.Cos(yaw*Mathf.Deg2Rad));

            internal bool Go(float pace,float bar,float seconds)
            {
                for(int i=Mathf.RoundToInt(seconds/dt);i>0;i--)
                {
                    bool braking=Mathf.Abs(pace)<Mathf.Abs(speed) || pace*speed<0;
                    throttle=braking || pace==0?0:Mathf.Sign(pace);
                    speed=Mathf.MoveTowards(speed,pace,(braking?11:4.2f)*dt);
                    steer=Mathf.MoveTowards(steer,bar,145*dt);
                    yaw+=speed*dt*Mathf.Tan(steer*Mathf.Deg2Rad)/(2*TrikeModel.HalfBase)*Mathf.Rad2Deg;
                    rear+=Ahead*(speed*dt);
                    if(!Tick()) return false;
                }
                return true;
            }

            bool Tick()
            {
                Vector2 side=new(Ahead.y,-Ahead.x), nose=rear+Ahead*(2*TrikeModel.HalfBase);
                if(!Find(nose.x,nose.y,out var a) || !Find(rear.x-side.x*TrikeModel.HalfTrack,rear.y-side.y*TrikeModel.HalfTrack,out var b) ||
                    !Find(rear.x+side.x*TrikeModel.HalfTrack,rear.y+side.y*TrikeModel.HalfTrack,out var c)) return false;
                var axle=(b.point+c.point)*.5f;
                var heading=a.point-axle;
                Rotation=Quaternion.LookRotation(heading,Vector3.Cross(heading,c.point-b.point));
                Position=(a.point+axle)*.5f;
                long start=Stopwatch.GetTimestamp();
                Footprints.Roll(game,slot,new RollingGear(Position+Level*Vector3.up*lift,Rotation,steer,throttle,cargo,clear),dt);
                ticks+=Stopwatch.GetTimestamp()-start;
                steps++;
                return true;
            }
        }

        static Vector3 On(Vector2 p,float up=0) => Find(p.x,p.y,out var hit)?hit.point+Level*Vector3.up*up:
            throw new InvalidOperationException("No ground at "+p);

        static GroundBed Bed(double x,double z,out float y,out Vector3 normal)
        {
            y=OceanWorld.Height(x,z);
            normal=new Vector3(OceanWorld.Height(x-2,z)-OceanWorld.Height(x+2,z),4,OceanWorld.Height(x,z-2)-OceanWorld.Height(x,z+2)).normalized;
            return GroundBed.Of(Habitat.Sample(x,z,y,normal));
        }

        // Search a world for a clearing of one kind of ground beside a landing.
        internal static bool Seek(int world,Kind kind,out LandingSite site,out Vector2 stand)
        {
            OceanWorld.World=world;
            var random=new System.Random(31+(int)kind);
            site=default;
            stand=default;
            float best=0;
            LandingSite home=default;
            Vector2 spot=default;
            for(int k=0,found=0;k<400000 && found<24;k++)
            {
                double x=Math.Round((random.NextDouble()-.5)*100000)*4,z=Math.Round((random.NextDouble()-.5)*100000)*4;
                var bed=Bed(x,z,out float y,out var normal);
                if(bed.Surface!=kind || y<3 || normal.y<.985f) continue;
                int same=0;
                for(int i=-3;i<=3;i++)
                for(int j=-3;j<=3;j++)
                    if(Bed(x+i*2,z+j*2,out _,out _).Surface==kind) same++;
                if(same<=best) continue;
                for(int t=0;t<40;t++)
                {
                    int a=(int)x+4*random.Next(-16,17),b=(int)z+4*random.Next(-16,17);
                    if((a-x)*(a-x)+(b-z)*(b-z)<30*30 || !LandingSite.Survey(world,a,b,OceanWorld.Height(a,b),out var near,out _)) continue;
                    (best,home,spot)=(same,near,new((float)(x-a),(float)(z-b)));
                    found++;
                    break;
                }
            }
            (site,stand)=(home,spot);
            return best>0;
        }

        // Turn the clock until the sun stands about this high over the site.
        static IEnumerator Sun(float degrees)
        {
            double best=0;
            float off=float.PositiveInfinity;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/3000)
            {
                var star=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+t);
                float error=Mathf.Abs(Mathf.Asin(star.Direction.y)*Mathf.Rad2Deg-degrees);
                if(star.Visibility>.99f && error<off) (off,best)=(error,t);
            }
            BinarySystem.Reset(BinarySystem.Time+best);
            yield return frames(8);
        }

        // Out of the picture, but near enough for the grass to grow here.
        static void Stand(Vector2 p)
        {
            game.transform.position=On(p,.05f);
            Physics.SyncTransforms();
        }

        static void Walk(Vector2 from,Vector2 way,int steps)
        {
            var side=new Vector2(way.y,-way.x);
            var ahead=Level*new Vector3(way.x,0,way.y);
            for(int i=0;i<steps;i++) Footprints.Stamp(game,On(from+way*(.72f*i)+side*(i%2==0?-.11f:.11f)),ahead,i%2==0,Level*Vector3.up,true);
        }

        // Height and packing around a point of the ground, from the map that
        // the terrain shader reads there.
        static (float low,float high,float packed,float mean) Read(Vector2 p,float reach,bool near=true)
            => Read(p,reach,near?"_TreadNear":"_TreadFar");

        static (float low,float high,float packed,float mean) Read(Vector2 p,float reach,string channel)
        {
            var map=(RenderTexture)Shader.GetGlobalTexture(channel+"Map");
            var frame=Shader.GetGlobalVector(channel);
            int r=Mathf.Max(1,Mathf.RoundToInt(reach/frame.w));
            int x=Mathf.RoundToInt(((p.x-frame.x)*frame.z+.5f)*map.width)-r, y=Mathf.RoundToInt(((p.y-frame.y)*frame.z+.5f)*map.height)-r;
            if(x<0 || y<0 || x+2*r>map.width || y+2*r>map.height) throw new InvalidOperationException($"{p} is outside the map around {frame}");
            var read=AsyncGPUReadback.Request(map,0,x,2*r,y,2*r,0,1,TextureFormat.RGFloat);
            read.WaitForCompletion();
            if(read.hasError) throw new InvalidOperationException("No height map to read");
            float low=0,high=0,packed=0,sum=0;
            var texels=read.GetData<Vector2>();
            foreach(var h in texels)
            {
                low=Mathf.Min(low,h.x);
                high=Mathf.Max(high,h.x);
                packed=Mathf.Max(packed,h.y);
                sum+=h.x;
            }
            return (low,high,packed,sum/texels.Length);
        }

        // A straight two metre track across the centre of the distant map.
        // A depth attachment alone cannot carry signed height and packing.
        static void Wide()
        {
            using var tracks=new Footprints.Ruts();
            using var dents=new Footprints.Dents();
            using var commands=new CommandBuffer();
            int block=tracks.Open(0,0);
            for(int i=0;i<2;i++)
                tracks.Put(tracks.Add(block),0,2*i-1,0,new Footprints.Ruts.Joint {
                    press=new(.04f,1,0,.16f), slip=new(0,0,.6f,1), wear=new(0,i,1)
                });
            tracks.Upload();
            tracks.Follow(0,0);
            tracks.DrawWide(commands,dents);
            Graphics.ExecuteCommandBuffer(commands);
            tracks.Bind(0,0);
            try
            {
                var map=(RenderTexture)Shader.GetGlobalTexture("_RutWideMap");
                Require(map && map.IsCreated() && map.depth==0 && map.mipmapCount>1,"distant tracks have a colour map with mipmaps and no depth buffer");
                var (low,high,packed,_)=Read(Vector2.zero,.4f,"_RutWide");
                Log($"distant {map.graphicsFormat} low {low:F3} high {high:F3} packed {packed:F3}");
                Require(low<-.3f && high>.01f && Mathf.Abs(packed-.6f)<.01f,"distant tracks keep the floor, bank and packing");
            }
            finally { Footprints.Ruts.Unbind(); }
        }

        static Footprints Land() => game.GetComponent<Footprints>();
        static readonly double PerMicro=1e6/Stopwatch.Frequency;

        static void Materials()
        {
            GroundBed sand=new(0,.05f,.9f,.35f,0), soil=new(0,.05f,.9f,.64f,0), mud=new(0,.05f,.9f,.9f,0), snow=new(0,.1f,.6f,.5f,.72f),
                turf=new(.9f,.05f,.9f,.7f,0,0,.9f), scoured=new(0,.1f,.1f,.6f,0,.8f), gravel=new(0,.3f,.2f,.5f,0), scree=new(0,.7f,.1f,.5f,0), rock=new(0,1,0,.5f,0);
            Require(sand.Surface==Kind.Sand && soil.Surface==Kind.Soil && mud.Surface==Kind.Mud && snow.Surface==Kind.Snow && turf.Surface==Kind.Grass &&
                gravel.Surface==Kind.Gravel && scree.Surface==Kind.Scree && rock.Surface==Kind.Rock,"every kind of ground has a name");
            Require(sand.Give>mud.Give && mud.Give>soil.Give && snow.Give>.8f && soil.Give>2*gravel.Give && gravel.Give>2*scree.Give && scree.Give>0 && rock.Give==0 &&
                turf.Give<.5f*soil.Give,FormattableString.Invariant($"give falls from sand {sand.Give:F2}, mud {mud.Give:F2}, snow {snow.Give:F2} and soil {soil.Give:F2} to gravel {gravel.Give:F2}, turf {turf.Give:F2}, scree {scree.Give:F2} and rock {rock.Give:F2}"));
            Require(scoured.Give<.7f*soil.Give && scoured.Give>1.3f*gravel.Give && scoured.Crisp>gravel.Crisp && Mathf.Abs(new GroundBed(0,.05f,.9f,.64f,0,0,.5f).Give-soil.Give)<.01f,
                "wind packed dirt takes a tread at half the depth, and thin green paint without blades hides ordinary soil");
            Require(mud.Crisp>soil.Crisp && soil.Crisp>.7f && snow.Crisp>.7f && sand.Crisp<.2f && gravel.Stones>.7f && scree.Stones>.9f,"mud, soil and snow keep the tread, sand and stones do not");
            // Sound and depth come from one bed. No combination may name rock
            // and take a rut, or name loose ground and take none.
            var random=new System.Random(9);
            float Unit() => (float)random.NextDouble();
            for(int i=0;i<200000;i++)
            {
                // Habitat paints no more grass than the rock leaves room for.
                float ledge=Unit(), paint=Mathf.Max(ledge,Unit()), green=Unit()*(1-paint);
                var bed=new GroundBed(green*Unit(),ledge,Unit(),1.2f*Unit(),Unit(),paint-ledge,green);
                bool agrees=bed.Give is >=0 and <=1 && bed.Surface switch
                {
                    Kind.Rock => bed.Give<.30f && bed.Stones+bed.Give>0,
                    Kind.Snow or Kind.Sand or Kind.Soil or Kind.Mud => bed.Give>.20f,
                    Kind.Gravel => bed.Give>.08f,
                    Kind.Grass => bed.Give>.02f,
                    _ => true
                };
                if(!agrees) throw new InvalidOperationException($"{bed.Surface} gives {bed.Give}");
            }
            Require(true,"200000 mixtures sound as deep as they look");
            Vector3 still=Footprints.Rolling.Load(0,0,0), braking=Footprints.Rolling.Load(0,-.5f,0), hauling=Footprints.Rolling.Load(80,0,0), right=Footprints.Rolling.Load(0,0,.3f);
            Require(Mathf.Abs(still.x+still.y+still.z-414)<.01f && braking.x>still.x+30 && hauling.y>still.y+20 && right.y>right.z+20,
                FormattableString.Invariant($"{still.x:F0} kg on the front and {still.y:F0} on each rear, {braking.x:F0} on the front under braking, {hauling.y:F0} on each rear with a case"));
        }

        static IEnumerator Checks()
        {
            Materials();
            var depths=new Dictionary<Kind,float>();
            var boots=new Dictionary<Kind,float>();
            foreach(var (world,kind) in new[]{(0,Kind.Scree),(0,Kind.Rock),(1,Kind.Gravel),(3,Kind.Snow),(0,Kind.Soil),(0,Kind.Mud),(1,Kind.Sand)})
            {
                if(!Seek(world,kind,out var site,out var stand)) throw new InvalidOperationException($"No {kind}");
                yield return Park(site);
                game.enabled=false;
                Stand(stand);
                game.eyes.transform.position=On(stand,1.6f);
                var rig=new Rig(stand,30);
                rig.rear-=rig.Ahead*(2.5f+TrikeModel.HalfBase);
                rig.speed=2;
                Require(rig.Go(2,0,1.25f),$"{kind} carries the wheels");
                depths[kind]=Land().Vehicle(0).Depth(0);
                rig.Go(2,0,.2f);
                var side=new Vector2(rig.Ahead.y,-rig.Ahead.x);
                boots[kind]=Footprints.Stamp(game,On(stand+side*1.5f),Level*new Vector3(rig.Ahead.x,0,rig.Ahead.y),true,Level*Vector3.up,true);
                yield return frames(4);
                var (low,high,packed,mean)=Read(stand,.22f);
                Log($"{kind}: tyre {1000*depths[kind]:F1} mm, boot {1000*boots[kind]:F1} mm, map {1000*low:F1} to {1000*high:F1} mm, packed {packed:F2}");
                if(kind==Kind.Rock) Require(low==0 && high==0 && packed==0,"bare rock keeps no mark in the map");
                else Require(-low>.55f*depths[kind] && -low<1.5f*depths[kind]+.002f && high>.04f*depths[kind] && high<.6f*depths[kind],$"{kind} has a floor, a wall and a bank");
            }
            foreach(var d in new[]{depths,boots})
                Require(d[Kind.Sand]>d[Kind.Soil] && d[Kind.Mud]>d[Kind.Gravel] && d[Kind.Soil]>d[Kind.Gravel] && d[Kind.Snow]>d[Kind.Gravel] &&
                    d[Kind.Gravel]>2*d[Kind.Scree] && d[Kind.Scree]>0 && d[Kind.Rock]==0,
                    (d==depths?"tyres":"boots")+" sink deepest in sand, less in gravel, hardly in gravelly rock and never in rock");

            // From here on in the open sand of the last site.
            var land=Land();
            var tracks=land.Tracks;
            var centre=new Vector2((game.Rotation*game.transform.position).x,(game.Rotation*game.transform.position).z);
            var air=new Rig(centre+new Vector2(3,0),0){clear=Vector3.one*.05f};
            int version=tracks.Version;
            air.Go(3,0,.5f);
            air.clear=Vector3.zero;
            air.lift=.4f;
            air.Go(3,0,.5f);
            Require(tracks.Version==version,"tyres in the air leave nothing");
            for(int i=0;i<40;i++)
                Footprints.Roll(game,2,new RollingGear(new Vector3(-1.1f,TrikeModel.Deck,-13-.05f*i),Quaternion.Euler(0,180,0),0,1,0),1f/60);
            Require(tracks.Version==version,"the cargo deck takes no track");

            // Settle once, then stand for ten seconds.
            var parked=new Rig(centre+new Vector2(-3,-1),0);
            parked.Go(2,0,.8f);
            parked.Go(0,0,.4f);
            float before=land.Vehicle(0).Depth(1);
            parked.Go(0,0,.6f);
            float sunk=land.Vehicle(0).Depth(1);
            version=tracks.Version;
            parked.Go(0,0,10);
            Require(sunk>before && sunk<1.6f*before && tracks.Version==version && land.Vehicle(0).Depth(1)==sunk,
                $"a parked trike settles from {1000*before:F1} mm under braking to {1000*sunk:F1} mm once and digs no further");

            // Out and back along one line, beside a single pass.
            var once=new Rig(centre+new Vector2(2,-1.6f),0){speed=2};
            once.Go(2,0,1.4f);
            var twice=new Rig(centre+new Vector2(-.6f,-1.6f),0){speed=2};
            twice.Go(2,0,1.4f);
            twice.Go(-2,0,1.4f);
            yield return frames(4);
            var single=Read(centre+new Vector2(2,-.7f),.2f);
            var merged=Read(centre+new Vector2(-.6f,-.7f),.2f);
            Require(merged.low>1.3f*single.low && merged.high<1.35f*single.high && merged.mean<.6f*single.mean,
                $"backing over a track leaves {1000*merged.low:F0} to {1000*merged.high:F0} mm, one pass {1000*single.low:F0} to {1000*single.high:F0} mm");

            // The maps are redrawn around the walker. The ground must not notice.
            var still=Read(centre+new Vector2(2,-.7f),.2f);
            game.eyes.transform.position=On(centre+new Vector2(1.6f,-1.2f),1.6f);
            yield return frames(3);
            var moved=Read(centre+new Vector2(2,-.7f),.2f);
            Require(Mathf.Abs(still.low-moved.low)<1e-4f && Mathf.Abs(still.mean-moved.mean)<1e-5f,"tracks stay where they are when the map moves");

            // Boot prints before the long drive.
            for(int i=0;i<12;i++) Footprints.Stamp(game,On(centre+new Vector2(-3+.4f*i,3.4f)),Level*Vector3.right,i%2==0,Level*Vector3.up,true);
            int prints=land.Count;
            foreach(float rate in new[]{20f,60f})
            {
                var fast=new Rig(centre+new Vector2(rate==20?6:9,-15),0){speed=9,dt=1/rate};
                float start=fast.rear.y;
                fast.Go(9,0,3);
                yield return frames(8);
                int gaps=0,points=0;
                for(float z=start+.5f;z<fast.rear.y-.5f;z+=.1f)
                {
                    if(Mathf.Abs(z-centre.y)>19) continue;
                    points++;
                    var spot=new Vector2(fast.rear.x+TrikeModel.HalfTrack,z);
                    Find(spot.x,spot.y,out var under);
                    if(GroundBed.Read(game,under).Give>.3f && Read(spot,.03f,false).low>-.004f) gaps++;
                }
                Require(points>150 && gaps==0,$"{points} points along a run at 9 m/s and {rate} frames a second show no gap");
            }

            // Five kilometres in a figure that covers itself many times.
            var tour=new Rig(centre+new Vector2(0,8),90){speed=9};
            tour.Go(9,9,3);
            tour.ticks=tour.steps=0;
            long heap=GC.GetAllocatedBytesForCurrentThread();
            tour.Go(9,9,270);
            tour.Go(9,-9,270);
            heap=GC.GetAllocatedBytesForCurrentThread()-heap;
            Log($"{tour.steps*.15f:F0} m, {tracks.Count} of {Footprints.Ruts.Blocks*Footprints.Ruts.Span} joints in {Footprints.Ruts.Bytes/1024} KB, {tour.ticks*PerMicro/tour.steps:F1} us a frame for three wheels");
            Require(tracks.Count<=Footprints.Ruts.Blocks*Footprints.Ruts.Span && heap==0,$"{heap} bytes allocated in {tour.steps} frames of driving, within a fixed ring of joints");
            Require(land.Count==prints,"boot prints outlast five kilometres of wheel tracks");

            // Loops beside an old track must not wipe it, near or far.
            var yard=centre+new Vector2(-12,-14);
            game.eyes.transform.position=On(yard+new Vector2(-1.2f,0),1.6f);
            new Rig(yard-new Vector2(0,3),0){speed=3}.Go(3,0,2);
            yield return frames(4);
            Require(Read(yard,.05f).low<-.02f && Read(yard,.05f,false).low<-.02f,"both maps hold the first track");
            new Rig(yard+new Vector2(1.6f,0),0){speed=6}.Go(6,17.6f,100);
            game.eyes.transform.position=On(yard+new Vector2(-1.2f,1.2f),1.6f);
            yield return frames(12);
            Require(Read(yard,.05f).low<-.02f && Read(yard,.05f,false).low<-.02f,"600 m of loops beside a track leave it in both maps");

            // Ground that is turned over takes its marks with it, and only there.
            var away=yard+new Vector2(0,-14);
            new Rig(away-new Vector2(3,0),90){speed=3}.Go(3,0,2);
            yield return frames(12);
            float kept=Read(away,.05f,false).low;
            ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,game.Latitude*OceanWorld.Radius+yard.x,
                game.SurfaceAngle*OceanWorld.Radius+yard.y,1,2,Vector2.up,0,1,.1f,.6f));
            for(float until=Time.time+4;Time.time<until;)
            {
                game.weather.Simulate(game,.0001f);
                yield return frames(1);
            }
            float left=Read(yard,.05f).low, beside=Read(away,.05f,false).low;
            Require(left>-.004f && kept<-.02f && beside<.8f*kept,$"a hole dug through a track leaves {-1000*left:F0} mm of it, and {-1000*beside:F0} of {-1000*kept:F0} mm beyond the hole");
            // So does ground that a cutter takes away.
            double e=game.Latitude*OceanWorld.Radius+away.x, n=game.SurfaceAngle*OceanWorld.Radius+away.y;
            Require(GroundLedger.Submit(new GroundChange(GroundKind.Dig,e,OceanWorld.Height(e,n)-.2,n,default,.6f)),"a cutter bites into the other track");
            for(float until=Time.time+6;Time.time<until;)
            {
                game.weather.Simulate(game,.0001f);
                yield return frames(1);
            }
            left=Read(away,.05f,false).low;
            beside=Read(away+new Vector2(2.7f,0),.05f,false).low;
            Require(left>-.004f && beside<-.02f,$"a cutter leaves {-1000*left:F0} mm of the track in its pit, and {-1000*beside:F0} mm beside it");
            ImpactField.Reset();

            // Drawing allocates nothing either.
            var update=(Action)typeof(Footprints).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).CreateDelegate(typeof(Action),land);
            var rolled=typeof(Footprints).GetField("rolled",BindingFlags.Instance|BindingFlags.NonPublic);
            object yes=true;
            for(int i=0;i<4;i++) { rolled.SetValue(land,yes); update(); }
            heap=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<60;i++) { rolled.SetValue(land,yes); update(); }
            heap=GC.GetAllocatedBytesForCurrentThread()-heap;
            Require(heap==0,$"{heap} bytes allocated by 60 redraws");

            // Seen from the side, a passing crewmate's track reaches its wheels.
            Time.captureFramerate=60;
            game.eyes.transform.position=On(centre+new Vector2(0,0),1.6f);
            var mate=new Rig(centre+new Vector2(12,-16),0){speed=9,slot=2};
            float trail=0;
            for(int i=0;i<150;i++)
            {
                mate.Go(9,0,1f/60);
                yield return frames(1);
                if(i<30) continue;
                float gap=0;
                for(;gap<3;gap+=.1f) if(Read(mate.rear-mate.Ahead*gap+new Vector2(TrikeModel.HalfTrack,0),.03f,false).low<-.01f) break;
                trail=Mathf.Max(trail,gap);
            }
            Time.captureFramerate=0;
            Require(trail<.45f,FormattableString.Invariant($"a passing crewmate's track ends {trail:F1} m or less behind the axle"));

            // A crewmate's trike crosses the rider's own fresh track.
            var mine=new Rig(centre+new Vector2(-12,0),0){speed=3};
            var other=new Rig(centre+new Vector2(-14,2),90){speed=3,slot=3};
            for(int i=0;i<80;i++)
            {
                mine.Go(3,0,1f/60);
                other.Go(3,0,1f/60);
            }
            Stand(centre+new Vector2(-12,0));
            game.eyes.transform.position=On(centre+new Vector2(-12,1),1.6f);
            yield return frames(6);
            Require(land.Vehicle(0).Depth(0)>.02f && land.Vehicle(3).Depth(0)>.02f && Read(centre+new Vector2(-12,3.2f),.1f).low<-.02f &&
                Read(centre+new Vector2(-12.6f,2),.1f).low<-.02f,"two trikes draw their own tracks at once");

            game.enabled=true;
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        // The rider's own path through the game: mount, power, throttle, brake.
        static IEnumerator Ride()
        {
            if(!Seek(1,Kind.Sand,out var site,out var stand)) throw new InvalidOperationException("No sand");
            yield return Park(site);
            var rig=new Rig(stand,20);
            game.enabled=false;
            rig.Go(1,0,.05f);
            var trike=game.Trike;
            trike.Root.SetPositionAndRotation(rig.Position,rig.Rotation);
            Stand(new Vector2(rig.rear.x,rig.rear.y)-rig.Ahead);
            game.eyes.transform.position=rig.Position+rig.Rotation*new Vector3(1.4f,1.3f,0);
            game.eyes.transform.LookAt(rig.Position+rig.Rotation*new Vector3(0,.6f,0));
            Physics.SyncTransforms();
            game.Mount(trike);
            game.enabled=true;
            Require(trike.Riding,"the rider mounts on open sand");
            Time.captureFramerate=60;
            yield return frames(3);
            Press(Key.I);
            yield return frames(1);
            Press();
            var land=Land();
            int before=land?land.Tracks.Version:0;
            var from=trike.Root.position;
            Press(Key.W);
            yield return frames(120);
            Press(Key.W,Key.D);
            yield return frames(25);
            land=Land();
            float run=(trike.Root.position-from).magnitude, depth=land.Vehicle(0).Depth(0);
            Require(run>8 && land.Tracks.Version>before+200 && depth>.02f,FormattableString.Invariant($"{run:F1} m under throttle presses a track {1000*depth:F0} mm deep"));
            Press(Key.Space);
            yield return frames(8);
            float slide=land.Vehicle(0).Smear(1);
            yield return frames(60);
            Time.captureFramerate=0;
            Require(slide>.5f && land.Vehicle(0).Smear(1)<.05f,FormattableString.Invariant($"a hard stop drags the tyres, smear {slide:F2}"));
            yield return shot("rut-ride",trike.Root.TransformPoint(-1.9f,1.7f,1.7f),trike.Root.TransformPoint(.3f,0,-2.6f),62);
            yield return shot("rut-ride-side",trike.Root.TransformPoint(2.3f,1.2f,-1.6f),trike.Root.TransformPoint(0,.1f,-.6f),58);
            Press();
        }

        // Redraw one map many times and wait for the last texel. The best of
        // many tries is the cost without whatever else uses the machine.
        static IEnumerator Costs()
        {
            if(!Seek(1,Kind.Sand,out var site,out var stand)) throw new InvalidOperationException("No sand");
            yield return Park(site);
            game.enabled=false;
            Stand(stand);
            var rig=new Rig(stand,20){speed=9};
            rig.Go(9,0,.1f);
            game.eyes.transform.position=rig.Position+Vector3.up*1.6f;
            yield return frames(3);
            Cost("an untouched site");
            for(int i=0;i<12;i++) rig.Go(9,i%2==0?3:-3,.5f);
            game.eyes.transform.position=rig.Position+Vector3.up*1.6f;
            yield return frames(3);
            Cost("the end of a 54 m run");
            rig.Go(9,9,300);
            game.eyes.transform.position=rig.Position+Vector3.up*1.6f;
            yield return frames(3);
            Cost("a ring driven eighty times");
            game.enabled=true;
        }

        static void Cost(string label)
        {
            const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
            const int Repeats=24;
            var land=Land();
            FieldInfo Field(string name) => typeof(Footprints).GetField(name,Hidden);
            var update=(Action)typeof(Footprints).GetMethod("LateUpdate",Hidden).CreateDelegate(typeof(Action),land);
            foreach(var (map,texture,prepare) in new (string,string,Action)[]{
                ("near","_TreadNearMap",()=>{ Field("wait").SetValue(land,9f); Field("rolled").SetValue(land,true); }),
                ("far","_TreadFarMap",()=>{ Field("wait").SetValue(land,0f); Field("turn").SetValue(land,false); Field("farSeen").SetValue(land,-1); }),
                ("wide","_RutWideMap",()=>{ Field("wait").SetValue(land,0f); Field("turn").SetValue(land,true); Field("wideSeen").SetValue(land,-1); })})
            {
                var target=Shader.GetGlobalTexture(texture);
                void Finish() => AsyncGPUReadback.Request(target,target.mipmapCount-1).WaitForCompletion();
                double best=double.PositiveInfinity,script=double.PositiveInfinity;
                for(int trial=0;trial<40;trial++)
                {
                    Finish();
                    long start=Stopwatch.GetTimestamp();
                    for(int i=0;i<Repeats;i++) { prepare(); update(); }
                    long sent=Stopwatch.GetTimestamp();
                    Finish();
                    best=Math.Min(best,(Stopwatch.GetTimestamp()-start)*PerMicro/Repeats);
                    script=Math.Min(script,(sent-start)*PerMicro/Repeats);
                }
                Log($"cost of {label}: {map} map {best/1000:F2} ms a redraw, {script:F0} us of it script, on {SystemInfo.graphicsDeviceName}");
            }
        }

        static IEnumerator Beds()
        {
            foreach(var (world,kind) in new[]{(1,Kind.Sand),(0,Kind.Soil),(0,Kind.Mud),(1,Kind.Gravel),(0,Kind.Scree),(0,Kind.Rock),(3,Kind.Snow),(0,Kind.Grass)})
            {
                string name=kind.ToString().ToLowerInvariant();
                if(!only.Contains("rut-bed-"+name) && !Wanted("rut-beds")) continue;
                if(!Seek(world,kind,out var site,out var stand)) { Log($"no {name} found"); continue; }
                yield return Park(site);
                yield return Sun(19);
                var light=game.Rotation*-RenderSettings.sun.transform.forward;
                float across=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+62;
                var rig=new Rig(stand,across);
                var way=rig.Ahead;
                var side=new Vector2(way.y,-way.x);
                rig.rear-=way*7;
                Stand(stand-way*9);
                yield return frames(60);
                rig.Go(3.5f,0,2.1f);
                rig.Go(3.0f,-32,1.7f);
                var track=game.GetComponent<Footprints>();
                var vehicle=track.Vehicle(0);
                Walk(stand-way*3+side*.85f,way,8);
                Find(stand.x,stand.y,out var under);
                Log($"{name} {site.East:F0},{site.North:F0} stand {stand} give {GroundBed.Read(game,under).Give:F2} depth {1000*vehicle.Depth(0):F0} {1000*vehicle.Depth(1):F0} {1000*vehicle.Depth(2):F0} mm, {track.Count} prints, {track.Tracks.Count} joints");
                // The camera stands down sun so that the walls show.
                foreach(string sky in new[]{"low","high"})
                {
                    if(sky=="high") yield return Sun(62);
                    yield return shot($"rut-{name}-{sky}-near",On(stand-way*.9f+side*1.05f,.75f),On(stand+way*.15f+side*.25f),58);
                    if(kind==Kind.Grass) yield return shot($"rut-{name}-{sky}-above",On(stand-way*4,3.6f),On(stand-way*.5f),60);
                    yield return shot($"rut-{name}-{sky}",On(stand-way*3.2f+side*1.7f,1.68f),On(stand+way*.8f),62);
                }
            }
        }

        // From the ship's side of a long run at full speed, over whatever the
        // planet puts in the way.
        static IEnumerator Drive()
        {
            foreach(var (name,world,kind) in new[]{("sand",1,Kind.Sand),("soil",0,Kind.Soil),("grass",0,Kind.None)})
            {
                var stand=Vector2.zero;
                if(kind==Kind.None) yield return Arrive(world,1);
                else if(Seek(world,kind,out var site,out stand)) yield return Park(site);
                yield return Sun(24);
                var light=game.Rotation*-RenderSettings.sun.transform.forward;
                float across=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+70;
                Rig rig=null;
                float reach=0,start=kind==Kind.None?30:0;
                // The heading with the longest clear run.
                for(int k=0;k<24;k++)
                {
                    float yaw=across+(k%2==0?1:-1)*k*7.5f, run=0;
                    var way=new Vector2(Mathf.Sin(yaw*Mathf.Deg2Rad),Mathf.Cos(yaw*Mathf.Deg2Rad));
                    for(;run<120 && Find(stand.x+way.x*(start+run),stand.y+way.y*(start+run),out var hit) && hit.collider.name=="Ocean island" &&
                        GroundBed.Read(game,hit) is var bed && (kind==Kind.None ? bed.Surface!=Kind.Shallow : bed.Give>.3f) &&
                        (stand+way*(start+run)).sqrMagnitude>24*24;run+=2) {}
                    if(run>reach) (reach,rig)=(run,new Rig(stand+way*start,yaw));
                }
                for(int i=0;reach>20 && i<6;i++)
                {
                    float seconds=reach/9/6;
                    if(!rig.Go(9,i%2==0?3:-3,seconds)) break;
                    Stand(rig.rear);
                    yield return frames(2);
                }
                rig.Go(0,0,1.4f);
                Stand(rig.rear+rig.Ahead*7);
                var body=game.Trike.Root;
                body.SetPositionAndRotation(rig.Position,rig.Rotation);
                yield return frames(60);
                var side=new Vector2(rig.Ahead.y,-rig.Ahead.x);
                Log($"drive {name} {reach:F0} m, {game.GetComponent<Footprints>().Tracks.Count} joints");
                yield return shot($"rut-drive-{name}",On(rig.rear+rig.Ahead*4.2f+side*1.3f,1.9f),On(rig.rear-rig.Ahead*9),60);
                yield return shot($"rut-drive-{name}-high",On(rig.rear+rig.Ahead*5,7),On(rig.rear-rig.Ahead*24),55);
                yield return shot($"rut-drive-{name}-wheel",On(rig.rear+rig.Ahead*.6f+side*1.9f,.8f),On(rig.rear-rig.Ahead*.2f+side*.2f,.12f),52);
            }
        }

        static void Pose(Rig rig) => game.Trike.Root.SetPositionAndRotation(rig.Position,rig.Rotation);

        // Three point turn at full lock and loops both ways, then the tyres
        // where they stand, then soft ground that runs out onto rock and the
        // side of a hill.
        static IEnumerator Turns()
        {
            foreach(var kind in new[]{Kind.Sand,Kind.Soil})
            {
                string name=kind.ToString().ToLowerInvariant();
                if(!Seek(kind==Kind.Sand?1:0,kind,out var site,out var stand)) continue;
                yield return Park(site);
                yield return Sun(24);
                var rig=new Rig(stand,40);
                Stand(stand+new Vector2(6,6));
                yield return frames(60);
                rig.Go(2.5f,36,2.2f);
                rig.Go(-2,-36,2);
                var end=rig.rear;
                rig.Go(2.5f,36,2.2f);
                rig.Go(5,-28,3.4f);
                rig.Go(5,28,3.4f);
                rig.Go(0,0,1.2f);
                Pose(rig);
                yield return frames(6);
                yield return shot($"rut-turns-{name}",On(stand+new Vector2(3,-6),6),On(stand),70);
                yield return shot($"rut-turns-{name}-stand",On(stand+new Vector2(2.2f,-2.2f),1.7f),On(stand+new Vector2(-.2f,.2f)),62);
                yield return shot($"rut-turns-{name}-end",On(end+new Vector2(.9f,-1.1f),1),On(end),50);
                var side=new Vector2(rig.Ahead.y,-rig.Ahead.x);
                yield return shot($"rut-turns-{name}-rear",On(rig.rear-rig.Ahead*1.1f+side*1.1f,.5f),On(rig.rear+side*.35f,.08f),40);
                yield return shot($"rut-turns-{name}-side",On(rig.rear+side*1.7f+rig.Ahead*.1f,.35f),On(rig.rear+side*.35f,.1f),36);
            }
            foreach(string name in new[]{"edge","slope"})
            {
                if(!Border(name=="edge"?0:1,name=="slope",out var site,out var at,out float yaw)) { Log($"no {name} found"); continue; }
                yield return Park(site);
                yield return Sun(24);
                var way=new Vector2(Mathf.Sin(yaw*Mathf.Deg2Rad),Mathf.Cos(yaw*Mathf.Deg2Rad));
                var side=new Vector2(way.y,-way.x);
                var rig=new Rig(at-way*8,yaw){speed=3};
                Stand(at-way*11);
                yield return frames(60);
                bool rode=rig.Go(3,0,5);
                float Give(float d) => Find(at.x+way.x*d,at.y+way.y*d,out var h)?GroundBed.Read(game,h).Give:-1;
                Log($"{name} rode {rode}, give {Give(-5):F2} {Give(-2):F2} {Give(0):F2} {Give(2):F2} {Give(5):F2}, last wheels {1000*Land().Vehicle(0).Depth(0):F0} {1000*Land().Vehicle(0).Depth(1):F0} {1000*Land().Vehicle(0).Depth(2):F0} mm");
                yield return shot($"rut-turns-{name}",On(at-way*4.6f+side*1.6f,1.7f),On(at-way*.6f),62);
                yield return shot($"rut-turns-{name}-far",On(at-way*1+side*6,3.5f),On(at),62);
            }
        }

        // Soft ground that runs out onto rock within a few metres, or the side
        // of a soft hill, with a landing near it.
        static bool Border(int world,bool hill,out LandingSite site,out Vector2 stand,out float yaw)
        {
            OceanWorld.World=world;
            var random=new System.Random(17);
            (site,stand,yaw)=(default,default,0);
            for(int k=0;k<600000;k++)
            {
                double x=Math.Round((random.NextDouble()-.5)*100000)*4,z=Math.Round((random.NextDouble()-.5)*100000)*4;
                float turn=(float)random.NextDouble()*360, sin=Mathf.Sin(turn*Mathf.Deg2Rad), cos=Mathf.Cos(turn*Mathf.Deg2Rad);
                float Give(float d) => Bed(x+sin*d,z+cos*d,out float h,out _) is var bed && h>3?bed.Give:-1;
                Bed(x,z,out float y,out var normal);
                if(y<3 || (hill ? normal.y is <.80f or >.93f || Mathf.Abs(normal.x*sin+normal.z*cos)>.1f || Give(-6)<.3f || Give(0)<.3f || Give(6)<.3f :
                    normal.y<.95f || Give(-6)<.4f || Give(-3)<.4f || Give(4) is not (>=0 and <.02f) || Give(7) is not (>=0 and <.02f))) continue;
                for(int t=0;t<60;t++)
                {
                    int a=(int)x+4*random.Next(-18,19),b=(int)z+4*random.Next(-18,19);
                    if((a-x)*(a-x)+(b-z)*(b-z)<30*30 || !LandingSite.Survey(world,a,b,OceanWorld.Height(a,b),out var near,out _)) continue;
                    (site,stand,yaw)=(near,new((float)(x-a),(float)(z-b)),turn);
                    return true;
                }
            }
            return false;
        }

        // Light rain takes a track within minutes and a wave takes it in seconds.
        static IEnumerator Weather()
        {
            if(!Seek(0,Kind.Soil,out var site,out var stand)) throw new InvalidOperationException("No soil");
            foreach(var sky in new[]{WeatherPreset.Clear,WeatherPreset.Rain})
            {
                yield return Park(site);
                if(!game.weather.DebugPanel.Set(game,sky)) throw new InvalidOperationException("No "+sky);
                Time.captureFramerate=5;
                yield return frames(40);
                Stand(stand);
                game.eyes.transform.position=On(stand,1.6f);
                game.enabled=false;
                var rig=new Rig(stand+new Vector2(sky==WeatherPreset.Rain?1.5f:0,-3),0){speed=3};
                float x=rig.rear.x+TrikeModel.HalfTrack;
                rig.Go(3,0,2);
                yield return frames(4);
                float before=Read(new(x,stand.y),.05f).mean, share=1, drop=0;
                string course="";
                for(int i=0;i<18;i++)
                {
                    yield return frames(50);
                    float now=Read(new(x,stand.y),.05f).mean/before;
                    if(share>.6f && now<=.6f)
                    {
                        // The camera takes many frames. Hold the rain meanwhile.
                        Time.captureFramerate=2000;
                        yield return shot("rut-weather-rain",On(stand+new Vector2(1.6f,-2.4f),1.5f),On(stand+new Vector2(1.4f,.2f)),62);
                        Time.captureFramerate=5;
                    }
                    drop=Mathf.Max(drop,share-now);
                    share=now;
                    course+=FormattableString.Invariant($" {100*share:F0}");
                }
                game.enabled=true;
                Log($"{sky}: rain {game.weather.LocalAir.Rain:F2}, percent of the depth left every ten seconds{course}");
                Require(sky==WeatherPreset.Rain ? share<.5f && drop<.4f : share>.97f,sky==WeatherPreset.Rain?"rain washes a track out little by little":"dry air leaves a track alone for minutes");
            }
            // The lowest soft ground above the still water of a beach.
            var clearance=(Func<Vector3,float>)null;
            for(uint seed=13;seed<40;seed++)
            {
                yield return Arrive(0,seed);
                Footprints.Stamp(game,On(new(0,30)),Vector3.forward,true,Level*Vector3.up,true);
                if(!Land()) continue;
                clearance=(Func<Vector3,float>)typeof(Footprints).GetMethod("Clearance",BindingFlags.Instance|BindingFlags.NonPublic).CreateDelegate(typeof(Func<Vector3,float>),Land());
                for(int i=-90;i<=90;i++)
                for(int j=-90;j<=90;j++)
                {
                    float Dry(float dz) => Find(i,j+dz,out var h) && GroundBed.Read(game,h).Give>.3f?clearance(game.Rotation*h.point):-1;
                    if(Dry(0) is not (>.04f and <.20f) || Dry(-1)<.03f || Dry(1)<.03f) continue;
                    game.enabled=false;
                    var spot=new Vector2(i,j);
                    Stand(spot);
                    game.eyes.transform.position=On(spot,1.6f);
                    var rig=new Rig(spot-new Vector2(0,.6f),0){speed=2};
                    if(!rig.Go(2,0,1)) { game.enabled=true; continue; }
                    float x=rig.rear.x+TrikeModel.HalfTrack;
                    yield return frames(3);
                    float before=Read(new(x,j),.05f).mean;
                    if(before>-.01f) { game.enabled=true; continue; }
                    yield return frames(125);
                    float after=Read(new(x,j),.05f).mean;
                    Time.captureFramerate=0;
                    game.enabled=true;
                    Require(after>.3f*before,FormattableString.Invariant($"the sea takes a track at the water's edge in 25 seconds, {1000*before:F0} to {1000*after:F0} mm"));
                    yield break;
                }
            }
            throw new InvalidOperationException("No beach");
        }

        static IEnumerator Survey()
        {
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                yield return Arrive(world,1);
                var near=new List<Vector4>();
                for(int i=-45;i<=45;i++)
                for(int j=-45;j<=45;j++)
                    if(Find(i*3,j*3,out var hit) && hit.collider.name=="Ocean island") near.Add(hit.textureCoord2);
                string Q(List<Vector4> of,int c)
                {
                    of.Sort((a,b)=>a[c].CompareTo(b[c]));
                    string t="";
                    for(int k=5;k<100;k+=10) t+=FormattableString.Invariant($" {of[of.Count*k/100][c]:F2}");
                    return t;
                }
                Log($"{OceanWorld.Name(world)} landing grass{Q(near,0)} rock{Q(near,1)}");
                var random=new System.Random(5);
                var all=new List<Vector4>();
                var count=new Dictionary<Kind,int>();
                for(int k=0;k<60000;k++)
                {
                    double x=(random.NextDouble()-.5)*400000,z=(random.NextDouble()-.5)*400000;
                    float y=OceanWorld.Height(x,z);
                    if(y<1) continue;
                    var normal=new Vector3(y-OceanWorld.Height(x+4,z),4,y-OceanWorld.Height(x,z+4)).normalized;
                    if(normal.y<.95f) continue;
                    var h=Habitat.Sample(x,z,y,normal);
                    var bed=new GroundBed(h.Grass*h.Abundance(3),h.Bedrock,h.Soil,h.Moisture,Hearing.Snow(h),h.Rock-h.Bedrock,h.Grass,h.Sand);
                    all.Add(new(h.Grass,h.Rock,h.Soil,h.Moisture));
                    count[bed.Surface]=count.GetValueOrDefault(bed.Surface)+1;
                }
                string text="";
                foreach(var pair in count) text+=FormattableString.Invariant($" {pair.Key} {100f*pair.Value/all.Count:F1}%");
                Log($"{OceanWorld.Name(world)} planet {all.Count}:{text} grass{Q(all,0)} rock{Q(all,1)} soil{Q(all,2)} moisture{Q(all,3)}");
            }
        }
    }
}
#endif
