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

        internal static KeepnutCrop Plan(int year,IEnumerable<RootSite> mature,IEnumerable<RootSite> gaps)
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
                    LifeAtlas.Survey(deme);
                    hunter=LifeAtlas.Key(deme,64);
                    next=double.NegativeInfinity;
                }
                if(trip.when>=next)
                    next=LifeScript.Event(hunter,trip.when,out hunt)?hunt.Start+hunt.Length:double.PositiveInfinity;
                if(hunt.Kind!=LifeEventKind.Hunt || trip.when<hunt.Start) return true;
                double dx=hunt.East-east,dz=LifeLand.Nearest(hunt.North,north)-north;
                return dx*dx+dz*dz>40*40;
            }

            return Reserve(year,mature,gaps,Present);
        }

        // Insulated under cover. Stop before a hot exposed crossing.
        internal static bool Cool(float sun,float air) => sun>0 && air>=0 && air+14*sun<32;

        internal static KeepnutCrop Reserve(int year,IEnumerable<RootSite> mature,IEnumerable<RootSite> gaps,
            Func<Trip,bool> safe)
        {
            var roots=new SortedSet<RootSite>(mature);
            var slots=new HashSet<(RootSite,int)>();
            // Ask the crop for its schedule without charging a single nut.
            // A partial annual ration cannot start another bird.
            bool Count(Trip t)
            {
                if(safe(t)) slots.Add((t.source,t.ordinal));
                return false;
            }
            bool enough=roots.Count*Keepnut.Half(OceanWorld.Seed(0),year)>=Trips;
            var empty=new KeepnutCrop(year,roots,t=>enough && Count(t),t=>null,s=>false);
            int left=slots.Count/Trips*Trips;
            if(left==0) return empty;

            var free=new SortedSet<RootSite>(gaps);
            free.ExceptWith(roots);
            bool Present(Trip t)
            {
                if(left==0 || !slots.Contains((t.source,t.ordinal))) return false;
                left--;
                return true;
            }
            RootSite? Choose(Trip t)
            {
                FloraField.NutPoint(t.source,out double x,out double z);
                RootSite? best=null;
                uint score=0;
                foreach(var site in free)
                {
                    uint line=FloraField.NutPoint(site,out double e,out double n);
                    double dx=e-x,dz=n-z;
                    if(dx*dx+dz*dz>12*12) continue;
                    uint rank=LifeHash.Seeded(t.seed,t.lineage,(uint)t.year,(uint)t.ordinal,line);
                    if(best.HasValue && rank<=score) continue;
                    best=site;
                    score=rank;
                }
                return best;
            }
            return new KeepnutCrop(year,roots,Present,Choose,free.Remove);
        }
    }
}
