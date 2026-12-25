using System;

namespace Heliopause
{
    // Usable pack energy. Integrate in double precision so even the reading lamp
    // counts when the simulation is stepping at high frame rates.
    public sealed partial class PowerSupply
    {
        public const double CapacityKWh=2400;
        double energy=CapacityKWh;
        public float Percent => (float)(energy*100/CapacityKWh);
        public float Draw { get; private set; }
        public bool Live => energy>0;
        public double HoursLeft => !Live ? 0 : Draw>0 ? energy/Draw : double.PositiveInfinity;

        public void Tick(double seconds,float services,bool running,float throttle,float maneuver)
        {
            if(!Live || seconds<=0 || !double.IsFinite(seconds) || !float.IsFinite(services)
                || !float.IsFinite(throttle) || !float.IsFinite(maneuver)) return;
            float t=Math.Clamp(throttle,0,1);
            float engine=running ? 22+4778*t*t+235*Math.Clamp(maneuver,0,1) : 0;
            Draw=Math.Max(0,services)+engine;
            energy=Math.Max(0,energy-Draw*seconds/3600);
            if(!Live) Draw=0;
        }
    }
}
