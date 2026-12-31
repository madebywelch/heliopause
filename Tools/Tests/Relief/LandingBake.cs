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
        internal static IEnumerable<(LandingSite site, (float score,string row) rating)> Candidates()
        {
            var used = new HashSet<(int,int)>();
            for (int batch = 0; batch < 1024; batch++)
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
                    if (!Strata.IronNear(x,z)) continue;
                    Reserve(null);
                    Current = site;
                    var (score,row) = LandingBake.Rate(site);
                    if (score<=0) continue;
                    var ore = Strata.AroundLanding(x,z);
                    if (!ore.Ready) continue;
                    var sites = new LandingSite[FirstBerths];
                    sites[0] = site;
                    (range, cell, survey) = (NearRange, 0, h);
                    if (SurveyGroup(sites, 1) != sites.Length) continue;
                    used.Add((x >> 8, z >> 8));
                    yield return (site, (score,row+FormattableString.Invariant($",{ore.Iron:F1},{ore.Copper:F1},{ore.Quartz:F1},{ore.Graphite:F1},{ore.Oil:F1},{score:F3}")));
                }
                Debug.Log($"RELIEF batch {batch} legal {used.Count}");
            }
        }
    }

    public static class LandingBake
    {
        static readonly int Count = Environment.GetEnvironmentVariable("VESPER_RAMP_PREVIEW")=="1" ? 24 : 256;
        static readonly FloraHistory woods = new();

        internal static (float score, string row) Rate(LandingSite site)
        {
            int x = (int)site.East, z = (int)site.North;
            // Starboard ramp toe, looking out to the east.
            double east=x+7.2, north=z-4.1;
            if (!TryLand(east,north,out float deck,out var up)) return default;
            float y=deck+LandingGear.Feet[0].y, eye=y+1.7f;
            var bed=Habitat.Sample(east,north,y,up);
            if (bed.Zone.Celsius<=0 || bed.Grass<.12f || y<=Waterline(east,north)) return default;
            int open = 0, water = 0;
            double Distance(double e,double n) => Math.Sqrt((e-east)*(e-east)+(n-north)*(n-north));
            var rocks = new List<Crag>();
            int Tile(int m) => (int)Math.Floor((double)m/CragRule.Side);
            for (int j = Tile(z-96); j <= Tile(z+96); j++)
            for (int i = Tile(x-96); i <= Tile(x+96); i++)
                CragRule.Lay(i,j,rocks);
            rocks.RemoveAll(c => LandingSite.Clear(c.east,c.north,c.Reach) ||
                LavaTubes.Around(0,c.east,c.north,c.Reach+6).active);
            bool Blocked(int world,double e,double n,float radius)
            {
                foreach (var c in rocks)
                {
                    double dx = e-c.east, dz = n-c.north, r = radius+c.Reach;
                    if (dx*dx+dz*dz < r*r) return true;
                }
                return false;
            }
            var trees = new List<FloraField.StandingTrunk>();
            FloraField.SolidTrunks(0,east,north,48,woods,Blocked,trees);
            trees.RemoveAll(t => LandingSite.Clear(t.East,t.North,t.Radius));
            int left=0,right=0;
            foreach (var t in trees)
            {
                if (Distance(t.East,t.North)>42 || t.Top<=eye) continue;
                if (t.North>north+5) left++;
                if (t.North<north-5) right++;
            }
            if (left==0 || right==0) return default;

            // A single usable pad is enough. More empty ground earns nothing.
            for (int n = 18; n <= 36; n += 6)
            for (int e = -6; e <= 12; e += 6)
                if (TryLand(x+e,z+n,out float pad,out var normal) && normal.y>.97f &&
                    pad+LandingGear.Feet[0].y>Waterline(x+e,z+n) && Math.Abs(pad-site.Deck)<3 &&
                    !Blocked(0,x+e,z+n,3) && !trees.Any(t =>
                        Math.Pow(t.East-x-e,2)+Math.Pow(t.North-z-n,2)<Math.Pow(t.Radius+3,2))) open++;
            if (open==0) return default;

            // Sweep the player's field of view. Keep the highest apparent slope
            // so hidden water and the far side of a bank cannot earn points.
            int far=0, near=0, wood=0;
            for (int b=-9;b<=9;b++)
            {
                double angle=b*Math.PI/36, dx=Math.Cos(angle), dz=Math.Sin(angle);
                double skyline=double.NegativeInfinity;
                bool screen=false, leaves=false, vista=false, wet=false;
                void Obstacle(double e,double n,float radius,float top,bool tree)
                {
                    double along=(e-east)*dx+(n-north)*dz;
                    if (along<=0 || along>48 || Math.Abs((e-east)*dz-(n-north)*dx)>radius) return;
                    double slope=(top-eye)/along;
                    if (slope>.065 && top>eye+2)
                    {
                        if (tree) leaves=true;
                        else screen=true;
                    }
                    skyline=Math.Max(skyline,slope);
                }
                foreach (var c in rocks) Obstacle(c.east,c.north,c.Reach*.55f,c.height+c.High,false);
                foreach (var t in trees) Obstacle(t.East,t.North,t.Radius+1,t.Top,true);
                for (int r=4;r<=640;r+=r<48?4:r<160?16:40)
                {
                    double e=east+dx*r,n=north+dz*r;
                    float h=IntactHeight(e,n), level=Waterline(e,n);
                    double slope=(Math.Max(h,level)-eye)/r;
                    if (r<=48 && h>eye+2 && slope>.08) screen=true;
                    if (slope<=skyline) continue;
                    if (r>=160) vista=true;
                    if (level>h+.3f && r>=48) wet=true;
                    skyline=slope;
                }
                if (screen) near++;
                if (leaves) wood++;
                if (vista) far++;
                if (wet) water++;
            }
            if (near==0 || far==0 || wood==0) return default;
            float score=3*Math.Min(water,4)+Math.Min(far,6)+Math.Min(near,4)+Math.Min(wood,5)+bed.Grass;
            return (score,FormattableString.Invariant($"{x},{z},{y:F2},{left},{right},{open},{near},{wood},{far},{water}"));
        }

        public static void Run()
        {
            try
            {
                World = 0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(4);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var pool = LandingSite.Candidates().Take(Count+Count/4).ToList();
                if (pool.Count < Count) throw new Exception($"Only {pool.Count} legal berths");
                var picks = pool.OrderByDescending(p => p.rating.score).Take(Count)
                    .OrderBy(p => SiteSeed(0,(int)p.site.East,(int)p.site.North)).ToList();
                string folder = Environment.GetEnvironmentVariable("OUT") ?? ".";
                using var csv = File.CreateText(Path.Combine(folder,"landings.csv"));
                using var code = File.CreateText(Path.Combine(folder,"LandingPlaces.cs"));
                csv.WriteLine("seed,east,north,toeHeight,left,right,pads,screenRays,treeRays,farRays,waterRays,iron,copper,quartz,graphite,oil,score");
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
