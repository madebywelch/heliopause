using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Preview terrain only. Call after Habitat.Sample with the same ground
    // triangle, before species selection. Nothing here decides what grows.
    internal readonly struct ReliefShelf
    {
        internal enum Shape { Open, Ledge, SheerFace, Rubble, WetGully }
        internal readonly Shape Form;
        internal readonly float SlopeDegrees;
        // Unit fractions, not soil depth, rainfall or instantaneous wind.
        internal readonly float Retention, Wetness, Shelter, Exposure;

        internal static bool TrySample(int world, double east, double north, Vector3 normal,
            in Habitat site, out ReliefShelf shelf)
        {
            shelf = default;
            if (ReliefMap.Revision != LandingSite.PreviewTerrain || !OceanWorld.RiverTree(world))
                return false;

            // Look across a whole face. RiverTriangle interpolates cached
            // ReliefMap vertices, independent of the visible mesh resolution.
            const int reach = 24;
            float west = OceanWorld.RiverTriangle(east - reach, north).x;
            float eastward = OceanWorld.RiverTriangle(east + reach, north).x;
            float south = OceanWorld.RiverTriangle(east, north - reach).x;
            float northward = OceanWorld.RiverTriangle(east, north + reach).x;
            float rise = Max(Max(west, eastward), Max(south, northward)) - site.Ground;
            float drop = site.Ground - Min(Min(west, eastward), Min(south, northward));
            OceanWorld.AboveValley(world, east, north, site.Ground, out float flow, out float cut);
            shelf = new ReliefShelf(normal.y, site, rise, drop, Max(flow, Clamp01(-cut)));
            return true;
        }

        ReliefShelf(float up, in Habitat site, float rise, float drop, float drain)
        {
            // Use true slope here. Habitat.Up includes the grip of roots.
            SlopeDegrees = Acos(Clamp01(up)) * Rad2Deg;
            float wall = InverseLerp(3, 14, rise);
            float edge = InverseLerp(3, 14, drop);
            Shelter = Clamp01(.55f * wall + .45f * drain + .25f * (1 - site.Wind));
            Exposure = Clamp01(site.Wind + .35f * edge) * (1 - .75f * Shelter);
            float hold = 1 - InverseLerp(16, 53, SlopeDegrees);
            Retention = Clamp01(site.Soil + .22f * Shelter * (1 - site.Bedrock))
                * hold * (1 - .55f * Exposure);
            Wetness = Clamp01(site.Moisture + .20f * drain + .08f * Retention - .15f * Exposure);

            // A wet wall still sheds soil. A bench needs a break in grade
            // nearby, while loose stone gathers below the wall.
            Form = SlopeDegrees >= 53 ? Shape.SheerFace
                : drain >= .25f && Wetness >= .6f ? Shape.WetGully
                : SlopeDegrees <= 20 && Max(wall, edge) >= .45f ? Shape.Ledge
                : SlopeDegrees >= 24 && (site.Rock >= .45f || wall >= .5f) ? Shape.Rubble
                : Shape.Open;
        }
    }
}
