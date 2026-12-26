using System;
namespace Heliopause
{
    public readonly struct ThermalZone
    {
        public readonly float Temperature, Frost, Heat;

        public ThermalZone(int world,float latitude,float field,float elevation)
        {
            float baseTemperature = world switch
            {
                0 => 0.59f,
                1 => 0.72f,
                2 => 0.64f,
                3 => 0.47f,
                _ => 0.59f
            };

            Temperature = Clamp01(baseTemperature + 0.88f * (field - 0.5f)
                - 0.62f * Math.Abs(latitude)
                - 0.002f * Math.Max(0f, elevation));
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
