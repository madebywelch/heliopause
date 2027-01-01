using System;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Towns of Stonepips. The seed says where every hole is, and the clock says
    // who sits at which one, so everyone who comes sees the same town at the same
    // work and nothing has to be kept. Only an alarm takes the animals out of
    // that timetable. When it is over they fall back into it, one by one.
    internal sealed partial class ColonyField
    {
        internal const int Towns=2,Most=60,MostHoles=60;
        internal const float Seen=140;
        internal const float Bolt=15,Rouse=40;
        const float Away=170,Calm=46,Life=.25f,Dive=.28f,Peep=.40f,Haunch=.52f,Dart=3.1f,Sprint=4.8f;

        internal enum Mode : byte { Timetable,Bolting,Under,Upright,Nose,Returning }
        internal enum Work : byte { Forage,Stand,Watch,Under }

        internal struct Pip
        {
            public byte burrow,litter; // Litter is a place in the row at the hole, from 1. Grown animals have none
            public float bold,length,phase,scale;
            // The present leg of its timetable.
            public int bout;
            public Vector2 from,to;
            public Work was,does;
            public float roll;
            // Where it is, in metres from the middle of the town.
            public Vector2 at;
            public float y,heading,sink,rise,stride;
            public bool moves;
            public Mode mode;
            public float wait;
            public int hole;
            public Vector2 slip; // Left over when it rejoined the timetable, and dying away
        }

        internal sealed class Town
        {
            public uint key;
            public bool placed;
            public float heading,report;
            public double east,north;
            public int burrows,holes,pips;
            public readonly Vector2[] hole=new Vector2[MostHoles];
            public readonly float[] height=new float[MostHoles];
            public readonly byte[] owner=new byte[MostHoles],first=new byte[13];
            public readonly Matrix4x4[] mounds=new Matrix4x4[MostHoles];
            public readonly bool[] lost=new bool[MostHoles]; // Somebody dug it away
            public SunClock sun;
            public readonly Pip[] pip=new Pip[Most];
            public float reach;
            public bool sky,ground; // What it is afraid of now
            public double quake; // Until then the ground shakes and nobody stops to look
            public double since,last,nose; // When fear began, when it last had cause, when the next nose may show
            public Vector2 danger;
            public bool pups,shut; // Litters are out, or the frost keeps everybody in
            public LifeSeason season;
            public readonly float[] gut=new float[13]; // Dry grams of root that each burrow has eaten and not yet left
        }

        struct Threat { public Vector2 at; public bool sky; }

        readonly Expedition game;
        readonly FaunaField field;
        readonly Town[] towns={new(),new()};
        readonly Matrix4x4[] shown=new Matrix4x4[MostHoles],stopped=new Matrix4x4[MostHoles];
        readonly Threat[] threats=new Threat[12];
        readonly Vector4[] planes=new Vector4[6];
        readonly Plane[] frustum=new Plane[6];
        LifeSite? fixture;
        int active,threatened,world=-1;
        uint seed;
        int terrain;
        float survey;
        int felt;
        Mesh mound,plug;
        Material soil,hide;
        RenderParams render;
        AudioSource voice;
        AudioLowPassFilter muffle;
        AudioClip[] falling,chirps;
        readonly System.Random random=new(911);
        float quiet,chirpAt,loud;
        int chirpsLeft,lastTake=-1;
        Vector3 caller;

        internal int Count => active;
        internal Town this[int index] => towns[index];
        internal int Drawn { get; private set; }
        internal int Calls { get; private set; }

        internal ColonyField(Expedition game,FaunaField field) => (this.game,this.field)=(game,field);

        // A town at a place of our own choosing, for a test or a picture.
        internal void Settle(LifeSite site) { fixture=site; survey=0; }

        internal static float Roll(uint key,uint a,uint b=0) => Herd.Vigilance(unchecked(key*747796405u+a*2891336453u+b*277803737u+0x5bd1e995u));
        static Vector2 Bearing(float angle) => new(Sin(angle),Cos(angle));

        internal void Clear()
        {
            active=0;
            world=-1;
            survey=0;
            fixture=null;
            dug.Clear();
            ClearCellars();
            Silence();
            warnings.Clear();
            indoorCaller=null;
            indoor?.Cancel();
            if(homeSeal) Object.Destroy(homeSeal);
            if(mound) Object.Destroy(mound);
            if(plug) Object.Destroy(plug);
            if(soil) Object.Destroy(soil);
            if(voice) Object.Destroy(voice.gameObject);
            mound=plug=null; soil=null; voice=null;
        }

        void Silence() { if(voice) voice.Stop(); chirpsLeft=0; }

        // --- Where the towns are ---

        void Survey(double x,double z)
        {
            for(int i=active-1;i>=0;i--)
                if(Far(towns[i],x,z)>Away) { (towns[i],towns[active-1])=(towns[active-1],towns[i]); active--; }
            if(active==Towns) return;
            if(fixture is {} own) { Found(own,0x7fu,x,z); return; }
            Span<LifeSite> sites=stackalloc LifeSite[16];
            uint before=uint.MaxValue;
            // A town near the edge of a square belongs to the next one.
            for(int k=0;k<4;k++)
            {
                uint deme=LifeAtlas.DemeAt(x+(k&1)*2*Seen-Seen,z+(k>>1)*2*Seen-Seen);
                if(deme==before || !LifeAtlas.Ready(deme)) continue;
                before=deme;
                int n=LifeAtlas.Colonies(deme,sites);
                for(int i=0;i<n && active<Towns;i++) Found(sites[i],deme|(uint)(96+i),x,z);
            }
        }

        static float Far(Town t,double x,double z) => (float)Math.Sqrt((t.east-x)*(t.east-x)+(t.north-z)*(t.north-z))-t.reach;

        static bool Dry(double e,double n,out float y,out Vector3 up)
        {
            up=Vector3.up;
            const float span=.5f;
            if(!TryFloor(e,n,out y) || y+OpenOcean.Draft<Waterline(e,n)+.5f || OverlapsRock(e,n,.35f) || FaunaField.LooseStone(e,n,.35f) ||
                !TryFloor(e-span,n,out float l) || !TryFloor(e+span,n,out float r) || !TryFloor(e,n-span,out float b) || !TryFloor(e,n+span,out float f)) return false;
            up=new Vector3(l-r,2*span,b-f).normalized;
            return up.y>.88f;
        }

        void Found(in LifeSite site,uint key,double x,double z,bool placed=false)
        {
            for(int i=0;i<active;i++) if(towns[i].key==key) return;
            var t=towns[active];
            t.key=key;
            t.placed=placed;
            t.heading=placed?site.Heading:0;
            t.east=site.East;
            t.north=site.North;
            // Half a hectare to a hectare, by its own roll.
            float radius=Sqrt(Lerp(5000,10000,Roll(key,1))/PI);
            t.reach=radius;
            if(Far(t,x,z)>Away-14) return;
            // Wait until all of its ground has been laid out.
            for(int i=0;i<4;i++) if(!TryFloor(t.east+(i&1)*2*radius-radius,t.north+(i>>1)*2*radius-radius,out _)) return;
            t.holes=0;
            t.burrows=0;
            int wanted=5+(int)(8*Roll(key,2));
            for(int b=0;b<wanted;b++)
            {
                Vector2 heart=default;
                bool good=false;
                for(uint trial=0;trial<14 && !good;trial++)
                {
                    heart=placed && b==0?Vector2.zero:Bearing(t.heading+Tau*Roll(key,10+(uint)b,trial))*(.82f*radius*Sqrt(Roll(key,40+(uint)b,trial)));
                    good=Dry(t.east+heart.x,t.north+heart.y,out _,out _);
                    for(int o=0;o<t.holes && good;o++) good=(t.hole[o]-heart).sqrMagnitude>8*8;
                }
                if(!good) continue;
                t.first[t.burrows]=(byte)t.holes;
                int doors=3+(int)(3*Roll(key,70+(uint)b));
                for(int d=0,trial=0;d<doors && trial<12 && t.holes<MostHoles;trial++)
                {
                    var at=d==0 && trial==0?heart:heart+Bearing(t.heading+Tau*Roll(key,90+(uint)b,(uint)trial))*(1.8f+3.6f*Roll(key,120+(uint)b,(uint)trial));
                    if(!Dry(t.east+at.x,t.north+at.y,out float y,out var up)) continue;
                    bool apart=true;
                    for(int o=t.first[t.burrows];o<t.holes && apart;o++) apart=(t.hole[o]-at).sqrMagnitude>1.5f*1.5f;
                    if(!apart) continue;
                    int h=t.holes++;
                    t.hole[h]=at;
                    t.height[h]=y;
                    t.owner[h]=(byte)t.burrows;
                    // Spoil lies on the downhill side.
                    var down=new Vector3(up.x,0,up.z);
                    if(down.sqrMagnitude<.0004f) { var any=Bearing(Tau*Roll(key,150,(uint)h)); down=new Vector3(any.x,0,any.y); }
                    t.mounds[h]=Matrix4x4.TRS(new Vector3(at.x,y,at.y),Quaternion.LookRotation(Vector3.ProjectOnPlane(down,up),up),Vector3.one*(.85f+.35f*Roll(key,170,(uint)h)));
                    d++;
                }
                if(t.holes>t.first[t.burrows]) t.burrows++;
            }
            if(t.burrows==0 || placed && t.burrows<5) return;
            t.first[t.burrows]=(byte)t.holes;
            t.season=LifeClock.Season(key,LifeClock.Now,out _);
            Array.Clear(t.gut,0,t.gut.Length);
            t.pups=t.season is LifeSeason.Birth or LifeSeason.Plenty;
            int grown=Min(48,Max(15,(int)(t.burrows*Lerp(2.6f,5,Roll(key,3)))));
            t.pips=0;
            for(int i=0;i<grown;i++)
            {
                uint id=(uint)i;
                t.pip[t.pips++]=new Pip {
                    burrow=(byte)(i%t.burrows),bold=Roll(key,200,id),length=17+9*Roll(key,201,id),phase=Roll(key,202,id),
                    scale=Life*Lerp(.90f,1.10f,Roll(key,203,id)),bout=int.MinValue,roll=Roll(key,204,id)
                };
            }
            // Six in a row at one hole in three.
            for(int b=0;b<t.burrows && t.pups;b+=3)
            for(int k=0;k<6 && t.pips<Most;k++)
                t.pip[t.pips++]=new Pip {
                    burrow=(byte)b,litter=(byte)(k+1),bold=Roll(key,210+(uint)b,(uint)k),length=17,phase=Roll(key,220,(uint)b),
                    scale=Life*.46f*Lerp(.92f,1.08f,Roll(key,211+(uint)b,(uint)k)),bout=int.MinValue,roll=Roll(key,212+(uint)b,(uint)k)
                };
            (t.sky,t.ground,t.since,t.last,t.nose,t.quake)=(false,false,0,-1e9,0,-1e9);
            t.sun=SunClock.At(t.east,t.north,t.height[0],LifeClock.Now);
            Undermine(t);
            active++;
        }

        // --- Day and night ---

        // They are home before the sun is gone and come out when it has warmed the
        // mounds. The shy ones go first, the lookouts last. A litter keeps together.
        static float Early(Town t,in Pip p) => p.litter>0 ? 2400+600*Roll(t.key,330,p.burrow) : 300+2100*(1-p.bold);
        static float Late(Town t,in Pip p) => p.litter>0 ? 1800+900*Roll(t.key,331,p.burrow) : 180+1500*(1-p.bold);
        internal static bool Abed(Town t,in Pip p,double when) => t.shut || !t.sun.Out(when,Late(t,in p),Early(t,in p));

        // When the last one is in, they stop the mouth with earth from below. That
        // keeps the warmth in and the weasels out.
        internal static float Stopped(Town t,int hole,double now)
        {
            float own=600*Roll(t.key,340,(uint)hole);
            return t.sun.Away(now,60+.2f*own,-420-own,90,60);
        }

        // Holes that a tool, a wheel or a hull has taken away. Everybody reads the same ledger.
        static void Undermine(Town t)
        {
            for(int h=0;h<t.holes;h++) t.lost[h]=GroundLedger.Disturbed(t.east+t.hole[h].x,t.north+t.hole[h].y);
        }

        // The nth door of a burrow, or the next one that is still open.
        static int Door(Town t,int burrow,int n)
        {
            int door=t.first[burrow],doors=t.first[burrow+1]-door;
            for(int k=0;k<doors;k++) if(!t.lost[door+(n+k)%doors]) return door+(n+k)%doors;
            return door+n%doors;
        }

        // Digging is felt through the ground by those who sit in it. Steps are
        // seen and heard already, see Watch.
        void Shudder(double now)
        {
            while(Tremor.Next(ref felt,out var beat))
            {
                if(!beat.Digging) continue;
                for(int k=0;k<active;k++)
                {
                    var t=towns[k];
                    var at=new Vector2((float)(beat.East-t.east),(float)(beat.North-t.north));
                    if(at.magnitude>t.reach+beat.Reach+12) continue;
                    Undermine(t);
                    t.danger=at;
                    t.last=now;
                    t.quake=now+6;
                    if(t.ground || t.sky) continue;
                    Alarm(t,false,now);
                    (t.ground,t.since)=(true,now);
                }
            }
        }

        // The nearest opening to a point on the ground.
        internal bool Opening(double e,double n,out bool closed)
        {
            closed=false;
            for(int k=0;k<active;k++)
            {
                var t=towns[k];
                var at=new Vector2((float)(e-t.east),(float)(n-t.north));
                int h=NearestHole(t,at);
                if(t.lost[h] || (t.hole[h]-at).sqrMagnitude>.45f*.45f) continue;
                closed=Stopped(t,h,LifeClock.Now)>.5f;
                return true;
            }
            return false;
        }

        // --- The timetable ---

        // What an animal does in its nth turn, and where. It depends on nothing
        // but the town, the animal and n.
        void Turn(Town t,int i,int n,out Vector2 at,out Work work)
        {
            ref var p=ref t.pip[i];
            uint id=(uint)i,turn=(uint)n;
            int doors=t.first[p.burrow+1]-t.first[p.burrow];
            bool abed=Abed(t,in p,(n-p.phase*64)*p.length);
            if(p.litter>0)
            {
                // The row comes and goes together.
                int hole=Door(t,p.burrow,(int)(doors*Roll(t.key,300,p.burrow)));
                var along=Bearing(Tau*Roll(t.key,301,p.burrow));
                at=t.hole[hole]+along*.34f+new Vector2(along.y,-along.x)*((p.litter-3.5f)*.125f);
                work=abed || (turn+p.burrow)%5==0?Work.Under:Roll(t.key,302+id,turn)<.35f?Work.Forage:Work.Stand;
                if(work==Work.Under) at=t.hole[hole];
                return;
            }
            float roll=Roll(t.key,400+id,turn);
            int home=Door(t,p.burrow,(int)(doors*Roll(t.key,500+id,turn>>1)));
            at=t.hole[home];
            work=Work.Under;
            if(abed || roll<.13f) return;
            if((i*7+(n%12+12))%12==0)
            {
                at+=Bearing(Tau*Roll(t.key,600+id,turn))*.30f;
                work=Work.Watch;
                return;
            }
            for(uint trial=0;trial<4;trial++)
            {
                var spot=at+Bearing(Tau*Roll(t.key,700+id,turn*4+trial))*(1.2f+8.8f*Sqrt(Roll(t.key,800+id,turn*4+trial)));
                if(!Dry(t.east+spot.x,t.north+spot.y,out _,out _) || OverlapsRock(t.east+.5f*(spot.x+at.x),t.north+.5f*(spot.y+at.y),.3f)) continue;
                at=spot;
                work=roll<.32f?Work.Stand:Work.Forage;
                return;
            }
        }

        // Out of the hole nose first, across in darts with full stops, then to work.
        void Timetable(Town t,int i,double now)
        {
            ref var p=ref t.pip[i];
            double x=now/p.length+p.phase*64;
            int n=(int)Math.Floor(x);
            float s=(float)(x-n)*p.length;
            if(n!=p.bout)
            {
                if(n==p.bout+1) (p.from,p.was)=(p.to,p.does);
                else Turn(t,i,n-1,out p.from,out p.was);
                Turn(t,i,n,out p.to,out p.does);
                p.bout=n;
            }
            var leg=p.to-p.from;
            float far=leg.magnitude;
            p.moves=false;
            p.sink=0;
            p.rise=0;
            float spare=p.length-1.2f;
            if(p.was==Work.Under)
            {
                if(p.does==Work.Under) { p.at=p.to; p.sink=1; return; }
                // First the eyes, for a while. Then all of it, and a look round.
                float peep=2.6f,look=1.3f;
                const float out_=.45f;
                if(p.litter>0)
                {
                    // The young come up one behind the other, and do not wait to look.
                    float turn=.95f*(p.litter-1);
                    s-=turn;
                    spare-=turn;
                    (peep,look)=(.75f,.1f);
                    if(s<0) { p.at=p.from; p.sink=1; return; }
                }
                if(s<peep+out_+look)
                {
                    p.at=p.from;
                    p.sink=s<.4f?Lerp(1,Peep,s/.4f):s<peep?Peep:Peep*(1-SmoothStep(0,1,(s-peep)/out_));
                    p.rise=1;
                    p.heading=Tau*p.roll+.9f*Sin(s*1.1f+p.roll*9);
                    return;
                }
                s-=peep+out_+look;
                spare-=peep+out_+look;
            }
            else if(p.litter>0 && p.does==Work.Under)
            {
                // And they go down in the same order.
                float turn=.45f*(p.litter-1);
                s-=turn;
                spare-=turn;
                if(s<0) { p.at=p.from; p.rise=p.was==Work.Stand?1:0; return; }
            }
            int darts=Max(1,CeilToInt(far/2.3f));
            float stop=.40f+.45f*Frac(p.roll*13+p.bout*.37f), run=far/darts, sprint=run/Dart*1.25f, cycle=sprint+stop;
            // A long way takes fewer pauses for breath. It must be there before its next turn.
            float haste=Min(1,spare/(darts*cycle));
            (sprint,cycle)=(sprint*haste,cycle*haste);
            int dart=(int)(s/cycle);
            if(far>.05f && dart<darts)
            {
                float u=(s-dart*cycle)/sprint;
                p.at=p.from+leg*((dart+SmoothStep(0,1,u))/darts);
                p.moves=u<1;
                p.heading=Atan2(leg.x,leg.y);
                // It sits up at some stops, and at others only freezes.
                if(!p.moves && Frac(p.roll*7+dart*.61f)>.45f) p.rise=SmoothStep(0,1,Min((s-dart*cycle-sprint)/.14f,((dart+1)*cycle-s)/.14f));
                return;
            }
            s-=far>.05f?darts*cycle:0;
            p.at=p.to;
            if(p.does==Work.Under) { p.sink=Clamp01(s/.3f); return; }
            float settle=SmoothStep(0,1,s/.35f);
            if(p.does==Work.Forage)
            {
                p.heading=(far>.05f?Atan2(leg.x,leg.y):Tau*p.roll)+1.1f*Sin(s*.37f+p.roll*7)*settle;
                // Nose down, then up on its haunches with what it found.
                float bite=Frac(s/BiteSeconds+p.roll*3);
                p.rise=Haunch*SmoothStep(0,1,(bite-.45f)*14)*(1-SmoothStep(0,1,(bite-.92f)*14));
            }
            else
            {
                p.rise=settle;
                // A lookout turns by quarters and holds each one.
                float quarter=s*.23f+p.roll*4;
                p.heading=(far>.05f?Atan2(leg.x,leg.y):Tau*p.roll)+(p.does==Work.Watch?(Floor(quarter)+SmoothStep(0,1,(quarter-Floor(quarter))*9))*1.45f:.5f*Sin(s*.5f))*settle;
            }
        }
        const float Tau=2*PI;
        static float Frac(float x) => x-Floor(x);

        // --- Fear ---

        int NearestHole(Town t,Vector2 at,float scale=.2f)
        {
            int best=0;
            float near=float.MaxValue;
            for(int h=0;h<t.holes;h++)
            {
                if(t.lost[h]) continue;
                float d=(t.hole[h]-at).sqrMagnitude;
                if(d<near && field.ClearRun(t.east+at.x,t.north+at.y,t.hole[h]-at,scale,t.height[h]))
                    (near,best)=(d,h);
            }
            return best;
        }

        internal void Threaten(double e,double n,bool sky)
        {
            if(threatened<threats.Length) threats[threatened++]=new Threat {at=new Vector2((float)(e-anchorE),(float)(n-anchorN)),sky=sky};
        }
        double anchorE,anchorN;

        // Everything in the open that a pip would run from, in metres from this town.
        void Watch(Town t,double shipE,double shipN,float shipY,float power,bool walking,Vector3 pilot)
        {
            threatened=0;
            (anchorE,anchorN)=(t.east,t.north);
            float floor=t.height[0];
            if(power>0 && shipY-floor<80 && Far(t,shipE,shipN)<90) Threaten(shipE,shipN,true);
            if(walking) Threaten(shipE+pilot.x,shipN+pilot.z,false);
            field.Rouse(this,floor);
        }

        void Frighten(Town t,double now)
        {
            bool sky=false,ground=false;
            float nearest=float.MaxValue;
            for(int k=0;k<threatened;k++)
            {
                if(threats[k].sky) { sky=true; continue; }
                if(threats[k].at.sqrMagnitude>(t.reach+Calm+14)*(t.reach+Calm+14)) continue;
                for(int h=0;h<t.holes;h++)
                {
                    float d=(t.hole[h]-threats[k].at).sqrMagnitude;
                    if(d>=nearest) continue;
                    nearest=d;
                    if(d<(t.ground?Calm*Calm:Rouse*Rouse)) { ground=true; t.danger=threats[k].at; }
                }
            }
            if(sky && !t.sky) { Alarm(t,true,now); t.since=now; }
            else if(ground && !t.ground && !t.sky) { Alarm(t,false,now); t.since=now; }
            if(sky || ground) t.last=now;
            // Fear holds for a few seconds after its cause has gone.
            t.sky=sky || t.sky && now-t.last<4;
            t.ground=ground || t.ground && now-t.last<6;
        }

        void Act(Town t,int i,double now,float dt)
        {
            ref var p=ref t.pip[i];
            float close=float.MaxValue;
            for(int k=0;k<threatened;k++) if(!threats[k].sky) close=Min(close,(threats[k].at-p.at).sqrMagnitude);
            bool near=close<Bolt*Bolt || now<t.quake;
            float reaction=.06f+.30f*p.roll+.003f*(t.danger-p.at).magnitude;
            bool aware=now-t.since>reaction;
            switch(p.mode)
            {
                case Mode.Timetable:
                    // Its body comes round a little after its mind.
                    (float faced,float risen,float sunk)=(p.heading,p.rise,p.sink);
                    bool fresh=p.bout==int.MinValue || p.sink>.94f;
                    Timetable(t,i,now);
                    if(!fresh) (p.heading,p.rise)=(Toward(faced,p.heading,dt*13),MoveTowards(risen,p.rise,dt*(risen<=Haunch && p.rise<=Haunch?2.6f:7)));
                    if(p.slip!=Vector2.zero)
                    {
                        p.slip*=Exp(-6*dt);
                        if(p.slip.sqrMagnitude<1e-4f) p.slip=Vector2.zero;
                        p.at+=p.slip;
                    }
                    if(p.litter==0 && !fresh && p.does==Work.Forage && p.at==p.to && risen<.5f*Haunch && p.rise>=.5f*Haunch) Dig(t,in p,now);
                    else if(sunk<1 && p.sink>=1) Relieve(t,in p,now);
                    if(!t.sky && !t.ground || !aware) break;
                    p.hole=NearestHole(t,p.at,p.scale);
                    if(p.sink>.9f) { p.mode=Mode.Under; p.sink=1; p.wait=Wait(in p); break; }
                    p.mode=t.sky || near || p.litter>0?Mode.Bolting:Mode.Upright;
                    break;
                case Mode.Bolting:
                    p.rise=MoveTowards(p.rise,0,dt*8);
                    if(Step(ref p,t.hole[p.hole],Sprint,dt)) p.sink=MoveTowards(p.sink,1,dt*4.2f);
                    if(p.sink<1) break;
                    p.mode=Mode.Under;
                    p.wait=Wait(in p);
                    break;
                case Mode.Under:
                    p.moves=false;
                    p.at=t.hole[p.hole];
                    if(t.sky || t.ground) { p.wait=Max(p.wait,Wait(in p)); break; }
                    p.wait-=dt;
                    // One nose at a time, the boldest first.
                    if(p.wait>0 || now<t.nose || Abed(t,in p,now)) break;
                    t.nose=now+1.1+1.6*p.roll;
                    p.mode=Mode.Nose;
                    p.wait=3+4*(1-p.bold);
                    p.heading=Tau*p.roll;
                    break;
                case Mode.Nose:
                    if(t.sky || near) { p.mode=Mode.Bolting; break; }
                    p.rise=1;
                    p.wait-=dt;
                    p.sink=MoveTowards(p.sink,p.wait>0?Peep:0,dt*(p.wait>0?1.4f:2.2f));
                    p.heading+=dt*.8f*Sin((float)(now%600)*1.3f+p.roll*9);
                    if(p.wait<-1.6f) p.mode=t.ground?Mode.Upright:Mode.Returning;
                    break;
                case Mode.Upright:
                    if(t.sky || near) { p.hole=NearestHole(t,p.at,p.scale); p.mode=Mode.Bolting; break; }
                    // Up on the nearest mound, then every face follows the danger.
                    var stand=t.hole[p.hole]+(p.at-t.hole[p.hole]).normalized*.30f;
                    if((p.at-t.hole[p.hole]).sqrMagnitude>.6f*.6f && p.rise<.05f) { Step(ref p,stand,Sprint*.85f,dt); p.sink=0; break; }
                    if((p.at-t.hole[p.hole]).sqrMagnitude>.6f*.6f) { p.moves=false; p.rise=MoveTowards(p.rise,0,dt*7); break; }
                    p.moves=false;
                    p.sink=MoveTowards(p.sink,0,dt*3);
                    p.rise=MoveTowards(p.rise,1,dt*5);
                    var look=t.danger-p.at;
                    p.heading=Toward(p.heading,Atan2(look.x,look.y),dt*7);
                    if(t.ground) p.wait=2+16*(1-p.bold);
                    else if((p.wait-=dt)<=0) p.mode=Mode.Returning;
                    break;
                case Mode.Returning:
                    if((t.sky || t.ground) && aware) { p.hole=NearestHole(t,p.at,p.scale); p.mode=t.sky || near?Mode.Bolting:Mode.Upright; break; }
                    // Nobody rejoins a timetable that has everybody in bed.
                    if(Abed(t,in p,now)) { p.hole=NearestHole(t,p.at,p.scale); p.mode=Mode.Bolting; break; }
                    // The timetable has gone on without it. Catch up.
                    var here=p;
                    Timetable(t,i,now);
                    if(p.does==Work.Under && p.sink>.5f && here.sink<.1f && (p.at-here.at).sqrMagnitude<.01f) { here.sink=0; }
                    var goal=p.at;
                    (int bout,var from,var to,var was,var does)=(p.bout,p.from,p.to,p.was,p.does);
                    p=here;
                    (p.bout,p.from,p.to,p.was,p.does)=(bout,from,to,was,does);
                    p.sink=MoveTowards(p.sink,0,dt*3);
                    p.rise=MoveTowards(p.rise,0,dt*4);
                    if(p.rise>.1f || p.sink>.1f) break;
                    if(!Step(ref p,goal,Dart*1.15f,dt) && (goal-p.at).sqrMagnitude>.05f*.05f) break;
                    if(does==Work.Under || was==Work.Under && p.sink==0)
                    {
                        // Rejoin only where the timetable has it above the ground.
                        var probe=p;
                        Timetable(t,i,now);
                        bool under=p.sink>.02f;
                        p=probe;
                        if(under) break;
                    }
                    p.slip=p.at-goal;
                    p.mode=Mode.Timetable;
                    break;
            }
        }

        // Forty to ninety seconds. Courage decides.
        static float Wait(in Pip p) => 40+50*(1-p.bold);

        static float Toward(float from,float to,float most)
        {
            float turn=Repeat(to-from+PI,Tau)-PI;
            return from+Clamp(turn,-most,most);
        }

        static bool Step(ref Pip p,Vector2 to,float speed,float dt)
        {
            var way=to-p.at;
            float far=way.magnitude;
            p.moves=far>.03f;
            if(!p.moves) { p.at=to; return true; }
            p.heading=Toward(p.heading,Atan2(way.x,way.y),dt*16);
            p.at+=way*Min(1,speed*dt/far);
            return false;
        }

        // --- Each frame ---

        internal void Tick(FaunaModels models,float dt,bool draw,double shipE,double shipN,float shipY,double eyeE,double eyeN,Quaternion inverse,float power,bool walking,Vector3 pilot)
        {
            Drawn=0;
            if(world!=World || seed!=Seed(World) || terrain!=ReliefMap.Revision)
            {
                active=0;
                if(seed!=Seed(World)) dug.Clear();
                Silence();
                (world,seed,terrain)=(World,Seed(World),ReliefMap.Revision);
                survey=0;
            }
            for(int i=active-1;i>=0;i--)
                if(towns[i].placed && Time.unscaledTime-towns[i].report>2) RemoveTown(towns[i].key);
            if(dt>0 && (survey-=dt)<=0)
            {
                survey=.8f;
                Survey(eyeE,eyeN);
            }
            if(active==0) return;
            double now=LifeClock.Now;
            if(dt>0) Shudder(now);
            for(int k=0;k<active;k++)
            {
                var t=towns[k];
                if(dt>0)
                {
                    var season=LifeClock.Season(t.key,now,out _);
                    if(t.sun.Stale(now)) t.sun=SunClock.At(t.east,t.north,t.height[0],now);
                    t.shut=season==LifeSeason.Hard && Frozen(t);
                    // A clock that was set back leaves no fear from the future.
                    if(t.last>now || t.since>now) (t.sky,t.ground,t.since,t.last,t.nose,t.quake)=(false,false,0,-1e9,0,-1e9);
                    Watch(t,shipE,shipN,shipY,power,walking,pilot);
                    Frighten(t,now);
                    for(int i=0;i<t.pips;i++)
                    {
                        ref var pip=ref t.pip[i];
                        var before=pip;
                        Act(t,i,now,dt);
                        // The clock can put a forager on the far side of a new
                        // wall. Break the timetable and run for a reachable hole.
                        if(pip.sink>=1) continue;
                        var start=before.sink>=1 || before.bout==int.MinValue?pip.at:before.at;
                        if(field.ClearRun(t.east+start.x,t.north+start.y,pip.at-start,pip.scale,t.height[0])) continue;
                        if(before.sink>=1 || before.bout==int.MinValue) { pip.sink=1; continue; }
                        pip=before;
                        pip.moves=false;
                        pip.hole=NearestHole(t,pip.at,pip.scale);
                        pip.mode=Mode.Bolting;
                    }
                }
            }
            Speak(dt,shipE,shipN,shipY,inverse);
            if(draw) Draw(models,dt,shipE,shipN,shipY,inverse);
        }

        static bool Frozen(Town t) => LifeLand.Sample(t.east,t.north,out var g) && g.Frost>.4f;

        // Coats by world: alpine brown, dry mound sand, talus grey, tundra pale.
        static Vector4 Dye(int world) => world switch {
            0=>new(.86f,.70f,.55f,1),1=>new(1.62f,1.26f,.86f,1),2=>new(.78f,.80f,.82f,1),_=>new(1.72f,1.68f,1.62f,1)
        };
        static readonly int DyeId=Shader.PropertyToID("_Dye"),SoilId=Shader.PropertyToID("_Soil");
        static Vector4 Earth(int world) => world switch {
            0=>FloraField.Loam,Ochre=>new(.30f,.17f,.072f,1),2=>new(.235f,.195f,.145f,1),_=>new(.40f,.41f,.42f,1)
        };

        void PrepareSoil()
        {
            if(soil) return;
            soil=new Material(Resources.Load<Shader>("Burrow")) {enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
            render=new RenderParams(soil) {layer=FloraField.Scenery,receiveShadows=true,shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off};
        }

        void PrepareMound()
        {
            if(mound) return;
            mound=Mound();
            plug=Burrows.Plug();
            hide=Resources.Load<Material>("StonepipSkin"); // The one that the rig draws with
            PrepareSoil();
        }

        internal void RehearseMound(Camera eyes)
        {
            PrepareMound();
            var draw=render;
            draw.camera=eyes;
            var at=eyes.transform.position+eyes.transform.forward*.7f;
            draw.worldBounds=new Bounds(at,Vector3.one);
            shown[0]=Matrix4x4.TRS(at,eyes.transform.rotation*Quaternion.Euler(-90,0,0),Vector3.one*.1f);
            Graphics.RenderMeshInstanced(draw,mound,0,shown,1);
        }

        void Draw(FaunaModels models,float dt,double shipE,double shipN,float shipY,Quaternion inverse)
        {
            PrepareMound();
            soil.SetVector(SoilId,Earth(World));
            hide.SetVector(DyeId,Dye(World));
            var eye=game.eyes.transform.position;
            GeometryUtility.CalculateFrustumPlanes(game.eyes,frustum);
            for(int i=0;i<6;i++) planes[i]=new Vector4(frustum[i].normal.x,frustum[i].normal.y,frustum[i].normal.z,frustum[i].distance);
            for(int k=0;k<active;k++)
            {
                var t=towns[k];
                var origin=inverse*new Vector3((float)(t.east-shipE),-shipY,(float)(t.north-shipN));
                var center=origin+inverse*Vector3.up*t.height[0];
                if((eye-center).sqrMagnitude>(Seen+t.reach)*(Seen+t.reach)) continue;
                int visible=0,plugs=0;
                double now=LifeClock.Now;
                var frame=Matrix4x4.TRS(origin,inverse,Vector3.one);
                for(int h=0;h<t.holes;h++)
                {
                    var at=origin+inverse*new Vector3(t.hole[h].x,t.height[h],t.hole[h].y);
                    if(t.lost[h] || (at-eye).sqrMagnitude>=Seen*Seen || !Inside(at,.8f)) continue;
                    shown[visible++]=frame*t.mounds[h];
                    float full=Stopped(t,h,now);
                    if(full>0) stopped[plugs++]=shown[visible-1]*Matrix4x4.TRS(Vector3.up*(.020f-.055f*(1-full)),Quaternion.identity,Vector3.one);
                }
                if(visible>0)
                {
                    render.worldBounds=new Bounds(center,Vector3.one*(2*t.reach+40));
                    Graphics.RenderMeshInstanced(render,mound,0,shown,visible);
                    if(plugs>0) Graphics.RenderMeshInstanced(render,plug,0,stopped,plugs);
                }
                for(int i=0;i<t.pips && Drawn<Most;i++)
                {
                    ref var p=ref t.pip[i];
                    if(p.sink>=1) continue;
                    if(TryFloor(t.east+p.at.x,t.north+p.at.y,out float floor)) p.y=floor+Heaped(t,in p);
                    var position=origin+inverse*new Vector3(p.at.x,p.y-Dive*p.sink*(p.scale/Life),p.at.y);
                    if((position-eye).sqrMagnitude>Seen*Seen || !Inside(position,.35f)) continue;
                    Show(models,i,t,position,inverse,dt);
                }
            }
        }

        bool Inside(Vector3 at,float radius)
        {
            for(int i=0;i<6;i++) if(planes[i].x*at.x+planes[i].y*at.y+planes[i].z*at.z+planes[i].w<-radius) return false;
            return true;
        }

        void Show(FaunaModels models,int i,Town t,Vector3 position,Quaternion inverse,float dt)
        {
            ref var p=ref t.pip[i];
            p.stride+=p.moves?dt*3.9f:0;
            var way=Bearing(p.heading);
            var c=new FaunaContact {
                Species=FaunaKinds.Stonepip,Herd=t.key,Id=1+(uint)(p.roll*250),Scale=p.scale,FullScale=p.scale,Position=position,
                Forward=inverse*new Vector3(way.x,0,way.y),Normal=inverse*Vector3.up,Up=inverse*Vector3.up,Speed=p.moves?Dart:0,Phase=p.stride*Tau,Vigilance=p.rise
            };
            if(PipMotion.Shared is {} reel) Pose(t,in p,reel);
            models.Draw(in c,true);
            Drawn++;
        }

        // Which pictures show what it is doing.
        internal static void Pose(Town t,in Pip p,PipMotion reel)
        {
            float time=(float)(LifeClock.Now%3600);
            if(p.moves)
            {
                // It drops from its haunches into the first bound, and drops its food.
                bool full=p.was==Work.Forage && p.mode==Mode.Timetable && p.rise<=Haunch;
                float held=full?p.rise/Haunch:p.rise;
                reel.Show(PipMotion.Run,PipMotion.Strides,true,p.stride+p.roll,1-held);
                if(full) reel.Show(PipMotion.Eat,PipMotion.Loop,true,time/.9f+p.roll,held);
                else reel.Show(PipMotion.Up,PipMotion.Rises,false,p.rise,held);
            }
            else if(p.sink>.02f && p.rise<.5f)
            {
                reel.Show(PipMotion.Flat,1,false,0,1-2*p.rise);
                reel.Show(PipMotion.Up,PipMotion.Rises,false,p.rise,2*p.rise);
            }
            else if(t.sky && p.mode==Mode.Timetable && p.rise<.02f) reel.Show(PipMotion.Flat,1,false,0,1);
            else if(p.rise>.985f)
            {
                float glance=.5f+.42f*Sin(time*.7f+p.roll*40)*(p.mode==Mode.Upright?.15f:1);
                // Those who raised the alarm throw their heads back as they call.
                float shout=t.ground && p.bold>.72f?Max(0,Sin(time*9+p.roll*6))*(Frac(time*.13f+p.roll)<.3f?1:0):0;
                reel.Show(PipMotion.Look,PipMotion.Turns,false,glance,1-shout);
                reel.Show(PipMotion.Call,1,false,0,shout);
            }
            else if(p.mode==Mode.Timetable && p.does==Work.Forage && p.rise<=Haunch+.02f)
            {
                float eat=Clamp01(p.rise/Haunch);
                reel.Show(PipMotion.Nose,PipMotion.Loop,true,time/2.6f+p.roll,1-eat);
                reel.Show(PipMotion.Eat,PipMotion.Loop,true,time/.9f+p.roll,eat);
            }
            else reel.Show(PipMotion.Up,PipMotion.Rises,false,p.rise,1);
            reel.Young=p.litter>0?1:0;
        }

        // --- Voices ---

        // Two calls that a listener can learn. A thin whistle that falls means the
        // sky. A run of short chirps means something on foot. Never more than one
        // call in six seconds, and never without a cause.
        void Alarm(Town t,bool sky,double now)
        {
            int who=0;
            for(int i=1;i<t.pips;i++) if(t.pip[i].sink<.5f && t.pip[i].bold>t.pip[who].bold) who=i;
            ref var p=ref t.pip[who];
            field.Hear(new FaunaCue {Kind=sky?FaunaCueKind.SkyAlarm:FaunaCueKind.GroundAlarm,East=t.east+p.at.x,North=t.north+p.at.y,Height=p.y,Loud=sky?110:90,Id=t.key});
            if(quiet>0) return;
            quiet=6+3*(float)random.NextDouble();
            Calls++;
            caller=new Vector3((float)(t.east-anchorE)+p.at.x,p.y+.2f,(float)(t.north-anchorN)+p.at.y);
            callE=t.east+p.at.x; callN=t.north+p.at.y;
            loud=.75f+.25f*(float)random.NextDouble();
            tone=.93f+.14f*p.roll+.05f*((float)random.NextDouble()-.5f);
            chirpsLeft=sky?-1:3+random.Next(5);
            chirpAt=.05f;
        }
        double callE,callN;
        float tone;

        AudioClip Take(AudioClip[] from)
        {
            if(from.Length==0) return null;
            lastTake=(lastTake+1+random.Next(Max(1,from.Length-1)))%from.Length;
            return from[lastTake];
        }

        void Speak(float dt,double shipE,double shipN,float shipY,Quaternion inverse)
        {
            quiet=Max(0,quiet-dt);
            if(chirpsLeft==0) return;
            if((chirpAt-=dt)>0) return;
            bool sky=chirpsLeft<0;
            chirpsLeft=sky?0:chirpsLeft-1;
            chirpAt=.13f+.12f*(float)random.NextDouble();
            var weather=game.weather;
            if(AudioListener.volume<=0 || weather.Surroundings==null || weather.StormSound==null || game.Settings.nature<=0) return;
            if(!voice)
            {
                var child=new GameObject("Stonepips");
                child.transform.SetParent(weather.transform,false);
                voice=child.AddComponent<AudioSource>();
                muffle=child.AddComponent<AudioLowPassFilter>();
                (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.minDistance,voice.maxDistance)=(false,1,0,5,110);
                falling=Load("StonepipSky");
                chirps=Load("StonepipGround");
            }
            var at=inverse*new Vector3((float)(callE-shipE),caller.y-shipY,(float)(callN-shipN));
            float exposure=weather.StormSound.Exposure, range=110, d=(at-game.eyes.transform.position).magnitude;
            float path=SmoothStep(1,0,InverseLerp(.4f*range,range,d))*Lerp(.08f,1,exposure)*Hearing.Level(weather.LocalAir.Density);
            var clip=Take(sky?falling:chirps);
            if(path<=.01f || !clip) { chirpsLeft=0; return; }
            voice.transform.position=at;
            voice.pitch=tone*(1+.05f*((float)random.NextDouble()-.5f));
            muffle.cutoffFrequency=Hearing.Aperture(weather.Surroundings.Cutoff(d),exposure);
            voice.PlayOneShot(clip,game.Settings.nature*path*loud*(sky?.42f:.34f));
        }

        static AudioClip[] Load(string name)
        {
            int n=0;
            var clips=new AudioClip[3];
            for(int i=1;i<=3;i++) if(Resources.Load<AudioClip>("Fauna/"+name+(i==1?"":i)) is {} clip && clip) clips[n++]=clip;
            Array.Resize(ref clips,n);
            return clips;
        }

        // It stands on the spoil, not in it.
        static float Heaped(Town t,in Pip p)
        {
            for(int h=t.first[p.burrow];h<t.first[p.burrow+1];h++)
            {
                float d=(t.hole[h]-p.at).sqrMagnitude;
                if(d>=.40f*.40f) continue;
                return Heap(Sqrt(d));
            }
            return 0;
        }

        // Height of the spoil this far from the middle of a mouth.
        internal static float Heap(float d) =>
            .058f*SmoothStep(0,1,InverseLerp(.03f,.10f,d))*(1-SmoothStep(0,1,InverseLerp(.13f,.40f,d)));

        // A dark mouth in a low ring of thrown earth, longer on one side. The red
        // channel is how far inside the mouth a point lies, the green how near the rim of the spoil.
        internal static Mesh Mound()
        {
            const int sides=22;
            float[] radii={0,.030f,.060f,.074f,.098f,.150f,.235f,.330f,.420f};
            float[] rise={.006f,.007f,.020f,.046f,.066f,.060f,.036f,.012f,-.018f};
            var points=new Vector3[radii.Length*sides];
            var colours=new Color[points.Length];
            for(int r=0;r<radii.Length;r++)
            for(int s=0;s<sides;s++)
            {
                float a=Tau*s/sides, along=Cos(a), rough=1+.10f*Sin(3*a+1.3f)+.06f*Sin(7*a+r);
                float reach=radii[r]*(r>3?rough*(1+.55f*Max(0,along)*(r-3)/5f):1);
                float tall=rise[r]*(r>1 && r<8?1+.45f*along+.18f*Sin(5*a+r*2):1);
                points[r*sides+s]=new Vector3(Sin(a)*reach,tall,along*reach);
                colours[r*sides+s]=new Color(r<3?1:r==3?.45f:0,r==8?1:r==7?.55f:r==6?.12f:0,0,1);
            }
            var faces=new int[(radii.Length-1)*sides*6];
            int f=0;
            for(int r=0;r<radii.Length-1;r++)
            for(int s=0;s<sides;s++)
            {
                int p=r*sides+s,q=r*sides+(s+1)%sides;
                (faces[f++],faces[f++],faces[f++],faces[f++],faces[f++],faces[f++])=(p,p+sides,q,q,p+sides,q+sides);
            }
            var mesh=new Mesh {name="Burrow",vertices=points,colors=colours,triangles=faces,hideFlags=HideFlags.HideAndDontSave};
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }

    public sealed partial class FaunaField
    {
        ColonyField colonies;
        internal ColonyField Colonies => colonies??=new ColonyField(game,this);

        partial void TickColonies(float dt,bool draw) =>
            Colonies.Tick(models,dt,draw,east,north,height,eyeX,eyeZ,inverse,avoid,walking,pilot);
        partial void ClearColonies() => colonies?.Clear();
        internal void Cellars(float dt) => Colonies.Cellars(dt,models);

        // What a town can see from its mounds besides the ship and its pilot.
        internal void Rouse(ColonyField town,float floor)
        {
            for(int i=0;i<visitors;i++)
            {
                ref readonly var o=ref observers[i];
                if(o.walking) town.Threaten(east+o.feet.x,north+o.feet.z,false);
                if(o.avoid>0 && o.hull.y+height-floor<80) town.Threaten(east+o.hull.x,north+o.hull.z,true);
            }
            // A hunter at rest is still a hunter.
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Predator) town.Threaten(animals[i].pose.East,animals[i].pose.North,false);
            for(int i=0;i<CueCount;i++)
            {
                ref readonly var cue=ref Cue(i);
                if(cue.Kind is FaunaCueKind.Trike or FaunaCueKind.Kite) town.Threaten(cue.East,cue.North,cue.Kind==FaunaCueKind.Kite);
            }
        }
    }
}
