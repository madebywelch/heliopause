using System;

namespace Heliopause
{
    public static class EngineFeedback
    {
        private static float Unit(float x) => Math.Max(0f, Math.Min(1f, x));

        private static float Smooth(float x)
        {
            float t = Unit(x);
            return t * t * (3f - 2f * t);
        }

        public static float Smoke(bool cooling, float heat) =>
            !cooling || float.IsNaN(heat) ? 0f : Smooth(heat);

        public static float TrikeRev(float speed,float throttle)
        {
            if(!float.IsFinite(speed) || !float.IsFinite(throttle)) return 0;
            return .78f*Unit(Math.Abs(speed)/11f)+.22f*Unit(Math.Abs(throttle));
        }

        // The exhaust couples through the atmosphere. A much quieter bass
        // component reaches the crew through the hull, even in a vented room.
        public static float Drive(float metres, float density, float pressure, float path,
            bool outside, out float cutoffHz)
        {
            cutoffHz = 450f;
            if (!float.IsFinite(metres) || metres < 0 || !float.IsFinite(density) ||
                !float.IsFinite(pressure) || !float.IsFinite(path)) return 0f;

            float air = (float)Math.Sqrt(Unit(density));
            float range = metres / (outside ? 22f : 10f);
            float falloff = 1f / (float)Math.Sqrt(1f + range * range);
            if (outside)
            {
                cutoffHz += 18050f * air;
                return falloff * air;
            }

            float cabin = (float)Math.Sqrt(Unit(pressure));
            path = Unit(path);
            float exhaust = air * cabin * path;
            float mounts = (0.08f + 0.14f * cabin) * (0.5f + 0.5f * path);
            cutoffHz += 12050f * exhaust * path;
            return falloff * (mounts + 0.78f * exhaust);
        }

        public static float Fizzle(float smoke, float metres, bool inside, float air)
        {
            if (!inside || float.IsNaN(smoke) || float.IsNaN(metres) || float.IsNaN(air))
                return 0f;
            return 0.38f * Unit(smoke) * Unit(air) * (1f - Smooth((metres - 1.25f) / 3.75f));
        }

        public static float Compressor(float atmospheres) =>
            float.IsNaN(atmospheres) ? 0f : 0.045f + 0.108f * (float)Math.Sqrt(Unit(atmospheres));

        public static float Rain(float rain, float exposure) =>
            float.IsNaN(rain) || float.IsNaN(exposure) ? 0f :
            0.18f * (float)Math.Sqrt(Unit(rain)) * (1f - Smooth(exposure));
    }
}
