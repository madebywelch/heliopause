#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Compare the original straight transects with one verified, bent headwater outlet.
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

        static Vector2 Exposure(int x,int z)
        {
            const int size=IslandStream.Side,side=size/Spacing+1,stride=side+2;
            int a=(int)Math.Floor((double)x/size),b=(int)Math.Floor((double)z/size);
            var heights=new float[stride*stride];
            var coast=new Vector2[side*side];
            for(int i=0;i<heights.Length;i++)
                heights[i]=IntactHeight(a*size+(i%stride-1)*Spacing,b*size+(i/stride-1)*Spacing);
            while(!Shoreline.Survey(a,b,heights,stride,coast,side)) {}
            return coast[(z-b*size)/Spacing*side+(x-a*size)/Spacing];
        }

        // Screen for frost across an approximate orbital year. Air is no ice model.
        static float Cold(int x,int z)
        {
            double year=ReliefOutlet.Year;
            float low=float.PositiveInfinity;
            for(int i=0;i<ReliefOutlet.Samples;i++)
                low=Math.Min(low,WorldClimate.Celsius(0,x/ReliefMap.Radius,z/ReliefMap.Radius,0,0,i*year/ReliefOutlet.Samples));
            return low;
        }

        // Use the streamed shore and breaker calculations at an intact vertex,
        // including the neighbouring samples used for the front direction.
        static void Season(int2 p)
        {
            var coast=new Dictionary<(int,int),Vector2>();
            Vector2 Probe(double east,double north)
            {
                var key=((int)east,(int)north);
                if(!coast.TryGetValue(key,out var sample))
                    coast[key]=sample=Exposure(key.Item1,key.Item2);
                return sample;
            }
            var oldCoast=CoastProbe;
            var oldFloor=FloorProbe;
            try
            {
                CoastProbe=Probe;
                FloorProbe=(double x,double z,out float height)=>{height=IntactHeight(x,z);return true;};
                var sea=new SeaState();
                float peak=0;
                int breaks=0;
                for(int i=0;i<ReliefOutlet.Samples;i++)
                {
                    double time=i*ReliefOutlet.Year/ReliefOutlet.Samples;
                    sea.Sample(p.x,p.y,null,time);
                    if(!sea.Breaker(Vector3.zero,out var front)) continue;
                    breaks++;
                    peak=Math.Max(peak,front.Height);
                }
                var shore=Probe(p.x,p.y);
                double cold=ReliefOutlet.ColdWater(p);
                if(!(cold>0)) throw new InvalidOperationException($"Freezing water at {p}");
                Debug.Log($"RELIEF {p} minWater {cold:F2} shore {shore.x:F2} fetch {shore.y:F3} breakers {breaks}/{ReliefOutlet.Samples} peakHeight {peak:F3}");
            }
            finally { CoastProbe=oldCoast; FloorProbe=oldFloor; }
        }

        // The direct line to the receiver crosses a ridge. Flood along wet
        // contact edges, trying the direction of deep open sea first.
        static void SeaRoute(int2 start,int2 target)
        {
            var seen=new HashSet<int2>{start};
            var queue=new SortedSet<(double score,int x,int z,int steps,float least)>();
            queue.Add((0,start.x,start.y,0,ReliefOutlet.Depth(start)));
            var offsets=new[]{new int2(1,0),new int2(-1,0),new int2(0,1),new int2(0,-1)};
            while(queue.Count>0 && seen.Count<500000)
            {
                var at=queue.Min;
                queue.Remove(at);
                var p=new int2(at.x,at.z);
                if(p.Equals(target))
                {
                    Debug.Log($"RELIEF marine route to {target} metres {at.steps*Spacing} minDepth {at.least:F3}");
                    return;
                }
                foreach(var offset in offsets)
                {
                    var q=p+Spacing*offset;
                    if(!seen.Add(q)) continue;
                    float depth=ReliefOutlet.Depth(q);
                    if(!(depth>0)) continue;
                    double score=math.distance((double2)q,(double2)target)-Math.Min(100,depth)*4;
                    queue.Add((score,q.x,q.y,at.steps+1,Math.Min(at.least,depth)));
                }
            }
            throw new InvalidOperationException($"No wet path to {target} after {seen.Count} samples");
        }

        static void Outlet(int[] sizes,double2[] sites)
        {
            int largest=0;
            foreach(int size in sizes) largest=Math.Max(largest,size);
            const int edge=ReliefOutlet.Edge;
            if(sizes[Next(edge)]!=largest) throw new InvalidOperationException("No marine receiver");
            var path=ReliefOutlet.Trace() ?? throw new InvalidOperationException("No descending bed");
            var budget=ReliefOutlet.Budget(path[0]);
            Debug.Log($"RELIEF edge {edge}->{Next(edge)} ocean {largest} start {path[0]} end {path[^1]} steps {path.Count} rainMm {budget.rainMm:F4} Q {budget.low:F5}..{budget.high:F5}");
            const int offshore=1286924;
            if(sizes[offshore]!=largest || !(budget.low>0)) throw new InvalidOperationException("Missing ocean or sustained discharge");
            SeaRoute(path[^1],(int2)math.round(Position(offshore)/Spacing)*Spacing);
            int first=path.FindIndex(p=>ReliefOutlet.Depth(p)>0);
            if(first<1 || first+1>=path.Count || ReliefOutlet.Depth(path[first+1])>.8f)
                throw new InvalidOperationException("No connected shallows");
            double previous=0;
            for(int i=first;i<path.Count && ReliefOutlet.Depth(path[i])<=.8f;i++)
            {
                var p=path[i];
                float mean=Habitat.Sample(p.x,p.y,IntactHeight(p.x,p.y),Vector3.up).Zone.Celsius;
                double salt=ReliefOutlet.SaltFraction(path,i,budget.low);
                double fresh=ReliefOutlet.SaltFraction(path,i,budget.high);
                Debug.Log($"RELIEF {p} depth {ReliefOutlet.Depth(p):F3} mean {mean:F2} seaFraction {fresh:F6}..{salt:F6}");
                if(!(mean>1 && fresh>0 && fresh<=salt && salt<1 && salt>previous))
                    throw new InvalidOperationException($"Invalid outlet at {p}");
                previous=salt;
                Season(p);
            }
            for(int i=0;i<sites.Length;i++)
            {
                double distance=math.distance((double2)path[first],sites[i]);
                Debug.Log($"RELIEF seed {i+1} upstream metres {distance:F1}");
            }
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
                    float fetch=Exposure(x,z).y;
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
                Outlet(sizes,sites);
                Debug.Log("PASS completed");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
