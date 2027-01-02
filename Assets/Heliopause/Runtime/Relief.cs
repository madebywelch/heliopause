using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // One cell of the baked map, as the shaders read it too.
    struct ReliefNode { public float x, y, z, height; public uint width, pack, next; }

    // Vesper's landform. Relief.hlsl holds the same text and explains it.
    // Every height follows from the shipped map and the place alone, so all
    // machines stand on the same ground without exchanging it.
    [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
    struct Relief : IJobParallelFor
    {
        internal struct Place { public int3 cell; public float3 f; }
        // Standing is the water of a river here, zero where only the sea can stand.
        // It counts like OceanWorld.Waterline, so the surface lies Draft below it.
        internal struct Terrain { public float height, floor, flow, cut, standing; }
        struct River { public float level, keep, sum, edge, depth, floodplain, cutBank; public int cascade; }
        struct Chart { public float height, local, moist; public float3 slope; }

        internal const int N = 512, G = 6, M = N + 2 * G;
        internal const float Drowned = 100;
        const float ValleyWidth = .30f, ValleyCrest = .75f, ValleyRise = .70f, LeastRise = 60;
        const float HillHeight = 340;
        const float RiverWidth = 3.2f, Meander = .16f;
        const float Tau = 6.28318531f;
        const uint X = 1597334677u, Y = 3812015801u, Z = 2798796415u;

        [ReadOnly] internal NativeArray<ReliefNode> nodes;
        [ReadOnly] internal NativeArray<RiverFalls> falls;
        [ReadOnly] internal NativeArray<uint> apron;
        [ReadOnly] internal NativeArray<float2> columns;
        [ReadOnly] internal NativeArray<double2> points; // east and north arc metres
        [WriteOnly] internal NativeArray<Terrain> ground;
#if UNITY_EDITOR
        internal double3 reach;
#endif
        internal int revision;
        internal float4 domain;
        internal float mean;
        internal float radius, cell, width; // of the baked planet, of one map cell, of a sample

        public void Execute(int i)
        {
            ground[i] = Read(points[i].x, points[i].y);
        }

        // Workers, the flight thread and the tiled job all use the same Burst
        // trigonometry. Managed math alone differed by fractions of a millimetre.
        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        internal static void Point(ref Relief source, double east, double north, out Terrain sample) =>
            sample = source.Read(east, north);

        readonly Terrain Read(double east, double north)
        {
            double lat = east / radius, lon = north / radius, c = cos(lat);
            var sample = Survey(double3(sin(lat), c * cos(lon), c * sin(lon)), width);
            if (revision == 3)
                sample.height = Terraces((float)east, (float)(north - ReliefMap.Turn * radius), width, sample.height, sample.flow);
#if UNITY_EDITOR
            if (reach.y != 0)
            {
                float x = (float)(east - reach.x), z = (float)(north - reach.z);
                float edge = max(abs(x), abs(z));
                if (edge < 48)
                    sample.height = lerp((float)reach.y + Freshwater.Bed(x,z), sample.height, smoothstep(34,48,edge));
            }
#endif
            return sample;
        }

        static float Ease(float a, float b, float x) { x = saturate((x - a) / (b - a)); return x * x * (3 - 2 * x); }
        // Terraces (Tools/Relief/terraces.py)
        // Perpendicular and along-stream distances in metres. A resistant
        // layer makes a narrow bank above the gravel shelf on the inside bend.
        static float Reach(float h, float across, float stage, float depth, float shelf, float strength)
        {
            float d = abs(across);
            float gravel = Ease(2, 6, d);
            float bank = Ease(6, 19, d) + 2.7f * Ease(11, 16, d) * shelf;
            float bed = stage - depth + (depth + .25f) * gravel + bank;
            return lerp(h, bed, strength * Ease(44, 15, d));
        }

        static float Bench(float x, float z)
        {
            // A gently dipping lava sheet. Two scales of jointing break
            // the rim, without a second noise lattice per terrain sample.
            return sin(.039f * x + .022f * z) + .48f * sin(.084f * z - .057f * x);
        }

        static float Bay(float x, float z, float h, float rock)
        {
            // The saddle runs northeast to submerged ground at (+1100,+400).
            float axis = -100 + 510 * Ease(538, 1140, x);
            float width = 95 + 33 * Ease(500, 900, x) + 8 * rock;
            float dy = abs(z - axis);
            float shore = max(410 - x + .004f * dy * dy + 3 * rock, dy - width);
            float beach = max(-8, .078f * shore);
            h = lerp(h, min(h, beach), Ease(58, 18, shore) * Ease(1270, 1100, x));
            // Two remnants at the ends of the beach.
            float cap = min(length(float2(x - 400, z - 24)), length(float2(x - 445, z + 222)));
            return h + (8 + rock) * Ease(44, 21, cap + 4 * rock);
        }

        // The bed and the standing water atlas use the same two long profiles.
        static float2 Headwater(float x)
        {
            float u = clamp(x, -350.0f, 94.0f);
            float stage = 20 + (94 - u) / 94 + max(0, -u) * .01079f
                + max(0, -140 - u) * .07381f + max(0, -245 - u) * .13333f;
            float axis = 160 - .5f * u + max(0, -140 - u) / 6 + max(0, -245 - u) * .286f
                + 4 * sin(.055f * u) * Ease(18, 48, abs(u));
            return float2(stage, axis);
        }

        static float2 Outlet(float x)
        {
            float v = clamp(x, 117.0f, 410.0f) - 117;
            float way = 45 - .548f * v - .041f * max(0, v - 73) + .21f * max(0, v - 168)
                + 4 * sin(.085f * v) * Ease(0, 30, v);
            float level = 12.5f - .048f * v - .0046f * max(0, v - 73)
                + .0126f * max(0, v - 168) + .02f * max(0, v - 243);
            return float2(level, way);
        }

        static float Tributary(float x, float z, float h, float rock)
        {
            float2 headwaterProfile = Headwater(x);
            float stage = headwaterProfile.x, axis = headwaterProfile.y;
            float across = (z - axis) * .89f;
            float reach = Ease(-384, -350, x) * Ease(132, 94, x);
            float ford = Ease(29, 9, abs(x));
            // Lift the backing ridge before cutting the bed. At the ford
            // the gravel ramps climb 45 cm over ten metres.
            float ridge = stage + 4 + 2 * rock + 3 * Ease(10, 47, across);
            h = lerp(h, max(h, ridge), reach * Ease(92, 23, abs(across)));
            h = Reach(h, across, stage, .62f, saturate(.5f + .45f * rock), reach);
            h = lerp(h, stage - .2f + .06f * max(0, abs(across) - 3), ford * Ease(36, 20, abs(across)));

            // The break turns across the flow. Keep both shoulders high
            // while the channel turns south and drops onto the plunge floor.
            float lip = 106 + .13f * (x - 94) + 2 * rock;
            float wall = Ease(lip - 4, lip + 3, z);
            float span = Ease(72, 40, abs(x - 97)) * Ease(58, 31, abs(z - lip));
            float toe = 13.6f + .55f * rock;
            float face = toe + wall * (10 + 1.2f * rock);
            h = lerp(h, face, span * Ease(132, 116, z));
            // Keep the upstream bed open through the western shoulder.
            float notch = Ease(11, 2, abs(across)) * Ease(43, 60, x) * Ease(101, 94, x);
            h = min(h, lerp(h, stage - .62f, notch));
            float drop = Ease(102, 110, z);
            float run = Ease(65, 83, z) * Ease(128, 112, z);
            float chute = x - 94 + 1.6f * sin(.12f * (z - 110));
            h = lerp(h, 11.9f + 7.6f * drop, run * Ease(10, 2, abs(chute)));

            // Scour below the fall. Lower the western approach into the
            // hollow so the upper bank does not hide the pool from the ramp.
            float basin = length(float2((x - 89) / 28, (z - 54) / 32));
            float bowl = 9.5f + 3 * Ease(.06f, 1, basin) + 1.55f * max(0, basin - 1);
            h = lerp(h, bowl, Ease(1.83f, 1.05f, basin) * Ease(98, 80, z));

            // The outlet steepens over ribs then fans out at the tidal end.
            float2 outletProfile = Outlet(x);
            float level = outletProfile.x, way = outletProfile.y;
            float wet = Ease(105, 117, x) * Ease(436, 410, x);
            return Reach(h, (z - way) * .87f, level, .76f, saturate(.5f - .45f * rock), wet);
        }

        static float Clearing(float h, float x, float z, float datum)
        {
            float edge = max(abs(x) - 14, abs(z) - 30);
            return lerp(h, datum - .012f * x + .008f * z, Ease(28, 0, edge));
        }

        static float Terraces(float east, float north, float px, float original, float flow)
        {
            float x = east + 49972, z = north - 37708;
            float extent = max(abs(x), abs(z));
            if (extent >= 5000 || px >= 256) return original;

            // First 10 km square. Differential erosion along dipping beds
            // leaves ledges and hollows above the active floodplain.
            float rock = Bench(x, z);
            float layer = (original + 1.7f * rock + .014f * x) / 7;
            float t = layer - floor(layer);
            float cut = 5.8f * (Ease(.32f, .68f, t) - t);
            float weight = Ease(5000, 4500, extent) * Ease(18, 39, original) * (1 - saturate(2 * flow));
            weight *= Ease(66, 115, length(float2(x + 9, z - 374)));
            weight *= Ease(90, 170, length(float2(x + 1561, z - 2146)));
            float h = original + weight * Keep(px, 52) * (cut + 1.5f * rock);
            if (x > 330 && x < 1270) h = Bay(x, z, h, rock);
            if (extent < 600)
            {
                h = Tributary(x, z, h, rock);
                h = Clearing(h, x + 52, z, 17);
                h = Clearing(h, x + 104, z + 16, 18);
                h = Clearing(h, x + 48, z + 96, 19);
                h = Clearing(h, x, z + 104, 19);
                // Keep the surveyed home turf and the iron walk intact.
                h = lerp(h, original, Ease(39, 17, abs(x)) * Ease(58, 31, abs(z)));
                h = lerp(h, original, Ease(25, 11, length(float2(x - 23, z - 55))));
                float plot = max(abs(x - 24) - 8, abs(z + 10) - 9);
                h = lerp(h, 16.3f - .015f * (x - 24), Ease(9, 0, plot));
            }
            return lerp(original, h, Ease(256, 48, px));
        }
        // End terraces

        // At a contact vertex, in the same coordinates as Tributary. Carry
        // the surface a triangle past the wet edge so the bed clips the bank.
        // Zero is open ocean, whose rendered surface already includes draft.
        internal static float RiverVertex(float x, float z)
        {
            if (z >= 96 && x >= -356 && x <= 100)
            {
                float2 upper = Headwater(x);
                if (z >= 112 && abs(z - upper.y) <= 10 + 4 * Ease(29, 9, abs(x)))
                    return upper.x + OpenOcean.Draft;
                if (abs(x - 94) <= 8 && z <= 112)
                    return 13 + 7 * Ease(102, 110, z) + OpenOcean.Draft;
            }
            if (z >= 80 && z <= 100 && abs(x - 94) <= 8)
                return 12.5f + .5f * Ease(80, 100, z) + OpenOcean.Draft;
            if (x >= 116 && x < 412)
            {
                float2 lower = Outlet(x);
                if (abs(z - lower.y) <= 10)
                    return max(0, lower.x + OpenOcean.Draft) * Ease(412, 404, x);
            }
            if (length(float2((x - 89) / 28, (z - 54) / 32)) <= 1.23f)
                return 12.5f + OpenOcean.Draft;
            return 0;
        }

        // Tangents on either side of the pond. The western shelf is still.
        internal static float2 RiverFlow(float x, float z)
        {
            if (z >= 112 && x < 92)
            {
                float a = Headwater(x - .5f).y, b = Headwater(x + .5f).y;
                return normalize(float2(1, b - a)) * lerp(.4f, 1.4f, Ease(10, 80, abs(x)));
            }
            if (z > 80) return float2(0, -1.4f * Ease(80, 102, z));
            if (x < 117) return float2(.5f, -.24f) * Ease(94, 117, x);
            float left = Outlet(x - .5f).y, right = Outlet(x + .5f).y;
            return normalize(float2(1, right - left)) * lerp(.55f, 1.1f, Ease(117, 150, x)) * Ease(412, 360, x);
        }

        static float Keep(float px, float wave) => 1 - Ease(.22f, .55f, px / wave);
        static uint Mix32(uint h) { h = (h ^ (h >> 16)) * 0x7feb352du; h = (h ^ (h >> 15)) * 0x846ca68bu; return h ^ (h >> 16); }
        static float Unit(uint h) => (Mix32(h) >> 8) * (1.0f / 16777216.0f);
        static uint Key(int3 c, uint salt) => (uint)c.x * X + (uint)c.y * Y + (uint)c.z * Z + salt * 0x9e3779b9u;

        static Place Move(Place p, float3 d)
        {
            p.f += d;
            float3 k = floor(p.f * (1.0f / 1024));
            p.cell += int3(k);
            p.f -= k * 1024;
            return p;
        }

        static void Lattice(in Place p, int level, uint salt, out int3 c, out float3 f)
        {
            if (level < 0)
            {
                int s = -level;
                c = p.cell >> s;
                f = (float3(p.cell - c * (1 << s)) + p.f * (1.0f / 1024)) / (1 << s);
            }
            else
            {
                int s = 1 << level;
                float3 q = p.f * (s * (1.0f / 1024)), k = floor(q);
                c = p.cell * s + int3(k);
                f = q - k;
            }
            f += float3((salt * 37u) & 63u, (salt * 23u) & 63u, (salt * 47u) & 63u) * (1.0f / 64);
            float3 w = floor(f);
            c += int3(w);
            f -= w;
        }

        static float3 Edge(uint k)
        {
            float a = (k & 1u) != 0 ? -1 : 1, b = (k & 2u) != 0 ? -1 : 1;
            if (k < 4u || (k >> 1) == 6u) return float3(a, k < 4u ? b : 1, 0);
            if (k < 8u) return float3(a, 0, b);
            return k < 12u ? float3(0, a, b) : float3(0, -1, a);
        }

        static float4 Swell(in Place p, int level, uint salt)
        {
            Lattice(p, level, salt, out int3 c, out float3 f);
            float3 u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
            uint k = Key(c, salt);
            float4 r = 0;
            for (uint i = 0; i < 8; i++)
            {
                uint x = i & 1, y = (i >> 1) & 1, z = i >> 2;
                float3 e = Edge(Mix32(k + x * X + y * Y + z * Z) >> 28);
                float v = dot(e, f - float3(x, y, z));
                float a = x != 0 ? u.x : 1 - u.x, b = y != 0 ? u.y : 1 - u.y, d = z != 0 ? u.z : 1 - u.z;
                float da = x != 0 ? du.x : -du.x, db = y != 0 ? du.y : -du.y, dd = z != 0 ? du.z : -du.z;
                r += float4(e * (a * b * d) + v * float3(da * b * d, a * db * d, a * b * dd), v * a * b * d);
            }
            return r;
        }

        static float3 Drift(in Place p, int level, uint salt)
        {
            Lattice(p, level, salt, out int3 c, out float3 f);
            float3 u = f * f * f * (f * (f * 6 - 15) + 10), r = 0;
            uint k = Key(c, salt);
            for (uint i = 0; i < 8; i++)
            {
                uint x = i & 1, y = (i >> 1) & 1, z = i >> 2;
                uint h = Mix32(k + x * X + y * Y + z * Z);
                float3 d = f - float3(x, y, z);
                float w = (x != 0 ? u.x : 1 - u.x) * (y != 0 ? u.y : 1 - u.y) * (z != 0 ? u.z : 1 - u.z);
                r += w * float3(dot(Edge(h >> 28), d), dot(Edge((h >> 24) & 15u), d), dot(Edge((h >> 20) & 15u), d));
            }
            return r;
        }

        static int CubeFace(float3 n)
        {
            float3 a = abs(n);
            return a.x >= a.y && a.x >= a.z ? (n.x > 0 ? 0 : 1) : a.y >= a.z ? (n.y > 0 ? 2 : 3) : (n.z > 0 ? 4 : 5);
        }

        static float3 CubeUV(int face, float3 n)
        {
            float3 q = face < 2 ? float3(n.y, n.z, abs(n.x)) : face < 4 ? float3(n.x, n.z, abs(n.y)) : float3(n.x, n.y, abs(n.z));
            return float3(atan(q.x / q.z) * 1.27323954f, atan(q.y / q.z) * 1.27323954f, q.z);
        }

        readonly uint NodeAt(int face, int i, int j) => apron[(face * M + j + G) * M + i + G];

        readonly float Column(float guess, int ca, float fa, int cm, float fm, out int near)
        {
            near = clamp((int)floor(guess + .5f), -G, N + G - 1);
            float2 t = columns[near + G];
            float a = (float)ca * 1024 + fa, m = (float)cm * 1024 + fm;
            float rest = ((float)ca - t.x * (float)cm) * 1024 + (fa - t.x * fm) - t.y * m;
            return atan(rest / (m + (t.x + t.y) * a)) * (N * .636619772f);
        }

        readonly Chart ReadChart(Place p)
        {
            float3 n = normalize(float3(p.cell) * 1024 + p.f);
            Chart o = default;
            float band = 6.0f / N, sum = 0;
            float3 a = abs(n);
            float peak = max(a.x, max(a.y, a.z));
            for (int axis = 0; axis < 3; axis++)
            {
                float m = axis == 0 ? a.x : axis == 1 ? a.y : a.z, along = axis == 0 ? n.x : axis == 1 ? n.y : n.z;
                if (m < peak * .97f) continue;
                int face = axis * 2 + (along > 0 ? 0 : 1);
                float3 q = CubeUV(face, n);
                if (max(abs(q.x), abs(q.y)) >= 1 + band) continue;
                float w = Ease(0, 1, (1 + band - abs(q.x)) / (2 * band)) * Ease(0, 1, (1 + band - abs(q.y)) / (2 * band));
                int side = along > 0 ? 1 : -1;
                int cm = side * (axis == 0 ? p.cell.x : axis == 1 ? p.cell.y : p.cell.z);
                float fm = side * (axis == 0 ? p.f.x : axis == 1 ? p.f.y : p.f.z);
                float s = Column((q.x + 1) * .5f * N - .5f, axis == 0 ? p.cell.y : p.cell.x, axis == 0 ? p.f.y : p.f.x, cm, fm, out int i);
                float t = Column((q.y + 1) * .5f * N - .5f, axis == 2 ? p.cell.y : p.cell.z, axis == 2 ? p.f.y : p.f.z, cm, fm, out int j);
                if (s < 0) { s += 1; i--; }
                if (t < 0) { t += 1; j--; }
                float s1 = 1 - s, t1 = 1 - t;
                float4 wx = float4(s1 * s1 * s1, 3 * s * s * s - 6 * s * s + 4, -3 * s * s * s + 3 * s * s + 3 * s + 1, s * s * s) / 6;
                float4 wy = float4(t1 * t1 * t1, 3 * t * t * t - 6 * t * t + 4, -3 * t * t * t + 3 * t * t + 3 * t + 1, t * t * t) / 6;
                float4 dx = float4(-s1 * s1, 3 * s * s - 4 * s, -3 * s * s + 2 * s + 1, s * s) * .5f;
                float4 dy = float4(-t1 * t1, 3 * t * t - 4 * t, -3 * t * t + 2 * t + 1, t * t) * .5f;
                float h = 0, l = 0, e = 0, hu = 0, hv = 0;
                for (int b = 0; b < 4; b++)
                for (int c = 0; c < 4; c++)
                {
                    ReliefNode node = nodes[(int)NodeAt(face, i - 1 + c, j - 1 + b)];
                    float v = wx[c] * wy[b];
                    h += v * node.height; hu += dx[c] * wy[b] * node.height; hv += wx[c] * dy[b] * node.height;
                    l += v * (node.pack & 65535u) * .125f; e += v * (node.next >> 24) * (1.0f / 255);
                }
                float A = axis == 0 ? n.y : n.x, B = axis == 2 ? n.y : n.z, k = N * .636619772f / radius;
                float ga = hu * k * m / (m * m + A * A), gb = hv * k * m / (m * m + B * B);
                float gm = -(hu * k * A / (m * m + A * A) + hv * k * B / (m * m + B * B)) * (along > 0 ? 1 : -1);
                o.slope += w * (axis == 0 ? float3(gm, ga, gb) : axis == 1 ? float3(ga, gm, gb) : float3(ga, gb, gm));
                o.height += w * h; o.local += w * l; o.moist += w * e; sum += w;
            }
            o.height /= sum; o.local /= sum; o.moist /= sum;
            o.slope /= sum;
            o.slope -= n * dot(o.slope, n);
            return o;
        }

        static Place Channel(Place p, float3 n, float px, float cell, int revision, out float3 wander)
        {
            wander = (Drift(p, -3, 20) + .5f * Drift(p, -2, 21)) * (1.0f / 1.75f);
            if (px < 900) wander += Drift(p, -1, 22) * (.25f / 1.75f) * Keep(px, 2048);
            wander *= cell * 2.2f * Meander;
            // Bend the whole fork in one field so adjoining reaches still
            // meet. Keep the 512 m turns through the flight rings.
            if (revision == 4 && px < 282)
                wander += Drift(p, 1, 23) * (132 * Keep(px, 512));
            wander -= n * dot(wander, n);
            return Move(p, wander);
        }

        // Invert the same two displacements when locating a baked channel on foot.
        internal static double3 ChannelPoint(double3 up, double radius, int revision)
        {
            double3 q = up * radius, whole = floor(q / 1024);
            Place p = new Place { cell = int3(whole), f = float3(q - whole * 1024) };
            p = Channel(Move(p, Coastline(p, OceanWorld.Spacing)), float3(up), OceanWorld.Spacing,
                (float)(radius * PI_DBL / (2 * N)), revision, out _);
            return double3(p.cell) * 1024 + p.f;
        }

        // The bend moves the sample toward the straight reach, so the river
        // bulges the other way. Spread gravel on the inside and cut a short,
        // high bank on the outside. Keep a low shelf beyond both banks.
        static void RiverMargin(float3 e, float3 wander, float d, float W, float level, float z, float px,
            ref float rim, ref float inlet, ref float clear)
        {
            float edge = d - W;
            clear = min(clear, Ease(0, 5, edge));
            float span = 24 + min(96, level);
            if (edge >= span * 2) return;
            float outside = Ease(-180, 180, -dot(e, wander) / d);
            float strength = Ease(2, 14, W) * Keep(px, span);
            float shelf = Ease(0, lerp(22, 6, outside), edge) * (.35f + 1.9f * outside);
            rim = max(rim, strength * shelf * Ease(span * 2, span, edge));
            // Widen only the submerged part of a valley, tapering to zero
            // at its tidal head. The channel itself keeps its baked depth.
            float tide = Ease(Drowned, Drowned - 9, z) * Ease(Drowned - 36, Drowned - 12, z);
            inlet = max(inlet, tide * strength * Ease(span * 2, 0, edge));
        }

        // Undo the bake's turn before entering Habitat's seeded sphere.
        // Use this sample's valley floor, never the cached finished terrain.
        readonly float4 Country(Place p, float ground, float valley)
        {
            float3 v = float3(p.cell) * 1024 + p.f;
            float sn = (float)sin(ReliefMap.Turn), cs = (float)cos(ReliefMap.Turn);
            float3 site = float3(v.x, v.y * cs + v.z * sn - radius, v.z * cs - v.y * sn);
            float3 q = site * domain.w + domain.xyz;
            var r = OceanWorld.RotateBand(q);
            float rise = ground <= 10 ? ground : OceanWorld.Life(ground - valley);
            var b = Habitat.Country(site, q, r, rise, true, out var climate, out _);
            var zone = new ThermalZone(mean, site.x / radius, WorldClimate.Field(q, r, climate), ground);
            float4 mix = float4(b.Heath, b.Meadow, b.Woodland, b.Marsh) * (1 - zone.Frost - zone.Heat);
            // Resistance, joint relief at 64 m, hummocks at 16 m, hollow depth.
            return mix.x * float4(1.18f, 1.30f, .23f, 1.20f)  // heath
                 + mix.y * float4(.46f, .48f, .08f, .85f)    // meadow
                 + mix.z * float4(.80f, .95f, .48f, 1.55f)   // woodland
                 + mix.w * float4(.18f, .34f, .34f, 2.65f)   // marsh
                 + zone.Frost * float4(1.04f, .72f, .65f, 1.90f)
                 + zone.Heat * float4(1.22f, .38f, .04f, .42f);
        }

        readonly float Beds(Place p, float h, float grade, float hard, float moist, float rill, ref Terrain s, float px)
        {
            float keep = Keep(px, 96) * Ease(Drowned - 6, Drowned + 8, h);
            if (keep <= 0) return h;
            float4 bed = Country(p, h - Drowned, max(0, s.floor - Drowned));
            float fold = Swell(p, 2, 193u).w;
            float joint = Swell(p, 4, 194u).w * Keep(px, 48);
            float grain = Swell(p, 6, 195u).w * Keep(px, 16);
            // Half a kilometre of cut and stepped ground, then a stretch left
            // smooth enough to land, build and drive on.
            float worn = Ease(-.30f, .10f, Swell(p, 1, 199u).w), fine = Keep(px, 48);

            // Rain runs off in gullies some 95 m apart: a floor one can walk up,
            // steep sides and a low rim. Gullies() has already found where they run.
            float run = rill + .45f * joint + .3f * fold;
            float side = Ease(.12f, .72f, run);
            float gully = worn * fine * Ease(.03f, .11f, grade) * (1 - .6f * Ease(.7f, 1.2f, grade))
                * (.55f + .4f * bed.y) * lerp(.65f, 1, moist) * (1 - saturate(2 * s.flow));
            h += keep * gully * (.9f * Ease(-.45f, .05f, run) * (1 - side) - 5.2f * side);

            // Old flood levels: a bank wherever the fold passes one of three marks,
            // with level ground above and below it.
            float mark = fold + .32f * joint;
            float bench = Ease(-.25f, -.18f, mark) + Ease(-.035f, .035f, mark) + Ease(.18f, .25f, mark) - 1.5f;
            h += keep * fine * lerp(.55f, 1, worn) * min(1, 1.2f * bed.w) * 3.4f * bench
                * (1 - .7f * Ease(.3f, .7f, grade)) * (1 - saturate(2 * s.flow));

            // Concentrate part of each folded 64 m rise into one face. Both
            // ramps end flat, so the residual and its slope match across beds
            // even when the next layer has a different centre and thickness.
            float strata = h + 18 * fold + 2 * joint;
            float band = floor(strata / 64);
            uint key = unchecked((uint)(int)band) << 3;
            float level = strata - 64 * band;
            float centre = lerp(28, 36, Unit(key ^ 195u));
            // Five or more 4 m cells across the face on a uniform slope.
            // Broaden on the 8 and 16 m rings, then fade under-resolved beds.
            float span = max(lerp(10, 15, Unit(key ^ 196u)), 1.25f * px);
            float width = clamp(grade * span, 4, 24);
            float face = Ease(centre - width, centre + width, level);
            float talus = Ease(max(0, centre - width - 16), centre, level);
            float profile = lerp(face, talus, .16f) - level / 64;

            // Hard country retains caps between rain cuts. Let the cuts
            // deepen through the shelves and give the river its whole floor.
            float mountain = Ease(.08f, .31f, grade) * (1 - saturate(2 * s.flow));
            float rock = lerp(.58f, .94f, hard) * saturate(.48f + .52f * bed.x);
            float cap = 64 * rock * profile;
            float incision = side * saturate(gully);
            float ledge = mountain * Keep(px * grade, 48)
                * (cap - incision * (12 + .8f * max(0, cap)));
            float slope = Ease(.025f, .16f, grade);
            float damp = (1 - slope) * (1 - saturate(2 * s.flow)) * Ease(.15f, .75f, moist);
            float hollow = damp * Ease(-.04f, -.42f, fold + .45f * joint);
            // Cut ground is damp and dark, and shrubs take shelter in it.
            s.cut = min(s.cut, -keep * max(.8f * side * min(1, gully), .6f * hollow));
            return h + keep * (ledge + bed.y * (.35f + hard) * joint + bed.z * grain - bed.w * hollow);
        }

        // Half the open water of a small channel, as Join and the pockets leave it.
        internal static float OpenWidth(float W) => clamp(W * saturate((W - 8) * (1.0f / 22)), 12.0f, 60.0f);

        // A small river turns to either side about once in ten widths and swings two
        // widths across (Leopold and Wolman, River Channel Patterns), so its bends grow
        // with it from a to b, its open halves at both ends. Metres off the straight
        // reach toward cross(up, flow), the slope of that line, and how hard it turns.
        // Nothing at the baked junctions or on large rivers.
        internal static float Swing(uint t, float u, float span, float a, float b, float W, out float slope, out float turn)
        {
            float wide = lerp(a, b, u);
            float grow = max(0, b / a - 1) + .01f, start = Tau * Unit(t ^ 14326u);
            float x = Tau * span * log(1 + grow * u) / (20 * a * grow);
            float phase = x + start + .9f * sin(.31f * x + 2 * start);
            float ease = Ease(50, 34, W) * Ease(0, 12 * wide, min(u, 1 - u) * span);
            float size = 2.1f * wide * ease * (.8f + .2f * sin(.43f * x - start));
            turn = ease * sin(phase);
            slope = size * Tau / (20 * wide) * (1 + .279f * cos(.31f * x + 2 * start)) * cos(phase);
            return size * sin(phase);
        }

        // The smallest baked headwater (W = 14.7 m) carries about 9 m of
        // open water across the 4 m ground lattice. Full width at 30 m.
        static void Join(ref River r, float d, float W, float t, float z, float px, float cutBank)
        {
            float w = W * t, edge = d - w + 60 * (1 - saturate(4 * t));
            if (t <= 0 || edge >= 480) return;
            r.floodplain = max(r.floodplain, t * Ease(480, 160, edge) * Ease(0, 10, z - Drowned));
            if (edge >= 240) return;
            float k = exp(edge * (-1.0f / 16));
            r.cutBank += k * cutBank;
            r.level += k * z;
            r.keep += k * Keep(px, 4 * W);
            r.sum += k;
            if (d < w) r.depth = max(r.depth, t * (.06f * w + .8f) * (1 - d * d / (w * w)));
        }

        // Nothing in the bed rises above it, and nothing beside it lies lower than the
        // water for the first 32 m. The water ends 24 m past the edge, under the bank,
        // so no triangle of 4 m hangs from the river down to dry land, even where the
        // bend stretches the ground. Below the sea the banks sink away and the mouth
        // stays open.
        static float Carve(River r, float h, float land, float coast)
        {
            float z = r.level / r.sum, e = r.edge, over = max(0, e - 32), under = max(0, Drowned - z);
            float bank = e < 0 ? .5f * e : .6f * Ease(0, 6, e) - over * (.1f + .002f * over);
            // Where the valley falls away below a raised channel, carry the bank
            // into the low side and return to the natural slope at the Join limit.
            if (e > 32) bank = max(bank, lerp(h - z, .6f, Ease(240, 32, e) * Ease(0, 10, z - Drowned)));
            float roof = e < 0 ? -r.depth : e * (.3f + .02f * e) + under * Ease(0, 10, e);
            // A low point bar opposite a steep cut bank. Use the same
            // confluence weights as the water and rejoin the terrace inland.
            if (e > 0 && e < 32)
            {
                float side = r.cutBank / r.sum;
                float bar = Ease(0, -.8f, side) * Ease(24, 10, e);
                float cut = Ease(0, .85f, side) * Ease(32, 12, e);
                bank = lerp(bank, .55f * Ease(0, 12, e), bar) + 2 * cut * Ease(0, 5, e);
                roof = lerp(roof, .085f * e, bar) + 2 * cut * Ease(0, 5, e);
            }
            // The chart can already be offshore while the river is above sea level.
            // Keep the full bank through the last water triangle, then blend back.
            land = lerp(coast, land, Ease(32, 240, e));
            return lerp(h, min(max(h, z + bank - 1.5f * under), z + roof), land * r.keep / r.sum);
        }

        readonly void Valleys(Place p, float3 n, float px, float land, ref Chart o, ref Terrain s, ref River river, out float bank, out float hold, out float away)
        {
            p = Channel(p, n, px, cell, revision, out float3 wander);
            float3 whole = float3(p.cell) * 1024, m = normalize(whole + p.f);
            int face = CubeFace(m);
            float3 q = CubeUV(face, m);
            int ci = min((int)((q.x + 1) * .5f * N), N - 1), cj = min((int)((q.y + 1) * .5f * N), N - 1);
            float ta = tan(q.x * .785398163f), tb = tan(q.y * .785398163f), tc = 1 + ta * ta + tb * tb;
            float span = cell * min((1 + ta * ta) * sqrt(1 + tb * tb), (1 + tb * tb) * sqrt(1 + ta * ta)) / tc;
            float amp = o.local, soft = 5 + .085f * amp, side = ValleyWidth * cell, damp = pow(max(o.moist, 1e-3f), .42f);
            float low = max(o.height, 0) + (LeastRise + (1.15f + .75f * ValleyCrest) * ValleyRise * amp) * Ease(-20, 240, o.height) + 2;
            float sum = 1, bed = max(o.height, 0), bottom = bed, flow = 0, wetted = 0;
            away = 4;
            float rim = 0, inlet = 0, clear = 1, channelBed = 1e9f;
            float3 slope = o.slope;
            for (int b = -2; b <= 2; b++)
            for (int a = -2; a <= 2; a++)
            {
                uint t = NodeAt(face, ci + a, cj + b);
                ReliefNode A = nodes[(int)t];
                uint down = A.next & 0xffffffu;
                if (down == t) continue;
                ReliefNode B = nodes[(int)down];
                float3 pa = float3(A.x, A.y, A.z), ab = float3(B.x, B.y, B.z) - pa, ap = (whole - pa) + p.f;
                float l2 = dot(ab, ab) + 1, u = saturate(dot(ap, ab) / l2);
                float3 e = ap - ab * u;
                e -= n * dot(e, n);
                float d = sqrt(dot(e, e)) + .01f;
                float reach = 1 - Ease(.95f, 1.19f, d / span);
                if (reach <= 0) continue;
                float ha = max(A.height, 0), hb = max(B.height, 0), v = u * u * (3 - 2 * u), z = lerp(ha, hb, v);
                float rise = LeastRise + ValleyRise * lerp((float)(A.pack >> 16), (float)(B.pack >> 16), v) * .125f;
                float size = lerp((float)(A.width & 65535u), (float)(B.width & 65535u), u) * (1.0f / 32);
                float plain = lerp((float)(A.width >> 16), (float)(B.width >> 16), u * (1.6f - .6f * u)) * (1.0f / 128);
                float W = RiverWidth * size, level = 1.1f * W + 22 * plain * saturate(90 / (rise + 25));
                if (revision == 4)
                {
                    // Move the channel and both banks onto the bends, and return to the
                    // baked valley before its sides. Square to a slanted reach the water
                    // would be too narrow, so count distance across the flow.
                    float cutBank = 0, turn = 0;
                    float open0 = OpenWidth(RiverWidth * (float)(A.width & 65535u) * (1.0f / 32));
                    float open1 = OpenWidth(RiverWidth * (float)(B.width & 65535u) * (1.0f / 32));
                    float wide = lerp(open0, open1, u), full = 3.5f * wide + 24, none = full + 8 * wide;
                    if (W < 50 && px < 282 && d < none)
                    {
                        float lengthAB = sqrt(l2), lean;
                        float shift = Swing(t, u, lengthAB, open0, open1, W, out lean, out turn);
                        float near = Ease(none, full, d) * Keep(px, 20 * wide);
                        float3 across = cross(n, ab) / lengthAB;
                        e -= across * (near * shift);
                        e *= 1 / sqrt(1 + near * lean * lean);
                        d = sqrt(dot(e, e)) + .01f;
                        turn *= near;
                        cutBank = turn * dot(e, across) / d;
                    }
                    // Cut bays and leave gravel points in channel coordinates.
                    // Scale to the wet width at headwaters and keep the centre fixed.
                    float fraction = saturate((W - 8) / 22);
                    float wetWidth = W * fraction;
                    if (wetWidth > 0 && d < W + 96 && px < 72)
                    {
                        float margin = 22 * Swell(p, 3, 196u).w * Keep(px, 128)
                            + 6 * Swell(p, 5, 197u).w * Keep(px, 32);
                        float small = Ease(50, 34, W), inside = min(d, wetWidth);
                        margin = max(small, Ease(24, 40, z - Drowned)) * clamp(margin, -20.0f, 20.0f) * saturate(inside / lerp(56, 32, small));
                        // Wide pools in the bends, narrow water on the way between them.
                        margin += small * inside * (.2f - .5f * turn * turn) * Keep(px, 128);
                        d += margin * Ease(96, 32, d - W);
                    }
                    RiverMargin(e, wander, d, W, level, z, px, ref rim, ref inlet, ref clear);
                    Join(ref river, d, W, fraction, z, px, cutBank);
                    if (px < 48 && d < 240 && t == RiverFalls.Edge(t >> 5))
                        river.cascade = (int)(t >> 5) + 1;
                }
                float r = max(0, d - level) / side, rq = sqrt(r * r + .012f), x = max(0, rq - .10954451f), dx = r / rq;
                away = min(away, r);
                float root = sqrt(sqrt(x)), fall = exp(-x * root);
                float sharp = ValleyCrest * saturate(rise / 420), tilt = 2.4375f * ValleyWidth, steep = rise * tilt / side;
                tilt /= sqrt(1 + 1.1f * steep * steep);
                float y = lerp(1 - fall + .16f * x, tilt * x, sharp), dy = lerp(1.25f * root * fall + .16f, tilt, sharp) * dx / side;
                float ch = saturate(1 - d / W), deep = z - (.06f * W + .8f) * ch * (2 - ch), over = max(0, d / span - .95f) * 1.45f;
                // At confluences an adjacent shelf can lift the weighted bed
                // above the channel. Pin its centre and ease off toward the rim.
                if (revision == 4 && ch > 0)
                    channelBed = min(channelBed, deep + 4 * (1 - ch) * (1 - ch) / ch);
                float top = revision >= 2 ? deep + rise * y + 14000 * over * over * over - soft * log(reach) : z + rise * y - (.06f * W + .8f) * ch * (2 - ch) + 14000 * over * over * over - soft * log(reach);
                float3 g = e * (rise * dy / d) + ab * ((hb - ha) / l2 * 6 * u * (1 - u));
                float wet = saturate((size * damp - 2.94f) / .93f) * Ease(3.6f, 1.15f, d / W);
                float run = Ease(1, 0, d / (46 * size + 1)) * saturate(log2(size + 1) * (1 / 5.9f));
                float k;
                if (top < low) { k = exp((top - low) / soft); sum = sum * k + 1; slope = slope * k + g; bed = bed * k + z; bottom = bottom * k + deep; flow = flow * k + run; wetted = wetted * k + wet; low = top; }
                else { k = exp((low - top) / soft); sum += k; slope += g * k; bed += z * k; bottom += deep * k; flow += run * k; wetted += wet * k; }
            }
            low -= soft * log(sum);
            // The soft minimum can sink below every bed where valleys overlap.
            // Restore their weighted floor before adding hills and gullies.
            if (revision == 4)
                low += river.floodplain * max(0, bottom / sum - low);
            o.height = lerp(o.height, low, land);
            o.slope = lerp(o.slope, slope / sum, land);
            s.floor = lerp(s.floor, bed / sum, land);
            s.flow = saturate(flow) * land;
            bank = revision >= 2 ? max(low, bottom / sum) : low;
            hold = revision >= 2 ? max(saturate(wetted), 1 - Ease(0, .06f, away)) * land : saturate(wetted) * land;
            if (revision == 4)
            {
                bank = min(bank, channelBed) + clear * rim * (1 - inlet);
                // Carry the drowned floor out beneath the valley sides.
                float flood = clear * inlet * land;
                bank = lerp(bank, min(bank, Drowned - 3), flood);
                hold = max(hold, flood);
            }
        }

        static float2 Comb(in Place p, int level, uint salt, float3 s, float firm)
        {
            Lattice(p, level, salt, out int3 c, out float3 f);
            float3 u = f * f * (3 - 2 * f);
            uint key = Key(c, salt);
            float cs = 0, sn = 0;
            for (uint i = 0; i < 8; i++)
            {
                uint x = i & 1, y = (i >> 1) & 1, z = i >> 2;
                float w = (x != 0 ? u.x : 1 - u.x) * (y != 0 ? u.y : 1 - u.y) * (z != 0 ? u.z : 1 - u.z);
                sincos(dot(f - float3(x, y, z), s) * (1.35f * Tau) + Tau * Unit(key + x * X + y * Y + z * Z), out float sa, out float ca);
                cs += w * ca; sn += w * sa;
            }
            float m = 1 / max(sqrt(cs * cs + sn * sn) + 1e-3f, firm);
            return float2(cs * m, sn * m);
        }

        static void Gullies(in Place p, float3 n, float px, float relief, float3 hill, ref float h, ref float3 g, ref float cut, ref float rill)
        {
            float s0 = length(g), gate = Ease(.012f, .36f, s0) * (1 - .25f * Ease(.8f, 1.6f, s0)), amp = 1;
            for (int o = 0; o < 7; o++)
            {
                float S = 2048.0f / (1 << o), wave = S * (1 / 1.35f), keep = Keep(px, wave);
                if (keep <= 0) break;
                if (o == 2)
                {
                    g += hill;
                    s0 = length(g);
                    gate = Ease(.012f, .36f, s0) * (1 - .25f * Ease(.8f, 1.6f, s0));
                }
                float sl = length(g);
                if (sl < 1e-4f) continue;
                float3 s = cross(n, g) / sl;
                float2 comb = Comb(p, o - 1, (uint)(40 + o), s, .35f);
                float cs = comb.x, sn = comb.y;
                if (o == 4) rill = cs;
                float a = amp * wave * .105f * gate * Ease(.03f, .38f, sl) * keep * saturate(.35f + relief);
                amp *= .74f;
                float v = .65f * cs + .35f * (1 - 2 * sqrt(max(0, .5f * (1 - cs))));
                h += a * v;
                g -= s * (sn * a * (Tau / wave) * .8f);
                cut += v * a / (wave * .115f + 1e-3f) * .5f;
            }
        }

        readonly float Ridge(in Place q, float3 up, int level, uint salt, float wide, float grain, float px, out float3 d)
        {
            float4 n = Swell(q, level, salt);
            float size = 1024.0f * (1 << -level);
            grain = min(.08f, 4 * grain);
            float v = sqrt(n.w * n.w + .0012f + grain * grain) - .0346410f, broad = sqrt(n.w * n.w + .016f), skirt = wide * 2.5f;
            float t = saturate(1 - v / wide), k = saturate(1 - v / skirt);
            d = n.xyz * (-2 * t * n.w / (broad * wide));
            if (revision < 2) return t * t;
            if (k <= 0) return 0;
            float low = t * t, high = k * k, spur = 0, keep = Keep(px, size * .37f);
            float3 s = cross(up, n.xyz);
            float l = length(s);
            if (keep > 0 && l > 1e-4f)
            {
                s /= l;
                keep *= Ease(.15f, .6f, l);
                float2 c = Comb(q, level + 1, salt + 9u, s, .7f);
                float notch = sqrt(max(0, .5f * (1 - c.x)) + .0025f) - .05f;
                spur = (1 - notch) * keep;
                float3 dk = n.xyz * (-2 * k * n.w / (broad * skirt));
                d = lerp(d, dk, spur) - s * ((high - low) * keep * c.y * (.25f / (notch + .05f)) * (1.35f * Tau * 2));
            }
            return lerp(low, high, spur);
        }

        readonly float Hills(in Place q, float3 n, float px, float relief, float open, float hard, out float3 g)
        {
            float4 swell = Swell(q, -2, 62);
            float country = Swell(q, -5, 63).w, up = saturate((swell.w + .30f + .5f * country) / .62f), peak = up * up * (3 - 2 * up);
            g = 0;
            float tall = HillHeight * (1 + .6f * country) * (1 - .8f * relief) * open * Keep(px, 4096);
            if (revision >= 2)
            {
                tall *= lerp(.8f, 1.2f, hard);
                if (tall * peak <= 0) return 0;
            }
            float a = Ridge(q, n, -2, 60, .24f, px / 4096, px, out float3 da), b = Ridge(q, n, -1, 61, .30f, px / 2048, px, out float3 db) * Keep(px, 2048);
            float y = a + .8f * b * (.35f + .65f * a);
            g = ((da * (1 + .52f * b) * (1.0f / 4096) + db * (.8f * (.35f + .65f * a) / 2048)) * peak
                + swell.xyz * (y * 6 * up * (1 - up) / (.62f * 4096))) * tall;
            // A longer divide crosses the local spurs. A second factor of peak
            // keeps its foothills low at the edges of the highlands. Carry both
            // slopes into the cuts, including the change in uplift along the range.
            if (revision != 4) return tall * peak * y;
            float spine = Ridge(q, n, -3, 64u, .22f, px / 8192, px, out float3 spineSlope);
            float scale = 3.6f * tall * peak;
            g += scale * (spineSlope * (peak / 8192)
                + swell.xyz * (spine * 12 * up * (1 - up) / (.62f * 4096)));
            return tall * peak * y + scale * peak * spine;
        }

        static float Divide(Place q, float height, float hard, float flow, float px, ref float3 hill)
        {
            // Fractures crossing a divide wear down to saddles. Hard rock
            // retains wider shoulders on either side. Carry both slopes
            // into Gullies so the cuts follow the new faces.
            float keep = Keep(px, 192) * (1 - saturate(2 * flow));
            if (height <= 45 || keep <= 0) return height;
            float t = saturate((height - 45) / 200);
            float weight = keep * t * t * (3 - 2 * t);
            float4 joint = Swell(q, 1, 182u);
            float width = lerp(.42f, .26f, hard);
            float u = saturate(abs(joint.w) / width);
            float rise = lerp(140, 240, hard);
            float lift = rise * u * u * (3 - 2 * u) - 40;
            hill *= 1 + keep * lift * 6 * t * (1 - t) / 200;
            hill += joint.xyz * (weight * rise * 6 * u * (1 - u) * sign(joint.w) / (512 * width));
            return height + weight * lift;
        }

        static float3 Coastline(in Place p, float px)
        {
            float3 bend = 0;
            for (int i = 0; i < 4; i++)
            {
                float keep = Keep(px, 16384.0f / (1 << i));
                if (keep <= 0) break;
                bend += Drift(p, i - 4, (uint)(30 + i)) * (keep * (i == 0 ? 3600 : i == 1 ? 1950 : i == 2 ? 1000 : 500));
            }
            return bend;
        }

        readonly Terrain Survey(double3 up, float px)
        {
            Place p;
            double3 q0 = up * (double)radius, whole = floor(q0 / 1024);
            p.cell = int3(whole);
            p.f = float3(q0 - whole * 1024);
            float3 n = float3(up);
            Terrain s = default;
            float3 bend = Coastline(p, px);
            Chart o = ReadChart(Move(p, bend));
            float Hs = o.height, amp = o.local, land = Ease(-60, 15, Hs) * (1 - Ease(1150, 2300, px)), bank = 0, hold = 0, away = 4;
            s.floor = max(Hs, 0);
            River river = default;
            river.edge = 1e6f;
            if (land > 0) Valleys(Move(p, bend), n, px, land, ref o, ref s, ref river, out bank, out hold, out away);
            float h = o.height, relief = saturate(amp / 900), sea = Ease(20, -80, Hs);
            float3 g = o.slope;
            Place q = Move(p, (Drift(p, -2, 80) + .5f * Drift(p, -1, 81)) * (2.0f / 3 * 720));
            float3 hill = 0;
            float rill = -1;
            float hard = revision >= 2 ? Ease(-.34f, .34f, Swell(p, -3, 179).w) : .5f;
            float knoll = sea < 1 && px < 2250 ? Hills(q, n, px, relief, (1 - sea) * lerp(1, Ease(.04f, .5f, away), land), hard, out hill) : 0;
            if (revision == 4) knoll = Divide(q, knoll, hard, s.flow, px, ref hill);
            h += knoll;
            if (sea < 1 && px < 840)
            {
                float hh = h, cut = 0, k = (1 - sea) * (1 - .8f * saturate(1.3f * s.flow));
                float3 gg = g;
                Gullies(p, n, px, saturate(relief + knoll / 180), hill, ref hh, ref gg, ref cut, ref rill);
                h = lerp(h, hh, k); g = lerp(g, gg, k); s.cut = cut * k;
            }
            else g += hill;
            float s1 = min(1, dot(g, g));
            relief = saturate(relief + knoll / 450);
            if (px < 1140)
            {
                float a = .8f * .87f * (14 + 185 * relief) * (1 - .75f * sea), sum = 0, crest = saturate(.25f + (h - Hs + .2f * amp) / (amp * .8f + 60));
                float ridged = .62f * relief + .2f;
                float3 d = 0;
                for (int i = 0; i < 9; i++)
                {
                    float keep = Keep(px, 2048.0f / (1 << i));
                    if (keep <= 0) break;
                    float4 c = Swell(q, i - 1, (uint)(100 + i));
                    float v = sqrt(c.w * c.w + .006f);
                    d += .62f * c.xyz * lerp(1, -2.2f * c.w / v, ridged);
                    sum += a * keep * lerp(1, crest, i < 3 ? .5f : .9f) / (1 + dot(d, d) + .9f * s1) * lerp(c.w, .65f - 2.2f * v, ridged);
                    a *= .5f;
                }
                h += sum * (1 - .85f * saturate(1.4f * s.flow));
            }
            if (px < 3000)
                h += 95 * .7f * (1 - relief) * (1 - sea) * (1 - s.flow) * Ease(0, 160, Hs) * Keep(px, 8192)
                    * max(-.2f, Swell(p, -3, 140).w);
            if (revision == 4)
                h = Beds(p, h, sqrt(s1), hard, o.moist, rill, ref s, px);
            h = lerp(h, bank, hold);
            if (river.sum > 0)
            {
                // The same exponential weights give a smooth minimum of bank
                // distances. Equal arms round the point by 16 ln(2) metres.
                // Widen in pockets along the bank without pinching the baked bed.
                river.edge = -16 * log(river.sum);
                if (river.edge < 64 && river.edge > -48)
                {
                    float pocket = Ease(-.32f, .42f, Swell(p, 2, 203u).w);
                    river.edge -= 16 * pocket * Keep(px, 256) * Ease(64, 32, river.edge) * Ease(-48, -20, river.edge);
                }
                river.depth = max(river.depth, min(2, -.12f * river.edge));
                float coast = Ease(0, .5f, land);
                h = Carve(river, h, land, coast);
                if (river.edge < 24) s.standing = coast * max(0, river.level / river.sum - Drowned + OpenOcean.Draft);
            }
            if (river.cascade != 0)
            {
                var site = falls[river.cascade-1];
                // Pack the existing grade into three drops. Sink the coarse
                // triangles under the projecting stone and scour the landing.
                float3 delta = (float3(p.cell)*1024 - site.centre.xyz) + p.f;
                float scale = site.centre.w;
                if (scale > 0 && dot(delta,delta) < 25600)
                {
                    float3 vertical = normalize(site.centre.xyz);
                    float3 north = normalize(float3(0,-vertical.z,vertical.y));
                    delta += north * (dot(delta,north) * (1/length(vertical.yz)-1));
                    float x = abs(dot(delta,cross(vertical,site.upstream.xyz)))/scale;
                    float z = dot(delta,site.upstream.xyz)/scale;
                    float blend = Ease(42,18,x)*Ease(76,20,abs(z))*Ease(48,12,px);
                    float pool = site.upstream.w + Drowned;
                    float stage = pool + 7*scale*Ease(-3,4,z);
                    float bowl = Ease(15,5,x)*Ease(14,3,abs(z+12));
                    float throat = 4 + 7*Ease(1,-10,z) + 4*Ease(3,20,z);
                    float bankRise = Ease(throat-2,throat+4,x);
                    float depth = 1 + 2.6f*bowl + 2*Ease(6,1,abs(z));
                    float bed = stage + scale*lerp(-depth,3 + .6f*sin(x+z),bankRise);
                    h = lerp(h,bed,blend);
                    s.standing = lerp(s.standing,stage-Drowned+OpenOcean.Draft,blend);
                }
            }
            s.height = h - Drowned;
            s.floor = max(0, s.floor - Drowned);
            return s;
        }
    }
}
