using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("storm-flash")]
        static IEnumerator StormFlash(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);

            // Pick a scheduled stroke in CloudMarch.Strike's first distant channel.
            // Place the front across the water there and let the game fire it.
            const float period=4.8f;
            int slot=Mathf.CeilToInt(SkyClock/period);
            float Roll(int channel) => OceanWorld.SiteSeed(0,slot,channel)*(1f/4294967296f);
            while(Roll(51)>.12f || Roll(51)<.05f) slot++;
            float range=14000+70000*Roll(51), bearing=2*Mathf.PI*Roll(61);
            float when=slot*period+.8f*Roll(41);
            var at=Scout("storm-flash",.12f,.85f,90,(a,b,c)=>
                Height(a,b) is >2 and <25 && Sees(a,b,bearing,h=>h<0,350,900,2200) &&
                Forecast(a,b,7000,f=>f.Storm<.40f));
            at.Bearing=bearing;
            var day=WorldClimate.DayAt(0,at.Latitude,at.Angle,0,0);
            at.Epoch=day.Sunset+.028*day.Length;
            yield return Sky("storm-flash",at,Height(at.Latitude,at.Angle)+3,6,13,45,0,WeatherPreset.Squall,range);
            var air=game.weather.Airflow;
            air.Seek(when-.5f,0,OceanWorld.Point(at.Latitude,at.Angle));
            for(int frame=0;frame<43;frame++)
            {
                game.weather.Simulate(game,1f/60);
                yield return Frames(1);
                if(frame==27) Save("storm-flash-before");
            }
            var stroke=Shader.GetGlobalVectorArray("_CloudBolt")[1];
            Debug.Log($"LOOK storm-flash range {range:F0} age {air.Seconds-when:F3} strength {stroke.w:F2}");
            if(stroke.w<=0) throw new System.InvalidOperationException("No distant flash in the frame.");
            Save("storm-flash");
        }
    }
}
