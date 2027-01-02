using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-steps")]
        static IEnumerator VesperSteps(Vector3 spot,Vector3 light)
            => StepsAt(218408271,"vesper-steps");

        [LookView("vesper-divides")]
        static IEnumerator VesperDivides(Vector3 spot,Vector3 light)
        {
            // Replay the first random landing with its original framing,
            // then look uphill at two independent draws kept for comparison.
            yield return StepsAt(218408271,"vesper-divides",true);
            yield return StepsAt(716712723,"vesper-divides-2");
            yield return StepsAt(1762518301,"vesper-divides-3");
        }

        static IEnumerator StepsAt(uint seed,string label,bool replay=false)
        {
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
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
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                var plants=game.weather.GetComponent<FloraField>();
                for(int i=0;i<90;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);

                // Stand on the uphill side of Swift. Favour a distant ridge
                // above a dip in the foreground over a nearby bank.
                float best=float.NegativeInfinity,bearing=0,eye=0,rise=0;
                double east=0,north=0;
                for(int angle=0;angle<(replay?1:360);angle+=3)
                {
                    int turn=replay?234:angle;
                    float e=Mathf.Sin(turn*Mathf.Deg2Rad),n=Mathf.Cos(turn*Mathf.Deg2Rad);
                    double x=site.East+22*e,z=site.North+22*n;
                    float ground=OceanWorld.Height(x,z);
                    if(ground<=0) continue;
                    float y=ground+1.7f,low=y,horizon=-1;
                    for(int away=50;away<=2000;away+=50)
                    {
                        float h=OceanWorld.Height(x+e*away,z+n*away);
                        float slope=(h-y)/away;
                        if(away>=500)
                        {
                            float score=slope+Mathf.Min(.16f,(y-low)/400)-2*Mathf.Max(0,horizon-slope);
                            if(score>best)
                                (best,bearing,east,north,eye,rise)=(score,turn,x,z,y,slope);
                        }
                        horizon=Mathf.Max(horizon,slope);
                        low=Mathf.Min(low,h);
                    }
                }
                if(float.IsNegativeInfinity(best)) throw new InvalidOperationException("No open sightline");
                float pitch=replay?6.35f:Mathf.Clamp(Mathf.Atan(rise)*Mathf.Rad2Deg*.55f,3,25);
                Debug.Log($"LOOK steps preview {ReliefMap.Revision} seed {seed} Swift {site.East},{site.North} eye {east},{north},{eye} bearing {bearing} pitch {pitch:F2} sun {game.Sun.Direction.ToString("F4")} epoch {BinarySystem.Time:F2} weather Clear");
                float dx=Mathf.Sin(bearing*Mathf.Deg2Rad),dz=Mathf.Cos(bearing*Mathf.Deg2Rad);
                foreach(int grid in new[]{4,8,16,32})
                {
                    float last=eye-1.7f,peak=0;
                    int run=0,longest=0;
                    for(int d=grid;d<=2000;d+=grid)
                    {
                        float h=ReliefMap.Sample(east+d*dx,north+d*dz,grid).height;
                        float grade=(h-last)/grid;
                        peak=Mathf.Max(peak,grade);
                        run=grade>.7f?run+grid:0;
                        longest=Mathf.Max(longest,run);
                        last=h;
                    }
                    Debug.Log($"LOOK steps grid {grid} m peak uphill grade {peak:F2} longest above 70% {longest} m");
                }
                var inverse=Quaternion.Inverse(game.Rotation);
                var from=Place(east,north,eye);
                yield return Still(label,from,from+inverse*(Quaternion.Euler(-pitch,bearing,0)*Vector3.forward),inverse*Vector3.up,55);
            }
            finally
            {
                Environment.SetEnvironmentVariable(flag,previous);
                game.enabled=true;
            }
        }
    }
}
