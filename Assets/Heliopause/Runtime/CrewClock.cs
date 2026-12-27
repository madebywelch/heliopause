using System;

namespace Heliopause
{
    // One time for the world. The host's BinarySystem.Time drives planets,
    // weather, animals, growth and sea for everyone. A guest asks for it once
    // a second and lets the shared CrewClock turn the answers into a smooth
    // rate. There is no other filter, and personal orbit time never moves it.
    internal sealed class CrewProbe
    {
        // Of the last few answers trust the one that travelled fastest. Queues
        // only ever add delay, and they rarely add it equally each way.
        const int Window=8, Opening=6;
        readonly double[] trips=new double[Window],leads=new double[Window];
        int count;
        double due=double.NegativeInfinity;

        // Smallest recent round trip in seconds, or zero before any answer.
        internal double Trip { get; private set; }

        internal bool Due(double now)
        {
            if(now<due) return false;
            // The first few come quickly, so a new arrival settles at once.
            due=now+(count<Opening?.15:1);
            return true;
        }

        // sent and arrived are this machine's socket times. epoch is the host's
        // world time when the question reached its socket, and hold is how long
        // the host kept it. local converts a socket time to the frame clock.
        internal bool Answer(double sent,double arrived,double epoch,double hold,double local,
            BinarySystem.CrewClock clock,double now)
        {
            double trip=arrived-sent-hold;
            if(!(epoch is >=0 and <=1e10) || !(hold is >=0 and <=60) || !(trip is >=0 and <=60)) return false;
            int slot=count++%Window;
            trips[slot]=trip;
            leads[slot]=epoch+hold+trip*.5-(arrived+local);
            int best=0;
            for(int i=1;i<Math.Min(count,Window);i++) if(trips[i]<trips[best]) best=i;
            Trip=trips[best];
            return clock.Observe(Math.Max(0,leads[best]+now),now);
        }
    }
}
