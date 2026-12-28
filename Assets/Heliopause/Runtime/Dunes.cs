// The sampling of a wrapped sand field, its halving kernel and the stretches that
// each take their own piece of it are adapted from PlanetDunes.cpp of OpenCitizen
// (https://github.com/adamkutak/openCitizen), MIT License, Copyright (c) 2026
// OpenCitizen Contributors. See NOTICE.md for the permission notice.
using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // One square of blown sand from Tools/Dunes/dunes.cpp. It wraps at its edges
    // and the wind blows toward +x. Dunes.hlsl reads the same numbers.
    sealed class SandTile
    {
        public readonly int Size;
        public readonly float Cell, Top, Mean;
        public readonly ushort[][] Steps;

        [NoAutoStaticsCleanup] // Immutable once read.
        static SandTile[] all;
        public static SandTile Ridges => Load()[0];
        public static SandTile Barchans => Load()[1];
        public static SandTile Ripples => Load()[2];
        public static SandTile Avalanches => Load()[3];

        static SandTile[] Load()
        {
            if (all != null) return all;
            var asset = Resources.Load<TextAsset>("Dunes");
            var data = asset.bytes;
            Resources.UnloadAsset(asset);
            var tiles = new SandTile[BitConverter.ToInt32(data, 0)];
            int at = 4;
            for (int i = 0; i < tiles.Length; i++) tiles[i] = new SandTile(data, ref at);
            return all = tiles;
        }

        SandTile(byte[] data, ref int at)
        {
            Size = BitConverter.ToInt32(data, at);
            Cell = BitConverter.ToSingle(data, at + 4);
            Top = BitConverter.ToSingle(data, at + 8);
            var fine = new ushort[Size * Size];
            Buffer.BlockCopy(data, at + 12, fine, 0, 2 * fine.Length);
            at += 12 + 2 * fine.Length;
            int count = 1;
            for (int n = Size; n > 8; n /= 2) count++;
            Steps = new ushort[count][];
            Steps[0] = fine;
            for (int k = 1; k < count; k++) Steps[k] = Halve(Steps[k - 1], Size >> k);
            long sum = 0;
            foreach (ushort v in Steps[count - 1]) sum += v;
            Mean = sum / (65535f * Steps[count - 1].Length) * Top;
        }

        // A mean of two by two leaves teeth along every crest that runs aslant.
        // Weights of 1 3 3 1 spread each step over its neighbours.
        static ushort[] Halve(ushort[] from, int n)
        {
            int wide = 2 * n, mask = wide - 1;
            var rows = new uint[n * wide];
            var half = new ushort[n * n];
            for (int j = 0; j < wide; j++)
            for (int i = 0; i < n; i++)
                rows[j * n + i] = from[j * wide + ((2 * i - 1) & mask)] + 3u * from[j * wide + 2 * i]
                    + 3u * from[j * wide + 2 * i + 1] + from[j * wide + ((2 * i + 2) & mask)];
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                half[j * n + i] = (ushort)((rows[((2 * j - 1) & mask) * n + i] + 3 * rows[2 * j * n + i]
                    + 3 * rows[(2 * j + 1) * n + i] + rows[((2 * j + 2) & mask) * n + i] + 32) / 64);
            return half;
        }

        // Nine points under a quadratic spline. A curve through every point
        // would keep the steps of the grid along a brink.
        float Level(int k, float x, float y)
        {
            var field = Steps[k];
            int n = Size >> k, mask = n - 1;
            float scale = 1 / (Cell * (1 << k));
            x *= scale;
            y *= scale;
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            float a = x - i - .5f, b = y - j - .5f;
            float x0 = .5f * (.5f - a) * (.5f - a), x1 = .75f - a * a, x2 = .5f * (.5f + a) * (.5f + a);
            float Row(int r)
            {
                int start = (r & mask) * n;
                return x0 * field[start + ((i - 1) & mask)] + x1 * field[start + (i & mask)] + x2 * field[start + ((i + 1) & mask)];
            }
            return (.5f * (.5f - b) * (.5f - b) * Row(j - 1) + (.75f - b * b) * Row(j)
                + .5f * (.5f + b) * (.5f + b) * Row(j + 1)) * (Top / 65535);
        }

        // Metres downwind and across, and the width of the point asking.
        public float Height(float x, float y, float footprint)
        {
            float step = (float)Math.Log(Math.Max(footprint, Cell) / Cell, 2);
            int k = (int)step;
            if (k >= Steps.Length - 1) return Mean;
            float low = Level(k, x, y);
            return step == k ? low : low + (Level(k + 1, x, y) - low) * (step - k);
        }
    }

    // The sand seas of Ochre: crescents and linked ridges driven by the
    // prevailing wind, broken by terraced sandstone. Dunes.hlsl mirrors every
    // line. Heights are a pure function of the seed, so saves and crews agree.
    public static partial class OceanWorld
    {
        internal const int Ochre = 1;
        // A square lattice in arc metres. Its rows close around the planet.
        internal const int DuneRows = 3614;
        internal const double DuneSpan = 2 * Math.PI * OchreRadius / DuneRows;

        // Rows count from the first meridian to half a turn either side.
        internal static int DuneRow(double row) => (int)(row - DuneRows * Math.Floor(row / DuneRows + .5));
        // A brink finer than the contact lattice would leave teeth along it.
        const float DuneEdge = 2.6f;
        internal const float BedDepth = 15;

        readonly struct DunePoint
        {
            readonly int x, y;
            readonly float u, v;
            readonly uint seed;

            public DunePoint(double east, double north, uint seed)
            {
                double a = east / DuneSpan, b = north / DuneSpan;
                x = (int)Math.Floor(a);
                y = DuneRow(Math.Floor(b));
                u = (float)(a - x);
                v = (float)(b - Math.Floor(b));
                this.seed = seed;
            }

            DunePoint(in DunePoint p, Vector2 metres)
            {
                this = p;
                u += metres.x * (float)(1 / DuneSpan);
                v += metres.y * (float)(1 / DuneSpan);
            }

            public DunePoint Shift(Vector2 metres) => new(this, metres);

            // A step past the last row comes round to the first.
            static int Turn(int j, int scale)
            {
                int half = DuneRows / 2 * scale;
                return j >= half ? j - 2 * half : j < -half ? j + 2 * half : j;
            }

            static uint Cell(int i, int j, int scale) =>
                unchecked((uint)i * 1597334677u + (uint)(Turn(j, scale) & (4096 * scale - 1)) * 3812015801u);

            public float Noise(int scale, uint salt)
            {
                float a = u * scale, b = v * scale;
                int i = (int)Math.Floor(a), j = (int)Math.Floor(b);
                float s = Smooth(a - i), t = Smooth(b - j);
                i += x * scale;
                j += y * scale;
                uint h = unchecked(seed + salt * 2798796415u);
                float At(int di, int dj) => Hash(unchecked(h + Cell(i + di, j + dj, scale)));
                return Mix(Mix(At(0, 0), At(1, 0), s), Mix(At(0, 1), At(1, 1), s), t);
            }

            // Distance from the middle of the fin in this cell, in cells. It is
            // narrower across than along.
            public (float range, uint id) Fin(int scale, uint salt, float stray)
            {
                float a = u * scale, b = v * scale;
                int i = (int)Math.Floor(a), j = (int)Math.Floor(b);
                uint id = unchecked(seed + salt * 2798796415u + Cell(x * scale + i, y * scale + j, scale));
                a -= i + .5f + stray * (Hash(id) - .5f);
                b -= j + .5f + stray * (Hash(id + 1) - .5f);
                float turn = 3.1416f * Hash(id + 5), c = (float)Math.Cos(turn), s = (float)Math.Sin(turn);
                (a, b) = (c * a + s * b, 1.6f * (c * b - s * a));
                return ((float)Math.Sqrt(a * a + b * b), id);
            }

            // The wind lays each stretch of two or three kilometres from its own
            // piece of the baked field. Borders wander and neighbours overlap briefly.
            public float Sand(Vector2 wind, float supply, float footprint)
            {
                const float Reach = (float)DuneSpan;
                float a = u + .17f * (Noise(4, 11) - .5f) + .065f * (Noise(16, 12) - .5f);
                float b = v + .17f * (Noise(4, 13) - .5f) + .065f * (Noise(16, 14) - .5f);
                int i = (int)Math.Floor(a), j = (int)Math.Floor(b);
                Span<Vector3> near = stackalloc Vector3[9];
                float nearest = 9;
                for (int k = 0; k < 9; k++)
                {
                    int di = i + k % 3 - 1, dj = j + k / 3 - 1;
                    uint id = unchecked(seed + Cell(x + di, y + dj, 1));
                    float cx = di + .25f + .5f * Hash(id), cy = dj + .25f + .5f * Hash(id + 1);
                    float range = (float)Math.Sqrt((a - cx) * (a - cx) + (b - cy) * (b - cy));
                    near[k] = new Vector3(cx, cy, range);
                    nearest = Math.Min(nearest, range);
                }
                footprint = Math.Max(footprint, DuneEdge);
                float sea = Fade(.40f, .60f, supply), alone = 1 - Fade(.46f, .60f, supply);
                alone *= Fade(.17f, .30f, supply);
                float height = 0;
                for (int k = 0; k < 9; k++)
                {
                    float share = 1 - (near[k].z - nearest) * (1 / .075f);
                    if (share <= 0) continue;
                    int column = x + i + k % 3 - 1, row = Turn(y + j + k / 3 - 1, 1) & 4095;
                    uint id = unchecked(seed + Cell(column, row, 1));
                    share = Math.Min(1, 1.35f * Smooth(share));
                    float turn = .10f * (Hash(id + 2) - .5f), c = (float)Math.Cos(turn), s = (float)Math.Sin(turn);
                    var down = new Vector2(c * wind.x - s * wind.y, s * wind.x + c * wind.y);
                    float px = (u - near[k].x) * Reach, py = (v - near[k].y) * Reach;
                    float along = px * down.x + py * down.y;
                    float across = (py * down.x - px * down.y) * (Hash(id + 3) < .5f ? -1 : 1);
                    // In some districts the same sand stands in fewer, larger ridges.
                    float bulk = 1 + 1.5f * Fade(.62f, .80f, Hash(unchecked(seed + 7 + Cell(column >> 1, row >> 1, 1))));
                    float size = (.72f + .36f * Hash(id + 4)) * bulk;
                    along += 1600 * Hash(id + 5);
                    across += 1600 * Hash(id + 6);
                    float piece = 0;
                    if (sea > 0)
                    {
                        // With less sand the troughs run dry before the crests.
                        float sunk = 17 * (1 - sea);
                        float above = SandTile.Ridges.Height(along / size, across / size, footprint / size) - sunk;
                        piece = .5f * (above + (float)Math.Sqrt(above * above + 9)) - .5f * ((float)Math.Sqrt(sunk * sunk + 9) - sunk);
                        piece *= Fade(0, .3f, sea);
                    }
                    if (alone > 0)
                        piece = Math.Max(piece, alone * SandTile.Barchans.Height(along / size, across / size, footprint / size));
                    piece *= share * size;
                    height = Union(height, piece, Math.Min(1.5f, 2 * Math.Min(height, piece)));
                }
                return height;
            }
        }

        // The higher of two surfaces, rounded over a metre or two where they meet.
        static float Union(float a, float b, float round)
        {
            float h = Math.Max(0, round - Math.Abs(a - b));
            return Math.Max(a, b) + h * h / (4 * round + 1e-6f);
        }

        // Dunes hold only the middle of their province and stop short of the poles.
        internal static float DuneShare(int world, Vector3 district, double east) => world != Ochre ? 0 :
            Fade(0, .045f, district.z - Math.Max(.125f, Math.Max(Math.Abs(district.x), Math.Abs(district.y))))
                * (1 - Fade(.95f, 1.1f, (float)Math.Abs(east / OchreRadius)));

        internal static float DuneShare(double east, double north)
        {
            var d = Domain(Ochre);
            var q = PointOn(Ochre, east / OchreRadius, north / OchreRadius) * d.w + (Vector3)d;
            var r = RotateBand(q);
            return DuneShare(Ochre, District(q, r, RotateBand(r)), east);
        }

        // Sandstone inside the outline of an outcrop, before its beds are cut.
        readonly struct Massif
        {
            public readonly float Mass, Bar, Inside, Hill, Dip, Fine;
            readonly DunePoint bent;

            static float Weight(in DunePoint p) => .58f * p.Noise(2, 1) + .30f * p.Noise(4, 2);
            public float Beside(Vector2 metres) => Weight(bent.Shift(metres)) - Bar;

            public Massif(in DunePoint p, float outcrop, float footprint)
            {
                Bar = Mix(.76f, .585f, Fade(.28f, .72f, outcrop));
                // Bend the outline, or it would run along the lattice.
                bent = p.Shift(new Vector2(p.Noise(4, 45) - .5f, p.Noise(4, 46) - .5f) * 520);
                Mass = Weight(bent) + .12f * (p.Noise(8, 3) - .5f) - Bar;
                Fine = 1 - Fade(12, 60, footprint);
                Inside = Mass + Fine * (.055f * (p.Noise(32, 4) - .5f) + .032f * (p.Noise(64, 5) - .5f));
                Hill = Dip = 0;
                if (Inside <= -.07f) return;
                // Three steps with a bench below each.
                float tall = 64 + 120 * p.Noise(1, 6);
                Hill = tall * (.36f * Fade(0, .050f, Inside) + .30f * Fade(.058f, .102f, Inside)
                    + .34f * Fade(.110f, .158f, Inside)) + Fine * 9 * Fade(.03f, .06f, Inside) * (p.Noise(16, 9) - .5f);
                Dip = 18 * (p.Noise(2, 7) - .5f);
            }
        }

        // Hard beds leave a step in the slope. The soft ones between them weather
        // back evenly. Returns where the shelf ends. The four metre lattice cannot
        // hold a sheer face, so IslandStream sets the ledges themselves on the step.
        internal static float ShelfEnd(uint seed, int bed)
        {
            uint id = unchecked(seed + (uint)bed * 2798796415u);
            return (uint)(bed + 300) % 3 == seed % 3 ? 0 : .20f + .25f * Hash(id);
        }

        // Bald domes on the summits, and on the benches a few fins that outlived
        // the wall behind them. A fin keeps to its own cell.
        static float Knobs(in DunePoint p, uint seed, float inside, float footprint)
        {
            float height = 0, broad = Fade(.075f, .125f, inside) * (1 - Fade(24, 90, footprint));
            if (broad > 0)
                height = broad * (16 + 44 * p.Noise(4, 40)) * Fade(.48f, .60f, .68f * p.Noise(16, 41) + .32f * p.Noise(32, 42));
            float thin = Fade(.045f, .065f, inside) * (1 - Fade(5, 16, footprint));
            if (thin > 0)
            {
                var (range, id) = p.Fin(32, 43, .4f);
                float r = range / (.13f + .07f * Hash(id + 2)) + .7f * (p.Noise(128, 44) - .5f);
                if (Hash(id + 4) > .90f && r < 1) height += thin * (18 + 34 * Hash(id + 3)) * (1 - Fade(.30f, 1, r));
            }
            return height;
        }

        // Sand and rock over the floor, in metres above the datum. Cover is 1 on
        // sand and 0 on bare rock.
        static float DuneHeight(double east, double north, float floor, float supply, float outcrop,
            float footprint, uint seed, Vector2 wind, out float cover)
        {
            var p = new DunePoint(east, north, seed);
            var stone = new Massif(p, outcrop, footprint);
            float inside = stone.Inside, rock = stone.Hill;
            // A riser is a few metres deep, so wider grids carry the plain slope.
            float beds = Fade(0, .012f, inside) * (1 - Fade(1.5f, 7, footprint));
            if (beds > 0)
            {
                float bed = (stone.Hill + stone.Dip) / BedDepth, low = (float)Math.Floor(bed);
                float ledge = ShelfEnd(seed, (int)low);
                if (ledge > 0) rock += .6f * beds * (Fade(ledge, .97f, bed - low) - (bed - low)) * BedDepth;
            }
            if (inside > .045f) rock += Knobs(p, seed, inside, footprint);
            float talus = 20 * Fade(-.055f, .012f, inside);
            rock = Math.Max(rock, talus * (1 - .75f * Fade(.015f, .06f, inside))) - 2.5f * (1 - Fade(-.07f, -.03f, inside));

            // Wind stalls in front of a cliff and in its lee, and drops its sand.
            float shelter = 1 - Fade(-.085f, 0, stone.Mass);
            float drift = .45f + 1.1f * p.Noise(16, 8);
            float bank = drift * (30 * Fade(-.11f, .02f, stone.Beside(wind * 130)) + 12 * Fade(-.06f, .03f, stone.Beside(wind * -140)));
            bank *= 1 - Fade(0, .06f, inside);
            float dry = Fade(2.5f, 15, floor);
            // Two slopes that add up would stand steeper than sand can.
            float dune = shelter > 0 ? shelter * p.Sand(wind, supply, footprint) : 0;
            float sand = dry * Union(bank, dune, Math.Min(4, 2 * Math.Min(bank, dune)));
            cover = Fade(-.7f, .9f, sand - rock);
            return floor + Union(rock, sand, 1.6f);
        }

        // Sandstone may stand above the strata of the other provinces, up to the
        // summit of Ochre in WorldShape.
        static float DuneCeiling(float h) => h <= 190 ? h : 190 + 50 * (h - 190) / (h - 140);

        static float Outcrop(Vector3 s) => Noise(s * .00021f + new Vector3(33, 8, 27));

        static float Dunes(int world, double east, double north, Vector3 r, Vector3 s, in Shelf broad,
            float footprint, out float cover)
        {
            float supply = Noise(r * .00017f + new Vector3(5, 41, 13));
            float floor = (.62f * broad.Elevation + 9 + 22 * broad.Bay * broad.Wide + 16 * broad.Chain * broad.Near) * Geology(world).y;
            return DuneCeiling(DuneHeight(east, north, floor, supply, Outcrop(s), footprint, Seed(world), Trade(world), out cover));
        }

        // Where the beds of a cliff come to the surface, counted in whole beds
        // from the bottom. NaN away from the sandstone. IslandStream hangs ledges
        // from the hard ones.
        internal static float BedAt(double east, double north)
        {
            var d = Domain(Ochre);
            var q = PointOn(Ochre, east / OchreRadius, north / OchreRadius) * d.w + (Vector3)d;
            var stone = new Massif(new DunePoint(east, north, Seed(Ochre)), Outcrop(RotateBand(RotateBand(q))), 0);
            return stone.Inside < .006f ? float.NaN : (stone.Hill + stone.Dip) / BedDepth;
        }

        // For planting and footprints: how far the sand sea reaches here, and
        // how much of the contact surface is loose sand rather than rock.
        internal static (float share, float loose) SandAt(int world, double east, double north)
        {
            if (world != Ochre) return default;
            Survey(world, east, north, 0, out float share, out float cover);
            return (share, share * cover);
        }
    }
}
