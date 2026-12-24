using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // The same 3D field is evaluated on the planetary sphere in Horizon.shader.
    // Distances are arc metres. Sphere coordinates, unlike latitude/longitude UVs,
    // join across the meridian and vary continuously across either pole.
    [AutoStaticsCleanup]
    public static partial class OceanWorld
    {
        public const double Radius = 1_700_000;
        public const int Spacing = 4;
        public static int World { get; set; }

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

        static Vector3 RotateBand(Vector3 p) => new Vector3(.36f*p.x+.48f*p.y-.80f*p.z,
            -.80f*p.x+.60f*p.y, .48f*p.x+.64f*p.y+.60f*p.z);

        // Signed height relative to the approach coordinate system, in metres.
        // Keep water clear around the authored coast and the guided splashdown.
        internal static float Sample(double east, double north)
        {
            var p = Point(east / Radius, north / Radius);
            float home = p.magnitude, landing = (p - new Vector3(0, 0, 1000)).magnitude;
            if (landing < 240 || (World == 0 && home < 255)) return -18;
            // A level 25 m deck datum on the second world's natural mesa.
            if (World == 1 && home < 25) return 23.904f;
            var q = World == 1 ? p * .74f + new Vector3(326112, -66402, 15144) : p;
            // Retain the major basins from orbit under the progressively finer ridges.
            var r = RotateBand(q);
            float bend = Noise(RotateBand(r) * .000029f) - .5f;
            float land = .62f * Noise(r * .000014f + new Vector3(81 + bend, 102, 47 + bend * .61f))
                + .24f * Noise(q * .000046f + new Vector3(11, 27, 38)) + .14f * Noise(r * .00018f);
            float chain = Noise(r * .00115f + new Vector3(19, 37, 61));
            float basin = Noise(RotateBand(r) * .0042f);
            float ridge = Noise(q * .0151f);
            float field = .33f * chain + .20f * basin + .47f * land;
            float roughness = 21 * (ridge - .49f) + 4 * (Noise(q * .048f) - .5f);
            if (World == 1)
            {
                float height = 292 * (field - .505f) + 1.35f * roughness;
                if (home < 280)
                {
                    float edge = Smooth(Math.Clamp((home - 25) / 19, 0, 1));
                    float cliff = new Vector2(.79f*p.x + .34f*p.z, 1.37f*p.z).magnitude
                        + (72*(basin - .5f) + 47*(ridge - .5f) + roughness*.65f)*edge;
                    float lip = 23.904f + roughness*.69f*edge;
                    float mesa = Mix(lip, -18, Smooth(Math.Clamp((cliff - 81)/38, 0, 1)));
                    // Buttresses on opposite shoulders leave a level approach between them.
                    float fracture = 9 * (Noise(RotateBand(p)*.111f)-.5f) + roughness*.43f;
                    float northRidge = new Vector2(.83f*(p.x+58)+.57f*(p.z-31), 1.46f*(p.z-31)).magnitude;
                    float southRidge = new Vector2(1.57f*(p.x-44), .83f*(p.z+24)-.71f*(p.x-44)).magnitude;
                    float spire = Math.Max(Math.Min(45, 58-1.82f*northRidge),
                        Math.Min(40, 52-2.20f*southRidge));
                    spire = Math.Max(spire, 37 - 1.29f*(p - new Vector3(57, 0, -16)).magnitude);
                    mesa = Math.Max(mesa, Mix(lip, spire + fracture, edge));
                    height = Mix(mesa, height, Smooth(Math.Clamp((home-146)/134, 0, 1)));
                }
                return Mix(-18, height, Smooth(Math.Min(1, (landing-240)/67)));
            }
            // A navigable headland on the first passage out from the shelf.
            float shelf = Math.Max(190 * (field - .582f), 31 - .30f * (p - new Vector3(392, 0, 205)).magnitude);
            float coast = Math.Min(home - 255, landing - 240);
            return Mix(-18, shelf + roughness, Smooth(Math.Min(1, coast / 67)));
        }

        // Deck at rest beside the raised volcanic shelf. See Breakers.shader.
        public static float Waterline(double east, double north)
        {
            if (World == 1) return 0;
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
