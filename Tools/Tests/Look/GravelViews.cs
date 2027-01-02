using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-gravel")]
        static IEnumerator SwiftGravel(Vector3 spot,Vector3 light)
        {
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            uint seed=unchecked((uint)Guid.NewGuid().GetHashCode());
            Helmet(false);
            game.enabled=false;
            try
            {
                Environment.SetEnvironmentVariable(flag,"1");
                game.SelectTerrain(LandingSite.PreviewTerrain);
                Call(game,"MoveSite",seed);
                var site=LandingSite.Current;
                if(!site.Valid || site.World!=0 || game.Hull!=ShipType.Swift)
                    throw new InvalidOperationException("Expected Swift on Vesper");

                // Keep the same patch of loose stones just beyond the ramp.
                Vector3 patch=default;
                float best=float.NegativeInfinity;
                foreach(string hour in new[]{"departure","grazing"})
                {
                    if(hour=="grazing")
                    {
                        double epoch=GridHour(.18f);
                        BinarySystem.Reset(epoch);
                        Set(game,"Sun",SolarSystem.Observe(game));
                        game.weather.Airflow.Seek((float)epoch,site.Deck,OceanWorld.Point(site.Latitude,site.Longitude));
                    }
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    for(int frame=0;frame<90;frame++)
                    {
                        game.weather.Simulate(game,1f/60);
                        yield return Frames(1);
                    }
                    if(hour=="departure")
                    {
                        for(int x=8;x<=13;x++)
                        for(int z=-7;z<=-1;z++)
                        {
                            if(!Physics.Raycast(new Vector3(x,12,z),Vector3.down,out var hit,24,
                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(hit.collider)) continue;
                            var bed=GroundBed.Read(game,hit);
                            float score=bed.Stones+(bed.Surface is GroundBed.Kind.Gravel or GroundBed.Kind.Scree ? 1 : 0);
                            if(score>best) (best,patch)=(score,hit.point);
                        }
                        if(float.IsNegativeInfinity(best)) throw new InvalidOperationException("No ground beside Swift");
                    }
                    Log($"Swift gravel seed {seed} site {site.East},{site.North} patch {patch:F3} {hour} sun {game.Sun.Direction:F3}");
                    var eye=patch+new Vector3(-.55f,.38f,-.32f);
                    foreach(string version in new[]{"before","after"})
                    {
                        Shader.SetGlobalFloat("_OldGravelCast",version=="before"?1:0);
                        yield return Still($"vesper-gravel-{hour}-{version}",eye,patch,Vector3.up,54);
                    }
                }
            }
            finally
            {
                Shader.SetGlobalFloat("_OldGravelCast",0);
                Environment.SetEnvironmentVariable(flag,previous);
                game.enabled=true;
            }
        }
    }
}
