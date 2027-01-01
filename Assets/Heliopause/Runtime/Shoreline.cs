using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // How far the waterline is and how open the water lies, for one streamed
    // tile. Both follow from the ground around a place, so neighbouring tiles
    // and every machine agree on them without asking each other.
    static class Shoreline
    {
        internal const float Range = 48;
        internal static readonly Vector2 Open = new(Range,1);
        // The spare steps reach a full range past the last step of a climb.
        const int Step = 8, Inner = IslandStream.Side / Step, Climb = 5, Pad = Climb + (int)Range / Step;
        const int Lattice = Inner + 1 + 2 * Pad;
        const int Sites = 3, Bearings = 8;
        const float SiteSpacing = IslandStream.Side / (float)(Sites - 1);
        static readonly float[] Run = { 24, 56, 100, 180, 320, 560, 1000, 1700 };
        static readonly float[] bed = new float[Lattice * Lattice], metres = new float[Lattice * Lattice];
        static readonly float[] calm = new float[(Inner + 1) * (Inner + 1)];
        static readonly float[] open = new float[Sites * Sites];
        static readonly float[] reach = new float[Bearings];
        static readonly List<Vector4> edge = new(256);

        // The tile being surveyed and the rows of its lattice already sampled.
        const int RowsAtOnce = 13;
        static (int world, ulong seed, int x, int z) subject;
        static int row;

        static float Column(double east, double north, float footprint = 0)
        {
            if (RiverTree(World))
            {
                var vertex = RiverTriangle(east, north);
                return vertex.y - OpenOcean.Draft - vertex.x;
            }
            return Waterline(east, north) - OpenOcean.Draft - IntactHeight(east, north, footprint);
        }

        // Heights holds the tile's own samples, stride apart from one another
        // by the terrain spacing and starting one sample outside its corner.
        // A coast takes a few calls, so that no frame waits for all of it.
        internal static bool Survey(int x, int z, float[] heights, int stride, Vector2[] coast, int side, bool hasRiver = true)
        {
            double east = x * (double)IslandStream.Side, north = z * (double)IslandStream.Side;
            const int Skip = Step / Spacing;
            // A single tile can contain both high dry banks and a perched
            // stream. Its southwest corner need not be near any water.
            bool river = RiverTree(World) ? hasRiver : RiverArea(World, east, north, IslandStream.Side);
            // Waves only feel a shore that is shallow or barely dry.
            float level = Waterline(east, north) - OpenOcean.Draft;
            bool near = false, wet = false;
            foreach (float h in heights)
            {
                near |= level - h is > -3 and < 12;
                wet |= h < level;
            }
            if (!near && !river)
            {
                for (int k = 0; k < open.Length; k++)
                    open[k] = wet ? Fetch(east + k % Sites * SiteSpacing, north + k / Sites * SiteSpacing) : 1;
                for (int k = 0; k < coast.Length; k++)
                    coast[k] = new Vector2(Range, Blend(open, Sites, k % side * Spacing / SiteSpacing, k / side * Spacing / SiteSpacing));
                return true;
            }
            if (subject != (World, GroundKey(World), x, z)) (subject, row) = ((World, GroundKey(World), x, z), 0);
            int until = Mathf.Min(Lattice, row + RowsAtOnce);
            for (int j = row; j < until; j++)
            for (int i = 0; i < Lattice; i++)
            {
                int u = i - Pad, v = j - Pad;
                double ex = east + u * Step, nz = north + v * Step;
                bed[j * Lattice + i] = (uint)u <= Inner && (uint)v <= Inner
                    ? Waterline(ex, nz) - OpenOcean.Draft - heights[(v * Skip + 1) * stride + u * Skip + 1]
                    : Column(ex, nz);
            }
            row = until;
            if (row < Lattice) return false;
            row = 0;
            // One straight piece of waterline for each triangle it crosses.
            edge.Clear();
            for (int j = 0; j < Lattice - 1; j++)
            for (int i = 0; i < Lattice - 1; i++)
            {
                int n = j * Lattice + i;
                float a = bed[n], b = bed[n + 1], c = bed[n + Lattice], d = bed[n + Lattice + 1];
                if (a > 0 == b > 0 && a > 0 == c > 0 && a > 0 == d > 0) continue;
                Vector2 p = new(i, j), right = new(i + 1, j), top = new(i, j + 1), far = new(i + 1, j + 1);
                Cross(p, a, right, b, top, c);
                Cross(far, d, top, c, right, b);
            }
            const int First = Pad - Climb - 1, Last = Lattice - 1 - First;
            for (int j = First; j <= Last; j++)
            for (int i = First; i <= Last; i++)
            {
                int n = j * Lattice + i;
                var p = new Vector2(i, j);
                float nearest = Range * Range / (Step * Step);
                foreach (var e in edge)
                {
                    float px = p.x - e.x, py = p.y - e.y;
                    float t = Mathf.Clamp01((px * e.z + py * e.w) / (e.z * e.z + e.w * e.w + 1e-9f));
                    px -= t * e.z;
                    py -= t * e.w;
                    nearest = Mathf.Min(nearest, px * px + py * py);
                }
                float d = Mathf.Sqrt(nearest) * Step;
                metres[n] = bed[n] > 0 ? d : -d;
            }
            for (int j = 0; j < Sites; j++)
            for (int i = 0; i < Sites; i++)
                open[j * Sites + i] = Fetch(east + i * SiteSpacing, north + j * SiteSpacing);
            for (int j = 0; j <= Inner; j++)
            for (int i = 0; i <= Inner; i++)
                calm[j * (Inner + 1) + i] = Mathf.Min(Room((j + Pad) * Lattice + i + Pad),
                    Blend(open, Sites, i * Step / SiteSpacing, j * Step / SiteSpacing));
            for (int j = 0; j < side; j++)
            for (int i = 0; i < side; i++)
                coast[j * side + i] = new Vector2(Blend(metres, Lattice, i / (float)Skip + Pad, j / (float)Skip + Pad),
                    Blend(calm, Inner + 1, i / (float)Skip, j / (float)Skip));
            if (river)
            {
                // Keep the measured fetch through the outlet. Cutting it at
                // the first wet vertex leaves one cell to lose the entire sea.
                bool tree = RiverTree(World);
                for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++)
                {
                    float stage = Waterline(east + i * Spacing, north + j * Spacing);
                    if (stage > 0)
                        coast[j * side + i].y *= tree ? Mathf.SmoothStep(1, 0, stage / 1.5f) : 0;
                }
            }
            return true;
        }

        // Walk away from the banks. A pond or a creek ends in the middle, close
        // to both, even where a spit alone parts it from the open sea.
        static float Room(int n)
        {
            for (int step = 0; step < Climb; step++)
            {
                int best = n;
                for (int j = -Lattice; j <= Lattice; j += Lattice)
                for (int i = -1; i <= 1; i++)
                    if (metres[n + j + i] > metres[best]) best = n + j + i;
                if (best == n) break;
                n = best;
            }
            float wide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(14, 31, metres[n]));
            return .02f + .98f * wide * wide;
        }

        static float Blend(float[] field, int width, float u, float v)
        {
            int i = Mathf.Min((int)u, width - 2), j = Mathf.Min((int)v, width - 2), n = j * width + i;
            return Mathf.Lerp(Mathf.Lerp(field[n], field[n + 1], u - i),
                Mathf.Lerp(field[n + width], field[n + width + 1], u - i), v - j);
        }

        static void Cross(Vector2 a, float da, Vector2 b, float db, Vector2 c, float dc)
        {
            // Put the corner that stands alone first. Its two sides are cut.
            bool wa = da > 0, wb = db > 0, wc = dc > 0;
            if (wa == wb && wb == wc) return;
            if (wa == wb) (a, da, c, dc) = (c, dc, a, da);
            else if (wa == wc) (a, da, b, db) = (b, db, a, da);
            var p = Vector2.Lerp(a, b, da / (da - db));
            var q = Vector2.Lerp(a, c, da / (da - dc));
            edge.Add(new Vector4(p.x, p.y, q.x - p.x, q.y - p.y));
        }

        // Waves grow with the water the wind has crossed. Take the more open
        // half of the horizon. From a dry site, look for water close by first.
        static float Fetch(double east, double north)
        {
            // Inland water never adds to the distance wind crossed at sea.
            bool tree = RiverTree(World);
            bool Sea(double x, double z, float width = 0) => tree
                ? IntactHeight(x, z, width) < -OpenOcean.Draft && Waterline(x, z) == 0
                : Column(x, z, width) > 0;
            bool start = Sea(east, north);
            for (int k = 0; k < Bearings; k++)
            {
                float a = 2 * Mathf.PI * (k + .37f) / Bearings, c = Mathf.Cos(a), s = Mathf.Sin(a);
                bool wet = start;
                float from = 0, to = 0;
                foreach (float d in Run)
                {
                    if (Sea(east + c * d, north + s * d, .12f * d))
                    {
                        if (!wet) from = d;
                        wet = true;
                        to = d;
                    }
                    else if (wet || d > 60) break;
                }
                reach[k] = to - from;
            }
            System.Array.Sort(reach);
            float sum = 0;
            for (int k = Bearings / 2; k < Bearings; k++) sum += reach[k];
            return Mathf.Clamp01((sum / (Bearings / 2) + 12) / Run[^1]);
        }
    }
}
