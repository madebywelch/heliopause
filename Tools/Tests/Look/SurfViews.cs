using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The water's edge where it is hardest to get right: foam that must move,
    // night, storms, other frame rates and a drowned trike.
    // HELIOPAUSE_LOOK_VIEWS=surf/flow.night picks parts, and surf takes them all.
    public static partial class LookViews
    {
        static void Judge(bool passed,string label) { Log($"{label}"); Expect(passed,label); }

        static void Sun(double east,double north,float deck,float bearing,float low,float high,float aside)
        {
            double R=OceanWorld.Radius;
            double epoch=0, best=1e9;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/4000)
            {
                var star=SolarSystem.Surface(OceanWorld.World,east/R,north/R,deck,BinarySystem.Time+t);
                if(star.Direction.y<low || star.Direction.y>high || high>0 && star.Visibility<.99f) continue;
                double turn=Math.Abs(Mathf.DeltaAngle(bearing+aside,Mathf.Atan2(star.Direction.x,star.Direction.z)*Mathf.Rad2Deg));
                if(turn<best) { best=turn; epoch=t; }
            }
            BinarySystem.Reset(BinarySystem.Time+epoch);
        }

        static IEnumerator Surf()
        {
            var selected=(Only+"/").Split('/')[1].Split('.',StringSplitOptions.RemoveEmptyEntries);
            bool Part(string part,bool byDefault=true) => selected.Length==0 ? byDefault : Array.IndexOf(selected,part)>=0;
            bool dead=Part("dead",game.Trike!=null);
            if(dead && game.Trike==null)
                throw new InvalidOperationException("surf/dead needs a trike. Set HELIOPAUSE_SHIP=Dray.");
            if(!Beach(out double east,out double north,out float deck,out float bearing,out _)) throw new InvalidOperationException("No beach");
            double R=OceanWorld.Radius;
            Sun(east,north,deck,bearing,.20f,.34f,50);
            game.Local.ManualEntry(east/R,north/R,deck+3,Vector3.zero);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.StopTurn(Quaternion.identity);
            yield return Frames(20);
            if(!game.GearDown) yield return Tap(Key.L);
            for(int i=0;i<900 && game.Hovering;i++) { if(i==60) Press(Key.C); yield return Frames(1); }
            Press();
            yield return Frames(40);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(120);
            var sea=Vector3.ProjectOnPlane(Quaternion.Inverse(game.Rotation)*(Quaternion.Euler(0,bearing,0)*Vector3.forward),Vector3.up).normalized;
            float yaw=Mathf.Atan2(sea.x,sea.z)*Mathf.Rad2Deg, edge=0;
            for(float r=15;r<75 && edge==0;r+=.25f) if(game.Local.Position.y+(game.Rotation*Ground(sea*r)).y<-OpenOcean.Draft-.05f) edge=r;
            Vector3 At(float r) => Ground(sea*(edge+r));
            var side=Vector3.Cross(Up,sea);
            Log($"surf edge {edge:F1} landed {!game.Hovering} gravity {Orbit.GravityAt(0):F2}");
            Place(At(-6),yaw);
            for(int i=0;i<2;i++) { yield return Frames(4); yield return Eyes("surf-ready"); while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1); }
            IEnumerator[] parts={Part("flow")?Flow(At,yaw,sea,side):null,Part("crouch")?Crouch(At,yaw,sea,side):null,Part("back")?Back(At,yaw,sea,side):null,
                Part("rates")?Rates(At,yaw,sea,side):null,Part("drips")?Drips(At,yaw,sea,side):null,Part("fast")?Fast(At,yaw,sea,side):null,dead?DeadTrike(At,yaw,sea,side):null,
                Part("storm")?Storm(At,yaw,sea,side):null,Only.Contains("cost")?SurfCost(At,yaw):null};
            foreach(var part in parts) if(part!=null) { deadline=UnityEditor.EditorApplication.timeSinceStartup+600; Time.captureDeltaTime=1f/30; Press(); yield return part; }
            deadline=UnityEditor.EditorApplication.timeSinceStartup+600;
            Time.captureDeltaTime=1f/30;
            if(Part("night"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                Sun(east,north,deck,bearing,-.9f,-.35f,0);
                yield return Frames(150);
                yield return Night(At,yaw,sea,side);
            }
        }

        // Does the foam travel with the sheet, or is a still pattern uncovered?
        static IEnumerator Flow(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            Place(at(-7),yaw);
            yield return Frames(30);
            Vector3 eye=at(-.6f)+Up*2.6f, mark=at(.6f);
            for(int i=0;i<90;i++)
            {
                yield return null;
                Aim(eye,mark);
                if(i%3!=0) continue;
                Log($"flow {i/30f:F2} s water {Submerged(mark):F3} at -1 {Submerged(at(-1)):F3}");
                yield return Snap($"surf-flow-{i/3:D2}",eye,mark,46);
            }
        }

        // The wearer's own eyes, crouched where the sheets end.
        static IEnumerator Crouch(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            foreach(var (label,row,turn,pitch) in new[]{("sea",-.4f,8f,14f),("along",.2f,82f,12f),("land",1.4f,175f,8f)})
            {
                Place(at(row),yaw+turn);
                for(int i=0;i<150;i++)
                {
                    Press(Key.LeftCtrl);
                    if(i<2) Face(yaw+turn,pitch);
                    yield return null;
                    if(i>=40 && i%22==0) { Log($"crouch {label} {i} crouched {game.Feet.Crouched} {Feet()}"); yield return Eyes($"surf-crouch-{label}-{i/22}"); }
                }
                Press();
                yield return Frames(12);
            }
        }

        // Out in the breakers with the back to the sea.
        static IEnumerator Back(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            Place(at(8),yaw+180);
            for(int i=0;i<330;i++)
            {
                Press();
                Face(yaw+(i<150?180:115),2);
                yield return null;
                if(i>=30 && i%30==0) { Log($"back {i} {Feet()}"); yield return Eyes($"surf-back-{i/30:D2}"); }
            }
        }

        static float WetAt(Vector3 point,int channel)
        {
            var map=(RenderTexture)Get(Sea,"field");
            var frame=Shader.GetGlobalVector("_WadeFrame");
            if(!map || frame.z<=0) return -1;
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(map,0,TextureFormat.RGBAFloat);
            read.WaitForCompletion();
            var cells=read.GetData<Color>();
            var p=game.Rotation*point;
            float best=0;
            for(int j=-3;j<=3;j++) for(int i=-3;i<=3;i++)
            {
                int x=(int)(((p.x-frame.x)*frame.z+.5f)*map.width)+i, y=(int)(((p.z-frame.y)*frame.z+.5f)*map.height)+j;
                if(x<0 || y<0 || x>=map.width || y>=map.height) continue;
                best=Mathf.Max(best,Mathf.Abs(cells[y*map.width+x][channel]));
            }
            return best;
        }

        static void Private(string name,object value) => Sea.GetType().GetField(name,Instance).SetValue(Sea,value);

        // Single events, such as a boot that lands, at several frame rates.
        // Each is thrown on one frame, on its own patch. How many are drawn?
        static IEnumerator Rates(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            foreach(bool quiet in new[]{false,true})
            foreach(int rate in new[]{15,30,45,60,75,90,120,144})
            {
                Time.captureDeltaTime=1f/rate;
                Place(at(-9),yaw);
                yield return Frames(6);
                Private("world",-1);
                yield return Frames(3);
                var spots=new Vector3[24];
                for(int k=0;k<24;k++)
                {
                    spots[k]=at(-6-k%4*.9f)+side*((k/4-2.5f)*1.0f);
                    spots[k]=Ground(spots[k]);
                    Private("calm",quiet?20f:0f);
                    Call(Sea,"Soak",spots[k],.2f,.9f);
                    // An uneven number of frames, so the beat drifts past.
                    yield return Frames(1+k%3);
                }
                Private("calm",quiet?20f:0f);
                yield return Frames(rate/3);
                int kept=0;
                for(int k=0;k<24;k++) if(WetAt(spots[k],3)>.2f) kept++;
                Judge(kept>=23,$"{kept} of 24 drops darken {(quiet?"dry sand":"a lively beach")} at {rate} frames a second");
            }
            // The same splash in still shallows, thirty times at each rate.
            float high=0, low=1;
            foreach(int rate in new[]{15,30,60,120})
            {
                Time.captureDeltaTime=1f/rate;
                Place(at(-4),yaw);
                yield return Frames(rate/2);
                float sum=0, foam=0; int none=0;
                for(int k=0;k<30;k++)
                {
                    Private("world",-1);
                    yield return Frames(2+k%3);
                    var spot=at(3+k%5*.4f)+side*(k%7-3)*.5f;
                    Private("calm",0f);
                    Call(Sea,"Disturb",spot+Up*Submerged(spot),Vector3.zero,.14f,-.5f,.8f,1f/30);
                    yield return Frames(1);
                    float t=0;
                    while(t<.049f) { yield return Frames(1); t+=1f/rate; }
                    float f=WetAt(spot,2), h=WetAt(spot,0);
                    sum+=h; foam+=f;
                    if(f<.05f) none++;
                }
                Judge(none==0,FormattableString.Invariant($"splashes at {rate} frames a second raise rings of {1000*sum/30:F1} mm and foam {foam/30:F2}, {none} of 30 lost"));
                (low,high)=(Mathf.Min(low,sum/30),Mathf.Max(high,sum/30));
            }
            Judge(high<2.2f*low,FormattableString.Invariant($"and the rings stand {1000*low:F1} to {1000*high:F1} mm high at any rate"));
            Time.captureDeltaTime=1f/30;
        }

        // A wet suit on dry sand, soon after it left the sea and a while later.
        static IEnumerator Drips(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            float along=Mathf.Atan2(side.x,side.z)*Mathf.Rad2Deg;
            foreach(int rate in new[]{30,60})
            foreach(float wait in new[]{0f,17f})
            {
                Time.captureDeltaTime=1f/rate;
                Private("world",-1);
                Place(at(12),yaw);
                yield return Frames(rate);
                Place(at(-6),along);
                Press();
                yield return Frames((int)(wait*rate)+4);
                Place(at(-6)-side*3,along);
                yield return Frames(2);
                float soaked=game.Visor.Soaked.Height;
                // Stride and stance change how much of the centre line gets wet.
                // Test the sand under each planted boot after the walk.
                var prints=new System.Collections.Generic.List<Vector3>();
                var feet=game.Feet;
                for(int i=0;i<rate*2;i++)
                {
                    int before=feet.Contacts;
                    Press(Key.W);
                    yield return null;
                    if(feet.Contacts==before) continue;
                    if(!feet.TryLeg(feet.StridePhase<1,out _,out var sole)) throw new InvalidOperationException("No visible boots");
                    prints.Add(sole);
                }
                Press();
                yield return Frames(2);
                int wet=0;
                foreach(var print in prints) if(WetAt(print,3)>.15f) wet++;
                bool trail=prints.Count>=2 && Vector3.Distance(prints[0],prints[prints.Count-1])>.5f;
                Judge(soaked>0 && trail && wet==prints.Count,FormattableString.Invariant($"{wait:F0} s out of the sea at {rate} frames a second, soaked to {soaked:F2} m, {wet} of {prints.Count} boot prints are wet"));
                yield return Snap($"surf-drips-{rate}-{wait:F0}s",at(-7.5f)+side*2.2f+Up*1.5f,at(-6)-side*.4f,56);
            }
            Time.captureDeltaTime=1f/30;
        }

        // The same drive and the same walk at four frame rates.
        static IEnumerator Fast(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            var clock=BinarySystem.Time;
            foreach(int rate in new[]{8,20,60,120})
            {
                Time.captureDeltaTime=1f/rate;
                Place(at(-3),yaw);
                yield return Frames(rate/4+1);
                var from=game.transform.position;
                for(int i=0;i<rate*5;i++) { Press(Key.W); yield return null; if(i%rate==rate-1) Log($"fast walk {rate} fps {i/rate+1} s {(game.transform.position-from).magnitude:F2} m {Feet()}"); }
                Press();
                var body=game.transform.position;
                yield return Snap($"surf-fast-walk-{rate}",body+side*3+Up*1.7f,body+Up*.6f,54);
                if(game.Trike==null) continue;
                Call(game.Trike,"RestoreFlood",false);
                yield return Mount(at(-12),yaw);
                Face(0,14);
                from=game.Trike.Root.position;
                for(int i=0;i<rate*4;i++)
                {
                    Press(Key.W); yield return null;
                    if(i%rate==rate-1) Log($"fast drive {rate} fps {i/rate+1} s {(game.Trike.Root.position-from).magnitude:F2} m {Works()}");
                    if(i==(int)(rate*2.2f)) { var m=game.Trike.Root.position; yield return Snap($"surf-fast-drive-{rate}",m+side*4+Up*1.7f+sea*.8f,m+Up*.4f,54); }
                }
                Press();
                Call(game.Trike,"ReleaseRider");
                yield return Frames(3);
                Stand(at(-22)+side*5,yaw);
            }
            Time.captureDeltaTime=1f/30;
        }

        // Out of the sea with a drowned trike, by hand, through the breakers.
        static IEnumerator DeadTrike(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            var trike=game.Trike;
            var root=trike.Root;
            foreach(var (label,row) in new[]{("shallow",5f),("deep",11f)})
            {
                deadline=UnityEditor.EditorApplication.timeSinceStartup+600;
                Call(trike,"RestoreFlood",false);
                yield return Mount(at(row),yaw);
                Call(trike,"RestoreFlood",true);
                Face(0,14);
                yield return Frames(30);
                yield return Eyes($"surf-dead-{label}-eyes");
                int i=0;
                for(;i<30*110;i++)
                {
                    Press(Key.S);
                    yield return null;
                    if(i%60==0) Log($"dead {label} {i/30} s {Vector3.Dot(root.position-at(0),sea):F1} m out up {Vector3.Dot(root.up,Up):F2} {Works()}");
                    if(i is 200 or 500 or 900) { yield return Eyes($"surf-dead-{label}-{i/30}s"); var m=root.position+Up*.6f; yield return Snap($"surf-dead-{label}-side-{i/30}s",m+side*3.8f+Up*.8f,m,52); }
                    if(Vector3.Dot(root.position-at(0),sea)<-2.5f) break;
                }
                Press();
                Log($"dead {label} came ashore after {i/30f:F1} s, {Works()}");
                yield return Frames(20);
                yield return Eyes($"surf-dead-{label}-ashore");
                Call(trike,"ReleaseRider");
                yield return Frames(6);
                Place(root.position+side*1.6f-sea*.4f,0);
                for(int k=0;k<90;k++) { Look(root.position+Up*.5f); yield return null; }
                yield return Eyes($"surf-dead-{label}-beside");
                Log($"dead {label} prompt {game.Prompt} | {game.Message}");
            }
            // Step off one that lies over the head.
            yield return Mount(at(17),yaw);
            yield return Frames(20);
            Call(trike,"ReleaseRider");
            for(int i=0;i<90;i++) { yield return null; if(i%15==0) Log($"dead step off {i/30f:F1} s {Feet()}"); }
            yield return Eyes("surf-dead-off");
            Look(root.position+Up*.5f);
            yield return Frames(20);
            yield return Eyes("surf-dead-below");
            Call(trike,"RestoreFlood",false);
            Stand(at(-22)+side*5,yaw);
        }

        static IEnumerator Storm(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            foreach(var sky in new[]{WeatherPreset.Rain,WeatherPreset.Squall,WeatherPreset.Hurricane})
            {
                deadline=UnityEditor.EditorApplication.timeSinceStartup+600;
                Place(at(-8),yaw);
                if(!game.weather.DebugPanel.Set(game,sky)) { Log($"storm {sky.ToString()} unavailable"); continue; }
                yield return Frames(300);
                var air=game.weather.Airflow;
                Log($"storm {sky.ToString()} wind {air.Wind.magnitude:F1} storm {air.Storm:F2} rain {air.Rain:F2}");
                foreach(var (label,row,turn,pitch) in new[]{("edge",-2.5f,12f,12f),("along",-1.5f,80f,8f),("feet",-1f,10f,55f)})
                {
                    Place(at(row),yaw+turn);
                    Face(yaw+turn,pitch);
                    for(int i=0;i<61;i++) { yield return null; if(i is 30 or 60) yield return Eyes($"surf-storm-{sky}-{label}-{i/30}"); }
                }
                Place(at(-3),yaw);
                var from=game.transform.position;
                for(int i=0;i<300;i++)
                {
                    Press(Key.W); yield return null;
                    if(i%30==0) Log($"storm {sky.ToString()} walk {i/30} s {Vector3.Dot(game.transform.position-at(0),sea):F1} m out {Feet()}");
                    if(i is 90 or 180 or 270) { var b=game.transform.position; yield return Snap($"surf-storm-{sky}-walk-{i/30}s",b+side*4-sea*2+Up*2,b+Up*1,58); yield return Eyes($"surf-storm-{sky}-eyes-{i/30}s"); }
                }
                Press();
                var stood=game.transform.position;
                for(int i=0;i<180;i++) yield return null;
                Log($"storm {sky.ToString()} left alone drifts {(game.transform.position-stood).magnitude:F1} m {Feet()}");
            }
        }

        // What the shore costs from six lenses. Put an older Shore folder beside
        // it with its shaders renamed Heliopause/Before/..., and the two take
        // turns every few frames of one run. Other programs on the machine then
        // slow both alike, and the difference stands.
        static IEnumerator SurfCost(Func<float,Vector3> at,float yaw)
        {
            var names=new[]{"Breakers","Wet Basalt","Submersion"};
            var pairs=new System.Collections.Generic.List<(Material on,Shader now,Shader before)>();
            var worn=new System.Collections.Generic.HashSet<Material>();
            foreach(var m in Resources.FindObjectsOfTypeAll<Material>())
                foreach(var name in names)
                    if(m.shader && m.shader.name=="Heliopause/"+name && Shader.Find("Heliopause/Before/"+name) is Shader old && worn.Add(m)) pairs.Add((m,m.shader,old));
            Log($"cost swaps {pairs.Count} materials");
            void Wear(bool old) { foreach(var (on,now,before) in pairs) on.shader=old?before:now; }
            foreach(var (label,row,turn,pitch) in new[]{("inland",-9f,180f,4f),("feet",-.6f,10f,52f),("along",-1.5f,80f,8f),("sea",-2.5f,12f,10f),("breakers",7f,180f,4f),("under",19f,0f,0f)})
            {
                deadline=UnityEditor.EditorApplication.timeSinceStartup+900;
                Place(at(row),yaw+turn);
                yield return Frames(20);
                Face(yaw+turn,pitch);
                foreach(bool old in new[]{true,false}) { Wear(old); yield return Frames(20); while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1); }
                var timing=new FrameTiming[1];
                var gains=new System.Collections.Generic.List<double>();
                var sums=new[]{new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>()};
                double Middle(System.Collections.Generic.List<double> v) { v.Sort(); return v.Count>0 ? v[v.Count/2] : 0; }
                double last=0;
                for(int block=0;block<80;block++)
                {
                    bool old=pairs.Count>0 && block%2==0;
                    Wear(old);
                    var here=new System.Collections.Generic.List<double>();
                    for(int i=0;i<12;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        // Its answers are a few frames old.
                        if(i>5 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) here.Add(timing[0].gpuFrameTime);
                    }
                    double middle=Middle(here);
                    sums[old?1:0].Add(middle);
                    if(!old && block>0) gains.Add(middle-last);
                    last=middle;
                }
                Wear(false);
                double before=Middle(sums[1]), after=Middle(sums[0]);
                Log($"cost {label} {game.eyes.pixelWidth}x{game.eyes.pixelHeight} before {before:F2} (least {(sums[1].Count>0?sums[1][0]:0):F2}) after {after:F2} (least {sums[0][0]:F2}) ms, {Middle(gains):+0.00;-0.00} ms from turn to turn, water on the main thread {Milliseconds(200,()=>Call(Sea,"Tick",1/60f)):F3} ms");
                yield return Eyes($"surf-cost-{label}");
            }
        }

        static IEnumerator Night(Func<float,Vector3> at,float yaw,Vector3 sea,Vector3 side)
        {
            Log($"night sun {SolarSystem.Observe(game).Direction} exposure {game.eyes.GetComponent<CameraResponse>()?.ExposureEV:F2}");
            Place(at(-3),yaw+15);
            Face(yaw+15,14);
            yield return Frames(120);
            yield return Eyes("surf-night-foot");
            if(game.Trike==null) yield break;
            Call(game.Trike,"RestoreFlood",false);
            yield return Mount(at(-4),yaw);
            Face(0,14);
            yield return Frames(90);
            for(int i=0;i<4;i++) { yield return Frames(30); yield return Eyes($"surf-night-beam-{i}"); }
            var root=game.Trike.Root;
            for(int i=0;i<150;i++)
            {
                Press(Key.W); yield return null;
                if(i%30!=0) continue;
                Log($"night drive {i/30} s {Works()}");
                yield return Eyes($"surf-night-drive-{i/30}");
                yield return null;
                var m=root.position+Up*.5f;
                yield return Snap($"surf-night-side-{i/30}",m+side*4.5f+sea*2.5f+Up*1.1f,m+sea*1.5f,58);
            }
            Press();
        }
    }
}
