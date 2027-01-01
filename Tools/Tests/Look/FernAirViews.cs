using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The first flight to graphite 77 m up on Low, as in the blind play of hp-2he5t:
        // bare leaves out the painted ferns, the others fly on over them.
        [LookView("fern-air")]
        static IEnumerator FernAir(Vector3 spot,Vector3 light)
        {
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.size=1;
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(3);
            PictureOptions.Forced=false;
            if(FloraField.Distance!=.75f) throw new InvalidOperationException("Low was not taken");
            Helmet(false);
            game.enabled=false;
            game.SelectTerrain(2);
            HideShip(true);
            Call(game,"SetStation",Expedition.Station.Helm);
            game.StopTurn(Quaternion.identity);
            var ahead=new Vector3(Mathf.Sin(136.8f*Mathf.Deg2Rad),0,Mathf.Cos(136.8f*Mathf.Deg2Rad));
            float floor=OceanWorld.Height(-49956,38506);
            bool bare=false;
            void Bare(ScriptableRenderContext _,Camera __) { if(bare) Shader.SetGlobalVector("_BrushPatch",Vector4.zero); }
            RenderPipelineManager.beginCameraRendering+=Bare;
            try
            {
                for(int k=0;k<4;k++)
                {
                    double e=-49956+ahead.x*20*k,n=38506+ahead.z*20*k;
                    game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,floor+77,Vector3.zero);
                    game.eyes.transform.SetPositionAndRotation(Vector3.zero,Quaternion.Inverse(game.Rotation)*Quaternion.Euler(20.5f,136.8f,0));
                    game.eyes.fieldOfView=64;
                    if(k==0)
                    {
                        Set(game,"Sun",SolarSystem.Observe(game));
                        game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    }
                    for(int f=0;f<(k==0?260:40);f++)
                    {
                        game.weather.Simulate(game,1f/60);
                        yield return Frames(1);
                    }
                    bare=k==0;
                    yield return Frames(3);
                    if(bare) Save("fern-air-bare");
                    bare=false;
                    yield return Frames(3);
                    Save($"fern-air-{20*k}");
                }
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering-=Bare;
                HideShip(false);
                game.enabled=true;
            }
        }
    }
}
