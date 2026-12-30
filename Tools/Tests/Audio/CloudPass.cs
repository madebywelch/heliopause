using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // In the Studio copy, put this file in Tools/Tests/Look and render cloudpass with Swift.
        // A single rain column has a dry upper deck, a gap and a wet low head.
        [LookView("cloudpass")]
        static IEnumerator CloudPass(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.Settings=new FlightSettings();
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
            yield return Frames(90);
            var air=game.weather.Airflow;
            double lat=game.Latitude, lon=game.SurfaceAngle;
            float top=air.CloudTop+380;
            void Fly(float t)
            {
                float descent=(top-1450)/26;
                float y=top-descent*Mathf.Min(t,26);
                game.Local.ManualEntry(lat,lon+90*t/OceanWorld.Radius,y,new Vector3(0,t<26?-descent:0,90));
                game.StopTurn(Quaternion.Euler(22,0,0));
                if(Mathf.RoundToInt(t*30)%30==0)
                    Debug.Log($"LOOK crossing {t:F0} height {y:F0} depth {air.CloudDepth:F2} rain {air.Rain:F3} frozen {air.Frozen:F2}");
            }
            Fly(0);
            yield return Frames(45);
            yield return Minute("cloudpass",30,Fly);
            Set("Exterior",true);
            yield return Minute("cloudoutside",3,t=>Fly(26+t));
        }
    }
}
