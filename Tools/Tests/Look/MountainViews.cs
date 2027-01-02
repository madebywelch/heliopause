using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("river-mountains")]
        static IEnumerator RiverMountains(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            game.Local.ManualEntry(-.024986000758334,.018853999958076,17.305235,Vector3.zero);
            game.StopTurn(new Quaternion(.01496825f,.00001097f,-.00498337f,.99987555f));
            Call(game,"SetStation",Expedition.Station.Walking);
            Helmet(false);
            var plants=game.weather.GetComponent<FloraField>();
            void Before()=>Shader.SetGlobalFloat("_PlainMountain",1);
            void After()=>Shader.SetGlobalFloat("_PlainMountain",0);
            foreach(string preset in new[]{"High","Low"})
            {
                var chosen=FlightSettings.Parse(game.Settings.Write());
                chosen.Choose(preset);
                chosen.Revision++;
                game.Settings=chosen;
                PictureOptions.Forced=true;
                yield return Frames(4);
                PictureOptions.Forced=false;
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                pipeline.renderScale=.7f;
                game.eyes.fieldOfView=64;
                // 0207 and 0208 predate the next autosave. Use the feet in
                // each report and match the skyline against 0209's saved gaze.
                for(int shot=preset=="High"?207:209;shot<=209;shot++)
                {
                    var feet=shot==207 ? new Vector3(5.46314f,-.96144f,10.31593f)
                        : shot==208 ? new Vector3(7.44768f,-.95928f,10.51403f)
                        : new Vector3(7.44846f,-.95928f,10.51413f);
                    float yaw=shot==207 ? 265.8f : 262.378f;
                    var facing=Quaternion.Inverse(game.Rotation)*Quaternion.Euler(0,yaw,0);
                    game.eyes.transform.SetPositionAndRotation(feet+facing*new Vector3(0,1.62f,.11f),
                        facing*Quaternion.Euler(1.737f,0,0));
                    BinarySystem.Reset(98.7741+(shot-207)*1.594);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    game.weather.Airflow.Seek(82936.77f+(shot-207)*1.594f,game.Altitude,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                    for(int i=0;i<270;i++)
                    {
                        game.weather.Simulate(game,1f/60);
                        plants.Refresh(false);
                        yield return Frames(1);
                    }
                    plants.Refresh(true);
                    string label=$"0{shot}-{preset}";
                    Debug.Log($"LOOK {label} scale {pipeline.renderScale} terrain {ReliefMap.Revision} sun {SolarSystem.Observe(game).Direction}");
                    Before();
                    yield return Frames(18);
                    Save(label+"-before");
                    After();
                    yield return Frames(18);
                    Save(label+"-after");
                    if(shot==209)
                    {
                        yield return Cost(label,After,Before);
                        After();
                    }
                }
            }
            game.enabled=true;
        }
    }
}
