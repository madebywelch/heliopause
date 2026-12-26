using System;

namespace Heliopause
{
    // Usable pack energy. Integrate in double precision so even the reading lamp
    // counts when the simulation is stepping at high frame rates.
    public sealed partial class PowerSupply
    {
        public const double CapacityKWh=2400;
        double energy=CapacityKWh;
        public Reactor Reactor { get; }
        public float Percent => (float)(energy*100/CapacityKWh);
        public float Draw { get; private set; }
        public float NetKW => Draw-(Reactor?.OutputKW??0);
        public bool Live => energy>0;

        public PowerSupply(Reactor reactor=null) => Reactor=reactor;

        // Estimate endurance at current demand, including the upcoming return
        // to rated generation. Excess power cannot charge past pack capacity.
        public double HoursLeft
        {
            get
            {
                if(!Live) return 0;
                float sustained=Draw-(Reactor?.Enabled==true?Reactor.RatedKW:0);
                if(sustained<=0) return double.PositiveInfinity;
                if(Reactor?.Overdrive!=true) return energy/sustained;
                double hours=Reactor.BoostTimeAt(Draw)/3600d;
                double remaining=energy-Math.Max(0,Draw-Reactor.BoostKW)*hours;
                if(remaining<=0) return energy/(Draw-Reactor.BoostKW);
                return hours+Math.Min(CapacityKWh,remaining)/sustained;
            }
        }

        public void Tick(double seconds,float services,bool running,float throttle,float maneuver)
        {
            if(seconds<=0 || !double.IsFinite(seconds) || !float.IsFinite(services)
                || !float.IsFinite(throttle) || !float.IsFinite(maneuver)) return;
            float t=Math.Clamp(throttle,0,1);
            float engine=running ? 22+4778*t*t+235*Math.Clamp(maneuver,0,1) : 0;
            Draw=Math.Max(0,services)+engine;
            double boost=Reactor?.Advance(seconds,Draw)??0;
            if(boost>0) Integrate(boost,Math.Min(Draw,Reactor.BoostKW));
            if(seconds>boost) Integrate(seconds-boost,Reactor?.Enabled==true?Reactor.RatedKW:0);
            if(!Live) Draw=0;
            if(Reactor!=null)
                Reactor.OutputKW=energy>=CapacityKWh || Draw>Reactor.RatedKW
                    ? Math.Min(Draw,Reactor.LimitKW) : Reactor.Enabled?Reactor.RatedKW:0;
        }

        void Integrate(double seconds,float supply) =>
            energy=Math.Clamp(energy+(supply-Draw)*seconds/3600,0,CapacityKWh);
    }
}
