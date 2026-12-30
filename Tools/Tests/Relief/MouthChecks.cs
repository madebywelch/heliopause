#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Static controls only. Neither drainage area nor tidal motion measures fresh water.
    public static class MouthChecks
    {
        static int Next(int i) => (int)(ReliefMap.Nodes[i].next & 0xffffff);
        static double2 Position(int i)
        {
            var p=ReliefMap.Nodes[i];
            return new double2(Math.Atan2(p.x,Math.Sqrt((double)p.y*p.y+(double)p.z*p.z)),
                Math.Atan2(p.z,p.y)-ReliefMap.Turn)*ReliefMap.Radius;
        }

        // Label each sea separately. Shared sides across cube seams count,
        // diagonal contact alone does not. Small enclosed pools remain visible.
        static int[] WaterBodies()
        {
            const int n=Relief.N,m=Relief.M;
            var nodes=ReliefMap.Nodes;
            var seen=new bool[nodes.Length];
            var sizes=new int[nodes.Length];
            var offsets=new[]{-1,1,-m,m};
            bool Wet(int t) => nodes[t].height < -OpenOcean.Draft && Next(t)==t;
            for(int t=0;t<nodes.Length;t++)
            {
                if(seen[t] || !Wet(t)) continue;
                var group=new List<int>{t};
                seen[t]=true;
                for(int k=0;k<group.Count;k++)
                {
                    int i=group[k],at=((i/(n*n)*m+i/n%n+Relief.G)*m+i%n+Relief.G);
                    foreach(int offset in offsets)
                    {
                        int j=(int)ReliefMap.Apron[at+offset];
                        if(seen[j] || !Wet(j)) continue;
                        seen[j]=true;
                        group.Add(j);
                    }
                }
                foreach(int i in group) sizes[i]=group.Count;
            }
            return sizes;
        }

        static float Exposure(int x,int z)
        {
            const int size=IslandStream.Side,side=size/Spacing+1,stride=side+2;
            int a=(int)Math.Floor((double)x/size),b=(int)Math.Floor((double)z/size);
            var heights=new float[stride*stride];
            var coast=new Vector2[side*side];
            for(int i=0;i<heights.Length;i++)
                heights[i]=IntactHeight(a*size+(i%stride-1)*Spacing,b*size+(i/stride-1)*Spacing);
            while(!Shoreline.Survey(a,b,heights,stride,coast,side)) {}
            return coast[(z-b*size)/Spacing*side+(x-a*size)/Spacing].y;
        }

        // Screen for frost across an approximate orbital year. Air is no ice model.
        static float Cold(int x,int z)
        {
            double year=2*Math.PI*Math.Sqrt(Math.Pow(SolarSystem.MeanDistance(0),3)/SolarSystem.Mu);
            float low=float.PositiveInfinity;
            for(int i=0;i<512;i++)
                low=Math.Min(low,WorldClimate.Celsius(0,x/ReliefMap.Radius,z/ReliefMap.Radius,0,0,i*year/512));
            return low;
        }

        public static void Run()
        {
            try
            {
                World=0;
                ReliefMap.Use(2);
                var sizes=WaterBodies();
                var nodes=ReliefMap.Nodes;
                var paths=new Dictionary<int,int>();
                for(int i=0;i<nodes.Length;i++)
                {
                    if(nodes[i].height<=0) continue;
                    int j=i;
                    while(nodes[j].height>0 && nodes[Next(j)].height<nodes[j].height)
                    {
                        if(sizes[Next(j)]>0)
                        {
                            paths.TryGetValue(j,out int count);
                            paths[j]=count+1;
                            break;
                        }
                        j=Next(j);
                    }
                }
                Debug.Log($"RELIEF descending outlets {paths.Count}");
                var sites=new double2[20];
                for(uint seed=1;seed<=sites.Length;seed++)
                {
                    var site=LandingSite.Find(seed);
                    if(!site.Valid) throw new InvalidOperationException($"No landing {seed}");
                    sites[seed-1]=new double2(site.East,site.North);
                }
                var nearest=new double[sites.Length];
                var cells=new int[sites.Length];
                Array.Fill(nearest,double.PositiveInfinity);
                var hits=new List<(double2 point,int edge,float fetch)>();
                int nearby=0,crossings=0,shallow=0;
                foreach(var pair in paths)
                {
                    int edge=pair.Key;
                    double2 sea=Position(Next(edge)),land=Position(edge);
                    bool local=false;
                    for(int i=0;i<sites.Length;i++)
                    {
                        double d=math.distance(sites[i],sea);
                        if(d<nearest[i]) (nearest[i],cells[i])=(d,sizes[Next(edge)]);
                        if(d<=30000) local=true;
                    }
                    if(!local) continue;
                    nearby++;
                    // Walk the last edge from the sea. Stop at the first dry contact
                    // vertex so an inland pool cannot count as part of this reach.
                    int steps=(int)Math.Ceiling(math.distance(land,sea)/Spacing);
                    int x=0,z=0;
                    float depth=0,bed=0;
                    for(int k=0;k<=steps;k++)
                    {
                        var p=math.round(math.lerp(sea,land,(double)k/steps)/Spacing)*Spacing;
                        float height=IntactHeight(p.x,p.y),water=Waterline(p.x,p.y)-OpenOcean.Draft-height;
                        if(water<=0)
                        {
                            if(k>0) crossings++;
                            break;
                        }
                        if(k==steps) { depth=0; break; }
                        (x,z,depth,bed)=((int)p.x,(int)p.y,water,height);
                    }
                    if(depth<=0 || depth>.8f) continue;
                    shallow++;
                    float mean=Habitat.Sample(x,z,bed,Vector3.up).Zone.Celsius;
                    if(mean<=1) continue;
                    float fetch=Exposure(x,z);
                    hits.Add((new double2(x,z),edge,fetch));
                    Debug.Log($"RELIEF edge {edge}->{Next(edge)} waterCells {sizes[Next(edge)]} upstreamCells {pair.Value} at {x},{z} depth {depth:F3} mean {mean:F2} fetch {fetch:F3} minAir {Cold(x,z):F2}");
                }
                Debug.Log($"RELIEF nearby {nearby} crossings {crossings} shallow {shallow} warm {hits.Count}");
                for(int i=0;i<sites.Length;i++)
                {
                    double best=double.PositiveInfinity,quiet=double.PositiveInfinity;
                    int edge=-1,sheltered=-1;
                    foreach(var hit in hits)
                    {
                        double d=math.distance(hit.point,sites[i]);
                        if(d>20000) continue;
                        if(d<best) (best,edge)=(d,hit.edge);
                        // BacksilverSite's shelter threshold, as a control only.
                        if(hit.fetch<=.16f && d<quiet) (quiet,sheltered)=(d,hit.edge);
                    }
                    Debug.Log($"RELIEF seed {i+1} start {sites[i].x},{sites[i].y} terminal {nearest[i]:F1} cells {cells[i]} warm {best:F1} edge {edge} sheltered {quiet:F1} edge {sheltered}");
                }
                Debug.Log("PASS completed");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
