using System;
using System.Collections.Generic;
using RootSite=System.ValueTuple<int,int,int>;
using Trip=Heliopause.KeepnutCrop.Trip;

namespace Heliopause
{
    // One fern patch, one crop year. The food budget uses 80 local rounds
    // (hp-xt2mc and hp-0x5xa), independent of the herd animation clock.
    internal static class PocketbillFood
    {
        const int Rounds=80,Trips=4*Rounds;
        internal static int Birds(KeepnutCrop crop) => crop.eaten.Count/(3*Rounds);

        // Streaming can run before the first fauna tick. Wait for every square
        // a root could occupy, including across the longitude seam. A cold
        // patch must be retried, never recorded as a year without hunters.
        internal static bool Ready(int x,int z)
        {
            const int side=FloraField.ShrubSide;
            double e=x*(double)side,n=z*(double)side;
            return LifeAtlas.Ready(LifeAtlas.DemeAt(e,n)) &&
                LifeAtlas.Ready(LifeAtlas.DemeAt(e+side,n)) &&
                LifeAtlas.Ready(LifeAtlas.DemeAt(e,n+side)) &&
                LifeAtlas.Ready(LifeAtlas.DemeAt(e+side,n+side));
        }

        internal static KeepnutCrop Crop(FloraField field,int x,int z,int year) =>
            Ready(x,z)?field.NutCrop(x,z,year):null;

        internal static bool CanFeed(int roots,int year) =>
            OceanWorld.World==0 && roots*Keepnut.Half(OceanWorld.Seed(0),year)>=Trips;

        internal static KeepnutCrop Plan(int year,IEnumerable<RootSite> mature,IEnumerable<RootSite> gaps) =>
            new Planner().Plan(year,mature,gaps);

        internal static bool Shelter(LifeEvent hunt,double now,double east,double north)
        {
            if(hunt.Kind!=LifeEventKind.Hunt || now<hunt.Start || now>=hunt.Start+hunt.Length) return false;
            double dx=hunt.East-east,dz=LifeLand.Nearest(hunt.North,north)-north;
            return dx*dx+dz*dz<=40*40;
        }

        // Insulated under cover. Stop before a hot exposed crossing.
        internal static bool Cool(float sun,float air) => sun>0 && air>=0 && air+14*sun<32;

        // A feeding stone beside each working shrub. One loaded hop out,
        // one beat to open the shell, one empty hop back. Longer crossings
        // use whole fast hops, ending in stance even on the last short hop.
        internal const double StoneDistance=.36;
        internal static readonly double Meal=2*Crossing(StoneDistance)+PocketbillMotion.Period;
        internal static readonly double Split=Crossing(StoneDistance)+1d/6; // first bill contact
        internal const double Handling=4; // dig and tamp, as in PocketbillViews
        internal static double Distance(RootSite a,RootSite b)
        {
            if(a==b) return 0;
            FloraField.NutPoint(a,out double x,out double z);
            FloraField.NutPoint(b,out double e,out double n);
            return Math.Sqrt((x-e)*(x-e)+(z-n)*(z-n));
        }

        internal static double Crossing(double metres) =>
            Math.Ceiling(metres/(.8*PocketbillMotion.Period))*PocketbillMotion.Period;

        // Rotate meals and fourth trips separately so every bird eats 240.
        // A cache follows a complete trio even when earlier gaps were absent.
        internal static int Carrier(int mealsBefore,bool store,int birds) =>
            (store?mealsBefore/3:mealsBefore)%birds;

        internal static KeepnutCrop Reserve(int year,IEnumerable<RootSite> mature,IEnumerable<RootSite> gaps,
            Func<Trip,bool> safe) => new Planner().Reserve(year,mature,gaps,safe);

        // One planner per stand replay. Standalone calls get independent crops.
        internal sealed class Planner
        {
            readonly KeepnutCrop crop=new();
            readonly List<RootSite> roots=new(),sites=new(),free=new();
            readonly List<Trip> slots=new();
            readonly HashSet<RootSite> claimed=new();
            readonly HashSet<(RootSite,int)> departures=new();
            readonly Dictionary<(RootSite,int),RootSite> caches=new();
            double[] ready=Array.Empty<double>();
            RootSite[] home=Array.Empty<RootSite>();

            bool Departed(Trip t) => departures.Contains((t.source,t.ordinal));
            RootSite? Destination(Trip t) => caches.TryGetValue((t.source,t.ordinal),out var site)?site:null;

            static void SortedUnique(List<RootSite> list,IEnumerable<RootSite> source)
            {
                list.Clear();
                list.AddRange(source);
                list.Sort();
                int count=0;
                for(int i=0;i<list.Count;i++)
                    if(count==0 || list[i]!=list[count-1]) list[count++]=list[i];
                list.RemoveRange(count,list.Count-count);
            }

            internal KeepnutCrop Plan(int year,IEnumerable<RootSite> mature,IEnumerable<RootSite> gaps)
            {
                RootSite? last=null;
                double east=0,north=0;
                WorldClimate.Day day=default;
                uint hunter=0;
                double next=double.NegativeInfinity;
                LifeEvent hunt=default;

                bool Present(Trip trip)
                {
                    // Slots arrive in source order. Use the local day's curve
                    // through this shrub's short run of consecutive departures.
                    if(last!=trip.source)
                    {
                        last=trip.source;
                        FloraField.NutPoint(trip.source,out east,out north);
                        day=WorldClimate.DayAt(WorldClimate.Way(0,trip.when),0,east/OceanWorld.Radius,
                            north/OceanWorld.Radius,OceanWorld.IntactHeight(east,north));
                    }
                    double age=trip.when-day.Epoch;
                    if(!Cool(day.Sun(age),day.At(age))) return false;

                    // The hunter's diary follows the quarry. A missing survey
                    // cannot mean safety on a guest arriving ahead of the host.
                    uint deme=LifeAtlas.DemeAt(east,north);
                    if(hunter!=LifeAtlas.Key(deme,64))
                    {
                        // Remote harvest validation can be outside the streaming ring.
                        if(!LifeAtlas.Ready(deme)) LifeAtlas.Survey(deme);
                        hunter=LifeAtlas.Key(deme,64);
                        next=double.NegativeInfinity;
                    }
                    if(trip.when>=next)
                        next=LifeScript.Event(hunter,trip.when,out hunt)?hunt.Start+hunt.Length:double.PositiveInfinity;
                    return !Shelter(hunt,trip.when,east,north);
                }

                return Reserve(year,mature,gaps,Present);
            }

            internal KeepnutCrop Reserve(int year,IEnumerable<RootSite> mature,IEnumerable<RootSite> gaps,
                Func<Trip,bool> safe)
            {
                crop.Reset();
                claimed.Clear();
                slots.Clear();
                SortedUnique(roots,mature);
                if(!CanFeed(roots.Count,year)) return crop;
                bool Count(Trip t)
                {
                    if(safe(t)) slots.Add(t);
                    return false;
                }
                crop.Fill(year,roots,Count,t=>null,s=>false,claimed);
                if(slots.Count<Trips) return crop;

                SortedUnique(sites,gaps);
                sites.RemoveAll(site=>roots.BinarySearch(site)>=0);
                double end=LifeClock.At(0,year+LifeClock.Opening(LifeSeason.Hard));
                // Retry in the same buffers. A list keeps the sorted tie order
                // without a tree traversal stack for every cache search.
                int flock=slots.Count/Trips;
                if(ready.Length<flock)
                {
                    ready=new double[flock];
                    home=new RootSite[flock];
                }
                for(int birds=flock;birds>0;birds--)
                {
                    // Prefer meals over stores. If distant caches cost a bird
                    // its ration, retry with fewer before reducing the flock.
                    for(int limit=sites.Count;;limit/=2)
                    {
                        free.Clear();
                        free.AddRange(sites);
                        Array.Clear(ready,0,birds);
                        Array.Clear(home,0,birds);
                        departures.Clear();
                        caches.Clear();
                        int count=0;
                        foreach(var trip in slots)
                        {
                            bool store=count%4==3;
                            int bird=Carrier(count-count/4,store,birds);
                            var root=trip.source;
                            if(ready[bird]!=0 && ready[bird]+Crossing(Distance(home[bird],root))>trip.when) continue;
                            double duration=store?0:Meal;
                            if(trip.when+duration>end) break;
                            if(store && caches.Count<limit && Choose(trip,free) is RootSite gap)
                            {
                                double round=2*Crossing(Distance(root,gap))+Handling;
                                if(trip.when+round<=end)
                                {
                                    free.Remove(gap);
                                    caches.Add((root,trip.ordinal),gap);
                                    duration=round;
                                }
                            }
                            departures.Add((root,trip.ordinal));
                            ready[bird]=trip.when+duration;
                            home[bird]=root;
                            if(++count==birds*Trips)
                            {
                                crop.Fill(year,roots,Departed,Destination,s=>true,claimed);
                                return crop;
                            }
                        }
                        if(caches.Count==0) break;
                    }
                }
                return crop;
            }
        }

        static RootSite? Choose(Trip t,List<RootSite> free)
        {
            RootSite? best=null;
            uint score=0;
            foreach(var site in free)
            {
                if(Distance(t.source,site)>12) continue;
                uint line=FloraField.NutPoint(site,out _,out _);
                uint rank=LifeHash.Seeded(t.seed,t.lineage,(uint)t.year,(uint)t.ordinal,line);
                if(best.HasValue && rank<=score) continue;
                best=site;
                score=rank;
            }
            return best;
        }
    }
}
