namespace Heliopause
{
    public static class PlantStature
    {
        public static float Scale(int kind, float heath, float meadow, float wood, float marsh, float frost, float heat)
        {
            float baseScale;
            switch (kind)
            {
                case 0:
                case 1:
                    baseScale = 0.76f * heath + 0.95f * meadow + 1.16f * wood + 0.92f * marsh;
                    break;
                case 2:
                case 3:
                    baseScale = 0.77f * heath + 1.14f * meadow + 0.91f * wood + 1.26f * marsh;
                    break;
                default:
                    return 1f;
            }

            return baseScale * (1f - frost - heat) + 0.62f * frost + 0.74f * heat;
        }
    }
}
