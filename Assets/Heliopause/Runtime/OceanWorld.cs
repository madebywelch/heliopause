using System;
using UnityEngine;

namespace Heliopause
{
    // The same 3D field is evaluated on the planetary sphere in Horizon.shader.
    // Distances are arc metres. Sphere coordinates, unlike latitude/longitude UVs,
    // join across the meridian and vary continuously across either pole.
    public static class OceanWorld
    {
        public const double Radius = 1_700_000;
        public const int Spacing = 4;

        public static Vector3 Point(double latitude, double longitude)
        {
            double r = Radius * Math.Cos(latitude);
            return new Vector3((float)(Radius * Math.Sin(latitude)),
                (float)(r * Math.Cos(longitude) - Radius), (float)(r * Math.Sin(longitude)));
        }

        static float Hash(uint h)
        {
            unchecked
            {
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return (h ^ (h >> 16)) * (1f / 4294967296f);
            }
        }

        static float Smooth(float v) => v * v * (3 - 2 * v);
        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static float Noise(Vector3 p)
        {
            const uint X = 1597334677u, Y = 3812015801u, Z = 2798796415u;
            int x = (int)Math.Floor(p.x), y = (int)Math.Floor(p.y), z = (int)Math.Floor(p.z);
            float u = Smooth(p.x - x), v = Smooth(p.y - y);
            unchecked
            {
                uint i = (uint)x * X + (uint)y * Y + (uint)z * Z;
                float Plane(uint k) => Mix(Mix(Hash(k), Hash(k + X), u),
                    Mix(Hash(k + Y), Hash(k + Y + X), u), v);
                return Mix(Plane(i), Plane(i + Z), Smooth(p.z - z));
            }
        }

        // Signed height relative to the approach coordinate system, in metres.
        // Keep water clear around the authored coast and the guided splashdown.
        internal static float Sample(double east, double north)
        {
            var p = Point(east / Radius, north / Radius);
            float home = p.magnitude, landing = (p - new Vector3(0, 0, 1000)).magnitude;
            if (home < 255 || landing < 240) return -18;
            float land = Noise(p * .000014f + new Vector3(81, 102, 47));
            float chain = Noise(p * .00115f + new Vector3(19, 37, 61));
            float basin = Noise(p * .0042f);
            float ridge = Noise(p * .0151f);
            float height = 190 * (.50f * chain + .30f * basin + .20f * land - .582f);
            // A navigable headland on the first passage out from the shelf.
            height = Math.Max(height, 31 - .30f * (p - new Vector3(392, 0, 205)).magnitude);
            height += 21 * (ridge - .49f) + 4 * (Noise(p * .048f) - .5f);
            float coast = Math.Min(home - 255, landing - 240);
            return Mix(-18, height, Smooth(Math.Min(1, coast / 67)));
        }

        // Deck at rest beside the raised volcanic shelf. See Breakers.shader.
        public static float Waterline(double east, double north)
        {
            double x = Math.Max(0, Math.Abs(east + 29) - 51);
            double z = Math.Max(0, Math.Abs(north) - 82);
            return 1.52f * (Smooth((float)Math.Min(1, Math.Sqrt(x*x + z*z) / 42)) - 1);
        }

        public static bool TryLand(double east, double north, out float deck, out Vector3 normal)
        {
            deck = 0;
            normal = Vector3.up;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            double x = Math.Floor(east / Spacing) * Spacing;
            double z = Math.Floor(north / Spacing) * Spacing;
            float u = (float)((east - x) / Spacing), v = (float)((north - z) / Spacing);
            float right = Sample(x + Spacing, z), top = Sample(x, z + Spacing);
            float dx, dz, y;
            // Match the triangle split used by IslandStream, including contact normals.
            if (u + v < 1)
            {
                float origin = Sample(x, z);
                dx = right - origin;
                dz = top - origin;
                y = origin + u * dx + v * dz;
            }
            else
            {
                float end = Sample(x + Spacing, z + Spacing);
                dx = end - top;
                dz = end - right;
                y = end + (u - 1) * dx + (v - 1) * dz;
            }
            if (y < -OpenOcean.Draft) return false;
            deck = y + 1.096f;
            normal = new Vector3(-dx, Spacing, -dz).normalized;
            return true;
        }
    }
}
