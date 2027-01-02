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

        public static void Run()
        {
            try
            {
                World=0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(4);
                CragRule.Trial=(0,0,200000);
                Survey();
                Debug.Log("PASS completed");
            }
            finally { CragRule.Trial=null; GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
