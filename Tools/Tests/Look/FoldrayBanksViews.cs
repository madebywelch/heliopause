using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("foldray-banks")]
        static IEnumerator FoldrayBanks(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            // Pasture setup loads the meadow but moves the lip with the wind.
            // Compare the same stones surveyed in hp-i0y0a.
            foreach(var (seed,east,north) in new[]
            {
                (821,7960.6219379901886,-76664.856123924255),
                (991,1516.0372157096863,-75416.563123226166),
                (1047,17884.266324996948,-73725.99356508255),
                (1002,-70540.4198770523,-42011.554539203644)
            })
            {
                RunChecks.Planting t=null;
                foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
                if(t.fault!=null) throw new InvalidOperationException(t.fault);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Live))
                    throw new InvalidOperationException("Cannot restore live weather");
                t.plants.FoldrayBank(seed,east,north,BinarySystem.Time);
            }
        }
    }
}
