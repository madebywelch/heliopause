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

        public static float Fizzle(float smoke, float metres, bool inside, float air)
        {
            if (!inside || float.IsNaN(smoke) || float.IsNaN(metres) || float.IsNaN(air))
                return 0f;
            return 0.38f * Unit(smoke) * Unit(air) * (1f - Smooth((metres - 1.25f) / 3.75f));
        }

        public static float Compressor(float atmospheres) =>
            float.IsNaN(atmospheres) ? 0f : 0.05f + 0.12f * (float)Math.Sqrt(Unit(atmospheres));

        public static float Rain(float rain, float exposure) =>
            float.IsNaN(rain) || float.IsNaN(exposure) ? 0f :
            0.18f * (float)Math.Sqrt(Unit(rain)) * (1f - Smooth(exposure));
    }
}
