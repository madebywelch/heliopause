using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("landing-region")]
        static IEnumerator LandingRegion(Vector3 spot,Vector3 light)
        {
            deadline+=1200;
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            try
            {
                Environment.SetEnvironmentVariable(flag,"1");
                game.enabled=true;
                game.SelectTerrain(LandingSite.PreviewTerrain);
                var seen=new HashSet<(double,double)>();
                for(uint seed=1;seed<=256;seed++)
                {
                    var at=LandingSite.Find(seed);
                    if(!seen.Add((at.East,at.North))) throw new InvalidOperationException($"Repeated landing {seed}");
                }
                Debug.Log($"LOOK distinct landings {seen.Count}");
                game.Pack.Stow();
                // Lowest scores in hp-1u42v landings.csv, ties in seed order.
                foreach(uint seed in new uint[]{72,179,191,49,198,229,7,93,102,215})
                {
                    Call(game,"MoveSite",seed);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    yield return Frames(150);
                    Helmet(false);
                    var at=LandingSite.Current;
                    double e=at.East+8,n=at.North+5;
                    OceanWorld.TryLand(e,n,out float deck,out _);
                    var eye=Place(e,n,deck+LandingGear.Feet[0].y+1.7f);
                    var local=Quaternion.Inverse(game.Rotation);
                    yield return Still($"landing-region-{seed:000}",eye,eye+local*new Vector3(-.14f,-.08f,1),local*Vector3.up,63);
                }
            }
            finally { Environment.SetEnvironmentVariable(flag,previous); }
        }
    }
}
