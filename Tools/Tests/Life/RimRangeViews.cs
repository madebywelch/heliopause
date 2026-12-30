using System;
using System.Collections;
using UnityEngine;
namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("rim-range")]
        static IEnumerator RimRange(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            Helmet(false);
            game.Pack.Stow();
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(Quaternion.identity);
            BinarySystem.Reset(953179);
            yield return Frames(240);
            game.enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            LifeAtlas.Forget();
            foreach(uint key in new uint[]{463751136,3668717792,1322541024})
            {
                LifeAtlas.Survey(LifeAtlas.DemeOf(key));
                var h=LifeAtlas.Home(key);
                if(h==null)
                {
                    Debug.Log($"LOOK RANGE {key} vacant");
                    continue;
                }
                var bed=h.summer.At(HerdHome.Bed);
                double start=0,lead=1800*LifeHash.Unit(key,910);
                for(;start<2*SolarSystem.DayOf(2);start+=600)
                {
                    var sky=WorldClimate.DayAt(2,bed.East/OceanWorld.Radius,bed.North/OceanWorld.Radius,bed.Height,start);
                    if(sky.Sunlit && sky.Sunset is >36*3600 and <37*3600) break;
                }
                start=1800*Math.Floor((start+lead)/1800)+900-lead;
                // Rebuild the same day in reverse, like a crew member arriving late.
                var visits=new HerdPlan[48];
                for(int i=0;i<48;i++) LifeScript.Where(h,start+1800*i,out visits[i]);
                LifeAtlas.Forget();
                LifeAtlas.Survey(LifeAtlas.DemeOf(key));
                h=LifeAtlas.Home(key);
                for(int i=47;i>=0;i--)
                    if(!LifeScript.Where(h,start+1800*i,out var again) || !again.Equals(visits[i]))
                        throw new InvalidOperationException($"Changed route {key} at round {i}");
                Debug.Log($"LOOK RANGE {key} extra {h.summer.sites.Length-HerdHome.Roles}");
                // Independent Earth days. Keep leases and cuts across return visits.
                foreach(int offset in new[]{0,96,240})
                {
                    double grams=0,daily=0;
                    int rounds=0,pits=0,frozen=0,stops=0;
                    uint seen=0;
                    var cuts=new int[4];
                    plants.FreshRange();
                    for(int i=0;i<48;i++)
                    {
                        double t=start+1800*(offset+i);
                        if(!LifeScript.Where(h,t,out var plan) || plan.Act!=FaunaAct.Graze) continue;
                        rounds++;
                        var site=h.summer.At(plan.Site);
                        if(site.Kind!=LifeStation.Feed || site.East!=plan.East || site.North!=plan.North)
                            throw new InvalidOperationException($"Wrong stop {key} {plan.Site}");
                        if((seen&(1u<<plan.Site))==0) stops++;
                        seen|=1u<<plan.Site;
                        if(WorldClimate.DayAt(2,site.East/OceanWorld.Radius,site.North/OceanWorld.Radius,site.Height,t).Now<0) frozen++;
                        BinarySystem.Reset(t);
                        var w=new Watch{home=h,time=t,toEast=site.East,toNorth=LifeLand.Nearest(site.North,0)};
                        (w.east,w.north)=(w.toEast+1,w.toNorth+1);
                        (w.ground,w.aim)=(OceanWorld.IntactHeight(w.east,w.north),OceanWorld.IntactHeight(w.toEast,w.toNorth));
                        game.Local.ManualEntry((w.east+37)/OceanWorld.Radius,w.north/OceanWorld.Radius,w.ground+4,Vector3.zero);
                        game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                        Set("Sun",SolarSystem.Observe(game));
                        for(int f=0;f<45;f++)
                        {
                            Aim(w,60);
                            game.weather.Simulate(game,1f/30);
                            plants.Refresh(false);
                            yield return Frames(1);
                        }
                        plants.AdvanceForage(.1f);
                        for(byte j=0;j<h.seats;j++)
                        {
                            var p=new FaunaContact{Species=FaunaKinds.Lowmane,Herd=key,Seat=j,Scale=1};
                            if(!FaunaPopulation.Profile(ref p,t)) continue;
                            for(double u=t-plan.ActAge;u<t+plan.ActLeft;u+=5)
                            {
                                LifeScript.Stand(h,j,u,out p.East,out p.North,out float a,out var act);
                                if(act!=FaunaAct.Graze) continue;
                                p.North=LifeLand.Nearest(p.North,w.toNorth);
                                p.Direction=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                                while(plants.FindFood(in p,w.aim,Vector3.up,double.PositiveInfinity,0,out var root) && plants.Claim(in root,p.Id))
                                {
                                    float ate=plants.Crop(in root,p.Id,5,out int seeds);
                                    if(ate<=0) break;
                                    double g=DungPat.Eaten(p.Species,ate);
                                    grams+=g;
                                    daily+=plants.Replacement(in root,ate);
                                    pits+=seeds;
                                    cuts[root.kind]++;
                                }
                            }
                        }
                    }
                    Debug.Log($"LOOK RANGE {key} {start:F2}+{offset} stops {stops} clipped {plants.CroppedPlants} rounds {rounds} frozen {frozen} cuts {string.Join(",",cuts)} g {grams:F3} renewal {daily:F4} pits {pits}");
                }
            }
            RunChecks.LowmaneCalendar();
            game.enabled=true;
        }
    }
}
