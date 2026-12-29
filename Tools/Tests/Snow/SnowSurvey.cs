#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Heliopause
{
    // Climate and snow of whole worlds in numbers and maps, and films of what the
    // owner asked for: snow-survey, snow-belt, snow-front, snow-peak, snow-orbit.
    public static partial class SnowChecks
    {
        const System.Reflection.BindingFlags Inner=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        static SnowField Field => (SnowField)typeof(Snowfall).GetField("field",Inner).GetValue(Snow);

        static SnowField.Sky SkyOf(int world,double clock) => new(){World=world,Lead=lead,
            Path=WorldClimate.Way(world,clock+lead),Peak=WorldClimate.Peak(world),Old=Mathf.Lerp(.35f,1.05f,Squall.Humidity(world))};
        static SnowField.State Tell(in SnowField.Sky sky,double latitude,double longitude,double clock) =>
            new SnowField.Cell(sky,longitude,latitude).Since(Math.Floor(clock/120)*120,120);
        static float Depth(in SnowField.State s,float warmer)
        {
            float x=Mathf.Clamp((warmer+4)/2,0,3);
            int i=Mathf.Min(2,(int)x);
            return Mathf.Lerp(s.Depth[i],s.Depth[i+1],x-i);
        }

        // How far the sky runs ahead of the weather, for a sun that stands well over the first landing.
        static double lead;
        static void Noon()
        {
            for(lead=0;lead<SolarSystem.DayOf(0);lead+=1800)
            {
                float now=SolarSystem.Surface(0,.1,0,0,52000+lead).Direction.y, later=SolarSystem.Surface(0,.1,0,0,55600+lead).Direction.y;
                if(now is >.55f and <.68f && later>now) return;
            }
        }

        // Until the threads have nothing left to do for this moment.
        static IEnumerator Still(int most=1800)
        {
            var job=typeof(SnowField).GetField("job",Inner);
            for(int i=0,quiet=0;i<most && quiet<12;i++)
            {
                yield return Run(1,1f/4000);
                quiet=job.GetValue(Field)==null ? quiet+1 : 0;
            }
        }

        static IEnumerator Survey()
        {
            if(!Wanted("snow-survey")) yield break;
            var random=new System.Random(11);
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                int land=0,frost=0,white=0,half=0,thaw=0;
                float mean=0,humid=Squall.Humidity(world);
                long spent=0;
                for(int i=0;i<4000 && land<900;i++)
                {
                    double lat=Math.Asin(2*random.NextDouble()-1), lon=(random.NextDouble()-.5)*2*Math.PI, clock=30000+random.NextDouble()*60000;
                    float h=OceanWorld.Height(lat*OceanWorld.Radius,lon*OceanWorld.Radius);
                    if(h<1) continue;
                    land++;
                    var zone=WorldClimate.Zone(world,lat,lon,h);
                    mean+=zone.Celsius;
                    if(zone.Celsius>0) thaw++;
                    if(zone.Frost>.5f) frost++;
                    var sky=SkyOf(world,clock);
                    long start=Stopwatch.GetTimestamp();
                    var s=Tell(sky,lat,lon,clock);
                    spent+=Stopwatch.GetTimestamp()-start;
                    float d=Depth(s,-.02f*h);
                    if(d>.6f) white++;
                    else if(d>.08f) half++;
                }
                Log($"survey {OceanWorld.Name(world)} humidity {humid:F2} land {mean/land:F1} C, above freezing {100f*thaw/land:F0} %, frost zone {100f*frost/land:F0} %, white {100f*white/land:F0} %, patchy {100f*half/land:F0} %, {spent*1e6/Stopwatch.Frequency/land:F0} us a cell, peak {WorldClimate.Peak(world):F1}");
                yield return frames(1);
            }
            // Maps: warmth by itself, and the snow of one moment. Red is above ten degrees,
            // green above two, grey about freezing, blue below.
            OceanWorld.World=0;
            foreach(var (name,wide,tall,metres) in new[]{("near",400,400,1000.0),("country",400,400,5000.0),("world",720,360,0.0)})
            {
                var warm=new Texture2D(wide,tall,TextureFormat.RGB24,false);
                var snow=new Texture2D(wide,tall,TextureFormat.RGB24,false);
                var sky=SkyOf(0,67084);
                for(int y=0;y<tall;y++)
                for(int x=0;x<wide;x++)
                {
                    double lat=metres>0 ? (y-tall/2)*metres/OceanWorld.Radius : (y+.5-tall/2)/tall*Math.PI;
                    double lon=metres>0 ? (x-wide/2)*metres/OceanWorld.Radius : (x+.5-wide/2)/wide*2*Math.PI;
                    float h=OceanWorld.Height(lat*OceanWorld.Radius,lon*OceanWorld.Radius), c=WorldClimate.Zone(0,lat,lon,Mathf.Max(0,h)).Celsius;
                    var tint=c>10 ? Color.Lerp(new(.55f,.7f,.2f),new(.8f,.2f,.1f),(c-10)/20) : c>0 ? Color.Lerp(new(.7f,.8f,.7f),new(.55f,.7f,.2f),c/10) : Color.Lerp(new(.75f,.85f,.95f),new(.1f,.15f,.6f),-c/30);
                    warm.SetPixel(x,y,h>0 ? tint : tint*.45f);
                    float d=Depth(Tell(sky,lat,lon,67084),-.02f*Mathf.Max(0,h));
                    snow.SetPixel(x,y,h>0 ? Color.Lerp(new(.25f,.32f,.15f),Color.white,Mathf.Clamp01(d)) : new Color(.03f,.07f,.15f));
                    if(x==0 && y%20==0) yield return frames(1);
                }
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"),$"map-{name}-warm.png"),warm.EncodeToPNG());
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"),$"map-{name}-snow.png"),snow.EncodeToPNG());
            }
        }

        // The nearest dry place of Vesper that answers to a question.
        static (double lat,double lon,float height) Seek(Func<double,double,float,bool> fits,double from,double to,float low)
        {
            for(double r=from;r<to;r+=6000)
            for(double a=0;a<2*Math.PI;a+=Math.Min(.4,6000/r))
            {
                double lat=r*Math.Sin(a)/OceanWorld.Radius, lon=r*Math.Cos(a)/OceanWorld.Radius;
                float h=OceanWorld.Height(lat*OceanWorld.Radius,lon*OceanWorld.Radius);
                if(h>low && fits(lat,lon,h)) return (lat,lon,h);
            }
            UnityEngine.Debug.LogError("LOOK snow no such place");
            return (0,0,10);
        }

        static void Set(double lat,double lon,float altitude,double clock,float turn)
        {
            BinarySystem.Reset(clock+lead);
            game.Local.ManualEntry(lat,lon,altitude,Vector3.zero);
            game.StopTurn(Quaternion.Euler(0,turn,0));
            game.weather.Airflow.Seek((float)clock,altitude,OceanWorld.Point(lat,lon));
        }

        static IEnumerator Bank()
        {
            OceanWorld.World=0;
            game.weather.DebugPanel.Clear();
            game.suit.gameObject.SetActive(false);
            typeof(Expedition).GetMethod("SetStation",Inner).Invoke(game,new object[]{Expedition.Station.Helm});
            game.eyes.fieldOfView=56;
            game.eyes.transform.localRotation=Quaternion.identity;
            lead=248400;
            const double clock=52000;
            const double east=1395767, north=-1729391;
            float pad=OceanWorld.Height(east,north);
            Set(east/OceanWorld.Radius,north/OceanWorld.Radius,pad+6,clock,60);
            yield return Run(30);
            yield return Still();
            // Still waits for workers. Each published ring also needs 1.6 simulated seconds to fade in.
            yield return Run(125);
            while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1,1f/4000);
            yield return Still();
            var forward=game.Rotation*Vector3.forward;
            double u=east+65*forward.x,v=north+65*forward.z;
            float ground=OceanWorld.Height(u,v);
            var normal=new Vector3(OceanWorld.Height(u-2,v)-OceanWorld.Height(u+2,v),4,OceanWorld.Height(u,v-2)-OceanWorld.Height(u,v+2)).normalized;
            float depth=Snow.On(u,v,ground,normal).depth;
            var air=game.weather.Airflow;
            Log($"bank east {east} north {north} ground {pad:F3} heading 060 clock {air.Seconds:F3} lead {lead} slope at {u:F2},{v:F2} height {ground:F3} normal {normal:F3} snow {depth:F3} lying {Snow.Lying:F3} rain {air.Rain:F3} visibility {air.Visibility:F0} veil {Snow.Veil:F5}");
            var arrival=Shader.GetGlobalFloatArray("_SnowArrival");
            if(arrival.Length!=SnowField.Rings || !Array.TrueForAll(arrival,value=>value>=1) ||
                !(depth>=.18f && Snow.Lying>=.15f && normal.y<=.982f))
                throw new InvalidOperationException("Snow has not settled on the steep bank ahead");
            if(!(air.Rain<=.001f && air.Visibility>=1500 && Snow.Veil<=.0001f))
                throw new InvalidOperationException("Weather obscures the bank ahead");
            yield return frames(10);
            save("snow-bank");
        }

        static IEnumerator Films2()
        {
            OceanWorld.World=0;
            game.weather.DebugPanel.Clear();
            game.suit.gameObject.SetActive(false);
            Noon();
            if(Wanted("snow-belt"))
            {
                // Fly into the cold, then retrace the same ground with the same clock and camera.
                var (lat,lon,_)=Seek((a,b,h)=>WorldClimate.Zone(0,a,b,h).Celsius<-9,60000,900000,3);
                double far=0, turn=0;
                for(double a=0;a<6.28;a+=.2)
                    for(double d=20000;d<220000;d+=5000)
                    {
                        double x=lat+d*Math.Sin(a)/OceanWorld.Radius, y=lon+d*Math.Cos(a)/OceanWorld.Radius;
                        if(WorldClimate.Zone(0,x,y,10).Celsius<7) continue;
                        if(far==0 || d<far) (far,turn)=(d,a);
                        break;
                    }
                Log($"belt from {lat:F4} {lon:F4} to {far/1000:F0} km at {turn:F2}");
                double clock=52000;
                if(far==0) throw new InvalidOperationException("No warm end to the snow route");
                const int steps=12;
                var depths=new float[steps+1];
                float difference=0, low=float.MaxValue, high=0;
                for(int i=0;i<=2*steps;i++)
                {
                    int index=Math.Abs(steps-i);
                    double d=far*index/steps;
                    double x=lat+d*Math.Sin(turn)/OceanWorld.Radius, y=lon+d*Math.Cos(turn)/OceanWorld.Radius;
                    float g=Mathf.Max(0,OceanWorld.Height(x*OceanWorld.Radius,y*OceanWorld.Radius));
                    Set(x,y,g+420,clock,(float)(turn*Mathf.Rad2Deg)+180);
                    yield return Look2($"belt-{i:00}",new Vector3(0,12,24),new Vector3(0,-90,460),58,i==0 ? 400 : 40);
                    float ground=Snow.On(x*OceanWorld.Radius,y*OceanWorld.Radius,g,Vector3.up).depth;
                    if(i<=steps) depths[index]=ground;
                    else difference=Mathf.Max(difference,Mathf.Abs(ground-depths[index]));
                    low=Mathf.Min(low,ground);
                    high=Mathf.Max(high,ground);
                    Log($"belt {i} {d/1000:F0} km {WorldClimate.Zone(0,x,y,g).Celsius:F1} C lying {ground:F3}");
                }
                Require(low<.05f && high>.5f,$"flight crossed the snow edge, depth {low:F3} to {high:F3}");
                Require(difference<.01f,$"round trip at a fixed hour, largest depth change {difference:F4}");
            }
            if(Wanted("snow-front"))
            {
                // A place a little above freezing where a front will bring a cover that thaws again.
                double clock=0;
                var (lat,lon,_)=Seek((a,b,h)=>
                {
                    if(h>45) return false;
                    float c=WorldClimate.Zone(0,a,b,h).Celsius;
                    if(c is <-14 or >2) return false;
                    float now=WorldClimate.DayAt(0,a,b,h,52000+lead).Now;
                    if(now is <-.8f or >1.5f) return false;
                    for(double t=30000;t<76000;t+=1800)
                    {
                        float Then(double s) => Depth(Tell(SkyOf(0,s),a,b,s),-.02f*h);
                        if(Then(t)>.08f || Then(t+2400)<.6f || Then(t+14400)>.2f) continue;
                        clock=t-600;
                        return true;
                    }
                    return false;
                },30000,1500000,12);
                Log($"front at {lat:F4} {lon:F4} clock {clock:F0} {WorldClimate.Zone(0,lat,lon,20).Celsius:F1} C");
                for(int i=0;i<=90;i++)
                {
                    float g=Mathf.Max(0,OceanWorld.Height(lat*OceanWorld.Radius,lon*OceanWorld.Radius));
                    Set(lat,lon,g+60,clock+i*150,0);
                    yield return Look2($"front-{i:00}",new Vector3(0,-6,30),new Vector3(0,-40,190),58,i==0 ? 500 : 60);
                    Log($"front {i} minute {i*2.5:F0} {Snow.Air.Celsius:F1} C cover {game.weather.Airflow.Coverage:F2} fall {Snow.Air.Fall:F2} rain {game.weather.Airflow.Rain:F2} lying {Snow.Lying:F2} wet {Snow.Wet:F2}");
                }
            }
            if(Wanted("snow-edge"))
            {
                // On foot in the middle of the belt, at the edge of the snow.
                var (lat,lon,h)=Seek((a,b,c)=>
                {
                    if(c>60) return false;
                    var s=Tell(SkyOf(0,52000),a,b,52000);
                    return Depth(s,-.02f*c) is >.12f and <.4f;
                },30000,1200000,6);
                Set(lat,lon,h+14,52000,0);
                yield return Look2("edge-start",new Vector3(0,9,40),new Vector3(0,-8,160),60,500);
                foreach(float turn in new[]{20f,110f,200f,290f})
                {
                    var way=Quaternion.Euler(0,turn,0)*Vector3.forward;
                    var at=On(way.x*30,way.z*30,1.8f);
                    yield return Look2($"edge-{turn:0}",at,at+Level*(way*30-Vector3.up*3.5f),62,60);
                }
                Log($"edge at {lat:F4} {lon:F4} {h:F0} m, {Snow.Air.Celsius:F1} C lying {Snow.Lying:F2} wet {Snow.Wet:F2}");
            }
            if(Wanted("snow-peak"))
            {
                var (lat,lon,h)=Seek((a,b,c)=>
                {
                    if(c<95) return false;
                    float t=WorldClimate.Zone(0,a,b,0).Celsius;
                    if(t is <-14 or >2) return false;
                    var s=Tell(SkyOf(0,52000),a,b,52000);
                    return Depth(s,-.02f*c)>.4f && Depth(s,-.2f)<.15f;
                },30000,1200000,95);
                foreach(float far in new[]{2500f,9000f})
                {
                    double south=lat-far/OceanWorld.Radius;
                    float g=Mathf.Max(0,OceanWorld.Height(south*OceanWorld.Radius,lon*OceanWorld.Radius));
                    Set(south,lon,Mathf.Max(g+40,far*.03f),52000,90);
                    yield return Look2($"peak-{far:0}",new Vector3(0,4,26),new Vector3(0,4,300),far>5000 ? 22 : 40,500);
                    Log($"peak {h:F0} m at {lat:F4} {lon:F4} from {far} m, foot {WorldClimate.Zone(0,lat,lon,0).Celsius:F1} C");
                }
            }
            if(Wanted("snow-orbit"))
            {
                foreach(var (name,altitude,clock) in new[]{("low",9000f,52000.0),("mid",60000f,52000.0),("mid-late",60000f,59000.0)})
                {
                    var (lat,lon,_)=Seek((a,b,c)=>WorldClimate.Zone(0,a,b,c).Celsius is <-6 and >-9,60000,900000,3);
                    Set(lat,lon,altitude,clock,0);
                    yield return Look2("orbit-"+name,new Vector3(0,-9,20),new Vector3(0,-9-420*.7f,440),64,600);
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("libSystem.dylib")] static extern ulong clock_gettime_nsec_np(int clock);

        // Flies 300 m/s through a snowy country. The maps on and off, sixty frames each,
        // against each other on the graphics chip, and their share of the main thread.
        static IEnumerator Cost()
        {
            if(!Wanted("snow-cost")) yield break;
            OceanWorld.World=0;
            Noon();
            var (lat,lon,_)=Seek((a,b,c)=>WorldClimate.Zone(0,a,b,c).Celsius is <-6 and >-9,60000,900000,3);
            Set(lat,lon,120,52000,40);
            yield return Look2("cost",new Vector3(0,4,30),new Vector3(0,-30,200),60,500);
            var timing=new FrameTiming[1];
            var chip=new[]{new List<double>(),new List<double>()};
            var script=new List<double>();
            var field=Field;
            for(int i=0;i<2400;i++)
            {
                double x=lat+i*2.0/OceanWorld.Radius;
                game.Local.ManualEntry(x,lon,Mathf.Max(0,OceanWorld.Height(x*OceanWorld.Radius,lon*OceanWorld.Radius))+90,Vector3.zero);
                BinarySystem.Advance(1/60d);
                game.weather.Simulate(game,1f/60);
                // The same call again would find nothing to do, so time one of its own a moment later.
                double from=clock_gettime_nsec_np(16)*1e-6;
                field.Tick(x+400/OceanWorld.Radius,lon,game.weather.Airflow.Seconds+i*.2,1f/60);
                script.Add(clock_gettime_nsec_np(16)*1e-6-from);
                bool on=i/60%2==0;
                if(!on) SnowField.Hide();
                Shader.SetGlobalVector("_SnowNear",on ? Shader.GetGlobalVector("_SnowNear") : Vector4.zero);
                FrameTimingManager.CaptureFrameTimings();
                yield return frames(1);
                if(i%60>12 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[on ? 0 : 1].Add(timing[0].gpuFrameTime);
            }
            static double At(List<double> list,double share) { list.Sort(); return list.Count==0 ? 0 : list[(int)(share*(list.Count-1))]; }
            Log($"cost graphics {At(chip[0],.5):F2} ms with the maps, {At(chip[1],.5):F2} without, main thread {At(script,.5):F3} ms, 95% under {At(script,.95):F3}, worst {At(script,1):F3}");
        }

        static IEnumerator Look2(string label,Vector3 eye,Vector3 target,float fov,int settle)
        {
            game.transform.position=new Vector3(0,.05f,3);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Level*Vector3.up));
            game.eyes.fieldOfView=fov;
            yield return Run(settle,1f/2000);
            yield return Still();
            while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1,1f/2000);
            yield return Run(40,1f/2000);
            save(label);
        }
    }
}
#endif
