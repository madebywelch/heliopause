using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("valley-weather")]
        static IEnumerator ValleyWeather(Vector3 spot,Vector3 light)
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
            game.enabled=false;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;

            // Look across a low shore toward rising land, from just above the bank.
            var site=LandingSite.Current;
            var day=WorldClimate.DayAt(0,site.Latitude,site.Longitude,0,0);
            double morning=day.Sunrise+.026*day.Length;
            var sun=SolarSystem.Surface(0,site.Latitude,site.Longitude,0,morning).Direction;
            var horizontal=Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            float best=float.MinValue;
            Vector3 ahead=horizontal;
            double east=site.East,north=site.North;
            for(int i=0;i<36;i++)
            {
                var ray=Quaternion.Euler(0,i*10,0)*horizontal;
                for(int j=-4;j<=4;j++)
                {
                    double x=site.East+j*160*ray.z,z=site.North-j*160*ray.x;
                    float Ground(int d) => OceanWorld.IntactHeight(x+d*ray.x,z+d*ray.z,16);
                    if(Ground(-500)>115 || Ground(-250)>95) continue;
                    float score=Mathf.Clamp(Ground(1400),0,300)+Mathf.Clamp(Ground(650),0,120)
                        -Mathf.Abs(Ground(0))-130*Mathf.Abs(Vector3.Dot(ray,horizontal)-.5f);
                    if(Ground(250)<0 || Ground(450)<0) score+=150;
                    if(score<=best) continue;
                    best=score;
                    ahead=ray;
                    east=x-500*ray.x;
                    north=z-500*ray.z;
                }
            }
            double lat=east/OceanWorld.Radius,lon=north/OceanWorld.Radius;
            float height=Mathf.Max(155,OceanWorld.IntactHeight(east,north)+30);
            game.Local.ManualEntry(lat,lon,height,Vector3.zero);
            var point=OceanWorld.Point(lat,lon);
            // Sample different weather histories at the same solar hour.
            int wet=0,deep=0;
            double clock=0;
            float peak=0;
            for(int i=0;i<256;i++)
            {
                double t=morning+62440+i*SolarSystem.Period;
                float density=WeatherFog.Valley(lat,lon,morning,t);
                if(density>.01f) wet++;
                if(density>.7f) deep++;
                Squall.Sample(point,(float)t,out float cover);
                float score=density*(1-.35f*cover);
                if(score<=peak) continue;
                peak=score;
                clock=t;
            }
            Debug.Log($"LOOK valley {wet}/256 with fog, {deep} deep at dawn, best {peak:F3} at {east},{north}");
            if(peak<=0) throw new InvalidOperationException("No valley bank");
            double lifting=morning;
            float error=float.MaxValue;
            for(int i=1;i<=64;i++)
            {
                double delta=i*day.Length/512;
                float amount=WeatherFog.Valley(lat,lon,morning+delta,clock+delta);
                float miss=Mathf.Abs(amount-.38f);
                if(miss>=error) continue;
                error=miss;
                lifting=morning+delta;
            }
            foreach(double epoch in new[]{morning,lifting})
            {
                BinarySystem.Reset(epoch);
                Set("Sun",SolarSystem.Observe(game));
                var turn=Quaternion.Inverse(game.Rotation);
                game.eyes.fieldOfView=56;
                game.eyes.transform.SetPositionAndRotation(turn*(ahead*10),
                    Quaternion.LookRotation(turn*(ahead-Vector3.up*.18f),turn*Vector3.up));
                float seconds=(float)(clock+epoch-morning);
                game.weather.Airflow.Seek(seconds,height,point);
                for(int i=0;i<270 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                var bank=Shader.GetGlobalVector("_PanFog");
                Debug.Log($"LOOK valley sun {game.Sun.Direction.y:F3} epoch {epoch} clock {seconds} bank {bank:F5}");
                if(epoch==morning)
                {
                    Save("valley-dawn");
                    // Same light, waves and cloud, removing only the bank.
                    Shader.SetGlobalVector("_PanFog",Vector4.zero);
                    yield return Frames(8);
                    Save("valley-clear");
                }
                else Save("valley-lifting");
            }
            game.enabled=true;
        }
    }
}
