#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Compare identical areas before and after. TreelineSites.csv is the complete
    // revision 4 list in 019a22ecc, including sites since retired as starts.
    public static class TreelineSurvey
    {
        sealed class Counts
        {
            internal int land, warmWetFlat, cap, exposed, turf, suitable, checkedRoots, bare;
            internal int shrubs, low;
        }

        static readonly float[] limits={0,10,20,30,36,42,49,60,75,95,float.PositiveInfinity};
        static readonly FloraHistory history=new();
        static readonly List<FloraField.StandingTrunk> trees=new();
        static readonly Dictionary<(int,int),List<Crag>> tiles=new();

        static bool Blocked(int world,double e,double n,float radius)
        {
            int Tile(double x)=>(int)Math.Floor(x/CragRule.Side);
            for(int j=Tile(n-48);j<=Tile(n+48);j++)
            for(int i=Tile(e-48);i<=Tile(e+48);i++)
            {
                if(!tiles.TryGetValue((i,j),out var rocks))
                {
                    tiles.Add((i,j),rocks=new List<Crag>());
                    CragRule.Lay(i,j,rocks);
                    rocks.RemoveAll(c=>LavaTubes.Around(0,c.east,c.north,c.Reach+6).active);
                }
                foreach(var c in rocks)
                {
                    double dx=e-c.east,dz=n-c.north,r=radius+c.Reach;
                    if(dx*dx+dz*dz<r*r) return true;
                }
            }
            return false;
        }

        static bool Bare(double e,double n)
        {
            const float radius=12;
            FloraField.SolidTrunks(0,e,n,radius,history,Blocked,trees);
            foreach(var tree in trees)
            {
                double x=e-tree.East,z=n-tree.North;
                if(x*x+z*z<=radius*radius) return false;
            }
            return true;
        }

        static void Survey()
        {
            var active=new HashSet<(int,int)>();
            foreach(var site in LandingSite.Clearings) active.Add(site);
            var totals=new Counts[2,limits.Length-1];
            for(int ring=0;ring<2;ring++)
            for(int b=0;b<limits.Length-1;b++) totals[ring,b]=new Counts();
            using var csv=File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT")??".","treeline.csv"));
            csv.WriteLine("site,active,ring,east,north,ground,elevation,normalY,warmth,moisture,wind,soil,rock,grass,fit,suitable,bare12");
            int index=0;
            foreach(string row in File.ReadLines(Environment.GetEnvironmentVariable("TREELINE_SITES")))
            {
                var pair=row.Split(',');
                int x=int.Parse(pair[0]),z=int.Parse(pair[1]);
                tiles.Clear();
                var random=new System.Random(7321+index++);
                for(int ring=0;ring<2;ring++)
                for(int k=0;k<256;k++)
                {
                    // Equal area within each annulus. Skip the ship itself.
                    double inner=ring==0?40:382,outer=ring==0?382:2000;
                    double r=Math.Sqrt(inner*inner+(outer*outer-inner*inner)*(k+random.NextDouble())/256);
                    double angle=2*Math.PI*random.NextDouble();
                    double e=x+r*Math.Cos(angle),n=z+r*Math.Sin(angle);
                    if(!TryLand(e,n,out float deck,out var normal)) continue;
                    var h=Habitat.Sample(e,n,deck+LandingGear.Feet[0].y,normal);
                    if(h.Clearance<=.40f || h.Elevation<0) continue;
                    int b=0;
                    while(h.Elevation>=limits[b+1]) b++;
                    var c=totals[ring,b];
                    c.land++;
                    if(h.Suitable(1)) c.shrubs++;
                    if(h.Suitable(2)) c.low++;
                    float w=PlantLine.Warmth(0,in h.Zone,PointOn(0,e/RadiusOf(0),n/RadiusOf(0)));
                    bool fit=normal.y>.92f && h.Moisture>.53f && h.Zone.Frost<=.6f && PlantLine.Hold(0,w)>0;
                    int bare=-1;
                    if(fit)
                    {
                        c.warmWetFlat++;
                        if(h.Elevation>=49) c.cap++;
                        if(h.Wind>=.47f) c.exposed++;
                        if(!Habitat.Rootable(h.Cover)) c.turf++;
                        if(h.Suitable(0)) c.suitable++;
                        // Subsample the numerous lowland sites independently of
                        // suitability. Check every potential upper slope stand.
                        if(h.Elevation>=30 || k%8==0)
                        {
                            c.checkedRoots++;
                            bare=Bare(e,n)?1:0;
                            c.bare+=bare;
                        }
                    }
                    csv.WriteLine(FormattableString.Invariant($"{index},{active.Contains((x,z))},{ring},{e:F2},{n:F2},{h.Ground:F2},{h.Elevation:F2},{normal.y:F4},{w:F2},{h.Moisture:F4},{h.Wind:F4},{h.Soil:F4},{h.Rock:F4},{h.Grass:F4},{fit},{h.Suitable(0)},{bare}"));
                }
                if(index%12==0) Debug.Log($"RELIEF treeline {index} sites");
            }
            Debug.Log("RELIEF ring elevation land fit above49 windFail turfFail suitable sampled bare barePercent shrubSites lowSites");
            for(int ring=0;ring<2;ring++)
            for(int b=0;b<limits.Length-1;b++)
            {
                var c=totals[ring,b];
                Debug.Log($"RELIEF {(ring==0?"40-382":"382-2000")} {limits[b]}-{limits[b+1]} {c.land} {c.warmWetFlat} {c.cap} {c.exposed} {c.turf} {c.suitable} {c.checkedRoots} {c.bare} {100f*c.bare/c.checkedRoots:F1} {c.shrubs} {c.low}");
            }
        }

        // HELIOPAUSE_VARIED_LANDINGS=1 WOOD_CENSUS=1 python3 Tools/Tests/Relief/run.py --treeline
        // The family sheet groups four woody shrubs separately. Grass blades,
        // fern patches and ground mats do not enter either denominator.
        static void Woods()
        {
            if(!LandingSite.Varied) throw new InvalidOperationException("Enable varied landings");
            var random=new System.Random(271828);
            var seen=new HashSet<(double,double)>();
            int[] radii={50,300,2000};
            string[] stages={"0549","before-stack","before-all","stack","all"};
            var names=new List<string>();
            foreach(var tree in FloraGeometry.Trees) names.Add(tree.Name);
            int specialists=names.IndexOf("Organwood");
            var low=new HashSet<string>{"Rushbrush","Skirtleaf","Burrowbush","Knifefan"};
            string output=Environment.GetEnvironmentVariable("OUT")??".";
            using var table=File.CreateText(Path.Combine(output,"woods.csv"));
            table.WriteLine("seed,east,north,stage,radius,layer,kinds,roots,leader,percent,"+string.Join(",",names));
            using var roots=new StreamWriter(new System.IO.Compression.GZipStream(
                File.Create(Path.Combine(output,"beds.csv.gz")),System.IO.Compression.CompressionLevel.Fastest));
            roots.WriteLine("seed,radius,x,z,stack,all,soil,wet,height,wind,up,wood,grass,temp,clearance,flow,cut");
            // First is the replay seed. Also record seed 4 explicitly. Draw
            // twelve other starts without replacement through the ship survey.
            for(int index=0,tries=0;index<14;)
            {
                if(++tries>500) throw new InvalidOperationException("Too few different landings");
                uint seed=index==0?LandingSite.First:index==1?4u:(uint)random.Next(1,LandingSite.Clearings.Length+1);
                var site=LandingSite.Find(seed);
                if(!seen.Add((site.East,site.North)))
                {
                    if(index==1) index++;
                    continue;
                }
                index++;
                tiles.Clear();
                var counts=new int[stages.Length,radii.Length,names.Count];
                void Count(double square,double e,double n,int x,int z,int rows,Habitat h,int kind)
                {
                    int ring=square<=2500?0:square<=90000?1:2;
                    int trunk=kind==1?1:0;
                    // Replay the stack's previous tie break on these same roots.
                    int before=trunk;
                    uint cell=SiteSeed(0,x,z),best=0;
                    int beforeStack=trunk;
                    if(trunk==0)
                    {
                        for(int k=2;k<FloraGeometry.Trees.Length;k++)
                        {
                            if(!FloraGeometry.Trees[k].Fits(h,x,z,2*FloraField.TreeRows/rows,e,n)) continue;
                            uint score=FloraLineage.Branch(cell,k);
                            if(before==0 || score>best) (before,best)=(k,score);
                            if(k<specialists) beforeStack=before;
                        }
                    }
                    // Replay the earlier stack without the bank and gully specialists.
                    int stack=kind<specialists?kind:
                        rows==FloraField.TreeRows?beforeStack:FloraField.GroveKind(in h,x,z);
                    AboveValley(0,e,n,h.Ground,out float flow,out float cut);
                    for(int r=ring;r<radii.Length;r++)
                    {
                        counts[0,r,trunk]++;
                        counts[1,r,beforeStack]++;
                        counts[2,r,before]++;
                        counts[3,r,stack]++;
                        counts[4,r,kind]++;
                    }
                    roots.WriteLine(FormattableString.Invariant($"{seed},{radii[ring]},{x},{z},{stack},{kind},{h.Soil:R},{h.Moisture:R},{h.Elevation:R},{h.Wind:R},{h.Up:R},{h.Wooded:R},{h.Grass:R},{h.Zone.Celsius:R},{h.Clearance:R},{flow:R},{cut:R}"));
                }
                FloraField.SolidTrunks(0,site.East,site.North,2000,history,Blocked,trees,Count);
                for(int s=0;s<stages.Length;s++)
                for(int r=0;r<radii.Length;r++)
                foreach(string layer in new[]{"trees","shrubs","combined"})
                {
                    int kinds=0,total=0,peak=0;
                    string leader="";
                    var row=new int[names.Count];
                    for(int k=0;k<names.Count;k++)
                    {
                        if(layer!="combined" && low.Contains(names[k])!=(layer=="shrubs")) continue;
                        int count=row[k]=counts[s,r,k];
                        if(count==0) continue;
                        total+=count;
                        kinds++;
                        if(count>peak) (peak,leader)=(count,names[k]);
                    }
                    string share=total==0?"":FormattableString.Invariant($"{100.0*peak/total:F2}");
                    table.WriteLine(FormattableString.Invariant($"{seed},{site.East},{site.North},{stages[s]},{radii[r]},{layer},{kinds},{total},{leader},{share},")+string.Join(",",row));
                }
                table.Flush();
                Debug.Log($"RELIEF woods {index} seed {seed} at {site.East},{site.North}");
            }
        }

        public static void Run()
        {
            try
            {
                World=0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(4);
                CragRule.Trial=(0,0,200000);
                if(Environment.GetEnvironmentVariable("WOOD_CENSUS")=="1") Woods();
                else Survey();
                Debug.Log("PASS completed");
            }
            finally { CragRule.Trial=null; GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
