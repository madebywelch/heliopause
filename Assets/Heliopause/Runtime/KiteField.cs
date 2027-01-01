using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One leg of a flight, a function of the clock alone. Points are metres east,
    // up and north of a fixed place, so a leg can be read at any time in any order.
    internal struct KitePath
    {
        internal enum Kind : byte { Glide, Circle, Land, Rise, Sit }
        public Kind kind;
        public double start;
        public float span;
        public Vector3 from,leave,to,arrive;  // Ends of a glide and the velocities there. A circle keeps its centre and drift in the first two
        public float radius,rate,angle,hump;  // Rate is signed. A hump carries a glide over high ground
        public float drop,perch;              // Seconds in which it gathers way from a ledge, and loses it on the way in
        public double End => start+span;

        internal const float Final=5, Steps=.9f, Lift=4.5f; // Seconds of a landing, of the steps after it, and of a take-off

        static Vector3 Around(float angle) => new(Sin(angle),0,Cos(angle));

        public Vector3 At(double now,out Vector3 velocity,out float turn)
        {
            float t=(float)(now-start);
            Vector3 p;
            switch(kind)
            {
                case Kind.Circle:
                {
                    var arm=Around(angle+rate*t)*radius;
                    velocity=leave+new Vector3(arm.z,0,-arm.x)*rate;
                    // Drifting with the wind it turns harder on one side than on the other.
                    turn=rate*rate*(arm.z*velocity.x-arm.x*velocity.z)/Max(1,velocity.x*velocity.x+velocity.z*velocity.z);
                    return from+leave*t+arm;
                }
                case Kind.Land:
                {
                    var l=KiteField.Touchdown(span-Steps-t);
                    velocity=arrive*l.speed+Vector3.down*l.sink;
                    turn=0;
                    return to-arrive*l.back+Vector3.up*l.rise;
                }
                case Kind.Rise:
                {
                    var l=KiteField.Liftoff(t);
                    velocity=arrive*l.speed-Vector3.down*l.sink;
                    turn=0;
                    return from-arrive*l.back+Vector3.up*l.rise;
                }
                case Kind.Sit: velocity=default; turn=0; return from;
                default:
                {
                    t=Clamp(t,0,span);
                    float whole=span-.5f*(drop+perch),left=span-t,pace=1;
                    if(t<drop) (t,pace)=(.5f*t*t/drop,t/drop);
                    else if(left<perch) (t,pace)=(whole-.5f*left*left/perch,left/perch);
                    else t-=.5f*drop;
                    p=Curve(t/whole,whole,out velocity,out turn);
                    velocity*=pace; turn*=pace;
                    return p;
                }
            }
        }

        internal Vector3 Curve(float s,float whole,out Vector3 velocity,out float turn)
        {
            float q=1-s;
            Vector3 a=leave*whole,b=arrive*whole,d=to-from;
            var p=from+d*(s*s*(3-2*s))+a*(s*q*q)-b*(s*s*q);
            velocity=(d*(6*s*q)+a*(q*(1-3*s))+b*(s*(3*s-2)))/whole;
            var push=(d*(6-12*s)+a*(6*s-4)+b*(6*s-2))/(whole*whole);
            p.y+=16*hump*s*s*q*q;
            velocity.y+=32*hump*s*q*(1-2*s)/whole;
            turn=(push.x*velocity.z-push.z*velocity.x)/Max(1,velocity.x*velocity.x+velocity.z*velocity.z);
            return p;
        }

        internal static KitePath Glide(double start,float span,Vector3 from,Vector3 leave,Vector3 to,Vector3 arrive) =>
            new() {kind=Kind.Glide,start=start,span=span,from=from,leave=leave,to=to,arrive=arrive};
    }

    // Galekites over the cliffs. A colony, its birds and where each of them soars
    // follow from the seed, the place and the clock. Nothing is stored. Only at a
    // carcass do they answer to whoever comes near, and there they come and go by
    // a timetable that every player reads alike.
    internal sealed partial class KiteField
    {
        internal struct Phase { public float back,rise,speed,sink,rate; public Vector4 air; public bool down; }

        const int Birds=160,Drawn=40,Tables=3,Guests=12,Slices=128;
        internal const int Colonies=4;
        const double Slot=260;           // Seconds from one lift to the next
        const float Slice=14,Hungry=13;   // A turn at the food, and how many turns fill a bird
        const float Span=5000,Sight=1500,Tau=2*PI;

        struct Station
        {
            public long slot;
            public bool ready,home;     // Home is a ledge
            public Vector3 centre,drift;
            public float radius,top;    // Top is the highest ground under its circle
        }

        struct Bird
        {
            public uint id;
            public int colony,seat;
            public float age,scale,offset;
            public int side;            // Which way it circles
            public Station past,here,next;
            public KitePath glide,stay;
            public bool ready;
            public int table;           // One more than its table, or none
            public Vector3 dodge;
            public float shown;         // Clock of its last pose
            public float met;           // 0 until it has joined the sky unseen, 1 from then on
        }

        struct Colony { public LifeSite site; public uint key; public int birds; public bool placed; public float report; }

        struct Guest
        {
            public int bird,rank;
            public double retry;
            public double leave,enter,land,go,back; // Turns from its lift, joins the column, touches down, takes off, regains its lift
            public int stage;           // 0 far, 1 coming, 2 column, 3 base turn, 4 landing, 5 ground, 6 take-off, 7 leaving, 8 circling an alarm
            public KitePath path;
            public Vector3 at;
            public float heading,phase,wait,hop,pause,alarm;
            public Vector3 hopFrom,hopTo;
            public bool walks;
        }

        sealed class Table
        {
            public uint id;
            public double east,north,died,opened;
            public float ground,size,seen,calm;
            public int count;
            public readonly Guest[] guests=new Guest[Guests];
            public readonly ushort[] turns=new ushort[Slices]; // Who eats in each slice
        }

        readonly Expedition game;
        readonly Bird[] birds=new Bird[Birds];
        readonly Colony[] colonies=new Colony[Colonies];
        readonly Table[] tables=new Table[Tables];
        readonly (uint id,double died)[] deaths=new (uint,double)[24];
        readonly LifeSite[] cliffs=new LifeSite[8];
        readonly (uint key,long hour,bool sits)[] weather=new (uint,long,bool)[64];
        readonly (float,int)[] order=new (float,int)[Birds];
        readonly Plane[] planes=new Plane[6];
        int deathCount,colonyCount,scan,refresh,world=-1;
        uint seed;
        int terrain;
        float reach=Sight,quiet=25,cue;
        AudioSource voice;
        AudioClip call;

        internal int Count { get; private set; }
        internal int Shown { get; private set; }
        internal KiteField(Expedition game)
        {
            this.game=game;
            for(int i=0;i<Tables;i++) tables[i]=new Table();
        }

        internal void Clear()
        {
            targets=Count=Shown=colonyCount=deathCount=scan=refresh=0;
            foreach(var t in tables) t.id=0;
            Array.Clear(weather,0,weather.Length);
            world=-1;
            if(voice) voice.Stop();
        }

        static uint Hash(uint a,uint b)
        {
            unchecked
            {
                uint h=a*747796405u+b*2654435761u+0x2f0b4c47u;
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                return h^(h>>16);
            }
        }
        static float Unit(uint a,uint b) => (Hash(a,b)>>8)*(1f/16777216);
        static Vector3 Way(float angle) => new(Sin(angle),0,Cos(angle));
        static float Rise(float a,float b,float x) => SmoothStep(0,1,(x-a)/(b-a));
        static Vector3 Flat(Vector3 v) => new(v.x,0,v.z);
        internal static Vector3 Upwind { get { var w=Squall.Flow(World); return new Vector3(-w.x,0,-w.z).normalized; } }
        // Lighter worlds are flown more slowly, at the same angle of bank.
        internal static float Cruise => 9*Sqrt(Orbit.GravityAt(100)/1.8f);
        static float Land(double east,double north) => Max(0,IntactHeight(east,north));

        // The last seconds of a landing: a sinking glide, the body reared up with
        // the legs ahead, three strokes against the way, then two steps.
        internal static Phase Touchdown(float left)
        {
            var l=new Phase();
            float s=Clamp01(left/KitePath.Final);
            if(left>=0)
            {
                l.speed=1.2f+5.8f*s*(2-s);
                l.back=1.2f*left+5.8f*KitePath.Final*(s*s-s*s*s/3)+7*Max(0,left-KitePath.Final);
                l.rise=5*s*Sqrt(s)+1.5f*Max(0,left-KitePath.Final);
                l.sink=1.5f*Sqrt(s);
                l.air=new Vector4(1,Rise(3.2f,2.5f,left)*(1-.75f*Rise(.35f,0,left)),0,.03f+.80f*Rise(3.4f,1.1f,left)*(1-.55f*Rise(.7f,0,left)));
                l.rate=Lerp(.35f,Tau*1.1f,Rise(3.6f,3,left));
                return l;
            }
            float t=Min(-left,KitePath.Steps);
            l.down=true;
            l.speed=1.2f*(1-t/KitePath.Steps);
            l.back=-(1.2f*t-.6f/KitePath.Steps*t*t);
            l.air=new Vector4(1-Rise(.10f,.75f,t),0,0,.2f*(1-Rise(0,.5f,t)));
            l.rate=Tau*l.speed/FlightMotion.Stride*.8f;
            return l;
        }

        // A run into the wind with the wings opening, then slow, deep strokes.
        internal static Phase Liftoff(float t)
        {
            const float run=1.3f,push=3.2f;
            var l=new Phase{down=t<1.2f};
            l.speed=t<run?push*t/run:push+1.5f*(t-run);
            l.back=-(t<run?.5f*push*t*t/run:.5f*push*run+push*(t-run)+.75f*(t-run)*(t-run));
            float q=Clamp01((t-1.2f)/1.5f);
            l.sink=1.8f*q*q*(3-2*q);
            l.rise=1.8f*(1.5f*(q*q*q-.5f*q*q*q*q)+Max(0,t-2.7f));
            l.air=new Vector4(Rise(.1f,.7f,t),Rise(.5f,1,t)*(1-.25f*Rise(3,4.5f,t)),0,.12f*Rise(1,2,t));
            l.rate=t<.7f?Tau*l.speed/FlightMotion.Stride*.75f:Tau*1.15f;
            return l;
        }

        // At night, in an eclipse and ahead of a storm they sit on their ledges.
        // The colony decides as one, twice in every lift, and remembers what it saw.
        bool Sheltering(int colony,double when)
        {
            const double watch=Slot/2;
            long hour=(long)Math.Floor(when/watch);
            ref var seen=ref weather[(int)((hour*Colonies+colony)&63)];
            if(seen.key!=colonies[colony].key || seen.hour!=hour) seen=(colonies[colony].key,hour,Threatened(in colonies[colony],(hour+.5)*watch));
            return seen.sits;
        }

        bool Threatened(in Colony c,double when)
        {
            var sun=SolarSystem.Surface(World,c.site.East/Radius,c.site.North/Radius,0,when);
            if(sun.Direction.y<-.02f || sun.Visibility<.5f) return true;
            var air=game && game.weather?game.weather.Airflow:null;
            if(air==null) return false;
            float ahead=(float)(when-LifeClock.Now);
            for(int i=0;i<5;i++)
            {
                var off=i==0?Vector3.zero:Way(i*PI*.5f)*Span;
                var front=air.Front((c.site.East+off.x)/Radius,(c.site.North+off.z)/Radius,ahead+90);
                if(front.Storm>.85f || front.Severity>.35f) return true;
            }
            return false;
        }

        // Where a bird finds lift in one slot: a slope that faces the wind or the sun.
        Station Find(in Bird b,long slot)
        {
            ref readonly var c=ref colonies[b.colony];
            uint key=Hash(b.id,(uint)slot);
            var s=new Station{slot=slot,ready=true};
            double when=(slot+.5)*Slot-b.offset;
            s.home=Sheltering(b.colony,when);
            if(s.home)
            {
                // A ledge is one place for life, somewhere on the face.
                var along=Way(c.site.Heading+PI*.5f);
                float best=0;
                for(int i=0;i<4;i++)
                {
                    var p=along*(130*(2*Unit(b.id,(uint)(60+i))-1))+Way(c.site.Heading)*(24*(2*Unit(b.id,(uint)(70+i))-1));
                    float up=Land(c.site.East+p.x,c.site.North+p.z),drop=up-Land(c.site.East+p.x+14*Sin(c.site.Heading),c.site.North+p.z+14*Cos(c.site.Heading));
                    if(i>0 && drop<=best) continue;
                    best=drop;
                    s.centre=new Vector3(p.x,up,p.z);
                }
                return s;
            }
            uint id=b.id;
            Vector3 Anchor(long j) => Way(Tau*Unit(id,(uint)(j*2+900)))*(.92f*Span*Sqrt(Unit(id,(uint)(j*2+901))));
            long era=Math.DivRem(slot,8,out long step);
            if(step<0) { step+=8; era--; }
            var spot=Vector3.Lerp(Anchor(era),Anchor(era+1),step/8f)+Way(Tau*Unit(key,1))*(260*Unit(key,2));
            // On the way home, and on the way out again, it keeps within reach of its ledge.
            for(int k=1;k<=3;k++)
                if(Sheltering(b.colony,when+k*Slot) || Sheltering(b.colony,when-k*Slot)) { spot=Vector3.ClampMagnitude(spot,850*k*Cruise/9); break; }
            var wind=Upwind;
            var sun=Flat(SolarSystem.Surface(World,c.site.East/Radius,c.site.North/Radius,0,when).Direction);
            float good=float.NegativeInfinity,top=0;
            for(int i=0;i<3;i++)
            {
                var p=spot+(i==0?default:Way(Tau*Unit(key,(uint)(3+i)))*190);
                double e=c.site.East+p.x,n=c.site.North+p.z;
                float w=Land(e-30,n),x=Land(e+30,n),y=Land(e,n-30),z=Land(e,n+30);
                var face=new Vector3(w-x,0,y-z)/60;
                float score=Vector3.Dot(face,wind)+.6f*Vector3.Dot(face,sun);
                if(score<=good) continue;
                good=score;
                s.centre=p;
                top=Max(Max(w,x),Max(y,z));
            }
            // One radius for life, so that a straight way always joins two of its circles.
            s.radius=Lerp(40,90,Unit(b.id,7));
            // Nothing within the circle may stand above its foot.
            for(int i=0;i<4;i++) top=Max(top,Land(c.site.East+s.centre.x+s.radius*(i<2?1-2*i:0),c.site.North+s.centre.z+s.radius*(i<2?0:2*i-5)));
            s.top=top;
            s.centre.y=top+150+70*Unit(key,7);
            s.drift=-wind*(.35f+.5f*Unit(key,9));
            return s;
        }

        // A straight way between two circles that touches both. Returns the bearing of
        // the point where it leaves the first, which is also where it meets the second.
        static float Tangent(Vector3 a,float ra,Vector3 b,float rb,int side)
        {
            var d=Flat(b-a);
            float far=Max(d.magnitude,Abs(ra-rb)+1);
            return Atan2(d.x,d.z)+Asin(Clamp(side*(ra-rb)/far,-1,1))-side*PI*.5f;
        }

        const float Over=.5f; // Share of a slot that the longest glide may take

        static float Passage(in Station a,in Station b) => Clamp(Flat(b.centre-a.centre-a.drift*(float)Slot).magnitude/(1.03f*Cruise),5,(float)Slot*Over);

        // The two legs of a slot: the way over from the last lift, and the time in this one.
        void Plan(ref Bird b,double now)
        {
            long slot=(long)Math.Floor((now+b.offset)/Slot);
            if(b.ready && b.here.slot==slot) return;
            if(b.here.ready && b.here.slot==slot-1) (b.past,b.here,b.next)=(b.here,b.next,Find(in b,slot+1));
            else (b.past,b.here,b.next)=(Find(in b,slot-1),Find(in b,slot),Find(in b,slot+1));
            double start=slot*Slot-b.offset;
            float over=Passage(in b.past,in b.here);
            b.stay=Stay(in b,in b.past,in b.here,in b.next,start+over,(float)Slot-over);
            var before=Stay(in b,in b.past,in b.past,in b.here,start-1,1);
            Vector3 from,leave;
            if(b.past.home) { from=b.past.centre; leave=Ahead(in b)*(.85f*Cruise)+Vector3.down*.4f; }
            else from=before.At(start,out leave,out _);
            Vector3 arrive,to;
            if(b.here.home) { to=b.here.centre; arrive=Ahead(in b)*(-.85f*Cruise)+Vector3.up*1.2f; }
            else to=b.stay.At(b.stay.start,out arrive,out _);
            b.glide=KitePath.Glide(start,over,from,leave,to,arrive);
            if(b.past.home && b.here.home) b.glide.kind=KitePath.Kind.Sit;
            else
            {
                // It drops from the ledge into the air before it, and comes back to it from there.
                b.glide.drop=b.past.home?3:0; b.glide.perch=b.here.home?5:0;
                Clear(ref b.glide,colonies[b.colony].site);
            }
            b.ready=true;
        }

        Vector3 Ahead(in Bird b) => Way(colonies[b.colony].site.Heading);

        // Lift the middle of a glide over whatever stands in its way.
        static void Clear(ref KitePath g,in LifeSite origin)
        {
            float whole=g.span-.5f*(g.drop+g.perch);
            for(int i=2;i<=12;i++)
            {
                float s=i/14f,room=16*s*s*(1-s)*(1-s);
                var p=g.Curve(s,whole,out _,out _);
                float low=Land(origin.East+p.x,origin.North+p.z)+Min(55,26+Min(p.y,55))*Min(1,3*Min(s,1-s));
                if(p.y<low) g.hump+=(low-p.y)/room;
            }
        }

        // How high it comes to a lift, and how high it must leave to reach the next one in a glide of eleven to one.
        static float Low(in Station past,in Station here) => past.home?Min(Max(past.centre.y,here.top)+30,here.centre.y):here.centre.y;
        static float High(in Station here,in Station next) =>
            (next.home?next.centre.y+34:next.centre.y)+Flat(next.centre-here.centre-here.drift*(float)Slot).magnitude/11;

        // Circles that end exactly where the way to the next lift begins.
        KitePath Stay(in Bird b,in Station past,in Station here,in Station next,double start,float span)
        {
            if(here.home) return new KitePath{kind=KitePath.Kind.Sit,start=start,span=span,from=here.centre};
            float whole=span<2?(float)(Slot-Passage(in past,in here)):span; // The last second of a slot has the pace of all of it
            var foot=here.centre+here.drift*(float)(Slot-whole);
            float into=past.home?Tangent(past.centre,0,foot,here.radius,b.side):Tangent(past.centre+past.drift*(float)Slot,past.radius,foot,here.radius,b.side);
            var end=here.centre+here.drift*(float)Slot;
            float outof=Tangent(end,here.radius,next.centre+next.drift*Passage(in here,in next),next.home?0:next.radius,b.side);
            float turn=Repeat(b.side*(outof-into),Tau),pace=Cruise/here.radius;
            turn+=Tau*Max(0,Round((pace*whole-turn)/Tau));
            float rate=b.side*turn/whole;
            float done=span<2?whole-span:0;
            // The foot of the drift is the start of the slot, whichever part of it is asked for.
            float late=(float)(Slot-whole)+done;
            float low=Low(in past,in here),climb=(High(in here,in next)-low)/whole;
            var c=here.centre+here.drift*late;
            c.y=low+climb*done;
            return new KitePath{kind=KitePath.Kind.Circle,start=start,span=span,from=c,leave=here.drift+Vector3.up*climb,radius=here.radius,rate=rate,angle=into+rate*done};
        }

        // Where a bird is when nothing has called it away.
        Vector3 Sky(ref Bird b,double now,out Vector3 velocity,out float turn)
        {
            Plan(ref b,now);
            if(now>=b.stay.start) return b.stay.At(now,out velocity,out turn);
            var p=b.glide.At(now,out velocity,out turn);
            if(b.here.home || b.past.home)
            {
                // Close to its ledge it follows the rock instead of the curve.
                ref var site=ref colonies[b.colony].site;
                p.y=Max(p.y,Land(site.East+p.x,site.North+p.z));
            }
            return p;
        }

        internal void Found(in LifeSite site) => Found(site,SiteSeed(World,(int)(site.East/16),(int)(site.North/16)),false);

        void Found(in LifeSite site,uint key,bool placed)
        {
            for(int i=0;i<colonyCount;i++) if(colonies[i].key==key) return;
            if(colonyCount==Colonies) return;
            int size=Min(6+(int)(34*Unit(key,1)*(.45f+.55f*Clamp01(site.Score))),Birds-Count);
            colonies[colonyCount]=new Colony{site=site,key=key,birds=size,placed=placed,report=float.PositiveInfinity};
            for(int i=0;i<size;i++)
            {
                uint id=Hash(key,(uint)i);
                // One in five has not yet grown its full wing.
                float age=.6f+21*Pow(Unit(id,2),1.4f);
                birds[Count++]=new Bird{id=id==0?1:id,colony=colonyCount,seat=i,age=age,side=Unit(key,3)<.5f==Unit(id,4)<.85f?1:-1,
                    scale=(.90f+.16f*Unit(id,5))*Lerp(.84f,1,Clamp01(age/3)),offset=(float)Slot*Unit(id,6),shown=-9,met=placed?1:0};
            }
            colonyCount++;
        }

        internal static bool Raises(in LifeSite cliff) => Unit(SiteSeed(World,(int)(cliff.East/16),(int)(cliff.North/16)),21)<.15f;

        // Visit the squares of the atlas round the eye, one each frame.
        void Survey(double east,double north)
        {
            for(int i=colonyCount-1;i>=0;i--)
            {
                if(Far(colonies[i].site.East-east,colonies[i].site.North-north)<Span+4500) continue;
                bool feeding=false;
                for(int k=0;k<Count;k++) if(birds[k].colony==i && birds[k].table!=0) feeding=true;
                if(!feeding) Disband(i);
            }
            const int side=5;
            int j=scan++%(side*side);
            uint deme=LifeAtlas.DemeAt(east+(j%side-side/2)*2000,north+(j/side-side/2)*2000);
            if(!LifeAtlas.Ready(deme)) return;
            int n=LifeAtlas.Cliffs(deme,cliffs);
            for(int i=0;i<n;i++)
                // Most cliffs are empty. One in seven raises a colony, which hunts far beyond its square.
                if(Raises(in cliffs[i])) { Found(in cliffs[i]); break; }
        }

        void Drop(int k)
        {
            birds[k]=birds[--Count];
            // Guests keep the number of their bird.
            foreach(var t in tables)
                if(t.id!=0) for(int i=0;i<t.count;i++) if(t.guests[i].bird==Count) t.guests[i].bird=k;
        }

        static float Far(double x,double z) => (float)Math.Sqrt(x*x+z*z);

        // The nearest bird sees the body first, tips and drops. The next sees the
        // first one fall. Who comes, and when, follows from the place and the hour of
        // the death.
        void Lay(Table t,in FaunaContact body,double died)
        {
            t.id=body.Id; t.east=body.East; t.north=body.North; t.died=died; t.size=body.Scale;
            t.ground=TryFloor(t.east,t.north,out float floor)?floor:Land(t.east,t.north);
            t.count=0; t.calm=99; t.seen=0;
            int near=0;
            for(int i=0;i<Count;i++)
            {
                if(birds[i].table!=0 || birds[i].age<1) continue;
                var b=birds[i];
                var p=Sky(ref b,died,out _,out _);
                if(b.here.home) continue;
                ref var site=ref colonies[b.colony].site;
                float far=Far(site.East+p.x-t.east,site.North+p.z-t.north);
                if(far<7000) order[near++]=(far,i);
            }
            Array.Sort(order,0,near,Nearest);
            t.count=Min(near,8+(int)(Hash(t.id,8)%5));
            double seen=died;
            for(int i=0;i<t.count;i++)
            {
                var (far,k)=order[i];
                uint id=birds[k].id^t.id;
                seen=i==0?died+120+60*Clamp01(far/3000)+50*Unit(id,1):seen+28+44*Unit(id,1);
                // It goes on circling until it leaves, so the way is measured from where it will be then.
                // Nobody comes faster than it can fall out of the sky.
                double enter=Math.Max(seen,died+24+far/17);
                float flight=far/17;
                var b=birds[k];
                ref var site=ref colonies[b.colony].site;
                for(int n=0;n<4;n++)
                {
                    var p=Sky(ref b,enter-flight,out _,out _);
                    flight=Max(16,Far(site.East+p.x-t.east,site.North+p.z-t.north)/17);
                    enter=Math.Max(enter,died+18+flight);
                }
                t.guests[i]=new Guest{bird=k,enter=enter,leave=enter-flight,land=enter+48+44*Unit(id,2),go=double.MaxValue,phase=Tau*Unit(id,3)};
                birds[k].table=Array.IndexOf(tables,t)+1;
            }
            Seat(t);
            double now=LifeClock.Now;
            for(int i=0;i<t.count;i++) Begin(t,ref t.guests[i],i,now);
        }
        static readonly Comparison<(float far,int bird)> ByDistance=(a,b)=>a.far.CompareTo(b.far);
        static readonly System.Collections.Generic.IComparer<(float,int)> Nearest=System.Collections.Generic.Comparer<(float,int)>.Create(ByDistance);

        // The oldest eats first and alone. When its first hunger is over three share
        // the body, always the oldest that are not yet full.
        void Seat(Table t)
        {
            for(int i=0;i<t.count;i++)
            {
                int rank=0;
                for(int j=0;j<t.count;j++) if(birds[t.guests[j].bird].age>birds[t.guests[i].bird].age) rank++;
                t.guests[i].rank=rank;
            }
            t.opened=double.MaxValue;
            for(int i=0;i<t.count;i++) t.opened=Math.Min(t.opened,t.guests[i].land+3);
            Span<int> eaten=stackalloc int[Guests];
            for(int s=0;s<Slices;s++)
            {
                double at=t.opened+s*(double)Slice;
                ushort seats=0;
                int left=3;
                for(int rank=0;rank<t.count && left>0;rank++)
                for(int i=0;i<t.count;i++)
                {
                    ref var g=ref t.guests[i];
                    if(g.rank!=rank || g.land+3>at || eaten[i]>=Hungry) continue;
                    seats|=(ushort)(1<<i);
                    left=eaten[i]++<4 && left==3?0:left-1;
                    if(eaten[i]>=Hungry) g.go=at+Slice+50+30*Unit(birds[g.bird].id,11);
                }
                t.turns[s]=seats;
            }
            // Whoever found no turn in half an hour gives up.
            for(int i=0;i<t.count;i++) if(t.guests[i].go==double.MaxValue) t.guests[i].go=t.opened+(double)Slice*Slices+6*i;
        }

        bool Eats(Table t,int i,double now)
        {
            int s=(int)Math.Floor((now-t.opened)/Slice);
            return (uint)s<Slices && (t.turns[s]>>i&1)!=0;
        }

        // Round the body: a place at the food, a place to wait and a place to rest.
        Vector3 Place(Table t,int i,double now)
        {
            ref var g=ref t.guests[i];
            float turn=Tau*Unit(t.id,5)+i*2.399963f;
            if(Eats(t,i,now))
            {
                int s=(int)Math.Floor((now-t.opened)/Slice),chair=0;
                for(int j=0;j<t.count;j++) if(t.guests[j].rank<g.rank) chair+=t.turns[s]>>j&1;
                return Way(Tau*Unit(t.id,6)+chair*Tau/3)*(.66f*t.size+.30f);
            }
            bool full=now>g.go-85;
            return Way(turn)*(full?5.6f+.25f*i:2.7f+.16f*i+.5f*Sin((float)(now/19%Tau)+i));
        }

        float Floor(Table t,Vector3 p) => TryFloor(t.east+p.x,t.north+p.z,out float y)?y:Land(t.east+p.x,t.north+p.z);

        Vector3 Shift(Table t,int colony) { ref var s=ref colonies[colony].site; return new Vector3((float)(s.East-t.east),0,(float)(s.North-t.north)); }

        // Take a guest from its lift through the legs that lie behind it already.
        void Begin(Table t,ref Guest g,int i,double now)
        {
            g.stage=0;
            for(int step=0;step<12 && Next(t,ref g,i,now,true);step++);
            if(g.stage==5) { g.at=Place(t,i,now); g.at.y=Floor(t,g.at); g.heading=Atan2(-g.at.x,-g.at.z); }
        }

        Vector3 Post(Table t,int i) => Place(t,i,t.guests[i].land-1);

        // The next leg, if the present one is over. All of them join end to end.
        bool Next(Table t,ref Guest g,int i,double now,bool late=false)
        {
            uint key=birds[g.bird].id^t.id;
            var wind=Upwind;
            int side=birds[g.bird].side;
            if(g.stage is >0 and not 5 && now<g.path.End) return false;
            switch(g.stage)
            {
                case 0:
                {
                    if(now<g.leave) return false;
                    var p=Sky(ref birds[g.bird],g.leave,out var v,out _)+Shift(t,birds[g.bird].colony);
                    var c=Column(t,key,side,g.enter,(float)(g.land-KitePath.Final-11-g.enter),wind);
                    var to=c.At(g.enter,out var w,out _);
                    g.path=KitePath.Glide(g.leave,(float)(g.enter-g.leave),p,v,to,w);
                    Clear(ref g.path,new LifeSite{East=t.east,North=t.north});
                    g.stage=1;
                    return true;
                }
                case 1:
                    g.path=Column(t,key,side,g.enter,(float)(g.land-KitePath.Final-11-g.enter),wind);
                    g.stage=2;
                    return true;
                case 2: Approach(t,ref g,i,g.path.End,wind); return true;
                case 3: g.path=Down(Post(t,i),t,g.path.End,wind); g.stage=4; return true;
                case 4: g.stage=5; g.at=g.path.At(g.path.End,out _,out _); g.heading=Atan2(wind.x,wind.z); return true;
                case 5:
                    if(now<g.go) return false;
                    if(late) { g.at=Place(t,i,g.go); g.at.y=Floor(t,g.at); }
                    if(!Off(t,ref g,late?g.go:now,Quaternion.Euler(0,40*(Unit(key,7)-.5f),0)*wind,6,late)) return false;
                    return true;
                case 6: Leave(t,ref g); return true;
                case 7: g.stage=9; birds[g.bird].table=0; return false;
                case 8:
                    // Round again until the table has been quiet for a while.
                    if(now>g.go) { Leave(t,ref g); return true; }
                    if(t.calm>12+2.2f*g.rank) { Approach(t,ref g,i,g.path.End,wind); return true; }
                    g.path.from+=g.path.leave*g.path.span;
                    g.path.angle+=g.path.rate*g.path.span;
                    g.path.start=g.path.End;
                    g.path.leave=default;
                    return true;
            }
            return false;
        }

        // Down the column in tight turns, to the leg that runs with the wind.
        static KitePath Column(Table t,uint key,int side,double start,float span,Vector3 wind)
        {
            float radius=27+16*Unit(key,4),low=t.ground+21+5*Unit(key,5),high=low+70+70*Unit(key,6);
            float outof=Atan2(-wind.x,-wind.z)-side*PI*.5f;
            float turns=Max(1,Round(Cruise*.92f/radius*span/Tau));
            float rate=side*Tau*turns/span;
            return new KitePath{kind=KitePath.Kind.Circle,start=start,span=span,from=new Vector3(6*Unit(key,8)-3,high,6*Unit(key,9)-3),
                leave=Vector3.up*((low-high)/span),radius=radius,rate=rate,angle=outof-rate*span};
        }

        void Approach(Table t,ref Guest g,int i,double start,Vector3 wind)
        {
            var p=g.path.At(start,out var v,out _);
            var d=Down(Post(t,i),t,start+11,wind);
            g.path=KitePath.Glide(start,11,p,v,d.At(d.start,out var w,out _),w);
            g.stage=3;
        }

        KitePath Down(Vector3 spot,Table t,double start,Vector3 wind)
        {
            spot-=wind*(.6f*KitePath.Steps);
            spot.y=Floor(t,spot);
            return new KitePath{kind=KitePath.Kind.Land,start=start,span=KitePath.Final+KitePath.Steps,to=spot,arrive=wind};
        }

        // The open wing reaches 2.26 m from the pivot. Keep room to
        // spread it even when walking, since a fright can come at any step.
        static float WingRoom(float scale) => 2.3f*scale/FaunaField.TurnRadius;

        bool Off(Table t,ref Guest g,double start,Vector3 way,int stage,bool late=false)
        {
            if(!late && start<g.retry) return false;
            // Try either side of the preferred heading through the run and
            // first low beats. A late arrival reconstructs a past departure.
            float run=-Liftoff(2.7f).back;
            for(int i=0;i<12;i++)
            {
                int step=(i%2==0?1:-1)*((i+1)/2);
                var heading=Way(Atan2(way.x,way.z)+step*PI/6);
                if(!late && !game.Fauna.ClearRun(t.east+g.at.x,t.north+g.at.z,
                    new Vector2(heading.x,heading.z)*run,WingRoom(birds[g.bird].scale),g.at.y)) continue;
                g.path=new KitePath{kind=KitePath.Kind.Rise,start=start,span=KitePath.Lift,from=g.at,arrive=heading};
                g.stage=stage;
                return true;
            }
            g.retry=start+.5;
            return false;
        }

        void Leave(Table t,ref Guest g)
        {
            double start=g.path.End;
            var p=g.path.At(start,out var v,out _);
            ref var b=ref birds[g.bird];
            var far=Sky(ref b,start+90,out _,out _)+Shift(t,b.colony);
            float span=Max(45,(far-p).magnitude/(1.1f*Cruise));
            var to=Sky(ref b,start+span,out var w,out _)+Shift(t,b.colony);
            g.path=KitePath.Glide(start,span,p,v,to,w);
            Clear(ref g.path,new LifeSite{East=t.east,North=t.north});
            g.back=start+span;
            g.stage=7;
        }

        // Everything on the ground goes up at once, away from what came.
        void Flush(Table t,ref Guest g,int i,double now,Vector3 threat,Vector3 wind)
        {
            uint key=birds[g.bird].id^t.id;
            int side=birds[g.bird].side;
            if(g.stage==5)
            {
                var away=Flat(g.at-threat).normalized;
                Off(t,ref g,now,wind*.7f+away+Way(i*2.4f)*.3f,10);
                return;
            }
            var p=g.path.At(now,out var v,out _);
            float radius=30+4*(i%5),high=Max(p.y+9,t.ground+27+5*(i%6));
            float into=Tangent(p,0,Vector3.zero,radius,side),pace=side*Cruise/radius;
            var c=new KitePath{kind=KitePath.Kind.Circle,start=now+7+Unit(key,12),span=Tau/Abs(pace),from=Vector3.up*high,radius=radius,rate=pace,angle=into};
            var to=c.At(c.start,out var w,out _);
            g.path=KitePath.Glide(now,(float)(c.start-now),p,v,to,w);
            g.stage=11;
            g.wait=into;
        }

        // On its feet: walk to the food, hop back from a stronger one, wait, look up.
        void Walk(FaunaField field,Table t,ref Guest g,int i,double now,float dt,ref FaunaContact p)
        {
            bool eats=Eats(t,i,now),full=now>g.go-85;
            var goal=Place(t,i,now);
            var way=Flat(goal-g.at);
            float far=way.magnitude,facing=Atan2(-g.at.x,-g.at.z);
            p.Speed=0;
            if(g.hop>0)
            {
                // One bound with the wings half open.
                g.hop=Max(0,g.hop-dt/.46f);
                float s=1-g.hop;
                g.at=Vector3.Lerp(g.hopFrom,g.hopTo,s);
                float arc=.30f*4*s*(1-s);
                g.at.y=Lerp(g.hopFrom.y,g.hopTo.y,s)+arc;
                p.Leap=s is >.08f and <.88f?1:0;
                p.Clearance=arc;
                p.Air=new Vector4(.22f*Sin(PI*s),.4f,0,.4f);
                g.phase+=dt*Tau*1.6f;
                g.pause=.30f+.5f*Unit(birds[g.bird].id,(uint)(now*3));
                g.walks=false;
                goto turn;
            }
            g.pause-=dt;
            bool back=!eats && Flat(g.at).sqrMagnitude<2.2f*2.2f;
            // The young cannot keep still.
            bool restless=!eats && !full && g.alarm<.3f && g.pause<-3-7*Unit(birds[g.bird].id,(uint)(now/7)) && birds[g.bird].age<9;
            if((back && far>.5f || restless) && g.pause<=0)
            {
                var step=restless&&!back?Way(g.heading+(Unit(birds[g.bird].id,(uint)(now/5))<.5f?1.3f:-1.3f))*.45f:Vector3.ClampMagnitude(way,1.05f);
                if(field.ClearRun(t.east+g.at.x,t.north+g.at.z,new Vector2(step.x,step.z),WingRoom(p.Scale),g.at.y))
                {
                    g.hopFrom=g.at; g.hopTo=g.at+step; g.hopTo.y=Floor(t,g.hopTo); g.hop=1;
                }
            }
            else if(g.alarm<.6f && !back && far>(g.walks?.06f:.45f))
            {
                float pace=Min(.62f,.25f+far);
                facing=Atan2(way.x,way.z);
                var step=Way(facing)*Min(far,pace*dt);
                if(Abs(Mathf.DeltaAngle(g.heading*Rad2Deg,facing*Rad2Deg))<50 &&
                    field.ClearRun(t.east+g.at.x,t.north+g.at.z,new Vector2(step.x,step.z),WingRoom(p.Scale),g.at.y))
                {
                    g.at+=step;
                    p.Speed=pace;
                    g.phase+=dt*Tau*pace/FlightMotion.Stride;
                }
                g.walks=true;
            }
            else g.walks=false;
            g.at.y=Floor(t,g.at);
            p.Leap=p.Clearance=0;
            p.Air=default;
            bool feeds=eats && far<.5f && g.alarm<.5f;
            bool alone=feeds && t.turns[(int)Math.Floor((now-t.opened)/Slice)]==1<<i;
            p.Graze=feeds?1:0;
            p.Act=alone?FaunaAct.Guard:feeds?FaunaAct.Graze:full && !g.walks?FaunaAct.Perch:FaunaAct.Stand;
            turn:
            g.heading+=Clamp(Mathf.DeltaAngle(g.heading*Rad2Deg,facing*Rad2Deg)*Deg2Rad,-2.6f*dt,2.6f*dt);
        }

        internal void Tick(FaunaField field,double east,double north,float height,Quaternion inverse,double eyeX,double eyeZ,float dt,bool draw,FaunaModels models)
        {
            Shown=0;
            if(FaunaBuild.All[FaunaKinds.Galekite]==null) return;
            if(world!=World || seed!=Seed(World) || terrain!=ReliefMap.Revision) { Clear(); world=World; seed=Seed(World); terrain=ReliefMap.Revision; }
            double now=LifeClock.Now;
            for(int i=colonyCount-1;i>=0;i--)
                if(colonies[i].placed && Time.unscaledTime-colonies[i].report>2) Disband(i);
            if(draw) targets=0;
            if(dt>0) Survey(eyeX,eyeZ);
            if(dt>0) Lookout(field,now,dt);
            // New birds join over a few frames, because reading the land for them takes time.
            int plans=4;
            var eye=game.eyes.transform.position;
            float g=Orbit.GravityAt(height),lowest=60;
            var upright=inverse*Vector3.up;
            var hull=game.Local.Velocity;
            bool moving=hull.sqrMagnitude>4;
            if(draw) GeometryUtility.CalculateFrustumPlanes(game.eyes,planes);
            int hail=-1;
            FaunaCue cueing=default;
            Vector3 hailing=default;
            int within=0;
            for(int i=0;i<Count;i++)
            {
                ref var b=ref birds[i];
                if(b.table!=0) continue;
                bool due=!b.ready || b.here.slot!=(long)Math.Floor((now+b.offset)/Slot);
                Vector3 velocity;
                float turn;
                bool late=due && plans--<=0;
                if(late && !b.ready) continue;
                // A circle can run on for a frame until its turn comes.
                var at=late?b.stay.At(now,out velocity,out turn):Sky(ref b,now,out velocity,out turn);
                ref var site=ref colonies[b.colony].site;
                var here=new Vector3((float)(site.East+at.x-east),at.y-height,(float)(site.North+at.z-north));
                Dodge(ref b.dodge,here,hull,moving,dt);
                here+=b.dodge;
                float near=(inverse*here-eye).magnitude;
                if(near>Sight || !draw) b.met=1;
                if(near>Sight) continue;
                bool sits=now>=b.stay.start && b.here.home;
                if(near<reach) within++;
                if(near is >60 and <420 && !sits && (hail<0 || Unit(b.id,(uint)(now/9))<.4f)) { hail=i; hailing=inverse*here; }
                if(!sits && at.y-lowest<0 && near<400)
                {
                    float over=at.y-Land(site.East+at.x,site.North+at.z);
                    if(over<lowest) { lowest=over; cueing=new FaunaCue{Kind=FaunaCueKind.Kite,East=site.East+at.x,North=site.North+at.z,Height=over,Loud=1,Id=b.id}; }
                }
                if(!draw || near>reach || Shown>=Drawn) continue;
                var p=Contact(in b,velocity,turn,g);
                float beat=Repeat((float)((now+b.offset*7)%53),53);
                bool leaving=b.past.home && now<b.glide.start+9,landing=b.here.home && now>b.glide.End-5 && !sits;
                p.Air.y=leaving?1:landing?1:beat<3.6f && now<b.stay.start?.8f*Rise(0,.5f,beat)*Rise(3.6f,2.8f,beat):0;
                if(landing) p.Air.w=.7f*Rise(4,1,(float)(b.glide.End-now));
                p.Phase=(float)((now*1.1+Unit(b.id,8))%1)*Tau;
                if(sits)
                {
                    p.Act=FaunaAct.Perch; p.Leap=p.Clearance=p.Speed=0; p.Air=default;
                    var ahead=Ahead(in b);
                    p.Forward=ahead; p.Direction=new Vector2(ahead.x,ahead.z);
                    if(near<300 && TryFloor(site.East+at.x,site.North+at.z,out float floor)) here.y=floor-height;
                }
                Show(ref b,ref p,here,near,inverse,upright,models);
            }
            for(int k=0;k<Tables;k++) if(tables[k].id!=0) Attend(tables[k],field,now,dt,draw,east,north,height,inverse,upright,eye,g,hull,moving,models,ref lowest,ref cueing);
            // More than a frame can hold: draw the sky in a little, slowly.
            if(dt>0) reach=Clamp(reach+(within>Drawn-4?-60:within<Drawn-8?25:0)*dt,400,Sight);
            if(dt>0 && (cue-=dt)<=0 && cueing.Id!=0) { field.Hear(in cueing); cue=1; }
            if(dt>0) Speak(hail,hailing,dt);
        }

        // Bodies that a kite could find, and the hour at which each one fell.
        void Lookout(FaunaField field,double now,float dt)
        {
            for(int i=0;i<field.CarcassCount;i++)
            {
                ref readonly var body=ref field.Carcass(i);
                if(body.Species==FaunaKinds.Galekite) continue;
                double died=0;
                for(int k=0;k<deathCount && died==0;k++) if(deaths[k].id==body.Id) died=deaths[k].died;
                if(died==0)
                {
                    died=body.Fell>0?body.Fell:now-body.DeathTime;
                    if(deathCount==deaths.Length) { Array.Copy(deaths,1,deaths,0,deathCount-1); deathCount--; }
                    deaths[deathCount++]=(body.Id,died);
                }
                bool laid=false;
                Table spare=null;
                foreach(var t in tables) { laid|=t.id==body.Id; if(t.id==0) spare??=t; }
                if(laid || spare==null || Count==0 || now-died>2400) continue;
                bool ready=true;
                for(int k=0;k<Count && ready;k++) ready=birds[k].ready;
                if(ready) Lay(spare,in body,died);
            }
            foreach(var t in tables)
            {
                if(t.id==0) continue;
                bool over=true;
                for(int i=0;i<t.count;i++) over&=t.guests[i].stage==9;
                if(!over && Far(t.east-field.EyeEast,t.north-field.EyeNorth)<9000) continue;
                for(int i=0;i<t.count;i++) birds[t.guests[i].bird].table=0;
                // Nothing is left worth coming back for.
                if(over) for(int k=0;k<deathCount;k++) if(deaths[k].id==t.id) deaths[k].died=-1e9;
                t.id=0; t.count=0;
            }
        }

        void Attend(Table t,FaunaField field,double now,float dt,bool draw,double east,double north,float height,Quaternion inverse,Vector3 upright,Vector3 eye,float g,Vector3 hull,bool moving,FaunaModels models,ref float lowest,ref FaunaCue cueing)
        {
            var origin=new Vector3((float)(t.east-east),0,(float)(t.north-north));
            float person=field.Nearest(t.east,t.north,t.ground,false,out var walker),hunter=field.Nearest(t.east,t.north,t.ground,true,out var stalker);
            // A stalker is judged by each bird from where it stands, a person by the crowd.
            bool fled=person<25;
            if(dt>0) t.calm=fled || hunter<11?0:t.calm+dt;
            var wind=Upwind;
            for(int i=0;i<t.count;i++)
            {
                ref var q=ref t.guests[i];
                if(q.stage==9) continue;
                if(dt>0)
                {
                    bool low=q.stage==5 || q.stage is 3 or 4 && now<q.path.End-1.3f;
                    bool hunted=hunter<9 && (stalker-Flat(q.stage==5?q.at:Vector3.zero)).sqrMagnitude<8*8;
                    if(low && (fled && t.seen>.25f*(i%5) || hunted)) Flush(t,ref q,i,now,hunted?stalker:walker,wind);
                    else if(q.stage==4)
                    {
                        // Wave off before the feet touch down or run out into a wall.
                        var spot=q.path.to;
                        var run=q.path.At(q.path.End,out _,out _)-spot;
                        if(!field.ClearRun(t.east+spot.x,t.north+spot.z,new Vector2(run.x,run.z),WingRoom(birds[q.bird].scale),spot.y))
                            Flush(t,ref q,i,now,default,wind);
                    }
                    for(int n=0;n<4;n++)
                    {
                        if(q.stage is 10 or 11)
                        {
                            if(now<q.path.End) break;
                            if(q.stage==10) { Flush(t,ref q,i,now,walker,wind); continue; }
                            var p0=q.path.to; uint key=birds[q.bird].id^t.id;
                            float radius=30+4*(i%5),pace=birds[q.bird].side*Cruise/radius;
                            q.path=new KitePath{kind=KitePath.Kind.Circle,start=q.path.End,span=Tau/Abs(pace),from=Vector3.up*p0.y,radius=radius,rate=pace,angle=q.wait};
                            q.stage=8;
                            continue;
                        }
                        if(!Next(t,ref q,i,now)) break;
                    }
                }
                if(q.stage==9) continue; // Back on its lift. The sky draws it from the next frame
                ref var b=ref birds[q.bird];
                Vector3 at,velocity;
                float turn;
                if(q.stage==0) at=Sky(ref b,now,out velocity,out turn)+Shift(t,b.colony);
                else if(q.stage==5) (at,velocity,turn)=(q.at,default,0);
                else at=q.path.At(now,out velocity,out turn);
                var p=Contact(in b,velocity,turn,g);
                float near;
                if(q.stage==5)
                {
                    float wary=person<60 || hunter<22?1:0;
                    q.alarm=MoveTowards(q.alarm,wary*(person<34?1:.55f),dt*2.5f);
                    if(dt>0) Walk(field,t,ref q,i,now,dt,ref p);
                    p.Act=p.Act==FaunaAct.Free?FaunaAct.Stand:p.Act;
                    at=q.at;
                    p.Vigilance=q.alarm;
                    var from=person<60?walker:stalker;
                    p.Focus=q.alarm>.1f?new Vector2(from.x-at.x,from.z-at.z):default;
                    p.Soles.x=.16f*t.size;
                    var ahead=Way(q.heading);
                    p.Forward=ahead; p.Direction=new Vector2(ahead.x,ahead.z);
                    p.Phase=q.phase=Repeat(q.phase,Tau);
                }
                else
                {
                    var here0=at+origin-Vector3.up*height;
                    Dodge(ref b.dodge,here0,hull,moving && q.stage<4,dt);
                    if(q.stage!=4) at+=b.dodge;
                    if(q.path.kind is KitePath.Kind.Land or KitePath.Kind.Rise && q.stage!=0)
                    {
                        float s=(float)(now-q.path.start);
                        var l=q.path.kind==KitePath.Kind.Land?Touchdown(KitePath.Final-s):Liftoff(s);
                        p.Air=l.air; p.Leap=l.down?0:1; p.Clearance=l.rise; p.Speed=l.speed;
                        p.Forward=q.path.arrive; p.Direction=new Vector2(p.Forward.x,p.Forward.z);
                        q.phase+=l.rate*dt;
                        if(l.down) at.y=Floor(t,at);
                    }
                    else
                    {
                        // It falls out of the sky with its wings drawn in, and beats to climb.
                        float dive=q.stage==1?Rise(4,9,(float)(now-q.path.start))*Rise(6,14,(float)(q.path.End-now)):0;
                        p.Air.x=1-.42f*dive;
                        p.Air.y=q.stage==11 || q.stage==7 && now<q.path.start+26?.9f:0;
                        q.phase+=dt*Lerp(.4f,Tau*1.12f,p.Air.y);
                    }
                    p.Phase=q.phase=Repeat(q.phase,Tau);
                    q.heading=Atan2(p.Forward.x,p.Forward.z);
                    float over=at.y-t.ground;
                    if(over<lowest && over>1) { lowest=over; cueing=new FaunaCue{Kind=FaunaCueKind.Kite,East=t.east+at.x,North=t.north+at.z,Height=over,Loud=1,Id=b.id}; }
                }
                var here=at+origin-Vector3.up*height;
                near=(inverse*here-eye).magnitude;
                if(near>Sight || !draw) b.met=1;
                if(near<Sight && draw && Shown<Drawn) Show(ref b,ref p,here,near,inverse,upright,models);
            }
            t.seen=fled?t.seen+dt:0;
        }

        FaunaContact Contact(in Bird b,Vector3 velocity,float turn,float gravity)
        {
            float speed=velocity.magnitude;
            var flat=Flat(velocity);
            var ahead=flat.sqrMagnitude>.01f?flat.normalized:Vector3.forward;
            return new FaunaContact
            {
                Id=b.id,Species=FaunaKinds.Galekite,Seat=(byte)b.seat,Scale=b.scale,Speed=speed,TurnRate=turn,Leap=1,Clearance=99,Act=FaunaAct.Soar,
                Forward=ahead,Direction=new Vector2(ahead.x,ahead.z),Travel=Vector2.up,AgeYears=b.age,LifespanYears=24,Maturity=Clamp01(b.age/3),
                Male=(b.id&1)==0,Rank=b.seat,
                Air=new Vector4(1,0,Lean(flat.magnitude,turn,gravity),Clamp(Atan2(velocity.y,Max(1,flat.magnitude)),-.7f,.5f)+.04f)
            };
        }

        // A level turn needs exactly this much bank.
        internal static float Lean(float speed,float turn,float gravity) => Clamp(Atan(speed*turn/gravity),-1.15f,1.15f);

        // Give way to a ship that is under power.
        static void Dodge(ref Vector3 dodge,Vector3 here,Vector3 hull,bool moving,float dt)
        {
            if(dt<=0 || dodge==default && !moving) return;
            var goal=Vector3.zero;
            if(moving)
            {
                float near=here.magnitude;
                if(near<75)
                {
                    var away=here-hull*Clamp(Vector3.Dot(here,hull)/hull.sqrMagnitude,0,2.5f);
                    away.y=Max(away.y,.3f*Abs(away.y)+2);
                    goal=away.normalized*Max(0,75-near);
                }
            }
            dodge=Vector3.MoveTowards(dodge,goal,dt*(goal==default?3:14));
            if(goal==default && dodge.sqrMagnitude<.0001f) dodge=default;
        }

        void Show(ref Bird b,ref FaunaContact p,Vector3 here,float near,Quaternion inverse,Vector3 upright,FaunaModels models)
        {
            p.Position=inverse*here;
            if(!GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position,Vector3.one*(6*p.Scale)))) { b.met=1; return; }
            // Nothing may appear in the middle of the sky. A new bird waits until nobody
            // looks its way, or grows out of the haze where it is a speck.
            if(b.met<1)
            {
                if(near<700 && b.met==0) return;
                b.met=Min(1,b.met+Time.deltaTime*.4f);
                p.Scale*=Max(.05f,b.met);
            }
            p.Forward=inverse*p.Forward;
            p.Normal=p.Up=upright;
            // A bird near the limit of sight is a few pixels wide. Let it grow a
            // little as it recedes, so that its outline holds instead of blinking.
            p.Scale*=1+1.25f*Rise(250,1250,near);
            // The eye cannot follow a wing at half a kilometre, so it is posed less often.
            float every=near<140?0:near<320?1/20f:near<650?1/10f:1/6f,clock=Time.time;
            if(every>0 && clock-b.shown<every && clock>=b.shown) clock=b.shown;
            else b.shown=clock;
            if(colonies[b.colony].placed)
                target[targets++]=(colonies[b.colony].key,p.Position+upright*(p.Leap>0?0:.32f*p.Scale),p.Scale);
            models.Draw(in p,near<60 && Shown<14,clock);
            Shown++;
        }

        // One falling call when he comes under the cliff, then seldom.
        void Speak(int bird,Vector3 at,float dt)
        {
            if((quiet-=dt)>0 || bird<0 || game.Settings==null || game.Settings.nature<=0) return;
            if(!voice)
            {
                call=Resources.Load<AudioClip>("Fauna/GalekiteCall");
                if(!call || !game.weather) { quiet=60; return; }
                var child=new GameObject("Kite");
                child.transform.SetParent(game.weather.transform,false);
                voice=child.AddComponent<AudioSource>();
                voice.playOnAwake=false; voice.spatialBlend=1; voice.dopplerLevel=0;
                voice.rolloffMode=AudioRolloffMode.Linear; voice.minDistance=60; voice.maxDistance=460;
            }
            quiet=240+120*Unit(birds[bird].id,(uint)(LifeClock.Now/11));
            voice.transform.position=at;
            voice.pitch=.94f+.12f*Unit(birds[bird].id,13);
            float open=game.weather.StormSound?.Exposure??1;
            voice.volume=game.Settings.nature*game.sounds.Others*.20f*Lerp(.05f,1,open)*Hearing.Level(game.weather.LocalAir.Density);
            voice.clip=call;
            voice.Play();
        }

        // For the checks: where one bird is, and how it leans, at any time.
        internal Vector3 Probe(int bird,double now,out Vector3 velocity,out float turn)
        {
            ref var b=ref birds[bird];
            return Sky(ref b,now,out velocity,out turn);
        }
        internal bool Settled { get { for(int i=0;i<Count;i++) if(!birds[i].ready) return false; return true; } }
        internal void Census(out int above,out int ground,out int eating)
        {
            above=ground=eating=0;
            foreach(var t in tables)
                if(t.id!=0) for(int i=0;i<t.count;i++)
                {
                    ref var g=ref t.guests[i];
                    if(g.stage is 2 or 3 or 4 or 8 or 10 or 11) above++;
                    if(g.stage!=5) continue;
                    ground++;
                    if(Eats(t,i,LifeClock.Now)) eating++;
                }
        }
        internal string Leg(int bird,double now) { ref var b=ref birds[bird]; var g=now<b.stay.start?b.glide:b.stay; return $"{g.kind} {now-g.start:F1} of {g.span:F1} s, {Flat(g.to-g.from).magnitude:F0} m, hump {g.hump:F0}"; }
        internal string Whereabouts(uint body) { string s=""; foreach(var t in tables) if(t.id==body) for(int i=0;i<t.count;i++) { ref var g=ref t.guests[i]; var p=g.stage is 0 or 5 or 9?g.at:g.path.At(LifeClock.Now,out _,out _); s+=$" {g.stage}:({p.x:F0},{p.y-t.ground:F0},{p.z:F0})"; } return s; }
        internal string Laid() { string s=""; foreach(var t in tables) s+=$" [{t.id:X} x{t.count}, dead {LifeClock.Now-t.died:F0} s]"; return s; }
        internal LifeSite Origin(int bird) => colonies[birds[bird].colony].site;
        internal bool Roosts(int bird) => birds[bird].here.home || birds[bird].past.home;
    }

    public sealed partial class FaunaField
    {
        KiteField kites;
        internal KiteField Kites => kites??=new KiteField(game);
        internal double EyeEast => eyeX;
        internal double EyeNorth => eyeZ;

        partial void TickKites(float dt,bool draw) => Kites.Tick(this,east,north,height,inverse,eyeX,eyeZ,dt,draw,models);
        partial void ClearKites() => kites?.Clear();

        // The nearest person on foot, or the nearest hunter, and where it is from a place.
        internal float Nearest(double x,double z,float ground,bool hunters,out Vector3 where)
        {
            var place=Relative(x,z,ground);
            Vector3 best=default;
            float near=float.PositiveInfinity;
            void Try(Vector3 other)
            {
                var d=other-place;
                float far=d.sqrMagnitude;
                if(far<near) (near,best)=(far,d);
            }
            if(hunters)
            {
                for(int i=0;i<Count;i++) if(animals[i].pose.Predator) Try(Relative(animals[i].pose.East,animals[i].pose.North,animals[i].ground));
            }
            else
            {
                if(walking) Try(pilot);
                for(int i=0;i<visitors;i++) if(observers[i].walking) Try(observers[i].feet);
                if(avoid>0) Try(Vector3.zero);
            }
            where=best;
            return Mathf.Sqrt(near);
        }
    }
}
