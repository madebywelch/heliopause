using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Drops the ship into soil, sand, dunes, rock and snow. Every crash is logged, and
    // photographed from outside and from the pilot's seat. A view names a ground,
    // a way in and a speed, such as crash-soil-hard-90. Whatever it leaves out is
    // taken from the matrix of five grounds, three ways and four speeds. Adding
    // log skips the pictures, exit also gets out, climbs back and pulls free,
    // cost measures. Pull holds Space until she is free and weighs the earth, film shows
    // it and ease lets go again and again. Hatch digs and squeezes out and in.
    // crash-pits looks for holes in pits of every depth, crash-cables for cables that
    // hang from nothing, crash-owner puts back the ship from the first crash at home,
    // with film, ease, steps or hatch. crash-cliff flies into steep faces, crash-trike buries the
    // wheels of a parked trike and its owner. crash-ore flies into bodies of ore,
    // crash-ore-ochre-iron-main into one of them. Several views are separated by commas. Copied into an isolated project by render.sh.
    public static partial class CrashChecks
    {
        public delegate IEnumerator Camera(string label,Vector3 eye,Vector3 target,Vector3 up,float fov);
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;

        internal static bool Find(string ground,int world,out double x,out double z)
        {
            OceanWorld.World=world;
            x=z=0;
            // Dunes roll. Everything else can be asked to lie level.
            bool dune=ground=="dune",deepRock=ground=="rock";
            float level=dune ? .955f : .975f;
            for(int i=0;i<60000;i++)
            {
                uint h=OceanWorld.SiteSeed(world,9173,i);
                x=((int)(h&32767)-16384)*4;
                z=((int)((h>>16)&32767)-16384)*4;
                if(!OceanWorld.TryLand(x,z,out float deck,out var up) || deck<9 || deck>90 || up.y<level) continue;
                bool flat=true;
                for(int k=1;k<6 && flat;k++)
                    flat=OceanWorld.TryLand(x,z+k*12,out float far,out var tilt) && Mathf.Abs(far-deck)<(dune ? 9 : 4) && tilt.y>(dune ? .90f : .95f);
                if(deepRock && !(GroundMatter.Bedrock(world,x,z+30,deck,up)>.7f && GroundMatter.Bedrock(world,x,z+60,deck,up)>.7f)) continue;
                var (share,loose)=OceanWorld.SandAt(world,x,z);
                float rock=GroundMatter.Bedrock(world,x,z,deck+LandingGear.Feet[0].y,up);
                if(!flat || (deepRock ? rock<=.9f : rock>=.03f) || (dune ? share<1 || loose<.99f : share>0)) continue;
                return true;
            }
            return false;
        }

        internal static IEnumerator Fall(Expedition e,double x,double z,float speed,float pitch,float path,float roll=0,bool fresh=true)
        {
            if(fresh) GroundLog.Reset();
            e.damage.Service();
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(e,new object[]{Expedition.Station.Helm});
            typeof(Expedition).GetProperty("GearDown").SetValue(e,speed<30 && pitch==0);
            float a=path*Mathf.Deg2Rad;
            var velocity=new Vector3(0,-speed*Mathf.Sin(a),speed*Mathf.Cos(a));
            OceanWorld.TryLand(x,z,out float deck,out _);
            // Aim the datum at the site. Leave time for the tiles to arrive.
            float height=Mathf.Max(24,-velocity.y*.45f);
            float lead=velocity.z*height/-velocity.y;
            e.Local.ManualEntry(x/OceanWorld.Radius,(z-lead)/OceanWorld.Radius,deck+height,Vector3.zero);
            e.StopTurn(Quaternion.Euler(pitch,0,roll));
            for(int i=0;i<60;i++) e.weather.Simulate(e,.0001f);
            for(int i=0;i<20;i++) yield return null;
            e.Local.ManualEntry(x/OceanWorld.Radius,(z-lead)/OceanWorld.Radius,deck+height,velocity);
            e.StopTurn(Quaternion.Euler(pitch,0,roll));
            e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
            yield return Rest(e);
        }

        static IEnumerator Rest(Expedition e)
        {
            float limit=Time.time+70;
            worst=0;
            while(e.Local.Active && Time.time<limit)
            {
                yield return null;
                if(e.Local.Ploughing) worst=Mathf.Max(worst,Time.unscaledDeltaTime*1000);
            }
            // Plates go on folding for a moment, and a worker bends the metal.
            float still=Time.time+1.5f;
            for(int i=0;Time.time<still || i<6000 && !e.damage.skin.Settled;i++) { yield return null; bent=i; worst=Mathf.Max(worst,Time.unscaledDeltaTime*1000); }
        }
        static float worst;
        static int bent;

        internal static void Tell(Expedition e,string label)
        {
            var f=e.Local;
            var nose=e.Rotation*Vector3.forward;
            Debug.Log(FormattableString.Invariant($"LOOK {label}: buried {f.Buried*100:F0}% depth {f.BurialDepth:F1} m stop {f.Soil.Travel:F1} m in {f.Soil.Clock:F2} s peak {f.Soil.Peak/9.81f:F0} g entry {f.Soil.EntrySpeed:F0} held {f.Embedded} active {f.Active} nose {Mathf.Asin(nose.y)*Mathf.Rad2Deg:F0} up {(e.Rotation*Vector3.up).y:F2} rock {f.Soil.Rock:F2} hull {e.damage.Integrity:F0}% leaks {e.damage.LeakCount} legs {e.damage.LegsIntact} strokes {ImpactField.Count} cover {e.HatchCover:F1} lost {e.Lost} worst frame {worst:F0} ms, metal still after {bent} frames"));
            foreach(var hole in e.damage.Leaks)
                Debug.Log(FormattableString.Invariant($"LOOK {label} hole {(hole.Hatch ? "gasket" : hole.Pane!=HullDamage.Pane.None ? "glass" : "metal")} at {hole.Point:F2}, {200*hole.Gash.Along.magnitude:F0} x {200*hole.Gash.Wide:F0} cm, rate {hole.Rate:F0}"));
        }

        // Level flight into the first steep faces of Vesper that have open ground
        // in front of them.
        static IEnumerator Cliffs(Expedition e,Camera shoot,bool quiet)
        {
            OceanWorld.World=0;
            int found=0;
            for(int i=0;i<200000 && found<4;i++)
            {
                uint h=OceanWorld.SiteSeed(0,771,i);
                double x=((int)(h&32767)-16384)*4, z=((int)((h>>16)&32767)-16384)*4;
                float low=OceanWorld.Height(x,z), high=OceanWorld.Height(x,z+45);
                if(low<8 || low>120 || high-low<28 || Mathf.Abs(OceanWorld.Height(x,z-120)-low)>10) continue;
                found++;
                foreach(float speed in new[]{60f,220})
                {
                    ImpactField.Reset();
                    e.damage.Service();
                    e.Local.ManualEntry(x/OceanWorld.Radius,(z-160)/OceanWorld.Radius,low+12,Vector3.zero);
                    e.StopTurn(Quaternion.identity);
                    for(int k=0;k<60;k++) e.weather.Simulate(e,.0001f);
                    for(int k=0;k<20;k++) yield return null;
                    e.Local.ManualEntry(x/OceanWorld.Radius,(z-160)/OceanWorld.Radius,low+12+(speed<100?6:0),new Vector3(0,0,speed));
                    e.StopTurn(Quaternion.identity);
                    e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
                    yield return Rest(e);
                    Tell(e,$"crash-cliff{found}-{speed:0}");
                    if(quiet) continue;
                    for(int k=0;k<900 && e.weather.Crash.DustCount>0;k++) e.weather.Crash.Tick(e,1f/20);
                    var inverse=Quaternion.Inverse(e.Rotation);
                    yield return shoot($"crash-cliff{found}-{speed:0}",inverse*(new Vector3(32,16,-26)+Vector3.up*e.Local.SurfaceRise),
                        inverse*(Vector3.up*(e.Local.SurfaceRise+2)),inverse*Vector3.up,56);
                }
            }
        }

        // Processor time of the soil solver and of one change to the streamed
        // ground, away from the camera. Compare runs on the same machine only.
        static void Cost(Expedition e,double x,double z)
        {
            foreach(var (way,speed,pitch,path) in new[]{("nose",150f,72f,74f),("shallow",150,5,13),("orbital",3800,72,74)})
            {
                var plough=new GroundPlough();
                plough.Begin();
                float a=path*Mathf.Deg2Rad;
                OceanWorld.TryLand(x,z,out float deck,out _);
                var body=new GroundPlough.Body { east=x,north=z,height=deck+18,pose=Quaternion.Euler(pitch,0,0),
                    velocity=new Vector3(0,-speed*Mathf.Sin(a),speed*Mathf.Cos(a)) };
                float worst=0,sum=0;
                int frames=0;
                for(bool stopped=false;!stopped && frames<900;frames++)
                {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    stopped=plough.Advance(ref body,new Vector3(0,1,-1),new Vector3(61,68,11),Vector3.down*1.8f,14900,1/60f);
                    float ms=(float)clock.Elapsed.TotalMilliseconds;
                    worst=Mathf.Max(worst,ms);
                    sum+=ms;
                }
                Debug.Log(FormattableString.Invariant($"LOOK cost {way} {speed:0} m/s: {sum/frames:F2} ms a frame, worst {worst:F2} ms, {frames} frames, travel {plough.Travel:F1} m"));
            }
            ImpactField.Reset();
            for(int i=0;i<40;i++) e.weather.Simulate(e,.0001f);
            double east=e.Latitude*OceanWorld.Radius,north=e.SurfaceAngle*OceanWorld.Radius;
            for(int k=0;k<3;k++)
            {
                var idle=System.Diagnostics.Stopwatch.StartNew();
                e.weather.Simulate(e,.0001f);
                float before=(float)idle.Elapsed.TotalMilliseconds;
                ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,east+k*3,north,4,8,Vector2.up,6,1,1,8));
                var clock=System.Diagnostics.Stopwatch.StartNew();
                e.weather.Simulate(e,.0001f);
                Debug.Log(FormattableString.Invariant($"LOOK cost stroke {k}: {clock.Elapsed.TotalMilliseconds-before:F1} ms to publish the ground, idle {before:F1} ms"));
            }
            ImpactField.Reset();
            // The same for each step of the ground while a hull is pulled out.
            var press=new GroundStroke(GroundStroke.Op.Press,OceanWorld.World,east,north,13,4.5f,Vector2.up,3,1,1.3f,11);
            ImpactField.Lay(OceanWorld.World,press);
            for(int i=0;i<10;i++) e.weather.Simulate(e,.0001f);
            press=press.Loosen(OceanWorld.World,480);
            double all=0,most=0;
            for(int k=1;k<=10;k++)
            {
                var idle=System.Diagnostics.Stopwatch.StartNew();
                e.weather.Simulate(e,.0001f);
                double before=idle.Elapsed.TotalMilliseconds;
                ImpactField.Lay(OceanWorld.World,press.Slump(OceanWorld.World,1-.1f*k));
                // The tiles are laid one in a frame, and their clods after them.
                double took=0;
                for(int i=0;i<10;i++)
                {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    e.weather.Simulate(e,.0001f);
                    double frame=clock.Elapsed.TotalMilliseconds-before;
                    took+=frame;
                    most=Math.Max(most,frame);
                }
                all+=took;
            }
            Debug.Log(FormattableString.Invariant($"LOOK cost of a step of the pull: {all/10:F1} ms on average over all its frames, {most:F1} ms in the longest frame"));
            ImpactField.Reset();
        }

        // Graphics time of the same view with the wreck's ground and without it.
        static IEnumerator Shade(Expedition e)
        {
            var inverse=Quaternion.Inverse(e.Rotation);
            float top=e.Local.SurfaceRise;
            e.enabled=false;
            for(int i=0;i<900 && e.weather.Crash.DustCount>0;i++) e.weather.Crash.Tick(e,1f/20);
            var eye=inverse*(new Vector3(9,2.2f,-9)+Vector3.up*top);
            e.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(inverse*(Vector3.up*(top+.3f))-eye,inverse*Vector3.up));
            var timing=new FrameTiming[1];
            int strokes=Shader.GetGlobalInteger("_ImpactCount");
            for(int pass=0;pass<6;pass++)
            {
                bool bare=pass%2==1;
                Shader.SetGlobalInteger("_ImpactCount",bare?0:strokes);
                Shader.SetGlobalFloat("_HullBuried",bare?0:1);
                for(int i=0;i<30;i++) yield return null;
                double sum=0;
                int n=0;
                for(int i=0;i<90;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return null;
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) { sum+=timing[0].gpuFrameTime; n++; }
                }
                Debug.Log(FormattableString.Invariant($"LOOK cost view {(bare?"plain ground":"turned ground")} {strokes} strokes: {(n>0?sum/n:0):F2} ms gpu"));
            }
            e.enabled=true;
        }

        // A trike stands on the ground with its owner beside it as a wreck pushes
        // the soil up under them, and as that wreck leaves its hole.
        static IEnumerator Bystanders(Expedition e,Camera shoot)
        {
            if(e.Trike==null || !Find("soil",0,out double x,out double z)) { Debug.LogError("crash-trike needs Dray and level soil"); yield break; }
            ImpactField.Reset();
            e.damage.Service();
            typeof(Expedition).GetProperty("GearDown").SetValue(e,true);
            OceanWorld.TryLand(x-24,z,out float deck,out _);
            e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
            // A gale can keep a ship from ever settling on its legs.
            for(int step=0;step<2;step++)
            {
                e.Local.ManualEntry((x-24)/OceanWorld.Radius,z/OceanWorld.Radius,deck+4,Vector3.zero);
                e.StopTurn(Quaternion.identity);
                for(int i=0;i<60 && step==0;i++) e.weather.Simulate(e,.0001f);
                for(float until=Time.time+6;step==0 && Time.time<until;) yield return null;
            }
            for(float until=Time.time+30;e.Local.Active && Time.time<until;) yield return null;
            if(e.Local.Active) { Debug.LogError("The ship did not settle"); yield break; }
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(e,new object[]{Expedition.Station.Walking});
            float Over(Vector3 p)
            {
                p=e.Rotation*p;
                OceanWorld.TryFloor(e.Latitude*OceanWorld.Radius+p.x,e.SurfaceAngle*OceanWorld.Radius+p.z,out float y);
                return p.y+e.Local.Position.y-y;
            }
            Vector3 On(double east,double north)
            {
                var p=new Vector3((float)(east-e.Latitude*OceanWorld.Radius),0,(float)(north-e.SurfaceAngle*OceanWorld.Radius));
                return Quaternion.Inverse(e.Rotation)*(p+Vector3.down*Over(Quaternion.Inverse(e.Rotation)*p));
            }
            var root=e.Trike.Root;
            var motor=e.GetComponent<CharacterController>();
            motor.enabled=false;
            root.SetPositionAndRotation(On(x,z),Quaternion.identity);
            e.transform.position=On(x+1.7f,z+.5f)+Vector3.up*.1f;
            e.Feet.Reset();
            motor.enabled=true;
            // Seats the wheels on this slope as well.
            ImpactField.Refresh(0,x,z,10);
            var press=new GroundStroke(GroundStroke.Op.Press,0,x+7,z+8,3,6,Vector2.up,16,1,1.1f,9);
            for(int step=0;step<3;step++)
            {
                if(step>0) ImpactField.Lay(0,step==1 ? press : press.Vacate(0));
                for(float until=Time.time+4;Time.time<until;) yield return null;
                float wheels=Over(root.position),boots=Over(e.transform.position);
                string label="crash-trike"+(step==0?"":step==1?"-raised":"-hole");
                Debug.Log(FormattableString.Invariant($"LOOK {label}: ground {ImpactField.Sample(x,z):F2} m, trike {wheels:F2} m and boots {boots:F2} m above it"));
                if(Mathf.Abs(wheels)>.5f || Mathf.Abs(boots)>.12f || !e.Outside || !e.Feet.Grounded) Debug.LogError(label+" left someone in the air or in the ground");
                yield return shoot(label,root.position+new Vector3(-6,3,6),root.position,Vector3.up,60);
            }
            motor.enabled=false;
            e.transform.position=Kestrel.Spawn;
            motor.enabled=true;
            e.Trike.RestorePark(new Vector3(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth),Quaternion.Euler(0,180,0));
        }

        // A crash into a body of ore. The hole has to show the ore where it is and
        // nowhere else, no block may hang or stand in the ship, and the scanner, a
        // save and the ground under the feet have to agree.
        static IEnumerator Ores(Expedition e,Camera shoot,string view)
        {
            foreach(var (world,ore,main,way,speed,pitch,path) in new[]{
                (1,"Iron",true,"hard",90f,8f,60f),(1,"Iron",true,"shallow",150,5,13),(0,"Copper",true,"hard",90,8,60),(0,"Quartz",false,"hard",90,8,60),
                (2,"Nickel",true,"dive",120,45,45),(1,"RareEarth",true,"shallow",150,5,13),(2,"Zinc",false,"hard",90,8,60),(3,"Chromite",true,"hard",90,8,60) })
            {
                string label=$"crash-ore-{OceanWorld.Name(world).ToLowerInvariant()}-{ore.ToLowerInvariant()}{(main?"-main":"")}-{way}";
                if(!label.StartsWith(view,StringComparison.Ordinal)) continue;
                OceanWorld.World=world;
                if(!OreSurvey.Find(world,ore,main,out var site)) { Debug.LogError("No site for "+label); continue; }
                yield return Fall(e,site.x,site.z,speed,pitch,path);
                for(int i=0;i<30;i++) yield return null;
                Tell(e,label);
                var stream=ReefChecks.Stream(e);
                string told=stream.Look(out int hanging,out int inside,out ulong shape);
                Debug.Log($"LOOK {label}: {told}");
                if(hanging>0 || inside>0) Debug.LogError(label+" left ore in the air or in the ship");
                double east=e.Latitude*OceanWorld.Radius,north=e.SurfaceAngle*OceanWorld.Radius;
                // Load the same ground again, as from a save or in a second game.
                string saved=GroundLog.Capture();
                GroundLog.Restore(saved);
                for(int i=0;i<40;i++) yield return null;
                string again=stream.Look(out _,out _,out ulong copy);
                if(copy!=shape) Debug.LogError($"{label} looks different after a save: {again}");
                else Debug.Log($"LOOK {label} is the same after a save");
                for(int i=0;i<900 && e.weather.Crash.DustCount>0;i++) e.weather.Crash.Tick(e,1f/20);
                var f=e.Local;
                var inverse=Quaternion.Inverse(e.Rotation);
                var light=e.Rotation*-RenderSettings.sun.transform.forward;
                float side=light.x>0 ? 1 : -1,top=OceanWorld.TryFloor(east,north,out float floor) ? floor-f.Position.y : 0;
                IEnumerator Look(string name,Vector3 from,Vector3 to,float fov) =>
                    shoot(name,inverse*(from+Vector3.up*top),inverse*(to+Vector3.up*top),inverse*Vector3.up,fov);
                yield return Look(label,new(side*26,8,-20),new(0,2,0),50);
                yield return Look(label+"-near",new(side*11,3.2f,-8),new(0,.6f,1),56);
                yield return Look(label+"-high",new(side*20,34,-24),new(0,0,0),56);
                // The ship is gone and its hole stays.
                if(f.Embedded)
                {
                    typeof(ProximityFlight).GetMethod("Loosen",Hidden).Invoke(f,new object[]{e});
                    var rift=(GroundStroke)typeof(ProximityFlight).GetField("rift",Hidden).GetValue(f);
                    if(rift.Valid) ImpactField.Lay(world,rift.Vacate(world));
                }
                e.Local.ManualEntry((east+60)/OceanWorld.Radius,north/OceanWorld.Radius,f.Position.y+45,Vector3.zero);
                e.StopTurn(Quaternion.identity);
                e.enabled=false;
                e.weather.Simulate(e,.0001f);
                for(int i=0;i<40;i++) { e.weather.Simulate(e,.0001f); yield return null; }
                Vector3 At(float x,float y,float z) => Quaternion.Inverse(e.Rotation)*new Vector3((float)(east+x-e.Latitude*OceanWorld.Radius),floor+y-e.Local.Position.y,(float)(north+z-e.SurfaceAngle*OceanWorld.Radius));
                // Dig the same bodies from the seed and ask the scanner at each place.
                var bodies=new System.Collections.Generic.List<Lode>();
                Strata.Near(world,east,north,60,bodies);
                int asked=0,bare=0,agreed=0,barren=0;
                for(int i=-20;i<=20;i++)
                for(int j=-20;j<=20;j++)
                {
                    double x=east+i,z=north+j;
                    float cut=ImpactField.Sample(x,z);
                    if(!OceanWorld.TryFloor(x,z,out float y) || cut>-.4f) continue;
                    asked++;
                    var truth=Matter.Air;
                    foreach(var body in bodies)
                        if(body.Holds(new((float)(x-body.x),y-.1f-body.y,(float)(z-body.z)),.1f-cut) && (truth==Matter.Air || Ore.Of(body.ore).Bare>=Ore.Of(truth).Bare)) truth=body.ore;
                    if(truth==Matter.Air) barren++; else bare++;
                    var read=Strata.Identify(world,x,z,y,out _);
                    if(read==truth || truth==Matter.Air && read is Matter.Rock or Matter.Titanium) agreed++;
                }
                Debug.Log($"LOOK {label}: in the hole {bare} of {asked} metres are ore and {barren} barren, the scanner agrees at {agreed}");
                if(asked<20 || agreed!=asked) Debug.LogError(label+" shows ore where the scanner reads none, or the other way round");
                yield return shoot(label+"-hole",At(side*13,8,-11),At(0,-1.5f,0),Vector3.up,60);
                yield return shoot(label+"-hole-near",At(side*6,3.4f,-5),At(-side*1.5f,-1.5f,2),Vector3.up,60);
                Debug.Log($"LOOK {label} hole: {stream.Look(out hanging,out _,out _)}");
                if(hanging>0) Debug.LogError(label+" left ore in the air");
                e.enabled=true;
            }
        }

        // Dig out, look back, climb in again, brace the frame and pull free.
        static IEnumerator Leave(Expedition e,Camera shoot,string label)
        {
            object Call(string name,params object[] with) => typeof(Expedition).GetMethod(name,Hidden).Invoke(e,with);
            IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return null; }
            for(int i=0;i<900 && e.weather.Crash.DustCount>0;i++) e.weather.Crash.Tick(e,1f/20);
            Call("SetStation",Expedition.Station.Walking);
            yield return Frames(60);
            Debug.Log(FormattableString.Invariant($"LOOK exit {label} station {e.Seat} cover {e.HatchCover:F1} ready {e.steps.Ready} hint {e.steps.HatchHint}"));
            Put(e,Door(e,1.3f,.1f),90*e.Hull.Entry.Out,4);
            Call("OpenOntoEarth");
            yield return Wait(1.6f);
            yield return Hose(e,14,()=>e.Outside || e.HatchCover<=.25f);
            Debug.Log(FormattableString.Invariant($"LOOK exit {label} dug, cover {e.HatchCover:F1}, open {e.SideHatchOpen}"));
            if(!e.Outside) Call("ClimbOut");
            yield return Frames(90);
            var up=Quaternion.Inverse(e.Rotation)*Vector3.up;
            Debug.Log($"LOOK exit {label} outside {e.Outside} grounded {e.Feet.Grounded} at {e.transform.position:F1}, on suit {e.OnSuit}, prompt {e.Prompt}");
            yield return shoot(label+"-out",e.eyes.transform.position,e.eyes.transform.position+e.eyes.transform.forward,up,64);
            Call("ClimbIn");
            yield return Frames(60);
            Debug.Log($"LOOK exit {label} back inside {!e.Outside} at {e.transform.position:F1}");
            e.damage.Patch();
            Call("SetStation",Expedition.Station.Helm);
            e.HelmAction("Engine");
            float limit=Time.time+12;
            while(e.EngineSpool<1 && Time.time<limit) yield return null;
            float start=Time.time, height=e.Local.Position.y;
            e.HelmAction("Hover");
            // Four moments of the pull, always from the same place on the ground.
            float ground=e.Local.Position.y+e.Local.SurfaceRise;
            int pictures=0;
            while((e.Local.Embedded || pictures<4) && Time.time-start<40)
            {
                yield return null;
                float rise=(e.Local.Position-new Vector3(0,height,0)).y;
                if(e.Local.Embedded && (e.Local.Breakout<=0 || pictures>3 || rise<pictures*3)) continue;
                var inverse=Quaternion.Inverse(e.Rotation);
                float top=ground-e.Local.Position.y;
                yield return shoot($"{label}-pull{++pictures}",inverse*(new Vector3(20,11,-15)+Vector3.up*top),inverse*(Vector3.up*top),inverse*Vector3.up,58);
                if(!e.Local.Embedded) break;
            }
            Debug.Log(FormattableString.Invariant($"LOOK exit {label} free {!e.Local.Embedded} after {Time.time-start:F1} s, rose {e.Local.Position.y-height:F1} m, hole {ImpactField.Sample(e.Latitude*OceanWorld.Radius,e.SurfaceAngle*OceanWorld.Radius):F1} m, hovering {e.Hovering}"));
            yield return Frames(150);
            {
                var inverse=Quaternion.Inverse(e.Rotation);
                float down=OceanWorld.TryFloor(e.Latitude*OceanWorld.Radius,e.SurfaceAngle*OceanWorld.Radius,out float y) ? y-e.Local.Position.y : -10;
                Debug.Log(FormattableString.Invariant($"LOOK exit {label} later nose {Mathf.Asin((e.Rotation*Vector3.forward).y)*Mathf.Rad2Deg:F0} height {-down:F1} speed {e.PilotSpeed:F1}"));
                yield return shoot(label+"-hole",inverse*(new Vector3(20,down+16,-20)),inverse*(new Vector3(0,down,0)),inverse*Vector3.up,60);
            }
            if(e.EngineOn) e.HelmAction("Engine");
        }

        // Things that the ship draws anew in every frame stay in a picture for which
        // it stands still.
        sealed class Redraw : MonoBehaviour
        {
            internal Expedition game;
            void LateUpdate() { if(!game.enabled) { game.weather.Crash.Tick(game,1e-6f); game.Home.Draw(); } }
        }

        static IEnumerator Wait(float seconds) { for(float until=Time.time+seconds;Time.time<until;) yield return null; }
        static object Call(Expedition e,string name,params object[] with) => typeof(Expedition).GetMethod(name,Hidden).Invoke(e,with);

        // Earth above the old surface less what is missing and what the hull takes up.
        static float Solid(Expedition e,double x,double z)
        {
            double sum=0;
            for(double i=x-45;i<=x+45;i++) for(double j=z-45;j<=z+45;j++) sum+=ImpactField.Sample(i,j);
            return (float)sum-HullForm.Current.Settle(e.Rotation,(px,pz)=>(OceanWorld.TryFloor(e.Latitude*OceanWorld.Radius+px,
                e.SurfaceAngle*OceanWorld.Radius+pz,out float y)?y:0)-e.Local.Position.y).volume;
        }

        // Down onto a pit in a fine grid. Every ray has to meet the ground where the
        // ground says that it is. A hole in the mesh lets it through.
        static int Leaks(Expedition e,double x,double z,float radius,out float worst)
        {
            Physics.SyncTransforms();
            int lost=0;
            worst=0;
            var inverse=Quaternion.Inverse(e.Rotation);
            for(float i=-radius;i<=radius;i+=.31f)
            for(float j=-radius;j<=radius;j+=.31f)
            {
                double east=x+i,north=z+j;
                if(!OceanWorld.TryFloor(east,north,out float floor)) continue;
                var p=new Vector3((float)(east-e.Latitude*OceanWorld.Radius),floor-e.Local.Position.y,(float)(north-e.SurfaceAngle*OceanWorld.Radius));
                float best=float.PositiveInfinity;
                foreach(var hit in Physics.RaycastAll(inverse*(p+Vector3.up*3),inverse*Vector3.down,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name=="Ocean island") best=Mathf.Min(best,Mathf.Abs(hit.distance-3));
                if(best>.08f) lost++;
                else worst=Mathf.Max(worst,best);
            }
            return lost;
        }

        static void Judge(bool well,string what)
        {
            if(well) Debug.Log("LOOK pass "+what);
            else Debug.LogError("LOOK fail "+what);
        }

        // Pits of every depth on every ground, from above and from the rim, and the
        // place of a wreck that settled again and again on its way out.
        static IEnumerator Pits(Expedition e,Camera shoot,(string,int)[] grounds,Predicate<string> has,bool quiet)
        {
            foreach(var (ground,world) in grounds)
            {
                if(!has(ground) && Array.Exists(grounds,g=>has(g.Item1))) continue;
                if(!Find(ground,world,out double x,out double z)) { Debug.LogError("No "+ground+" site"); continue; }
                foreach(float depth in new[]{1f,3,7,15,30})
                {
                    ImpactField.Reset();
                    typeof(Expedition).GetProperty("GearDown").SetValue(e,false);
                    OceanWorld.TryLand(x,z,out float deck,out _);
                    float radius=2+1.6f*depth,away=radius+34;
                    void Hang() { e.Local.ManualEntry((x-away)/OceanWorld.Radius,z/OceanWorld.Radius,deck+22,Vector3.zero); e.StopTurn(Quaternion.identity); }
                    Hang();
                    e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
                    e.enabled=false;
                    for(int i=0;i<70;i++) e.weather.Simulate(e,.0001f);
                    ImpactField.Lay(world,new GroundStroke(GroundStroke.Op.Pit,world,x,z,depth,radius,Vector2.up,depth,.75f,.12f*depth,3+depth));
                    // The hull that made it lies in the hole, moves, lies again and is gone.
                    for(int k=0;k<4;k++)
                    {
                        float floor=deck-depth*(1-.2f*k);
                        Wreck.Lie(x+k,floor,z,Quaternion.Euler(50,20*k,0));
                        ImpactField.Refresh(world,x,z,HullForm.Current.reach);
                        for(int i=0;i<12;i++) e.weather.Simulate(e,.0001f);
                        Wreck.Clear();
                        ImpactField.Refresh(world,x,z,HullForm.Current.reach);
                        for(int i=0;i<12;i++) e.weather.Simulate(e,.0001f);
                    }
                    string label=$"crash-pits-{ground}-{depth:0}";
                    int lost=Leaks(e,x,z,Mathf.Min(radius+3,24),out float off);
                    Judge(lost==0,$"{label}: {lost} rays fall through the ground, the rest meet it within {off*100:F1} cm");
                    if(!quiet)
                    {
                        OceanWorld.TryFloor(x,z,out float bottom);
                        var pit=new Vector3(away,bottom-e.Local.Position.y,0);
                        for(float until=Time.time+ImpactField.Ease+.3f;Time.time<until;) { e.weather.Simulate(e,.0001f); yield return null; }
                        yield return shoot(label+"-high",pit+new Vector3(.1f,12+2.4f*radius,-.1f),pit,Vector3.forward,54);
                        yield return shoot(label+"-near",pit+new Vector3(.4f*radius,1.7f+.4f*depth,-.4f*radius),pit,Vector3.up,74);
                    }
                    e.enabled=true;
                }
            }
            ImpactField.Reset();
        }

        // Every loose cable of a broken ship hangs from metal that is there, with the
        // doors shut and open, wherever she was hit.
        static IEnumerator Cables(Expedition e,Camera shoot,bool quiet)
        {
            var parts=e.weather.GetComponentInChildren<KestrelModel>(true).Parts;
            var meshes=new System.Collections.Generic.Dictionary<Mesh,(Vector3[] p,int[] t)>();
            float Off(Vector3 root)
            {
                float best=9;
                foreach(var part in parts)
                {
                    if(!part.Renderer || !part.Renderer.enabled || !part.Transform.gameObject.activeInHierarchy) continue;
                    var frame=part.Transform.localToWorldMatrix;
                    var local=frame.inverse.MultiplyPoint3x4(root);
                    if(part.Mesh.bounds.SqrDistance(local)>=Mathf.Min(best*best,.2f)) continue;
                    if(!meshes.TryGetValue(part.Mesh,out var m)) meshes[part.Mesh]=m=(part.Mesh.vertices,part.Mesh.triangles);
                    for(int i=0;i<m.t.Length;i+=3) best=Mathf.Min(best,Gap(local,m.p[m.t[i]],m.p[m.t[i+1]],m.p[m.t[i+2]]));
                }
                return best;
            }
            static float Gap(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
            {
                var n=Vector3.Cross(b-a,c-a);
                float area=n.magnitude;
                if(area>1e-9f)
                {
                    n/=area;
                    float d=Vector3.Dot(p-a,n);
                    var q=p-n*d;
                    if(Vector3.Dot(Vector3.Cross(b-a,q-a),n)>=0 && Vector3.Dot(Vector3.Cross(c-b,q-b),n)>=0 && Vector3.Dot(Vector3.Cross(a-c,q-c),n)>=0) return Mathf.Abs(d);
                }
                float Side(Vector3 u,Vector3 v) { var w=v-u; return (p-u-w*Mathf.Clamp01(Vector3.Dot(p-u,w)/Mathf.Max(1e-9f,w.sqrMagnitude))).magnitude; }
                return Mathf.Min(Side(a,b),Mathf.Min(Side(b,c),Side(c,a)));
            }
            var slide=typeof(Expedition).GetField("slide",Hidden);
            void Doors(float open)
            {
                slide.SetValue(e,open);
                Call(e,"MoveHatch");
                e.CargoRamp?.Pose(open,-18*open);
                Physics.SyncTransforms();
            }
            int total=0,loose=0,places=0;
            bool dray=Fleet.Active==ShipType.Dray;
            e.enabled=false;
            for(float z=dray ? -8.7f : -12;z<(dray?22:14);z+=2.6f)
            for(int side=0;side<5;side++)
            {
                float turn=(side*72+13*z)*Mathf.Deg2Rad;
                var out_=new Vector3(Mathf.Cos(turn),Mathf.Sin(turn),0);
                e.damage.Service();
                var skin=HullForm.Current.skin;
                var at=skin[0];
                foreach(var s in skin)
                    if((s.point-new Vector3(0,1,z)-3*out_).sqrMagnitude<(at.point-new Vector3(0,1,z)-3*out_).sqrMagnitude && Vector3.Dot(s.normal,out_)>.3f) at=s;
                e.damage.Contact(at.point,-at.normal,99,0);
                e.damage.Contact(at.point+Vector3.forward*2,-at.normal,30,0);
                for(int i=0;i<4000 && !e.damage.skin.Settled;i++) yield return null;
                yield return null;
                places++;
                var plating=e.damage.skin.Plating;
                foreach(float open in new[]{0f,1})
                {
                    Doors(open);
                    foreach(var (roots,where) in new[]{(plating.hungOutside,"outside"),(plating.hungInside,"in the cabin")})
                    foreach(var root in roots)
                    {
                        total++;
                        float off=Off(root);
                        if(off<.06f) continue;
                        loose++;
                        if(loose<20) Debug.Log($"LOOK cable {where} at {root:F2}, doors {(open>0 ? "open" : "shut")}, is {off*100:F0} cm from anything, hit at {at.point:F1}");
                    }
                    if(!quiet && dray && open>0 && z<-8 && side%3==0)
                    {
                        yield return shoot($"crash-cables-stern-{side}",new(.6f,1.65f,-7.4f),new(1.3f,2.2f,-9.4f),Vector3.up,74);
                        yield return shoot($"crash-cables-behind-{side}",new(5,2.4f,-14),new(0,1.4f,-8),Vector3.up,52);
                    }
                }
                Doors(0);
                if(side==4) Debug.Log($"LOOK cables up to station {z:F1}: {total-loose} of {total} hang from the ship");
            }
            e.damage.Service();
            e.enabled=true;
            Judge(loose==0 && total>100,$"crash-cables: {total-loose} of {total} cables hang from the ship after {places} hits, with the doors shut and open");
        }

        // A place at the side door, metres out from the middle of the ship and up.
        static Vector3 Door(Expedition e,float across,float up) => new(across*e.Hull.Entry.Out,up,e.Hull.Entry.Z);

        // The ship that the owner drove into the ground, in his own hole. Another
        // ship is hit where her own skin lies nearest.
        internal static IEnumerator Owned(Expedition e)
        {
            const double x=28257.337,z=-10451.4907;
            ImpactField.Reset();
            e.damage.Service();
            if(e.EngineOn) e.HelmAction("Engine");
            OceanWorld.World=0;
            ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Press,0,28257.27,-10450.82,13.61f,4.48f,Vector2.up,.09f,1,1.28f,11.59f));
            var pose=new Quaternion(.45245f,-.041635f,.02015f,.89059f).normalized;
            e.Local.Park(LandingSite.Recover(new Mooring { World=0,East=x,North=z,Deck=4.8415f,Pose=pose,Buried=true }));
            e.StopTurn(pose);
            e.Local.Restore(pose);
            foreach(var (p,n,speed) in new[]{ (new Vector3(-1.25f,.16f,15.5f),Vector3.back,99.3f),(new(-3.25f,2.36f,-5.75f),new(0,-.76f,-.65f),27.4f),
                (new(-2.75f,-.25f,13.5f),Vector3.back,85.8f),(new(-1.75f,4.09f,-9.75f),new(.77f,-.64f,0),27.6f),(new(1.75f,2.65f,-17.75f),new(0,-.76f,.64f),20.1f),
                (new(-6.25f,3.85f,-10.25f),new(.61f,-.79f,0),25.4f) })
            {
                var skin=HullForm.Current.skin;
                var hit=skin[0].point;
                foreach(var s in skin) if((s.point-p).sqrMagnitude<(hit-p).sqrMagnitude) hit=s.point;
                e.damage.Contact(hit,n,speed,0);
            }
            e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
            yield return Wait(3);
            for(int i=0;i<4000 && !e.damage.skin.Settled;i++) yield return null;
        }

        // Space, held until she is out. Film shows it, ease lets go again and again.
        static IEnumerator Pull(Expedition e,Camera shoot,string label,bool film,bool ease)
        {
            double x=e.Latitude*OceanWorld.Radius,z=e.SurfaceAngle*OceanWorld.Radius;
            Call(e,"SetStation",Expedition.Station.Helm);
            Debug.Log($"LOOK {label} the pilot reads: {e.Stuck}");
            e.damage.Patch();
            Debug.Log($"LOOK {label} the pilot reads: {e.Stuck}");
            e.HelmAction("Engine");
            while(e.EngineSpool<1) yield return null;
            Debug.Log($"LOOK {label} the pilot reads: {e.Stuck}");
            if(film)
            {
                // What he sees from the chair, with the line that says what to press.
                var hud=e.GetComponent<Instruments>();
                hud.enabled=true;
                yield return Wait(.3f);
                var eyes=e.eyes.transform;
                yield return shoot(label+"-told",eyes.position,eyes.position+eyes.forward,eyes.up,64);
                hud.enabled=false;
            }
            float ground=e.Local.Position.y+e.Local.SurfaceRise,before=Solid(e,x,z),whole=e.Local.Buried*HullForm.Current.volume,start=Time.time,paused=0,shot=0,said=0,worst=0,sum=0;
            int frame=0,frames=0;
            var redraw=e.gameObject.AddComponent<Redraw>();
            redraw.game=e;
            float Clock() => Time.time-start-paused;
            e.HelmAction("Hover");
            float turned=Clock();
            while(e.Local.Embedded && Clock()<60)
            {
                yield return null;
                float now=Clock();
                worst=Mathf.Max(worst,Time.unscaledDeltaTime*1000);
                sum+=Time.unscaledDeltaTime*1000;
                frames++;
                if(ease && now-turned>(e.Holding ? 1.6f : .7f)) { e.HelmAction("Hover"); turned=now; }
                if(now-said>.5f)
                {
                    said=now;
                    ImpactField.TryPress(OceanWorld.World,x,z,30,out var held);
                    Debug.Log($"LOOK {label} {now:F1} s: {e.Local.Breakout:F2} m/s, height {e.Local.Position.y:F1}, buried {e.Local.Buried:P0}, heap {held.enter:P0}, on deck {e.weather.Crash.Load:F1} m³, solid {Solid(e,x,z):F0} m³ | {e.Stuck}");
                }
                if(!film || now-shot<.7f) continue;
                var turn=Quaternion.Inverse(e.Rotation);
                float rise=ground-e.Local.Position.y,held0=Time.time;
                yield return shoot($"{label}-film-{frame++}",turn*(new Vector3(17,11,21)+Vector3.up*rise),turn*(new Vector3(0,2,0)+Vector3.up*rise),turn*Vector3.up,58);
                paused+=Time.time-held0;
                shot=Clock();
            }
            float after=Solid(e,x,z),took=Clock();
            Judge(!e.Local.Embedded && Mathf.Abs(after-before)<.03f*whole,
                $"{label}: free after {took:F1} s, earth {before:F0} m³ before and {after:F0} m³ after a hull of {whole:F0} m³, frames {sum/frames:F0} ms, worst {worst:F0}");
            yield return Wait(4);
            e.Local.ManualEntry((x+45)/OceanWorld.Radius,(z+10)/OceanWorld.Radius,e.Local.Position.y+4,Vector3.zero);
            yield return Wait(1);
            int lost=Leaks(e,x,z,14,out float off);
            Judge(lost==0,$"{label}: {lost} rays fall through the pit, the rest meet it within {off*100:F1} cm");
            var inverse=Quaternion.Inverse(e.Rotation);
            OceanWorld.TryFloor(x,z,out float floor);
            var pit=new Vector3((float)(x-e.Latitude*OceanWorld.Radius),floor-e.Local.Position.y,(float)(z-e.SurfaceAngle*OceanWorld.Radius));
            yield return shoot(label+"-pit-high",inverse*(pit+new Vector3(3,38,-3)),inverse*pit,inverse*Vector3.forward,52);
            yield return shoot(label+"-pit-side",inverse*(pit+new Vector3(14,13,-10)),inverse*pit,inverse*Vector3.up,58);
            yield return shoot(label+"-pit-in",inverse*(pit+new Vector3(4,3,-4)),inverse*pit,inverse*Vector3.up,70);
            UnityEngine.Object.Destroy(redraw);
            e.HelmAction("Engine");
        }

        // From the hold onto the ramp of the tilted wreck and back, over its edge, and
        // through the hatch. No frame may turn the view by more than a quick glance.
        static IEnumerator Steps(Expedition e,Camera shoot)
        {
            Call(e,"SetStation",Expedition.Station.Walking);
            if(!e.RampRequested) e.ToggleCargoRamp();
            yield return Wait(9);
            e.enabled=false;
            var motor=e.GetComponent<CharacterController>();
            float yaw=180,pitch=8;
            const float dt=1f/60;
            foreach(var (name,start,heading,stride,frames,fast) in new[]{
                ("out",new Vector3(.4f,.05f,e.CargoRamp.Sill.z+2),180f,Vector3.forward,190,false),("back",Vector3.zero,0,Vector3.forward,230,false),
                ("aside",new(1.2f,.05f,e.CargoRamp.Sill.z+1.4f),180,new Vector3(.45f,0,.9f).normalized,150,true) })
            {
                if(start!=Vector3.zero)
                {
                    motor.enabled=false;
                    e.transform.position=start;
                    e.Feet.Reset();
                    (yaw,pitch)=(heading,8);
                }
                // Back with the eyes on the sky, which must not turn the way round.
                else (yaw,pitch)=(yaw+180,-60);
                var eyes=e.eyes.transform;
                e.Feet.Face(ref yaw,ref pitch);
                eyes.localRotation=e.Feet.Gaze(pitch);
                yield return null;
                var look=eyes.rotation;
                var at=eyes.position-e.transform.position;
                float turn=0,step=0,all=0,lean=0;
                var stance=e.Feet.Stance;
                int changes=0,shown=0;
                bool outside=e.Outside;
                for(int i=0;i<frames;i++)
                {
                    e.Feet.Face(ref yaw,ref pitch);
                    e.Feet.Walk(stride,fast,false,false,dt,true);
                    eyes.localRotation=e.Feet.Gaze(pitch);
                    turn=Mathf.Max(turn,Quaternion.Angle(look,eyes.rotation));
                    step=Mathf.Max(step,Vector3.Distance(at,eyes.position-e.transform.position));
                    if(name=="back" && outside!=e.Outside && changes<9) Debug.Log($"LOOK steps {i}: {(e.Outside?"outside":"aboard")} at {e.transform.position:F3} grounded {e.Feet.Grounded} vertical {e.Feet.VerticalSpeed:F2} yaw {yaw:F0} pitch {pitch:F0} gravity {e.Feet.GravityWalk}");
                    all+=Quaternion.Angle(look,eyes.rotation);
                    lean=Mathf.Max(lean,Quaternion.Angle(stance,e.Feet.Stance));
                    stance=e.Feet.Stance;
                    (look,at)=(eyes.rotation,eyes.position-e.transform.position);
                    if(outside!=e.Outside) { outside=!outside; changes++; }
                    if(e.Feet.Unsteady>0 && shown<4 && e.Feet.Unsteady<.95f-.3f*shown)
                        yield return shoot($"crash-steps-{name}-{shown++}",eyes.position,eyes.position+eyes.forward,eyes.up,64);
                    if(i%3==0) yield return null;
                }
                Judge(turn<4 && lean<5 && step<.16f && changes>0,$"crash-steps {name}: at most {turn:F1} degrees and {step*100:F0} cm of the eye over the feet in a frame, {all:F0} degrees in all, the body others see at most {lean:F1} in a frame, {changes} changes of up, ends {(e.Outside ? "outside" : "aboard")} at {e.transform.position:F1}");
            }
            motor.enabled=false;
            e.transform.position=Kestrel.Spawn;
            e.Feet.Reset();
            motor.enabled=true;
            e.enabled=true;
            if(e.RampRequested) e.ToggleCargoRamp();
        }

        // Dig, squeeze out, look back and squeeze in, frame by frame.
        static IEnumerator Hatch(Expedition e,Camera shoot,string label)
        {
            var redraw=e.gameObject.AddComponent<Redraw>();
            redraw.game=e;
            Call(e,"SetStation",Expedition.Station.Walking);
            yield return Wait(1);
            var motor=e.GetComponent<CharacterController>();
            motor.enabled=false;
            e.transform.position=Door(e,1.55f,.04f);
            typeof(Expedition).GetField("yaw",Hidden).SetValue(e,90f*e.Hull.Entry.Out);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(e,4f);
            motor.enabled=true;
            for(int k=0;k<10;k++) yield return null;
            Debug.Log($"LOOK {label} cover {e.HatchCover:F2} prompt '{e.Prompt}'");
            var eyes=e.eyes.transform;
            IEnumerator Act(string name,string method)
            {
                var (at,look)=(eyes.position,eyes.rotation);
                float step=0,turn=0,clock=0;
                int shown=0;
                Call(e,method);
                for(int i=0;i<400 && (i<2 || e.ChangingSeat);i++)
                {
                    yield return null;
                    clock+=Time.deltaTime;
                    step=Mathf.Max(step,Vector3.Distance(at,eyes.position));
                    turn=Mathf.Max(turn,Quaternion.Angle(look,eyes.rotation));
                    (at,look)=(eyes.position,eyes.rotation);
                    if(clock<.12f+.3f*shown) continue;
                    yield return shoot($"{label}-{name}-{shown++}",eyes.position,eyes.position+eyes.forward,eyes.up,64);
                }
                Judge(clock is >.5f and <2.2f && step<1.1f && turn<24,$"{label} {name}: {clock:F2} s, at most {step*100:F0} cm and {turn:F0} degrees in a frame of 1/30 s, {(e.Outside ? "outside" : "aboard")} at {e.transform.position:F1}, cover {e.HatchCover:F2}, says '{e.Message}' and '{e.Prompt}'");
            }
            if(e.HatchCover>.25f)
            {
                Call(e,"OpenOntoEarth");
                yield return Wait(1.6f);
                yield return Hose(e,14,()=>e.Outside || e.HatchCover<=.25f);
            }
            yield return Act("out","ClimbOut");
            yield return Wait(1);
            Judge(e.Outside && e.Feet.Grounded,label+" the pilot stands outside");
            yield return shoot(label+"-outside",eyes.position,e.weather.transform.TransformPoint(Door(e,3f,1f)),eyes.up,64);
            Debug.Log($"LOOK {label} outside prompt '{e.Prompt}'");
            yield return Act("in","ClimbIn");
            yield return Wait(1);
            Judge(!e.Outside && e.Feet.Grounded,label+" the pilot is back aboard");
            UnityEngine.Object.Destroy(redraw);
        }

        // crash-lamp: strike one of two fittings on the same live switch. Read
        // the actual face nearest each fitting, even if they share a renderer.
        static void Lamp(Expedition e)
        {
            var model=e.Model;
            var (name,circuit)=model.Type.Name switch
            {
                "Swift"=>("cabin","Cabin"), "Turnstone"=>("well","Deck"), "Dray"=>("hold","Hold"),
                _=>throw new ArgumentException("Use Swift, Turnstone or Dray for crash-lamp")
            };
            string finish=model.Type.Name+" lamp / "+name;
            var lights=e.VesselLights;
            var points=new System.Collections.Generic.List<Vector3>();
            if(model.Works)
            {
                foreach(var (_,lamp) in model.Works.Lights) if(lamp.circuit==name) points.Add(lamp.position);
            }
            else foreach(var lamp in model.Rig.Plan.lamps) if(lamp.circuit==name) points.Add(lamp.position);

            float Emission(Vector3 at)
            {
                float best=float.PositiveInfinity,value=-1;
                var block=new MaterialPropertyBlock();
                foreach(var part in model.Parts)
                {
                    if(part.Material!=finish) continue;
                    var mesh=part.Transform.GetComponent<MeshFilter>().sharedMesh;
                    var vertices=mesh.vertices;
                    for(int slot=0;slot<mesh.subMeshCount;slot++)
                    {
                        var faces=mesh.GetTriangles(slot);
                        for(int i=0;i<faces.Length;i+=3)
                        {
                            var p=(vertices[faces[i]]+vertices[faces[i+1]]+vertices[faces[i+2]])/3;
                            float d=(model.Rest(part).MultiplyPoint3x4(p)-at).sqrMagnitude;
                            if(d>=best) continue;
                            best=d;
                            part.Renderer.GetPropertyBlock(block,slot);
                            if(block.isEmpty) part.Renderer.GetPropertyBlock(block);
                            value=(block.HasColor("_EmissionColor") ? block.GetColor("_EmissionColor") :
                                part.Renderer.sharedMaterials[slot].GetColor("_EmissionColor")).maxColorComponent;
                        }
                    }
                }
                if(best>.4f*.4f) throw new Exception($"Missing {finish} at {at}, distance {Mathf.Sqrt(best)}");
                return value;
            }
            var beam=Array.Find(model.GetComponentsInChildren<Light>(true),
                l=>Vector3.Distance(l.transform.position,points[0])<.25f);
            bool Check(string phase,bool on,bool power=true)
            {
                float hit=Emission(points[0]),other=Emission(points[1]);
                Debug.Log($"LOOK lamp {model.Type.Name} {phase} switch={e.systems.IsOn(circuit)} beam={beam.enabled} glass={hit} neighbour={other}");
                return e.systems.IsOn(circuit)==power && beam.enabled==on && (hit>0)==on && (other>0)==power;
            }
            bool pass=Check("working",true);
            lights.Impact(points[0],5);
            pass&=Check("broken",false);
            lights.Repair();
            pass&=Check("repaired",true);
            lights.Impact(points[0],5);
            string control=circuit=="Cabin" ? TouchBoard.Room : circuit;
            e.systems.Toggle(control);
            lights.Repair();
            pass&=Check("repaired off",false,false);
            e.systems.Toggle(control);
            if(control==TouchBoard.Room) e.systems.Toggle(control); // Off, night, full.
            pass&=Check("relit",true);
            if(!pass) throw new Exception("Lamp or adjacent glass did not follow the fitting");
        }

        static IEnumerator Rift(Expedition e,Camera shoot)
        {
            if(!Find("soil",0,out var x,out var z)) throw new InvalidOperationException("No flat ground");
            GroundLog.Reset();
            e.damage.Service();
            if(e.EngineOn) e.HelmAction("Engine");
            OceanWorld.TryLand(x,z,out float deck,out _);
            var pose=Quaternion.identity;
            var p=new Vector3(2.55f,1.28f,-2);
            IEnumerator Park(float height)
            {
                e.Local.Park(LandingSite.Recover(new Mooring { World=0,East=x,North=z,Deck=deck+height,Pose=pose,Buried=true }));
                e.StopTurn(pose);
                e.Local.Restore(pose);
                e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
                yield return Wait(3);
            }
            IEnumerator View(string label)
            {
                for(int i=0;i<4000 && !e.damage.skin.Settled;i++) yield return null;
                yield return Wait(1);
                Debug.Log($"LOOK rift {label} {e.Hull} {e.Local.Embedded} soil {e.Local.SoilSeen(pose,p):F2} hull {e.damage.Integrity:F1} leak {e.damage.LeakCount} at {e.damage.LeakPoint:F3}");
                yield return shoot("rift-"+label,p-Vector3.right*1.55f,p,Vector3.up,62);
                yield return shoot("rift-"+label+"-close",p-Vector3.right*1.16f,p,Vector3.up,40);
            }
            yield return Park(-5);
            yield return View("intact");
            e.damage.Contact(p,Vector3.left,44,0);
            yield return Wait(12);
            yield return View("buried");
            yield return Park(-1.75f);
            yield return View("exposed");
            yield return Park(-5);
            yield return View("again");
            ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Pit,0,x+p.x,z+p.z,5,2,Vector2.right,4,.75f,.6f,8));
            yield return Wait(3);
            yield return View("dug");
            ImpactField.Reset();
            yield return Wait(3);
            yield return View("refilled");
            yield return Park(0);
            yield return View("clear");
        }

        public static IEnumerator Visit(Expedition e,string only,Camera shoot)
        {
            if(only=="crash-lamp") { Lamp(e); yield break; }
            var grounds=new[]{("soil",0),("sand",1),("dune",1),("rock",0),("snow",3)};
            var ways=new[]{("nose",72f,74f,0f,0f),("belly",0,84,0,0),("shallow",5,13,0,0),
                // Outside the matrix, with the speed that they have unless a view names one.
                ("hard",8,60,0,90),("dive",45,45,0,120),("slant",30,35,0,150),("side",0,75,90,80),("tail",-70,80,0,100),
                ("roof",0,84,180,60),("land",0,86,0,11),("skid",3,17,0,40)};
            foreach(var view in only.Split(','))
            {
            var words=view.Split('-');
            bool Has(string word) => Array.IndexOf(words,word)>=0;
            bool quiet=Has("log");
            if(Has("coastsave")) { yield return CoastSave(e,shoot,Has("film")); continue; }
            if(Has("seats")) { yield return Seats(e); continue; }
            if(Has("sill")) { yield return Sill(e,shoot,Has); continue; }
            if(Has("lash") && Has("ride")) { yield return LashedRide(e,shoot); continue; }
            if(Has("lash")) { yield return Lashing(e,shoot,!Has("fall"),!Has("save")); continue; }
            if(Has("trial")) { yield return Trial(e,shoot,Has,view,Array.Find(words,w=>float.TryParse(w,out _)) is string pace ? float.Parse(pace) : 90); continue; }
            if(Has("pits")) { yield return Pits(e,shoot,grounds,Has,quiet); continue; }
            if(Has("rift")) { yield return Rift(e,shoot); continue; }
            if(Has("cables")) { yield return Cables(e,shoot,quiet); continue; }
            if(Has("owner"))
            {
                yield return Owned(e);
                var turn=Quaternion.Inverse(e.Rotation);
                float over=e.Local.SurfaceRise;
                yield return shoot("crash-owner",turn*(new Vector3(-22,10,-15)+Vector3.up*over),turn*(Vector3.up*(over+2)),turn*Vector3.up,58);
                Debug.Log($"LOOK earth at the windows: {(GameObject.Find("Soil at the glass") is GameObject sheet && sheet ? sheet.GetComponent<MeshFilter>().sharedMesh.vertexCount : 0)} corners");
                if(Has("steps")) yield return Steps(e,shoot);
                if(Has("hatch")) yield return Hatch(e,shoot,"crash-owner-hatch");
                if(Has("film") || Has("ease")) yield return Pull(e,shoot,"crash-owner"+(Has("ease")?"-ease":""),Has("film"),Has("ease"));
                continue;
            }
            if(Has("cliff")) { yield return Cliffs(e,shoot,quiet); continue; }
            if(Has("ore")) { yield return Ores(e,shoot,view); continue; }
            if(Has("trike")) { yield return Bystanders(e,shoot); continue; }
            float named=0;
            foreach(var word in words) if(float.TryParse(word,out float number)) named=number;
            bool someGround=Array.Exists(grounds,g=>Has(g.Item1)), someWay=Array.Exists(ways,w=>Has(w.Item1));
            foreach(var (ground,world) in grounds)
            {
                if(someGround && !Has(ground)) continue;
                if(!Find(ground,world,out double x,out double z))
                {
                    Debug.LogError("No "+ground+" site");
                    yield break;
                }
                if(Has("cost"))
                {
                    yield return Fall(e,x,z,150,5,13);
                    yield return Shade(e);
                    yield return Fall(e,x,z,20,72,74);
                    Cost(e,x,z);
                    continue;
                }
                foreach(var (way,pitch,path,roll,usual) in ways)
                foreach(float speed in named>0 ? new[]{named} : usual>0 ? new[]{usual} : new[]{20f,60,150,400})
                {
                    if(someWay ? !Has(way) : usual>0) continue;
                    yield return Fall(e,x,z,speed,pitch,path,roll);
                    var f=e.Local;
                    string label=$"crash-{ground}-{way}-{speed:0}";
                    Tell(e,label);
                    if(Has("pull") && f.Embedded) { yield return Pull(e,shoot,label,Has("film"),Has("ease")); continue; }
                    if(Has("hatch")) { yield return Hatch(e,shoot,label); continue; }
                    if(Has("exit")) { yield return Leave(e,shoot,label); continue; }
                    if(quiet) continue;
                    var inverse=Quaternion.Inverse(e.Rotation);
                    var light=e.Rotation*-RenderSettings.sun.transform.forward;
                    float side=light.x>0 ? 1 : -1;
                    float top=OceanWorld.TryFloor(f.Latitude*OceanWorld.Radius,f.Longitude*OceanWorld.Radius,out float y) ? y-f.Position.y : 0;
                    IEnumerator Look(string name,Vector3 from,Vector3 to,float fov) =>
                        shoot(name,inverse*(from+Vector3.up*top),inverse*(to+Vector3.up*top),inverse*Vector3.up,fov);
                    // While the dust still hangs, then clear.
                    yield return Look(label+"-dust",new(side*30,9,-22),new(0,3,0),52);
                    for(int i=0;i<900 && e.weather.Crash.DustCount>0;i++) e.weather.Crash.Tick(e,1f/20);
                    for(int i=0;i<6;i++) yield return null;
                    yield return Look(label,new(side*26,8,-20),new(0,2,0),50);
                    yield return Look(label+"-near",new(side*11,2.6f,-8),new(0,1.2f,1),56);
                    yield return Look(label+"-high",new(side*20,34,-24),new(0,0,0),56);
                    var seat=(Vector3)typeof(Expedition).GetProperty("HelmEye",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                    var eye=e.transform.TransformPoint(seat);
                    yield return shoot(label+"-helm",eye,eye+new Vector3(0,-.12f,1),Vector3.up,72);
                }
            }
            }
        }
    }
}
