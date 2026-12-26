namespace Heliopause
{
    public static class Niche
    {
        public static int Animal(float heath,float meadow,float wood,float marsh,float frost,float heat,float sample)
        {
            float temperate = 1f - frost - heat;
            float reedhart = temperate * (meadow + .65f * wood);
            float sailback = heat + temperate * .80f * heath;
            float tidecrown = temperate * (.35f * wood + marsh);
            float frostback = frost + temperate * .20f * heath;

            float cumulative = reedhart;
            if (reedhart > 0f && sample < 1f && sample < cumulative) return 0;
            cumulative += sailback;
            if (sailback > 0f && sample < 1f && sample < cumulative) return 1;
            cumulative += tidecrown;
            if (tidecrown > 0f && sample < 1f && sample < cumulative) return 2;

            // Include the upper endpoint and absorb rounding gaps in the last positive interval.
            if (frostback > 0f) return 3;
            if (tidecrown > 0f) return 2;
            if (sailback > 0f) return 1;
            return 0;
        }

        public static float Abundance(int kind,float heath,float meadow,float wood,float marsh,float frost,float heat)
        {
            float heathRate, meadowRate, woodRate, marshRate, frostRate, heatRate;
            switch (kind)
            {
                case 0:
                    heathRate = .04f; meadowRate = .12f; woodRate = 1f;
                    marshRate = .07f; frostRate = .025f; heatRate = .015f;
                    break;
                case 1:
                    heathRate = .35f; meadowRate = .78f; woodRate = 1f;
                    marshRate = .62f; frostRate = .25f; heatRate = .34f;
                    break;
                case 2:
                    heathRate = .45f; meadowRate = 1f; woodRate = .3f;
                    marshRate = .65f; frostRate = .4f; heatRate = .75f;
                    break;
                case 3:
                    heathRate = .4f; meadowRate = 1f; woodRate = .62f;
                    marshRate = 1f; frostRate = .45f; heatRate = .26f;
                    break;
                default:
                    return 0f;
            }

            float baseRate = heath * heathRate + meadow * meadowRate
                           + wood * woodRate + marsh * marshRate;
            float rate = baseRate * (1f - frost - heat) + frost * frostRate + heat * heatRate;
            return rate < 0f ? 0f : rate > 1f ? 1f : rate;
        }
    }
}
