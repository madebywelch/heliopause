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
        struct Bearer { public float reach,still; public double east,north; }

        readonly FaunaCue[] cues=new FaunaCue[16];
        readonly Bearer[] bearers=new Bearer[16];
        // The local player first, then the vehicle, then crew mates.
        Bearer[] known=new Bearer[10];
        int cueCount,sighted,senseTurn;
        float sunCheck;
        internal float SunHeight { get; private set; }=90; // Degrees above the horizon
        internal Vector2 Sunward { get; private set; }
        bool Night => SunHeight<-6;

        void Notice(in FaunaCue cue,float reach=1,float still=0)
        {
            if(cueCount==cues.Length) return;
            bearers[cueCount]=new Bearer{reach=reach,still=still};
            cues[cueCount++]=cue;
        }

        // Walking slowly or crouching takes two fifths off the reach. Someone
        // who has sat still for a minute is nearly a part of the ground.
        void Person(int slot,Vector3 feet,bool crouched,FaunaCueKind kind,uint id,float dt)
        {
            ref var b=ref known[slot];
            double e=east+feet.x,n=north+feet.z;
            float moved=Sqrt(DistanceSq(e-b.east,n-b.north)),speed=moved/Max(dt,.001f);
            (b.east,b.north)=(e,n);
            if(speed>30) speed=0; // Stepped out of a hatch, or carried by the ship
            b.reach=Lerp(speed,b.reach,Exp(-3*dt)); // Pace, smoothed over a stride
            b.still=b.reach<.2f?Min(120,b.still+dt):0;
            float loud=kind==FaunaCueKind.Trike?30+9*b.reach:3+9*b.reach;
            float reach=b.reach<1?.6f:1;
            if(crouched) reach*=.6f;
            reach*=Lerp(1,.36f,b.still/60);
            Notice(new FaunaCue{Kind=kind,East=e,North=n,Height=height+feet.y+(crouched?1:1.5f),Loud=loud,Id=id},reach,b.still);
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
            cueCount=0;
            if(walking) Person(0,pilot,game.Feet?.Crouched==true,FaunaCueKind.Person,1,dt);
            var bike=game.Afield; // Whichever vehicle is out
            if(bike is {Available:true,Docked:false} && (bike.Riding || Abs(bike.Speed)>.3f))
                Person(1,game.Rotation*bike.Root.position,false,FaunaCueKind.Trike,2,dt);
            if(known.Length<visitors+2) Array.Resize(ref known,2*visitors+2);
            for(int i=0;i<visitors;i++)
                if(observers[i].walking) Person(i+2,observers[i].feet,observers[i].crouched,FaunaCueKind.Person,(uint)i+3,dt);
            // What the colonies, the kites and the herds themselves call out.
            for(int i=0;i<heard.Length;i++)
            {
                ref var cue=ref heard[i];
                if(cue.Loud<=0) continue;
                if((cue.Age+=dt)>4) cue=default;
                else Notice(in cue);
            }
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
            float strongest=0;
            int about=-1;
            for(int c=0;c<cueCount;c++)
            {
                float level=Level(in a,c,mind.seen && mind.cue==cues[c].Id);
                // Something that never stirs is looked at, and after a while no more.
                // Nobody runs from it, but they do not walk into it either.
                float near=To(in p,cues[c].East,cues[c].North).sqrMagnitude;
                if(bearers[c].still>12 && near>2.5f*2.5f)
                {
                    if(level>.2f) mind.used=Min(1,mind.used+dt/22);
                    level=Max(Lerp(Min(level,.93f),.15f,mind.used),near<6.5f*6.5f?.8f:0);
                }
                else if(level>.2f) mind.used=Max(0,mind.used-dt/4);
                if(level<=strongest) continue;
                strongest=level;
                about=c;
            }
            // Alarm comes at once and leaves slowly.
            mind.suspicion=strongest>mind.suspicion?MoveTowards(mind.suspicion,strongest,dt*1.6f):
                MoveTowards(mind.suspicion,strongest,dt*.07f);
            if(about>=0)
            {
                ref var cue=ref cues[about];
                if(mind.cue!=cue.Id) mind.seen=false;
                mind.cue=cue.Id;
                (mind.fromEast,mind.fromNorth)=(cue.East,cue.North);
                if(cue.Kind is FaunaCueKind.Person or FaunaCueKind.Trike) bands[a.band].visited=Max(bands[a.band].visited,.6f);
            }
            var from=new Vector2((float)(mind.fromEast-p.East),(float)(mind.fromNorth-p.North));
            p.Notice=mind.suspicion>=Stare?from:Vector2.zero;
            // Only what an animal has met itself can put it to flight.
            mind.flee=strongest>=1 && about>=0?-from.normalized:Vector2.zero;
        }

        float Level(in Animal a,int c,bool seen)
        {
            ref readonly var p=ref a.pose;
            ref readonly var cue=ref cues[c];
            var temper=FaunaTemper.Of(p.Species);
            var to=new Vector2((float)(cue.East-p.East),(float)(cue.North-p.North));
            float d=to.magnitude;
            switch(cue.Kind)
            {
                case FaunaCueKind.SkyAlarm: case FaunaCueKind.GroundAlarm:
                    return cue.Id==p.Id || d>cue.Loud?0:.5f;
                case FaunaCueKind.Tool: case FaunaCueKind.Ship:
                    return Clamp01(1.3f-d/Max(1,cue.Loud))*.9f;
                case FaunaCueKind.Person: case FaunaCueKind.Trike: break;
                default: return 0; // Hunters are dealt with one by one. Bodies and kites frighten nobody.
            }
            float leave=temper.Leave,look=temper.Look;
            if(cue.Kind==FaunaCueKind.Trike) { leave*=2; look*=2; }
            float reach=bearers[c].reach*Fear(p.Trust)*(.95f+.1f*a.member.vigilance);
            if(Night) reach*=.75f;
            // The wind carries scent to the animals that stand below it.
            var wind=game.weather.Airflow.SurfaceWind;
            var air=new Vector2(wind.x,wind.z);
            float breeze=air.magnitude,downwind=breeze<.5f?0:-Vector2.Dot(to,air)/(Max(.1f,d)*breeze);
            if(downwind<-.5f) reach*=.6f;
            // Once running, put a real distance behind it.
            float far=look*reach,near=leave*reach*(a.member.Running?1.35f:1);
            float level=0;
            if(seen || d<4) level=d>far*1.15f?0:d>far?.2f:d>near?Lerp(.38f,.98f,(far-d)/Max(.1f,far-near)):1;
            if(d<cue.Loud*(1+.4f*downwind)) level=Max(level,d<near*.6f?1:.45f);
            if(downwind>.75f && d<far*.8f) level=Max(level,.5f);
            return level;
        }

        // Trust runs from -1, shot at, to 1, long used to people.
        internal static float Fear(float trust) => trust>=0?1-.5f*Min(1,trust):1-Max(-1,trust);

        // A few lines of sight at a time, over the ground and past trunks.
        void Look()
        {
            int tests=0;
            for(int k=0;k<Count && tests<Sights;k++)
            {
                int i=sighted++%Count;
                ref var a=ref animals[i];

                float reach=FaunaTemper.Of(a.pose.Species).Look*2.3f,best=reach*reach;
                int chosen=-1;
                for(int c=0;c<cueCount;c++)
                {
                    if(cues[c].Kind is not (FaunaCueKind.Person or FaunaCueKind.Trike)) continue;
                    float d=DistanceSq(cues[c].East-a.pose.East,cues[c].North-a.pose.North);
                    if(d<best) (best,chosen)=(d,c);
                }
                if(chosen<0) { a.mind.seen=false; continue; }
                tests++;
                a.mind.seen=InView(in a,in cues[chosen],Sqrt(best));
                a.mind.cue=cues[chosen].Id;
            }
        }

        bool InView(in Animal a,in FaunaCue cue,float distance)
        {
            float eye=a.ground+1.25f*a.pose.Scale;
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
