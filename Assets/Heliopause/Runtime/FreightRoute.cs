using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static class FreightRoute
    {
        public const int Apron = 24;
        internal const double ApproachLead = 175000;
        // Shorter around a small body, where 175 km is a quarter of the way
        // to the horizon from orbit and the ship arrives much slower.
        internal static double LeadOn(int world) => OceanWorld.Parent(world) < 0 ? ApproachLead : 60000;
        // High flight integrates a sphere. Close to the surface, scenery and
        // collision use metre offsets on an unscaled longitude grid.
        public static Vector2 Offset(Expedition game, double east, double north) =>
            Offset(OceanWorld.World, game.Latitude, game.SurfaceAngle, east, north);

        internal static Vector2 Offset(int world, double latitude, double longitude, double east, double north)
        {
            double Radius = OceanWorld.RadiusOf(world), Circumference = 2 * Math.PI * Radius;
            var grid = new Vector2((float)(east - latitude * Radius),
                (float)Math.IEEERemainder(north - longitude * Radius, Circumference));
            if (grid.sqrMagnitude <= 1000 * 1000) return grid;
            var sphere = Avionics.SiteVector(world, latitude, longitude, east / Radius, north / Radius);
            return Vector2.Lerp(grid, sphere, Mathf.InverseLerp(1000, 4000, grid.magnitude));
        }

        static bool Footing(int world, double east, double north)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int i = -2; i <= 2; i += 2)
            for (int j = -2; j <= 2; j += 2)
            {
                if (!OceanWorld.TryLand(world, east + i, north + j, out float deck, out _)) return false;
                float height = deck + LandingGear.Feet[0].y;
                lo = Mathf.Min(lo, height);
                hi = Mathf.Max(hi, height);
                if (lo < 1 || hi - lo > .25f) return false;
            }
            return true;
        }
        internal static bool Nearest(int world, ref double east, ref double north)
        {
            double circumference = 2 * Math.PI * OceanWorld.RadiusOf(world);
            const int step = OceanWorld.Spacing;
            for (int i = 0; i < 1536; i++)
            {
                // A golden-angle spiral grows from tens of metres to 60 km.
                double range = 48 + i * (1 + .025 * i);
                double angle = i * 2.39996323;
                int x = (int)Math.Round((east + Math.Cos(angle) * range) / step) * step;
                double z0 = Math.IEEERemainder(north + Math.Sin(angle) * range, circumference);
                int z = (int)Math.Round(z0 / step) * step;
                if (!ApronFits(world, x, z)) continue;
                (east, north) = (x, z);
                return true;
            }
            return false;
        }

        // Preserve the original clearance test when relocating old saves.
        static bool ApronFits(int world, int x, int z)
        {
            const int step = OceanWorld.Spacing;
            double size = OceanWorld.RadiusOf(world) * Math.PI;
            if (Math.Abs(x) > size * .5 - 256) return false;
            if (LandingSite.NearEdge(x) || LandingSite.NearEdge(z) || Math.Abs(z) > size - 256) return false;
            float h = OceanWorld.IntactHeight(world, x, z, 0);
            if (h < 3 || !LandingSite.Survey(world, x, z, h, out _, out _)) return false;
            if (ImpactField.Intersects(world, x - 20, z - 20, x + Apron + 4, z + 20)) return false;
            if (!Footing(world, x + Apron, z)) return false;
            for (int e = step; e <= Apron; e += step)
            for (int n = -step; n <= step; n += step)
            {
                float y = OceanWorld.IntactHeight(world, x + e, z + n, 0);
                if (y < 2 || Math.Abs(y - h) > .9f) return false;
            }
            return true;
        }

        internal static bool Capture(int world, double east, double north, out double3 radial)
        {
            radial = default;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            double Radius = OceanWorld.RadiusOf(world), arc = LeadOn(world) / Radius;
            double latitude = east / Radius, angle = north / Radius;
            double x = Math.Sin(latitude) / Math.Cos(arc);
            // A polar target can lie beyond the maximum latitude reached
            // on a prograde pass. Approach along its meridian instead.
            if (Math.Abs(x) > .94) x = Math.Sin(latitude - Math.Sign(latitude) * arc);
            else angle -= (OceanWorld.Parent(world) < 0 ? 1 : -1) * Math.Atan2(Math.Sin(arc), Math.Sqrt(1 - x * x) * Math.Cos(arc));
            double c = Math.Sqrt(1 - x * x);
            radial = new double3(x, c * Math.Cos(angle), c * Math.Sin(angle));
            return true;
        }
    }
}
