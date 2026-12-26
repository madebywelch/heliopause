using System;

namespace Heliopause
{
    public static class DriveResponse
    {
        public const float StartSeconds=2.2f, StopSeconds=2.8f;

        // Controls are live from the first crank. The same rising pressure
        // scales the force, engine load and sound as the chambers fill.
        public static float Pressure(float spool) => spool*spool*(3-2*spool);

        public static float Step(float spool,bool running,float dt)
        {
            if(dt<=0 || !float.IsFinite(dt)) return spool;
            spool=Math.Clamp(spool,0f,1f);

            // Snap away accumulated frame-step rounding at the destination.
            const float tolerance=0.00001f;
            if(running)
            {
                spool+=dt/StartSeconds;
                return spool>=1f-tolerance ? 1f : spool;
            }
            spool-=dt/StopSeconds;
            return spool<=tolerance ? 0f : spool;
        }

        public static float AlongTrack(float requested,float alignment,float air,bool holding,float forward)
        {
            if(holding || !(requested<0f && forward>0f && alignment>0f) || air>=0.10f)
                return requested;
            if(air<=0f) return 0f;

            // Smoothly restore braking as atmospheric density rises.
            float t=air/0.10f;
            return requested*(t*t*(3f-2f*t));
        }
    }
}
