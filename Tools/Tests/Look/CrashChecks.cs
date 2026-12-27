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
    // cost measures. crash-cliff flies into steep faces, crash-trike buries the
    // wheels of a parked trike and its owner. Several views are separated by commas. Copied into an isolated project by render.sh.
    public static class CrashChecks
    {
        public delegate IEnumerator Camera(string label,Vector3 eye,Vector3 target,Vector3 up,float fov);
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;

        static bool Find(string ground,int world,out double x,out double z)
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

        static IEnumerator Fall(Expedition e,double x,double z,float speed,float pitch,float path,float roll=0)
        {
            ImpactField.Reset();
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

        static void Tell(Expedition e,string label)
        {
            var f=e.Local;
            var nose=e.Rotation*Vector3.forward;
            Debug.Log(FormattableString.Invariant($"LOOK {label}: buried {f.Buried*100:F0}% depth {f.BurialDepth:F1} m stop {f.Soil.Travel:F1} m in {f.Soil.Clock:F2} s peak {f.Soil.Peak/9.81f:F0} g entry {f.Soil.EntrySpeed:F0} held {f.Embedded} active {f.Active} nose {Mathf.Asin(nose.y)*Mathf.Rad2Deg:F0} up {(e.Rotation*Vector3.up).y:F2} rock {f.Soil.Rock:F2} hull {e.damage.Integrity:F0}% leaks {e.damage.LeakCount} legs {e.damage.LegsIntact} strokes {ImpactField.Count} cover {e.HatchCover:F1} lost {e.Lost} worst frame {worst:F0} ms, metal still after {bent} frames"));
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
            if(e.Trike==null || !Find("soil",0,out double x,out double z)) { Debug.LogError("crash-trike needs a Sounder and level soil"); yield break; }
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

        // Dig out, look back, climb in again, brace the frame and pull free.
        static IEnumerator Leave(Expedition e,Camera shoot,string label)
        {
            object Call(string name,params object[] with) => typeof(Expedition).GetMethod(name,Hidden).Invoke(e,with);
            IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return null; }
            for(int i=0;i<900 && e.weather.Crash.DustCount>0;i++) e.weather.Crash.Tick(e,1f/20);
            Call("SetStation",Expedition.Station.Walking);
            yield return Frames(60);
            Debug.Log(FormattableString.Invariant($"LOOK exit {label} station {e.Seat} cover {e.HatchCover:F1} ready {e.steps.Ready} hint {e.steps.HatchHint}"));
            Call("DigOut");
            yield return Frames(30);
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

        public static IEnumerator Visit(Expedition e,string only,Camera shoot)
        {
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
            if(Has("cliff")) { yield return Cliffs(e,shoot,quiet); continue; }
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
