using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The grid on the ground: with Tab, by itself when one can hardly see, and its cost.
    // HELIOPAUSE_SHIP=Swift HELIOPAUSE_SITE_SEED=987735. grid-shot and grid-cost want
    // shot 0192.sav beside this file.
    public static partial class LookViews
    {
        static IEnumerator AsHePlays(float scale)
        {
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale=scale;
        }

        static IEnumerator Shot192()
        {
            string source=Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0192.sav");
            string profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            File.Copy(source,Path.Combine(profile,"Journey.sav"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            typeof(Journey).GetField("store",Static).SetValue(null,null);
            Set(game,"TestFlight",false);
            if(!Journey.Resume(game)) throw new InvalidOperationException("Cannot open shot 0192");
            // The save is a few seconds older than the picture.
            BinarySystem.Reset(738.0339094437659);
            game.Local.ManualEntry(-.024982657213062497,.018839730791432988,27.03525161743164,Vector3.zero);
            game.StopTurn(new Quaternion(.02111169f,.0919587f,.03686576f,.99485618f));
            game.weather.Airflow.Seek(83576.04f,27,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            Resize(3456,2168);
            Helmet(false);
            game.enabled=true;
            game.GetComponent<Instruments>().enabled=true;
            yield return AsHePlays(.7f);
            yield return Frames(240);
            Log($"grid shot seat {game.Seat} hovering {game.Hovering} clearance {game.Local.Clearance:F1} seen {game.avionics.GroundSeen}");
        }

        static IEnumerator Seconds(float s) { for(float t=0;t<s;t+=Time.deltaTime) yield return Frames(1); }

        [LookView("grid-shot")]
        static IEnumerator GridShot(Vector3 spot,Vector3 light)
        {
            yield return Shot192();
            if(game.avionics.GroundSeen) throw new InvalidOperationException("Grid by itself on a clear day");
            Save("grid-before");
            Press(Key.Tab);
            yield return Frames(1);
            Press();
            yield return Seconds(1);
            Save("grid-1s");
            yield return Seconds(2);
            Log($"grid at 3 s seen {game.avionics.GroundSeen}");
            Save("grid-3s");
            yield return Seconds(11);
            Save("grid-14s");
            yield return Seconds(7);
            Log($"grid at 21 s seen {game.avionics.GroundSeen}, sight {game.avionics.Ground.Sight:F0} m");
            Save("grid-21s");
            game.avionics.OpenOreScanner();
            Press(Key.Tab);
            yield return Frames(1);
            Press();
            yield return Seconds(4);
            Save("grid-ore-4s");
        }

        // Rounds of hidden and shown over the same view, so that drift falls out.
        [LookView("grid-cost")]
        static IEnumerator GridCost(Vector3 spot,Vector3 light)
        {
            yield return Shot192();
            var timing=new FrameTiming[1];
            var gpu=new[]{new List<double>(),new List<double>()};
            var cpu=new[]{new List<double>(),new List<double>()};
            for(int round=0;round<3;round++) for(int side=0;side<2;side++)
            {
                if(side==1) { game.avionics.Pulse(); yield return Seconds(3); }
                else while(game.avionics.GroundSeen) yield return Frames(1);
                yield return Frames(20);
                for(int i=0;i<150;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(game.avionics.GroundSeen!=(side==1)) throw new InvalidOperationException("Grid state");
                    if(FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0) continue;
                    gpu[side].Add(timing[0].gpuFrameTime);
                    cpu[side].Add(timing[0].cpuMainThreadFrameTime);
                }
            }
            // What each part takes on the main thread, away from the noise of a whole frame.
            game.avionics.Pulse();
            yield return Seconds(3);
            var ink=new Material(Resources.Load<Shader>("ShipRadar"));
            void Time1(string name,Action part)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<200;i++) part();
                Log($"grid part {name} {watch.Elapsed.TotalMilliseconds/200:F4} ms");
            }
            Time1("readings",()=>game.avionics.GroundReadings(ink));
            Time1("sight",()=>game.weather.Sight(game));
            Time1("shown",()=>game.avionics.Ground.Shown(game,Vector2.one));
            for(int side=0;side<2;side++)
            {
                gpu[side].Sort();
                cpu[side].Sort();
                Log($"grid cost shown={side} {game.eyes.scaledPixelWidth}x{game.eyes.scaledPixelHeight} frames {gpu[side].Count} GPU {gpu[side][gpu[side].Count/2]:F2} ms main {cpu[side][cpu[side].Count/2]:F2} ms");
            }
        }

        // Hover low over the landing site for each sky, hands off the scanner.
        static IEnumerator GridSky(string label,double epoch,WeatherPreset sky,bool expected,float height=45)
        {
            var land=LandingSite.Current;
            void Hang() => game.Local.ManualEntry(land.Latitude,land.Longitude,land.Deck+height,Vector3.zero);
            BinarySystem.Reset(epoch);
            Hang();
            game.StopTurn(Quaternion.Euler(9,30,0));
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,sky);
            for(float t=0;t<9;t+=Time.deltaTime) { Hang(); yield return Frames(1); }
            var air=game.weather.Airflow;
            Log($"grid sky {label} by itself={game.avionics.Ground.Blind} expected={expected} sight {game.weather.Sight(game):F0} m, sun {SolarSystem.Observe(game).Direction.y:F2} moon {SatelliteLight.Moon(game,out _):F2} light {((Color)Shader.GetGlobalVector("_GroundLight")).grayscale:F3} lamp {game.weather.daylight.intensity:F3} air {air.Visibility:F0} m rain {air.Rain:F2} veil {game.weather.Snow.Veil:F4}");
            Save("grid-sky-"+label);
        }

        static IEnumerator GridStart()
        {
            Helmet(false);
            game.enabled=true;
            game.GetComponent<Instruments>().enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            Set(game,"EngineOn",true);
            Set(game,"EngineSpool",1f);
            Time.captureDeltaTime=1f/30;
        }

        // The first time after noon that the sun stands at this height, and the moon as asked.
        static double GridHour(float sun,bool? moon=null)
        {
            var land=LandingSite.Current;
            float best=9;
            double found=0;
            for(double t=0;t<SolarSystem.Period*(moon.HasValue?12:1);t+=300)
            {
                float miss=Mathf.Abs(SolarSystem.Surface(0,land.Latitude,land.Longitude,land.Deck,t).Direction.y-sun);
                if(moon is bool up && miss<.1f)
                {
                    BinarySystem.Reset(t);
                    float shine=SatelliteLight.Moon(game,out _);
                    miss+=up?1-shine:shine;
                }
                else if(moon.HasValue) continue;
                if(miss<best) (best,found)=(miss,t);
            }
            return found;
        }

        [LookView("grid-ribbons")]
        static IEnumerator GridRibbons(Vector3 spot,Vector3 light)
        {
            yield return GridStart();
            BinarySystem.Reset(GridHour(-.6f,false));
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var land=LandingSite.Current;
            game.StopTurn(Quaternion.Euler(12,30,0));
            for(int frame=0;frame<240;frame++)
            {
                game.Local.ManualEntry(land.Latitude,land.Longitude,land.Deck+12,Vector3.zero);
                if(frame==150) game.avionics.Pulse();
                yield return Frames(1);
            }
            Log($"ribbons {game.Hull.Name} seen {game.avionics.GroundSeen}");
            Save("grid-ribbons");
        }

        [LookView("grid-light")]
        static IEnumerator GridLight(Vector3 spot,Vector3 light)
        {
            yield return GridStart();
            yield return GridSky("noon",GridHour(.8f),WeatherPreset.Clear,false);
            yield return GridSky("dusk",GridHour(-.05f),WeatherPreset.Clear,false);
            yield return GridSky("late",GridHour(-.13f),WeatherPreset.Clear,true);
            yield return GridSky("night",GridHour(-.6f,false),WeatherPreset.Clear,true);
            yield return GridSky("moon",GridHour(-.6f,true),WeatherPreset.Clear,true);
        }

        [LookView("grid-storm")]
        static IEnumerator GridStorm(Vector3 spot,Vector3 light)
        {
            yield return GridStart();
            double noon=GridHour(.8f);
            yield return GridSky("rain",noon,WeatherPreset.Rain,false);
            yield return GridSky("squall",noon,WeatherPreset.Squall,true);
            yield return GridSky("downburst",noon,WeatherPreset.Downburst,true);
        }

        // A bank on the pans of Ochre after sunrise, seen from inside and from above.
        [LookView("grid-fog")]
        static IEnumerator GridFog(Vector3 spot,Vector3 light)
        {
            yield return GridStart();
            OceanWorld.World=OceanWorld.Ochre;
            const double east=-309814.394,north=2206190.446;
            double lat=east/OceanWorld.Radius,lon=north/OceanWorld.Radius;
            float ground=OceanWorld.Height(east,north);
            var site=new WorldClimate.OchreAir(east,north);
            var day=WorldClimate.DayAt(OceanWorld.World,lat,lon,ground,0);
            // The latest hour before or after sunrise that still has a thick bank.
            double rise=day.Sunrise+day.Length,dawn=rise;
            float calm=0,thick=0;
            for(double t=rise+3000;t>rise-4000 && thick<.6f;t-=600)
                for(int i=1;i<=500;i++) if(site.At(t,i*600).FogDensity is var d && d>thick) (dawn,calm,thick)=(t,i*600,d);
            Log($"grid fog thickest {thick:F2} at {calm:F0}, {dawn-rise:F0} s after sunrise");
            BinarySystem.Reset(dawn);
            foreach(float height in new[]{4f,60})
            {
                game.StopTurn(Quaternion.Euler(6,90,0));
                game.weather.Airflow.Seek(calm,ground+height,OceanWorld.Point(lat,lon));
                for(float t=0;t<14;t+=Time.deltaTime) { game.Local.ManualEntry(lat,lon,ground+height,Vector3.zero); yield return Frames(1); }
                Log($"grid sky fog-{height:F0} by itself={game.avionics.Ground.Blind} sight {game.weather.Sight(game):F0} m clearance {game.Local.Clearance:F1} light {((Color)Shader.GetGlobalVector("_GroundLight")).grayscale:F3} lamp {game.weather.daylight.intensity:F2} pan {Shader.GetGlobalVector("_PanFog").x:F2}");
                Save($"grid-sky-fog-{height:F0}");
            }
        }
    }
}
