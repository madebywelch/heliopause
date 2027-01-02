using System;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-waterline")]
        static IEnumerator ShoreSky(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            var home=LandingSite.Current;
            if(!Seek(home.East,home.North,(x,z)=>OceanWorld.Height(x,z)<0 &&
                Fall(x,z,8).magnitude<.16f && !Enclosed(x,z),6000,out var s))
                throw new InvalidOperationException("No open beach near landing");

            double east=s.East-5*s.Out.x, north=s.North-5*s.Out.y;
            var feet=new Vector3((float)(east-home.East),OceanWorld.Height(east,north)-home.Deck,
                                 (float)(north-home.North));
            float yaw=Mathf.Atan2(s.Out.x,s.Out.y)*Mathf.Rad2Deg;
            Stand(Quaternion.Inverse(game.Rotation)*feet,yaw,5);
            double hour=Hour(s,.45f,.7f,.2f);
            BinarySystem.Reset(hour);
            game.weather.Airflow.Seek((float)hour,home.Deck,OceanWorld.Point(home.Latitude,home.Longitude));
            foreach(string mode in new[]{"live","clear","paused"})
            {
                game.enabled=mode!="paused";
                if(game.enabled && !game.weather.DebugPanel.Set(game,mode=="live" ? WeatherPreset.Live : WeatherPreset.Clear))
                    throw new InvalidOperationException("Cannot set "+mode);
                for(int i=0;i<150;i++)
                {
                    if(!game.enabled) game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                var eye=game.eyes.transform;
                Debug.Log($"LOOK waterline {mode} beach {s.East:F1},{s.North:F1} outside {game.Outside} eye {eye.position} forward {eye.forward} sky {RenderSettings.skybox} sun {Shader.GetGlobalVector("_LocalSun"):F3} fog {Shader.GetGlobalVector("_MarineFog"):F6} water {Shader.GetGlobalVector("_WaterPlane"):F3}");
                Save("waterline-"+mode);
            }
            game.enabled=true;
        }
    }
}
