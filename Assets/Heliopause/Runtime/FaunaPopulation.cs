using System;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public enum FaunaAge { Juvenile, Adolescent, Adult, Elder }
    public enum FaunaRole { Leader, Sentinel, Forager, Dependent, Hunter }

    // A herd is a list of seats, and each seat a line of lives without end. Who
    // sits where on any date is arithmetic, so a herd that nobody has seen for a
    // thousand years costs as much as one seen a minute ago. Every life begins as
    // a newborn beside its mother. Only what players did is looked up.
    public static class FaunaPopulation
    {
        public const int Riftstalker=FaunaKinds.Riftstalker, MaxFamily=24;
        public const float YearSeconds=(float)LifeClock.YearSeconds;
        public static int BodyPlan(int species) => species switch {Reedhart or Tidecrown=>0,_=>1};

        // Span of a life, years between two lives in a seat, seats of the mothers,
        // seats that lose their young each year, seats of the males that come last,
        // and the years that the young of a passing seat stay.
        internal readonly struct Kin
        {
            public readonly float Life;
            public readonly int Tenure,Cows,Brief,Bulls,Litter;
            // Mothers of the cold calve every second year. A clutch has one mother.
            public readonly bool Rests,Clutch,Waves;
            public Kin(float life,int tenure,int cows,int brief,int bulls,int litter=1,bool rests=false,bool clutch=false,bool waves=true) =>
                (Life,Tenure,Cows,Brief,Bulls,Litter,Rests,Clutch,Waves)=(life,tenure,cows,brief,bulls,litter,rests,clutch,waves);
            public int Seats => Cows+Brief+Bulls;
            public bool Passing(int seat) => seat>=Cows && seat<Cows+Brief;
        }
        static readonly Kin[] Kinds=
        {
            new(15,13,9,2,3),new(28,25,3,2,1,clutch:true,waves:false),new(18,16,15,2,5),new(22,19,13,2,3,rests:true),
            new(12,10,2,2,0,litter:2,clutch:true,waves:false),new(14,12,9,2,3),new(3,2,4,2,2),new(11,10,1,1,1,clutch:true,waves:false),new(16,12,4,2,4),
            new(11,10,8,0,2,waves:false)
        };
        internal static ref readonly Kin Of(int species) => ref Kinds[species];
        public static int Seats(int species) => Kinds[species].Seats;

        // One life in one seat. Years are those of the herd. The year of birth
        // names the generation.
        internal struct Life
        {
            public int Year;
            public double Birth,End;
            public LifeCause Cause;
            public bool Lives;
            public ushort Generation => (ushort)Year;
        }

        // Four calves in five drop within ten minutes, late in the birth season,
        // when the herd has reached the nursery or nearly so.
        static double Birth(int world,uint herd,int seat,int year)
        {
            if(world==2) return LowmaneYear.Birth(herd,year);
            float u=LifeHash.UnitOn(world,herd,101,(uint)seat,(uint)year);
            double after=u<.8f?630+u*750:260+(u-.8f)*1850;
            return year+LifeClock.Opening(LifeSeason.Birth)+after/LifeClock.YearSeconds;
        }

        // The place of a core seat in the even spread of ages through the herd.
        static int Order(int world,uint herd,in Kin kin,int seat)
        {
            int core=kin.Seats-kin.Brief,i=seat<kin.Cows?seat:seat-kin.Brief;
            // Step through the seats by a number prime to their count.
            int step=core switch {2=>1,4=>3,12=>5,16=>7,20=>7,_=>1};
            return (i*step+(int)(LifeHash.Seeded(OceanWorld.Seed(world),kin.Cows==1?herd&~1u:herd,102)%(uint)core))%core;
        }

        static int Opening(int world,uint herd,in Kin kin,int seat,double year,out int tenure)
        {
            int offset;
            if(kin.Passing(seat))
            {
                // Cubs stay two years, one litter behind the other.
                tenure=kin.Litter;
                offset=(seat+(int)(LifeHash.Seeded(OceanWorld.Seed(world),herd,103)&1))%tenure;
            }
            else
            {
                tenure=kin.Tenure;
                int core=kin.Seats-kin.Brief;
                offset=(Order(world,herd,in kin,seat)*tenure/core+(int)(LifeHash.Seeded(OceanWorld.Seed(world),kin.Cows==1?herd&~1u:herd,104)%(uint)tenure)+(kin.Cows==1?(int)(herd&1)*tenure/2:0))%tenure;
            }
            int born=(int)Math.Floor((year-offset)/tenure)*tenure+offset;
            if(year<Birth(world,herd,seat,born)) born-=tenure;
            return born;
        }

        // The life that the seed gives this seat in that year.
        static Life Scheduled(int world,uint herd,int species,int seat,double year)
        {
            ref readonly var kin=ref Kinds[species];
            int born=Opening(world,herd,in kin,seat,year,out int tenure);
            return Lived(world,herd,species,seat,born,born,tenure,year);
        }

        // A life begun in one year of a tenure that opened in another.
        static Life Lived(int world,uint herd,int species,int seat,int born,int opened,int tenure,double year)
        {
            ref readonly var kin=ref Kinds[species];
            float Roll(uint use) => LifeHash.UnitOn(world,herd,use,(uint)seat,(uint)born);
            var life=new Life{Year=born,Birth=Birth(world,herd,seat,born)};
            float fate=Roll(111);
            if(species==Lowmane)
            {
                life.End=opened+tenure+LifeClock.Opening(LifeSeason.Birth)-.01;
                life.Cause=LifeCause.Age;
            }
            else if(kin.Passing(seat))
            {
                // The one chick of a pair stays until the next one hatches.
                bool pair=kin.Cows==1,grown=pair || tenure>1 || Roll(112)>.86f;
                life.End=pair?Birth(world,herd,seat,opened+tenure)-1e-4:grown?opened+tenure-.05:life.Birth+.86*Math.Pow(Roll(113),.7);
                life.Cause=grown?LifeCause.None:fate<.62f?LifeCause.Hunter:life.End-life.Birth<.08?LifeCause.Young:LifeCause.Hardship;
            }
            else
            {
                // The old go in the hard season before their seat turns.
                life.End=opened+tenure-1+LifeClock.Opening(LifeSeason.Hard)+.14*Roll(114);
                life.Cause=fate<.45f?LifeCause.Hunter:fate<.7f?LifeCause.Hardship:LifeCause.Age;
                float luck=Roll(115);
                if(kin.Waves && luck>.94f && tenure>5)
                {
                    int early=(int)(1+(luck-.94f)*(tenure-4)*7);
                    double at=Roll(116);
                    life.Cause=fate<.6f?LifeCause.Hunter:species==Ledgehorn && fate<.75f?LifeCause.Fall:LifeCause.Hardship;
                    double end=opened+tenure-1-early+(life.Cause==LifeCause.Hardship?LifeClock.Opening(LifeSeason.Hard)+.15*at:.30+.55*at);
                    if(end>born+2.5) life.End=end;
                }
                // Good and lean years: some seats stay empty through a tenure.
                if(kin.Waves && (Order(world,herd,in kin,seat)+.5f)/(kin.Seats-kin.Brief)>Plenty(world,herd,opened)) life.End=life.Birth;
            }
            life.Lives=year>=life.Birth && year<life.End;
            return life;
        }

        // Share of the seats that the country feeds, in slow waves of eight to ten years.
        internal static float Plenty(uint herd,double year) =>
            Plenty(OceanWorld.World,herd,year);
        static float Plenty(int world,uint herd,double year)
        {
            uint place=herd&~127u;
            return .96f+.04f*(float)Math.Sin(2*Math.PI*(year/(7.5+3*LifeHash.UnitOn(world,place,121))+LifeHash.UnitOn(world,place,122)));
        }

        // The same, after what players have done.
        internal static Life Occupant(uint herd,int species,int seat,double year) =>
            Occupant(OceanWorld.World,herd,species,seat,year);
        internal static Life Occupant(int world,uint herd,int species,int seat,double year)
        {
            var life=Scheduled(world,herd,species,seat,year);
            var past=LifeLedger.Of(world,OceanWorld.Seed(world),herd);
            if(past==null) return life;
            foreach(var r in past)
            {
                if(r.seat!=seat || life.Year<r.born || life.Year>r.born && life.Year>=r.next) continue;
                double end=LifeClock.Year(world,herd,r.time);
                if(year<end)
                {
                    if(life.Year!=r.born) life=new Life{Year=r.born,Birth=Birth(world,herd,seat,r.born)};
                    life.End=end;
                    life.Cause=r.cause;
                    life.Lives=year>=life.Birth;
                    continue;
                }
                if(year<Birth(world,herd,seat,r.next)) { life=new Life{Year=r.born,Birth=Birth(world,herd,seat,r.born),End=end,Cause=r.cause}; continue; }
                int opened=Opening(world,herd,in Kinds[species],seat,r.next+.9,out int tenure);
                life=Lived(world,herd,species,seat,r.next,opened,tenure,year);
                // A substitute always gets its seat for as long as is left of it.
                if(life.End<=life.Birth) { life.End=opened+tenure-1+LifeClock.Opening(LifeSeason.Hard); life.Lives=year<life.End; }
            }
            return life;
        }
        // The birth that comes next in this seat, in years.
        internal static double Arrival(uint herd,int species,int seat,double year)
        {
            int world=OceanWorld.World;
            int born=Opening(world,herd,in Kinds[species],seat,year,out int tenure);
            double next=Birth(world,herd,seat,born+tenure);
            var past=LifeLedger.Of(world,OceanWorld.Seed(world),herd);
            if(past!=null) foreach(var r in past)
                if(r.seat==seat && Birth(world,herd,seat,r.next) is var substitute && substitute>year) next=Math.Min(next,substitute);
            return next;
        }

        // A record that the calendar has overtaken changes nothing any more.
        internal static bool Overtaken(uint herd,int species,int seat,int next,double now) =>
            Scheduled(OceanWorld.World,herd,species,seat,LifeClock.Year(herd,now)).Year>next;

        // Who of the herd lives now. Returns the number.
        internal static int Living(uint herd,int species,double now,Span<Life> into) =>
            Living(OceanWorld.World,herd,species,now,into);
        static int Living(int world,uint herd,int species,double now,Span<Life> into)
        {
            double year=LifeClock.Year(world,herd,now);
            int n=0,seats=Seats(species);
            for(int s=0;s<seats;s++) if((into[s]=Occupant(world,herd,species,s,year)).Lives) n++;
            return n;
        }

        static bool Fertile(int world,uint herd,int species,int seat,int year,bool tired,out int born)
        {
            ref readonly var kin=ref Kinds[species];
            var life=Occupant(world,herd,species,seat,year+LifeClock.Opening(LifeSeason.Birth));
            float age=(year-(born=life.Year))/kin.Life;
            return life.Lives && age is >=.2f and <=.8f && (tired || !kin.Rests || (Order(world,herd,in kin,seat)+year&1)==0);
        }

        // The mother of the calf born into this seat that year: from its own herd, if
        // need be one that should have rested, else from the herd next to it. Two calves share a mother only where a
        // species lays a clutch. False only if both herds were emptied.
        internal static bool Mother(uint herd,int species,int seat,int year,out uint family,out int cow,out int born) =>
            Mother(OceanWorld.World,herd,species,seat,year,out family,out cow,out born);
        static bool Mother(int world,uint herd,int species,int seat,int year,out uint family,out int cow,out int born)
        {
            ref readonly var kin=ref Kinds[species];
            int place=0;
            for(int s=0;s<seat;s++) if(Occupant(world,herd,species,s,Birth(world,herd,s,year)+1e-6) is {Lives:true} l && l.Year==year) place++;
            Span<int> mothers=stackalloc int[MaxFamily];
            for(int ask=kin.Rests?0:1;ask<3;ask++)
            {
                family=ask<2?herd:Sister(herd);
                int n=0;
                for(int s=0;s<kin.Cows;s++) if(Fertile(world,family,species,s,year,ask>0,out _)) mothers[n++]=s;
                if(n==0 || place>=n && !kin.Clutch) { if(ask==1) place-=n; continue; }
                cow=mothers[(place+(int)(LifeHash.Seeded(OceanWorld.Seed(world),herd,131,(uint)year)%(uint)n))%n];
                Fertile(world,family,species,cow,year,true,out born);
                return true;
            }
            (family,cow,born)=(herd,0,0);
            return false;
        }
        static uint Sister(uint herd) => herd^1;

        internal static uint Identity(uint herd,int seat,ushort generation) =>
            Identity(OceanWorld.World,herd,seat,generation);
        internal static uint Identity(int world,uint herd,int seat,ushort generation)
        {
            uint id=LifeHash.Seeded(OceanWorld.Seed(world),herd,1,(uint)seat,generation);
            return id==0?1:id;
        }

        internal static FaunaRole Role(in FaunaContact p)
        {
            if(p.Predator) return FaunaRole.Hunter;
            if(p.Age is FaunaAge.Juvenile or FaunaAge.Adolescent) return FaunaRole.Dependent;
            return p.Sentinel?FaunaRole.Sentinel:p.Rank==0?FaunaRole.Leader:FaunaRole.Forager;
        }

        // Herd, Species and Seat name the place. Everything else follows. False
        // while nobody lives there.
        public static bool Profile(ref FaunaContact p,double now) =>
            Profile(OceanWorld.World,ref p,now);
        internal static bool Profile(int world,ref FaunaContact p,double now)
        {
            if((uint)p.Species>=Count || p.Seat>=Seats(p.Species) || !(now is >=0 and <=1e10)) return false;
            Span<Life> lives=stackalloc Life[MaxFamily];
            int size=Living(world,p.Herd,p.Species,now,lives);
            return lives[p.Seat].Lives && Profile(world,ref p,now,lives,size);
        }

        internal static bool Profile(ref FaunaContact p,double now,ReadOnlySpan<Life> lives,int size) =>
            Profile(OceanWorld.World,ref p,now,lives,size);
        internal static bool Profile(int world,ref FaunaContact p,double now,ReadOnlySpan<Life> lives,int size)
        {
            ref readonly var kin=ref Kinds[p.Species];
            var life=lives[p.Seat];
            p.Generation=life.Generation;
            p.Id=Identity(world,p.Herd,p.Seat,p.Generation);
            uint own=p.Id;
            p.Male=p.Seat>=kin.Seats-kin.Bulls || kin.Passing(p.Seat) && LifeHash.UnitOn(world,own,141)<.5f;
            p.Born=LifeClock.At(world,p.Herd,life.Birth);
            // Never younger than the seat asks, or the animal would outlive itself.
            p.LifespanYears=Max(kin.Life*(.94f+.12f*LifeHash.UnitOn(world,own,142)),(float)(life.End-life.Birth)*1.02f);
            bool known=Mother(world,p.Herd,p.Species,p.Seat,life.Year,out uint family,out int cow,out int cowBorn);
            p.Mother=known?Identity(world,family,cow,(ushort)cowBorn):0;
            // A line runs through the seats of the mothers.
            uint line=LifeHash.Seeded(OceanWorld.Seed(world),family,143,(uint)cow);
            float Trait(uint use) => .45f*LifeHash.UnitOn(world,line,use)+.55f*LifeHash.UnitOn(world,own,use);
            p.FullScale=p.Predator?1.02f+.15f*Trait(144):.85f+.24f*Trait(144)+(p.Male && kin.Bulls>1?.07f:0);
            p.FullScale*=FaunaModels.Build(p.Species)?.Size??1;
            p.Boldness=Trait(145);
            p.Rank=Rank(p.Species,p.Seat,LifeClock.Year(world,p.Herd,now),lives);
            p.FamilySize=size;
            p.Sentinel=!p.Predator && p.Rank==1 && (now-p.Born)/LifeClock.YearSpan(world)>.2*p.LifespanYears;
            Grow(world,ref p,now);
            return true;
        }

        // Order by age among the living. The oldest grown female leads.
        internal static int Rank(int species,int seat,double year,ReadOnlySpan<Life> lives)
        {
            ref readonly var kin=ref Kinds[species];
            int lead=-1,older=0;
            for(int s=0;s<kin.Cows;s++)
                if(lives[s].Lives && year-lives[s].Birth>.18*kin.Life && (lead<0 || lives[s].Birth<lives[lead].Birth)) lead=s;
            if(seat==lead) return 0;
            for(int s=0;s<kin.Seats;s++)
                if(s!=seat && s!=lead && lives[s].Lives && (lives[s].Birth<lives[seat].Birth || lives[s].Birth==lives[seat].Birth && s<seat)) older++;
            return older+(lead>=0?1:0);
        }

        internal static bool Grow(ref FaunaContact p,double now) =>
            Grow(OceanWorld.World,ref p,now);
        static bool Grow(int world,ref FaunaContact p,double now)
        {
            p.AgeYears=(float)Math.Max(0,(now-p.Born)/LifeClock.YearSpan(world));
            float fraction=p.AgeYears/p.LifespanYears;
            float maturity=Clamp01(fraction/.18f);
            p.Age=fraction>=.76f?FaunaAge.Elder:maturity>=1?FaunaAge.Adult:
                maturity>=.40f?FaunaAge.Adolescent:FaunaAge.Juvenile;
            p.Maturity=maturity;
            float growth=1-(1-maturity)*(1-maturity);
            float decline=SmoothStep(0,1,InverseLerp(.76f,1,fraction));
            p.Scale=p.FullScale*(.50f+.5f*growth-.046f*decline);
            p.Vitality=.56f+.44f*growth-.46f*decline;
            p.PaceFactor=.84f+.15f*growth+.05f*p.Boldness-.15f*decline;
            p.Role=Role(in p);
            return fraction<1;
        }
    }
}
