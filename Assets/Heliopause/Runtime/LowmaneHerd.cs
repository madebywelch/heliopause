using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.FaunaKinds;
using static Heliopause.HerdHome;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static partial class LifeAtlas
    {
        // At most one family per square, drawn at one per 33 square km
        // of cold rim before checking the walks to feeding ground.
        static IEnumerable<int> RimHerd(Deme d)
        {
            if(!LifeNiche.Embodied(Lowmane)) yield break;
            var row=LifeNiche.Of(Lowmane);
            // An 18,000-square survey found that 86% of the candidate
            // grazing area can also support both a bed and a windward stand.
            const double usable=.86;
            double chance=row.Crowd*Breadth*Breadth/(1e6*row.Seats*usable);
            float draw=LifeHash.Unit(d.key,901);
            if(draw>=chance) yield break;
            int open=0;
            options.Clear();
            const int stride=2;
            for(int z=Rim;z<Rim+Inner;z+=stride)
            for(int x=Rim;x<Rim+Inner;x+=stride)
            {
                int k=z*Across+x;
                var (e,n)=Spot(k);
                LifeLand.Sample(e,n,out land[k]);
                yield return 0;
                if(!LifeNiche.Allowed(Lowmane,World,in land[k])) continue;
                open++;
                float food=ForageAt(in land[k]);
                if(food>.04f) options.Add((food,e,n,k));
            }
            d.fertile=(float)(open*stride*stride)/(Inner*Inner);
            if(draw>=chance*d.fertile) yield break;
            options.Sort((a,b)=>b.value!=a.value?b.value.CompareTo(a.value):a.water.CompareTo(b.water));
            var ways=Ways(Lowmane);
            // Keep the former shore animals' identities out of this family.
            uint key=Key(d.key,96);
            for(int a=0;a<Math.Min(12,options.Count);a++)
            {
                var (food,e,n,k)=options[a];
                yield return 0;
                if(!Holds(Lowmane,e,n,ways.Room)) continue;
                var ground=new Ground();
                ground.sites[FeedA]=Site(FeedA,LifeStation.Feed,e,n,land[k].Height,food,ways.Room);
                // Find a lee close enough to walk back in the dark.
                foreach(var _ in Banks(ground,FeedA,key)) yield return 0;
                if(!ground.Has(Bed)) continue;
                foreach(var _ in Banks(ground,Bed,key)) yield return 0;
                if(!ground.Has(HerdHome.Lookout)) continue;
                var range=new List<LifeSite>();
                foreach(var _ in GrazingRange(ground,range)) yield return 0;
                // Keep the original route until there are enough stops to rest one.
                if(range.Count+(ground.Has(FeedB)?2:1)>=3)
                {
                    var extended=new Ground(range.Count);
                    ground.sites.CopyTo(extended.sites,0);
                    range.CopyTo(extended.sites,Roles);
                    ground=extended;
                }
                d.herds.Add(new HerdHome{key=key,species=Lowmane,seats=row.Seats,summer=ground,winter=ground});
                yield break;
            }
        }

        // Keep the stand and the leader's 14 m search inside the family's
        // square, including at the date line. At .8 m/s, 360 m each way
        // leaves 660 s for grazing before the midday rest.
        static IEnumerable<int> GrazingRange(Ground ground,List<LifeSite> range)
        {
            var bed=ground.sites[Bed];
            var ways=Ways(Lowmane);
            double margin=ways.Room+14;
            var first=ground.sites[FeedA];
            var second=ground.sites[FeedB];
            var candidates=new List<LifeSite>();
            for(int z=0;z<Inner;z++)
            for(int x=0;x<Inner;x++)
            {
                var (e,n)=Spot((z+Rim)*Across+x+Rim);
                if(Apart(e-bed.East,n-bed.North) is <30 or >360 ||
                    !Within(e-margin,n-margin) || !Within(e+margin,n+margin)) continue;
                if(Apart(e-first.East,n-first.North)<2*margin ||
                    ground.Has(FeedB) && Apart(e-second.East,n-second.North)<2*margin) continue;
                LifeLand.Sample(e,n,out var g);
                yield return 0;
                // Raintripe takes decades to replace. Seek the faster crop.
                if(g.Cushion>0 && LifeNiche.Allowed(Lowmane,World,in g))
                    candidates.Add(Site(0,LifeStation.Feed,e,n,g.Height,g.Cushion,ways.Room));
            }
            candidates.Sort((a,b)=>a.Score!=b.Score?b.Score.CompareTo(a.Score):
                a.East!=b.East?a.East.CompareTo(b.East):a.North.CompareTo(b.North));
            foreach(var candidate in candidates)
            {
                yield return 0;
                if(!Clear(Lowmane,bed.East,bed.North,candidate.East,candidate.North)) continue;
                yield return 0;
                if(!Holds(Lowmane,candidate.East,candidate.North,ways.Room)) continue;
                var site=candidate;
                site.Index=(ushort)(Roles+range.Count);
                range.Add(site);
                if(range.Count==16) yield break;
            }
        }

        static float ForageAt(in LifeGround g) => g.Cushion+3*g.Lichen;
        static LifeSite Site(int slot,LifeStation kind,double e,double n,float height,float score,float room) =>
            new(){Species=Lowmane,Index=(ushort)slot,Kind=kind,East=e,North=n,Height=height,Score=score,Room=room};

        // The bed is the hub. Test the whole family footprint and its path
        // to the windward stand or grazing ground before accepting either.
        static IEnumerable<int> Banks(Ground ground,int hub,uint key)
        {
            var centre=ground.sites[hub];
            var ways=Ways(Lowmane);
            for(int i=0;i<22;i++)
            {
                double angle=i*2.399963+6.28*LifeHash.Unit(key,902,(uint)hub);
                float r=ways.Near+(ways.Far-ways.Near)*LifeHash.Unit(key,903,(uint)hub,(uint)i);
                double e=centre.East+Math.Sin(angle)*r,n=centre.North+Math.Cos(angle)*r;
                if(!Within(e,n)) continue;
                LifeLand.Sample(e,n,out var g);
                yield return 0;
                if(!LifeNiche.Allowed(Lowmane,World,in g)) continue;
                if(hub==FeedA)
                {
                    float lee=2-g.Wind-.04f*g.Slope;
                    if(lee>ground.sites[Bed].Score && Fits(7)) ground.sites[Bed]=Site(Bed,LifeStation.Bed,e,n,g.Height,lee,7);
                    continue;
                }
                var first=ground.sites[FeedA];
                if(Apart(first.East-e,first.North-n)<ways.Room*2) continue;
                float exposure=.01f+g.Wind;
                if(exposure>ground.sites[HerdHome.Lookout].Score && Fits(11))
                    ground.sites[HerdHome.Lookout]=Site(HerdHome.Lookout,LifeStation.Lookout,e,n,g.Height,exposure,11);
                float food=ForageAt(in g);
                // Saved kills refer to FeedB. Only new stops need the wider margin.
                if(food>.04f && food>ground.sites[FeedB].Score && Fits(ways.Room))
                    ground.sites[FeedB]=Site(FeedB,LifeStation.Feed,e,n,g.Height,food,ways.Room);

                bool Fits(float room) => Holds(Lowmane,e,n,room) && Clear(Lowmane,centre.East,centre.North,e,n);
            }
        }
    }
}

namespace Heliopause
{
    [AutoStaticsCleanup]
    internal static partial class LowmaneYear
    {
        // A single calf in each family year. Cache the local morning by
        // family and year, so a list of mothers does not rebuild the sky.
        static readonly (uint family,uint seed,int year,double birth)[] mornings=new (uint,uint,int,double)[256];

        internal static double Birth(uint family,int year)
        {
            ref var record=ref mornings[(LifeHash.Seeded(Seed(2),family,904)+(uint)year)&255];
            if(record.family==family && record.seed==Seed(2) && record.year==year) return record.birth;
            var (e,n)=LifeAtlas.Heart(2,family);
            double from=LifeClock.At(2,family,year+LifeClock.Opening(LifeSeason.Birth));
            double radius=RadiusOf(2);
            double dawn=Ephemeris.NextMorning(2,Orbit.Radial(e/radius,n/radius),from);
            double birth=LifeClock.Year(2,family,dawn+3600*(1+LifeHash.UnitOn(2,family,905,(uint)year)));
            record=(family,Seed(2),year,birth);
            return birth;
        }
    }

    public static partial class Ephemeris
    {
        // A herd asks for mornings decades apart. The table knots resolve a
        // Lumen dawn to within the hour. Rebuilding whole stretches of sky for
        // each calf would evict the pilot's current stretch on every survey.
        internal static double NextMorning(int world,double3 up,double after)
        {
            double day=SolarSystem.DayOf(world);
            // Only the ages of animals born before the table are ever seen.
            double shift=after<0?day*Math.Floor(after/day):Math.Max(0,after-(End-3*day));
            double begin=after-shift;
            int first=(int)Math.Floor(begin/Span);
            var table=Table;
            (double height,double rate) Knot(int index)
            {
                double height=0,rate=0;
                for(int i=0;i<Star;i++)
                {
                    int k=index*Row+i*6;
                    double mass=Mu(i)/Mu(Star)+(i==world?1:0);
                    height-=mass*(table[k]*up.x+table[k+1]*up.y+table[k+2]*up.z);
                    rate-=mass*(table[k+3]*up.x+table[k+4]*up.y+table[k+5]*up.z);
                }
                return (height,rate*Span);
            }

            var a=Knot(first);
            for(int i=first;i<=first+Math.Ceiling(day/Span)+1;i++)
            {
                var b=Knot(i+1);
                if(a.height<=0 && b.height>0)
                {
                    // Hermite interpolation in the single direction that
                    // matters, the normal to the horizon at home.
                    double lo=0,hi=1;
                    for(int j=0;j<18;j++)
                    {
                        double t=(lo+hi)*.5,r=1-t;
                        double height=(1+2*t)*r*r*a.height+t*r*r*a.rate+t*t*((3-2*t)*b.height-r*b.rate);
                        if(height>0) hi=t; else lo=t;
                    }
                    double dawn=(i+hi)*Span;
                    if(dawn>=begin) return shift+dawn;
                }
                a=b;
            }
            return after+day;
        }
    }

    internal static partial class LifeScript
    {
        // At each turn of a grazing round, read the sky where this family
        // sleeps. An observer arriving later sees the same journey in progress.
        static Span RimRound(HerdHome h,double now)
        {
            var ground=h.summer;
            var bed=ground.sites[Bed];
            const double duration=1800;
            const float heat=5;
            double lead=duration*LifeHash.Unit(h.key,910);
            int round=(int)Math.Floor((now+lead)/duration);
            double start=round*duration-lead,end=start+duration,time=Math.Max(0,start);
            double lat=bed.East/RadiusOf(2),lon=bed.North/RadiusOf(2);
            int Stop(double at,out bool night)
            {
                at=Math.Max(0,at);
                var sky=WorldClimate.DayAt(2,lat,lon,bed.Height,at);
                night=!sky.Sunlit;
                if(sky.Now>heat) return HerdHome.Lookout;
                if(night && math.dot(Orbit.Radial(lat,lon),BinarySystem.Separation(2,3,at))<=RadiusOf(2)) return Bed;
                return FeedA;
            }
            int stop=Stop(time,out bool night);
            // A long night or heat spell keeps the same places across
            // rounds. Only leave the shelter when the sky changes.
            bool still=stop!=FeedA;
            bool settled=still && Stop(start-duration,out _)==stop;
            bool staying=still && Stop(end,out _)==stop;
            uint visit=LifeHash.Of(h.key,911,still?(uint)stop:(uint)round);
            if(stop==Bed) return StayAt(Bed,FaunaAct.Lie,start,end);
            bool hot=stop==HerdHome.Lookout;
            double year=LifeClock.Year(h.key,time);
            int feed=HerdHome.Lookout;
            if(!hot && ground.sites.Length==Roles)
            {
                bool alternate=ground.Has(FeedB) && !LifeLedger.Shunned(h.key,FeedB,year) &&
                    ((visit&1)==1 || LifeLedger.Shunned(h.key,FeedA,year));
                feed=alternate?FeedB:FeedA;
            }
            else if(!hot)
            {
                // Keep the old station numbers for saved kills. Skip a
                // shunned stop without changing any later round's choice.
                int original=ground.Has(FeedB)?2:1;
                int count=ground.sites.Length-Roles+original;
                // Rest a quarter of the range for a full local day. Even
                // the slowest cushion replaces .75 of a crown in that
                // time (Regrow), more than a .72 cut. Raintripe remains
                // subject to its own much longer recovery at the root.
                int rest=(count+3)/4;
                int active=count-rest;
                int period=(int)Math.Ceiling(SolarSystem.DayOf(2)/duration);
                int block=(int)Math.Floor(round/(double)period);
                int first=(int)((h.key+(long)block*rest+count)%count);
                for(int i=0;;i++)
                {
                    if(i==active) return StayAt(Bed,FaunaAct.Lie,start,end);
                    int index=(first+(round+i+active)%active)%count;
                    feed=index<original?FeedA+index:Roles+index-original;
                    if(!LifeLedger.Shunned(h.key,feed,year)) break;
                }
            }
            double walk=Span2(in bed,in ground.sites[feed])/Pace(Lowmane);
            double back=end-(hot?0:night?90:240);
            double arrive=settled?start:start+walk,leave=staying?back:back-walk;
            if(now<arrive) return Leg(h,ground,Bed,feed,start,walk,now);
            if(now<leave)
            {
                var stay=StayAt(feed,hot?FaunaAct.Stand:FaunaAct.Graze,arrive,leave);
                // The round was chosen in the cool. When the bed passes the same
                // heat before it ends, they cool where they fed. One stay, so
                // nobody changes place. The next round takes them to the wind.
                if(!hot)
                {
                    double warms=time+WorldClimate.DayAt(2,lat,lon,bed.Height,time).Until(heat,true);
                    if(warms<leave) stay.warms=warms;
                }
                return stay;
            }
            if(now<back) return Leg(h,ground,feed,Bed,back-walk,walk,now);
            return StayAt(Bed,FaunaAct.Lie,back,end);

            Span StayAt(int slot,FaunaAct act,double arrive,double leave)
            {
                var s=ground.sites[slot];
                return new Span{start=arrive,end=leave,fromEast=s.East,fromNorth=s.North,toEast=s.East,toNorth=s.North,
                    room=s.Room,site=s.Index,station=s.Kind,act=act,visit=visit,turn=float.NaN,settled=settled,staying=staying};
            }
        }
    }
}
