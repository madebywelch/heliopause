using System;
using UnityEngine;

namespace Heliopause
{
    // The four seeded atmospheres need one shared time and, at most, one
    // host-placed front. Each observer samples its own location and altitude.
    [Serializable]
    public struct CrewWeather
    {
        public float Seconds, Departure, Start;
        public WeatherPreset Preset;
        public int World;
        public double East, North;
        public Vector2 Direction;

        public bool Valid()
        {
            if(!(Seconds is >=0 and <=1e10f) || !(Departure>=0 && Departure<=Seconds) ||
                (uint)World>=OceanWorld.WorldCount || (uint)Preset>=WeatherDebug.CountFor(World)) return false;
            if(Preset==WeatherPreset.Live)
                return World==0 && Start==0 && East==0 && North==0 && Direction.sqrMagnitude==0;
            // A walking observer can stand across a pole or longitude seam
            // from the ship. Preserve that small unwrapped offset.
            return Start>=Departure && Start<=Seconds && Math.Abs(East)<=OceanWorld.Radius*Math.PI*.5+100000 &&
                Math.Abs(North)<=OceanWorld.Radius*Math.PI+100000 &&
                Direction.sqrMagnitude is >=.995f and <=1.005f;
        }

        // Smooth normal packet jitter without rewinding a lightning strike or
        // resetting foliage drift. A long suspension needs a fresh sample.
        public static void Advance(Squall air,double target,float dt,float altitude,Vector3 origin)
        {
            double error=target-air.Seconds-dt;
            if(Math.Abs(error)>.75)
                air.Seek((float)target,altitude,origin);
            else
                air.Tick(dt+Mathf.Clamp((float)error,-dt*.1f,dt*.1f),altitude,origin);
        }
    }

    public sealed partial class CrewSession
    {
        // Clock ownership stays with the host even as a passenger or after
        // losing its vessel. A pilot's orbital time warp only affects flight.
        double weatherOffset;
        float departure;
        internal double WeatherTime => Time.unscaledTimeAsDouble+weatherOffset;
        internal CrewWeather SharedWeather => game.weather.DebugPanel.Capture((float)WeatherTime,departure);

        // Starting in fair weather can skip hours of clouds. Count age from
        // the host's departure so late joiners see the same generation.
        internal double EcologyTime => Math.Max(0,(double)game.weather.Airflow.Seconds-departure);

        void FollowWeather(in CrewWeather weather)
        {
            departure=weather.Departure;
            weatherOffset=weather.Seconds-Time.unscaledTimeAsDouble;
            game.weather.DebugPanel.Follow(weather);
        }
    }

    public sealed partial class Expedition
    {
        internal double EcologyTime => Crew is { Active:true } ? Crew.EcologyTime : BinarySystem.Time;
    }
}
