#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        // Less than four degrees either side of the equator on Vesper.
        const int SurveyEdge = 32768 * Spacing;

        // After exhausting the inner square, search fresh strips while leaving
        // room for the first scans inside the 200 km crag trial boundary.
        const int OuterEdge = 49152 * Spacing;

        // Shuffle strips so even a short run samples the whole region.
        // A landing within 150 m of iron needs each other outcrop within
        // 1500 m. Allow another 4 m for snapping the iron to the lattice.
        static IEnumerable<(int x,int z)> IronFields(int edge)
        {
            var veins = new List<Lode>();
            var seen = new HashSet<(int,int)>();
            var nearby = new List<Lode>();
            var strips = new List<(int e,int n)>();
            for (int e = -edge; e < edge; e += 4096)
            for (int n = -edge; n < edge; n += 4096)
            {
                if (edge > SurveyEdge && e >= -SurveyEdge && e < SurveyEdge &&
                    n >= -SurveyEdge && n < SurveyEdge) continue;
                strips.Add((e,n));
            }
            foreach (var (e,n) in strips.OrderBy(p => SiteSeed(0,p.e,p.n)))
            {
                Strata.Near(0,e+2048,n+2048,3500,veins);
                foreach (var vein in veins)
                {
                    if (vein.ore != Matter.Iron || !PulseVeins.Outcrop(0,vein,out double x,out double z)) continue;
                    var centre = (Lattice(x),Lattice(z));
                    if (!seen.Add(centre) || !Pools.NearestVent(x,z,1650).Seep) continue;
                    Strata.Near(0,x,z,1654,nearby);
                    bool copper=false, quartz=false, graphite=false;
                    foreach (var body in nearby)
                    {
                        if (body.ore is not (Matter.Copper or Matter.Quartz or Matter.Graphite) ||
                            !PulseVeins.Outcrop(0,body,out _,out _)) continue;
                        copper |= body.ore==Matter.Copper;
                        quartz |= body.ore==Matter.Quartz;
                        graphite |= body.ore==Matter.Graphite;
                        if (copper && quartz && graphite) break;
                    }
                    if (copper && quartz && graphite) yield return centre;
                }
            }
        }

        // The river mesh continues under the bank. Keep the ship's socket
        // outside that strip and every collision triangle under Swift dry.
        static bool DryBerth(LandingSite ship)
        {
            var port = ship.Pose * ShipType.Swift.Port.Contact;
            if (Waterline(ship.East+port.x,ship.North+port.z)>0) return false;
            for (int j=-8;j<=8;j+=Spacing)
            for (int i=-4;i<=8;i+=Spacing)
            {
                var point = RiverTriangle(ship.East+i,ship.North+j);
                if (point.x<=point.y) return false;
            }
            return true;
        }

        internal static bool FitsCrew(LandingSite host, uint seed)
        {
            var sites = new LandingSite[FirstBerths];
            sites[0] = host;
            (range, cell, survey) = (NearRange, 0, seed);
            if (SurveyGroup(sites, 1) != sites.Length) return false;
            for (int i=1;i<sites.Length;i++)
                if (!DryBerth(sites[i])) return false;
            return true;
        }

        // Check the actual list, without SurveyHome silently choosing the
        // next slot or the bake writing replacement files into the project.
        internal static void CheckListedStarts(HashSet<int> repair = null)
        {
            var room = new FirstRoom();
            // The quick runner stops on the first error log. Finish the
            // whole list before emitting a single report.
            var failures = new List<string>();
            for (int i=0;i<places.Length;i++)
            {
                var (x,z) = places[i];
                void Require(bool ok,string what)
                {
                    if (ok) return;
                    repair?.Add(i);
                    failures.Add($"Landing {i+1} at {x},{z} fails {what}");
                }
                Reserve(null);
                if (!Fits(x,z,out var site))
                {
                    Require(false,"Swift touchdown");
                    continue;
                }
                Current = site;
                Require(DryBerth(site),"dry ship and port");
                Require(FitsCrew(site,(uint)i+1),"crew berths");
                var ore = Strata.AroundLanding(x,z);
                Require(ore.Ready,"first scan");
                if (ore.Iron<=150) Require(room.PoweredStart(site),"iron and powered shelter");
                Require(LandingReach.Serves(site,out string fault),fault);
            }
            if (failures.Count>0 || places.Length==0)
            {
                string report = $"{failures.Count} faults in {places.Length} Swift landings on terrain {ReliefMap.Revision}\n" +
                    string.Join("\n",failures);
                if (repair != null && repair.Count > 0)
                {
                    Debug.Log("RELIEF " + report);
                    return;
                }
                Debug.LogError(report);
                throw new InvalidOperationException(report);
            }
            Debug.Log($"PASS {places.Length} Swift landings, shelter, crew, ore and oil");
        }

        // In the disposable survey project only. Preserve passing slots and
        // their crew seeds. Write substitutions for review, never edit source.
        internal static void RepairStarts()
        {
            var missing = new HashSet<int>();
            CheckListedStarts(missing);
            if (missing.Count == 0) return;
            using var output = File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT") ?? ".", "replacements.csv"));
            output.AutoFlush = true;
            foreach (var candidate in Candidates(missing))
            {
                var site = candidate.site;
                int slot = missing.OrderBy(i => i).Where(i => FitsCrew(site,(uint)i+1)).DefaultIfEmpty(-1).First();
                if (slot < 0) continue;
                var (x,z) = places[slot];
                places[slot] = ((int)site.East,(int)site.North);
                output.WriteLine($"{slot+1},{x},{z},{places[slot].x},{places[slot].z}");
                missing.Remove(slot);
                if (missing.Count == 0) break;
            }
            CheckListedStarts();
        }

        internal static IEnumerable<(LandingSite site, (float score,string row) rating)> Candidates(HashSet<int> replace = null)
        {
            // A previous survey can supply coordinates, never cached verdicts.
            // Read before opening the output so it can be the same file.
            string resume = Environment.GetEnvironmentVariable("VESPER_LANDING_RESUME");
            var previous = string.IsNullOrEmpty(resume) ? Array.Empty<string>() : File.ReadAllLines(resume);
            using var progress = File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT") ?? ".", "accepted.csv"));
            progress.AutoFlush = true;
            var room = new FirstRoom();
            var used = new HashSet<(int,int)>();
            if (replace != null)
                for (int i=0; i<places.Length; i++)
                    if (!replace.Contains(i)) used.Add((places[i].x >> 8, places[i].z >> 8));
            var tiles = new Dictionary<(int,int),List<Crag>>();
            const int side = 77, draws = 512;
            int edge = replace != null && Environment.GetEnvironmentVariable("VESPER_LANDING_OUTER") == "1"
                ? OuterEdge : SurveyEdge;
            // Bound each iron field before sampling terrain. Allow for the
            // ship port in any pose and rounding the outcrop to the lattice.
            float reach = FirstRoom.MaxSpan + ShipType.Swift.Port.Contact.magnitude;
            float radius = reach + Spacing;

            // Recheck listed and resumed sites from either survey region.
            int limit = LandingBake.CheckList || previous.Length > 0 ? OuterEdge : edge;

            // Which rule refused the last place.
            string refusal = "";
            bool Accept(int x,int z,int draw,out LandingSite site,out (float score,string row) rating)
            {
                site = default;
                rating = default;
                if (x < -limit || x >= limit || z < -limit || z >= limit || x%Spacing != 0 || z%Spacing != 0) return false;
                refusal = "level ground";
                if (used.Contains((x >> 8, z >> 8)) || !Fits(x, z, out site) || !DryBerth(site)) return false;
                refusal = "ore in reach";
                var ore = Strata.AroundLanding(x,z);
                if (!ore.Ready || ore.Iron>reach) return false;
                Reserve(null);
                Current = site;
                var (score,row) = LandingBake.Rate(site,tiles);
                refusal = "view";
                if (score<=0) return false;
                refusal = "powered start";
                if (!room.PoweredStart(site)) return false;
                if (!LandingReach.Serves(site,out refusal)) return false;
                refusal = "crew berths";
                if (!FitsCrew(site, SiteSeed(0,x,z))) return false;
                used.Add((x >> 8, z >> 8));
                row += FormattableString.Invariant($",{ore.Iron:F1},{ore.Copper:F1},{ore.Quartz:F1},{ore.Graphite:F1},{ore.Oil:F1},{score:F3}");
                progress.WriteLine($"{draw},{row}");
                rating = (score,row);
                return true;
            }

            if (LandingBake.CheckList)
            {
                int failed = 0;
                for (int i = 0; i < places.Length; i++)
                {
                    var (x,z) = places[i];
                    tiles.Clear();
                    if (Accept(x,z,0,out var site,out var rating)) yield return (site,rating);
                    else
                    {
                        failed++;
                        Debug.Log($"RELIEF landing {i+1} at {x},{z} fails {refusal}");
                    }
                    if (!Fits(x,z,out site) || FitsCrew(site,(uint)i+1)) continue;
                    failed++;
                    var trades = new List<int>();
                    for (int j = 0; j < places.Length; j++)
                        if (j!=i && Fits(places[j].x,places[j].z,out var other) && FitsCrew(site,(uint)j+1) && FitsCrew(other,(uint)i+1)) trades.Add(j+1);
                    Debug.Log($"RELIEF landing {i+1} has no crew berths for its own seed, can trade with {string.Join(" ",trades)}");
                }
                if (failed>0) throw new Exception($"{failed} listed landings failed");
                yield break;
            }

            int start = 0;
            var prior = new List<(int x,int z)>();
            foreach (string line in previous)
            {
                var parts = line.Split(',');
                if (parts.Length != 17 && parts.Length != 18) continue;
                int draw = int.Parse(parts[0]);
                if (draw < 0 || draw >= side*side) continue;
                start = Math.Max(start,draw/draws*draws);
                int x=int.Parse(parts[1]), z=int.Parse(parts[2]);
                prior.Add((x,z));
                tiles.Clear();
                if (Accept(x,z,draw,out var site,out var rating))
                    yield return (site,rating);
            }
            Debug.Log($"RELIEF retained {used.Count} of {previous.Length}");
            if (Environment.GetEnvironmentVariable("VESPER_LANDING_RERANK")=="1") yield break;
            if (replace != null) prior.AddRange(replace.Select(i => places[i]));
            // Try nearby clearings first. A shift of a few metres can bring a
            // grove into view or put the ramp on the other side of a bank.
            foreach (var (x,z) in prior)
            {
                tiles.Clear();
                for (int ring=1; ring<=16; ring++)
                for (int i=-ring; i<=ring; i++)
                for (int j=-ring; j<=ring; j++)
                {
                    if (Math.Max(Math.Abs(i),Math.Abs(j))!=ring) continue;
                    if (Accept(x+i*Spacing,z+j*Spacing,0,out var site,out var rating))
                        yield return (site,rating);
                }
            }
            Debug.Log($"RELIEF after nearby search {used.Count}");
            // Stream the first batch while Strata still has each field cached.
            var scanned = new List<(int x,int z)>();
            int batches = (side*side + draws - 1)/draws;
            for (int pass=0; pass<batches; pass++)
            {
                int batch = (start/draws + pass)%batches * draws;
                var fields = pass==0 ? IronFields(edge) : scanned;
                foreach (var field in fields)
                {
                    if (pass==0) scanned.Add(field);
                    uint h = SiteSeed(0,field.x,field.z);
                    tiles.Clear();
                    for (int draw = batch; draw < Math.Min(batch+draws,side*side); draw++)
                    {
                        int offset = ((int)(h % (side*side)) + draw*2357) % (side*side);
                        int dx = (offset % side - side/2)*Spacing, dz = (offset / side - side/2)*Spacing;
                        if (dx*dx + dz*dz > radius*radius) continue;
                        int x = field.x+dx, z = field.z+dz;
                        if (Accept(x,z,draw,out var site,out var rating)) yield return (site,rating);
                    }
                }
                Debug.Log($"RELIEF batch {batch} legal {used.Count}");
            }
        }
    }

    public static class LandingBake
    {
        internal static bool CheckList => Environment.GetEnvironmentVariable("VESPER_CHECK_LIST")=="1";
        static readonly FloraHistory woods = new();

        internal static (float score, string row) Rate(LandingSite site, Dictionary<(int,int),List<Crag>> tiles, Action<string> report=null)
        {
            int x = (int)site.East, z = (int)site.North;
            // Starboard ramp toe, looking out to the east.
            double east=x+7.2, north=z-4.1;
            if (!TryLand(east,north,out float deck,out var up)) { report?.Invoke("no ground"); return default; }
            float y=deck+LandingGear.Feet[0].y, eye=y+1.7f;
            var bed=Habitat.Sample(east,north,y,up);
            if (bed.Zone.Celsius<=0 || bed.Grass<.12f || y<=Waterline(east,north)) { report?.Invoke($"habitat {bed.Zone.Celsius} C grass {bed.Grass} y {y}"); return default; }
            int open = 0, water = 0;
            double Distance(double e,double n) => Math.Sqrt((e-east)*(e-east)+(n-north)*(n-north));
            var rocks = new List<Crag>();
            int Tile(int m) => (int)Math.Floor((double)m/CragRule.Side);
            for (int j = Tile(z-96); j <= Tile(z+96); j++)
            for (int i = Tile(x-96); i <= Tile(x+96); i++)
            {
                // Only the unclaimed rock is shared. Hull and ramp clearance
                // below depend on the candidate, so work on a private copy.
                if (!tiles.TryGetValue((i,j),out var tile))
                {
                    tile = new List<Crag>();
                    CragRule.Lay(i,j,tile);
                    tiles.Add((i,j),tile);
                }
                rocks.AddRange(tile);
            }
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
            // A listed clearing still needs a grove within 42 m. At a wood
            // edge the trees can stand on one side of the ramp.
            bool oneSided = left==0 || right==0;
            if (left+right<2 || (oneSided && !CheckList)) { report?.Invoke($"trees {left}/{right}"); return default; }

            // A single usable pad is enough. More empty ground earns nothing.
            for (int n = 18; n <= 36; n += 6)
            for (int e = -6; e <= 12; e += 6)
                if (TryLand(x+e,z+n,out float pad,out var normal) && normal.y>.97f &&
                    pad+LandingGear.Feet[0].y>Waterline(x+e,z+n) && Math.Abs(pad-site.Deck)<3 &&
                    !Blocked(0,x+e,z+n,3) && !trees.Any(t =>
                        Math.Pow(t.East-x-e,2)+Math.Pow(t.North-z-n,2)<Math.Pow(t.Radius+3,2))) open++;
            if (open==0) { report?.Invoke("no open pad"); return default; }

            // Sweep the player's field of view. Keep the highest apparent slope
            // so hidden water and the far side of a bank cannot earn points.
            int far=0, near=0, closeWood=0, wood=0, filled=0, middle=0, walled=0;
            for (int b=-9;b<=9;b++)
            {
                double angle=b*Math.PI/36, dx=Math.Cos(angle), dz=Math.Sin(angle);
                double skyline=double.NegativeInfinity;
                bool screen=false, closeTree=false, leaves=false, vista=false, wet=false, wall=false;
                void Obstacle(double e,double n,float radius,float top,bool tree)
                {
                    double along=(e-east)*dx+(n-north)*dz;
                    if (along<=0 || along>48 || Math.Abs((e-east)*dz-(n-north)*dx)>radius) return;
                    double slope=(top-eye)/along;
                    if (slope>.065 && top>eye+2)
                    {
                        if (tree)
                        {
                            // Only ground in front of this trunk can hide its top.
                            // The vista skyline also includes objects behind it.
                            bool visible=true;
                            for (int r=1;r<along;r++)
                                if (IntactHeight(east+r*dx,north+r*dz)>=eye+slope*r)
                                {
                                    visible=false;
                                    break;
                                }
                            leaves |= visible;
                            closeTree |= visible && along<=32;
                        }
                        else screen=true;
                    }
                    // Above 27 degrees a rock this near leaves no sky over it.
                    wall |= !tree && along<=24 && slope>.5;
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
                if (screen || leaves) filled++;
                if (leaves && Math.Abs(b)<=5) middle++;
                if (screen) near++;
                if (closeTree) closeWood++;
                if (leaves) wood++;
                if (wall && Math.Abs(b)<=5) walled++;
                if (vista) far++;
                if (wet) water++;
            }
            // Rock beside the ramp frames the view. Across a good part of its middle
            // the first step outside meets a wall in its own shade.
            if (walled>0 && CheckList) Debug.Log($"RELIEF rock before ramp {x},{z} on {walled} of 11 rays");
            if (walled>=4) { report?.Invoke($"wall {walled}"); return default; }
            // Count the union so a tree in front of a rock only fills one
            // bearing.
            // Keep a foreground and a vista. An opening onto visible
            // water can frame the grove even with no tall tree straight ahead.
            if (near==0 || far==0 || (wood==0 && water==0)) { report?.Invoke($"near {near} far {far} wood {wood} water {water}"); return default; }
            // Keep the full framing requirement for a fresh survey. Short
            // trees and woods beyond 48 m can fill the view without a hit
            // on these trunk rays. Flag listed views for inspection instead.
            if (oneSided || closeWood==0 || wood<4 || filled<6 || middle==0)
            {
                if (!CheckList) { report?.Invoke("thin view"); return default; }
                report?.Invoke($"thin view middle {middle} filled {filled}");
                Debug.Log($"RELIEF review ramp {x},{z} trees left/right {left}/{right} tree rays {wood} within 32 m {closeWood} middle {middle} filled {filled}");
            }
            float score=3*Math.Min(water,4)+Math.Min(far,6)+Math.Min(closeWood,4)+Math.Min(filled,12)+Math.Min(middle,5)+bed.Grass;
            return (score,FormattableString.Invariant($"{x},{z},{y:F2},{left},{right},{open},{near},{wood},{far},{water},{closeWood}"));
        }

        public static void CheckRivers()
        {
            var world = World;
            var ship = Fleet.Chosen;
            var trial = CragRule.Trial;
            int revision = ReliefMap.Revision;
            try
            {
                World = 0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(LandingSite.PreviewTerrain);
                CragRule.Trial = (0,0,200000);
                LandingSite.CheckListedStarts();
            }
            finally
            {
                CragRule.Trial = trial;
                GroundLedger.Release();
                ReliefMap.Use(revision);
                Fleet.Select(ship);
                World = world;
            }
        }

        // Give the old Sounder record a mooring on each previous terrain.
        // Reopen from disk with the preview loaded and no cached landing.
        static void CheckSavedLandings()
        {
            string root = Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            string samples = Environment.GetEnvironmentVariable("HELIOPAUSE_OLD_SAVES");
            for (int revision=0; revision<LandingSite.PreviewTerrain; revision++)
            {
                ReliefMap.Use(revision);
                var old = LandingSite.Find(LandingSite.First);
                string dir = Directory.CreateDirectory(Path.Combine(root,$"terrain-{revision}")).FullName;
                File.Copy(Path.Combine(samples,"Sounder.sav"),Path.Combine(dir,"Journey.sav"));
                var store = new JourneyStore(dir);
                var record = store.Latest;
                record.Terrain = revision;
                record.Port = new Mooring { East=old.East, North=old.North, Deck=old.Deck, Pose=old.Pose };
                if (!store.Write(record)) throw new Exception($"Cannot save terrain {revision}");
                ReliefMap.Use(LandingSite.PreviewTerrain);
                var saved = new JourneyStore(dir).Latest;
                if (saved?.Terrain!=revision) throw new Exception($"Lost terrain {revision}");
                ReliefMap.Use(saved.Terrain);
                var site = LandingSite.Recover(saved.Port);
                if (!site.Valid || site.East!=old.East || site.North!=old.North || site.Deck!=old.Deck)
                    throw new Exception($"Moved landing on terrain {revision}");
                Debug.Log($"PASS terrain {revision} reopened at {site.East},{site.North}");
            }
        }

        public static void Run()
        {
            try
            {
                World = 0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(LandingSite.PreviewTerrain);
                CragRule.Trial = (0,0,200000);
                string mode = Environment.GetEnvironmentVariable("VESPER_LIST_MODE");
                if (mode == "verify" || mode == "repair")
                {
                    if (mode == "repair") LandingSite.RepairStarts();
                    else LandingSite.CheckListedStarts();
                    Debug.Log("PASS completed");
                    return;
                }
                int Count = !CheckList && Environment.GetEnvironmentVariable("VESPER_RAMP_PREVIEW")=="1"
                    ? 24 : LandingSite.Clearings.Length;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                // Keep the same reserve on resume. Stopping at exactly
                // Count would leave water and coverage with no say in the cut.
                var pool = LandingSite.Candidates().Take(Count+Count/4).ToList();
                if (pool.Count < Count) throw new Exception($"Only {pool.Count} legal berths");
                var picks = CheckList ? pool : pool.OrderByDescending(p => p.rating.score).Take(Count)
                    .OrderBy(p => SiteSeed(0,(int)p.site.East,(int)p.site.North)).ToList();
                // ForCrew starts its search with the one-based session seed.
                // Keep the same rated sites and only trade slots if both groups fit.
                for (int i = 0; i < picks.Count; i++)
                {
                    uint seedAtSlot = (uint)i + 1;
                    if (LandingSite.FitsCrew(picks[i].site, seedAtSlot)) continue;
                    int j = (i + 1) % picks.Count;
                    while (j != i && !(LandingSite.FitsCrew(picks[i].site, (uint)j + 1) &&
                                      LandingSite.FitsCrew(picks[j].site, seedAtSlot)))
                        j = (j + 1) % picks.Count;
                    if (j == i) throw new Exception($"No crew swap for seed {seedAtSlot}");
                    Debug.Log($"RELIEF swapping crew seeds {seedAtSlot} and {j+1}");
                    (picks[i], picks[j]) = (picks[j], picks[i]);
                }
                string folder = Environment.GetEnvironmentVariable("OUT") ?? ".";
                using var csv = File.CreateText(Path.Combine(folder,"landings.csv"));
                using var code = File.CreateText(Path.Combine(folder,"LandingPlaces.cs"));
                csv.WriteLine("seed,east,north,toeHeight,left,right,pads,screenRays,treeRays,farRays,waterRays,treeRaysWithin32m,iron,copper,quartz,graphite,oil,score");
                code.WriteLine("// Generated by Tools/Tests/Relief/run.py --landings\nnamespace Heliopause\n{\n    public readonly partial struct LandingSite\n    {");
                code.WriteLine($"        const int PlacesRevision = {ReliefMap.SurfaceRevision};");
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
                if (CheckList) CheckSavedLandings();
                Debug.Log("PASS completed");
            }
            finally { CragRule.Trial = null; GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
