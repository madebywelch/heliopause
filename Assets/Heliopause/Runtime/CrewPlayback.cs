using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Poses arrive late, unevenly and at any rate from fifteen a second to one.
    // Draw a little in the past, so that there is nearly always a next pose to
    // move towards, and take the way from the speeds as well as the places.
    // How far in the past follows from the gaps themselves. When nothing comes
    // glide on for a moment, and when news comes ease onto it instead of
    // jumping. It knows no engine time and no scene, only what it is given.
    internal sealed class CrewPlayback
    {
        internal struct Pose
        {
            // Metres along three axes that stay put between two samples.
            internal double3 At;
            internal Vector3 Speed;
            internal Quaternion Turn;
            // Nothing moves until the next sample says so.
            internal bool Still;
        }

        // A pose may be 1.2 s ahead of the picture when fifteen a second begin.
        const int Keep=24;
        // Full speed for a second without news, then come to rest.
        const double Trust=1, Rest=2.5, Silence=.5, Slowest=2.5;
        readonly (double t,Pose pose)[] marks=new (double,Pose)[Keep];
        int count;
        double last, delay, wanted, pace=1/15d;
        double3 miss;
        Quaternion twist;
        Pose shown;

        // The owner's time of what was drawn last, and how far that lies behind.
        internal double Time { get; private set; }
        internal double Delay => delay;
        double Newest => marks[count-1].t;
        internal bool Empty => count==0;
        // Past the newest pose, so drawn from a guess.
        internal bool Settled => Time>=Newest && marks[count-1].pose.Still && math.lengthsq(miss)<1e-8 && Math.Abs(twist.w)>.9999999f;
        internal bool Gliding => count!=0 && Time>Newest && !marks[count-1].pose.Still;

        internal void Clear() => count=0;

        // Start over at a pose. With an earlier picture, ease away from it.
        internal Pose Begin(double epoch,in Pose target,double now,Pose? from=null)
        {
            marks[0]=(epoch,target);
            count=1;
            delay=wanted=now-epoch;
            last=now;
            Time=epoch;
            shown=from??target;
            miss=from.HasValue ? shown.At-target.At : default;
            twist=from.HasValue ? Between(target.Turn,shown.Turn) : Quaternion.identity;
            return shown;
        }

        internal Pose Sample(double epoch,in Pose target,double now,bool glide,bool boundless=false)
        {
            if(count==0 || !(now-last<=Silence) || epoch<Newest-1) return Begin(epoch,target,now);
            if(epoch>Newest)
            {
                ref var previous=ref marks[count-1];
                double step=epoch-previous.t;
                if(previous.pose.Still && step>pace)
                {
                    // It stood there until just before this. The picture is the
                    // same at any time in between, so go on from the end of it.
                    bool resting=Time>=previous.t;
                    previous.t=epoch-pace;
                    step=pace;
                    if(resting) delay=wanted=last-previous.t;
                }
                else pace+=.4*(Math.Min(step,Slowest)-pace);
                double most=Math.Max(math.length((float3)previous.pose.Speed),math.length((float3)target.Speed));
                if(!boundless && math.length(target.At-previous.pose.At)>3+2*Math.Min(step,Slowest)*most) return Begin(epoch,target,now);
                // The age the last pose had reached. That is how far behind to
                // stay. Learn a longer gap at once and forget it slowly.
                double age=last-previous.t;
                wanted=age>wanted ? age : wanted+(age-wanted)*Math.Min(1,step/3);
                if(count==Keep) Array.Copy(marks,1,marks,0,--count);
                marks[count++]=(epoch,target);
                var now2=Curve(last-delay,glide);
                miss=shown.At-now2.At;
                twist=Between(now2.Turn,shown.Turn);
            }
            double dt=now-last;
            last=now;
            // Time may run a third slower or faster while the distance changes.
            delay+=Math.Clamp(2*(wanted-delay),-.35,.3)*Math.Min(dt,.1);
            Time=now-delay;
            var pose=Curve(Time,glide);
            float fade=(float)Math.Exp(-dt/Math.Clamp(.75*pace,.08,.5));
            miss*=fade;
            twist=Slerp(Quaternion.identity,twist,fade);
            pose.At+=miss;
            pose.Turn=(twist*pose.Turn).normalized;
            return shown=pose;
        }

        Pose Curve(double t,bool glide)
        {
            int i=count-1;
            while(i>=0 && marks[i].t>t) i--;
            if(i<0) return marks[0].pose;
            var a=marks[i];
            var pose=a.pose;
            if(i==count-1)
            {
                double s=t-a.t;
                if(!glide || a.pose.Still || s<=0) return pose;
                double over=Math.Clamp(s-Trust,0,Rest-Trust),span=Rest-Trust;
                pose.At+=(double3)(float3)pose.Speed*(Math.Min(s,Trust)+over-over*over/(2*span));
                pose.Speed*=(float)(1-over/span);
                return pose;
            }
            var b=marks[i+1];
            double h=b.t-a.t,u=(t-a.t)/h;
            double3 way=b.pose.At-a.pose.At,m=(double3)(float3)a.pose.Speed*h,n=(double3)(float3)b.pose.Speed*h;
            pose.At+=way*u;
            // Only if the speeds explain the way. A knock or a turn on the spot
            // in between would otherwise swing it wide of both ends.
            if(math.length(.5*(m+n)-way)<.35*math.length(way)+.01)
                pose.At+=(u*u*u-2*u*u+u)*(m-way)+(u*u*u-u*u)*(n-way);
            float f=(float)u;
            pose.Speed=Vector3.Lerp(a.pose.Speed,b.pose.Speed,f);
            pose.Turn=Slerp(a.pose.Turn,b.pose.Turn,f);
            return pose;
        }

        // From one attitude to the other, seen from outside both.
        static Quaternion Between(Quaternion a,Quaternion b) => (b*new Quaternion(-a.x,-a.y,-a.z,a.w)).normalized;

        // Written out so that a process without an engine can use it.
        internal static Quaternion Slerp(Quaternion a,Quaternion b,float t)
        {
            float d=Quaternion.Dot(a,b),sign=d<0?-1:1,x=1-t,y=t;
            d*=sign;
            if(d<.9995f)
            {
                double angle=Math.Acos(d),sine=1/Math.Sin(angle);
                x=(float)(Math.Sin((1-t)*angle)*sine);
                y=(float)(Math.Sin(t*angle)*sine);
            }
            y*=sign;
            return new Quaternion(a.x*x+b.x*y,a.y*x+b.y*y,a.z*x+b.z*y,a.w*x+b.w*y).normalized;
        }

        // The axes have moved. Everything remembered moves along.
        internal void Move(Vector3 origin,Quaternion turn)
        {
            double3 To(double3 v) => (double3)(float3)(turn*(Vector3)(float3)v);
            void Carry(ref Pose p)
            {
                p.At=(double3)(float3)origin+To(p.At);
                p.Speed=turn*p.Speed;
                p.Turn=(turn*p.Turn).normalized;
            }
            for(int i=0;i<count;i++) Carry(ref marks[i].pose);
            Carry(ref shown);
            miss=To(miss);
            twist=(turn*twist*new Quaternion(-turn.x,-turn.y,-turn.z,turn.w)).normalized;
        }
    }

    // The same on a planet. Metres count from an address nearby, which moves up
    // now and then, so neither a pole nor the date line is anywhere special.
    internal sealed class CrewPath
    {
        const double Leash=2000, Lost=200000;
        readonly CrewPlayback track=new();
        Place anchor;
        internal double Time => track.Time;
        internal double Delay => track.Delay;
        internal bool Gliding => track.Gliding;
        internal void Clear() => track.Clear();

        CrewPlayback.Pose Lay(in Place at,Vector3 velocity,Quaternion turn,bool still)
        {
            if(!CrewCoordinates.Translate(anchor,at,out var to,out var basis)) throw new InvalidOperationException("A path left its world.");
            return new() { At=(float3)to,Speed=basis*velocity,Turn=(basis*turn).normalized,Still=still };
        }

        // From is where it was drawn until now, if it was drawn some other way.
        internal void Begin(double epoch,in Place at,Vector3 velocity,Quaternion turn,double now,in Place from,Quaternion heading)
        {
            anchor=at;
            track.Begin(epoch,Lay(at,velocity,turn,velocity==Vector3.zero),now,Lay(from,velocity,heading,false));
        }

        internal void Sample(double epoch,ref Place at,ref Vector3 velocity,ref Quaternion turn,bool still,double now,bool glide)
        {
            bool known=CrewCoordinates.Translate(at,anchor,out var origin,out var basis) && !track.Empty;
            double3 gap=known ? (float3)origin : default;
            if(!known || math.length(gap)>Lost) { track.Clear(); anchor=at; }
            else if(math.length(gap)>Leash) { track.Move(origin,basis); anchor=at; }
            var goal=Lay(at,velocity,turn,still);
            var seen=track.Sample(epoch,goal,now,glide);
            // Someone at rest is where they say, to the last bit.
            if(track.Settled) return;
            at=anchor.Offset((Vector3)(float3)seen.At);
            CrewCoordinates.Translate(anchor,at,out _,out basis);
            var back=new Quaternion(-basis.x,-basis.y,-basis.z,basis.w);
            velocity=back*seen.Speed;
            turn=(back*seen.Turn).normalized;
        }
    }
}
