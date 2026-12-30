using System;
using UnityEngine;

namespace Heliopause
{
    // At most one front placed by the host. Everything else about the weather
    // follows from the planet's seed and the session's one clock. Each observer
    // samples its own location and altitude.
    [Serializable]
    public struct CrewWeather
    {
        public float Start;
        public WeatherPreset Preset;
        public int World;
        public double East, North;
        public Vector2 Direction;

        // A front cannot predate the shared session or start in the future.
        public bool Valid(double earliest,double latest)
        {
            if((uint)World>=OceanWorld.WorldCount || (uint)Preset>=WeatherDebug.CountFor(World)) return false;
            if(Preset==WeatherPreset.Live)
                return World==0 && Start==0 && East==0 && North==0 && Direction.sqrMagnitude==0;
            // A walking observer can stand across a pole or longitude seam
            // from the ship. Preserve that small unwrapped offset. A float
            // keeps a second or so after a year, hence the slack on Start.
            return Start>=earliest-2 && Start<=latest && Place.Valid(World,East,North,100000) &&
                Direction.sqrMagnitude is >=.995f and <=1.005f;
        }

        internal readonly bool Same(in CrewWeather other) => Preset==other.Preset && World==other.World &&
            Start==other.Start && East==other.East && North==other.North && Direction.Equals(other.Direction);
    }

    public sealed partial class CrewSession
    {
        // Weather is the session's world time plus one offset, fixed when the
        // host departed. A solo sky could already be hours old by then. A
        // pilot's orbital time warp only affects their own flight.
        double weatherLead;
        internal double WeatherTime => BinarySystem.Time+weatherLead;
        internal CrewWeather SharedWeather => IsHost && Me==null ? default : game.weather.DebugPanel.Capture();
    }

    public sealed partial class Expedition
    {
        // Late joiners must see the same generation, so growth and age count
        // from the same clock as the planets, alone or in a crew.
        internal double EcologyTime => BinarySystem.Time;
    }
}
