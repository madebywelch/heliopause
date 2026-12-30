using System;
using UnityEngine;

namespace Heliopause
{
    // Ground shaped by impacts alone. Airless.hlsl mirrors this field with its
    // gradient, so keep both in step. Every crater is a pure function of the
    // seed and its cell, and no crater depends on the point that samples it.
    public static partial class OceanWorld
    {
        // Cell size in metres, then the radii as fractions of a cell.
        // Old craters saturate every scale. The last rows are the few young
        // ones, small in a wide cell to leave room for their rays. Beside
        // them the share of cells that hold a crater, of 256.
        const int YoungBands = 4;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly float[] CraterCell =
            { 120000, 56000, 26000, 12000, 5600, 2600, 1200, 560, 260, 120, 56, 26, 150000, 34000, 7000, 1400 };
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly uint[] CraterShare = { 190, 184, 178, 172, 172, 172, 168, 160, 150, 136, 104, 72, 88, 88, 88, 88 };

        // Bowls stay near a fifth of their width until the walls slump.
        internal static float CraterDepth(float radius) => .31f * radius / (1 + radius / 1900);

        static float SmoothLeast(float a, float b, float k)
        {
            float t = Math.Clamp(.5f + .5f * (b - a) / k, 0, 1);
            return Mix(b, a, t) - k * t * (1 - t);
        }

        struct Pit
        {
            internal Vector3 centre, warp;
            internal float r, fresh;
        }

        // Neighbouring samples mostly read the same cells. Keep the craters
        // decoded until a band moves on.
        sealed class PitCache
        {
            internal readonly Pit[] pits = new Pit[8];
            internal int x, y, z, count;
            internal uint key;
            internal float radius;
        }
        [ThreadStatic, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static PitCache[] pitCaches;

        static PitCache Pits(int band, uint seed, float radius, Vector3 p)
        {
            var caches = pitCaches ??= new PitCache[CraterCell.Length];
            var cache = caches[band] ??= new PitCache();
            float cell = CraterCell[band];
            int x = (int)Math.Floor(p.x / cell - .5f), y = (int)Math.Floor(p.y / cell - .5f), z = (int)Math.Floor(p.z / cell - .5f);
            uint key = unchecked(seed + 0x9e3779b9u * (uint)(band + 1));
            if (cache.radius == radius && cache.key == key && cache.x == x && cache.y == y && cache.z == z) return cache;
            (cache.x, cache.y, cache.z, cache.key, cache.radius, cache.count) = (x, y, z, key, radius, 0);
            bool young = band >= CraterCell.Length - YoungBands;
            for (int k = 0; k < 8; k++)
            {
                int i = x + (k & 1), j = y + (k >> 1 & 1), l = z + (k >> 2);
                uint id = Scramble(unchecked(key + (uint)i * 1597334677u + (uint)j * 3812015801u + (uint)l * 2798796415u));
                if ((id & 255) >= CraterShare[band]) continue;
                uint place = Scramble(unchecked(id + 0x6a09e667u));
                const float unit = .7f / 1024;
                var centre = new Vector3((i + .5f + ((place & 1023) - 512f) * unit) * cell,
                    (j + .5f + ((place >> 10 & 1023) - 512f) * unit) * cell, (l + .5f + ((place >> 20 & 1023) - 512f) * unit) * cell);
                // One layer of cells carries the surface.
                float cy = centre.y + radius;
                if (Math.Abs((float)Math.Sqrt(centre.x * centre.x + cy * cy + centre.z * centre.z) - radius) > .5f * cell) continue;
                float roll = (id >> 8 & 255) * (1f / 255), age = (id >> 16 & 255) * (1f / 255);
                cache.pits[cache.count++] = new Pit
                {
                    centre = centre, warp = new Vector3(id >> 24, place & 255, place >> 22),
                    r = cell * (young ? .05f + .025f * roll : .12f + .17f * roll * roll), fresh = young ? 1 : age * age
                };
            }
            return cache;
        }

        // Sum of the craters of one band around p, in metres.
        static float Craters(Vector3 p, Vector3 up, float radius, int band, uint seed, float mare)
        {
            var cache = Pits(band, seed, radius, p);
            if (cache.count == 0) return 0;
            bool young = band >= CraterCell.Length - YoungBands;
            float sum = 0;
            for (int k = 0; k < cache.count; k++)
            {
                ref var pit = ref cache.pits[k];
                float r = pit.r, fresh = pit.fresh, dx = p.x - pit.centre.x, dy = p.y - pit.centre.y, dz = p.z - pit.centre.z;
                float lift = dx * up.x + dy * up.y + dz * up.z;
                float squared = dx * dx + dy * dy + dz * dz - lift * lift;
                if (squared >= 5.8f * r * r) continue;
                var d = new Vector3(dx - lift * up.x, dy - lift * up.y, dz - lift * up.z);
                // No blow is quite round. The outline wanders a few percent.
                float a = (float)Math.Sqrt(Math.Max(0, squared)) / r * (1 + .17f * (Noise(d * (2.1f / r) + pit.warp) - .5f));
                if (a >= 2.2f) continue;
                float depth = CraterDepth(r) * (young ? 1 : (.14f + .80f * fresh) * (1 - mare * (r > 900 ? .78f : .40f)));
                float rim = .19f * depth;
                // Wide bowls gain a level floor and a steeper wall.
                float broad = Fade(1500, 9000, r);
                float wall = rim + (1 + 1.3f * broad) * (depth + rim) * (a * a - 1);
                wall = -SmoothLeast(-wall, depth, .02f * depth + .30f * depth * broad);
                float apron = (2.2f - a) * (1 / 1.2f);
                float bank = rim * apron * apron * apron;
                float h = SmoothLeast(wall, bank, depth * Mix(.34f, .035f, fresh));
                if (broad > 0 && a < .2f) h += broad * .32f * depth * (1 - Fade(.02f, .2f, a));
                sum += h;
            }
            return sum;
        }

        // Share of loose blocks at p, one on the rim of a young crater.
        internal static float Rubble(Vector3 p, uint seed) => Rubble(p, seed, (float)Radius);

        internal static float Rubble(Vector3 p, uint seed, float radius)
        {
            float most = 0;
            for (int band = CraterCell.Length - YoungBands + 1; band < CraterCell.Length; band++)
            {
                float cell = CraterCell[band];
                var corner = p / cell - Vector3.one * .5f;
                uint key = unchecked(seed + 0x9e3779b9u * (uint)(band + 1));
                for (int k = 0; k < 8; k++)
                {
                    int i = (int)Math.Floor(corner.x) + (k & 1), j = (int)Math.Floor(corner.y) + (k >> 1 & 1), l = (int)Math.Floor(corner.z) + (k >> 2);
                    if (!Young(key, i, j, l, cell, radius, out var centre, out float r)) continue;
                    float a = (p - centre).magnitude / r;
                    most = Math.Max(most, (1 - Fade(1.05f, 2.5f, a)) * Fade(.2f, .85f, a));
                }
            }
            return most;
        }

        static bool Young(uint key, int i, int j, int l, float cell, float radius, out Vector3 centre, out float r)
        {
            uint id = Scramble(unchecked(key + (uint)i * 1597334677u + (uint)j * 3812015801u + (uint)l * 2798796415u));
            uint place = Scramble(unchecked(id + 0x6a09e667u));
            const float unit = .7f / 1024;
            var up = Vector3.up * radius;
            centre = new Vector3(i + .5f + ((place & 1023) - 512f) * unit, j + .5f + ((place >> 10 & 1023) - 512f) * unit,
                l + .5f + ((place >> 20 & 1023) - 512f) * unit) * cell;
            r = cell * (.05f + .025f * (id >> 8 & 255) * (1f / 255));
            float reach = (centre + up).magnitude;
            bool there = (id & 255) < CraterShare[^1] && Math.Abs(reach - radius) <= .5f * cell;
            centre = (centre + up) * (radius / reach) - up;
            return there;
        }

        internal static float Mare(Vector3 p, uint seed)
        {
            var q = RotateBand(p);
            return Fade(.505f, .575f, .46f * Noise(Offset(p, 95000, seed, 1)) + .31f * Noise(Offset(q, 52000, seed, 12))
                + .15f * Noise(Offset(p, 17000, seed, 13)) + .08f * Noise(Offset(q, 5200, seed, 14)));
        }

        static Vector3 Offset(Vector3 p, float wave, uint seed, uint axis) => p / wave +
            new Vector3((Scramble(unchecked(seed + axis * 1597334677u)) >> 20) * .37f, 40 + axis * 7, axis * 13);

        static float AirlessHeight(int world, double east, double north, float footprint)
        {
            var p = PointOn(world, east / RadiusOf(world), north / RadiusOf(world));
            uint seed = Seed(world);
            float mare = Mare(p, seed);
            float h = 420 + 220 * (Noise(Offset(p, 70000, seed, 2)) - .5f) + 120 * (Noise(Offset(p, 22000, seed, 3)) - .5f);
            float hills = 0;
            if (footprint < 3000) hills += 110 * (Noise(Offset(p, 6100, seed, 4)) - .5f) * (1 - Fade(1000, 3000, footprint));
            if (footprint < 800) hills += 44 * (Noise(Offset(p, 1700, seed, 5)) - .5f) * (1 - Fade(300, 800, footprint));
            if (footprint < 210) hills += 13 * (Noise(Offset(p, 430, seed, 6)) - .5f) * (1 - Fade(70, 210, footprint));
            h = Mix(h + hills, 320 + .14f * hills, mare);
            if (footprint < 50) h += 2.6f * (Noise(Offset(p, 93, seed, 7)) - .5f) * (1 - Fade(16, 50, footprint));
            if (footprint < 400)
            {
                // Collapsed lava channels wind along one contour of a broad
                // field and compression ridges along another.
                float fine = 1 - Fade(120, 400, footprint);
                float cut = Fade(.56f, .68f, Noise(Offset(p, 57000, seed, 10)));
                float bend = cut > 0 || mare > 0 ? .030f * (Noise(Offset(p, 3300, seed, 8)) - .5f) : 0;
                if (cut > 0)
                    h -= fine * 92 * cut * (1 - Fade(.0021f, .0095f, Math.Abs(Noise(Offset(p, 41000, seed, 9)) - .5f + bend)));
                if (mare > 0)
                {
                    float crest = 1 - Fade(0, .021f, Math.Abs(Noise(Offset(p, 33000, seed, 11)) - .5f + bend));
                    h += fine * 30 * mare * crest * crest;
                }
            }
            float radius = (float)RadiusOf(world), py = p.y + radius, inverse = 1 / (float)Math.Sqrt(p.x * p.x + py * py + p.z * p.z);
            var up = new Vector3(p.x * inverse, py * inverse, p.z * inverse);
            for (int band = 0; band < CraterCell.Length; band++)
            {
                float cell = CraterCell[band] * (band >= CraterCell.Length - YoungBands ? .4f : 1);
                float weight = 1 - Fade(.08f * cell, .25f * cell, footprint);
                if (weight > 0) h += weight * Craters(p, up, radius, band, seed, mare);
            }
            // Headroom above every rim and a floor under the deepest overlap.
            if (h > 560) h = 560 + 140 * (h - 560) / (h - 420);
            else if (h < 60) h = 4 + 56 * (float)Math.Exp((h - 60) * (1 / 56f));
            return h;
        }
    }
}
