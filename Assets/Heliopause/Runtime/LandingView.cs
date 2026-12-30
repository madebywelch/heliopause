using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        // A session on Vesper opens on low ground by the water, with a ridge in the
        // front windows and woods to walk to. Level ground is rare below the hills,
        // so look at far more places than the other worlds need, all heights at once.
        // The session takes the first place that is good enough and has a herd in sight.
        // Taking the best one would send every session to the same few beaches.
        const int Draws = 65536, Views = 90, Bearings = 36;
        const float Ridge = 6; // degrees over the horizon, clear of the trees
        static readonly float[] Ranges = { 60, 120, 240, 420, 700, 1100, 1700, 2600, 4000, 6500, 10000, 16000, 25000, 40000 };
        const int Bank = 3, Haze = 11; // where a view begins, and where the air hides it

        // The west end of this bay has no exposed iron in scanner range.
        // Survey the opposite shore offline (ReliefChecks.Landings) so launch
        // only needs to check that the selected clearing still fits the ship.
        static LandingSite StarterShore(LandingSite coast, uint sessionSeed)
        {
            if (Math.Abs(coast.East + 17000) > 500 || Math.Abs(coast.North - 3100) > 500) return coast;
            var (x, z) = (sessionSeed % 3) switch
            {
                0 => (-15144, 3636),
                1 => (-15164, 3532),
                _ => (-15188, 3620)
            };
            return Appraise(x, z, out var site, out _) ? site : coast;
        }

        static LandingSite SurveyCoast(uint sessionSeed)
        {
            var low = new List<(int x, int z, float y)>();
            using (var points = new NativeArray<double2>(Draws, Allocator.TempJob))
            using (var ground = new NativeArray<Relief.Terrain>(Draws, Allocator.TempJob))
            {
                var place = points;
                for (int i = 0; i < Draws; i++)
                {
                    uint h = OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)sessionSeed), i);
                    place[i] = new double2(Axis(h), Axis(h >> 16));
                }
                ReliefMap.Sample(points, ground, 0);
                for (int i = 0; i < Draws; i++)
                {
                    uint h = OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)sessionSeed), i);
                    int x = Axis(h), z = Axis(h >> 16);
                    if (ground[i].height is >= 3 and <= 27 && !NearEdge(x) && !NearEdge(z)) low.Add((x, z, ground[i].height));
                }
            }
            var ahead = Glance(low);
            var chosen = default(LandingSite);
            float best = float.NegativeInfinity;
            // Of the good views without a herd close by, the one with the most life.
            var lonely = default(LandingSite);
            float most = -1;
            var squares = new HashSet<uint>();
            for (int i = 0, seen = 0; i < low.Count && seen < Views; i++)
            {
                var (x, z, y) = low[i];
                if (ahead[i] < Ridge - 1 || !Appraise(x, z, out var site, out float score)) continue;
                seen++;
                score += Outlook(x, z, y, out bool good);
                if (good)
                {
                    found.Clear();
                    float company = Company(in site);
                    if (company >= Enough) return site;
                    if (company > most) (most, lonely) = (company, site);
                    if (squares.Add(LifeAtlas.DemeAt(site.East, site.North)))
                        foreach (var herd in found) if (Meadow(herd, true, sessionSeed, out var beside)) return beside;
                }
                if (score <= best) continue;
                chosen = site;
                best = score;
            }
            return lonely.Valid ? lonely : chosen;
        }

        // The skyline over the bow in degrees, from five bearings, for every place.
        static float[] Glance(List<(int x, int z, float y)> sites)
        {
            const int bearings = 5, steps = Haze - Bank;
            var line = new float[sites.Count];
            using var points = new NativeArray<double2>(sites.Count * bearings * steps, Allocator.TempJob);
            using var ground = new NativeArray<Relief.Terrain>(points.Length, Allocator.TempJob);
            var place = points;
            for (int i = 0; i < place.Length; i++)
            {
                var (x, z, _) = sites[i / (bearings * steps)];
                math.sincos((i / steps % bearings - 2) * math.radians(15.0), out double s, out double c);
                float d = Ranges[Bank + i % steps];
                place[i] = new double2(x + s * d, z + c * d);
            }
            ReliefMap.Sample(points, ground, 60);
            for (int i = 0; i < place.Length; i++)
            {
                int k = i / (bearings * steps);
                line[k] = Mathf.Max(line[k], Rise(ground[i].height, sites[k].y, Ranges[Bank + i % steps]));
            }
            return line;
        }

        static float Rise(float height, float y, float d) =>
            Mathf.Atan((Mathf.Max(0, height) - y - 1.7f - d * d / (2 * (float)OceanWorld.Radius)) / d) * Mathf.Rad2Deg;

        // How much there is to see: the skyline all round, more of it astern where
        // the title looks and ahead where the pilot does, summits, water and trees.
        static float Outlook(int x, int z, float y, out bool good)
        {
            int count = Bearings * Ranges.Length;
            using var points = new NativeArray<double2>(count, Allocator.TempJob);
            using var ground = new NativeArray<Relief.Terrain>(count, Allocator.TempJob);
            var place = points;
            for (int i = 0; i < count; i++)
            {
                math.sincos(2 * math.PI_DBL * (i / Ranges.Length) / Bearings, out double s, out double c);
                float d = Ranges[i % Ranges.Length];
                place[i] = new double2(x + s * d, z + c * d);
            }
            ReliefMap.Sample(points, ground, 60);
            float ridge = 0, summit = 0, astern = 0, ahead = 0;
            int wet = 0;
            for (int b = 0; b < Bearings; b++)
            {
                float bank = 0, line = 0;
                bool sea = false;
                for (int r = 0; r < Ranges.Length; r++)
                {
                    float h = ground[b * Ranges.Length + r].height, angle = Rise(h, y, Ranges[r]);
                    sea |= h < -1 && r < 6;
                    if (r < Bank) bank = Mathf.Max(bank, angle);
                    else if (r < Haze) line = Mathf.Max(line, angle);
                    if (angle > Mathf.Max(bank, line)) summit = Mathf.Max(summit, h);
                }
                // A bank beside the ship hides the view rather than making it.
                if (bank > line - 2) line = 0;
                ridge += Mathf.Min(line, 16) / Bearings;
                if (sea) wet++;
                if (b >= 16 && b <= 25) astern = Mathf.Max(astern, line);
                if (b <= 3 || b >= 33) ahead = Mathf.Max(ahead, line);
            }
            int woods = 0;
            for (int i = 0; i < 24; i++)
            {
                double e = x + (45 + 5 * i) * Math.Cos(i * 2.39996), n = z + (45 + 5 * i) * Math.Sin(i * 2.39996);
                if (OceanWorld.TryLand(e, n, out float deck, out var normal) &&
                    Habitat.Sample(e, n, deck + LandingGear.Feet[0].y, normal).Suitable(0)) woods++;
            }
            // Few places have a grand view and a herd. Asking for more than this sent
            // three sessions of four to the same bay.
            good = ahead >= Ridge && wet >= 1 && woods >= 1 && ridge >= 2;
            return .3f * Mathf.Min(ahead, 14) + .3f * ridge + .08f * Mathf.Min(astern, 14)
                + .0006f * Mathf.Min(summit, 3000) + 1.4f * Mathf.Min(1, wet / 12f) + .05f * woods;
        }
    }
}
