using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The Duskflakes of one town and where each of them is. Seed and clock decide,
    // so two visitors see the same one at the same flower and only visits need the local wind.
    //
    // What a flower gives, for 0.2 g of moth in the 1.44 m/s² of Ochre:
    // A Panewort grows 5 g between two flowers. 40 mg of sugar in 0.2 ml of nectar
    // is 0.8 % of that, and the water 2 % of one night's frost. Cellarers lick
    // half of it or it dries.
    // Moths in flight burn 50 ml of oxygen a gram and hour on Earth (Bartholomew
    // and Casey, 1978), 200 J an hour at this weight. Lift costs weight to the
    // power 1.5, a twentieth here, but drag on the wings and the warm muscle stay,
    // so a quarter is taken. At rest it is 0.5 ml, 2 J an hour, day and night.
    // An evening's flying and 50 hours of life are then 190 J, 12 mg of sugar. The
    // 48 mg of water that come with it are twice what a flake breathes out.
    internal sealed class DuskflakeSwarm
    {
        internal const int Most=300;
        internal const float Sugar=40,Share=.5f,Ration=16;   // mg: a flower, their part, a flake and day
        internal const float SugarHeat=15.7f;                // J a mg, 5 % is lost on the way
        internal const float FlightHeat=50,RestHeat=2;       // J an hour
        // Reserve another 4 mg for light. At most two minutes of each visit
        // can go to circling and returning, leaving at least 30 s to drink.
        internal const float Diversion=120;
        const float Climb=300,Round=2400,Pace=1.1f,Top=4.6f;

        internal enum Place : byte { Below,Column,Flying,Flower }

        internal struct Flower
        {
            internal uint Site;
            internal double East,North;
            internal Vector3 Heart; // From the middle of the town at its height, in metres
            internal Quaternion Turn;
            internal bool Gone;
        }

        internal struct Flake
        {
            internal Place Place;
            internal Vector3 At,Way;
            internal float Alpha,Still;
        }

        // What one flake does for a while. Worked out when the last one is over.
        struct Bout
        {
            internal double begin,end;
            internal Place place;
            internal Vector3 from,to,leave,land;
            internal bool outward,home;
            internal int flower;
            internal Vector3 offset;
            internal double sampled;
        }

        internal readonly LifeTown Town;
        internal readonly List<Flower> Flowers=new();
        internal int EveningNumber { get; private set; } = int.MinValue;
        internal readonly HashSet<uint> Visited=new();
        internal double Dusk { get; private set; } = double.PositiveInfinity;
        internal double Home { get; private set; } = double.NegativeInfinity;
        internal bool Ready => cursor==LifeTown.Roots;
        internal int Count { get; private set; }
        readonly Bout[] bouts=new Bout[Most];
        double asked=double.NegativeInfinity;
        int cursor,looked;

        readonly FloraTread tread;
        bool rain;

        internal DuskflakeSwarm(LifeTown town,FloraTread tread=null) => (Town,this.tread)=(town,tread);

        bool Cracked(double x,double z,uint site) => tread!=null && PanewortPlant.Cracked(tread,x,z,site);

        internal static int Fed(int flowers) => FloorToInt(flowers*(Sugar*Share/Ration)+.001f);

        // A few places of the bed at a time, a flower costs five looks at the ground.
        internal bool Scan(int flowers)
        {
            while(!Ready && flowers>0)
            {
                if(!Town.Root(cursor++,out double dx,out double dz,out uint site) || !PanewortPlant.Blooms(site,EveningNumber,rain)) continue;
                flowers--;
                double x=Town.East+dx,z=ImpactField.Wrap(Ochre,Town.North+dz);
                if(Cracked(x,z,site) || !Town.Grows(x,z) || !TryLand(Ochre,x,z,out float deck,out var normal)) continue;
                var turn=PanewortPlant.Turn(site,normal);
                var foot=new Vector3((float)dx,deck+LandingGear.Feet[0].y-Town.Height,(float)dz);
                Flowers.Add(new Flower {Site=site,East=x,North=z,Turn=turn,Heart=foot+turn*
                    (PanewortPlant.StalkOffset(PanewortPlant.Form(site))+PanewortPlant.Heart)});
            }
            if(Ready) Count=Min(Most,Min(LifeTown.Brood(Town.Scraps),Fed(Flowers.Count)));
            return Ready;
        }

        // Whether anybody may be out. The evening is asked for once and refined at
        // its own beginning, so whoever comes late gets the same second.
        internal bool Evening(double now,double weather=0)
        {
            if(now>=Dusk && now<Home) return true;
            if(Math.Abs(now-asked)<20) return false;
            asked=now;
            WorldClimate.Day Read(double t) => WorldClimate.DayAt(Ochre,Town.East/RadiusOf(Ochre),Town.North/RadiusOf(Ochre),Town.Height,t);
            static double Near(double seconds,double length) => seconds>length/2?seconds-length:seconds;
            var day=Read(now);
            if(day.Sunlit) return false;
            int evening=Town.PaneDay(day);
            if(evening!=EveningNumber)
            {
                EveningNumber=evening;
                rain=weather>0 && Town.PaneRain(evening,day,weather);
                cursor=looked=Count=0;
                Flowers.Clear();
                Visited.Clear();
            }
            double dusk=now-day.Length+day.Sunset,dawn=now-day.Length+day.Sunrise;
            for(int i=0;i<3;i++)
            {
                var d=Read(dusk);
                dusk+=Near(d.Sunset,d.Length);
                d=Read(dawn);
                dawn+=Near(d.Sunrise,d.Length);
            }
            // Below 12 C they are too slow to fly. The flowers begin to shut at 30.7 hours.
            (Dusk,Home)=(dusk,Math.Min(dusk+Read(dusk).Until(12,false),dawn+30.5*3600));
            Array.Clear(bouts,0,bouts.Length);
            return now>=Dusk && now<Home;
        }

        // Somebody digs or builds. One flower a frame is enough.
        internal void Look(Func<double,double,bool> gone)
        {
            if(!Ready || Flowers.Count==0) return;
            looked=(looked+1)%Flowers.Count;
            var flower=Flowers[looked];
            flower.Gone=gone(flower.East,flower.North) || Cracked(flower.East,flower.North,flower.Site);
            Flowers[looked]=flower;
        }

        uint Key(int k) => unchecked(Town.Seed*747796405u+(uint)k*2891336453u);

        // They stay in when the wind at the chimney passes 4 m/s, the weakest first.
        internal float Calm(int k,float wind) => Clamp01((3.3f+.7f*Hash(Key(k)+3)-wind)/.25f);

        // First all of them stand over the chimney. Between 10 and 40 minutes after
        // sunset each leaves for the flowers, drinks at three or four, goes down to
        // lay eggs, and comes up again. Nobody sets out who would not be back in time.
        Bout Plan(int k,double now)
        {
            uint key=Key(k);
            double emerge=Dusk+60*Hash(key),first=Dusk+300+1800*Hash(key+1);
            double length=Round*(.9+.2*Hash(key+2));
            if(now<emerge) return new Bout {begin=double.NegativeInfinity,end=emerge};
            int round=Math.Max(0,(int)Math.Floor((now-first)/length));
            double start=first+round*length,t=start+Climb;
            if(round==0) start=emerge;
            if(Flowers.Count==0 || t-Climb+length>Home) return new Bout {begin=start,end=double.PositiveInfinity};
            if(now<t) return new Bout {begin=start,end=t,place=Place.Column};
            uint trip=unchecked(key+0x9e3779b9u*(uint)(round+1));
            int visits=Hash(trip)<.5f?3:4,at=-1;
            var from=Vector3.up*Top;
            var leave=Vector3.up;
            for(int v=0;v<=visits;v++)
            {
                bool home=v==visits;
                var to=Vector3.up*.39f;
                var land=Vector3.down;
                if(!home)
                {
                    at=Next(at,trip+16*(uint)v+1);
                    var flower=Flowers[at];
                    var petal=Quaternion.AngleAxis(360f/7*(FloorToInt(7*Hash(trip+16*(uint)v+5))+.5f*Hash(trip+16*(uint)v+7)-.25f),Vector3.up)*Vector3.right;
                    to=flower.Heart+flower.Turn*(petal*(.015f+.008f*Hash(trip+16*(uint)v+8))+Vector3.up*.011f);
                    land=flower.Turn*(-petal-.25f*Vector3.up).normalized;
                }
                double end=t+1.5+Vector3.Distance(from,to)/Pace;
                if(now<end) return new Bout {begin=t,end=end,place=Place.Flying,from=from,to=to,leave=leave,land=land,outward=v==0,home=home};
                if(home) return new Bout {begin=end,end=first+(round+1)*length};
                t=end+150+200*Hash(trip+16*(uint)v+6);
                if(now<t) return new Bout {begin=end,end=t,place=Place.Flower,from=to,to=to,leave=land,land=land,flower=at};
                (from,leave)=(to,land);
            }
            return default;
        }

        // The nearest of three, so pollen mostly goes to a neighbour and now and
        // then across the bed.
        int Next(int last,uint seed)
        {
            int best=-1;
            float near=float.PositiveInfinity;
            for(uint i=0;i<3;i++)
            {
                int j=Math.Min(Flowers.Count-1,(int)(Hash(seed+i)*Flowers.Count));
                if(j==last && Flowers.Count>1) j=(j+1)%Flowers.Count;
                float d=last<0?0:(Flowers[j].Heart-Flowers[last].Heart).sqrMagnitude;
                if(d<near) (best,near)=(j,d);
            }
            return best;
        }

        // Called only for a settled flake after both the wind and ground checks.
        internal void Visit(int k) => Visited.Add(Flowers[bouts[k].flower].Site);

        // Mouth is the chimney seen from the middle of the town, wind is east and north.
        internal Flake At(int k,double now,Vector3 mouth,Vector2 wind,ReadOnlySpan<CellarerCrowd.Beam> lamps=default)
        {
            ref var bout=ref bouts[k];
            if(now<bout.begin || now>=bout.end) bout=Plan(k,now);
            var flake=new Flake {Place=bout.place,Alpha=1,Way=Vector3.forward};
            float t=(float)(now-bout.begin),left=(float)(bout.end-now);
            switch(bout.place)
            {
                case Place.Below: flake.Alpha=0; break;
                case Place.Column:
                    flake.Alpha=Clamp01(t)*Clamp01(left);
                    break;
                case Place.Flower:
                    (flake.At,flake.Way,flake.Still)=(bout.to,bout.land,1);
                    if(Flowers[bout.flower].Gone) flake.Alpha=0;
                    else if(t<Diversion && (!lamps.IsEmpty || bout.offset!=Vector3.zero))
                        Follow(k,now,t,lamps,ref bout,ref flake);
                    bout.sampled=now;
                    break;
                case Place.Flying:
                    float whole=(float)(bout.end-bout.begin),phase=Tau*Hash(Key(k)+4);
                    // The column leans as LifeDuskflake.shader has it.
                    var from=bout.outward?mouth+new Vector3(.26f*wind.x,Top,.26f*wind.y):bout.from;
                    var to=bout.home?mouth:bout.to;
                    float arc=.35f+.05f*Vector3.Distance(from,to);
                    Vector3 Path(float s)
                    {
                        float u=Clamp01(s/whole),e=u*u*(3-2*u),sway=.22f*Sin(PI*u);
                        var p=Vector3.LerpUnclamped(from,to,e);
                        p.y+=arc*4*e*(1-e);
                        return p+sway*new Vector3(Sin(1.9f*s+phase),.5f*Sin(2.7f*s+2*phase),Cos(1.6f*s+3*phase));
                    }
                    flake.At=Path(t);
                    var way=(Path(t+.05f)-Path(t-.05f)).normalized;
                    if(way==Vector3.zero) way=bout.land;
                    float settle=Clamp01(1-left/.5f),lift=bout.outward?0:Clamp01(1-t/.5f);
                    if(!bout.home) (way,flake.Still)=(Vector3.Slerp(way,bout.land,settle),settle);
                    if(lift>0) (way,flake.Still)=(Vector3.Slerp(way,bout.leave,lift),lift);
                    flake.Way=way;
                    if(bout.outward) flake.Alpha=Clamp01(t);
                    if(bout.home) flake.Alpha=Clamp01(left/.4f);
                    break;
            }
            return flake;
        }

        // Only the approach and return need a previous sample. The destination
        // follows the shared clock and nearest light, independent of peer order.
        void Follow(int k,double now,float t,ReadOnlySpan<CellarerCrowd.Beam> lamps,ref Bout bout,ref Flake flake)
        {
            const float reach=16,speed=1.8f;
            var flower=new Vector2(bout.to.x,bout.to.z);
            var target=Vector3.zero;
            float best=reach*reach;
            uint key=Key(k);
            if(t>1+Hash(key+9) && t<Diversion-10)
            {
                foreach(ref readonly var lamp in lamps)
                {
                    if(!lamp.Lights(Town,flower)) continue;
                    var origin=lamp.From(Town);
                    var centre=origin+lamp.way*1.6f;
                    var offset=new Vector3(centre.x,lamp.Height-Town.Height-.45f,centre.y)-bout.to;
                    float d=offset.sqrMagnitude;
                    if(d>best || (d==best && (offset.x,offset.y,offset.z).CompareTo((target.x,target.y,target.z))>=0)) continue;
                    (best,target)=(d,offset);
                }
            }
            if(target!=Vector3.zero)
            {
                float phase=Tau*Hash(key+10)+(float)(now%64)*Tau/64*(18+Floor(10*Hash(key+11)));
                float radius=.18f+.31f*Hash(key+12);
                target+=radius*new Vector3(Cos(phase),.52f*Sin(2*phase),Sin(phase));
            }
            var before=bout.offset;
            float dt=(float)(now-bout.sampled);
            if(dt<0 || dt>10) before=Vector3.zero;
            bout.offset=Vector3.MoveTowards(before,target,speed*Clamp(dt,0,10));
            if(bout.offset==Vector3.zero) return;
            flake.Place=Place.Flying;
            flake.At+=bout.offset;
            flake.Still=Clamp01(1-bout.offset.magnitude/.25f);
            var way=(bout.offset-before).normalized;
            if(way!=Vector3.zero) flake.Way=way;
        }

        const float Tau=2*PI;
    }
}
