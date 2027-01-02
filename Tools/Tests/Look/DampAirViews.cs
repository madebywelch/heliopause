using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Damp air under crowns and over still water near the first landing, drawn as
    // preset Low draws it, at three hours, with the haze and without, and its cost.
    // HELIOPAUSE_SITE_SEED=1 has both wood and shallow water nearby. Times count only with HELIOPAUSE_SHARED=0.
    public static partial class LookViews
    {
        [LookView("wood-beams")]
        static IEnumerator WoodBeams(Vector3 spot,Vector3 light) => DampViews(true);

        [LookView("damp-air")]
        static IEnumerator DampAirViews(Vector3 spot,Vector3 light) => DampViews(false);

        static IEnumerator DampViews(bool beams)
        {
            deadline+=900;
            Helmet(false);
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.size=1;
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(3);
            PictureOptions.Forced=false;
            var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            if(pipeline.shadowDistance!=60) throw new InvalidOperationException("Low was not taken");
            game.enabled=false;
            var site=LandingSite.Current;
            double lat=site.East/OceanWorld.Radius,lon=site.North/OceanWorld.Radius;
            var day=WorldClimate.DayAt(0,lat,lon,site.Deck,0);
            Debug.Log($"LOOK damp start {site.East},{site.North} land {ReliefMap.Revision}, day {day.Length/3600:F1} h, sun at the start {day.Sun():F2}, {day.Now:F1} of {day.Low:F1} to {day.High:F1} C, sunrise in {day.Sunrise/3600:F1} h, sunset in {day.Sunset/3600:F1} h");
            // Sine of the height of the sun, and whether it still climbs.
            double Hour(float sun,bool climbs)
            {
                for(double t=0;t<day.Length;t+=60)
                    if((day.Sun(t)-sun)*(day.Sun(t+60)-sun)<=0 && day.Sun(t+60)>day.Sun(t)==climbs) return t;
                throw new InvalidOperationException("No such hour");
            }
            var hours=new[]{("morning",Hour(.28f,true)),("noon",Hour(day.Height*.98f,false)),("start",0d)};
            void Turn(double epoch)
            {
                BinarySystem.Reset(epoch);
                Set("Sun",SolarSystem.Observe(game));
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear weather unavailable");
            }
            Turn(beams ? 0 : hours[0].Item2);
            var sun=game.Sun.Direction;
            var toward=new Vector2(sun.x,sun.z).normalized;
            if(beams)
            {
                var look=Quaternion.Euler(0,24,0)*new Vector3(toward.x,0,toward.y);
                toward=new Vector2(look.x,look.z);
            }
            Habitat? Look(double e,double n)
            {
                if(!OceanWorld.TryLand(e,n,out float deck,out var up)) return null;
                return Habitat.Sample(e,n,deck+LandingGear.Feet[0].y,up);
            }
            // At the edge of a wood, or of still water with wood behind it, facing the sun.
            var best=new (float score,double east,double north)[2];
            for(int i=-60;i<=60;i++)
            for(int j=-60;j<=60;j++)
            {
                double e=site.East+i*20,n=site.North+j*20;
                if(Look(e,n) is not {} here || here.Clearance<.35f || here.Up<.95f) continue;
                float wood=0,water=0;
                for(int k=1;k<=6;k++)
                {
                    double x=e+toward.x*k*14,z=n+toward.y*k*14;
                    if(Look(x,z) is {} there)
                        wood+=(beams ? there.StandingCanopy*Mathf.InverseLerp(.35f,.6f,there.Moisture) : there.Canopy)/6;
                    else if(OceanWorld.IntactHeight(x,z) is var bed && bed>-6-OpenOcean.Draft) water+=1/6f;
                }
                float far=.0001f*Mathf.Sqrt(i*i+j*j);
                float a=wood-.5f*here.Canopy-far, b=water<.3f ? 0 : Mathf.Min(water,.7f)+wood-.3f*(here.Fringe+here.Canopy)-far;
                if(a>best[0].score) best[0]=(a,e,n);
                if(b>best[1].score) best[1]=(b,e,n);
            }
            var plants=game.weather.GetComponent<FloraField>();
            Call(game,"SetStation",Expedition.Station.Walking);
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            var shafts=Part<LightShafts>(game.weather,"shafts");
            var owner=typeof(LightShafts).GetField("game",Instance);
            var timing=new FrameTiming[1];
            for(int p=0;p<2;p++)
            {
                string place=p==0?"wood":"water";
                var (score,east,north)=best[p];
                if(score<=0) throw new InvalidOperationException("No "+place+" near the landing");
                Bare(east,north,out float y);
                var shipped=Vector2.zero;
                foreach(var (hour,epoch) in hours)
                {
                    if(beams && hour!="start") continue;
                    Turn(epoch);
                    // Beside the sun, which would only burn the picture out. The ship waits behind.
                    var there=p==0 ? game.Sun.Direction : sun;
                    var ahead=Quaternion.Euler(0,24,0)*new Vector3(there.x,0,there.z).normalized;
                    var stand=new Vector2(-ahead.x,-ahead.z)*(beams ? 220 : 70);
                    if(stand!=shipped)
                    {
                        shipped=stand;
                        double shipEast=east+stand.x,shipNorth=north+stand.y;
                        game.Local.ManualEntry(shipEast/OceanWorld.Radius,shipNorth/OceanWorld.Radius,Mathf.Max(y,OceanWorld.Height(shipEast,shipNorth))+3,Vector3.zero);
                    }
                    var eye=Place(east,north,y+1.65f);
                    game.eyes.fieldOfView=64;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(
                        Quaternion.Inverse(game.Rotation)*(ahead+Vector3.up*.10f),Quaternion.Inverse(game.Rotation)*Vector3.up));
                    for(int i=0;i<(p==0 || hour=="morning"?240:150) || UnityEditor.ShaderUtil.anythingCompiling;i++)
                    {
                        game.weather.Simulate(game,1f/60);
                        plants.Refresh(false);
                        yield return Frames(1);
                    }
                    var air=game.weather.Damp;
                    Debug.Log($"LOOK damp {place} {hour} score {score:F2} at {east},{north} sun {game.Sun.Direction} light {game.weather.daylight.intensity:F2} wind {game.weather.LocalAir.SurfaceWind.magnitude:F1} wood {air.Wood:F5} mist {air.Mist:F5} willows {plants.Count(0)}");
                    if(beams)
                    {
                        yield return WoodBeamPair(shafts,ahead);
                        game.enabled=true;
                        yield break;
                    }
                    Save($"damp-{place}-{hour}");
                    if(hour!="noon")
                    {
                        owner.SetValue(shafts,null);
                        yield return Frames(6);
                        Save($"damp-{place}-{hour}-off");
                        owner.SetValue(shafts,game);
                    }
                    if(Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")!="0") continue;
                    var times=new Dictionary<bool,List<double>>{[true]=new(),[false]=new()};
                    for(int round=0;round<8;round++)
                    {
                        bool on=round%2==0;
                        owner.SetValue(shafts,on?game:null);
                        for(int i=-6;i<20;i++)
                        {
                            game.weather.Simulate(game,1e-6f);
                            FrameTimingManager.CaptureFrameTimings();
                            yield return Frames(1);
                            if(i>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) times[on].Add(timing[0].gpuFrameTime);
                        }
                    }
                    owner.SetValue(shafts,game);
                    double Middle(bool on) => times[on].Count==0 ? 0 : times[on].OrderBy(t=>t).ElementAt(times[on].Count/2);
                    Debug.Log(FormattableString.Invariant($"LOOK damp {place} {hour} GPU median {Middle(true):F3} ms, without {Middle(false):F3} ms, n={times[true].Count} at {game.eyes.pixelWidth}x{game.eyes.pixelHeight} scale {pipeline.renderScale}"));
                }
            }
            game.enabled=true;
        }

        // Hold one cloud edge fixed on the ground. For the first frame only,
        // give the shafts uniform cover equal to Swift's (the old lighting).
        static IEnumerator WoodBeamPair(LightShafts shafts,Vector3 ahead)
        {
            var shift=Shader.GetGlobalVector("_CloudShift");
            var fade=Shader.GetGlobalVector("_CloudFade");
            var sun=Shader.GetGlobalVector("_LocalSun");
            var light=game.weather.daylight;
            float intensity=light.intensity;
            var now=Shader.GetGlobalTexture("_CloudSun");
            var past=Shader.GetGlobalTexture("_CloudSunPast");
            var direction=new Vector2(ahead.x*shift.z-ahead.z*shift.w,ahead.x*shift.w+ahead.z*shift.z);
            const float depth=6;
            Texture3D Page(bool edge)
            {
                var page=new Texture3D(128,128,1,TextureFormat.RGBAHalf,false);
                var pixels=new Color[128*128];
                for(int y=0;y<128;y++)
                for(int x=0;x<128;x++)
                {
                    float along=Vector2.Dot(direction,new Vector2(x-64,y-64));
                    pixels[y*128+x]=new Color(edge && along>.5f ? 0 : depth,0,0);
                }
                page.SetPixels(pixels);
                page.Apply();
                return page;
            }
            var uniform=Page(false);
            var edge=Page(true);
            var field=typeof(LightShafts).GetField("material",Instance);
            var original=Part<Material>(shafts,"material");
            var control=new Material(original);
            control.SetTexture("_CloudSun",uniform);
            control.SetTexture("_CloudSunPast",uniform);
            try
            {
                var covered=sun;
                covered.w=1-Mathf.Exp(-.30f*depth);
                light.intensity*=(1-.68f*covered.w)/(1-.68f*sun.w);
                Shader.SetGlobalVector("_LocalSun",covered);
                // Put Swift at the centre texel of both pages.
                Shader.SetGlobalVector("_CloudFade",new Vector4(-shift.x,-shift.y,-shift.x,-shift.y));
                Shader.SetGlobalTexture("_CloudSun",edge);
                Shader.SetGlobalTexture("_CloudSunPast",edge);
                field.SetValue(shafts,control);
                yield return Frames(30);
                Save("wood-beams-1-uniform");
                field.SetValue(shafts,original);
                yield return Frames(6);
                Save("wood-beams-2-edge");
            }
            finally
            {
                field.SetValue(shafts,original);
                light.intensity=intensity;
                Shader.SetGlobalVector("_LocalSun",sun);
                Shader.SetGlobalVector("_CloudFade",fade);
                Shader.SetGlobalTexture("_CloudSun",now);
                Shader.SetGlobalTexture("_CloudSunPast",past);
                UnityEngine.Object.Destroy(control);
                UnityEngine.Object.Destroy(uniform);
                UnityEngine.Object.Destroy(edge);
            }
        }
    }
}
