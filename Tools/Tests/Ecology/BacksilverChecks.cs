#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    internal static class BacksilverChecks
    {
        internal static void Sites()
        {
            static bool Lives(float depth=.32f,float fetch=.12f,float marsh=.8f,float rock=.1f,
                float up=1,float loose=0,float celsius=8,int world=0) =>
                FloraField.BacksilverSite(world,depth,fetch,marsh,rock,up,loose,celsius);
            static void Reject(bool lives,string place)
            {
                if(lives) throw new InvalidOperationException("Backsilver grew on "+place);
            }
            Reject(Lives(-.01f),"dry fringe");
            Reject(Lives(.149f),"exposed shallows");
            Reject(Lives(.501f),"deep sand");
            Reject(Lives(fetch:.4f),"a breaking shore");
            Reject(Lives(loose:.1f),"shifting sand");
            Reject(Lives(celsius:-5),"a frozen bed");
            Reject(Lives(marsh:0),"a non-marsh shore");
            Reject(Lives(rock:.8f),"bare rock");
            Reject(Lives(up:.91f),"a steep bank");
            Reject(Lives(world:2),"Lumen");
            if(!Lives(.15f) || !Lives(.50f)) throw new InvalidOperationException("Lost the limits of sheltered sand");
        }

        internal static void Continue(Expedition game,double x,double z)
        {
            var field=game.weather.GetComponent<FloraField>();
            field.SurveySilver(x,z);
            var before=field.silver.ToArray();
            if(!before.Any(root=>Math.Abs(root.x-x)<.01 && Math.Abs(root.z-z)<.01))
                throw new InvalidOperationException("Missing the recorded Backsilver root");
            var survey=OceanWorld.RockSurvey;
            try
            {
                OceanWorld.RockSurvey=null;
                field.SurveySilver(x,z);
                if(field.silver.Count!=0) throw new InvalidOperationException("Backsilver grew without rock shelter");
            }
            finally { OceanWorld.RockSurvey=survey; }
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            if(!copy.Now.Present) throw new InvalidOperationException("No saved flight over the marsh");
            game.RestoreJourney(copy,copy.Now);
            field.SurveySilver(x,z);
            if(!before.SequenceEqual(field.silver)) throw new InvalidOperationException("Backsilver changed on Continue");
            Debug.Log($"LOOK Backsilver retained {before.Length} roots, bearings and ages on Continue");
        }
    }
}
#endif
