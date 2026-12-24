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

        static uint Scramble(uint h)
        {
            unchecked
            {
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return h ^ (h >> 16);
            }
        }

        static float Hash(uint h) => Scramble(h) * (1f / 4294967296f);
        static float Smooth(float v) => v * v * (3 - 2 * v);
        static float Mix(float a, float b, float t) => a + (b - a) * t;

        internal static float Noise(Vector3 p)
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

        internal static Vector3 RotateBand(Vector3 p) => new Vector3(.36f*p.x+.48f*p.y-.80f*p.z,
            -.80f*p.x+.60f*p.y, .48f*p.x+.64f*p.y+.60f*p.z);

        public const float ShelfRadius = 160, ShelfInner = 83, ShelfOuter = 167, ShelfDepth = 1.52f;

        // Survey seeds selected by sampling for a deep natural bay on Vesper,
        // a level bed on Ochre and safe offshore approaches on both worlds.
        public static uint DefaultSeed(int world) => world == 0 ? 0x486579ddu : 0x6f71593eu;
        public static uint Seed(int world) => Profiles[world].seed;
        public static uint SiteSeed(int world, int x, int z) =>
            Scramble(unchecked(Seed(world) + 1597334677u * (uint)x + 2798796415u * (uint)z));

        // One immutable description per world. The sampler and both visible
        // planet discs read these same values, even during a transfer.
        sealed class Crust
        {
            public readonly uint seed;
            public readonly Vector4 domain, geology, sea, rock;

            public Crust(int world, uint seed)
            {
                this.seed = seed;
                float Offset(uint axis) => (int)(Scramble(unchecked(seed + 1597334677u * axis)) >> 12) - 524288;
                uint delta = seed ^ DefaultSeed(world);
                float Vary(uint band) => unchecked((int)Scramble(delta * band)) / 2147483648f;
                domain = new Vector4(Offset(1), Offset(2), Offset(3), (world == 0 ? 1 : .74f) + .30f * Vary(3));
                // Sea threshold, relief, degree of terracing, sediment bed thickness.
                geology = new Vector4((world == 0 ? .555f : .49f) + .09f * Vary(5),
                    1 + .24f * Vary(7), Math.Abs(world - Vary(11) * Vary(11)), 11 + 5 * Vary(13));
                sea = new Vector4(1 + .65f * Vary(17), 1 + .56f * Vary(19), 1 + .64f * Vary(23), 1);
                rock = new Vector4(1 + .66f * Vary(29), 1 + .49f * Vary(31), 1 + .62f * Vary(37), 1);
            }
        }

        [NoAutoStaticsCleanup] // Only editor preview overrides mutate this array. ClearPreview restores both seeds.
        static readonly Crust[] Profiles = { new(0, DefaultSeed(0)), new(1, DefaultSeed(1)) };
        internal static Vector4 Domain(int world) => Profiles[world].domain;
        public static Vector4 Geology(int world) => Profiles[world].geology;
        internal static Vector4 SeaMinerals(int world) => Profiles[world].sea;
        internal static Vector4 RockMinerals(int world) => Profiles[world].rock;

#if UNITY_EDITOR
        public static void SetPreviewSeed(int world, uint? seed)
        {
            uint selected = seed ?? DefaultSeed(world);
            if (selected != Seed(world)) Profiles[world] = new Crust(world, selected);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearPreview()
        {
            SetPreviewSeed(0, null);
            SetPreviewSeed(1, null);
        }
#endif

        static float Fade(float lo, float hi, float x) => Smooth(Math.Clamp((x - lo) / (hi - lo), 0, 1));

        // Common spherical field for streamed cells, navigation, orbital imagery
        // and the distant planet. Filter only wavelengths below the map pixel.
        public static float Height(double east, double north, float footprint = 0)
        {
            var d = Domain(World);
            var g = Geology(World);
            var q = Point(east / Radius, north / Radius) * d.w + (Vector3)d;
            var r = RotateBand(q);
            var s = RotateBand(r);
            float bend = Noise(s * .000029f) - .5f;
            float continent = .62f * Noise(r * .000014f + new Vector3(81 + bend, 102, 47 + bend * .61f))
                + .24f * Noise(q * .000046f + new Vector3(11, 27, 38)) + .14f * Noise(r * .00018f);
            float pixel = footprint * d.w;
            float elevation = (continent - g.x) * 244;
            if (pixel >= 1080) return elevation * g.y;
            float bay = Noise(s * .00047f) - .5f;
            float chain = Noise(r * .00115f + new Vector3(19, 37, 61) + Vector3.one * (.5f * bay)) - .5f;
            elevation += 48 * bay * (1 - Fade(320, 1080, pixel)) + 67 * chain * (1 - Fade(115, 430, pixel));
            if (pixel >= 140) return elevation * g.y;
            float basin = Noise(s * .0042f) - .5f;
            elevation += 39 * basin * (1 - Fade(35, 140, pixel));
            if (pixel >= 42) return elevation * g.y;
            float ridge = Noise(q * .0151f) - .5f;
            float scree = Noise(q * .048f) - .5f;
            // Fractured ribs on Vesper. Resistant beds on Ochre retreat in
            // steps. The strata dip with long-period changes in the basin.
            float fine = 1 - Fade(4, 15, pixel);
            float top = elevation + 15 * ridge + fine * 3 * scree;
            float ribs = top + 12 * (.19f - Math.Abs(ridge + basin * .33f));
            float bed = top / g.w;
            float low = (float)Math.Floor(bed);
            float terrace = (low + Fade(.28f, .72f, bed - low)) * g.w + basin * 1.35f + fine * .38f * scree;
            return Mix(Mix(ribs, terrace, g.z), elevation, Fade(10, 42, pixel)) * g.y;
        }

        // The dense survey island has its own mesh and collider. Keep its
        // footprint on the chart even after the near geometry has unloaded.
        public static float ChartHeight(double east, double north, float footprint = 0)
        {
            if (World == 0 && footprint < 2 * ShelfRadius)
            {
                var p = Point(east / Radius, north / Radius);
                if (p.sqrMagnitude < ShelfRadius * ShelfRadius)
                    return ShoreBuilder.SurfaceHeight(p.x, p.z);
            }
            return Height(east, north, footprint);
        }

        // Deck height at rest, with the waterline below the raised home shelf.
        public static float Waterline(double east, double north) => World == 0
            ? ShelfDepth * (Fade(ShelfInner, ShelfOuter, Point(east / Radius, north / Radius).magnitude) - 1)
            : 0;

        public static bool TryLand(double east, double north, out float deck, out Vector3 normal)
        {
            deck = 0;
            normal = Vector3.up;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            double x = Math.Floor(east / Spacing) * Spacing;
            double z = Math.Floor(north / Spacing) * Spacing;
            float u = (float)((east - x) / Spacing), v = (float)((north - z) / Spacing);
            float right = Height(x + Spacing, z), top = Height(x, z + Spacing);
            float dx, dz, y;
            // Match the triangle split used by IslandStream, including contact normals.
            if (u + v < 1)
            {
                float origin = Height(x, z);
                dx = right - origin;
                dz = top - origin;
                y = origin + u * dx + v * dz;
            }
            else
            {
                float end = Height(x + Spacing, z + Spacing);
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
