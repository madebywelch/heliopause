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
        public const int Spacing = 4;

        public static Vector3 Point(double latitude, double longitude) => PointOn(World, latitude, longitude);

        internal static Vector3 PointOn(int world, double latitude, double longitude)
        {
            double radius = RadiusOf(world), r = radius * Math.Cos(latitude);
            return new Vector3((float)(radius * Math.Sin(latitude)),
                (float)(r * Math.Cos(longitude) - radius), (float)(r * Math.Sin(longitude)));
        }

        const float ForecastSeconds = 12;

        // A shallow orbital pass can cross thousands of cells without ever
        // touching the local mesh. Only warm during an actual approach.
        public static bool NearApproach(float altitude, Vector3 velocity)
        {
            if (altitude < LocalRange) return true;
            float descent = -velocity.y;
            if (descent <= 0 || altitude > 32000) return false;
            return altitude < 2500 || altitude <= ContactHeight + ForecastSeconds * descent;
        }

        // Project local velocity onto the sphere at the start of contact
        // simulation. The project's east index follows latitude, north follows
        // longitude, so adding metres to both would drift at high latitudes.
        public static (double east, double north) Approach(double east, double north,
            float altitude, Vector3 velocity)
        {
            if (altitude <= ContactHeight || velocity.y >= 0) return (east, north);
            double seconds = Math.Min(ForecastSeconds, (altitude - ContactHeight) / -velocity.y);
            double dx = velocity.x * seconds, dz = velocity.z * seconds;
            double horizontal = Math.Sqrt(dx * dx + dz * dz);
            if (!(horizontal > .001) || !double.IsFinite(horizontal)) return (east, north);
            double latitude = east / Radius;
            double angle = Math.Atan2(horizontal, Radius + altitude + velocity.y * seconds);
            double a = Math.Cos(angle), b = Math.Sin(angle) / horizontal;
            double c = Math.Cos(latitude), s = Math.Sin(latitude);
            double x = Radius * Math.Asin(Math.Clamp(a * s + b * dx * c, -1, 1));
            double z = north + Radius * Math.Atan2(b * dz, a * c - b * dx * s);
            // Give the ship back its complete ring before touchdown, even
            // after a shallow turn. Keep the target in the same longitude
            // interval as Orbit.Angle while approaching the antimeridian.
            double limit = altitude - ContactHeight + 7 * Math.Max(0, altitude - LocalRange);
            double scale = Math.Min(1, limit / Math.Max(Math.Abs(x-east), Math.Abs(z-north)));
            double target = north + (z - north) * scale;
            return (east + (x - east) * scale, Math.IEEERemainder(target, 2 * Math.PI * Radius));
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

        internal static float Hash(uint h) => Scramble(h) * (1f / 4294967296f);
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

        public const int WorldCount = 5;

        // Biome selects shared adaptations, never a noise seed or a physics
        // index. The gravity parameter decides every path in the ephemeris.
        // After a change its table must be rebuilt and the layout solved anew.
        // Geology stores sea threshold, relief, terracing and bed depth.
        [NoAutoStaticsCleanup]
        static readonly (string name, int biome, uint seed, double mu, float scale,
            Vector4 geology, Vector4 sea, Vector4 rock, Vector2 swell)[] Catalog =
            new (string, int, uint, double, float, Vector4, Vector4, Vector4, Vector2)[WorldCount]
        {
            ("VESPER", 0, 0x486579ddu, 7.20e12, 1, new(.555f,1,0,11),
                Vector4.one, Vector4.one, new(.80f,.25f)),
            ("OCHRE", 1, 0x6f71593eu, 3.26e12, .74f, new(.49f,1,1,11),
                Vector4.one, Vector4.one, new(.41f,.20f)),
            ("LUMEN", 0, 0x4c769aebu, 1.298e13, 1.32f, new(.527f,.84f,.18f,7.3f),
                new(.69f,1.38f,1.29f,1), new(1.28f,1.15f,.96f,1), new(.58f,.29f)),
            ("RIME", 1, 0x5269c2d4u, 9.68e11, .88f, new(.47f,1.22f,.72f,14.6f),
                new(.58f,.96f,1.65f,1), new(.72f,1.05f,1.49f,1), new(.15f,.07f)), // The ice lies on the swell
            // 0.35 m/s² at the surface. Its ground is AirlessTerrain.
            ("CINDER", 0, 0x43696e64u, 5.60e10, 1, new(0,1,0,11),
                Vector4.one, Vector4.one, Vector2.zero)
        };

        public static string Name(int world) => Catalog[world].name;
        public static int Biome(int world) => Catalog[world].biome;
        public static double Mu(int world) => Catalog[world].mu;
        public static float Swell(int world, float storm) => Catalog[world].swell.x + Catalog[world].swell.y * storm;
        public static uint DefaultSeed(int world) => Catalog[world].seed;
        public static uint Seed(int world) => Profiles[world].seed;
        public static uint SiteSeed(int world, int x, int z) =>
            Scramble(unchecked(Seed(world) + 1597334677u * (uint)x + 2798796415u * (uint)z));

        // The sampler and visible planet discs share these values in transit.
        sealed class Crust
        {
            public readonly uint seed;
            public readonly Vector4 domain, geology, sea, rock;
            public readonly Vector2 trade;

            public Crust(int world, uint seed)
            {
                this.seed = seed;
                float Offset(uint axis) => (int)(Scramble(unchecked(seed + 1597334677u * axis)) >> 12) - 524288;
                uint delta = seed ^ DefaultSeed(world);
                float Vary(uint band) => unchecked((int)Scramble(delta * band)) / 2147483648f;
                ref readonly var profile = ref Catalog[world];
                domain = new Vector4(Offset(1), Offset(2), Offset(3), profile.scale + .30f * Vary(3));
                var g = profile.geology;
                geology = new Vector4(g.x + .09f * Vary(5), g.y + .24f * Vary(7),
                    Math.Abs(g.z - Vary(11) * Vary(11)), g.w + 5 * Vary(13));
                sea = Vector4.Scale(profile.sea, new(1 + .65f * Vary(17), 1 + .56f * Vary(19), 1 + .64f * Vary(23), 1));
                rock = Vector4.Scale(profile.rock, new(1 + .66f * Vary(29), 1 + .49f * Vary(31), 1 + .62f * Vary(37), 1));
                // The site hash of (3, 0). Weather and dunes share one bearing.
                float bearing = Scramble(unchecked(seed + 3 * 1597334677u)) * (1f / 4294967296f) * (2 * Mathf.PI);
                trade = new Vector2(-Mathf.Cos(bearing), Mathf.Sin(bearing));
            }
        }

        [NoAutoStaticsCleanup] // Only editor preview overrides mutate this array.
        static readonly Crust[] Profiles = BuildProfiles();

        static Crust[] BuildProfiles()
        {
            var profiles = new Crust[WorldCount];
            for (int i = 0; i < profiles.Length; i++) profiles[i] = new Crust(i, DefaultSeed(i));
            return profiles;
        }
        internal static Vector4 Domain(int world) => Profiles[world].domain;
        public static Vector4 Geology(int world) => Profiles[world].geology;
        internal static Vector4 SeaMinerals(int world) => Profiles[world].sea;
        internal static Vector4 RockMinerals(int world) => Profiles[world].rock;
        // Unit vector in east and north toward which the prevailing wind blows.
        internal static Vector2 Trade(int world) => Profiles[world].trade;

#if UNITY_EDITOR
        public static void SetPreviewSeed(int world, uint? seed)
        {
            uint selected = seed ?? DefaultSeed(world);
            if (selected == Seed(world)) return;
            ReliefMap.Drain(world);
            Profiles[world] = new Crust(world, selected);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearPreview()
        {
            for (int i = 0; i < WorldCount; i++) SetPreviewSeed(i, null);
        }
#endif

        static float Fade(float lo, float hi, float x) => Smooth(Math.Clamp((x - lo) / (hi - lo), 0, 1));

        public enum Landform { Calderas, Rifts, SaltFlats, Shield, Folds, Dunes, ImpactBasins }

        // The three fields describe volcanism, compression and sediment supply.
        // Separate fields let one process overprint another without producing
        // concentric rings of every province around a noise-cell centre.
        static Vector3 District(Vector3 q, Vector3 r, Vector3 s) => new(
            Noise(s * .000028f + new Vector3(24, 2, 21)) - .5f,
            Noise(r * .000014f + new Vector3(12, 10, 18)) - .5f,
            Noise(q * .000035f + new Vector3(17, 15, 10)) - .5f);

        public static Landform Province(double east, double north) => Province(World, east, north);

        internal static Landform Province(int world, double east, double north)
        {
            var domain = Domain(world);
            var q = PointOn(world, east / RadiusOf(world), north / RadiusOf(world)) * domain.w + (Vector3)domain;
            var r = RotateBand(q);
            var d = District(q, r, RotateBand(r));
            float x = Math.Abs(d.x), y = Math.Abs(d.y), z = Math.Abs(d.z);
            if (Math.Max(x, Math.Max(y,z)) < .125f) return Landform.Shield;
            if (x >= y && x >= z) return d.x < 0 ? Landform.Calderas : Landform.ImpactBasins;
            if (y >= z) return d.y < 0 ? Landform.Rifts : Landform.Folds;
            return d.z < 0 ? Landform.SaltFlats : Landform.Dunes;
        }

        // Shared by terrain paint and the habitat sampler. These are separate
        // capacities, since fractured rock can retain water beneath thin soil.
        public static Vector4 Substrate(int world,double east,double north,float height,Vector3 normal)
        {
            // Regolith: metres of loose fines, thinnest on the steepest walls.
            if (!HasAir(world))
            {
                float bare = Fade(.10f, .30f, 1 - normal.y);
                return new Vector4(1 - .8f * bare, .75f * bare, 0, 0);
            }
            var domain = Domain(world);
            var q = PointOn(world, east / RadiusOf(world), north / RadiusOf(world)) * domain.w + (Vector3)domain;
            var geology = Geology(world);
            height = AboveValley(world, east, north, height);
            float grade = Fade(.025f, .31f, 1 - Footing(world, normal).y);
            float drainage = Noise(RotateBand(q) * .0175f);
            float bed = height / geology.w + .47f * drainage;
            float seam = 1 - Fade(.024f, .22f, Math.Abs(bed - (float)Math.Floor(bed) - .5f));
            float high = Fade(17, 93, height);
            float exposure = Fade(.17f, .89f, .86f * grade + .53f * drainage + .21f * high + .18f * seam);
            float cracks = Math.Clamp(.18f + .47f * seam + .36f * exposure + .27f * grade - .13f * drainage, 0, 1);
            float soil = Math.Clamp(.98f - .77f * exposure - .39f * grade - .24f * high + .26f * (.5f - drainage), 0, 1);
            float water = Math.Clamp(.38f + .45f * (1 - drainage) + .24f * cracks - .34f * grade
                - .29f * high - .17f * geology.z + .23f * (1 - Fade(0, 12, height)), 0, 1);
            return new Vector4(soil,exposure,cracks,water);
        }

        // Each volcanic edifice or impact basin has a bounded footprint. The
        // random centre and radius leave an untouched margin at every cell edge.
        static float Crater(Vector3 r, float bend, bool volcano)
        {
            var p = r * (volcano ? .00054f : .00032f);
            int i = (int)Math.Floor(p.x), j = (int)Math.Floor(p.y), k = (int)Math.Floor(p.z);
            uint id = unchecked((uint)i * 1597334677u + (uint)j * 3812015801u + (uint)k * 2798796415u);
            float size = Hash(id);
            if (size < .31f) return 0;
            float x = p.x - i - .5f + .32f*(Hash(unchecked(id+1))-.5f);
            float y = p.y - j - .5f + .32f*(Hash(unchecked(id+2))-.5f);
            float z = p.z - k - .5f + .32f*(Hash(unchecked(id+3))-.5f);
            float a = (float)Math.Sqrt(x*x + y*y + z*z) / (.13f + .19f * size) * (1 + bend*.11f);
            if (volcano) return 144 * (1 - Fade(.09f, 1, a)) - 94 * (1 - Fade(.10f, .26f, a));
            float rim = 1 - Fade(.03f, .19f, Math.Abs(a - .72f));
            return 31 * rim - 65 * (1 - Fade(.32f, .72f, a)) + 28 * (1 - Fade(.04f, .19f, a));
        }

        // Broad catchments collect alluvium. Resistant, faulted beds keep
        // narrow divides and cut gullies into their flanks.
        static float Erode(Vector3 q, Vector3 r, Vector3 d, Vector4 g, float h, float bend,
            float basin, float ridge, float pixel)
        {
            float fade = 1 - Fade(33, 140, pixel);
            if (fade <= 0) return h;
            float faulting = Fade(.06f, .31f, Math.Abs(d.y) + .48f * Math.Abs(d.x));
            float deposit = Fade(.07f, .27f, Math.Abs(d.z));
            float rock = (.34f + .66f * faulting) * (1 - .83f * deposit);
            float outwash = Noise(q * .0028f + Vector3.one * bend) - .5f;
            float incision = basin + .57f * outwash;
            float high = Fade(3, 51, h);
            float ridgeLine = 1 - Fade(.008f, .26f, Math.Abs(incision));
            float raised = rock * (11 + 28 * high) * (ridgeLine * ridgeLine - .19f);
            float floor = 1 - Fade(.05f, .27f, outwash + .32f);
            float fill = (.24f + .58f * deposit) * floor * (1 - Fade(7, 34, Math.Abs(h)));
            float surface = Mix(h + raised, 2.5f + 4 * outwash + h * .18f, fill);
            if (pixel < 42)
            {
                float fine = 1 - Fade(9, 42, pixel);
                float shear = Noise(r * .0098f + Vector3.one * (.47f * incision)) - .5f;
                float gully = 1 - Fade(.007f, .124f, Math.Abs(shear + .23f * ridge));
                float ledge = surface / g.w + .78f * outwash + .42f * shear;
                float phase = ledge - (float)Math.Floor(ledge);
                float beds = (Fade(.23f, .66f, phase) - phase) * g.w;
                float cuts = (1 + 12 * high) * gully * gully + 4 * Math.Abs(ridge + shear);
                surface += fine * rock * (.25f + .75f * ridgeLine) * (1 - fill) * (beds * (.51f + .63f * g.z) + 1.9f - cuts);
            }
            return Mix(h, surface, fade);
        }

        // Keep the contact field and Geology.hlsl in lockstep. Each octave
        // disappears continuously as it falls below the projected pixel size.
        static float Relief(Vector3 q, Vector3 r, Vector3 s, float h, float pixel, Vector4 g, float basin = 0, float ridgeNoise = 0)
        {
            var d = District(q, r, s);
            float local = 1 - Fade(28, 245, pixel);
            float bend = Noise(s * .00043f) - .5f;
            if (Math.Abs(d.x) > .09f && local > 0)
                h += local * Fade(.09f, .27f, Math.Abs(d.x)) * Crater(r, bend, d.x < 0);
            if (Math.Abs(d.y) > .08f)
            {
                float shear = Noise(r * .00071f + Vector3.one * bend) - .5f;
                float strain = Math.Abs(shear + .11f * bend);
                float ridge = 1 - Fade(.007f, d.y < 0 ? .095f : .179f, strain);
                float motion = d.y < 0 ? 6 - local * 70 * ridge : 9 + local * (107 * ridge * ridge - 24);
                h += Fade(.08f, .265f, Math.Abs(d.y)) * motion;
            }
            if (d.z < -.067f)
            {
                float salt = .73f * bend + .12f * h + 3;
                h = Mix(h, salt, Fade(.067f, .25f, -d.z) * (1 - Fade(21, 54, Math.Abs(h))));
            }
            if (d.z > .075f)
            {
                // Slip faces follow the local wind. Wave action erases them
                // below the strandline and leaves an unbroken tidal flat.
                float bed = h * .66f + 9;
                float dry = Fade(1, 18, bed) * (1 - Fade(4, 44, pixel));
                if (dry > 0)
                {
                    float eddy = Noise(s * .0023f);
                    float gust = Noise(q * .0051f + Vector3.one * eddy);
                    float phase = r.x * .0056f - r.y * .0034f + 1.9f * bend + 1.54f * eddy + .86f * gust;
                    phase -= (float)Math.Floor(phase);
                    // A thin leeward face aliases into dots at orbital scale.
                    float crest = .78f - .25f * Fade(3, 18, pixel);
                    float dune = Fade(0, crest, phase) - Fade(crest, 1, phase);
                    bed += 21 * dry * (dune - .5f) * (.34f + .80f * gust);
                }
                h = Mix(h, bed, Fade(.075f, .27f, d.z));
            }
            if (pixel < 140) h = Erode(q, r, d, g, h, bend, basin, ridgeNoise, pixel);
            return Headroom(h * g.y);
        }

        // Leave headroom for rocks and a full sweep before first contact.
        static float Headroom(float h) => h <= 106 ? h : 106 + 44 * (h - 106) / (h - 62);

        // Common spherical field for streamed cells, navigation, orbital imagery
        // and the distant planet. Filter only wavelengths below the map pixel.
        public static float Height(double east, double north, float footprint = 0)
        {
            float ground = IntactHeight(east, north, footprint);
            if (footprint >= 200) return ground;
            ground += ImpactField.Sample(east, north) * (1 - Fade(16, 200, footprint));
            return footprint < 16 ? GroundLedger.Top(east, north, ground) : ground;
        }

        public static float IntactHeight(double east, double north, float footprint = 0) =>
            IntactHeight(World, east, north, footprint);

        // Remote freight surveys must never switch the active simulation world.
        public static float IntactHeight(int world, double east, double north, float footprint) =>
            Highland(world) ? ReliefMap.Sample(east, north, footprint).height : Survey(world, east, north, footprint, out _, out _);

        // Share is how far the sand sea has replaced the older ground here.
        static float Survey(int world, double east, double north, float footprint, out float share, out float cover)
        {
            share = cover = 0;
            if (!HasAir(world)) return AirlessHeight(world, east, north, footprint);
            var d = Domain(world);
            var q = PointOn(world, east / RadiusOf(world), north / RadiusOf(world)) * d.w + (Vector3)d;
            var r = RotateBand(q);
            var s = RotateBand(r);
            float pixel = footprint * d.w;
            var broad = new Shelf(world, q, r, s, pixel);
            share = DuneShare(world, District(q, r, s), east);
            if (share <= 0) return Strata(world, q, r, s, pixel, broad);
            float dunes = Dunes(world, east, north, r, s, broad, footprint, out cover);
            // Deep in the sand sea nothing of the older ground shows.
            return share < 1 ? Mix(Strata(world, q, r, s, pixel, broad), dunes, share) : dunes;
        }

        // The widest bands of a world. Its bedrock and its dunes both stand on
        // them.
        readonly struct Shelf
        {
            public readonly float Elevation, Bay, Chain, Wide, Near;

            public Shelf(int world, Vector3 q, Vector3 r, Vector3 s, float pixel)
            {
                float bend = Noise(s * .000029f) - .5f;
                float continent = .62f * Noise(r * .000014f + new Vector3(81 + bend, 102, 47 + bend * .61f))
                    + .24f * Noise(q * .000046f + new Vector3(11, 27, 38)) + .14f * Noise(r * .00018f);
                Elevation = (continent - Geology(world).x) * 244;
                Bay = Chain = Wide = Near = 0;
                if (pixel >= 1080) return;
                Bay = Noise(s * .00047f) - .5f;
                Chain = Noise(r * .00115f + new Vector3(19, 37, 61) + Vector3.one * (.5f * Bay)) - .5f;
                Wide = 1 - Fade(320, 1080, pixel);
                Near = 1 - Fade(115, 430, pixel);
            }
        }

        // The order of these terms fixes every height to the last bit.
        static float Strata(int world, Vector3 q, Vector3 r, Vector3 s, float pixel, in Shelf broad)
        {
            var g = Geology(world);
            float elevation = broad.Elevation;
            if (pixel >= 1080) return Relief(q, r, s, elevation, pixel, g);
            elevation += 48 * broad.Bay * broad.Wide + 67 * broad.Chain * broad.Near;
            if (pixel >= 140) return Relief(q, r, s, elevation, pixel, g);
            float basin = Noise(s * .0042f) - .5f;
            elevation += 39 * basin * (1 - Fade(35, 140, pixel));
            if (pixel >= 42) return Relief(q, r, s, elevation, pixel, g, basin);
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
            return Relief(q, r, s, Mix(Mix(ribs, terrace, g.z), elevation, Fade(10, 42, pixel)), pixel, g, basin, ridge);
        }

        internal static bool RiverTree(int world) => ReliefMap.SurfaceRevision == 4 && ReliefMap.Covers(world);

        // Keep double precision until the cell is known, even across the
        // meridian. x is intact ground, y the standing level including draft.
        internal static Vector2 RiverTriangle(double east, double north)
        {
            int x = (int)Math.Floor(east / Spacing) * Spacing;
            int z = (int)Math.Floor(north / Spacing) * Spacing;
            float u = (float)((east - x) / Spacing), v = (float)((north - z) / Spacing);
            if (u == 0 && v == 0) return ReliefMap.RiverPoint(x, z);
            var right = ReliefMap.RiverPoint(x + Spacing, z);
            var top = ReliefMap.RiverPoint(x, z + Spacing);
            return u + v <= 1
                ? ReliefMap.RiverPoint(x, z) * (1 - u - v) + u * right + v * top
                : ReliefMap.RiverPoint(x + Spacing, z + Spacing) * (u + v - 1) + (1 - u) * top + (1 - v) * right;
        }

        public static float ChartHeight(double east, double north, float footprint = 0)
        {
            if (!RiverTree(World)) return Height(east, north, footprint);
            var column = RiverTriangle(east, north);
            if (footprint > Spacing && column.y == 0) return Height(east, north, footprint);
            float dx = 0, dz = 0;
            float ground = column.x + ImpactField.Contact(World, east, north, ref dx, ref dz);
            return GroundLedger.Top(east, north, ground);
        }

        public static float Waterline(double east, double north)
        {
#if UNITY_EDITOR
            if (Freshwater.Water(east,north,out float level)) return level;
#endif
            return RiverLevel(World, east, north);
        }

        internal const int RiverEast = -49972, RiverNorth = 37708;
        internal static bool RiverArea(int world, double east, double north, int side = 0) =>
            RiverTree(world) || ReliefMap.Revision == 3 && world == 0 &&
            east + side >= RiverEast - 360 && east <= RiverEast + 416 &&
            north + side >= RiverNorth - 120 && north <= RiverNorth + 420 && ReliefMap.Covers(world);

        internal static float RiverLevel(int world, double east, double north)
        {
            // Groundwork uploads these same vertices to SeaBed. Interpolate
            // across the collision diagonal, including on the steep chute.
            if (!RiverArea(world, east, north)) return 0;
            if (ReliefMap.SurfaceRevision == 4)
            {
                float stage = RiverTriangle(east, north).y;
                return ReliefMap.Cascade(east,north,out var falls) ? falls.Stage(east,north,stage) : stage;
            }
            double x = east - RiverEast, z = north - RiverNorth;
            float i = (float)(Math.Floor(x / Spacing) * Spacing);
            float j = (float)(Math.Floor(z / Spacing) * Spacing);
            float u = (float)(x - i) / Spacing, v = (float)(z - j) / Spacing;
            if (u == 0 && v == 0) return Heliopause.Relief.RiverVertex(i, j);
            float right = Heliopause.Relief.RiverVertex(i + Spacing, j);
            float top = Heliopause.Relief.RiverVertex(i, j + Spacing);
            return u + v < 1
                ? Heliopause.Relief.RiverVertex(i, j) * (1 - u - v) + right * u + top * v
                : Heliopause.Relief.RiverVertex(i + Spacing, j + Spacing) * (u + v - 1) + right * (1 - v) + top * (1 - u);
        }

        internal delegate bool HeightProbe(double east, double north, out float ground);
        internal static HeightProbe FloorProbe;
        internal static Func<double, double, float, bool> RockProbe;
        // Fills in the rocks within reach, as metres east, metres north and
        // radius from the place asked for. Returns how many there are.
        internal static Func<double, double, float, UnityEngine.Vector3[], int> RockSurvey;
        internal static Func<double, double, Vector2> CoastProbe;

        // Metres to the nearest waterline, positive over water, and the share
        // of a full ocean that the wind has to raise waves here.
        internal static Vector2 Coast(double east, double north) =>
            CoastProbe?.Invoke(east, north) ?? Shoreline.Open;

        public static bool OverlapsRock(double east, double north, float radius) =>
            RockProbe != null && RockProbe(east, north, radius);

        // Main thread, for roots on streamed land. Loose stones never block a boot or a home.
        internal static bool OverlapsLooseStone(double east, double north, float radius) =>
            GroundJudge.Islands != null && GroundJudge.Islands.OverlapsLooseStone(east, north, radius);

        // Main thread, for occasional placement checks without a streamed scene.
        // Claims, impacts and dug ground all refer to the active flight.
        public static bool OverlapsRock(int world, double east, double north, float radius)
        {
            if ((uint)world >= WorldCount) throw new ArgumentOutOfRangeException(nameof(world));
            if (!double.IsFinite(east) || !double.IsFinite(north) || !float.IsFinite(radius) || radius < 0)
                throw new ArgumentException("Rock placement needs finite coordinates and a non-negative radius.");
            return IslandStream.GeneratedOverlap(world, east, north, radius);
        }

        public static bool TryFloor(double east, double north, out float ground)
        {
            ground = 0;
            return FloorProbe != null && FloorProbe(east, north, out ground);
        }

        // Prefer the published triangles during a sweep. At a streaming
        // boundary the analytical triangle split and crater cuts agree.
        public static bool TryGround(double east, double north, out float elevation)
        {
            if (!TryFloor(east, north, out elevation))
            {
                if (!TryLand(east, north, out float deck, out _)) return false;
                elevation = deck + LandingGear.Feet[0].y;
            }
            return elevation >= RiverLevel(World, east, north) - OpenOcean.Draft || DryPit(east, north);
        }

        // The seabed and a gallery beneath it share a column. Only a cut
        // through the surface opens that column, so also ask about the roof
        // at the sample height. Leave the water above the roof untouched.
        internal static bool DryAt(double east, float height, double north) =>
            DryPit(east, north) || GroundLedger.Cover(east, height, north) > 0;

        // Dry land that a hull or a tool has opened. The sea cannot run through
        // solid ground, so the hole does not fill, however deep it goes.
        // A tool can leave a tunnel below a roof. The hole of a hull is open, and
        // waves still wash one whose floor lies above the water.
        internal static bool DryPit(double east, double north)
        {
            float level = Waterline(east, north) - OpenOcean.Draft;
            if (!GroundLedger.Open(east, north))
            {
                if (ImpactField.Count == 0 || !ImpactField.Intersects(east - 1, north - 1, east + 1, north + 1)) return false;
                if (TryFloor(east, north, out float floor) && floor >= level) return false;
            }
            return (RiverTree(World) ? RiverTriangle(east, north).x : IntactHeight(east, north)) > level;
        }

        public static bool TryLand(double east, double north, out float deck, out Vector3 normal) =>
            TryLand(World, east, north, out deck, out normal);

        internal static bool TryLand(int world, double east, double north, out float deck, out Vector3 normal)
        {
            deck = 0;
            normal = Vector3.up;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            double x = Math.Floor(east / Spacing) * Spacing;
            double z = Math.Floor(north / Spacing) * Spacing;
            float u = (float)((east - x) / Spacing), v = (float)((north - z) / Spacing);
            float right = IntactHeight(world, x + Spacing, z, 0), top = IntactHeight(world, x, z + Spacing, 0);
            float dx, dz, y;
            // Match the triangle split used by IslandStream, including contact normals.
            if (u + v <= 1)
            {
                float origin = IntactHeight(world, x, z, 0);
                dx = right - origin;
                dz = top - origin;
                y = origin + u * dx + v * dz;
            }
            else
            {
                float end = IntactHeight(world, x + Spacing, z + Spacing, 0);
                dx = end - top;
                dz = end - right;
                y = end + (u - 1) * dx + (v - 1) * dz;
            }
            // The sea cannot run through solid ground, so a hole inland stays dry
            // however deep it is.
            float intact = y;
            y += ImpactField.Contact(world, east, north, ref dx, ref dz);
            if (Math.Max(y, intact) < RiverLevel(world, east, north) - OpenOcean.Draft) return false;
            if (GroundLedger.Open(world, east, north))
            {
                const float Reach = .4f;
                float Dug(double e, double n) => GroundLedger.Top(world, e, n, y);
                dx = (Dug(east + Reach, north) - Dug(east - Reach, north)) * Spacing / (2 * Reach);
                dz = (Dug(east, north + Reach) - Dug(east, north - Reach)) * Spacing / (2 * Reach);
                y = Dug(east, north);
            }
            deck = y - LandingGear.Feet[0].y;
            normal = new Vector3(-dx, Spacing, -dz).normalized;
            return true;
        }
    }
}
