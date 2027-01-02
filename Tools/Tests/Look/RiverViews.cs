using System;
using System.Collections;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.Profiling;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-river")]
        static IEnumerator VesperRiver(Vector3 spot,Vector3 light)
        {
            return ChannelView(false,false);
        }

        [LookView("river-flight")]
        static IEnumerator RiverFlight(Vector3 spot,Vector3 light) => ChannelView(true,false);

        [LookView("river-mouth")]
        static IEnumerator RiverMouth(Vector3 spot,Vector3 light) => ChannelView(true,false,true);

        [LookView("floating-plates")]
        static IEnumerator FloatingPlates(Vector3 spot,Vector3 light) => ChannelView(false,false,true,true);

        static IEnumerator RaftView(double x,double z,Vector2 d,int surveyed,Action captured)
        {
            BinarySystem.Reset(Hour(new Strand{East=x,North=z,Out=d},.45f,.72f,.4f));
            game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,18,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int frame=0;frame<180;frame++)
            {
                game.weather.Simulate(game,1f/60);
                yield return Frames(1);
            }
            var flora=game.weather.GetComponent<FloraField>();
            flora.Refresh(true);
            flora.SurveySilver(x,z);
            int best=0;
            Vector3 wader=default,aim=default;
            foreach(var leaf in flora.plates)
            {
                int count=0;
                foreach(var other in flora.plates)
                {
                    double dx=other.x-leaf.x,dz=other.z-leaf.z;
                    if(dx*dx+dz*dz<6) count++;
                }
                if(count<=best) continue;
                foreach(float side in new[]{1.8f,-1.8f,0})
                {
                    double u=leaf.x+leaf.lee.x*3-leaf.lee.y*side;
                    double v=leaf.z+leaf.lee.y*3+leaf.lee.x*side;
                    if(OceanWorld.OverlapsRock(u,v,.3f) || !OceanWorld.TryFloor(u,v,out float floor) ||
                        floor>leaf.level+.3f) continue;
                    wader=Place(u,v,leaf.level+1.45f);
                    aim=Place(leaf.x,leaf.z,leaf.level+.24f);
                    best=count;
                    break;
                }
            }
            Debug.Log($"LOOK floating plates at {x},{z} total {flora.plates.Count} in frame {best}");
            if(best>=4 || best>=2 && surveyed>=3)
            {
                flora.HidePlates=true;
                try { yield return Still("floating-plates-before",wader,aim,Plumb,53); }
                finally { flora.HidePlates=false; }
                yield return Still("floating-plates",wader,aim,Plumb,53);
                captured();
            }
        }

        [LookView("river-flight-cost")]
        static IEnumerator RiverFlightCost(Vector3 spot,Vector3 light) => ChannelView(true,true);

        [LookView("river-mist")]
        static IEnumerator RiverMist(Vector3 spot,Vector3 light) => ChannelView(false,false,morning:true);

        [LookView("river-moon")]
        static IEnumerator RiverMoon(Vector3 spot,Vector3 light) => ChannelView(false,false,moon:true);

        // Choose a real night with a low, bright moon over the channel.
        static double RiverMoonHour(Vector2 ahead,float level)
        {
            double hour=0;
            float best=0;
            for(double t=0;t<12*SolarSystem.Period;t+=600)
            {
                if(SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,level,t).Direction.y>-.3f) continue;
                BinarySystem.Reset(t);
                float shine=SatelliteLight.Moon(game,out var direction);
                float along=Vector2.Dot(ahead,new Vector2(direction.x,direction.z));
                float score=shine*(1+.8f*along)/(1+5*Mathf.Abs(direction.y-.24f));
                if(score>best) (best,hour)=(score,t);
            }
            if(best<=0) throw new InvalidOperationException("No moon above the river at night");
            return hour;
        }

        static IEnumerator ChannelView(bool flight,bool timing,bool mouth=false,bool plates=false,bool morning=false,bool moon=false)
        {
            if(plates) { HideShip(true); deadline+=1800; }
            if(flight)
            {
                var low=FlightSettings.Parse(game.Settings.Write());
                low.Choose("Low");
                low.Revision++;
                game.Settings=low;
                PictureOptions.Forced=true;
                yield return Frames(4);
                PictureOptions.Forced=false;
            }
            Helmet(false);
            game.enabled=false;
            game.SelectTerrain(4);
            // Find a wet triangle inland, with a bank on one side and a
            // stretch of open channel turning away from the camera.
            var dice=new System.Random(77553);
            double e=0,n=0;
            float level=0;
            Vector2 ahead=default;
            if(plates)
            {
                // The flight needs a long, deep channel. A wader needs quiet
                // shallows within reach of both river water and the sea.
                int surveyed=0;
                for(int k=0;k<360000;k++)
                {
                    int x=dice.Next(-45000,45000)*4,z=dice.Next(-45000,45000)*4;
                    var river=OceanWorld.RiverTriangle(x,z);
                    if(river.y is <=0 or >3 || river.x>river.y-.35f) continue;
                    int best=0;
                    for(int i=-80;i<=80;i+=16)
                    for(int j=-80;j<=80;j+=16)
                    {
                        int u=x+i,v=z+j;
                        var bank=OceanWorld.RiverTriangle(u,v);
                        if(bank.y-bank.x is <.36f or >1.42f) continue;
                        int shallow=0;
                        for(int a=-16;a<=16;a+=8)
                        for(int b=-16;b<=16;b+=8)
                        {
                            var p=OceanWorld.RiverTriangle(u+a,v+b);
                            if(p.y-p.x is >=.36f and <=1.42f && Mathf.Abs(p.y-bank.y)<.035f) shallow++;
                        }
                        if(shallow<=best || !FloraField.PlateMouth(u,v,out var lee)) continue;
                        (best,e,n,ahead)=(shallow,u,v,lee);
                    }
                    if(best<5) continue;
                    bool captured=false;
                    yield return RaftView(e,n,ahead,surveyed,()=>captured=true);
                    if(captured) yield break;
                    if(++surveyed>=12) break;
                }
                throw new InvalidOperationException($"No raft in {surveyed} shallow banks");
            }
            if(mouth)
            {
                // Follow wet contact triangles into zero standing water with
                // the bed still submerged. Reject isolated shallow pools.
                for(int k=0;k<180000 && ahead==default;k++)
                {
                    e=dice.Next(-45000,45000)*4;
                    n=dice.Next(-45000,45000)*4;
                    var start=OceanWorld.RiverTriangle(e,n);
                    if(start.y is <.08f or >3 || start.x>start.y-1.5f) continue;
                    for(int i=0;i<16;i++)
                    {
                        float a=i*Mathf.PI/8;
                        var d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                        Vector2 At(int m) => OceanWorld.RiverTriangle(e+d.x*m,n+d.y*m);
                        if(At(240).y>0 || At(240).x>-2 || At(540).x>-5 || At(-48).y<=start.y) continue;
                        int crossing=0;
                        bool wet=true;
                        for(int m=-48;m<=240;m+=4)
                        {
                            var c=At(m);
                            if(c.x>c.y-.35f) { wet=false; break; }
                            if(c.y==0 && crossing==0) crossing=m;
                        }
                        if(!wet || crossing<=0) continue;
                        Debug.Log($"LOOK mouth {e},{n} stage {start.y} sea at {crossing} m bed {At(crossing).x}");
                        ahead=d;
                        level=start.y;
                        break;
                    }
                }
            }
            else for(int k=0;k<60000 && ahead==default;k++)
            {
                e=dice.Next(-30000,30000)*4+1.25;
                n=dice.Next(-30000,30000)*4+2.5;
                level=OceanWorld.Waterline(e,n);
                if(level is <8 or >65 || OceanWorld.ChartHeight(e,n)>level-1.7f) continue;
                bool Wet(double x,double z) => OceanWorld.Waterline(x,z)>OceanWorld.ChartHeight(x,z)+.6f;
                for(int i=0;i<16;i++)
                {
                    float a=i*Mathf.PI/8;
                    var d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                    if(Wet(e+d.x*45,n+d.y*45) && Wet(e+d.x*88,n+d.y*88) &&
                        !Wet(e-d.y*32,n+d.x*32) && Wet(e+d.y*24,n-d.x*24))
                    {
                        if(flight && (!Wet(e+d.x*175,n+d.y*175) || !Wet(e+d.x*310,n+d.y*310) ||
                            !Wet(e+d.x*490,n+d.y*490))) continue;
                        ahead=d;
                        break;
                    }
                }
            }
            if(ahead==default) throw new InvalidOperationException("No matching channel found");
            var chart=new TerrainChart();
            float remote=-chart.Elevation(e,n,4);
            game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,level+(flight?118:46),Vector3.zero);
            game.StopTurn(Quaternion.identity);
            if(moon)
            {
                HideShip(true);
                var across=new Vector2(ahead.y,-ahead.x);
                double hour=RiverMoonHour((ahead+across).normalized,level);
                BinarySystem.Reset(hour);
                Set("Sun",SolarSystem.Observe(game));
                game.weather.Airflow.Seek((float)hour,level,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            }
            if(morning)
            {
                var day=WorldClimate.DayAt(0,game.Latitude,game.SurfaceAngle,level,0);
                BinarySystem.Reset(day.Sunrise+.045*day.Length);
                Set("Sun",SolarSystem.Observe(game));
            }
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<180;i++)
            {
                game.weather.Simulate(game,1f/60);
                yield return Frames(1);
            }
            if(morning || moon)
            {
                // Walk out to the first dry contact on the near bank.
                double x=e,z=n;
                float ground=level;
                for(int m=1;m<=32;m++)
                {
                    x=e-ahead.y*m;
                    z=n+ahead.x*m;
                    ground=OceanWorld.RiverTriangle(x,z).x;
                    if(ground>=OceanWorld.Waterline(x,z)) break;
                }
                var bank=Place(x,z,Mathf.Max(level,ground)+1.65f);
                var bend=Place(e+ahead.x*36,n+ahead.y*36,level+1);
                if(moon)
                {
                    float shine=SatelliteLight.Moon(game,out var direction);
                    Debug.Log($"LOOK river moon {x},{z} strength {shine} direction {direction}");
                    float reach=Mathf.Max(4,new Vector2((float)(e-x),(float)(n-z)).magnitude);
                    bend=Place(e+ahead.x*reach,n+ahead.y*reach,level-.20f*reach);
                }
                game.eyes.transform.SetPositionAndRotation(bank,Quaternion.LookRotation(bend-bank,Vector3.up));
                game.eyes.fieldOfView=55;
                var plants=game.weather.GetComponent<FloraField>();
                for(int i=0;i<240 || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Debug.Log($"LOOK river bank {x},{z} level {level} light {game.weather.daylight.intensity} mist {game.weather.Damp.Mist}");
                Save(moon?"river-moon":"river-mist");
                yield break;
            }
            bool streamed=OceanWorld.TryFloor(e,n,out float floor);
            var sea=new SeaState();
            var air=game.weather.Airflow;
            sea.Sample(e,n,air,air.SeaTime);
            sea.Surface(Vector3.zero,out float hull);
            var feet=Place(e,n,floor);
            float suit=game.Waters.Depth(feet);
            var depth=typeof(FaunaField).GetMethod("Depth",BindingFlags.Static|BindingFlags.NonPublic);
            float animal=(float)depth.Invoke(null,new object[]{e,n,floor});
            Debug.Log($"LOOK river {e},{n} level {level} streamed {streamed} remote {remote} chart {-chart.Elevation(e,n,4)} hull {hull} suit/CrewSuit {suit} animal {animal} fetch {OceanWorld.Coast(e,n).y}");
            var eye=Place(e-ahead.x*24-ahead.y*12,n-ahead.y*24+ahead.x*12,level+22);
            var target=Place(e+ahead.x*42,n+ahead.y*42,level);
            if(!flight) yield return Still("vesper-river",eye,target,Vector3.up,57);
            else
            {
                Vector3 Along(float forward,float left,float rise) =>
                    Place(e+ahead.x*forward-ahead.y*left,n+ahead.y*forward+ahead.x*left,level+rise);
                var mesh=game.weather.Islands.River;
                if(!mesh) throw new InvalidOperationException("Missing river strip");
                Debug.Log($"LOOK reach {ahead} vertex capacity {mesh.vertexCount} indices {mesh.GetIndexCount(0)} mesh bytes {Profiler.GetRuntimeMemorySizeLong(mesh)}");
                if(timing)
                {
                    var islands=game.weather.Islands;
                    var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    T Field<T>(string key) => (T)typeof(IslandStream).GetField(key,flags).GetValue(islands);
                    Debug.Log($"LOOK reach managed buffers {islands.WaterBufferBytes()} bytes");
                    // Force fresh charts without moving the camera. Cycle through
                    // all wet slots so the sample includes banks and open water.
                    var pending=typeof(IslandStream).GetField("newWater",flags);
                    var trace=(Action<int,int>)typeof(IslandStream).GetMethod("TraceWater",flags)
                        .CreateDelegate(typeof(Action<int,int>),islands);
                    int x=Field<int>("riverX"), z=Field<int>("riverZ");
                    ulong wet=Field<ulong>("wetSlots");
                    var watch=new System.Diagnostics.Stopwatch();
                    foreach(bool full in new[]{true,false})
                    {
                        ulong remaining=wet;
                        var times=new List<double>();
                        for(int k=0;k<64;k++)
                        {
                            if(remaining==0) remaining=wet;
                            pending.SetValue(islands,full ? wet : remaining & (~remaining+1UL));
                            remaining &= remaining-1;
                            watch.Restart();
                            trace(x,z);
                            watch.Stop();
                            times.Add(watch.Elapsed.TotalMilliseconds);
                            yield return Frames(1);
                        }
                        ReachTimes(full ? "forced full" : "one wet tile",times);
                    }
                }
                IEnumerator View(string name,Vector3 from,Vector3 to,float fov)
                {
                    if(!timing) return Still(name,from,to,Vector3.up,fov);
                    return MeasureReach(name,from,to,fov);
                }
                if(mouth) yield return View("river-mouth",Along(-95,36,89),Along(130,0,0),58);
                else
                {
                    yield return View("river-bank",Along(-8,16,4),Along(53,0,0),61);
                    yield return View("river-flight",Along(-42,53,119),Along(252,0,0),55);
                    if(timing) yield return MovingReach(e,n,level,ahead);
                    else
                    {
                        var camera=game.eyes;
                        var home=(camera.transform.position,camera.transform.rotation,camera.fieldOfView);
                        camera.fieldOfView=55;
                        for(int frame=1;frame<=120;frame++)
                        {
                            float t=frame/120f;
                            var from=Along(-42+224*t,53-45*t,119-58*t);
                            var to=Along(252+100*t,0,0);
                            camera.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,Vector3.up));
                            yield return Frames(1);
                            if(frame==60 || frame==120) Save($"river-approach-{frame}");
                        }
                        (camera.transform.position,camera.transform.rotation,camera.fieldOfView)=home;
                    }
                }
            }
            game.enabled=true;
        }

        static void ReachTimes(string label,List<double> times)
        {
            times.Sort();
            int n=times.Count;
            if(n==0) { Debug.Log($"LOOK reach {label} n=0"); return; }
            Debug.Log($"LOOK reach {label} ms n={n} p50 {times[n/2]:F3} p95 {times[n*95/100]:F3} max {times[n-1]:F3}");
        }

        static IEnumerator MovingReach(double e,double n,float level,Vector2 ahead)
        {
            var islands=game.weather.Islands;
            var crossings=new List<double>();
            var publications=new List<double>();
            var unchanged=new List<double>();
            var updates=new List<double>();
            var cpu=new List<double>();
            var gpu=new List<double>();
            var timing=new FrameTiming[1];
            var watch=new System.Diagnostics.Stopwatch();
            islands.WaterTiming=(crossing,changed,ms) =>
                (crossing ? crossings : changed ? publications : unchanged).Add(ms);
            try
            {
                // Two out-and-back passes at 120 m/s. Capture the synchronous
                // update separately since Unity reports frame timings late.
                for(int frame=0;frame<960;frame++)
                {
                    float distance=Mathf.PingPong(frame*2,480);
                    var velocity=new Vector3(ahead.x,0,ahead.y)*(frame%480<240 ? 120 : -120);
                    game.Local.ManualEntry((e+ahead.x*distance)/OceanWorld.Radius,
                        (n+ahead.y*distance)/OceanWorld.Radius,level+118,velocity);
                    watch.Restart();
                    game.weather.Simulate(game,1f/60);
                    watch.Stop();
                    updates.Add(watch.Elapsed.TotalMilliseconds);
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)==0) continue;
                    cpu.Add(timing[0].cpuMainThreadFrameTime);
                    if(timing[0].gpuFrameTime>0) gpu.Add(timing[0].gpuFrameTime);
                }
            }
            finally { islands.WaterTiming=null; }
            ReachTimes("TraceWater crossing",crossings);
            ReachTimes("TraceWater wet publication",publications);
            ReachTimes("TraceWater unchanged",unchanged);
            ReachTimes("moving Weather.Simulate",updates);
            ReachTimes("moving CPU main",cpu);
            ReachTimes("moving GPU",gpu);
            Debug.Log($"LOOK reach after motion managed buffers {islands.WaterBufferBytes()} bytes");
        }

        static IEnumerator MeasureReach(string name,Vector3 from,Vector3 to,float fov)
        {
            var camera=game.eyes;
            camera.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,Vector3.up));
            camera.fieldOfView=fov;
            var strip=game.weather.sea.transform.Find("River").GetComponent<MeshRenderer>();
            var cpu=new List<double>[] {new(),new()};
            var gpu=new List<double>[] {new(),new()};
            var timing=new FrameTiming[1];
            // Keep ground, atlas, sea and camera frozen. With the strip
            // hidden, leave _RiverActive set so the ocean cannot replace it.
            for(int round=0;round<8;round++)
            {
                int on=round%2;
                strip.enabled=on==1;
                Shader.SetGlobalFloat("_RiverTreeOn",on);
                yield return Frames(24);
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                for(int frame=-12;frame<50;frame++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame<0 || FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0) continue;
                    cpu[on].Add(timing[0].cpuMainThreadFrameTime);
                    gpu[on].Add(timing[0].gpuFrameTime);
                }
            }
            void Report(string unit,List<double>[] samples)
            {
                foreach(var list in samples) list.Sort();
                foreach(int percentile in new[]{50,95})
                {
                    double At(int on) => samples[on][samples[on].Count*percentile/100];
                    Debug.Log($"LOOK reach Low {Screen.width}x{Screen.height} {name} {unit} p{percentile} off {At(0):F3} on {At(1):F3} delta {At(1)-At(0):F3} ms n={samples[0].Count}/{samples[1].Count}");
                }
            }
            Report("CPU main",cpu);
            Report("GPU",gpu);
        }
    }
}
