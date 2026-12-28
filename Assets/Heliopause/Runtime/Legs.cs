using Unity.Mathematics;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The test menu switches between these while somebody walks.
    public enum WalkStyle : byte { Old, New, Heavy }

    // How a body in a suit gathers speed, turns and stops. Pure numbers without
    // a scene, so the checks can run every curve at every frame rate. Speeds are
    // m/s, rates m/s2.
    internal readonly struct Legs
    {
        // The first step is already moving. Push falls off with speed as a stride
        // runs out of leg, and a fast body is harder to stop than a slow one.
        readonly float kick, push, tire, brake, slack, turn;

        Legs(float kick,float push,float tire,float brake,float slack,float turn) =>
            (this.kick,this.push,this.tire,this.brake,this.slack,this.turn)=(kick,push,tire,brake,slack,turn);

        static readonly Legs Deck=new(.7f,13,1.2f,21,.8f,15), Ground=new(.9f,11.5f,1.09f,15,.87f,16);

        // Boots hold by weight. The root keeps the lightest world playable:
        // real traction would need twelve metres to stop from a sprint.
        internal static float Grip(float gravity) => Clamp(Sqrt(Max(0,gravity)/1.8f),.79f,1.15f);
        // The same step carries farther where less pulls it down.
        internal static float Lope(float gravity) => 1.16f/Grip(gravity);

        // Effort is 1 for a rested pilot with free hands.
        internal static Legs For(bool deck,float gravity,float effort,WalkStyle style,bool sprinting=false)
        {
            var l=deck ? Deck : Ground;
            float all=effort*(deck ? 1 : Grip(gravity))*(style==WalkStyle.Heavy ? .62f : 1);
            // The first quarter second matters in a short aisle. Push harder
            // from the first footfall, even before reaching walking speed.
            float drive=sprinting ? 1.35f : 1;
            return new(l.kick*Sqrt(all)*drive,l.push*all*drive,l.tire*all,l.brake*all,l.slack*all,l.turn*all);
        }

        // Sideways is careful and backwards is slow. Only somebody who runs
        // ahead, or nearly, can sprint. Input is in the body's own axes.
        internal static float Pace(Vector3 input,float walk,float sprint)
        {
            float size=input.magnitude;
            if(size<1e-4f) return 0;
            float ahead=input.z/size;
            return Lerp(walk,sprint,SmoothStep(0,1,InverseLerp(.42f,.64f,ahead)))*(.85f+.15f*ahead);
        }

        // Moves the speed towards the wanted one and returns the way covered.
        // Short inner steps make 30 and 120 frames a second walk the same line.
        // Hold is the least braking when nothing is wanted, for a body that has
        // to stop in front of something.
        internal Vector3 Drive(ref Vector3 speed,Vector3 wanted,float dt,float hold=0)
        {
            if(dt<=0) return Vector3.zero;
            if(turn<=0) return speed*dt;
            float goal=wanted.magnitude;
            if(goal==0 && speed==Vector3.zero) return speed=Vector3.zero;
            var heading=goal>0 ? wanted/goal : speed.normalized;
            float along=Vector3.Dot(speed,heading);

            // Brake across the new heading independently. Otherwise a higher
            // forward target keeps a released strafe alive for longer.
            var side=speed-heading*along;
            var remaining=Vector3.MoveTowards(side,Vector3.zero,turn*dt);
            var drift=(side+remaining)*(.5f*Min(dt,side.magnitude/turn));

            if(speed==Vector3.zero) along=Min(kick,goal);
            int n=Max(1,CeilToInt(dt*240-.01f));
            float h=dt/n, distance=0;
            for(int i=0;i<n;i++)
            {
                float left=goal-along;
                if(Abs(left)<1e-5f) { along=goal; distance+=goal*h*(n-i); break; }
                float rate=along<0 ? turn : left>0 ? push-tire*along : Max(brake-slack*along,hold);
                float t=rate>0 ? Min(h,Abs(left)/rate) : h;
                float next=MoveTowards(along,goal,rate*h);
                distance+=(along+next)*(.5f*t)+goal*(h-t);
                along=next;
            }
            speed=remaining+(along==goal ? wanted : heading*along);
            return drift+heading*distance;
        }

        // Metres to a step. One formula for the pilot, crew mates and the crowd.
        internal static float Stride(float speed,float3 way,float lope) =>
            (.41f+.255f*speed)*lope*(1-.3f*math.abs(way.x)-.11f*math.max(0,-way.z));
        internal static float OldStride(float speed,Vector3 way) =>
            (.42f+.159f*speed)*(1-.16f*Abs(way.x)-.11f*Max(0,-way.z));

        // A boot stands still on the ground for as long as the leg can reach, and
        // swings for the rest. Longer steps than two reaches leave a moment with
        // both boots in the air. Contact is the part of a step it stands. The leg
        // that runs out first, to the side or ahead, takes the whole boot along,
        // or a diagonal step would drag it. Short reaches to the side keep one
        // boot from crossing the other.
        internal static float Contact(float3 way,float stride)
        {
            float side=.055f+.075f*math.abs(way.x), ahead=way.z<0 ? .27f : .315f;
            return math.min(1,2*math.min(side/math.max(1e-4f,math.abs(way.x)*stride),ahead/math.max(1e-4f,math.abs(way.z)*stride)));
        }
        // Where the boot is, in strides along the way.
        internal static float Stroke(float phase,float stand) =>
            .5f*stand*(phase<stand ? 1-2*phase/stand : 2*math.smoothstep(stand,2,phase)-1);
        // How high it swings, from 0 to 1. A runner's boot leaves the ground at once.
        internal static float Lift(float arc,float stand) => arc*math.lerp(1,arc,stand);
        // The way since the last footfall stays when the stride changes, so the
        // boot on the ground does. Only the rest of the step gets longer or shorter.
        internal static float Next(float phase,float distance,float was,float stride)
        {
            float whole=math.floor(phase), part=phase-whole;
            return whole+math.max(part,(part*was+distance)/stride);
        }
        // Somebody who stops brings one boot home and then the other, the one in
        // the air first. One where a boot walks, zero where it stands at rest.
        internal static float Settle(float weight,float phase) =>
            math.smoothstep(0,1,2*weight-.5f+.5f*math.sin(math.PI*phase));
        // It steps there and does not slide.
        internal static float Home(float weight,float reach) => .22f*math.abs(reach)*math.sin(math.PI*weight);
        // Legs walk or stand. Slow steps are short, not half made.
        internal static float Drive(float speed) => math.saturate((speed-.05f)/.25f);
    }

    // What the hips do between boots and eye: they give when the ground rises or
    // drops by a step, and take a landing in the knees. Closed forms, so the frame
    // rate does not matter. Never faster than the ground, and never a bounce.
    internal struct Knees
    {
        const float Follow=.07f, Down=.045f, Up=.1f;
        // A step the eyes have not caught up with yet.
        float step, shock, bend;
        // Metres above or below where the boots would put them.
        // It runs up to its limits softly, or the foot of a slope would jolt the eye.
        internal float Step => step<0 ? -.12f*(float)System.Math.Tanh(-step/.12f) : .05f*(float)System.Math.Tanh(step/.05f);
        internal float Bend => bend;

        // Two centimetres for each m/s, at most ten.
        internal void Land(float speed) => shock=Min(.1f,.02f*speed)*1.93f;

        internal void Tick(float climbed,float dt)
        {
            float keep=Exp(-dt/Follow);
            step=Clamp(step*keep-climbed*(Follow/dt)*(1-keep),-.4f,.4f);
            float a=Exp(-dt/Up), b=Exp(-dt/Down);
            bend=bend*b+shock*Up/(Up-Down)*(a-b);
            shock*=a;
        }
    }
}
