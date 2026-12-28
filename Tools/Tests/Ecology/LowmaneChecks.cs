using System;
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
            Debug.Log("LOOK Lowmane ten family members, eight single morning births and a windward refuge.");
        }
    }
}
