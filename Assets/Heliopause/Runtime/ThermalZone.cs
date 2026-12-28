using System;
namespace Heliopause
{
    public readonly struct ThermalZone
    {
        // The index of WorldClimate from 0 to 1, and the same in degrees without an end.
        public readonly float Temperature, Frost, Heat, Celsius;

        public ThermalZone(int world,float latitude,float field,float elevation)
            : this(WorldClimate.Base(world),latitude,field,elevation) { }

        // Match ThermalBands in Geology.hlsl.
        internal ThermalZone(float mean,float latitude,float field,float elevation)
        {
            // Under a mean below the index there is ice everywhere, and no sea or bare
            // ground beside it to warm the land. So a frozen moon stays frozen.
            float index = mean + Clamp01(1f + 4f * mean) * 0.88f * (field - 0.5f)
                - 0.62f * Math.Abs(latitude)
                - 0.002f * Math.Max(0f, elevation);
            Celsius = WorldClimate.Coldest + (WorldClimate.Warmest - WorldClimate.Coldest) * index;
            Temperature = Clamp01(index);
            Frost = 1f - SmoothStep(0.18f, 0.38f, Temperature);
            Heat = SmoothStep(0.70f, 0.88f, Temperature);
        }

        private static float Clamp01(float value)
        {
            return Math.Min(1f, Math.Max(0f, value));
        }

        private static float SmoothStep(float lower, float upper, float value)
        {
            float t = Clamp01((value - lower) / (upper - lower));
            return t * t * (3f - 2f * t);
        }
    }
}
