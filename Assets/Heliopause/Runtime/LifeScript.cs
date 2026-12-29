using System;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static Heliopause.HerdHome;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The year of a herd as arithmetic. Its middle walks from site to site, and
    // each animal does the same a few seconds behind the one before, with its own
    // place wherever the herd stops. Any moment costs the same to ask for, and
    // two players who ask get one answer.
    internal static partial class LifeScript
    {
        // A stretch of time in which the herd stands at one place or walks one line.
        internal struct Span
        {
            public double start,end;
            public double fromEast,fromNorth,toEast,toNorth;
            public float room;       // How far the band spreads while it stands
            public float turn;       // Bearing the site asks for, or NaN
            public uint visit;       // Seeds where each animal stands this time
            public ushort site;
            public LifeStation station;
            public FaunaAct act;
            public double warms;     // When a Lowmane stops feeding to cool, or 0
            public FaunaAct ActAt(double now) => warms>0 && now>=warms?FaunaAct.Stand:act;
            public bool walks,settled,staying;
            public double Length => end-start;
        }

        // Pace of the middle of the herd, seconds between two animals in the file,
        // and the quickest that any animal in the script may move.
        internal static float Pace(int species) => species switch {Reedhart=>1.0f,Sailback=>.95f,Tidecrown=>1.0f,Frostback=>.92f,Riftstalker=>1.35f,Ledgehorn=>.95f,Ferndiver=>.7f,_=>.8f};
        internal static float Walk(int species) => species switch {Sailback=>1.62f,Frostback=>1.55f,Riftstalker=>1.9f,Ferndiver=>1.2f,Lowmane=>.9f,_=>1.45f};
        const float Trek=.9f,Halt=150,Stage=270; // Seasonal pace, and a rest to graze after each stage
        static float File(int species) => species switch {Sailback=>4.8f,Ferndiver=>4.2f,_=>3.7f};

        // One round of the day: where the herd stops, what it does and how the time
        // is shared. The first stop is the first walk of the round, and the last
        // stop is where the next round begins.
        readonly struct Stop
        {
            public readonly int role;
            public readonly float share;
            public readonly FaunaAct act;
            public Stop(int role,float share,FaunaAct act) => (this.role,this.share,this.act)=(role,share,act);
        }
        static readonly Stop[][] Rounds=
        {
            new Stop[]{new(Water,290,FaunaAct.Drink),new(FeedA,170,FaunaAct.Graze),new(Bed,140,FaunaAct.Lie),new(Bed,50,FaunaAct.Graze)},
            new Stop[]{new(Haunt,260,FaunaAct.Bask),new(FeedA,230,FaunaAct.Graze),new(Bed,200,FaunaAct.Lie)},
            new Stop[]{new(FeedA,300,FaunaAct.Wade),new(Bed,210,FaunaAct.Lie),new(Bed,60,FaunaAct.Stand)},
            new Stop[]{new(Water,200,FaunaAct.Drink),new(FeedA,220,FaunaAct.Graze),new(Bed,190,FaunaAct.Lie),new(Bed,70,FaunaAct.Graze)},
            new Stop[]{new(HerdHome.Lookout,130,FaunaAct.Watch),new(Haunt,170,FaunaAct.Ambush),new(Bed,420,FaunaAct.Lie)},
            new Stop[]{new(FeedA,250,FaunaAct.Graze),new(HerdHome.Lookout,90,FaunaAct.Watch),new(Bed,240,FaunaAct.Lie)},
            Array.Empty<Stop>(),
            new Stop[]{new(FeedA,240,FaunaAct.Graze),new(Bed,260,FaunaAct.Lie),new(FeedB,200,FaunaAct.Graze),new(Bed,120,FaunaAct.Lie)},
            Array.Empty<Stop>()
        };

        const double Year=LifeClock.YearSeconds,Round=LifeClock.RoundSeconds;
        const double ToSummer=Year/6,ToWinter=Year*4/6;

        // The site behind a stop in this season. Calves drop at the nursery, bulls
        // meet on the display ground, and the pasture changes from round to round. A
        // place where people killed one of the herd is left alone for two years.
        static int Place(HerdHome h,int role,Ground g,long round,long past)
        {
            double year=round*Round/Year;
            var season=LifeClock.SeasonOf(year,out _);
            if(Dark(h,g,round,past)) return Bed;
            bool Fit(int site) => g.Has(site) && !LifeLedger.Shunned(h.key,g.sites[site].Index,year+past/8);
            // A lizard spends every other round on its warm rock.
            if(h.species==Sailback && role==FeedA && (round&1)!=0 && Fit(Haunt)) return Haunt;
            if(role==Bed && season==LifeSeason.Birth && Fit(Nursery)) return Nursery;
            if(role==FeedA && season==LifeSeason.Rut && Fit(HerdHome.Display)) return HerdHome.Display;
            if(role==FeedA && Fit(FeedB) && ((round&1)!=0 || !Fit(FeedA))) return FeedB;
            if(role==HerdHome.Lookout && h.species==Ledgehorn && (round&1)!=0 && Fit(Haunt)) return Haunt;
            // Water and sleep it cannot do without.
            return role==Water && g.Has(Water) || Fit(role)?role:Bed;
        }

        // Scales are stiff until the sun has warmed them. While it is down as the
        // round begins, a Sailback does not leave its rock.
        static bool Dark(HerdHome h,Ground g,long round,long past)
        {
            if(h.species!=Sailback) return false;
            double radius=LifeLand.Radius(OceanWorld.World),when=Math.Max(0,LifeClock.At(h.key,(past+round+.5)/8));
            ref readonly var bed=ref g.sites[Bed];
            return SolarSystem.Surface(OceanWorld.World,bed.East/radius,bed.North/radius,bed.Height,when).Direction.y<.09f;
        }

        // Rounds are counted from the opening of the summer, so that herds which
        // share a water come to it a third of a round apart.
        static double Phase(HerdHome h) => ToSummer-h.turn*(Round/3);

        static float Span2(in LifeSite a,in LifeSite b)
        {
            double x=b.East-a.East,z=b.North-a.North;
            return (float)Math.Sqrt(x*x+z*z);
        }

        // Metres from one site to the next. Every site has a clear walk to the bed,
        // so a pair without one of its own goes by way of it.
        static float Way(Ground g,int from,int to) =>
            from==to?0:g.Joined(from,to)?Span2(in g.At(from),in g.At(to)):Span2(in g.At(from),in g.sites[Bed])+Span2(in g.sites[Bed],in g.At(to));

        static int Last(HerdHome h,Ground g,long round,long past) => Place(h,Rounds[h.species][^1].role,g,round,past);

        // The stretch around a time on one ground. Time runs from the herd's own year zero.
        static Span Stay(HerdHome h,Ground g,double time,long past)
        {
            double phase=Phase(h);
            long round=(long)Math.Floor((time-phase)/Round);
            double open=phase+round*Round;
            var stops=Rounds[h.species];
            float pace=Pace(h.species);
            Span<int> to=stackalloc int[4];
            Span<float> way=stackalloc float[4];
            float walked=0,shares=0;
            int at=Last(h,g,round-1,past);
            int start=at;
            for(int i=0;i<stops.Length;i++)
            {
                to[i]=Place(h,stops[i].role,g,round,past);
                walked+=way[i]=Way(g,at,to[i])/pace;
                shares+=stops[i].share;
                at=to[i];
            }
            float free=Max(.25f*(float)Round,(float)Round-walked)/shares,hurry=walked>.75f*Round?(float)(.75*Round)/walked:1;
            double t=open;
            at=start;
            for(int i=0;i<stops.Length;i++)
            {
                double walk=way[i]*hurry,stand=stops[i].share*free;
                // The rounding of the last stop ends the round exactly.
                if(i==stops.Length-1) stand=open+Round-t-walk;
                if(time<t+walk) return Leg(h,g,at,to[i],t,walk,time);
                t+=walk;
                if(time<t+stand || i==stops.Length-1)
                {
                    ref readonly var s=ref g.At(to[i]);
                    var act=stops[i].act;
                    // A damp hollow has no open water. They take theirs with the sedge.
                    if(to[i]==HerdHome.Display || act==FaunaAct.Drink && s.Kind!=LifeStation.Water) act=FaunaAct.Graze;
                    if(h.species==Sailback && to[i]==Haunt) act=FaunaAct.Bask;
                    if(Dark(h,g,round,past)) act=FaunaAct.Lie;
                    if(to[i]==Haunt && h.species==Ledgehorn) act=FaunaAct.Lick;
                    return new Span{start=t,end=t+stand,fromEast=s.East,fromNorth=s.North,toEast=s.East,toNorth=s.North,room=s.Room,site=s.Index,station=s.Kind,act=act,
                        turn=act==FaunaAct.Drink?Facing(h,g):float.NaN,visit=LifeHash.Of(h.key,201,(uint)(past+round),(uint)to[i])};
                }
                t+=stand;
                at=to[i];
            }
            throw new InvalidOperationException("A round without an end");
        }

        // Drinkers stand toward the water that the ground was chosen for.
        static float Facing(HerdHome h,Ground g) => g.sites[Water].Heading;

        static Span Leg(HerdHome h,Ground g,int from,int to,double start,double seconds,double time)
        {
            ref readonly var a=ref g.At(from);
            ref readonly var b=ref g.At(to);
            var span=new Span{start=start,end=start+seconds,site=b.Index,station=b.Kind,act=FaunaAct.Walk,walks=true,turn=float.NaN};
            if(g.Joined(from,to)) { (span.fromEast,span.fromNorth,span.toEast,span.toNorth)=(a.East,a.North,b.East,b.North); return span; }
            ref readonly var hub=ref g.sites[Bed];
            float first=Span2(in a,in hub),second=Span2(in hub,in b);
            double turn=start+seconds*first/Max(.01f,first+second);
            if(time<turn) (span.end,span.fromEast,span.fromNorth,span.toEast,span.toNorth)=(turn,a.East,a.North,hub.East,hub.North);
            else (span.start,span.fromEast,span.fromNorth,span.toEast,span.toNorth)=(turn,hub.East,hub.North,b.East,b.North);
            return span;
        }

        // The seasonal walk: from wherever the herd rests, along the path, to the
        // first bed of the other ground. It joins the round that is next to begin.
        static bool Move(HerdHome h,Ground from,Ground to,double opens,double time,long past,out Span span)
        {
            span=default;
            bool back=to==h.summer; // The path is kept from summer to winter
            // Finish the walk in hand, then go.
            var last=Stay(h,from,opens,past);
            // A walk by way of the bed ends there.
            double leaves=last.walks?last.end:opens;
            if(time<leaves) { span=Stay(h,from,time,past); return true; }
            var path=h.route;
            int n=path.Length;
            double x=last.walks?last.toEast:last.fromEast,z=last.walks?last.toNorth:last.fromNorth;
            float hub=(float)Math.Sqrt(Square(x-from.sites[Bed].East)+Square(z-from.sites[Bed].North));
            double arrives=leaves+Lasts(hub+h.length);
            double phase=Phase(h);
            long round=(long)Math.Ceiling((arrives+260/Trek-phase)/Round);
            double joins=phase+round*Round;
            if(time>=joins) return false;
            int entry=Last(h,to,round-1,past);
            float total=hub+h.length+Way(to,Bed,entry);
            double t=time-leaves,cycle=Stage/Trek+Halt;
            double done=Lasts(total);
            ref readonly var gate=ref to.At(entry);
            if(t>=done)
            {
                span=new Span{start=leaves+done,end=joins,fromEast=gate.East,fromNorth=gate.North,toEast=gate.East,toNorth=gate.North,room=gate.Room,site=gate.Index,station=gate.Kind,
                    act=FaunaAct.Graze,turn=float.NaN,visit=LifeHash.Of(h.key,202,(uint)(past+round))};
                return true;
            }
            long stage=(long)(t/cycle);
            double within=t-stage*cycle,gone=stage*Stage+Math.Min(Stage,within*Trek);
            // Find the piece of path under this distance.
            double left=gone,ax=x,az=z;
            for(int i=0;i<=n;i++)
            {
                double bx,bz;
                if(i<n) (bx,bz)=back?path[n-1-i]:path[i];
                else (bx,bz)=(gate.East,gate.North);
                double piece=Math.Sqrt(Square(bx-ax)+Square(bz-az));
                if(left<=piece || i==n)
                {
                    double k=piece<.001?0:left/piece,px=ax+(bx-ax)*k,pz=az+(bz-az)*k;
                    if(within*Trek>=Stage)
                        span=new Span{start=leaves+stage*cycle+Stage/Trek,end=leaves+(stage+1)*cycle,fromEast=px,fromNorth=pz,toEast=px,toNorth=pz,room=8,act=FaunaAct.Graze,turn=float.NaN,visit=LifeHash.Of(h.key,203,(uint)(past+stage),back?1u:0)};
                    else
                    {
                        double begin=time-left/Trek,finish=begin+piece/Trek;
                        // A rest can fall inside this piece. End there, at the place itself.
                        double rest=leaves+stage*cycle+Stage/Trek,from0=leaves+stage*cycle;
                        double sx=ax,sz=az,ex=bx,ez=bz;
                        if(begin<from0) { double q=(from0-begin)*Trek/piece; sx=ax+(bx-ax)*q; sz=az+(bz-az)*q; begin=from0; }
                        if(finish>rest) { double q=((rest-time)*Trek+left)/piece; ex=ax+(bx-ax)*q; ez=az+(bz-az)*q; finish=rest; }
                        span=new Span{start=begin,end=finish,fromEast=sx,fromNorth=sz,toEast=ex,toNorth=ez,act=FaunaAct.Walk,walks=true,turn=float.NaN};
                    }
                    span.site=gate.Index;
                    span.station=i>0 && i<n?LifeStation.Crossing:gate.Kind;
                    return true;
                }
                left-=piece;
                (ax,az)=(bx,bz);
            }
            return false;
        }
        static double Square(double x) => x*x;
        static double Lasts(double metres) => metres/Trek+Math.Floor(metres/Stage)*Halt;

        // The stretch of the script around a moment.
        internal static Span At(HerdHome h,double now)
        {
            if(h.species==Lowmane) return RimRound(h,now);
            double year=LifeClock.Year(h.key,now),zero=Math.Floor(year);
            // Seconds since the herd's year opened. Whole rounds fit into a year.
            double time=(year-zero)*Year,shift=now-time;
            long past=8*(long)zero;
            Span span;
            if(!h.Travels) span=Stay(h,h.summer,time,past);
            else
            {
                bool warm=time>=ToSummer && time<ToWinter;
                var (here,there)=warm?(h.summer,h.winter):(h.winter,h.summer);
                bool moved=time>=ToWinter || warm;
                if(!moved || !Move(h,there,here,warm?ToSummer:ToWinter,time,past,out span)) span=Stay(h,here,time,past);
                // A herd that stands when the season turns gathers in time to go.
                double turns=warm?ToWinter:time<ToSummer?ToSummer:Year+ToSummer;
                if(!span.walks && time<turns) span.end=Math.Min(span.end,turns);
            }
            span.start+=shift;
            span.end+=shift;
            return span;
        }

        // Two stretches cover nearly every animal of a herd at one moment.
        struct Memo { public HerdHome home; public int epoch; public Span now,before; }
        static readonly Memo[] memos=new Memo[64];

        static Span Recall(HerdHome h,double now)
        {
            ref var m=ref memos[(h.key^h.key>>7^h.key>>19)&63];
            // A hunt changes which sites the herd avoids, even when the atlas stays.
            if(m.home!=h || m.epoch!=LifeLedger.Epoch) m=new Memo{home=h,epoch=LifeLedger.Epoch};
            if(now>=m.now.start && now<m.now.end) return m.now;
            if(now>=m.before.start && now<m.before.end) return m.before;
            var span=At(h,now);
            if(span.start>=m.now.end) m.before=m.now;
            if(span.start>m.now.start || m.now.end==0) m.now=span;
            else m.before=span;
            return span;
        }

        static void Middle(in Span s,double now,out double east,out double north)
        {
            double k=s.walks?Math.Clamp((now-s.start)/Math.Max(.001,s.Length),0,1):0;
            east=s.fromEast+(s.toEast-s.fromEast)*k;
            north=s.fromNorth+(s.toNorth-s.fromNorth)*k;
        }

        public static bool Where(uint herd,double now,out HerdPlan plan) => Where(LifeAtlas.Home(herd),now,out plan);
        internal static bool Where(HerdHome h,double now,out HerdPlan plan)
        {
            plan=default;
            if(h==null) return false;
            var s=Recall(h,now);
            plan.Herd=h.key;
            plan.Species=h.species;
            plan.Seats=h.seats;
            Middle(in s,now,out plan.East,out plan.North);
            (plan.NextEast,plan.NextNorth)=(s.toEast,s.toNorth);
            plan.Heading=s.walks?Atan2((float)(s.toEast-s.fromEast),(float)(s.toNorth-s.fromNorth)):float.IsNaN(s.turn)?0:s.turn;
            plan.Speed=s.walks?(float)(Math.Sqrt(Square(s.toEast-s.fromEast)+Square(s.toNorth-s.fromNorth))/Math.Max(.001,s.Length)):0;
            plan.Season=LifeClock.Season(h.key,now,out plan.Through);
            plan.ActAge=(float)(now-s.start);
            plan.ActLeft=(float)(s.end-now);
            plan.Station=s.station;
            plan.Site=s.site;
            plan.Act=s.ActAt(now);
            plan.Moving=s.walks;
            return true;
        }

        static float Smooth(float x) { x=Clamp01(x); return x*x*(3-2*x); }

        public static bool Slot(in HerdPlan plan,int seat,double now,out double east,out double north,out float heading,out FaunaAct act)
        {
            (east,north,heading,act)=(0,0,0,FaunaAct.Free);
            var h=LifeAtlas.Home(plan.Herd);
            if(h==null || (uint)seat>=(uint)h.seats) return false;
            Stand(h,seat,now,out east,out north,out heading,out act);
            return true;
        }

        // Where one animal is. The young keep to their mother, whatever seat she has.
        internal static void Stand(HerdHome h,int seat,double now,out double east,out double north,out float heading,out FaunaAct act)
        {
            float tied=Tie(h,seat,now,out int mother);
            Post(h,seat,now,out east,out north,out heading,out act);
            if(tied<=0) return;
            Post(h,mother,now-1.6,out double me,out double mn,out float mh,out var mothers);
            // Two calves of one mother lie on either side of her.
            float side=3.4f+.4f*LifeHash.Unit(h.key,211,(uint)seat),a=6.2832f*LifeHash.Unit(h.key,212,(uint)seat);
            me+=side*Sin(a);
            mn+=side*Cos(a);
            east+=(me-east)*tied;
            north+=(mn-north)*tied;
            if(tied>.5f) (heading,act)=(mh,mothers is FaunaAct.Graze or FaunaAct.Drink or FaunaAct.Wade or FaunaAct.Watch && LifeHash.Unit(h.key,213,(uint)seat,(uint)(long)(now/53))<.45f?Idle(h):mothers);
        }

        // One while a calf is under a year old, then nothing over the next months.
        static float Tie(HerdHome h,int seat,double now,out int mother)
        {
            ref var c=ref Ties(h,now);
            mother=c.mother[seat];
            if(mother<0) return 0;
            double year=LifeClock.Year(h.key,now),age=year-c.birth[seat];
            // A mother near her end is left a few minutes before it.
            return age<0?0:(1-Smooth((float)((age-.8)/.2)))*Smooth((float)((c.parting[seat]-year)*LifeClock.Duration/240));
        }

        // Which calf goes with which mother changes a few times a year.
        sealed class Bonds { public HerdHome home; public double from,until; public int epoch=-1; public readonly sbyte[] mother=new sbyte[FaunaPopulation.MaxFamily]; public readonly double[] birth=new double[FaunaPopulation.MaxFamily],parting=new double[FaunaPopulation.MaxFamily]; }
        static readonly Bonds[] bonds=new Bonds[64];

        static ref Bonds Ties(HerdHome h,double now)
        {
            ref var c=ref bonds[(h.key^h.key>>7^h.key>>19)&63];
            c??=new Bonds();
            if(c.home==h && c.epoch==LifeLedger.Epoch && now>=c.from && now<c.until) return ref c;
            (c.home,c.epoch)=(h,LifeLedger.Epoch);
            double year=LifeClock.Year(h.key,now);
            // Valid until the next life begins or ends in this herd.
            double from=year-.5,until=year+.5;
            for(int s=0;s<h.seats;s++)
            {
                var life=FaunaPopulation.Occupant(h.key,h.species,s,year);
                c.mother[s]=-1;
                c.birth[s]=life.Birth;
                foreach(double edge in stackalloc[]{life.Birth,life.End})
                    if(edge<=year) from=Math.Max(from,edge);
                    else until=Math.Min(until,edge);
                double next=FaunaPopulation.Arrival(h.key,h.species,s,year);
                until=Math.Min(until,next);
                if(!life.Lives || year-life.Birth>1 || !FaunaPopulation.Mother(h.key,h.species,s,life.Year,out uint family,out int cow,out int born) || family!=h.key) continue;
                var her=FaunaPopulation.Occupant(h.key,h.species,cow,year);
                if(her.Lives && her.Year==born) (c.mother[s],c.parting[s])=((sbyte)cow,her.End);
            }
            c.from=LifeClock.At(h.key,from);
            c.until=LifeClock.At(h.key,until);
            return ref c;
        }

        // Between mouthfuls. A Lowmane that stands is cooling and nothing else,
        // so the player can read heat from it.
        static FaunaAct Idle(HerdHome h) => h.species==Lowmane?FaunaAct.Watch:FaunaAct.Stand;

        static bool Bull(HerdHome h,int seat) => h.species is Reedhart or Frostback or Ledgehorn && seat>=h.seats-3;

        // The place of a seat as if it had no mother. Everyone walks the same line,
        // one behind the other. Where the herd stands, each goes to its own spot and
        // comes back to the line before it leaves.
        static void Post(HerdHome h,int seat,double now,out double east,out double north,out float heading,out FaunaAct act)
        {
            bool bull=Bull(h,seat);
            int place=(seat*(h.species==Lowmane?7:5)+(int)(h.key%7))%h.seats;
            float lag=bull?100+18*(seat-h.seats+3):place*File(h.species);
            double then=now-lag;
            var s=Recall(h,then);
            Middle(in s,then,out east,out north);
            act=s.ActAt(then);
            float along=Atan2((float)(s.toEast-s.fromEast),(float)(s.toNorth-s.fromNorth));
            if(bull) { Bachelor(h,seat,now,then,in s,ref east,ref north,out heading,ref act); return; }
            if(s.walks)
            {
                // A file, not a rail.
                float side=(LifeHash.Unit(h.key,221,(uint)seat)-.5f)*2.4f*Smooth((float)Math.Min(then-s.start,s.end-then)/9);
                east+=side*Cos(along);
                north-=side*Sin(along);
                heading=along;
                return;
            }
            float r=s.room*Sqrt((place+.5f)/h.seats),a=place*2.399963f+6.2832f*(s.visit*(1f/4294967296f));
            // Two keep the rim and look out.
            bool guard=place>=h.seats-2 && h.seats>6;
            float pace=.62f*(Walk(h.species)-.1f),ramp=Min((float)s.Length*.45f,Max(6,1.5f*r/pace));
            float reach=(s.settled?1:Smooth((float)(then-s.start)/ramp))*(s.staying?1:Smooth((float)(s.end-then)/ramp));
            r*=Min(1,ramp*pace/(1.5f*Max(.1f,r)));
            east+=r*reach*Sin(a);
            north+=r*reach*Cos(a);
            float age=(float)(then-s.start),left=(float)(s.end-then);
            if(!s.settled && age<ramp && r>.8f) { heading=a; act=FaunaAct.Walk; return; }
            if(!s.staying && left<ramp && r>.8f) { heading=a+PI; act=FaunaAct.Walk; return; }
            // Each changes its mind on its own beat.
            float beat=41+17*LifeHash.Unit(h.key,222,(uint)seat);
            float whim=LifeHash.Unit(s.visit,223,(uint)seat,(uint)(int)(age/beat));
            heading=float.IsNaN(s.turn)?a+2.4f*LifeHash.Unit(s.visit,224,(uint)seat,act==FaunaAct.Lie?0:(uint)(int)(age/beat)):s.turn+.5f*(whim-.5f);
            if(guard && act is FaunaAct.Graze or FaunaAct.Drink or FaunaAct.Wade or FaunaAct.Lie or FaunaAct.Lick) { heading=a; act=FaunaAct.Watch; }
            else if(act is FaunaAct.Graze or FaunaAct.Drink or FaunaAct.Wade && whim<.16f) act=Idle(h);
            else if(act is FaunaAct.Lie or FaunaAct.Bask && whim<.05f) act=Idle(h);
        }

        // Grown males keep their distance from the band. In the rut they hold the
        // display ground, and they fall in behind it on the seasonal walk.
        static void Bachelor(HerdHome h,int seat,double now,double then,in Span s,ref double east,ref double north,out float heading,ref FaunaAct act)
        {
            double year=LifeClock.Year(h.key,then),time=(year-Math.Floor(year))*Year;
            bool summer=!h.Travels || time>=ToSummer && time<ToWinter;
            var g=summer?h.summer:h.winter;
            // Apart after the herd has arrived, and back before it leaves.
            float apart=1;
            if(h.Travels)
            {
                double since=time-(summer?ToSummer:ToWinter),until=summer?ToWinter-time:(time<ToSummer?ToSummer:Year+ToSummer)-time;
                if(since<0) since+=Year;
                apart=Smooth((float)(since-1750)/320)*Smooth((float)until/320);
            }
            float fan=(seat-h.seats+2)*9*apart;
            var away=g.bulls*apart;
            float across=g.bulls==default?seat*2.1f:Atan2(g.bulls.x,g.bulls.y)+PI/2;
            double x=east+away.x+fan*Sin(across),z=north+away.y+fan*Cos(across);
            float rut=0;
            if(h.summer.Has(HerdHome.Display))
            {
                rut=Smooth((float)(time-(Year/2-600))/820)*Smooth((float)(ToWinter-60-time)/700);
                ref readonly var d=ref h.summer.sites[HerdHome.Display];
                float ring=seat*2.0944f+1,r=Min(d.Room,13);
                x+=(d.East+r*Sin(ring)-x)*rut;
                z+=(d.North+r*Cos(ring)-z)*rut;
            }
            (east,north)=(x,z);
            heading=s.walks && rut<.9f?Atan2((float)(s.toEast-s.fromEast),(float)(s.toNorth-s.fromNorth)):6.2832f*LifeHash.Unit(h.key,231,(uint)seat,(uint)(long)(now/67));
            if(rut>.98f) act=LifeHash.Unit(h.key,232,(uint)seat,(uint)(long)(now/67))<.4f?FaunaAct.Display:FaunaAct.Graze;
            else if(rut>.02f) act=FaunaAct.Walk;
        }

        // Appointments of a herd: the one that is running, else the next to come.
        // A hunt that succeeds is the death that the roster already holds.
        const int Misses=5,Bouts=3;

        public static bool Event(uint herd,double now,out LifeEvent e)
        {
            e=default;
            var h=LifeAtlas.Home(herd);
            if(h==null) return false;
            if(h.species==FaunaKinds.Riftstalker)
            {
                // Her diary is what her prey has to fear.
                foreach(var prey in LifeAtlas.Herds(LifeAtlas.DemeOf(herd)))
                    if(prey.species!=FaunaKinds.Riftstalker && prey.species!=Ferndiver && Diary(prey,now,true,out var hunt) && (e.Kind==LifeEventKind.None || hunt.Start<e.Start)) e=hunt;
                return e.Kind!=LifeEventKind.None;
            }
            return Diary(h,now,false,out e);
        }

        static bool Diary(HerdHome h,double now,bool hunts,out LifeEvent best)
        {
            var found=new LifeEvent{Start=double.MaxValue};
            double year=LifeClock.Year(h.key,now);
            int first=(int)Math.Floor(year);
            uint hunter=LifeAtlas.Key(LifeAtlas.DemeOf(h.key),64);
            if(LifeAtlas.Home(hunter)==null) hunter=0;
            void Offer(LifeEventKind kind,double at,float length,int a,int b,bool success)
            {
                double start=LifeClock.At(h.key,at);
                if(start+length<=now || start>=found.Start) return;
                bool hunt=kind==LifeEventKind.Hunt;
                found=new LifeEvent{Kind=kind,Start=start,Length=length,HerdA=hunt?hunter:h.key,HerdB=h.key,SeatA=(byte)Max(0,a),SeatB=(byte)Max(0,b),Success=success};
            }
            for(int s=0;s<h.seats;s++)
            {
                var life=FaunaPopulation.Occupant(h.key,h.species,s,year);
                if(life.Lives && life.Cause==LifeCause.Hunter) Offer(LifeEventKind.Hunt,life.End-40/Year,40,0,s,true);
                if(hunts) continue;
                double birth=life.Lives && (year-life.Birth)*LifeClock.Duration<120?life.Birth:FaunaPopulation.Arrival(h.key,h.species,s,year);
                if(LifeClock.At(h.key,birth)>=found.Start) continue;
                FaunaPopulation.Mother(h.key,h.species,s,(int)Math.Floor(birth),out _,out int cow,out _);
                Offer(LifeEventKind.Birth,birth,120,cow,s,true);
            }
            for(int y=first;y<=first+1;y++)
            {
                if(hunter!=0) for(uint k=0;k<Misses;k++)
                {
                    double at=y+(k+LifeHash.Unit(h.key,241,(uint)y,k))/Misses;
                    int seat=(int)(LifeHash.Of(h.key,242,(uint)y,k)%(uint)h.seats);
                    // Only an animal that is there can escape.
                    if(FaunaPopulation.Occupant(h.key,h.species,seat,at).Lives) Offer(LifeEventKind.Hunt,at,40,0,seat,false);
                }
                if(hunts) continue;
                int bulls=FaunaPopulation.Of(h.species).Bulls;
                if(bulls>1 && h.summer.Has(HerdHome.Display)) for(uint k=0;k<Bouts;k++)
                {
                    double at=y+LifeClock.Opening(LifeSeason.Rut)+(.2+.25*k+.2*LifeHash.Unit(h.key,243,(uint)y,k))/6;
                    int a=(int)(LifeHash.Of(h.key,244,(uint)y,k)%(uint)bulls),b=(a+1+(int)(LifeHash.Of(h.key,245,(uint)y,k)%(uint)(bulls-1)))%bulls;
                    if(FaunaPopulation.Occupant(h.key,h.species,h.seats-bulls+a,at).Lives && FaunaPopulation.Occupant(h.key,h.species,h.seats-bulls+b,at).Lives)
                        Offer(LifeEventKind.Contest,at,45,h.seats-bulls+a,h.seats-bulls+b,LifeHash.Unit(h.key,246,(uint)y,k)<.5f);
                }
                if(h.Travels) foreach(var season in stackalloc[]{LifeSeason.Birth,LifeSeason.Thinning})
                    Offer(LifeEventKind.Crossing,y+LifeClock.Opening(season),(float)Lasts(h.length),0,0,true);
            }
            best=found;
            if(found.Kind==LifeEventKind.None) return false;
            Where(h,Math.Max(now,found.Start),out var plan);
            (best.East,best.North)=(plan.East,plan.North);
            return true;
        }
    }
}
