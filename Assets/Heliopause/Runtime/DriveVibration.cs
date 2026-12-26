using System;

namespace Heliopause
{
    public static class DriveVibration
    {
        public static float Strength(float speed, float heat, float spool)
        {
            if (!IsFinite(speed) || !IsFinite(heat) || !IsFinite(spool))
                return 0f;

            float absoluteSpeed = Math.Abs(speed);
            float normalizedHeat = Clamp01(heat);
            float normalizedSpool = Clamp01(spool);
            float speedRatio = absoluteSpeed / (absoluteSpeed + 360f);
            float gain = normalizedSpool * (0.06f + 0.52f * speedRatio
                + 0.42f * normalizedHeat * normalizedHeat);

            return Clamp01(gain);
        }

        public static float Attenuation(float metres, bool inside)
        {
            if (!inside || !IsFinite(metres) || metres >= 5f)
                return 0f;

            if (metres <= 2f)
                return 1f;

            float t = (metres - 2f) / 3f;
            return Clamp01(1f - t * t * (3f - 2f * t));
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        private static float Clamp01(float value) =>
            value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
