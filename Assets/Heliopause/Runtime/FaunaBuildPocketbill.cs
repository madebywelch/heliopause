using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Pocketbill(ref FaunaBuild b) => b=new() {
            // Keep the shadow-casting mesh through the 12 m alarm range at 60 degrees.
            Name="Pocketbill",Size=.17f,Bulk=1.4f,Height=.56f,Stride=PocketbillMotion.Period,Feet=new Vector3[]{new(.155f,0,-.03f)},
            Chest=new(0,.35f,-.08f),Girth=new(.24f,.2f,.36f),Nape=new(0,.37f,.13f),Head=new(0,.38f,.3f),Cranium=new(.11f,.12f,.2f),
            Pose=(bones,_,id)=>new PocketbillMotion(bones,id)
        };
    }

    // A bird on two legs that hops. Phase turns once for each hop and is zero in the
    // middle of a stance, so a hop that starts or ends there has its feet under it.
    // Whoever moves it covers Speed*Period of ground for each turn.
    internal sealed class PocketbillMotion : IFaunaPose
    {
        // Hoppers keep the beat and lengthen the leap when they hurry
        // (Dawson and Taylor 1973, doi.org/10.1038/246313a0).
        internal const float Period=.5f, Pace=.36f;
        const float Reach=.045f; // metres of ground that a planted foot passes
        // pocketbill.py writes the joints in this order.
        const int Root=0,Head=1,Jaw=2,Nut=3,Tail=4,Plume=5,Legs=7;
        const float Shut=-14, Around=9; // Jaw, from the sculpted gape
        static readonly Vector3 Tip=new(0,.304f,.498f);

        readonly FaunaRig.Bone[] bones;
        readonly uint id;
        FaunaContact animal;
        float hop,dig,tamp,crouch,alert,watch,gape,yaw,tilt;
        bool begun;

        internal PocketbillMotion(FaunaRig.Bone[] bones,uint id) => (this.bones,this.id)=(bones,id);

        // A bird holds its head still and moves it in jerks. Degrees to the right at rest,
        // the same on every machine, for whoever asks what it can see.
        internal static float Glance(uint id,float seconds)
        {
            uint n=(uint)FloorToInt(seconds/.9f+id%7*.13f)*2654435761u^id*2246822519u;
            n=(n^n>>15)*2246822519u;
            return ((n>>16)/65535f-.5f)*76;
        }

        static float Sweep(float age,float dig,float tamp) =>
            dig*13*Sin(age*2.2f*PI)+tamp*9*Sin(age*1.5f*PI);

        // Publish the same neck turn to the rig and the sight test, including
        // the sideways stroke while the bill is down.
        internal static void Look(ref FaunaContact a,float seconds)
        {
            bool dig=a.Act==FaunaAct.Dig, tamp=a.Act==FaunaAct.Tamp;
            float yaw=dig || tamp?Sweep(a.ActAge,dig?1:0,tamp?1:0):
                a.Speed>.01f?0:Glance(a.Id,seconds);
            a.Gaze.Turn=yaw;
            a.Gaze.Bow=dig || tamp?1:0;
            float angle=yaw*Deg2Rad;
            a.Gaze.Facing=a.Direction*Cos(angle)+new Vector2(a.Direction.y,-a.Direction.x)*Sin(angle);
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=begun?Max(0,seconds-Seconds):100;
            begun=true;
            Seconds=seconds;
            animal=a;
            void Ease(ref float value,float to,float rate) => value=Lerp(value,to,1-Exp(-rate*dt));
            bool moves=a.Speed>.01f, digs=!moves && a.Act==FaunaAct.Dig, tamps=!moves && a.Act==FaunaAct.Tamp;
            float low=moves?0:Max(a.Rest,a.Act==FaunaAct.Freeze?1:0);
            Ease(ref hop,moves?1:0,26);
            Ease(ref dig,digs?1:0,11);
            Ease(ref tamp,tamps?1:0,11);
            Ease(ref crouch,low,12);
            Ease(ref alert,Max(a.Vigilance,a.Alarm)*(1-low),14);
            Ease(ref watch,a.Act==FaunaAct.Watch?1-low:0,30);
            Ease(ref gape,a.Nut?1:0,18);
            bool rests=!moves && !digs && !tamps && low==0;
            float look=rests?Glance(id,seconds):0;
            Ease(ref yaw,a.Gaze.Turn!=0?a.Gaze.Turn:look,24);
            Ease(ref tilt,rests?.22f*Glance(id+1,seconds):0,24);
        }

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift) =>
            Matrix4x4.TRS(pivot+shift-rotation*pivot,rotation,Vector3.one);

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        public void Write(Span<Vector4> rows)
        {
            float scale=Max(.01f,animal.Scale), speed=Max(.01f,animal.Speed);
            // Routes end on whole half-second beats. Fit two hops into each
            // beat under Earth pull so it still lands on time and on its feet.
            float gravity=Orbit.GravityAt(0);
            int hops=Max(1,RoundToInt(Sqrt(gravity/1.8f)));
            float period=Period/hops;
            // One hop: planted for the first share of it, then thrown and falling freely.
            float duty=Min(.3f,Reach/(speed*period)), air=(1-duty)*period;
            float u=Repeat(animal.Phase*hops/(2*PI)+duty*.5f,1);
            bool flies=u>=duty;
            float s=flies?(u-duty)/(1-duty):u/duty;
            float half=.5f*duty*period*speed/scale;
            float rise=flies?gravity*air*air*.5f*s*(1-s)/scale:-gravity*air*.5f*duty*period/PI*Sin(PI*s)/scale;
            float swing=SmoothStep(0,1,s);
            float ahead=flies?Lerp(-half,half,swing):half*(1-2*s);
            float pitch=hop*Lerp(flies?-9:7,flies?7:-9,swing);

            // Digging is a circle of the bill: in ahead of the feet, raked back, out.
            float stroke=animal.ActAge*2.2f*2*PI, pat=animal.ActAge*3*2*PI;
            float rake=dig*.026f*Sin(stroke);
            float press=tamp*Max(0,-Sin(pat));
            float work=Max(dig,tamp);
            float sink=.135f*crouch+.05f*dig+.03f*tamp+.012f*press-.035f*alert*(1-work);
            var shift=new Vector3(0,hop*rise-sink,rake-.02f*tamp);
            pitch+=20*dig+15*tamp+6*crouch-11*alert*(1-work);
            var root=Turn(bones[Root].Pivot,Quaternion.Euler(pitch,0,0),shift);
            Put(rows,Root,root);

            // Bend the neck by what puts the tip of the bill at this height.
            float tip=dig*(-.004f+.034f*Cos(stroke))+tamp*(.012f+.06f*Max(0,Sin(pat)));
            var arm=Tip-bones[Head].Pivot;
            float drop=root.MultiplyPoint3x4(bones[Head].Pivot).y-tip/Max(.01f,dig+tamp);
            float bow=Rad2Deg*(Asin(Clamp(drop/arm.magnitude,-1,1))-Atan2(-arm.y,arm.z));
            float level=-pitch*.85f-3*alert+4*crouch;
            // Rake soil from either side, then pat along the filled hole.
            float turn=animal.Gaze.Facing!=Vector2.zero?animal.Gaze.Turn:
                (1-work)*yaw+Sweep(animal.ActAge,dig,tamp);
            var head=root*Turn(bones[Head].Pivot,Quaternion.Euler(Lerp(level,bow-pitch,work),turn,(1-work)*tilt),Vector3.zero);
            Put(rows,Head,head);
            var jaw=head*Turn(bones[Jaw].Pivot,Quaternion.Euler(Lerp(Shut,Around,gape)+(1-gape)*dig*5*(1+Cos(stroke)),0,0),Vector3.zero);
            Put(rows,Jaw,jaw);
            var nut=bones[Nut].Pivot;
            Put(rows,Nut,jaw*Matrix4x4.TRS(nut*(1-gape),Quaternion.identity,Vector3.one*gape));
            float wag=hop*13*Sin(2*PI*u)-14*work+9*crouch-10*alert+2*Sin(Seconds*2.1f);
            Put(rows,Tail,root*Turn(bones[Tail].Pivot,Quaternion.Euler(wag-.5f*pitch,0,0),Vector3.zero));
            // Plumes stand when it is wary, lie flat when it hides and nod behind every jolt.
            float fan=16*alert-7*crouch-hop*9*Sin(2*PI*u-.9f)+4*dig*Sin(stroke-1)+5*tamp*Sin(pat-1)+1.5f*Sin(Seconds*3+id%9);
            // The longest tips sweep back 54 degrees from vertical. Allow for the raised chin on alarm.
            fan=Lerp(fan,54-pitch-level,watch);
            for(int i=0;i<2;i++)
                Put(rows,Plume+i,head*Turn(bones[Plume+i].Pivot,Quaternion.Euler(fan,0,(i==0?1:-1)*8*alert),Vector3.zero));

            for(int leg=0;leg<2;leg++)
            {
                int first=Legs+4*leg;
                Vector3 hip=bones[first].Pivot,knee=bones[first+1].Pivot,ankle=bones[first+2].Pivot,toes=bones[first+3].Pivot;
                var from=root.MultiplyPoint3x4(hip);
                // In the air the feet trail, fold and reach forward for the ground.
                var foot=toes+new Vector3(0,flies?hop*(rise+.05f*Sin(PI*s)*Sin(PI*s)):0,hop*ahead);
                float curl=flies?hop*(34*Sin(PI*Min(1,s*1.4f))-8*Sin(PI*s*s)):0;
                float upper=(knee-hip).magnitude, lower=(ankle-knee).magnitude;
                // The heel sinks with the body and lifts as the leg pushes off.
                float heel=Clamp((from.y-foot.y-(hip.y-toes.y))*190,-34,40)+(flies?0:hop*22*s*s);
                Vector3 heeled=foot+Quaternion.Euler(heel,0,0)*(ankle-toes);
                for(int i=0;i<8 && (heeled-from).magnitude>.985f*(upper+lower);i++)
                    heeled=foot+Quaternion.Euler(heel+=7,0,0)*(ankle-toes);
                var aim=heeled-from;
                float d=Clamp(aim.magnitude,Abs(upper-lower)+.001f,.999f*(upper+lower));
                float along=(upper*upper-lower*lower+d*d)/(2*d);
                var bend=Vector3.ProjectOnPlane(new Vector3(knee.x-hip.x,0,1),aim).normalized;
                var mid=from+aim.normalized*along+bend*Sqrt(Max(0,upper*upper-along*along));
                Put(rows,first,Turn(hip,Quaternion.FromToRotation(knee-hip,mid-from),from-hip));
                Put(rows,first+1,Turn(knee,Quaternion.FromToRotation(ankle-knee,heeled-mid),mid-knee));
                Put(rows,first+2,Turn(ankle,Quaternion.Euler(heel,0,0),heeled-ankle));
                Put(rows,first+3,Turn(toes,Quaternion.Euler(curl,0,0),foot-toes));
            }
        }

        public float Seconds {get;private set;}
        public float Lungs=>.5f+.5f*Sin(Seconds*(hop>.5f?9:5));
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }
}
