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
        internal static IEnumerable<LandingSite> Candidates()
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
                    yield return site;
                }
                Debug.Log($"RELIEF batch {batch} legal {used.Count}");
            }
        }
    }

    public static class LandingBake
    {
        const int Count = 256;
        static readonly Matter[] minerals = { Matter.Iron, Matter.Copper, Matter.Quartz, Matter.Graphite };
        static readonly List<Lode> bodies = new();

        // Distances are radial samples. A six metre face over eight metres
        // stands in for a high crag, productive tree habitat for a wood.
        static (float score, string row) Rate(LandingSite site)
        {
            int x = (int)site.East, z = (int)site.North;
            float y = Height(x,z), back = 0;
            int open = 0, rock = 0, wood = 0, water = 0;
            for (int n = 24; n <= 64; n += 8)
            for (int e = -12; e <= 12; e += 6)
                if (TryLand(x+e,z+n,out float deck,out var up) && up.y > .96f &&
                    deck + LandingGear.Feet[0].y > 0 && Math.Abs(deck-site.Deck) < 3) open++;

            foreach (int r in new[]{40,80,120,160,200,250,300,400,500,600})
            for (int b = 0; b < 24; b++)
            {
                double a = Math.PI*b/12, dx = Math.Sin(a), dz = Math.Cos(a);
                double e = x+r*dx, n = z+r*dz;
                float h = IntactHeight(e,n);
                if (water == 0 && h < -1) water = r;
                if (dz < -.5) back = Math.Max(back,h-y);
                if (r <= 200 && rock == 0 && h > 0 &&
                    h - IntactHeight(e-8*dx,n-8*dz) >= 6 && IntactHeight(e-8*dx,n-8*dz) >= 0) rock = r;
                if (r <= 300 && wood == 0 && h > 0 && TryLand(e,n,out float bedDeck,out var bedUp))
                {
                    var bed = Habitat.Sample(e,n,bedDeck + LandingGear.Feet[0].y,bedUp);
                    if (bed.Suitable(0) && bed.Abundance(0) > .5f) wood = r;
                }
            }

            var ore = new double[minerals.Length];
            Array.Fill(ore,double.PositiveInfinity);
            PulseVeins.Search(0,x,z,1500,bodies);
            foreach (var body in bodies)
            {
                int k = Array.IndexOf(minerals,body.ore);
                if (k < 0 || !PulseVeins.Outcrop(0,body,out double e,out double n) || IntactHeight(e,n) <= 0) continue;
                double distance = Math.Sqrt((e-x)*(e-x)+(n-z)*(n-z));
                if (distance <= 1500) ore[k] = Math.Min(ore[k],distance);
            }
            float score = open/15f + Mathf.Clamp01(back/40) + (rock > 0 ? 2 : 0)
                + (wood > 0 ? 2 : 0) + (water > 0 ? 2 : 0)
                + (ore[0] <= 150 ? 5 : 0) + ore.Count(double.IsFinite);
            string distances = string.Join(",",ore.Select(d => double.IsFinite(d) ? d.ToString("F0") : ""));
            return (score,FormattableString.Invariant($"{x},{z},{y:F2},{Vector3.Angle(site.Normal,Vector3.up):F2},{open},{rock},{water},{wood},{back:F1},{distances},{score:F2}"));
        }

        public static void Run()
        {
            try
            {
                World = 0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(3);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var pool = LandingSite.Candidates().Take(Count*4).Select(site => (site, rating:Rate(site))).ToList();
                if (pool.Count < Count) throw new Exception($"Only {pool.Count} legal berths");
                var picks = pool.OrderByDescending(p => p.rating.score).Take(Count)
                    .OrderBy(p => SiteSeed(0,(int)p.site.East,(int)p.site.North)).ToList();
                string folder = Environment.GetEnvironmentVariable("OUT") ?? ".";
                using var csv = File.CreateText(Path.Combine(folder,"landings.csv"));
                using var code = File.CreateText(Path.Combine(folder,"LandingPlaces.cs"));
                csv.WriteLine("seed,east,north,height,slopeDeg,openOf30,faceM,waterM,treeHabitatM,riseBehind,iron,copper,quartz,graphite,score");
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
