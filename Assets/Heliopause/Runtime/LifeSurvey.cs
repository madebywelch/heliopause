using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static Heliopause.HerdHome;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // How one square is read and settled. Every step is short, so the survey can
    // be spread over frames, and every step follows from the seed alone.
    internal static partial class LifeAtlas
    {
        const float Wet=.62f,Unknown=5000;
        const float Thin=LifeNiche.Open-.05f; // Woods thicken between two probes

        // How a species uses its ground, in metres.
        readonly struct Manner
        {
            public readonly float Room,Near,Far,Path,Climb;
            public Manner(float room,float near,float far,float path,float climb) =>
                (Room,Near,Far,Path,Climb)=(room,near,far,path,climb);
        }
        // Room for the band, reach of the sites from the hub, length of the
        // seasonal path, and the steepest ground it will cross.
        static Manner Ways(int species) => species switch
        {
            Reedhart => new(22,50,105,800,20),
            Sailback => new(32,48,105,480,15),
            Tidecrown => new(24,60,190,700,10),
            Frostback => new(20,60,130,850,15),
            Ledgehorn => new(14,60,130,900,55),
            Ferndiver => new(6,28,65,0,25),
            Lowmane => new(15,24,76,0,18),
            _ => new(5,60,150,0,24)
        };

        static readonly LifeGround[] land=new LifeGround[Nodes];
        static readonly float[] score=new float[Nodes],fit=new float[Nodes],broad=new float[Nodes],shade=new float[Nodes]; // Shade: the thickest canopy round a node
        static readonly byte[] lord=new byte[Nodes]; // Species that holds a node, plus one
        static readonly float[][] suits=new float[Count][];
        static readonly List<(double east,double north)> shore=new(),pools=new();
        static readonly List<(int species,double east,double north,int water)> centres=new();
        static readonly List<(float value,double east,double north,int water)> options=new();
        static readonly List<(double east,double north)> path=new();
        // Results of the last nested step.
        static Ground made;
        static double originEast,originNorth,cell;

        static (double east,double north) Spot(int k) => (originEast+(k%Across-Rim+.5)*cell,originNorth+(k/Across-Rim+.5)*cell);
        static int Node(double east,double north) =>
            Math.Clamp((int)Math.Floor((north-originNorth)/cell)+Rim,0,Across-1)*Across+Math.Clamp((int)Math.Floor((east-originEast)/cell)+Rim,0,Across-1);
        static bool Within(int k,int margin) =>
            k%Across>=margin && k%Across<Across-margin && k/Across>=margin && k/Across<Across-margin;
        static bool Within(double east,double north) =>
            east>=originEast && east<originEast+Inner*cell && north>=originNorth && north<originNorth+Inner*cell;
        static float Apart(double x,double z) => (float)Math.Sqrt(x*x+z*z);

        static IEnumerator<int> Chart(Deme d)
        {
            (originEast,originNorth)=Corner(d.key);
            cell=Breadth/Inner;
            shore.Clear(); pools.Clear(); centres.Clear();
            Glades(d);
            if(World==2)
            {
                foreach(var _ in RimHerd(d)) yield return 0;
                yield break;
            }
            for(int k=0;k<Nodes;k++)
            {
                var (e,n)=Spot(k);
                LifeLand.Sample(e,n,out land[k]);
                yield return 0;
            }
            int dry=0;
            for(int k=0;k<Nodes;k++) if(Within(k,Rim) && land[k].Water>0) dry++;
            if(dry==0) yield break;
            Relieve();
            foreach(var _ in Drain(d)) yield return 0;
            foreach(var _ in Judge(d)) yield return 0;
            foreach(var _ in Hollows(d)) yield return 0;
            foreach(var _ in Water(d)) yield return 0;
            foreach(var _ in Graze(d)) yield return 0;
            if(LifeNiche.Native(Ledgehorn,World) && LifeNiche.Embodied(Ledgehorn)) foreach(var _ in Climb(d)) yield return 0;
            if(LifeNiche.Native(Ferndiver,World) && LifeNiche.Embodied(Ferndiver)) foreach(var _ in Hide(d)) yield return 0;
            foreach(var _ in Prowl(d)) yield return 0;
            foreach(var _ in Nest(d)) yield return 0;
        }

        // Difference between the highest and lowest ground within a hundred metres,
        // and the thickest wood.
        static void Relieve()
        {
            for(int k=0;k<Nodes;k++)
            {
                float low=land[k].Height,high=low,wood=0;
                for(int b=-1;b<=1;b++)
                for(int a=-1;a<=1;a++)
                {
                    int x=k%Across+a,z=k/Across+b;
                    if((uint)x>=Across || (uint)z>=Across) continue;
                    float y=land[z*Across+x].Height;
                    low=Math.Min(low,y);
                    high=Math.Max(high,y);
                    wood=Math.Max(wood,land[z*Across+x].Canopy);
                }
                land[k].Relief=high-low;
                shade[k]=wood;
            }
        }

        // The shoreline where it crosses the lattice, and the wettest hollows
        // inland. Lumen's herds want the sea itself.
        static IEnumerable<int> Drain(Deme d)
        {
            for(int k=0;k<Nodes;k++)
            {
                for(int side=0;side<2;side++)
                {
                    if((side==0?k%Across:k/Across)==Across-1) continue;
                    int other=k+(side==0?1:Across);
                    if(land[k].Water>0==land[other].Water>0) continue;
                    var (e,n)=Spot(k);
                    double low=0,high=1;
                    for(int i=0;i<6;i++)
                    {
                        double t=.5*(low+high),x=side==0?t*cell:0,z=side==0?0:t*cell;
                        if(LifeLand.AboveWater(e+x,n+z)>0==land[k].Water>0) low=t;
                        else high=t;
                    }
                    shore.Add((e+(side==0?low*cell:0),n+(side==0?0:low*cell)));
                    yield return 0;
                }
                if(World==2 || land[k].Moisture<Wet || !Within(k,Rim+1) || land[k].Water<1 || land[k].Slope>12) continue;
                bool lowest=true;
                for(int b=-1;b<=1;b++) for(int a=-1;a<=1;a++) lowest&=land[k+b*Across+a].Height>=land[k].Height;
                if(lowest) pools.Add(Spot(k));
            }
            for(int k=0;k<Nodes;k++)
            {
                var (e,n)=Spot(k);
                land[k].Stream=Drink(e,n);
                if(k%16==0) yield return 0;
            }
        }

        static float Drink(double east,double north)
        {
            float best=Unknown;
            foreach(var (e,n) in shore) best=Math.Min(best,Apart(e-east,n-north));
            foreach(var (e,n) in pools) best=Math.Min(best,Apart(e-east,n-north));
            return best;
        }

        // Metres to ground over 40 degrees, searched on the terrain itself.
        static float Crag(double east,double north)
        {
            if(LifeLand.Slope(east,north)>40) return 0;
            for(int r=16;r<=56;r+=20)
            for(int i=0;i<8;i++)
            {
                double a=i*Math.PI/4+r;
                if(LifeLand.Slope(east+r*Math.Cos(a),north+r*Math.Sin(a))>40) return r;
            }
            return 999;
        }

        // Average each answer over a circle of 120 m, then give every node to the
        // grazer it suits best, or to nobody.
        static IEnumerable<int> Judge(Deme d)
        {
            for(int s=0;s<Count;s++)
            {
                if(s is Riftstalker or Stonepip or Galekite || !LifeNiche.Native(s,World) || !LifeNiche.Embodied(s)) continue;
                var into=suits[s]??=new float[Nodes];
                for(int k=0;k<Nodes;k++)
                {
                    if(s==Ledgehorn && land[k].Slope is >25 and <55 && land[k].Relief>40)
                    {
                        var (e,n)=Spot(k);
                        land[k].Steep=Crag(e,n);
                        yield return 0;
                    }
                    score[k]=LifeNiche.Score(s,World,in land[k]);
                    if((k&63)==0) yield return 0;
                }
                if(s==Ledgehorn) { Array.Copy(score,into,Nodes); continue; }
                Spread(score,into,1);
                yield return 0;
            }
            int fertile=0,dry=0;
            Array.Clear(lord,0,Nodes);
            for(int k=0;k<Nodes;k++)
            {
                float best=LifeNiche.Settle;
                for(int s=0;s<=Frostback;s++)
                    if(suits[s]!=null && LifeNiche.Native(s,World) && LifeNiche.Embodied(s) && suits[s][k]>=best) (best,lord[k])=(suits[s][k],(byte)(s+1));
                if(!Within(k,Rim) || land[k].Water<=0) continue;
                dry++;
                if(lord[k]!=0) fertile++;
            }
            d.fertile=fertile/(float)dry;
        }

        static void Spread(float[] from,float[] into,int reach)
        {
            for(int k=0;k<Nodes;k++)
            {
                float sum=0;
                int n=0;
                for(int b=-reach;b<=reach;b++)
                for(int a=-reach;a<=reach;a++)
                {
                    int x=k%Across+a,z=k/Across+b;
                    if((uint)x>=Across || (uint)z>=Across) continue;
                    sum+=from[z*Across+x];
                    n++;
                }
                into[k]=sum/n;
            }
        }

        // The natural clearings of this square where a journey can begin. Herds of
        // the new land come to them as deer come to a glade: the dampest hollow
        // beside one feeds a band all year, and a pair of the wood lives at its
        // edge. The clearing itself stays free for a ship. The list of places is
        // thus part of the land: a new list needs a new revision once it is played.
        const float Glade=45,GladeEdge=125,GladeFar=170;
        static readonly List<(double east,double north)> glades=new();
        static bool byGlade; // The ground being furnished belongs to one
        static int hollows; // The first waters of the square belong to clearings

        static void Glades(Deme d)
        {
            glades.Clear();
            hollows=0;
            byGlade=false;
            foreach(var (x,z) in LandingSite.Clearings)
            {
                var at=((double)x,LifeLand.Nearest(z,originNorth+.5*Breadth));
                // One beyond the border still keeps its own ground free.
                if(at.Item1>originEast-Glade && at.Item1<originEast+Breadth+Glade && at.Item2>originNorth-Glade && at.Item2<originNorth+Breadth+Glade) glades.Add(at);
            }
        }

        static float FromGlade(double east,double north)
        {
            float best=Unknown;
            foreach(var (e,n) in glades) best=Math.Min(best,Apart(e-east,n-north));
            return best;
        }

        // Patrols run after the survey has moved on to another square. Use
        // the full list here, since a border can reach across a square edge.
        internal static float PatrolRadius(double east,double north,float reach,float dirE=0,float dirN=0)
        {
            foreach(var (x,z) in LandingSite.Clearings)
            {
                if(Math.Abs(x-east)>=reach+Glade) continue;
                double dx=x-east,dz=LifeLand.Nearest(z,north)-north;
                float distance=Apart(dx,dz);
                if(distance>=reach+Glade) continue;
                if(distance<=Glade) return 0;
                // Cut each ray at the tangent on the bed side of the clearing.
                // Two posts on this side keep the whole walk between them clear.
                // Without a direction, keep the den inside the safe inner circle.
                float toward=dirE==0 && dirN==0?1:(float)((dx*dirE+dz*dirN)/distance);
                if(toward>0) reach=Math.Min(reach,(distance-Glade)/toward);
            }
            return reach;
        }

        static IEnumerable<int> Hollows(Deme d)
        {
            if(!LifeNiche.Native(Reedhart,World) || !LifeNiche.Embodied(Reedhart)) yield break;
            foreach(var (e,n) in glades)
            {
                if(d.waters.Count==3) break;
                if(!Within(e,n)) continue;
                var best=default(LifeSite);
                for(int i=0;i<48;i++)
                {
                    double a=i*2.399963,r=65+i;
                    double x=e+r*Math.Sin(a),z=n+r*Math.Cos(a);
                    if(!Within(x,z)) continue;
                    LifeLand.Sample(x,z,out var g);
                    // Damp ground in the open, with room for the band to stand.
                    float value=LifeNiche.Allowed(Reedhart,World,in g)?g.Moisture*(1-g.Canopy):0;
                    if(value>best.Score && FromGlade(x,z)>=65 && Holds(Reedhart,x,z,.5f*Ways(Reedhart).Room))
                        best=new LifeSite{East=x,North=z,Height=g.Height,Score=value,Kind=LifeStation.Feed,Index=(ushort)d.waters.Count};
                    if(i%4==3) yield return 0;
                }
                bool near=false;
                foreach(var w in d.waters) near|=Apart(w.East-best.East,w.North-best.North)<240;
                if(best.Score>0 && !near) d.waters.Add(best);
            }
            hollows=d.waters.Count;
        }

        // At most three watering places besides, where the pasture round them is best. A
        // damp hollow counts only where no shore is left to choose.
        static IEnumerable<int> Water(Deme d)
        {
            for(int k=0;k<Nodes;k++) fit[k]=lord[k]==0?0:suits[lord[k]-1][k];
            Spread(fit,broad,2);
            yield return 0;
            while(d.waters.Count<3+hollows)
            {
                float best=.10f;
                (double east,double north) at=default;
                void Weigh(List<(double east,double north)> places)
                {
                    foreach(var (e,n) in places)
                    {
                        if(!Within(e,n)) continue;
                        float value=broad[Node(e,n)];
                        if(value<=best) continue;
                        bool near=false;
                        foreach(var w in d.waters) near|=Apart(w.East-e,w.North-n)<(w.Index<hollows?240:480);
                        if(!near) (best,at)=(value,(e,n));
                    }
                }
                Weigh(shore);
                bool open=best>.10f;
                if(!open) Weigh(pools);
                if(best<=.10f) yield break;
                d.waters.Add(new LifeSite{East=at.east,North=at.north,Height=IntactHeight(at.east,at.north),Score=best,Kind=open?LifeStation.Water:LifeStation.Feed,
                    Index=(ushort)d.waters.Count});
                yield return 0;
            }
        }

        // Large grazers. The species with the most ground chooses first.
        static IEnumerable<int> Graze(Deme d)
        {
            var area=new int[4];
            for(int k=0;k<Nodes;k++)
            {
                if(!Within(k,Rim)) continue;
                if(lord[k]>0) area[lord[k]-1]++;
            }
            int order=0;
            for(int i=0;i<4;i++)
            {
                int s=0;
                for(int j=1;j<4;j++) if(area[j]>area[s]) s=j;
                // This country is broken, so ask for a pasture of a tenth of a square
                // kilometre. Each herd then asks for a full share round its own ground.
                if(area[s]>=24) order=order*8+s+1;
                area[s]=-area[s];
            }
            var ground=new int[4];
            for(int s=0;s<4;s++) ground[s]=-area[s];
            int taken=0;
            for(int div=512;div>0;div/=8)
            {
                int s=order/div%8-1;
                if(s<0) continue;
                var row=LifeNiche.Of(s);
                int want=Math.Clamp((int)Math.Round(ground[s]*cell*cell*1e-6*row.Crowd/row.Seats),1,row.Herds);
                for(int h=0;h<want && taken<6;h++)
                {
                    foreach(var _ in Settle(d,s,1+taken,s==Reedhart)) yield return 0;
                    if(settled) taken++;
                    else break;
                }
            }
        }

        static bool settled;

        // Find a herd a summer ground, then a winter ground at the length of its
        // path, then the way between. A herd that finds no way stays all year.
        static IEnumerable<int> Settle(Deme d,int species,int number,bool thirsty)
        {
            settled=false;
            uint key=Key(d.key,number);
            var ways=Ways(species);
            var own=suits[species];
            for(int k=0;k<Nodes;k++) fit[k]=own[k];
            Spread(fit,broad,species==Ledgehorn?1:2);
            yield return 0;
            Ground summer=null,winter=null;
            double se=0,sn=0;
            bool atGlade=false;
            for(int season=0;season<2;season++)
            {
                if(season==1 && (ways.Path==0 || atGlade)) break;
                options.Clear();
                float floor=species==Ledgehorn?.08f:.38f;
                if(thirsty)
                {
                    for(int w=0;w<d.waters.Count;w++)
                    for(int i=0;i<(w<hollows?24:12);i++)
                    {
                        // A second, nearer ring round a hollow.
                        double a=(i+LifeHash.Unit(key,3,(uint)w))*Math.PI/6,far=i<12?105:70,e=d.waters[w].East+far*Math.Sin(a),n=d.waters[w].North+far*Math.Cos(a);
                        if(Within(e,n)) Offer(e,n,w);
                    }
                }
                else if(species==Tidecrown)
                    for(int i=0;i<shore.Count;i++) Offer(shore[i].east,shore[i].north,-1-i);
                else for(int k=0;k<Nodes;k++) if(Within(k,Rim+1) && lord[k]==(species<=Frostback?species+1:0)) { var (e,n)=Spot(k); Offer(e,n,-1-k); }
                void Offer(double e,double n,int water)
                {
                    float value=broad[Node(e,n)];
                    if(water>=0 && water<hollows)
                    {
                        // The band that lives by a clearing looks out on it.
                        if(season==1 || value<.08f || FromGlade(e,n) is <70 or >150) return;
                        value+=1;
                    }
                    else if(value<floor) return;
                    if(season==1)
                    {
                        float far=Apart(e-se,n-sn);
                        if(far<.5f*ways.Path || far>ways.Path) return;
                        // Hard ground is lower and out of the wind.
                        value*=1.1f-.5f*land[Node(e,n)].Wind;
                    }
                    foreach(var c in centres)
                    {
                        float far=Apart(c.east-e,c.north-n);
                        if(far<(c.species!=species ? c.water==water && water>=0?300:400 : water>=0 && c.water==water?240:360)) return;
                    }
                    options.Add((value*(.85f+.15f*LifeHash.Unit(key,5+(uint)season,(uint)water,(uint)options.Count)),e,n,water));
                }
                yield return 0;
                options.Sort((a,b)=>b.value.CompareTo(a.value));
                Ground chosen=null;
                for(int i=0,tries=0;i<options.Count && tries<8+8*hollows;i++)
                {
                    var o=options[i];
                    byGlade=o.water>=0 && o.water<hollows;
                    // Do not ask again right beside a refusal.
                    bool again=false;
                    for(int j=0;j<i && !again;j++) again=tries>0 && Apart(options[j].east-o.east,options[j].north-o.north)<100;
                    if(again) continue;
                    tries++;
                    foreach(var _ in Furnish(d,key,species,season,o.east,o.north,o.water)) yield return 0;
                    if(made==null) continue;
                    if(season==1)
                    {
                        foreach(var _ in Route(species,summer.sites[Bed],made.sites[Bed],ways)) yield return 0;
                        if(path.Count==0) continue;
                    }
                    chosen=made;
                    centres.Add((species,o.east,o.north,Math.Max(o.water,-1)));
                    (se,sn)=season==0?(o.east,o.north):(se,sn);
                    atGlade|=byGlade;
                    break;
                }
                if(season==0) summer=chosen;
                else winter=chosen;
                if(summer==null) yield break;
            }
            var home=new HerdHome{key=key,species=species,seats=LifeNiche.Of(species).Seats,turn=number%3,summer=summer,winter=winter??summer};
            if(winter!=null)
            {
                home.route=path.ToArray();
                for(int i=1;i<path.Count;i++) home.length+=Apart(path[i].east-path[i-1].east,path[i].north-path[i-1].north);
            }
            d.herds.Add(home);
            settled=true;
        }

        // Candidate places for one site, drawn from the seed in a ring.
        const int Draws=12;
        static readonly LifeSite[] draw=new LifeSite[Draws];

        // Fill the draws for a ring. The lattice knows which of its nodes suit the
        // species, so those come first. The rest fall anywhere. A wader's places
        // slide down the beach to the depth it needs.
        static IEnumerable<int> Gather(int species,int role,double east,double north,float near,float far,uint key,uint call)
        {
            for(int i=0;i<Draws;i++) draw[i]=new LifeSite{Score=-1};
            int n=0,reach=(int)Math.Ceiling(far/cell),centre=Node(east,north);
            var suit=suits[species];
            if(far<=1) { draw[0]=new LifeSite{East=east,North=north}; yield break; }
            if(species==Tidecrown && role!=Nursery)
            {
                float depth=role is FeedA or FeedB?-.36f:.70f;
                int first=shore.Count==0?0:(int)(LifeHash.Of(key,13,call)%(uint)shore.Count);
                for(int i=0;i<shore.Count && n<Draws;i++)
                {
                    var (e,z)=shore[(first+i*7)%shore.Count];
                    float d=Apart(e-east,z-north);
                    if(d<near || d>far || !Within(e,z)) continue;
                    if(Wade(ref e,ref z,depth)) draw[n++]=new LifeSite{East=e,North=z};
                    yield return 0;
                }
                yield break;
            }
            if(suit!=null && role!=HerdHome.Water && !(species==Ledgehorn && role==Haunt)) for(int b=-reach;b<=reach;b++)
            for(int a=-reach;a<=reach;a++)
            {
                int x=centre%Across+a,z=centre/Across+b,k=z*Across+x;
                if((uint)x>=Across || (uint)z>=Across || !Within(k,Rim)) continue;
                var (e,m)=Spot(k);
                float d=Apart(e-east,m-north);
                if(d<near || d>far || LifeNiche.Score(species,World,in land[k])<.2f) continue;
                // Keep a fair sample when there are more than half the draws.
                int at=n<Draws/2?n++:(int)(LifeHash.Of(key,14,call,(uint)k)%Draws);
                if(at<Draws/2) draw[at]=new LifeSite{East=e,North=m};
            }
            for(int i=n;i<Draws;i++)
            {
                float turn=(i+LifeHash.Unit(key,11,call,(uint)i))*(2*Mathf.PI/Draws)*(role==HerdHome.Water?1:5),r=Mathf.Lerp(near,far,Mathf.Sqrt(LifeHash.Unit(key,12,call,(uint)i)));
                double e=east+r*Math.Sin(turn),m=north+r*Math.Cos(turn);
                if(Within(e,m)) draw[i]=new LifeSite{East=e,North=m};
            }
        }

        // Follow the slope of the beach until the water stands this high.
        static bool Wade(ref double east,ref double north,float level)
        {
            for(int i=0;i<5;i++)
            {
                // Only Tidecrown wades here. A river bank is no tidal flat.
                if(ReliefMap.SurfaceRevision==4 && Highland(World) && Waterline(east,north)!=0) return false;
                float y=LifeLand.AboveWater(east,north)-level;
                if(Math.Abs(y)<.12f) return true;
                float x=(IntactHeight(east+4,north)-IntactHeight(east-4,north))/8,z=(IntactHeight(east,north+4)-IntactHeight(east,north-4))/8,grade=x*x+z*z;
                if(grade<1e-5f) return false;
                float step=Mathf.Clamp(-y/Mathf.Sqrt(grade),-14,14)/Mathf.Sqrt(grade);
                east+=x*step;
                north+=z*step;
            }
            return false;
        }

        static LifeStation Kind(int species,int role) => role switch
        {
            HerdHome.Water => LifeStation.Water,FeedA or FeedB => LifeStation.Feed,Bed => species switch {Riftstalker=>LifeStation.Den,Sailback or Ferndiver=>LifeStation.Refuge,_=>LifeStation.Bed},
            HerdHome.Lookout => LifeStation.Lookout,Nursery => LifeStation.Nursery,HerdHome.Display => LifeStation.Display,
            _ => species switch {Ledgehorn=>LifeStation.Salt,Sailback=>LifeStation.Bask,_=>LifeStation.Crossing}
        };

        static bool Wants(int species,int role,int season) => role switch
        {
            HerdHome.Water => species is Reedhart or Frostback,
            FeedA or FeedB => species!=Riftstalker,
            Nursery => season==0 && species is (Reedhart or Tidecrown or Frostback or Ledgehorn),
            HerdHome.Display => season==0 && species is not (Riftstalker or Ferndiver),
            Haunt => species is Ledgehorn or Sailback or Riftstalker,
            HerdHome.Lookout => species is Ledgehorn or Riftstalker or Reedhart,
            _ => true
        };

        static IEnumerable<int> Furnish(Deme d,uint key,int species,int season,double east,double north,int water,bool fixedBed=false)
        {
            made=null;
            var ground=new Ground();
            var ways=Ways(species);
            foreach(int role in Order)
            {
                if(!Wants(species,role,season)) continue;
                bool bed=role==Bed,thirsty=species==Reedhart;
                if(role==HerdHome.Water && !thirsty)
                {
                    // The others drink where open water happens to lie close by.
                    water=-1;
                    float least=ways.Far;
                    for(int i=0;i<d.waters.Count;i++)
                        if(d.waters[i].Kind==LifeStation.Water && Apart(d.waters[i].East-ground.sites[Bed].East,d.waters[i].North-ground.sites[Bed].North) is var far0 && far0<least) (least,water)=(far0,i);
                    if(water<0) continue;
                }
                double ce=bed?east:ground.sites[Bed].East,cn=bed?north:ground.sites[Bed].North;
                float near=bed?0:ways.Near,far=bed?fixedBed || species==Riftstalker?1:Math.Min(species==Reedhart?60:75,ways.Far):ways.Far;
                if(role==HerdHome.Water) (ce,cn,near,far)=(d.waters[water].East,d.waters[water].North,0,26);
                if(species==Tidecrown && role==Nursery) far=420;
                uint call=(uint)(role*32+season*512);
                // She lies in wait where the others go to feed or drink, if her den is near enough.
                double qe=0,qn=0;
                bool stalks=species==Riftstalker && role==Haunt && Quarry(d,ce,cn,out qe,out qn);
                for(int pass=stalks?0:1;pass<2 && !ground.Has(role);pass++)
                {
                    if(pass==0) (ce,cn,near,far)=(qe,qn,16,46);
                    else if(stalks) (ce,cn,near,far,call)=(ground.sites[Bed].East,ground.sites[Bed].North,ways.Near,ways.Far,call+1);
                    foreach(var _ in Gather(species,role,ce,cn,near,far,key,call)) yield return 0;
                    yield return 0;
                    for(int i=0;i<Draws;i++)
                    {
                        if(draw[i].Score<0) continue;
                        draw[i].Score=Rate(species,role,ref draw[i],ground);
                        yield return 0;
                    }
                    for(int tries=0;tries<Draws;tries++)
                    {
                        int best=0;
                        for(int i=1;i<Draws;i++) if(draw[i].Score>draw[best].Score) best=i;
                        if(draw[best].Score<=0) break;
                        var site=draw[best];
                        draw[best].Score=-1;
                        for(float room=ways.Room;room>=.4f*ways.Room && site.Room==0;room*=.68f)
                        {
                            if(Holds(species,site.East,site.North,room)) site.Room=room;
                            yield return 0;
                        }
                        if(site.Room==0) continue;
                        if(species==Sailback)
                        {
                            foreach(var _ in Probe(site.East,site.North,LifeNiche.Of(species).Clear+site.Room+Skirt)) yield return 0;
                            if(wooded) continue;
                        }
                        if(!bed)
                        {
                            foreach(var _ in Walk(species,ground.sites[Bed].East,ground.sites[Bed].North,site.East,site.North)) yield return 0;
                            if(!clear) continue;
                        }
                        site.Kind=role==HerdHome.Water?d.waters[water].Kind:Kind(species,role);
                        site.Species=species;
                        site.Index=(ushort)(season*Roles+role);
                        // Drinkers face the water.
                        if(role==HerdHome.Water) site.Heading=Mathf.Atan2((float)(ce-site.East),(float)(cn-site.North));
                        ground.sites[role]=site;
                        break;
                    }
                }
                // A ground without a bed, pasture or its water is no ground.
                if(!ground.Has(role) && (bed || role==HerdHome.Water && thirsty || role==FeedA || species==Riftstalker && role==Haunt)) yield break;
            }
            for(int a=1;a<Links.Length;a++)
            for(int b=0;b<a;b++)
            {
                if(!ground.Has(Links[a]) || !ground.Has(Links[b])) continue;
                var (p,q)=(ground.sites[Links[a]],ground.sites[Links[b]]);
                foreach(var _ in Walk(species,p.East,p.North,q.East,q.North)) yield return 0;
                if(clear) ground.Join(Links[a],Links[b]);
            }
            if(species is Reedhart or Frostback or Ledgehorn)
            {
                for(int i=0;i<10 && ground.bulls==default;i++)
                {
                    float a=(i+LifeHash.Unit(key,21,(uint)season))*2.399963f,r=128-7*i;
                    var way=new Vector2(Mathf.Sin(a),Mathf.Cos(a))*r;
                    bool good=true;
                    foreach(int role in Order)
                    {
                        if(!good || !ground.Has(role)) continue;
                        double e=ground.sites[role].East,n=ground.sites[role].North;
                        good=Within(e+way.x,n+way.y) && Holds(species,e+way.x,n+way.y,12);
                        yield return 0;
                        good=good && Clear(species,e,n,e+way.x,n+way.y);
                        yield return 0;
                        good=good && Clear(species,ground.sites[Bed].East+way.x,ground.sites[Bed].North+way.y,e+way.x,n+way.y);
                        yield return 0;
                        // In the rut they come to the display ground from wherever they stood.
                        good=good && (!ground.Has(HerdHome.Display) || Clear(species,ground.sites[HerdHome.Display].East,ground.sites[HerdHome.Display].North,e+way.x,n+way.y));
                        yield return 0;
                    }
                    if(good) ground.bulls=way;
                }
                // Bulls that stay with the band need the same clear way to the display
                // ground, or the herd has none.
                if(ground.bulls==default) foreach(int role in Order)
                {
                    if(!ground.Has(role) || !ground.Has(HerdHome.Display) || role==HerdHome.Display) continue;
                    var (p,q)=(ground.sites[role],ground.sites[HerdHome.Display]);
                    foreach(var _ in Walk(species,p.East,p.North,q.East,q.North)) yield return 0;
                    if(!clear) ground.sites[HerdHome.Display]=default;
                }
            }
            made=ground;
        }
        // The nearest place within a quarter of an hour of a den where prey feeds or drinks.
        static bool Quarry(Deme d,double east,double north,out double qe,out double qn)
        {
            float best=420;
            (qe,qn)=(0,0);
            foreach(var h in d.herds)
            {
                if(h.species==Ferndiver || h.species==Ledgehorn) continue;
                foreach(var ground in h.Travels?new[]{h.summer,h.winter}:new[]{h.summer})
                foreach(int role in Hunted)
                {
                    if(!ground.Has(role)) continue;
                    float far=Apart(ground.sites[role].East-east,ground.sites[role].North-north);
                    if(far<best) (best,qe,qn)=(far,ground.sites[role].East,ground.sites[role].North);
                }
            }
            return best<420;
        }
        [NoAutoStaticsCleanup] static readonly int[] Hunted={HerdHome.Water,FeedA,FeedB};

        [NoAutoStaticsCleanup] static readonly int[] Links={HerdHome.Water,FeedA,FeedB,Haunt,HerdHome.Lookout,HerdHome.Display};
        [NoAutoStaticsCleanup] static readonly int[] Order={Bed,HerdHome.Water,FeedA,FeedB,Haunt,Nursery,HerdHome.Display,HerdHome.Lookout};

        // What this place offers for this purpose, or nothing where a rule forbids it.
        static float Rate(int species,int role,ref LifeSite s,Ground ground)
        {
            LifeLand.Sample(s.East,s.North,out var g);
            s.Height=g.Height;
            ref readonly var near=ref land[Node(s.East,s.North)];
            g.Relief=near.Relief;
            g.Stream=Drink(s.East,s.North);
            if(species==Ledgehorn) g.Steep=Crag(s.East,s.North);
            if(species==Riftstalker) return role switch
            {
                Bed => LifeNiche.Allowed(species,World,in g) && g.Slope<22 ? .3f+LifeNiche.Score(species,World,in g) : -1,
                _ => g.Water>1.5f && g.Slope<18 ? 1+(role==HerdHome.Lookout?.02f*(g.Height-ground.sites[Bed].Height):0) : -1
            };
            // The walk to the salt is the one thing that takes a goat off its crag.
            if(species==Ledgehorn && role==Haunt) return g.Water>2 && g.Canopy<.14f && g.Slope<30 ? .2f+g.Bedrock : -1;
            if(!LifeNiche.Allowed(species,World,in g) || species==Ledgehorn && g.Steep>40 || species==Sailback && shade[Node(s.East,s.North)]>Thin) return -1;
            float value=.25f+LifeNiche.Score(species,World,in g);
            if(byGlade && species==Reedhart) value=Math.Max(.01f,value-.02f*Math.Max(0,FromGlade(s.East,s.North)-110));
            // Two sites on one spot would be one site.
            foreach(var other in ground.sites)
                if(other.Kind!=LifeStation.None && Apart(other.East-s.East,other.North-s.North)<(species==Ferndiver?16:44)) return -1;
            if(species==Tidecrown) return role switch
            {
                FeedA or FeedB => g.Water is >-.62f and <.02f ? value : -1,
                Nursery => g.Water>2 ? value : -1,
                _ => g.Water is >.35f and <1.2f ? value : -1
            };
            float higher=ground.Has(Bed)?g.Height-ground.sites[Bed].Height:0;
            return role switch
            {
                HerdHome.Water => g.Water>.35f ? value+3/(1+.1f*g.Stream) : -1,
                FeedA or FeedB => value+g.Grass,
                Nursery => value+.6f*(1-g.Wind),
                HerdHome.Display or HerdHome.Lookout => value+Mathf.Clamp(.08f*higher,-.5f,1),
                // Stone holds the day's warmth.
                Haunt => value+g.Bedrock+.5f*g.Cracks,
                _ => value+.4f*(1-g.Wind)
            };
        }

        // True if the animal can stand anywhere in a circle.
        static bool Holds(int species,double east,double north,float room)
        {
            float steep=species==Riftstalker?24:Math.Min(Ways(species).Climb,species==Ledgehorn?55:LifeNiche.Of(species).Slope.Last);
            var way=new Rule(species,steep);
            for(int i=0;i<24;i++)
            {
                double a=i*2.399963,r=room*(i<11?1:i<18?.72:.38);
                if(!way.Allows(east+r*Math.Sin(a),north+r*Math.Cos(a))) return false;
            }
            return true;
        }

        // A wood that begins just inside the limit reaches well beyond it, so look
        // a little farther out than the limit and no edge slips between two probes.
        const float Skirt=24;

        static bool wooded,clear; // Results of the last probe and the last walk
        static IEnumerable<int> Probe(double east,double north,float reach)
        {
            const int Probes=32;
            wooded=false;
            for(int i=0;i<Probes;i++)
            {
                double a=i*2.399963,r=reach*Math.Sqrt((i+1d)/Probes);
                LifeLand.Sample(east+r*Math.Sin(a),north+r*Math.Cos(a),out var g);
                if(g.Canopy>Thin) { wooded=true; yield break; }
                if(i%4==3) yield return 0; // Dunes are dear to sample
            }
        }

        // A lizard does not even pass near a wood. That takes hundreds of samples.
        static IEnumerable<int> Walk(int species,double fromEast,double fromNorth,double toEast,double toNorth)
        {
            bool open=Clear(species,fromEast,fromNorth,toEast,toNorth);
            yield return 0;
            int steps=Paces(toEast-fromEast,toNorth-fromNorth);
            if(species==Sailback) for(int i=0;i<=steps && open;i+=4)
            {
                double t=i/(double)steps;
                foreach(var _ in Probe(fromEast+t*(toEast-fromEast),fromNorth+t*(toNorth-fromNorth),LifeNiche.Of(species).Clear+Skirt)) yield return 0;
                open=!wooded;
            }
            clear=open;
        }
        static int Paces(double x,double z) => Math.Max(1,(int)Math.Ceiling(Apart(x,z)/7.5));

        // Walk a straight line on the terrain itself.
        static bool Clear(int species,double fromEast,double fromNorth,double toEast,double toNorth)
        {
            var way=new Rule(species,Ways(species).Climb-1);
            double x=toEast-fromEast,z=toNorth-fromNorth;
            int steps=Paces(x,z);
            for(int i=0;i<=steps;i++)
            {
                double t=i/(double)steps;
                if(!way.Allows(fromEast+t*x,fromNorth+t*z)) return false;
            }
            return true;
        }

        // What a step may not cross, wherever the animal is going.
        readonly struct Rule
        {
            readonly int species;
            readonly float climb,wood,low,high;
            internal Rule(int species,float climb)
            {
                this.species=species;
                this.climb=climb;
                wood=species switch {Sailback=>LifeNiche.Open,Reedhart=>.42f,Riftstalker or Ferndiver=>2,Ledgehorn=>.24f,_=>.33f};
                low=species switch {Tidecrown=>-.66f,Reedhart=>.30f,Riftstalker=>1.5f,_=>.7f};
                high=species==Tidecrown?10:float.MaxValue; // Waders keep to the flats
            }
            // Climate changes along a path too.
            internal bool Allows(double east,double north)
            {
                if(species==Sailback && shade[Node(east,north)]>Thin) return false;
                if(FromGlade(east,north)<Glade) return false;
                LifeLand.Sample(east,north,out var g);
                if(species==Lowmane) return LifeNiche.Allowed(species,World,in g);
                return g.Water>low && g.Water<high && g.Slope<climb && g.Canopy<wood && LifeNiche.Of(species).Temperature.Holds(g.Temperature);
            }
        }

        static readonly float[] cost=new float[Nodes];
        static readonly int[] from=new int[Nodes],heap=new int[Nodes*4];
        static readonly bool[] shut=new bool[Nodes];

        // The easiest way between two grounds, on worn paths where there are any.
        static IEnumerable<int> Route(int species,LifeSite a,LifeSite b,Manner ways)
        {
            path.Clear();
            Array.Clear(shut,0,Nodes);
            float wood=species==Sailback?LifeNiche.Open:.35f,low=species==Tidecrown?-.70f:.30f;
            int start=Node(a.East,a.North),goal=Node(b.East,b.North);
            for(int attempt=0;attempt<10;attempt++)
            {
                bool found=Search(start,goal,ways.Climb,wood,low);
                yield return 0;
                if(!found) yield break;
                var nodes=new List<int>();
                for(int k=goal;k!=start;k=from[k]) nodes.Add(k);
                nodes.Reverse();
                path.Add((a.East,a.North));
                int at=-1;
                bool blocked=false;
                while(at<nodes.Count-1 && !blocked)
                {
                    int next=-1;
                    for(int j=Math.Min(nodes.Count-1,at+(species==Sailback?2:4));j>at;j--)
                    {
                        var to=j==nodes.Count-1?(b.East,b.North):Spot(nodes[j]);
                        foreach(var _ in Walk(species,path[^1].east,path[^1].north,to.Item1,to.Item2)) yield return 0;
                        if(!clear) continue;
                        next=j;
                        path.Add(to);
                        break;
                    }
                    if(next<0) { shut[nodes[at+1]]=true; blocked=nodes[at+1]!=goal; if(!blocked) { path.Clear(); yield break; } }
                    at=next;
                }
                if(!blocked)
                {
                    float length=0;
                    for(int i=1;i<path.Count;i++) length+=Apart(path[i].east-path[i-1].east,path[i].north-path[i-1].north);
                    if(path.Count<=12 && length<=1.5f*ways.Path) yield break;
                    path.Clear();
                    yield break;
                }
                path.Clear();
            }
        }

        static bool Search(int start,int goal,float climb,float wood,float low)
        {
            Array.Fill(cost,float.MaxValue);
            int n=0;
            float Ahead(int k) => Apart(k%Across-goal%Across,k/Across-goal/Across);
            void Push(int k)
            {
                int i=n++;
                float f=cost[k]+Ahead(k);
                for(;i>0;i=(i-1)/2)
                {
                    int up=heap[(i-1)/2];
                    if(cost[up]+Ahead(up)<=f) break;
                    heap[i]=up;
                }
                heap[i]=k;
            }
            int Pop()
            {
                int top=heap[0],last=heap[--n],i=0;
                float f=cost[last]+Ahead(last);
                while(true)
                {
                    int c=2*i+1;
                    if(c>=n) break;
                    if(c+1<n && cost[heap[c+1]]+Ahead(heap[c+1])<cost[heap[c]]+Ahead(heap[c])) c++;
                    if(cost[heap[c]]+Ahead(heap[c])>=f) break;
                    heap[i]=heap[c];
                    i=c;
                }
                heap[i]=last;
                return top;
            }
            cost[start]=0;
            from[start]=start;
            Push(start);
            while(n>0)
            {
                int k=Pop();
                if(k==goal) return true;
                for(int b=-1;b<=1;b++)
                for(int a=-1;a<=1;a++)
                {
                    int x=k%Across+a,z=k/Across+b,to=z*Across+x;
                    if(a==0 && b==0 || (uint)x>=Across || (uint)z>=Across || shut[to]) continue;
                    ref readonly var g=ref land[to];
                    if(to!=goal && (g.Water<low || g.Slope>climb || g.Canopy>wood)) continue;
                    float grade=g.Slope/climb,step=(a!=0 && b!=0?1.4142f:1)*(1+2*grade*grade+2*g.Canopy)*(g.Trail<40?.5f:1);
                    if(cost[k]+step>=cost[to] || n>=heap.Length-1) continue;
                    cost[to]=cost[k]+step;
                    from[to]=k;
                    Push(to);
                }
            }
            return false;
        }

        // Goats: a few bands wherever the crags are.
        static IEnumerable<int> Climb(Deme d)
        {
            int crags=0;
            for(int k=0;k<Nodes;k++) if(Within(k,Rim) && suits[Ledgehorn][k]>=LifeNiche.Settle) crags++;
            for(int h=0;h<LifeNiche.Of(Ledgehorn).Herds && crags>=3+4*h;h++)
            {
                foreach(var _ in Settle(d,Ledgehorn,9+h,false)) yield return 0;
                if(!settled) yield break;
            }
        }

        // Pairs of the wood, each with its own few trees.
        static IEnumerable<int> Hide(Deme d)
        {
            var row=LifeNiche.Of(Ferndiver);
            int woods=0;
            for(int k=0;k<Nodes;k++) if(Within(k,Rim) && suits[Ferndiver][k]>=LifeNiche.Settle) woods++;
            int want=Math.Min(row.Herds,(int)(woods*cell*cell*1e-6*row.Crowd/row.Seats));
            options.Clear();
            for(int k=0;k<Nodes;k++)
                if(Within(k,Rim) && suits[Ferndiver][k]>=LifeNiche.Settle)
                {
                    var (e,n)=Spot(k);
                    // The edge of a clearing is taken first, the rest as it falls.
                    options.Add((LifeHash.Unit(d.key,31,(uint)k)-(FromGlade(e,n) is >=GladeEdge and <=GladeFar?1:0),e,n,-1));
                }
            options.Sort((a,b)=>a.value.CompareTo(b.value));
            int made0=0;
            var pairs=new List<(double east,double north)>();
            for(int i=0;i<options.Count && made0<want;i++)
            {
                var o=options[i];
                bool near=false;
                foreach(var p in pairs) near|=Apart(p.east-o.east,p.north-o.north)<170;
                if(near) continue;
                uint key=Key(d.key,16+made0);
                foreach(var _ in Furnish(d,key,Ferndiver,0,o.east,o.north,-1)) yield return 0;
                if(made==null) continue;
                pairs.Add((o.east,o.north));
                d.herds.Add(new HerdHome{key=key,species=Ferndiver,seats=row.Seats,turn=made0%3,summer=made,winter=made});
                made0++;
            }

            // Where the hollow has no band, try the nearer woodland fringe.
            // Move one existing pair from deep in the wood, keeping its old
            // home unless the new bed has food and a clear walk to it.
            // Where a neighbour leaves it no room, that neighbour comes nearer
            // within its own border, unless it lives by another clearing.
            for(int pass=0;pass<2;pass++)
            foreach(var (e,n) in glades)
            {
                if(!Within(e,n)) continue;
                HerdHome pair=null;
                bool occupied=false;
                foreach(var h in d.herds)
                {
                    var bed=h.summer.sites[Bed];
                    float distance=Apart(bed.East-e,bed.North-n);
                    if(h.species==Reedhart && distance<GladeFar || h.species==Ferndiver && distance<GladeEdge) occupied=true;
                    if(h.species==Ferndiver && FromGlade(bed.East,bed.North)>350) pair=h;
                }
                if(occupied || pass==0 && pair==null) continue;
                for(int i=0;i<48;i++)
                {
                    double a=i*2.399963,r=75+i;
                    double x=e+r*Math.Sin(a),z=n+r*Math.Cos(a);
                    if(!Within(x,z) || FromGlade(x,z)<75 || suits[Ferndiver][Node(x,z)]<LifeNiche.Settle) continue;
                    var mover=pass==0?pair:null;
                    bool near=false;
                    foreach(var h in d.herds)
                    {
                        if(h.species!=Ferndiver) continue;
                        var bed=h.summer.sites[Bed];
                        float gap=Apart(bed.East-x,bed.North-z);
                        if(gap>=170) continue;
                        near=mover!=null || gap>FaunaField.Border;
                        if(near) break;
                        foreach(var (oe,on) in glades) near|=(oe!=e || on!=n) && Apart(bed.East-oe,bed.North-on)<=GladeFar;
                        if(near) break;
                        mover=h;
                    }
                    if(near || mover==null) continue;
                    LifeLand.Sample(x,z,out var g);
                    yield return 0;
                    if(!LifeNiche.Allowed(Ferndiver,World,in g)) continue;
                    foreach(var _ in Furnish(d,mover.key,Ferndiver,0,x,z,-1,fixedBed:true)) yield return 0;
                    if(made==null) continue;
                    mover.summer=mover.winter=made;
                    break;
                }
            }
        }

        // One huntress for a square with prey, in the rocks above it.
        static IEnumerable<int> Prowl(Deme d)
        {
            if(d.herds.Count==0 || !LifeNiche.Embodied(Riftstalker)) yield break;
            options.Clear();
            for(int k=0;k<Nodes;k++)
            {
                if(!Within(k,Rim) || land[k].Slope>22 || !LifeNiche.Allowed(Riftstalker,World,in land[k])) continue;
                var (e,n)=Spot(k);
                float near=float.MaxValue;
                foreach(var h in d.herds)
                    if(h.species!=Ferndiver) near=Math.Min(near,Math.Min(Apart(h.summer.sites[Bed].East-e,h.summer.sites[Bed].North-n),Apart(h.winter.sites[Bed].East-e,h.winter.sites[Bed].North-n)));
                if(near is >200 and <900) options.Add((LifeHash.Unit(d.key,41,(uint)k)+land[k].Bedrock-near/500,e,n,-1)); // Close to them, not among them
                if((k&63)==0) yield return 0;
            }
            options.Sort((a,b)=>b.value.CompareTo(a.value));
            uint key=Key(d.key,64);
            for(int i=0;i<options.Count && i<8;i++)
            {
                foreach(var _ in Furnish(d,key,Riftstalker,0,options[i].east,options[i].north,-1)) yield return 0;
                if(made==null) continue;
                float bed=float.MaxValue;
                var den=made.sites[Bed];
                foreach(var h in d.herds)
                    if(h.species!=Ferndiver) bed=Math.Min(bed,Math.Min(Apart(h.summer.sites[Bed].East-den.East,h.summer.sites[Bed].North-den.North),Apart(h.winter.sites[Bed].East-den.East,h.winter.sites[Bed].North-den.North)));
                if(bed is <200 or >900) continue;
                d.herds.Add(new HerdHome{key=key,species=Riftstalker,seats=LifeNiche.Of(Riftstalker).Seats,summer=made,winter=made});
                yield break;
            }
        }

        // Burrows beside a stone, and the highest face for the kites.
        static IEnumerable<int> Nest(Deme d)
        {
            if(LifeNiche.Native(Stonepip,World) && LifeNiche.Embodied(Stonepip))
            {
                options.Clear();
                for(int k=0;k<Nodes;k++)
                    if(Within(k,Rim) && LifeNiche.Score(Stonepip,World,in land[k])>=LifeNiche.Settle) { var (e,n)=Spot(k); options.Add((LifeHash.Unit(d.key,51,(uint)k),e,n,-1)); }
                yield return 0;
                options.Sort((a,b)=>a.value.CompareTo(b.value));
                for(int i=0,tries=0;i<options.Count && tries<16 && d.colonies.Count<LifeNiche.Of(Stonepip).Herds;i++)
                {
                    var o=options[i];
                    bool near=false;
                    foreach(var c in d.colonies) near|=Apart(c.East-o.east,c.North-o.north)<300;
                    if(near) continue;
                    tries++;
                    bool stone=false;
                    double te=0,tn=0;
                    for(int j=0;j<8 && !stone;j++)
                    {
                        double a=j*2.399963,r=14+6*j;
                        LifeLand.Sample(te=o.east+r*Math.Sin(a),tn=o.north+r*Math.Cos(a),out var g);
                        yield return 0;
                        stone=g.Bedrock>.5f;
                    }
                    if(!stone) continue;
                    // Dig a dozen metres off the rock, back toward the soil.
                    double x=o.east-te,z=o.north-tn,far=Apart(x,z);
                    double pe=te+x/far*Math.Min(12,far),pn=tn+z/far*Math.Min(12,far);
                    LifeLand.Sample(pe,pn,out var pit);
                    yield return 0;
                    if(!LifeNiche.Allowed(Stonepip,World,in pit)) continue;
                    d.colonies.Add(new LifeSite{East=pe,North=pn,Height=pit.Height,Score=LifeNiche.Score(Stonepip,World,in pit),Room=9,Kind=LifeStation.Refuge,Species=Stonepip,Index=(ushort)d.colonies.Count});
                }
            }
            if(!LifeNiche.Native(Galekite,World) || !LifeNiche.Embodied(Galekite)) yield break;
            var best=default(LifeSite);
            for(int k=0;k<Nodes;k++)
            {
                if(!Within(k,Rim) || land[k].Slope<32 || land[k].Relief<20 || land[k].Water<6) continue;
                // Climb to the steepest point nearby.
                var (e,n)=Spot(k);
                float steep=land[k].Slope;
                for(float r=24;r>4;r*=.6f)
                {
                    var (ce,cn)=(e,n);
                    for(int i=0;i<6;i++)
                    {
                        double a=i*Math.PI/3+r,x=ce+r*Math.Sin(a),z=cn+r*Math.Cos(a);
                        float s=LifeLand.Slope(x,z);
                        if(s>steep) (steep,e,n)=(s,x,z);
                    }
                    yield return 0;
                }
                if(!Cliff(e,n,steep,ref best)) continue;
                yield return 0;
            }
            if(best.Score>0) d.cliffs.Add(best);
        }

        internal static bool Cliff(double e,double n,float steep,ref LifeSite best)
        {
            if(steep<45) return false;
            float dx=IntactHeight(e+4,n)-IntactHeight(e-4,n),dz=IntactHeight(e,n+4)-IntactHeight(e,n-4),grade=Mathf.Sqrt(dx*dx+dz*dz);
            if(grade<=0) return false;
            float high=IntactHeight(e+14*dx/grade,n+14*dz/grade)-IntactHeight(e-14*dx/grade,n-14*dz/grade);
            float worth=steep+high*(steep>55 && high>20?2:1);
            if(high<14 || worth<=best.Score) return false;
            LifeLand.Sample(e,n,out var g);
            best=new LifeSite{East=e,North=n,Height=g.Height,Score=worth,Heading=Mathf.Atan2(-dx,-dz),Room=high,Kind=LifeStation.Refuge,Species=Galekite};
            return true;
        }
    }
}
