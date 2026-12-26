using System;

namespace Heliopause
{
    // Surrender needs uninterrupted input. The scanner can bridge a momentary
    // obstruction, but loses its fix twice as fast as it acquires.
    public struct CustomsSweep
    {
        public enum Outcome { Pending, Surrendered, Seized }
        public const float Range=280, ScanSeconds=9, HoldSeconds=1.5f;
        double exposure,hold;
        bool resolved;

        public float Scan => (float)(exposure/ScanSeconds);
        public float Held => (float)(hold/HoldSeconds);
        public bool Scanning {get;private set;}

        public Outcome Step(float dt,float range,bool lineOfSight,bool surrender)
        {
            if(resolved || !(dt>0) || !float.IsFinite(dt)) return Outcome.Pending;
            Scanning=lineOfSight && range>=0 && range<=Range;
            if(!Scanning)
            {
                exposure=Math.Max(0,exposure-2*dt);
                hold=0;
                return Outcome.Pending;
            }
            if(!surrender) hold=0;
            // Whichever deadline actually came first wins, even on a slow frame.
            double remaining=ScanSeconds-exposure, response=HoldSeconds-hold;
            bool complied=surrender && response<=remaining;
            if(dt+1e-6>=(complied?response:remaining))
            {
                resolved=true;
                Scanning=false;
                return complied?Outcome.Surrendered:Outcome.Seized;
            }
            exposure+=dt;
            if(surrender) hold+=dt;
            return Outcome.Pending;
        }
    }
}
