using System;

namespace Heliopause
{
    public readonly struct BiomeBlend
    {
        public readonly float Heath, Meadow, Woodland, Marsh;

        private static float S(float a, float b, float x)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - a) / (b - a)));
            return t * t * (3f - 2f * t);
        }

        public BiomeBlend(float moisture, float shelter, float elevation)
        {
            Marsh = S(.60f, .82f, moisture) * (1f - S(2f, 12f, elevation));
            Heath = (1f - Marsh) * Math.Max(1f - S(.20f, .43f, moisture), S(42f, 81f, elevation));
            float remaining = Math.Max(0f, 1f - Marsh - Heath);
            Woodland = remaining * S(.38f, .62f, shelter) * S(.36f, .57f, moisture);
            Meadow = Math.Max(0f, remaining - Woodland);
        }

        public float TreeDensity => Heath * .04f + Meadow * .12f + Woodland + Marsh * .07f;
        public float Understory => Heath * .35f + Meadow * .78f + Woodland + Marsh * .62f;
    }
}
