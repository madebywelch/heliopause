using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("foldray-range")]
        static IEnumerator FoldrayRange(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,722,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            // Plant forces clear skies while it finds the herd.
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Live))
                throw new InvalidOperationException("Cannot restore live weather");
            t.plants.SurveyFoldray(t);
        }
    }
}
