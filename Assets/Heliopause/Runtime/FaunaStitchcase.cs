using System;

namespace Heliopause
{
    // One cohort per connected Pipereed bed per local orbit. Keep the
    // clump census fixed for that orbit so a late guest reconstructs every bite.
    internal readonly struct StitchcaseBed
    {
        internal readonly int Count;
        readonly double latitude,longitude;

        // Both stations must pass Pipereed.Site over the whole orbit. Require
        // the upstream station on this same wet path, never a nearby pool.
        // Salt fractions are design limits, below the .75 larval analogue
        // (Limnephilus affinis, hp-1m22n). No such tolerance assumed for eggs.
        internal static bool Supports(bool eggSite,bool larvalSite,bool upstream,
            double eggSalt,double larvalSalt) =>
            PipereedPair.Arrived && eggSite && larvalSite && upstream &&
            eggSalt>=0 && eggSalt<=.01 && larvalSalt>=eggSalt && larvalSalt<=.25;

        internal StitchcaseBed(int eligibleClumps,double east,double north)
        {
            double radius=OceanWorld.RadiusOf(0);
            latitude=east/radius;
            longitude=north/radius;
            Count=(int)Math.Min(3000,Pipereed.LitterMg(eligibleClumps,0)/Ration);
        }

        // Vesper does not spin. One local solar day is one orbit. Set phase
        // zero at midnight so dusk always falls at .75 even as the orbit
        // drifts relative to the mean ReliefOutlet year. Read once per bed.
        internal double Phase(double epoch)
        {
            var day=WorldClimate.DayAt(0,latitude,longitude,0,epoch);
            double phase=.75-day.Sunset/day.Length;
            return phase<0 ? phase+1 : phase;
        }

        // A 100 mg ration includes the cost of salt balance, pupation and
        // the adult's brief climb. Feeding ends before the breeding window.
        const int Ration=100;
        const double Climb=60;
        internal (int larvae,int empty,long eatenMg) At(double epoch)
        {
            if(Count==0 || !PipereedPair.Arrived || !double.IsFinite(epoch)) return default;
            double phase=Phase(epoch);
            // Last year's split cases weather away at hatch.
            if(phase<.125) return (0,Count,0);
            long eaten=(long)(Count*Ration*Math.Min(1,(phase-.125)/.625));
            int split=(int)(Count*Math.Clamp((phase-.75)*ReliefOutlet.Year/Climb,0,1));
            return (Count-split,split,eaten);
        }
    }
}
