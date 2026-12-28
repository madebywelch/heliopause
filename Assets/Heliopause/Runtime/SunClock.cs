using System;
using UnityEngine;

namespace Heliopause
{
    // When the sun comes and goes at one place, known ahead. Life cannot wait for a
    // deadly hour, it has to be gone before. Everything follows from the place and
    // the shared time, so nothing is simulated far away, nothing is stored, and
    // every player sees the same animal go to bed at the same second. The struct
    // holds three numbers and may be copied into a job.
    //
    // For what wakes in the dark, ask Night() and read sunset for sunrise.
    // For degrees instead of light, use WorldClimate.DayAt.
    internal readonly struct SunClock
    {
        // A sunrise in seconds of BinarySystem.Time, how long it is light after
        // it, and how long until the next one.
        internal readonly double Rise, Light, Length;
        readonly double asked;

        SunClock(double rise,double light,double length,double asked) => (Rise,Light,Length,this.asked)=(rise,light,length,asked);

        // Ground is metres above the sea.
        internal static SunClock At(int world,double latitude,double longitude,float ground,double now)
        {
            var day=WorldClimate.DayAt(world,latitude,longitude,ground,now);
            double light=day.Sunset-day.Sunrise;
            if(light<0) light+=day.Length;
            return new SunClock(now+day.Sunrise,light,day.Length,now);
        }
        internal static SunClock At(double east,double north,float ground,double now) =>
            At(OceanWorld.World,east/OceanWorld.Radius,north/OceanWorld.Radius,ground,now);

        // The forecast gets better as the hour comes near, by minutes, so ask again
        // now and then. No jump that anybody could see.
        internal bool Stale(double now) => !(Length>0) || Math.Abs(now-asked)>600;

        internal SunClock Night() => new(Rise+Light,Length-Light,Length,asked);

        // Seconds since the last sunrise, at any time before or after now.
        internal double Morning(double t) => t-Rise-Length*Math.Floor((t-Rise)/Length);
        internal bool Up(double t) => Morning(t)<Light;
        internal double UntilRise(double t) => Length-Morning(t);
        internal double UntilSet(double t) { double m=Morning(t); return (m<Light?Light:Light+Length)-m; }

        // Is it out, if it comes so many seconds after sunrise and is home again so
        // many before sunset? Negative numbers reach into the dark.
        internal bool Out(double t,double after,double before)
        {
            double m=Morning(t), from=after, to=Light-before;
            if(from<0 && m>Length+from) return true;
            return m>=from && m<to || to>Length && m<to-Length;
        }

        // The same as a smooth share that is away, for a body that needs so many
        // seconds to go down before that moment and to come up after it.
        internal float Away(double t,double after,double before,float down,float up)
        {
            double m=Morning(t), to=Light-before;
            if(after<0 && m>Length+after) m-=Length;
            if(to>Length && m<to-Length) m+=Length;
            if(m<after || m>=to || to-after<down+up) return 1;
            return Math.Max(1-Ease((m-after)/up),Ease((m-(to-down))/down));
        }

        internal static float Ease(double x)
        {
            float t=(float)Math.Min(1,Math.Max(0,x));
            return t*t*(3-2*t);
        }
        // Where Ease has this value.
        internal static float Unease(float y) => .5f-Mathf.Sin(Mathf.Asin(1-2*Mathf.Clamp01(y))/3);
    }
}
