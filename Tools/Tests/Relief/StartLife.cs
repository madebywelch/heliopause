#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Who can be seen on the first walk of a new journey? Sample evenly across
    // the list, by day and at dusk, on the herds' own script. Times are those of
    // the blind play hp-dxycy: iron, the shelter beside the ship, a flight that
    // counts for nothing, then the graphite.
    public static class StartLife
    {
        const float Sight=150,Step=4,Length=1200,Stroll=2;
        static readonly Dictionary<(int,int),List<Crag>> tiles=new();

        static double Gap(double e,double n,double x,double z) => Math.Sqrt((e-x)*(e-x)+(n-z)*(n-z));

        static List<Crag> Rocks(int i,int j)
        {
            if(!tiles.TryGetValue((i,j),out var tile)) { CragRule.Lay(i,j,tile=new()); tiles[(i,j)]=tile; }
            return tile;
        }

        static readonly FloraHistory woods=new();
        static readonly Dictionary<(int,int),List<FloraField.StandingTrunk>> trunks=new();
        const double Plot=10;
        static (int,int) PlotAt(double e,double n) => ((int)Math.Floor(e/Plot),(int)Math.Floor(n/Plot));

        static void Plant(double e,double n)
        {
            var found=new List<FloraField.StandingTrunk>();
            FloraField.SolidTrunks(0,e,n,Sight+20,woods,(_,a,b,r)=>
            {
                foreach(var c in Rocks((int)Math.Floor(a/CragRule.Side),(int)Math.Floor(b/CragRule.Side)))
                    if(Gap(a,b,c.east,c.north)<r+c.Reach) return true;
                return false;
            },found);
            foreach(var t in found)
            {
                var plot=PlotAt(t.East,t.North);
                if(!trunks.TryGetValue(plot,out var list)) trunks[plot]=list=new();
                if(!LandingSite.Clear(t.East,t.North,t.Radius) && !list.Exists(o=>o.East==t.East && o.North==t.North)) list.Add(t);
            }
        }

        // Ground, rock, trunks with half a metre of leaves, and ferns where the
        // line runs low. Twelve metres of full fern hide whatever stands in them.
        static bool Seen(double e,double n,double x,double z,float tall)
        {
            double far=Gap(e,n,x,z);
            if(far<2) return true;
            float from=IntactHeight(e,n)+1.7f,to=IntactHeight(x,z)+tall,fern=0;
            double ux=(x-e)/far,uz=(z-n)/far;
            int steps=Math.Max(2,(int)(far/4));
            for(int i=1;i<steps;i++)
            {
                double t=i/(double)steps,a=e+(x-e)*t,b=n+(z-n)*t;
                float line=from+(to-from)*(float)t,ground=IntactHeight(a,b);
                if(ground>line) return false;
                if(line-ground<.7f)
                {
                    fern+=Habitat.Sample(a,b,ground,Vector3.up).Abundance(1)*(float)far/steps;
                    if(fern>12) return false;
                }
                foreach(var c in Rocks((int)Math.Floor(a/CragRule.Side),(int)Math.Floor(b/CragRule.Side)))
                    if(c.height+c.High>line && Gap(a,b,c.east,c.north)<c.Reach*.7f) return false;
                var (pi,pj)=PlotAt(a,b);
                for(int u=-1;u<=1;u++)
                for(int v=-1;v<=1;v++)
                {
                    if(!trunks.TryGetValue((pi+u,pj+v),out var list)) continue;
                    foreach(var w in list)
                    {
                        double along=(w.East-e)*ux+(w.North-n)*uz;
                        if(along>1 && along<far-1 && w.Top>line && Math.Abs((w.East-e)*uz-(w.North-n)*ux)<w.Radius+.5) return false;
                    }
                }
            }
            return true;
        }

        static (double e,double n) Ore(double east,double north,Matter kind)
        {
            var veins=new List<Lode>();
            PulseVeins.Search(0,east,north,ShipType.Swift.OreRange,veins);
            double best=double.MaxValue;
            var at=(east,north);
            foreach(var body in veins)
                if(body.ore==kind && PulseVeins.Outcrop(0,body,out var x,out var z) && Gap(x,z,east,north) is var d && d<best) (best,at)=(d,(x,z));
            return at;
        }

        // Where the player is, and false while he sits in the ship.
        static bool Eye(double e,double n,(double e,double n) iron,(double e,double n) graphite,float t,out double x,out double z)
        {
            (double,double) Go((double e,double n) a,(double e,double n) b,float since)
            {
                double far=Gap(a.e,a.n,b.e,b.n),k=far<.1?1:Math.Clamp(since*Stroll/far,0,1);
                return (a.e+(b.e-a.e)*k,a.n+(b.n-a.n)*k);
            }
            (double e,double n) ramp=(e+7.2,n-4.1),shelter=(e+20,n-8);
            float there=12+(float)Gap(ramp.e,ramp.n,iron.e,iron.n)/Stroll+60;
            double way=Gap(e,n,graphite.e,graphite.n);
            bool near=way<150;
            (x,z)=t<there?Go(ramp,iron,t-12):t<480?Go(iron,shelter,t-there):
                near?Go(shelter,graphite,t-480):
                Go((graphite.e+(e-graphite.e)*30/way,graphite.n+(n-graphite.n)*30/way),graphite,t-780);
            return near || t<420 || t>=780;
        }

        static double Dusk(double e,double n)
        {
            double r=LifeLand.Radius(0);
            float last=-1;
            for(double t=0;t<1e6;t+=60)
            {
                float y=SolarSystem.Surface(0,e/r,n/r,0,t).Direction.y;
                if(last>.06f && y<=.06f) return t;
                last=y;
            }
            return 0;
        }

        public static void Run()
        {
            try
            {
                World=0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(LandingSite.PreviewTerrain);
                LifeAtlas.Forget();
                using var csv=File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT")??".","start-life.csv"));
                csv.WriteLine("start,east,north,hour,sun,iron,graphite,seconds,kinds,nearest,nearestKind,herds1200,towns300,wooded,reedhartGround,reedhartGroundIfOpen,inLanding");
                int day=0,dusk=0;
                var surveyed=new HashSet<uint>();
                var census=new SortedDictionary<int,(int herds,int heads)>();
                var list=LandingSite.Clearings;
                int counted=0;
                var watch=System.Diagnostics.Stopwatch.StartNew();
                int samples=Math.Min(24,list.Length);
                for(int sample=0;sample<samples;sample++)
                {
                    int index=sample*list.Length/samples;
                    counted++;
                    var (e,n)=((double)list[index].x,(double)list[index].z);
                    tiles.Clear();
                    LifeAtlas.Tick(e,n,float.PositiveInfinity);
                    var homes=new List<HerdHome>();
                    int towns=0,wood=0,fit=0,fitOpen=0;
                    Span<LifeSite> sites=stackalloc LifeSite[8];
                    for(int a=-1;a<=1;a++)
                    for(int b=-1;b<=1;b++)
                    {
                        uint deme=LifeAtlas.DemeAt(e+a*LifeAtlas.Breadth,n+b*LifeAtlas.Breadth);
                        homes.AddRange(LifeAtlas.Herds(deme));
                        if(surveyed.Add(deme)) foreach(var h in LifeAtlas.Herds(deme))
                        {
                            var (herds,heads)=census.GetValueOrDefault(h.species);
                            census[h.species]=(herds+1,heads+h.seats);
                        }
                        int count=LifeAtlas.Colonies(deme,sites);
                        for(int i=0;i<count;i++) if(Gap(sites[i].East,sites[i].North,e,n)<300) towns++;
                    }
                    for(int i=0;i<64;i++)
                    {
                        double a=i*2.399963,r=150*Math.Sqrt((i+.5)/64);
                        LifeLand.Sample(e+r*Math.Sin(a),n+r*Math.Cos(a),out var g);
                        if(g.Canopy>.25f) wood++;
                        if(LifeNiche.Allowed(FaunaKinds.Reedhart,0,in g)) fit++;
                        g.Canopy=0;
                        if(LifeNiche.Allowed(FaunaKinds.Reedhart,0,in g)) fitOpen++;
                    }
                    var iron=Ore(e,n,Matter.Iron);
                    var graphite=Ore(e,n,Matter.Graphite);
                    trunks.Clear();
                    Plant(e,n);
                    Plant(graphite.e,graphite.n);
                    for(int hour=0;hour<2;hour++)
                    {
                        double start=hour==0?0:Dusk(e,n),nearest=double.MaxValue;
                        string who="none";
                        var kinds=new SortedDictionary<string,float>();
                        float seconds=0;
                        bool landing=false;
                        for(float t=0;t<Length;t+=Step)
                        {
                            bool outside=Eye(e,n,iron,graphite,t,out var x,out var z);
                            double now=start+t;
                            bool any=false;
                            foreach(var h in homes)
                            {
                                if(!LifeScript.Where(h,now,out var plan) || Gap(plan.East,plan.North,e,n)>2400) continue;
                                double middle=Gap(plan.East,plan.North,x,z);
                                string name=FaunaField.AnimalName(h.species);
                                if(outside && h.species!=FaunaKinds.Ferndiver && middle<nearest) (nearest,who)=(middle,name);
                                if(middle>Sight+120 && Gap(plan.East,plan.North,e,n)>160) continue;
                                bool shown=false;
                                for(int seat=0;seat<h.seats;seat++)
                                {
                                    if(!FaunaPopulation.Occupant(h.key,h.species,seat,LifeClock.Year(h.key,now)).Lives) continue;
                                    LifeScript.Stand(h,seat,now,out double ae,out double an,out _,out _);
                                    // A pair of the wood walks its border. See DecideShy.
                                    if(h.species==FaunaKinds.Ferndiver)
                                    {
                                        ref readonly var bed=ref h.summer.sites[HerdHome.Bed];
                                        FaunaField.ShyPlan(h.key,seat,bed.East,bed.North,now,3,out double se,out double sn,out var does);
                                        if(does is not (FaunaAct.Graze or FaunaAct.Lie)) (ae,an)=(se,sn);
                                    }
                                    landing|=t<60 && Math.Abs(ae-e)<12 && Math.Abs(an-n-3)<26;
                                    if(!outside || shown || Gap(ae,an,x,z)>Sight) continue;
                                    shown=Seen(x,z,ae,an,Mathf.Max(.4f,FaunaField.AnimalSize(h.species).y*.7f));
                                }
                                if(!shown) continue;
                                any=true;
                                kinds[name]=kinds.GetValueOrDefault(name)+Step;
                            }
                            if(any) seconds+=Step;
                        }
                        if(seconds>=10) { if(hour==0) day++; else dusk++; }
                        double radius=LifeLand.Radius(0);
                        float sun=Mathf.Asin(SolarSystem.Surface(0,e/radius,n/radius,0,start).Direction.y)*Mathf.Rad2Deg;
                        int close=homes.Count(h=>h.species!=FaunaKinds.Ferndiver && LifeScript.Where(h,start,out var p) && Gap(p.East,p.North,e,n)<1200);
                        string row=FormattableString.Invariant($"{index+1},{e},{n},{(hour==0?"day":"dusk")},{sun:F0},{Gap(iron.e,iron.n,e,n):F0},{Gap(graphite.e,graphite.n,e,n):F0},{seconds:F0},{string.Join(" ",kinds.Select(k=>$"{k.Key}:{k.Value:F0}"))},{nearest:F0},{who},{close},{towns},{wood/64f:F2},{fit/64f:F2},{fitOpen/64f:F2},{landing}");
                        csv.WriteLine(row);
                        Debug.Log("RELIEF "+row);
                    }
                }
                Debug.Log($"RELIEF census of {surveyed.Count} squares: "+string.Join(", ",census.Select(c=>$"{FaunaField.AnimalName(c.Key)} {c.Value.herds} herds {c.Value.heads} seats")));
                Debug.Log($"RELIEF seen ten seconds or more, of {counted}: day {day}, dusk {dusk}, in {watch.Elapsed.TotalSeconds:F0} s");
                Debug.Log("PASS completed");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); LifeAtlas.Forget(); }
        }
    }
}
#endif
