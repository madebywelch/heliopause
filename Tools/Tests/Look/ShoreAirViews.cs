using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Match fern-air-60 on the first flight to graphite, 77 m up on Low.
        [LookView("fern-coast")]
        static IEnumerator ShoreAir(Vector3 spot,Vector3 light)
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
                    yield return Frames(6);
                }
                Save("fern-coast");
            }
            finally
            {
                HideShip(false);
                game.enabled=true;
            }
        }
    }
}
