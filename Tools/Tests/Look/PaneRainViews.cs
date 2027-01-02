using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-weather")]
        static IEnumerator VesperWeather(Vector3 spot,Vector3 light)
        {
            yield return RainHelm(spot,light);
            yield return VesperStars(spot,light);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);

            // Fly over the same broken cloud field at noon and as the sun sets.
            var at=Scout("vesper-noon",.96f,1,120,(a,b,c)=>Height(a,b)>10 &&
                Forecast(a,b,9000,f=>f.Storm<.4f) &&
                game.weather.Airflow.Front(a,b).Coverage is >.22f and <.68f);
            sizing="vesper-noon";
            yield return Sky(sizing,at,Height(at.Latitude,at.Angle)+340,30,-9,62);
            for(int i=0;i<1000;i++)
            {
                at.Epoch+=SolarSystem.Period/2000;
                var sun=SolarSystem.Surface(0,at.Latitude,at.Angle,0,at.Epoch).Direction;
                if(sun.y>.025f) continue;
                at.Bearing=Mathf.Atan2(sun.x,sun.z);
                sizing="vesper-rose-dusk";
                yield return Sky(sizing,at,3400,30,3,58,16);
                sizing=null;
                yield break;
            }
            throw new System.InvalidOperationException("No sunset above the cloud field");
        }

        [LookView("rain-helm")]
        static IEnumerator RainHelm(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(30);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain))
                throw new System.InvalidOperationException("Rain unavailable");
            yield return Frames(300);
            Debug.Log($"LOOK rain-helm rain {game.weather.LocalAir.Rain:F3} pane radius {Shader.GetGlobalFloat("_PaneRadius"):F3}");
            Save("rain-helm");
        }
    }
}
