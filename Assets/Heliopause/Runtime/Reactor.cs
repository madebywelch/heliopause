using System;

namespace Heliopause
{
    // The thermal limit belongs to the ship. Stopping overdrive or shutting
    // the reactor down cannot erase the heat already accumulated.
    public sealed partial class Reactor
    {
        public const float RatedKW=650, BoostKW=4200;
        public const float BoostDuration=40, CooldownDuration=60;
        double heat;

        public bool Enabled { get; private set; }=true;
        public bool Overdrive { get; private set; }
        public bool Cooling { get; private set; }
        public float Heat => (float)heat;
        public float BoostSeconds => Cooling?0:(float)((1-heat)*BoostDuration);
        public float CooldownSeconds => Cooling?(float)(heat*CooldownDuration):0;
        public float OutputKW { get; internal set; }
        internal float LimitKW => !Enabled?0:Overdrive?BoostKW:RatedKW;

        public void TogglePower()
        {
            Enabled=!Enabled;
            Overdrive=false;
            OutputKW=0;
        }

        public bool ToggleBoost()
        {
            if(!Enabled || Cooling) return false;
            Overdrive=!Overdrive;
            OutputKW=Math.Min(OutputKW,LimitKW);
            return true;
        }

        // A simulation step can straddle the cutout during fast orbital time.
        // Return the exact part that ran at the higher limit.
        internal double Advance(double seconds)
        {
            double boost=0;
            if(Overdrive)
            {
                boost=Math.Min(seconds,(1-heat)*BoostDuration);
                heat+=boost/BoostDuration;
                if(heat>=1-1e-10)
                {
                    heat=1;
                    Overdrive=false;
                    Cooling=true;
                }
            }
            heat-=(seconds-boost)/CooldownDuration;
            if(heat<=1e-10)
            {
                heat=0;
                Cooling=false;
            }
            return boost;
        }
    }
}
