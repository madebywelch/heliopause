#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static IEnumerable<(LandingSite site, Strata.LandingOres ore)> Candidates()
        {
            var used = new HashSet<(int,int)>();
            for (int batch = 0; batch < 128; batch++)
            {
                using var points = new NativeArray<double2>(Draws, Allocator.Persistent);
                using var ground = new NativeArray<Relief.Terrain>(Draws, Allocator.Persistent);
                var p = points;
                for (int i = 0; i < Draws; i++)
                {
                    uint h = SiteSeed(0, batch, i);
                    p[i] = new double2(Axis(h), Axis(h >> 16));
                }
                ReliefMap.Sample(points, ground, 0);
                for (int i = 0; i < Draws; i++)
                {
                    if (ground[i].height < 1) continue;
                    uint h = SiteSeed(0, batch, i);
                    int x = Axis(h), z = Axis(h >> 16);
                    if (used.Contains((x >> 8, z >> 8)) || !Fits(x, z, out var site)) continue;
                    used.Add((x >> 8, z >> 8));
                    if (!Strata.IronNear(x,z)) continue;
                    var ore = Strata.AroundLanding(x,z);
                    if (!ore.Ready) continue;
                    var sites = new LandingSite[FirstBerths];
                    sites[0] = site;
                    (range, cell, survey) = (NearRange, 0, h);
                    if (SurveyGroup(sites, 1) != sites.Length) continue;
                    Reserve(null);
                    Current = site;
                    yield return (site, ore);
                }
                Debug.Log($"RELIEF batch {batch} legal {used.Count}");
            }
        }
    }

    public static class LandingBake
    {
        const int Count = 256;
        static readonly FloraHistory woods = new();

        static (float score, string row) Rate(LandingSite site, Strata.LandingOres ore)
        {
            int x = (int)site.East, z = (int)site.North;
            float y = Height(x,z), back = 0;
            int open = 0, water = 0;
            double Distance(double e,double n) => Math.Sqrt((e-x)*(e-x)+(n-z)*(n-z));
            var rocks = new List<Crag>();
            int Tile(int m) => (int)Math.Floor((double)m/CragRule.Side);
            for (int j = Tile(z-330); j <= Tile(z+330); j++)
            for (int i = Tile(x-330); i <= Tile(x+330); i++)
                CragRule.Lay(i,j,rocks);
            rocks.RemoveAll(c => LandingSite.Clear(c.east,c.north,c.Reach) ||
                LavaTubes.Around(0,c.east,c.north,c.Reach+6).active);
            double rock = rocks.Where(c => Distance(c.east,c.north) <= 200 &&
                    c.height+c.High >= Math.Max(0,IntactHeight(c.east,c.north))+6)
                .Select(c => Distance(c.east,c.north)).DefaultIfEmpty().Min();

            bool Blocked(int world,double e,double n,float radius)
            {
                foreach (var c in rocks)
                {
                    double dx = e-c.east, dz = n-c.north, r = radius+c.Reach;
                    if (dx*dx+dz*dz < r*r) return true;
                }
                return false;
            }
            // Count a wood at the third standing trunk. Expand only for sparse sites.
            var trees = new List<FloraField.StandingTrunk>();
            double wood = 0;
            foreach (int radius in new[]{80,160,300})
            {
                FloraField.SolidTrunks(0,x,z,radius,woods,Blocked,trees);
                trees.RemoveAll(t => LandingSite.Clear(t.East,t.North,t.Radius));
                wood = trees.Select(t => Distance(t.East,t.North)).Where(d => d <= radius)
                    .OrderBy(d => d).Skip(2).FirstOrDefault();
                if (wood > 0) break;
            }
            for (int n = 24; n <= 64; n += 8)
            for (int e = -12; e <= 12; e += 6)
                if (TryLand(x+e,z+n,out float deck,out var up) && up.y > .96f &&
                    deck + LandingGear.Feet[0].y > 0 && Math.Abs(deck-site.Deck) < 3 &&
                    !Blocked(0,x+e,z+n,2) && !trees.Any(t =>
                        Math.Pow(t.East-x-e,2)+Math.Pow(t.North-z-n,2) < Math.Pow(t.Radius+2,2))) open++;

            foreach (int r in new[]{40,80,120,160,200,250,300,400,500,600})
            for (int b = 0; b < 24; b++)
            {
                double a = Math.PI*b/12, dx = Math.Sin(a), dz = Math.Cos(a);
                double e = x+r*dx, n = z+r*dz;
                float h = IntactHeight(e,n);
                if (water == 0 && h < -1) water = r;
                if (dz < -.5) back = Math.Max(back,h-y);
            }

            float score = open/15f + Mathf.Clamp01(back/40) + (rock > 0 ? 2 : 0)
                + (wood > 0 ? 2 : 0) + (water > 0 ? 2 : 0);
            return (score,FormattableString.Invariant($"{x},{z},{y:F2},{Vector3.Angle(site.Normal,Vector3.up):F2},{open},{rock:F1},{water},{wood:F1},{back:F1},{ore.Iron:F1},{ore.Copper:F1},{ore.Quartz:F1},{ore.Graphite:F1},{ore.Oil:F1},{score:F3}"));
        }

        public static void Run()
        {
            try
            {
                World = 0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(4);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var pool = LandingSite.Candidates().Take(Count+64).Select(p => (p.site, rating:Rate(p.site,p.ore))).ToList();
                if (pool.Count < Count) throw new Exception($"Only {pool.Count} legal berths");
                var picks = pool.OrderByDescending(p => p.rating.score).Take(Count)
                    .OrderBy(p => SiteSeed(0,(int)p.site.East,(int)p.site.North)).ToList();
                string folder = Environment.GetEnvironmentVariable("OUT") ?? ".";
                using var csv = File.CreateText(Path.Combine(folder,"landings.csv"));
                using var code = File.CreateText(Path.Combine(folder,"LandingPlaces.cs"));
                csv.WriteLine("seed,east,north,height,slopeDeg,openOf30,cragM,waterM,thirdTrunkM,riseBehind,iron,copper,quartz,graphite,oil,score");
                code.WriteLine("// Generated by Tools/Tests/Relief/run.py --landings\nnamespace Heliopause\n{\n    public readonly partial struct LandingSite\n    {");
                code.WriteLine($"        const int PlacesRevision = {ReliefMap.Revision};");
                code.WriteLine("        static readonly (int x, int z)[] places =\n        {");
                int seed = 0;
                foreach (var pick in picks)
                {
                    csv.WriteLine($"{++seed},{pick.rating.row}");
                    code.WriteLine($"            ({pick.site.East}, {pick.site.North}),");
                }
                code.WriteLine("        };\n    }\n}");
                Debug.Log($"RELIEF chose {Count} of {pool.Count} in {watch.Elapsed.TotalSeconds:F1}s");
                watch.Restart();
                foreach (var pick in picks)
                    if (!LandingSite.Fits((int)pick.site.East,(int)pick.site.North,out _))
                        throw new Exception("Selected berth failed recheck");
                Debug.Log($"RELIEF {Count} Swift safety rechecks in {watch.Elapsed.TotalMilliseconds:F2} ms");
                Debug.Log("PASS completed");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
