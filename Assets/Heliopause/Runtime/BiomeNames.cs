namespace Heliopause
{
    public static class BiomeNames
    {
        public static string Dominant(float heath,float meadow,float wood,float marsh,float frost,float heat)
        {
            float factor = 1f - frost - heat;
            float best = heath * factor;
            string name = "Heath";

            float candidate = meadow * factor;
            if (candidate > best)
            {
                best = candidate;
                name = "Meadow";
            }

            candidate = wood * factor;
            if (candidate > best)
            {
                best = candidate;
                name = "Woodland";
            }

            candidate = marsh * factor;
            if (candidate > best)
            {
                best = candidate;
                name = "Marsh";
            }

            if (frost > best)
            {
                best = frost;
                name = "Tundra";
            }

            if (heat > best)
            {
                name = "Sun flats";
            }

            return name;
        }
    }
}
