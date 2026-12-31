using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        static void CheckBerths()
        {
            var seen=new HashSet<(double,double)>();
            int same=0;
            var timer=new System.Diagnostics.Stopwatch();
            for(uint seed=1;seed<=256;seed++)
            {
                timer.Start();
                var at=LandingSite.Find(seed);
                timer.Stop();
                if(!seen.Add((at.East,at.North))) throw new InvalidOperationException($"Repeated landing {seed}");
                var host=LandingSite.ForCrew(seed,0);
                var sent=LandingSite.Berths;
                var guest=LandingSite.ForCrew(sent,1);
                if(host.East==at.East && host.North==at.North) same++;
                else Debug.Log($"LOOK crew fallback {seed}");
                if(LandingSite.Host.East!=host.East || LandingSite.Host.North!=host.North ||
                    guest.East!=sent[1].x || guest.North!=sent[1].y || sent[0]==sent[1])
                    throw new InvalidOperationException($"Crew disagreed at landing {seed}");
            }
            Debug.Log($"LOOK distinct solo landings {seen.Count}, same host with guest {same}, Find total {timer.Elapsed.TotalMilliseconds:F2} ms");
        }

        static bool CheckLandingQuests(uint seed,LandingSite at)
        {
            var ores=new HashSet<Matter>();
            var veins=new List<Lode>();
            float reach=ShipType.Swift.OreRange;
            PulseVeins.Search(0,at.East,at.North,reach,veins);
            foreach(var body in veins)
            {
                if(body.ore is not (Matter.Iron or Matter.Graphite or Matter.Copper or Matter.Quartz) ||
                    !PulseVeins.Outcrop(0,body,out double x,out double z)) continue;
                double radius=body.ore==Matter.Iron?150:reach;
                if(Math.Pow(x-at.East,2)+Math.Pow(z-at.North,2)>radius*radius) continue;
                if(Strata.Identify(0,x,z,OceanWorld.IntactHeight(x,z),out _)==body.ore) ores.Add(body.ore);
            }
            var beds=new List<Pool>();
            new Pools().Scan(new Heliopause.Place(0,at.East,at.North,0),reach,new PoolStore(),beds);
            bool oil=beds.Exists(b=>b.Seep && Pools.Vent(b.East+4,b.North+4).Key==b.Key);
            bool home=game.GetComponent<Instruments>().CrateGround(out _,out _);
            Debug.Log($"LOOK landing quests {seed} exposed {string.Join(",",ores)} oil {oil} home {home}");
            return home && oil && ores.Count==4;
        }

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
                CheckBerths();
                game.Pack.Stow();
                CragRule.Trial=(0,0,100000f);
                // Lowest scores in landings.csv, ties in seed order.
                uint[] worst={68,47,143,183,226,163,204,101,213,46};
                var checks=new List<uint>(worst);
                for(uint seed=1;checks.Count<30;seed++)
                    if(!checks.Contains(seed)) checks.Add(seed);
                int ready=0;
                foreach(uint seed in checks)
                {
                    Call(game,"MoveSite",seed);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    yield return Frames(150);
                    Helmet(false);
                    var at=LandingSite.Current;
                    if(CheckLandingQuests(seed,at) && ++ready==20) break;
                    if(Array.IndexOf(worst,seed)<0) continue;
                    double e=at.East+8,n=at.North+5;
                    OceanWorld.TryLand(e,n,out float deck,out _);
                    var eye=Place(e,n,deck+LandingGear.Feet[0].y+1.7f);
                    var local=Quaternion.Inverse(game.Rotation);
                    yield return Still($"landing-region-{seed:000}",eye,eye+local*new Vector3(-.14f,-.08f,1),local*Vector3.up,63);
                }
                Debug.Log($"LOOK quest sites ready {ready}");
            }
            finally { CragRule.Trial=null; Environment.SetEnvironmentVariable(flag,previous); }
        }
    }
}
