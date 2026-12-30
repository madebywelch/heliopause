using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Who of a town is in the open, and what it does there. The seed and the
    // clock say so, and everyone who comes sees the same animals at the same work.
    // An obstruction, alarm or lamp can take them out of that timetable. When it is over
    // they walk back into it. Metres east and north of the heart.
    internal sealed class CellarerCrowd
    {
        internal const int Most=12;
        internal const float Fear=25,Reach=15;       // From a mouth: a walker, and their own trips
        internal const float Still=180;              // Seconds of quiet before the first lid rises
        internal const float Longest=1200;           // A trip, before 400 g of body have cooled
        const float Walk=.35f,Run=3,Dive=.42f,Rise=4.2f,Clear=.19f,Edge=.11f,Tau=2*PI;
        const float Early=180;                       // Everybody is in this long before the ground says so
        const float Every=6,Baffled=60,Forget=20;    // Between two lids, frozen in a lamp, dark before it counts anew
        const int Stops=10;

        internal enum Mode : byte { Timetable,Running,Under,Rising,Frozen,Returning,Stranded,Dead }

        // A cone on the ground. Everybody works it out from the same player.
        internal readonly struct Beam
        {
            readonly double east,north;
            internal readonly Vector2 way;
            internal readonly float Height;
            readonly float range,narrow;
            internal Beam(double east,double north,Vector2 way,float range,float narrow,float height=0) =>
                (this.east,this.north,this.way,this.range,this.narrow,Height)=(east,north,way.normalized,range,narrow,height);
            internal Vector2 From(LifeTown town) => Offset(town,east,north);
            internal bool Lights(LifeTown town,Vector2 at)
            {
                var to=at-From(town);
                float far=to.magnitude;
                return far<range && Vector2.Dot(to,way)>=narrow*far;
            }
        }

        internal struct Seat
        {
            public bool Guard,Out,Evening;
            public int Trip,Mouth;
            public double Start,End;
            public Vector2[] Stop;
            // What can be seen of it.
            public Mode Mode;
            public Vector2 At;
            public float Heading,Speed,Phase,Age,Pitch,Depth;
            public FaunaAct Act;
            public bool Under,Carries;
            internal double since,lit,froze,search,burn,sample;
            internal Vector2 shade;
            internal int refuge;
            internal float delay,pace;
            internal bool known,knocks;
        }

        internal LifeTown Town; // The survey may forget a town and find the same one again
        internal readonly Seat[] Seats=new Seat[Most];
        internal readonly Vector2[] Mouths;
        int blocked,feet;
        internal Func<LifeTown,Vector2,bool> Shaded;
        readonly float[] lids;
        readonly double[] opens;
        readonly uint key;
        readonly int guards;
        internal double Seen;                        // When somebody was last near enough to care
        double last=double.NegativeInfinity,calm=double.NegativeInfinity,since,checkedAt=double.NegativeInfinity;
        bool alarmed,warm,soon,started;
        CellarerAudio.Signal cause;
        Vector2 danger;

        // The town has something to say, once.
        internal CellarerAudio.Signal? Call;
        internal int Caller { get; private set; }
        internal bool Alarmed => alarmed;
        internal bool Open(int mouth) => !alarmed && warm && (blocked & (1<<mouth))==0 && lids[mouth]==0;
        internal float Lid(int mouth) => lids[mouth];

        internal bool Displaced => Mouths.Length==1;

        internal CellarerCrowd(LifeTown town,bool displaced=false)
        {
            Town=town;
            key=town.Seed;
            Mouths=new Vector2[displaced?1:town.Mouths.Length];
            for(int i=0;i<Mouths.Length;i++) Mouths[i]=Offset(town,town.Mouths[i].East,town.Mouths[i].North);
            lids=new float[Mouths.Length];
            opens=new double[Mouths.Length];
            Array.Fill(opens,double.NegativeInfinity);
            guards=(Mouths.Length+1)/2;
            for(int i=0;i<Most;i++)
                Seats[i]=new Seat {Guard=i<guards,Trip=int.MinValue,Stop=new Vector2[Stops+2],Under=true,
                    lit=double.NegativeInfinity,froze=double.NegativeInfinity};
        }

        internal static Vector2 Offset(LifeTown town,double east,double north) =>
            new((float)(east-town.East),(float)ImpactField.Wrap(OceanWorld.Ochre,north-town.North));
        static Vector2 Bearing(float angle) => new(Sin(angle),Cos(angle));
        static float Angle(Vector2 way) => Atan2(way.x,way.y);
        float Roll(uint a,uint b=0) => ColonyField.Roll(key,a,b);

        bool Blocked(int i) => ((blocked|feet)&(1<<i))!=0;

        internal int Nearest(Vector2 at,bool usable=false)
        {
            int best=-1;
            for(int i=0;i<Mouths.Length;i++)
                if((!usable || !Blocked(i)) && (best<0 || (Mouths[i]-at).sqrMagnitude<(Mouths[best]-at).sqrMagnitude)) best=i;
            return best;
        }

        // --- What frightens them ---

        // Steps come to them through the sand, so it does not matter which way a
        // guard looks. One who stands still makes none. Moved is when he last did.
        internal void Walker(double east,double north,double moved)
        {
            var at=Offset(Town,east,north);
            int near=Nearest(at);
            float distance=(Mouths[near]-at).sqrMagnitude;
            if(distance<.45f*.45f) feet|=1<<near;
            if(moved<=last || distance>Fear*Fear) return;
            Scare(moved,at,CellarerAudio.Signal.Foot);
        }

        internal void Ship(double east,double north,float height,double now)
        {
            var at=Offset(Town,east,north);
            if(height-Town.Height<80 && at.sqrMagnitude<90*90) Scare(now,at,CellarerAudio.Signal.Ship);
        }

        void Scare(double when,Vector2 at,CellarerAudio.Signal kind)
        {
            last=when;
            if(!alarmed) (danger,cause)=(at,kind);
        }

        // --- The timetable ---

        void Plan(int i,double now)
        {
            ref var s=ref Seats[i];
            uint id=(uint)i;
            // Guards relieve each other. The others rest below between two trips.
            double cycle=s.Guard?1100:1380;
            double phase=s.Guard?Roll(1,id):(i-guards+.6*Roll(1,id))/(Most-guards);
            int n=(int)Math.Floor(now/cycle+phase);
            if(n==s.Trip) return;
            s.Trip=n;
            uint turn=unchecked((uint)n);
            s.Start=(n-phase)*cycle;
            s.End=s.Start+(s.Guard?cycle-6:900+(Longest-900)*Roll(100+id,turn));
            s.Out=Town.Awake(s.Start) && Town.Awake(s.End+Early);
            s.Evening=!Town.Warming(s.Start);
            s.Mouth=s.Guard?2*i:Min(Mouths.Length-1,(int)(Mouths.Length*Roll(200+id,turn)));
            if(!s.Out) return;
            var door=Mouths[s.Mouth];
            var stop=s.Stop;
            if(s.Guard) { stop[0]=door+door.normalized*Clear; return; }
            uint draw=0;
            float Next() => Roll(300+id,unchecked(turn*131+draw++));
            // Out to the bed, which begins a few metres inside the ring.
            Vector2 Far()
            {
                float home=Angle(-door);
                for(int k=0;k<12;k++)
                {
                    var at=door+Bearing(home+2.6f*(Next()-.5f))*Lerp(3,Reach-1,Next());
                    if(Fits(at)) return at;
                }
                return door-door.normalized*8;
            }
            for(int j=1;j<=Stops;j++)
            {
                if(s.Evening)
                {
                    // To a plant and back to the mouth with what it has shed.
                    stop[j]=(j&1)==1?Far():door+(stop[j-1]-door).normalized*.27f;
                    continue;
                }
                // In the morning from plant to plant.
                stop[j]=j==1?Far():stop[j-1];
                for(int k=0;k<6 && j>1;k++)
                {
                    var at=stop[j-1]+Bearing(Tau*Next())*(1.2f+3.8f*Next());
                    if((at-door).sqrMagnitude>Reach*Reach || !Fits(at)) continue;
                    stop[j]=at;
                    break;
                }
            }
            stop[0]=door+(stop[1]-door).normalized*Clear;
            stop[Stops+1]=door+(stop[Stops]-door).normalized*Edge;
        }

        bool Fits(Vector2 at) => at.sqrMagnitude>1.6f*1.6f && (Mouths[Nearest(at)]-at).sqrMagnitude>.6f*.6f &&
            Town.Grows(Town.East+at.x,Town.North+at.y);

        // Nose up out of the mouth. It looks about from there before it climbs out.
        static void Climb(ref Seat s,float t,Vector2 door,Vector2 way)
        {
            float u=t<3.4f?0:SmoothStep(0,1,(t-3.4f)/(Rise-3.4f));
            // Upright its spine is behind the point it stands on.
            s.At=door+way*Lerp(.055f,Clear,u);
            s.Heading=Angle(way);
            s.Pitch=78*(1-u);
            s.Depth=t<1?Lerp(.45f,.15f,SmoothStep(0,1,t)):.15f*(1-u);
            s.Act=FaunaAct.Guard;
            s.Under=false;
        }

        // The first adult clears the throat and takes the far side of the pan.
        // Both use the workers' climb and the same 20 cm stride, without taking a worker seat.
        internal static Seat Founder(Vector2 pan,int seat,float age,bool departing)
        {
            float t=age-seat*(Rise+.5f);
            if(departing && t<0) return new Seat { Under=true };
            var side=pan.normalized;
            var outward=new Vector2(-side.y,side.x);
            var end=pan+side*(seat==0?.15f:-.15f)+outward*.17f;
            if(!departing) return new Seat { At=end,Heading=Angle(pan-end),Act=FaunaAct.Lick,Age=age };
            var way=end.normalized;
            var s=new Seat();
            Climb(ref s,t,Vector2.zero,way);
            if(t<Rise) return s;
            float distance=end.magnitude-Clear;
            float walked=Min(distance,(t-Rise)*Walk);
            s.At=way*(Clear+walked);
            s.Phase=walked*(Tau/.20f);
            if(walked<distance)
            {
                s.Act=FaunaAct.Walk;
                s.Speed=Walk;
                return s;
            }
            float turn=t-Rise-distance/Walk;
            s.Heading=LerpAngle(s.Heading*Rad2Deg,Angle(pan-end)*Rad2Deg,SmoothStep(0,1,turn/.6f))*Deg2Rad;
            if(turn>=.6f) (s.Act,s.Age)=(FaunaAct.Lick,turn-.6f);
            return s;
        }

        // It stands with its nose to the mouth. Then it is gone.
        static void Slip(ref Seat s,float t,Vector2 door)
        {
            s.Act=FaunaAct.Lie;
            s.Age=t;
            s.Under=t>=Dive;
            s.Heading=Angle(door-s.At);
        }

        static Seat Rest(in Seat from)
        {
            var s=from;
            (s.Speed,s.Age,s.Pitch,s.Depth,s.Act,s.Under,s.Carries)=(0,0,0,0,FaunaAct.Guard,true,false);
            return s;
        }

        // Where the clock has this one.
        Seat Timetable(int i,double now)
        {
            Plan(i,now);
            var s=Rest(in Seats[i]);
            float t=(float)(now-s.Start),span=(float)(s.End-s.Start);
            if(!s.Out || t<0 || t>=span) return s;
            var door=Mouths[s.Mouth];
            var stop=s.Stop;
            if(t<Rise) { Climb(ref s,t,door,(stop[0]-door).normalized); return s; }
            s.Under=false;
            if(s.Guard)
            {
                float left=span-t;
                s.At=stop[0];
                // Low, with the disc to the front, over a quarter of the plain at a time.
                float look=t*.07f+Roll(500,(uint)i)*4,part=look-Floor(look);
                float Way(float step) => .75f*Sin(step*2.4f);
                s.Heading=Angle(door)+Lerp(Way(Floor(look)-1),Way(Floor(look)),SmoothStep(0,1,part*8));
                if(left>1.2f) return s;
                // Round, and down.
                s.At=door+door.normalized*Lerp(Edge,Clear,(left-Dive)/(1.2f-Dive));
                s.Heading=Angle(-door);
                if(left<Dive) Slip(ref s,Dive-left,door);
                return s;
            }
            float slot=(span-Rise)/(Stops+1);
            t-=Rise;
            int j=Min(Stops,(int)(t/slot));
            t-=j*slot;
            var leg=stop[j+1]-stop[j];
            float far=leg.magnitude,rest=t-far/Walk;
            if(far>.01f) s.Heading=Angle(leg);
            s.At=rest>=0?stop[j+1]:stop[j]+leg*(t*Walk/far);
            bool home=s.Evening && (j&1)==1;
            if(rest<0)
            {
                (s.Act,s.Speed,s.Carries)=(FaunaAct.Walk,Walk,home);
                return s;
            }
            if(j==Stops) { Slip(ref s,rest,door); return s; }
            // At a mouth it pushes in what it brought. At a plant it licks the
            // skirt or tugs a skin loose, and lifts its head now and then.
            bool busy=home?rest<2.5f:Repeat(rest/9+Roll(501,(uint)i),1)<.75f;
            if(!home) s.Heading+=.25f*Sin(rest*.12f);
            if(!busy) return s;
            (s.Act,s.Age)=(FaunaAct.Lick,rest);
            return s;
        }

        // --- One frame ---

        internal void Step(double now,float dt,ReadOnlySpan<Beam> lamps)
        {
            // A clock that was set back leaves no fear from the future.
            if(checkedAt>now+1 || last>now+1 || since>now+1 || calm>now+1)
            {
                last=calm=double.NegativeInfinity;
                alarmed=started=false;
                Array.Fill(opens,double.NegativeInfinity);
                for(int i=0;i<Most;i++)
                    (Seats[i].Mode,Seats[i].known,Seats[i].lit,Seats[i].froze)=(Mode.Timetable,false,double.NegativeInfinity,double.NegativeInfinity);
            }
            if(!started || Math.Abs(now-checkedAt)>=.5)
            {
                checkedAt=now;
                // Only player changes count. A town can lift its own lids.
                blocked=0;
                for(int m=0;m<Mouths.Length;m++)
                {
                    var door=Town.Mouths[m];
                    if(Homes.Occupied(OceanWorld.Ochre,door.East,door.North,Edge) ||
                        GroundLedger.Disturbed(door.East,door.North) &&
                        GroundLedger.Gap(door.East,door.Height,door.North) is >.1f or <-.1f)
                        blocked|=1<<m;
                }
                warm=Town.Awake(now);
                // Less than an hour until the ground is at 60 C.
                bool near=Town.Warming(now) && Town.Sand(now)<60 && Town.Sand(now+3600)>=60;
                // A listener arriving after the lids shut still hears the sentries below.
                if(near && (!started || !soon)) (Call,Caller)=(CellarerAudio.Signal.Heat,0);
                if(!near && Call==CellarerAudio.Signal.Heat) Call=null;
                soon=near;
            }
            for(int i=0;i<Most;i++)
            {
                ref var s=ref Seats[i];
                if(!s.known)
                {
                    s=Timetable(i,now);
                    s.known=true;
                    if(!s.Under && Blocked(s.Mouth) && (s.Pitch>0 || s.Act==FaunaAct.Lie)) Hide(ref s);
                }
            }
            if(now-last<Still) { if(!alarmed) Alarm(now); }
            else if(alarmed)
            {
                alarmed=false;
                calm=last+Still;
                // Those with a guard first.
                for(int m=0;m<opens.Length;m++)
                {
                    int rank=0;
                    float Order(int k) => ((k&1)==0?0:1)+Roll(600,(uint)k);
                    for(int k=0;k<opens.Length;k++) if(Order(k)<Order(m)) rank++;
                    opens[m]=calm+Every*rank;
                }
            }
            for(int i=0;i<Most;i++) Act(i,now,dt,lamps);
            for(int m=0;m<lids.Length;m++)
            {
                bool shut=alarmed?now-since>.6:!warm || now<opens[m];
                for(int i=0;i<Most && shut;i++) shut=Seats[i].Mode!=Mode.Running || Seats[i].refuge!=m;
                lids[m]=started?MoveTowards(lids[m],shut?1:0,dt/(shut?.7f:2)):shut?1:0;
            }
            feet=0;
            started=true;
        }

        void Alarm(double now)
        {
            alarmed=true;
            since=now;
            Caller=Nearest(danger);
            if(warm) Call=cause;
            int caller=-1;
            for(int i=0;i<Most;i++)
            {
                ref var s=ref Seats[i];
                if(s.Mode is Mode.Dead or Mode.Stranded) continue;
                // A nose in the mouth is gone at once, and who is on the way down goes on.
                if(s.Under || s.Pitch>0) { Hide(ref s); continue; }
                if(s.Act==FaunaAct.Lie && !Blocked(Nearest(s.At)))
                {
                    (s.Mode,s.since,s.delay,s.refuge,s.knocks)=(Mode.Running,now,0,Nearest(s.At),false);
                    continue;
                }
                Flee(ref s,now,.12f+.35f*Roll(601,(uint)i)+.004f*(danger-s.At).magnitude,Run);
                if(s.Guard && (caller<0 || (s.At-danger).sqrMagnitude<(Seats[caller].At-danger).sqrMagnitude)) caller=i;
            }
            // Three knocks of the disc from the guard that is nearest. Then it goes too.
            if(caller>=0) (Seats[caller].knocks,Seats[caller].delay)=(true,.81f);
        }

        static void Hide(ref Seat s)
        {
            s=Rest(in s);
            s.Mode=Mode.Under;
        }

        // To the nearest mouth, not to its own.
        void Flee(ref Seat s,double now,float delay,float pace)
        {
            (s.Mode,s.since,s.delay,s.pace,s.refuge,s.knocks)=(Mode.Running,now,delay,pace,Nearest(s.At,true),false);
            (s.Pitch,s.Depth,s.Carries,s.Age,s.Speed,s.Act)=(0,0,false,0,0,FaunaAct.Guard);
        }

        static bool Go(ref Seat s,Vector2 to,float speed,float dt)
        {
            var way=to-s.At;
            float far=way.magnitude;
            if(far<.01f) { s.Speed=0; return true; }
            (s.Act,s.Speed)=(FaunaAct.Walk,speed);
            s.At+=way*Min(1,speed*dt/far);
            s.Heading=Angle(way);
            return far<=speed*dt;
        }

        // Probe rings from the animal out. Only stranded animals need a sun test.
        void Shelter(ref Seat s,double now,float dt)
        {
            if(s.Mode!=Mode.Stranded)
            {
                s.Mode=Mode.Stranded;
                s.refuge=-1;
                s.sample=s.search=now;
                s.burn=double.PositiveInfinity;
            }
            if(now>=s.search)
            {
                s.search=now+2;
                s.shade=s.At;
                if(Shaded!=null && !Shaded(Town,s.At))
                {
                    for(int k=0;k<96;k++)
                    {
                        var at=s.At+Bearing(Tau*k/16)*(.5f*(1+k/16));
                        if(!Shaded(Town,at)) continue;
                        s.shade=at;
                        break;
                    }
                }
            }
            if(Go(ref s,s.shade,Run,dt)) (s.Act,s.Speed)=(FaunaAct.Stand,0);
            if(now>=s.sample || now-s.burn>=900)
            {
                s.sample=now+.5;
                double e=Town.East+s.At.x,n=ImpactField.Wrap(OceanWorld.Ochre,Town.North+s.At.y);
                if(!OceanWorld.TryFloor(e,n,out float y)) y=OceanWorld.Height(e,n);
                if(LifeTown.Sand(e,n,y,now)<=60 || Shaded?.Invoke(Town,s.At)==true)
                    s.burn=double.PositiveInfinity;
                else if(double.IsPositiveInfinity(s.burn)) s.burn=now;
            }
            if(now-s.burn>=900) (s.Mode,s.Act,s.Speed)=(Mode.Dead,FaunaAct.Free,0);
        }

        void Act(int i,double now,float dt,ReadOnlySpan<Beam> lamps)
        {
            ref var s=ref Seats[i];
            if(s.Mode==Mode.Dead) return;
            float faced=s.Heading;
            bool hidden=s.Under;
            int previous=s.Mouth;
            var due=Timetable(i,now);
            bool grounded=!due.Under && due.Pitch==0 && due.Act!=FaunaAct.Lie;
            switch(s.Mode)
            {
                case Mode.Timetable:
                    if(!hidden && s.Pitch==0 && (due.Under || due.Act==FaunaAct.Lie) && Blocked(previous))
                    {
                        Flee(ref s,now,0,Run);
                        goto case Mode.Running;
                    }
                    if(hidden && !due.Under && Blocked(due.Mouth)) { Hide(ref s); break; }
                    s=due;
                    if(grounded) Dazzle(ref s,now,lamps);
                    break;
                case Mode.Frozen:
                    Dazzle(ref s,now,lamps);
                    break;
                case Mode.Returning:
                    // The timetable has gone on without it. If that has it below, it goes home.
                    if(!warm) Flee(ref s,now,0,Run);
                    else if(due.Under || due.Act==FaunaAct.Lie) Flee(ref s,now,0,Walk);
                    else
                    {
                        bool there=Go(ref s,due.At,1.4f*Walk,dt);
                        Dazzle(ref s,now,lamps);
                        if(there && grounded && s.Mode==Mode.Returning) (s,s.Mode)=(due,Mode.Timetable);
                    }
                    break;
                case Mode.Stranded:
                case Mode.Running:
                    if(s.refuge<0 || Blocked(s.refuge))
                    {
                        if(Nearest(s.At,true)<0) { Shelter(ref s,now,dt); break; }
                        Flee(ref s,now,0,Run);
                    }
                    if(alarmed) s.pace=Run;
                    float t=(float)(now-s.since)-s.delay;
                    if(t<0)
                    {
                        if(s.knocks) (s.Act,s.Age)=(FaunaAct.Call,Repeat(t+s.delay,.27f));
                        break;
                    }
                    var door=Mouths[s.refuge];
                    var aside=s.At-door;
                    if(s.Act!=FaunaAct.Lie)
                    {
                        if(!Go(ref s,door+(aside.sqrMagnitude<1e-6f?door.normalized:aside.normalized)*Edge,s.pace,dt)) break;
                        (s.Speed,s.Age)=(0,-dt);
                    }
                    Slip(ref s,s.Age+dt,door);
                    if(s.Under) Hide(ref s);
                    break;
                case Mode.Under:
                    if(alarmed) break;
                    if(due.Under)
                    {
                        if(now>=calm+Every*Mouths.Length) s.Mode=Mode.Timetable;
                        break;
                    }
                    // Out again where its work is, once that lid is up.
                    int near=Nearest(due.At,true);
                    if(near<0 || !grounded || now<opens[near]+2.5+Roll(602,(uint)i)*8) break;
                    (s.Mode,s.since,s.refuge)=(Mode.Rising,now,near);
                    break;
                case Mode.Rising:
                    if(Blocked(s.refuge)) { Hide(ref s); break; }
                    float up=(float)(now-s.since);
                    var mouth=Mouths[s.refuge];
                    var way=due.At-mouth;
                    if(up<Rise) Climb(ref s,up,mouth,s.Pitch>0?Bearing(s.Heading):way.sqrMagnitude>.01f?way.normalized:mouth.normalized);
                    else (s.Mode,s.Pitch,s.Depth)=(Mode.Returning,0,0);
                    break;
            }
            if(!hidden && !s.Under && s.Pitch==0)
            {
                float turn=Repeat(s.Heading-faced+PI,Tau)-PI,most=dt*(s.Speed>1?14:5);
                s.Heading=faced+Clamp(turn,-most,most);
            }
            // One cycle of the legs for .20 m of ground, as the body was bound.
            s.Phase=Repeat(s.Phase+s.Speed*dt*(Tau/.20f),Tau);
        }

        // They freeze with their backs to the light. After a minute they work on.
        void Dazzle(ref Seat s,double now,ReadOnlySpan<Beam> lamps)
        {
            foreach(ref readonly var lamp in lamps)
            {
                if(!lamp.Lights(Town,s.At)) continue;
                if(now-s.lit>Forget)
                {
                    s.froze=now;
                    s.Mode=Mode.Frozen;
                    (s.Act,s.Speed,s.Age)=(FaunaAct.Guard,0,0);
                }
                s.lit=now;
                if(s.Mode==Mode.Frozen) s.Heading=Angle(s.At-lamp.From(Town));
                break;
            }
            if(s.Mode==Mode.Frozen && (now-s.froze>=Baffled || now-s.lit>1)) s.Mode=Mode.Returning;
        }
    }
}
