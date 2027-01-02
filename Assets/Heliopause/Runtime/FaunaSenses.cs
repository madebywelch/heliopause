using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Eyes, ears and nose. One short list of what could be noticed, and a
    // suspicion in each animal that grows from a turned ear to flight.
    public sealed partial class FaunaField
    {
        internal const float Stare=.36f, Uneasy=.74f; // Suspicion that lifts the head, then moves the feet
        const int Sights=3;                           // Lines tested in one tick, in rotation

        // How a person or a machine carries itself. A still one is soon forgotten.
        struct Bearer { public float reach,still,stir; public bool low; public double east,north; public Vector2 drift,course; }

        // How far a call of alarm carries, to animals and to the player's ears, and
        // how fast the heads come up along the way. Sound alone would be seven
        // times as fast, and a herd would seem to start as one.
        internal const float Earshot=FaunaVoices.LandReach,Carry=45;
        internal struct Cry { public uint herd,id; public double east,north; public float ground,age; }
        readonly Cry[] cries=new Cry[6];
        internal ReadOnlySpan<Cry> Cries => cries;

        // Leave room for every live sound, even with the pilot, vehicle and a full crew.
        const int GuestLimit=16, CueCapacity=2+GuestLimit+HeardCapacity;
        readonly FaunaCue[] cues=new FaunaCue[CueCapacity];
        readonly Bearer[] bearers=new Bearer[CueCapacity];
        readonly float[] guestDistance=new float[GuestLimit];
        // The local player first, then the vehicle, then crew mates.
        Bearer[] known=new Bearer[10];
        int cueCount,sighted,senseTurn;
        float sunCheck;
        internal float SunHeight { get; private set; }=90; // Degrees above the horizon
        internal Vector2 Sunward { get; private set; }
        bool Night => SunHeight<-6;
        Vector2 Air; // The wind at the ground, for every nose in this tick

        void Notice(in FaunaCue cue)
        {
            bearers[cueCount]=new Bearer{reach=1,stir=1};
            cues[cueCount++]=cue;
        }

        // Rank by the nearest animal, which may be well away from the pilot.
        // Before the first herd arrives use the centre of the loaded field.
        int GuestIndex(int firstGuest,double e,double n)
        {
            if(visitors<=GuestLimit) return cueCount;
            float distance=Count==0?DistanceSq(e-eyeX,n-eyeZ):float.PositiveInfinity;
            for(int i=0;i<Count;i++)
            {
                ref readonly var p=ref animals[i].pose;
                distance=Min(distance,DistanceSq(e-p.East,n-p.North));
            }
            int guest=cueCount-firstGuest;
            if(guest==GuestLimit)
            {
                guest=0;
                for(int i=1;i<GuestLimit;i++)
                    if(guestDistance[i]>guestDistance[guest]) guest=i;
                if(distance>=guestDistance[guest]) return -1;
            }
            guestDistance[guest]=distance;
            return firstGuest+guest;
        }

        // Walking slowly takes two fifths off the reach, going in a crouch two thirds,
        // and one who crouches and stops is lost in the grass. Someone who has sat
        // still for a minute is nearly a part of the ground.
        void Person(int slot,Vector3 feet,bool crouched,FaunaCueKind kind,uint id,float dt,int firstGuest=-1)
        {
            ref var b=ref known[slot];
            double e=east+feet.x,n=north+feet.z;
            float moved=Sqrt(DistanceSq(e-b.east,n-b.north)),speed=moved/Max(dt,.001f);
            // The way he goes, smoothed like his pace. It stays known when he stops, for
            // to stand still is not to come nearer. Nought while nobody has seen him walk.
            b.drift=Vector2.Lerp(new Vector2((float)(e-b.east),(float)(n-b.north))/Max(dt,.001f),b.drift,Exp(-3*dt));
            (b.east,b.north)=(e,n);
            if(speed>30) { speed=0; b.drift=b.course=Vector2.zero; } // Stepped out of a hatch, or carried by the ship
            if(b.drift.sqrMagnitude>.05f*.05f) b.course=b.drift.normalized;
            b.reach=Lerp(speed,b.reach,Exp(-3*dt)); // Pace, smoothed over a stride
            b.still=b.reach<.2f?Min(120,b.still+dt):0;
            // Boots set down with care from a crouch are heard only close by.
            float loud=kind==FaunaCueKind.Trike?30+9*b.reach:crouched?1.2f+1.1f*b.reach:3+9*b.reach;
            float reach=crouched?.33f*Lerp(.4f,1,b.reach/1.3f):b.reach<1?.6f:1;
            reach*=Lerp(1,.36f,b.still/60);
            // Keep tracking each walker's pace even when there is no room this tick.
            int index=firstGuest<0?cueCount:GuestIndex(firstGuest,e,n);
            if(index<0) return;
            bearers[index]=new Bearer{reach=reach,still=b.still,stir=Clamp01(b.reach/2.4f),low=crouched,course=b.course};
            cues[index]=new FaunaCue{Kind=kind,East=e,North=n,Height=height+feet.y+(crouched?1:1.5f),Loud=loud,Id=id};
            if(index==cueCount) cueCount++;
        }

        const float CueLife=4;
        int dug;

        internal void Disturb(double x,double z,float reach,float age=0)
        {
            if(world!=0) return;
            z=LifeLand.Nearest(z,eyeZ);
            if(DistanceSq(x-eyeX,z-eyeZ)>Range*Range) return;
            // Repeated strokes and adjoining floor panels share one sound.
            for(int i=0;i<heard.Length;i++)
            {
                ref var cue=ref heard[i];
                if(cue.Kind!=FaunaCueKind.Tool || cue.Loud!=reach || DistanceSq(cue.East-x,cue.North-z)>16) continue;
                if(age<=cue.Age) (cue.East,cue.North,cue.Age)=(x,z,age);
                return;
            }
            Hear(new FaunaCue{Kind=FaunaCueKind.Tool,East=x,North=z,Loud=reach,Age=age});
        }

        void Built(int planet,double x,double z,float radius)
        {
            if(planet==0) Disturb(x,z,18);
        }

        // Only committed strokes, never the terrain rebuilds or the settling bank.
        void Digging()
        {
            var log=GroundLedger.Log(0);
            int end=log?.Count??0;
            // A crew batch can mix replay and live cuts. GroundTool stamps whole
            // seconds on the shared clock. Keep only the sound's remaining life.
            double now=GroundTool.Clock(game);
            for(int i=dug;i<end;i++)
            {
                var cut=log[i];
                if(cut.Kind!=GroundKind.Dig) continue;
                double age=now-cut.Time;
                if(age>=-1 && age<CueLife) Disturb(cut.X,cut.Z,40,Max(0,(float)age));
            }
            dug=end;
        }

        // Everything there is to notice. A guest needs the list too, for the towns
        // and the kites are worked out by everyone.
        void Listen(float dt)
        {
            if((sunCheck-=dt)<=0)
            {
                sunCheck=1;
                var sun=SolarSystem.Surface(world,game.Latitude,game.SurfaceAngle,height,BinarySystem.Time).Direction;
                SunHeight=Asin(Clamp(sun.y,-1,1))*Rad2Deg;
                Sunward=new Vector2(sun.x,sun.z).normalized;
            }
            var wind=game.weather.Airflow.SurfaceWind;
            Air=new Vector2(wind.x,wind.z);
            if(world==0) Digging();
            cueCount=0;
            if(walking) Person(0,pilot,game.Feet?.Crouched==true,FaunaCueKind.Person,1,dt);
            var bike=game.Afield; // Whichever vehicle is out
            if(bike is {Available:true,Docked:false} && (bike.Riding || Abs(bike.Speed)>.3f))
                Person(1,game.Rotation*bike.Root.position,false,FaunaCueKind.Trike,2,dt);
            int firstGuest=cueCount;
            if(known.Length<visitors+2) Array.Resize(ref known,2*visitors+2);
            for(int i=0;i<visitors;i++)
                if(observers[i].walking) Person(i+2,observers[i].feet,observers[i].crouched,FaunaCueKind.Person,(uint)i+3,dt,firstGuest);
            // What the colonies, the kites and the herds themselves call out.
            for(int i=0;i<heard.Length;i++)
            {
                ref var cue=ref heard[i];
                if(cue.Loud<=0) continue;
                if((cue.Age+=dt)>CueLife) cue=default;
                else Notice(in cue);
            }
        }

        // The first of a herd to run from something calls out. Guests read it off
        // the same poses, so nobody has to be told.
        void Call(ref Animal a)
        {
            ref readonly var p=ref a.pose;
            bool was=a.witness;
            a.witness=!p.Predator && (p.Running && p.Focus!=Vector2.zero || p.Species==FaunaKinds.Ledgehorn && p.Alert!=Vector2.zero);
            if(!a.witness || was) return;
            CryOut(in p,a.ground,Earshot,1);
        }

        void CryOut(in FaunaContact p,float ground,float reach,float height)
        {
            int slot=0;
            for(int i=0;i<cries.Length;i++)
            {
                if(cries[i].herd==p.Herd && cries[i].age<8) return;
                if(cries[i].herd==0 || cries[slot].herd!=0 && cries[i].age>cries[slot].age) slot=i;
            }
            cries[slot]=new Cry{herd=p.Herd,id=p.Id,east=p.East,north=p.North,ground=ground};
            Hear(new FaunaCue{Kind=FaunaCueKind.GroundAlarm,East=p.East,North=p.North,Height=ground+height,Loud=reach,Id=p.Id});
        }

        // While a call is fresh the others listen.
        internal bool Listens(in FaunaContact p)
        {
            foreach(ref readonly var cry in Cries) if(cry.herd==p.Herd && cry.id!=p.Id && cry.age<1.8f) return true;
            return false;
        }

        void Sense(float dt)
        {
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                // A quarter of the field each tick is quick enough for a head.
                if((i+senseTurn&3)==0) Suspect(ref a,dt*4);
            }
            senseTurn++;
            Look();
        }

        // The strongest thing this animal can notice from where it stands.
        void Suspect(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var mind=ref a.mind;
            // With a hunter in its eye it has no ear for anything else.
            if(mind.fright>0) { mind.flee=Vector2.zero; mind.suspicion=Max(mind.suspicion,.9f); return; }
            if(!a.member.Running) mind.known=Max(0,mind.known-dt);
            float strongest=0,sight=0;
            int about=-1;
            for(int c=0;c<cueCount;c++)
            {
                float level=Level(in a,c,out float eye);
                // Something that never stirs is looked at, and after a while no more.
                // Nobody runs from it, but they do not walk into it either, though one
                // that is down in the grass is made out only from close by.
                float near=To(in p,cues[c].East,cues[c].North).sqrMagnitude;
                bool close=near<(bearers[c].low?3.8f*3.8f:6.5f*6.5f);
                if((level>0 || close && eye>0) && bearers[c].still>12 && near>2.5f*2.5f)
                {
                    if(level>.2f) mind.used=Min(1,mind.used+dt/22);
                    level=Max(Lerp(Min(level,.93f),.15f,mind.used),close?.8f:0);
                }
                else if(level>.2f) mind.used=Max(0,mind.used-dt/4);
                // A quiet visit earns trust, but until then a visible walker
                // still needs room. Keep the slow walk's sight range even after
                // the sound of the boots has faded. Crouching still conceals a
                // stranger until noticed, and cover still breaks the sightline.
                if((WildHart(in a) || WildStalker(in a)) && cues[c].Kind==FaunaCueKind.Person && eye>.1f &&
                    (!bearers[c].low || level>=Stare || mind.known>0))
                {
                    var temper=FaunaTemper.Of(p.Species);
                    float reach=.6f*temper.Look*(mind.known>0?Max(.9f,eye):eye);
                    if(near<reach*reach)
                        level=Max(level,near<temper.Leave*temper.Leave?.8f:.5f);
                }
                if(level<=strongest) continue;
                (strongest,sight,about)=(level,eye,c);
            }
            if(sight>.1f && strongest>=Stare) mind.known=5;
            // Alarm comes at once and leaves slowly.
            mind.suspicion=strongest>mind.suspicion?MoveTowards(mind.suspicion,strongest,dt*1.6f):
                MoveTowards(mind.suspicion,strongest,dt*.07f);
            if(about>=0)
            {
                ref var cue=ref cues[about];
                (mind.fromEast,mind.fromNorth)=(cue.East,cue.North);
                if(WildStalker(in a))
                {
                    a.hunt.walker=cue.Kind==FaunaCueKind.Person;
                    // Even a glimpse that sends her running merits a look back.
                    if(a.hunt.walker && strongest>=1) mind.suspicion=1;
                }
                if(cue.Kind is FaunaCueKind.Person or FaunaCueKind.Trike) bands[a.band].visited=Max(bands[a.band].visited,.6f);
            }
            var from=new Vector2((float)(mind.fromEast-p.East),(float)(mind.fromNorth-p.North));
            p.Notice=mind.suspicion>=Stare?from:Vector2.zero;
            // Only what an animal has met itself can put it to flight.
            mind.flee=strongest>=1 && about>=0?-from.normalized:Vector2.zero;
        }

        // How much a cue means to this animal, from 0 to 1 for flight, and how well
        // it has it in its eyes.
        float Level(in Animal a,int c,out float eye)
        {
            eye=0;
            ref readonly var p=ref a.pose;
            ref readonly var cue=ref cues[c];
            var temper=FaunaTemper.Of(p.Species);
            var to=new Vector2((float)(cue.East-p.East),(float)(cue.North-p.North));
            float d=to.magnitude;
            switch(cue.Kind)
            {
                case FaunaCueKind.SkyAlarm: case FaunaCueKind.GroundAlarm:
                    return cue.Id==p.Id || d>Min(cue.Loud,cue.Age*Carry)?0:.5f;
                case FaunaCueKind.Tool:
                    if(p.Species is not (FaunaKinds.Reedhart or FaunaKinds.Ferndiver)) return 0;
                    goto case FaunaCueKind.Ship;
                case FaunaCueKind.Ship:
                    return Clamp01(1.3f-d/Max(1,cue.Loud))*.9f;
                case FaunaCueKind.Person: case FaunaCueKind.Trike: break;
                default: return 0; // Hunters are dealt with one by one. Bodies and kites frighten nobody.
            }
            float leave=temper.Leave,look=temper.Look;
            if(cue.Kind==FaunaCueKind.Trike) { leave*=2; look*=2; }
            float downwind=Downwind(to,d),reach=Share(in p,c,downwind)*(.95f+.1f*a.member.vigilance);
            // Once running, put a real distance behind it.
            float far=look*reach,near=leave*reach*(a.member.Running?1.35f:1);
            float level=0;
            if(a.mind.seen && a.mind.cue==cue.Id)
            {
                eye=FaunaSight.See(in p,to,bearers[c].stir);
                // One that knows where he is looks round for him, even as it runs.
                float held=a.mind.known>0?Max(eye,.9f):eye;
                (far,near)=(far*held,near*held);
                // A shape low in the grass is stared at, but none runs from it on a glance
                // from the corner of the eye or over a mouthful.
                if(bearers[c].low && !a.member.Running) near*=eye;
                if(!a.member.Running) near*=Pursuit(in p,c,to);
                if(held>0) level=d>far*1.15f?0:d>far?.2f:d>near?Lerp(.38f,.98f,(far-d)/Max(.1f,far-near)):1;
            }
            // Out of sight he still has a footfall and a scent. They raise the head,
            // and only a noise at its heels or a touch sends it off unseeing.
            float ear=cue.Loud*temper.Ear*(1+.4f*downwind)*(1-.3f*p.Gaze.Shut);
            float above=Max(0,Abs(cue.Height-a.ground-1)-1.5f),apart=Sqrt(d*d+above*above); // Someone on a roof is not at its heels
            if(apart<ear) level=Max(level,apart<.3f*ear?1:.5f);
            if(downwind>.75f && d<.6f*look) level=Max(level,.5f);
            if(apart<.9f+.5f*p.Scale) level=1;
            return level;
        }

        // The wind carries scent to the animals that stand below it. 1 is straight below.
        float Downwind(Vector2 to,float d)
        {
            float breeze=Air.magnitude;
            return breeze<.5f?0:-Vector2.Dot(to,Air)/(Max(.1f,d)*breeze);
        }

        // What is left of the distances in its temper for this one, as it carries itself now.
        float Share(in FaunaContact p,int c,float downwind) =>
            bearers[c].reach*Fear(p.Trust)*(Night?.75f:1)*(downwind<-.5f?.6f:1);

        // A Lowmane lets a walker who goes past come nearer than one who comes straight
        // at it. Cooper and Whiting (Ethology 2007) compared such paths on lizards. The
        // half is ours. One whose way is not known yet counts as coming.
        const float Sidelong=.5f;
        float Pursuit(in FaunaContact p,int c,Vector2 to)
        {
            var course=bearers[c].course;
            if(p.Species!=FaunaKinds.Lowmane || cues[c].Kind!=FaunaCueKind.Person || course==Vector2.zero) return 1;
            float closing=Clamp01(-Vector2.Dot(course,to)/Max(.01f,to.magnitude));
            return Lerp(Sidelong,1,closing*closing);
        }

        // Trust runs from -1, shot at, to 1, long used to people.
        internal static float Fear(float trust) => trust>=0?1-.5f*Min(1,trust):1-Max(-1,trust);

        // A few lines of sight at a time, over the ground and past trunks.
        void Look()
        {
            int tests=0;
            for(int k=Min(Count,12);k>0 && tests<Sights;k--)
            {
                int i=sighted++%Count;
                ref var a=ref animals[i];

                // The nearest first. Where a bank hides that one, the next may walk in the
                // open, and so may one behind somebody who has long sat still.
                float reach=FaunaTemper.Of(a.pose.Species).Look*2.3f,passed=-1;
                int about=-1;
                a.mind.seen=false;
                while(!a.mind.seen)
                {
                    float best=float.PositiveInfinity,far=0;
                    int chosen=-1;
                    for(int c=0;c<cueCount;c++)
                    {
                        if(cues[c].Kind is not (FaunaCueKind.Person or FaunaCueKind.Trike)) continue;
                        var to=To(in a.pose,cues[c].East,cues[c].North);
                        float d=to.magnitude,rank=bearers[c].still>12?d+1000:d;
                        if(d>=reach || rank<=passed || rank>=best || !(a.mind.known>0 && a.mind.cue==cues[c].Id) && FaunaSight.See(in a.pose,to,bearers[c].stir)<=0) continue;
                        (best,far,chosen)=(rank,d,c);
                    }
                    if(chosen<0) break;
                    tests++;
                    passed=best;
                    a.mind.seen=InView(in a,in cues[chosen],far);
                    if(a.mind.seen || about<0) about=chosen;
                }
                if(about<0) continue;
                if(a.mind.cue!=cues[about].Id) a.mind.known=0;
                a.mind.cue=cues[about].Id;
            }
        }

        // Is a companion's flank in the way? Those in the thick of a herd see little
        // more than each other.
        bool Crowded(in Animal a,double e,double n,float eye,float end)
        {
            var to=To(in a.pose,e,n);
            float far=to.magnitude;
            for(int j=0;j<Count;j++)
            {
                ref readonly var b=ref animals[j];
                if(b.pose.Id==a.pose.Id || b.pose.Predator) continue;
                var at=Offset(in a.pose,in b.pose);
                float along=Vector2.Dot(at,to)/Max(.01f,far);
                if(along<.6f || along>far-.8f || at.sqrMagnitude-along*along>.2f*b.pose.Scale*b.pose.Scale) continue;
                var build=FaunaModels.Build(b.pose.Species);
                if(b.ground+b.pose.Scale*(build.Chest.y+build.Girth.y-.5f*(build.KneelBy+build.SitBy)*b.pose.Rest)>Lerp(eye,end,along/far)) return true;
            }
            return false;
        }

        bool InView(in Animal a,in FaunaCue cue,float distance)
        {
            float eye=a.ground+FaunaSight.Eye(in a.pose);
            if(Crowded(in a,cue.East,cue.North,eye,cue.Height)) return false;
            int n=Clamp(CeilToInt(distance*.4f),2,14);
            for(int i=1;i<n;i++)
            {
                float t=i/(float)n;
                if(TryFloor(a.pose.East+(cue.East-a.pose.East)*t,a.pose.North+(cue.North-a.pose.North)*t,out float ground) &&
                    ground>Lerp(eye,cue.Height,t)) return false;
            }
            // Stop short of the body that is looked at.
            var from=inverse*Relative(a.pose.East,a.pose.North,eye);
            var to=inverse*Relative(cue.East,cue.North,cue.Height);
            return !Physics.Linecast(from,Vector3.MoveTowards(to,from,cue.Kind==FaunaCueKind.Trike?2:.7f),
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }
    }
}
