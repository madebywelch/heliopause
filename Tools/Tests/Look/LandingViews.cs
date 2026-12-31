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
            for(uint seed=1;seed<=LandingSite.SurveyCount;seed++)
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
                var low=FlightSettings.Parse(game.Settings.Write());
                low.Choose("Low");
                low.size=1;
                low.Revision++;
                game.Settings=low;
                PictureOptions.Forced=true;
                yield return Frames(3);
                PictureOptions.Forced=false;
                if(FloraField.Distance!=.75f) throw new InvalidOperationException("Low was not taken");
                game.enabled=true;
                game.Pack.Stow();
                int ready=0;
                // Frame zero is the shipping start. Never skip a weak view.
                for(uint seed=0;seed<=24;seed++)
                {
                    if(seed==0)
                    {
                        Environment.SetEnvironmentVariable(flag,null);
                        game.SelectTerrain(2);
                    }
                    if(seed==1)
                    {
                        Environment.SetEnvironmentVariable(flag,"1");
                        game.SelectTerrain(LandingSite.PreviewTerrain);
                        CheckBerths();
                        CragRule.Trial=(0,0,100000f);
                    }
                    Call(game,"MoveSite",seed==0?LandingSite.First:seed);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    yield return Frames(150);
                    Helmet(false);
                    var at=LandingSite.Current;
                    Debug.Log($"LOOK ramp {seed} at {at.East},{at.North}");
                    if(seed>0 && CheckLandingQuests(seed,at)) ready++;
                    double e=at.East+7.2,n=at.North-4.1;
                    if(!OceanWorld.TryLand(e,n,out float deck,out _)) throw new InvalidOperationException("Missing ramp ground");
                    var eye=Place(e,n,deck+LandingGear.Feet[0].y+1.7f);
                    var local=Quaternion.Inverse(game.Rotation);
                    game.enabled=false;
                    var camera=game.eyes.transform;
                    var home=(camera.localPosition,camera.localRotation,game.eyes.fieldOfView);
                    camera.SetPositionAndRotation(eye,local*Quaternion.LookRotation(new Vector3(1,-.08f,0)));
                    game.eyes.fieldOfView=63;
                    yield return Settle($"landing-region-{seed:000}");
                    (camera.localPosition,camera.localRotation,game.eyes.fieldOfView)=home;
                    game.enabled=true;
                }
                Debug.Log($"LOOK quest sites ready {ready}");
            }
            finally { CragRule.Trial=null; Environment.SetEnvironmentVariable(flag,previous); }
        }
    }
}
