using System;

namespace Heliopause
{
    // Usable pack energy. Integrate in double precision so even the reading lamp
    // counts when the simulation is stepping at high frame rates.
    public sealed partial class PowerSupply
    {
        public const double CapacityKWh=2400;
        double energy=CapacityKWh;
        double trikeKWh, cableKWh, motorKWh;
        float motorKW;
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

        // Reserve the last one percent for essential circuits. A compressor
        // may finish part of a fill, but can never black out the life support.
        internal double ServiceBudget => Math.Max(0,energy-CapacityKWh*.01);
        internal double SupplyTrike(double requested,double unitKWh)
        {
            if(!(requested>0 && unitKWh>0 && double.IsFinite(requested*unitKWh))) return 0;
            double amount=Math.Min(requested,ServiceBudget/unitKWh);
            double cost=unitKWh*amount;
            energy-=cost;
            trikeKWh+=cost;
            return amount;
        }

        // The ground cable has a meter of its own. What it takes is debited here
        // and shows in the bus load of the next tick, like the trike's service.
        internal double Give(double kWh)
        {
            if(!(kWh>0 && double.IsFinite(kWh))) return 0;
            double amount=Math.Min(kWh,ServiceBudget);
            energy-=amount;
            cableKWh+=amount;
            return amount;
        }

        // A motor books a whole stroke at once. Spread its meter reading over
        // that stroke so a short display frame cannot turn 31 kW into 90.
        internal void Motor(float kw,double seconds)
        {
            double kWh=kw*seconds/3600;
            if(!(kw>0 && kWh>0 && kWh<=ServiceBudget)) throw new InvalidOperationException("Motor stroke exceeds available service power");
            motorKW=kw;
            energy-=kWh;
            motorKWh+=kWh;
        }

        internal double Room => CapacityKWh-energy;
        internal double Take(double kWh)
        {
            if(!(kWh>0 && double.IsFinite(kWh))) return 0;
            double amount=Math.Min(kWh,Room);
            energy+=amount;
            return amount;
        }

        public void Tick(double seconds,float services,bool running,float throttle,float maneuver)
        {
            if(seconds<=0 || !double.IsFinite(seconds) || !float.IsFinite(services)
                || !float.IsFinite(throttle) || !float.IsFinite(maneuver)) return;
            float t=Math.Clamp(throttle,0,1);
            float engine=running ? 22+4778*t*t+235*Math.Clamp(maneuver,0,1) : 0;
            // Include the metered service load in the bus and reactor demand.
            // Its energy was debited when both bottles actually filled.
            float load=Math.Max(0,services)+engine;
            double motor=Math.Min(motorKWh*3600/seconds,motorKW);
            motorKWh=Math.Max(0,motorKWh-motor*seconds/3600);
            Draw=load+(float)motor+(float)Math.Min(Vehicle.MaxServiceKW,trikeKWh*3600/seconds)+
                (float)Math.Min(HomePower.CableKW,cableKWh*3600/seconds);
            trikeKWh=cableKWh=0;
            double boost=Reactor?.Advance(seconds,Draw)??0;
            if(boost>0) Integrate(boost,Math.Min(Draw,Reactor.BoostKW),load);
            if(seconds>boost) Integrate(seconds-boost,Reactor?.Enabled==true?Reactor.RatedKW:0,load);
            if(!Live) Draw=0;
            if(Reactor!=null)
                Reactor.OutputKW=energy>=CapacityKWh || Draw>Reactor.RatedKW
                    ? Math.Min(Draw,Reactor.LimitKW) : Reactor.Enabled?Reactor.RatedKW:0;
        }

        void Integrate(double seconds,float supply,float load) =>
            energy=Math.Clamp(energy+(supply-load)*seconds/3600,0,CapacityKWh);
    }
}
