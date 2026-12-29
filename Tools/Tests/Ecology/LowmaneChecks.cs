using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class RunChecks
    {
        // A lichen bank and a warmer meadow on the shipping Lumen seed.
        internal const uint RimFamily=463751136;

        internal static void LowmaneCalendar()
        {
            const uint key=RimFamily;
            const int kind=FaunaKinds.Lowmane;
            LifeAtlas.Survey(LifeAtlas.DemeOf(key));
            var h=LifeAtlas.Home(key);
            if(h==null || h.species!=kind || h.seats!=10 || !LifeNiche.Embodied(kind))
                throw new InvalidOperationException("No family at the lichen bank.");
            var bed=h.summer.At(HerdHome.Bed);
            double lat=bed.East/OceanWorld.Radius,lon=bed.North/OceanWorld.Radius;
            int living=0;
            for(byte j=0;j<h.seats;j++)
            {
                var p=new FaunaContact{Herd=h.key,Seat=j,Species=kind};
                if(!FaunaPopulation.Profile(ref p,0)) continue;
                LifeScript.Stand(h,j,0,out _,out _,out _,out _);
                if(p.Mother==0 || p.AgeYears>11 || p.Name!="LOWMANE") throw new InvalidOperationException($"Bad profile {j} {p.Name} {p.Mother} {p.AgeYears}");
                living++;
            }
            if(living!=10) throw new InvalidOperationException("Ten seats expected.");
            var saved=LifeLedger.Save();
            try
            {
                var victim=new FaunaContact{Herd=key,Species=kind,Seat=3};
                if(!FaunaPopulation.Profile(ref victim,21)) throw new InvalidOperationException("No victim.");
                var death=LifeLedger.Compose(key,kind,3,victim.Generation,21,LifeCause.People);
                LifeLedger.Add(death);
                if(!LifeLedger.Load(LifeLedger.Save()) || FaunaPopulation.Profile(ref victim,22))
                    throw new InvalidOperationException("Saved death lost.");
                death.world=0;
                death.seed=OceanWorld.Seed(0);
                if(LifeLedger.Valid(in death)) throw new InvalidOperationException("Lowmane crossed worlds.");
            }
            finally { LifeLedger.Load(saved); }
            int feed=0,black=0,rime=0,walk=0;
            for(double t=0;t<SolarSystem.DayOf(2);t+=463)
            {
                LifeScript.Where(h,t,out var plan);
                var sky=WorldClimate.DayAt(2,lat,lon,bed.Height,t);
                if(plan.Moving)
                {
                    if(plan.Speed>.901f) throw new InvalidOperationException("Walking too fast.");
                    walk++;
                    continue;
                }
                bool moon=Unity.Mathematics.math.dot(Orbit.Radial(lat,lon),BinarySystem.Separation(2,3,t))>OceanWorld.Radius;
                if(sky.Sunlit && plan.Act==FaunaAct.Graze) feed++;
                if(!sky.Sunlit && moon && plan.Act==FaunaAct.Graze) rime++;
                if(!sky.Sunlit && !moon && plan.Act==FaunaAct.Lie) black++;
            }
            Debug.Log($"LOOK Lowmane day {feed} grazing {walk} travelling night {rime} feeding {black} resting");
            if(feed==0 || black==0 || rime==0 || walk==0) throw new InvalidOperationException("No moon/black hour alternation");
            for(int y=65;y<73;y++)
            {
                double t=LifeClock.At(key,LowmaneYear.Birth(key,y));
                var sky=WorldClimate.DayAt(2,lat,lon,bed.Height,t);
                int calves=0;
                for(byte j=0;j<h.seats;j++)
                {
                    var p=new FaunaContact{Herd=h.key,Seat=j,Species=kind};
                    if(FaunaPopulation.Profile(ref p,t+1) && p.Born>t-1 && p.Born<=t+1 && p.Age==FaunaAge.Juvenile) calves++;
                }
                if(calves!=1 || !sky.Sunlit || sky.Length-sky.Sunrise>4*3600) throw new InvalidOperationException($"Births {calves} in daylight {sky.Sunlit}");
            }
            const uint warm=3668717792;
            LifeAtlas.Survey(LifeAtlas.DemeOf(warm));
            if(!LifeScript.Where(LifeAtlas.Home(warm),666300,out var cool) ||
                cool.Station!=LifeStation.Lookout || cool.Act!=FaunaAct.Stand)
                throw new InvalidOperationException("No windward retreat above 5 C.");
            // Find a round that warms while they graze. Nobody may jump, and one
            // who asks for the first time then gets the same answer.
            var home=LifeAtlas.Home(warm);
            double came=0;
            for(double t=0;t<12*SolarSystem.DayOf(2) && came==0;t+=60)
                if(LifeScript.Where(home,t,out var p) && !p.Moving && p.Station==LifeStation.Feed && p.Act==FaunaAct.Stand && p.ActAge>120 && p.ActLeft>120 &&
                    LifeScript.Where(home,t-60,out var before) && before.Act==FaunaAct.Graze) came=t;
            if(came==0) throw new InvalidOperationException("No family warms while it grazes.");
            LifeScript.Where(home,came-60,out var fed);
            if(fed.Act!=FaunaAct.Graze) throw new InvalidOperationException($"{fed.Act} before the heat.");
            var spots=new (double e,double n,FaunaAct act)[home.seats];
            for(int k=0;k<=160;k++)
            for(int j=0;j<home.seats;j++)
            {
                LifeScript.Stand(home,j,came-60+k,out double e,out double n,out _,out var act);
                if(k>0 && Math.Abs(e-spots[j].e)+Math.Abs(n-spots[j].n)>2) throw new InvalidOperationException($"Seat {j} jumped in the heat.");
                spots[j]=(e,n,act);
            }
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf(warm));
            home=LifeAtlas.Home(warm);
            int cooling=0;
            for(int j=0;j<home.seats;j++)
            {
                LifeScript.Stand(home,j,came+100,out double e,out double n,out _,out var act);
                if((e,n,act)!=spots[j]) throw new InvalidOperationException($"Seat {j} differs for a late arrival.");
                if(act==FaunaAct.Stand) cooling++;
            }
            if(cooling<8) throw new InvalidOperationException($"Only {cooling} cool.");
            Debug.Log("LOOK Lowmane ten family members, eight single morning births and a windward refuge.");
        }

        // Ground that FloraField gives to Thawfold, before any plant is grown.
        static bool Runner(double e,double n)
        {
            if(!OceanWorld.TryGround(e,n,out float y) || !FloraField.Channel(e,n,y,out bool north)) return false;
            double dx=north?.55:0,dz=north?0:.55;
            if(!OceanWorld.TryGround(e-dx,n-dz,out float left) || !OceanWorld.TryGround(e+dx,n+dz,out float right) || y>=Mathf.Min(left,right)) return false;
            var h=Habitat.Sample(e,n,y,Vector3.up);
            if(h.Moisture<.61f || !h.Suitable(3)) return false;
            var day=WorldClimate.DayAt(2,e/OceanWorld.Radius,n/OceanWorld.Radius,y,0);
            return FloraField.ThawfoldBed(h.Moisture,day.High,day.Low);
        }

        // Which wild families feed beside Thawfold, and when are its fans open by
        // day? HELIOPAUSE_CHANNEL=minutes turns the search on, HELIOPAUSE_SHARD
        // picks other squares. The look view lowmane-channel films one of them.
        [EcologyCheck]
        static IEnumerator ThawfoldFamily(Expedition game)
        {
            if(!double.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_CHANNEL"),NumberStyles.Float,CultureInfo.InvariantCulture,out double minutes)) yield break;
            int.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_SHARD"),out int shard);
            OceanWorld.World=2;
            LifeAtlas.Forget();
            game.enabled=false;
            var random=new System.Random(8100+shard);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var row=LifeNiche.Of(FaunaKinds.Lowmane);
            double chance=row.Crowd*LifeAtlas.Breadth*LifeAtlas.Breadth/(1e6*row.Seats*.86);
            int squares=0,families=0,beside=0;
            var found=new List<(int points,string text)>();
            while(watch.Elapsed.TotalMinutes<minutes)
            {
                uint deme=Somewhere(random);
                squares++;
                // The survey rolls these dice first, so most squares cost nothing.
                if(LifeHash.Unit(deme,901)>=chance) continue;
                var (west,south)=LifeAtlas.Corner(deme);
                LifeLand.Sample(west+LifeAtlas.Breadth/2,south+LifeAtlas.Breadth/2,out var middle);
                if(middle.Mean is < -9 or >2) continue;
                LifeAtlas.Survey(deme);
                foreach(var h in LifeAtlas.Herds(deme))
                {
                    if(h.species!=FaunaKinds.Lowmane) continue;
                    if(++families%10==0) yield return null;
                    foreach(int slot in new[]{HerdHome.FeedA,HerdHome.FeedB})
                    {
                        if(!h.summer.Has(slot)) continue;
                        var site=h.summer.At(slot);
                        int points=0;
                        double near=double.MaxValue,east=0,north=0;
                        for(double x=-18;x<=18;x+=.75) for(double z=-18;z<=18;z+=.75)
                        {
                            double off=Math.Sqrt(x*x+z*z);
                            if(off>18 || !Runner(site.East+x,site.North+z)) continue;
                            points++;
                            if(off<near) (near,east,north)=(off,site.East+x,site.North+z);
                        }
                        if(points==0) continue;
                        beside++;
                        OceanWorld.TryGround(east,north,out float y);
                        var hours=new List<string>();
                        double last=-1e9;
                        for(double t=0;t<4*SolarSystem.DayOf(2) && hours.Count<4;t+=120)
                        {
                            if(t<last+7200 || !LifeScript.Where(h,t,out var p) || p.Moving || p.Act!=FaunaAct.Graze || p.Site!=site.Index || p.ActAge<60 || p.ActLeft<600) continue;
                            float air=WorldClimate.Celsius(2,east/OceanWorld.Radius,north/OceanWorld.Radius,y,y,t);
                            var sun=SolarSystem.Surface(2,east/OceanWorld.Radius,north/OceanWorld.Radius,y,t);
                            if(air<2.2f || sun.Direction.y<.25f || sun.Visibility<.95f) continue;
                            hours.Add(FormattableString.Invariant($"{t:F0} ({air:F1} C, sun {sun.Direction.y:F2})"));
                            last=t;
                        }
                        found.Add((hours.Count>0?points:0,FormattableString.Invariant($"family {h.key} site {slot} at {site.East:F2},{site.North:F2}: {points} runner points, nearest {near:F1} m off at {east:F2},{north:F2}, open by day at {string.Join(" ",hours)}")));
                    }
                }
            }
            foreach(var f in found.OrderByDescending(f=>f.points).Take(12)) Debug.Log("CHANNEL "+f.text);
            Debug.Log($"CHANNEL shard {shard}: {squares} squares, {families} families, {beside} feeding grounds beside Thawfold, {found.Count(f=>f.points>0)} with open fans by day");
            Check(true,"channel survey finished");
        }
    }
}
