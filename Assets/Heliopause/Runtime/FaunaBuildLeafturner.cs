using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // A metre of the sculpt, two centimetres in the game.
        static partial void Leafturner(ref FaunaBuild b) => b=new() {
            Name="Leafturner",Size=.02f,Bulk=3,Height=.40f,Stride=LeafturnerMotion.Stride,
            Feet=new Vector3[]{new(.13f,0,.35f),new(.26f,0,0),new(.13f,0,-.43f)},
            Chest=new(0,.23f,-.05f),Girth=new(.27f,.17f,.42f),Nape=new(0,.18f,.27f),Head=new(0,.13f,.38f),Cranium=new(.13f,.10f,.12f),
            Pose=(bones,_,id)=>new LeafturnerMotion(bones,id)
        };
    }

    // A crawler of the leaf litter on twenty-eight legs. It opens a gap as flat-backed
    // millipedes do: the wedge of the head goes in low, then the legs straighten and the
    // back lifts what lies on it (Manton 1954, doi.org/10.1111/j.1096-3642.1954.tb02211.x).
    // Most legs stand at any moment, both of a pair step together, and the wave of steps
    // runs from tail to head. Phase turns once for every Stride of ground, in body lengths.
    internal sealed class LeafturnerMotion : IFaunaPose
    {
        internal const float Stride=.11f, Pace=.006f;
        // FaunaAct.Shove: scoop to the floor, in under the tip, up, held while it shreds, down.
        internal const float Lifting=Held+1.1f;
        const float Lowered=.6f, Under=1.5f, Raised=2.7f, Held=5.3f;
        // Front edge of the scoop in the sculpt.
        internal static readonly Vector3 Lip=new(0,.046f,.484f);
        const float Duty=.68f, Wave=.5f; // Share of a step a claw stands, and body lengths from one lifted group to the next
        const float Bow=12.5f, Low=.045f; // Degrees that bring the scoop to the floor, or how far the body sinks to do the same
        // leafturner.py writes the joints in this order, then hip, knee and claw of each leg.
        internal const int Head=4, Legs=7;
        const int Root=0,Tail=1,Chest=3,Feeler=5;

        readonly FaunaRig.Bone[] bones;
        readonly Matrix4x4[] trunk=new Matrix4x4[Legs];
        readonly Vector3[] claws;
        readonly float own;
        FaunaContact animal;
        float going,low,shy,work,age,nibble,curve,bend;
        bool begun;

        internal LeafturnerMotion(FaunaRig.Bone[] bones,uint id)
        {
            this.bones=bones;
            own=id%17;
            claws=new Vector3[(bones.Length-Legs)/3];
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=begun?Max(0,seconds-Seconds):100;
            begun=true;
            Seconds=seconds;
            animal=a;
            void Ease(ref float value,float to,float rate) => value=Lerp(value,to,1-Exp(-rate*dt));
            bool moves=a.Speed>.0001f, lifts=a.Act==FaunaAct.Shove && a.ActAge<Lifting;
            float fear=Max(a.Alarm,a.Act==FaunaAct.Freeze?1:0);
            if(lifts) age=a.ActAge;
            Ease(ref going,moves?1:0,14);
            // Down at a stroke when frightened, up again by and by.
            Ease(ref shy,fear,fear>shy?16:1.6f);
            Ease(ref low,Max(a.Rest,shy),shy>.3f?16:2.5f);
            Ease(ref work,lifts?1:0,lifts?12:5);
            Ease(ref nibble,!moves && !lifts?a.Graze:0,5);
            // A claw that stands keeps its place, so the turn of a step only changes while it walks.
            float scale=Max(.001f,a.Scale);
            if(moves) Ease(ref curve,Clamp(a.TurnRate*Stride*scale/a.Speed,-.4f,.4f),6);
            Ease(ref bend,moves?Clamp(a.TurnRate,-1.5f,1.5f)*7:0,4);
        }

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift) =>
            Matrix4x4.TRS(pivot+shift-rotation*pivot,rotation,Vector3.one);

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        static float Step(float from,float to,float t) => SmoothStep(0,1,(t-from)/(to-from));

        public void Write(Span<Vector4> rows)
        {
            float t=Seconds, u=animal.Phase/(2*PI);
            float ends=1-Step(Held,Lifting,age);
            float dip=work*Step(0,Lowered,age)*ends, wedge=work*Step(Lowered,Under,age)*ends, raise=work*Step(Under,Raised,age)*ends;
            Place(u);
            // It strains as the leaf comes off the ground, less once it hangs.
            float strain=raise*(1.4f-raise)*.0016f*Sin(43*t);
            float still=(1-going)*(1-work), shreds=Max(nibble,raise*Step(Raised,Raised+.4f,age));
            float sink=Low*low-.002f*still*Sin(1.9f*t+own)-.0015f*going*Sin(4*PI*u)-strain;
            // The plates slide apart as it pushes in, so the hind legs keep their stand.
            // Never pull a claw off the ground. If one is out of reach the body gives way.
            for(int pass=0;pass<3;pass++)
            {
                trunk[Root]=Turn(new Vector3(0,.17f,-.25f),Quaternion.Euler(-2*raise,0,still*.8f*Sin(.53f*t+own)),new Vector3(0,-sink,.022f*wedge));
                trunk[Chest]=trunk[Root]*Turn(bones[Chest].Pivot,Quaternion.Euler(-2.5f*raise,.5f*bend,0),new Vector3(0,0,.014f*wedge));
                for(int i=0;i<2;i++)
                    trunk[Tail+i]=trunk[Root+i]*Turn(bones[Tail+i].Pivot,Quaternion.Euler(0,-.5f*bend,0),new Vector3(0,0,-.011f*wedge));
                float short_=0;
                for(int leg=0;leg<claws.Length;leg++)
                {
                    int first=Legs+3*leg;
                    float reach=.995f*((bones[first+1].Pivot-bones[first].Pivot).magnitude+(bones[first+2].Pivot-bones[first+1].Pivot).magnitude);
                    var hip=trunk[bones[first].Parent].MultiplyPoint3x4(bones[first].Pivot);
                    var away=claws[leg]-hip;
                    float flat=away.x*away.x+away.z*away.z;
                    short_=Max(short_,-away.y-Sqrt(Max(0,reach*reach-flat)));
                }
                if(short_<=0) break;
                sink+=short_;
            }

            // The scoop skims the floor as it walks, meets it to go under a leaf, then tips it up.
            float bow=Lerp(4+3*going,Bow,Max(dip,nibble))*(1-raise)-12*raise;
            bow=Min(bow,Bow*(1-Clamp01(sink/Low)))+shreds*1.4f*Sin(19*t)*(.6f+.4f*Sin(2.3f*t));
            float gaze=still*(1-low)*6*Sin(.61f*t+own)*Sin(.23f*t+2*own)+.5f*bend;
            trunk[Head]=trunk[Chest]*Turn(bones[Head].Pivot,Quaternion.Euler(bow,gaze,0),Vector3.zero);
            for(int i=0;i<2;i++)
            {
                // The feelers tap ahead in turn. In fear they lie back.
                float side=2*i-1, tap=Sin((3.1f+2.6f*going)*t+own+side*1.3f);
                var turn=Quaternion.Euler(Lerp(5*tap-7*raise,-28,shy),side*Lerp(6*Sin(1.7f*t+own+side),14,shy),0);
                trunk[Feeler+i]=trunk[Head]*Turn(bones[Feeler+i].Pivot,turn,Vector3.zero);
            }
            for(int i=0;i<Legs;i++) Put(rows,i,trunk[i]);

            for(int leg=0;leg<claws.Length;leg++)
            {
                int first=Legs+3*leg;
                Vector3 hip=bones[first].Pivot,knee=bones[first+1].Pivot,claw=bones[first+2].Pivot;
                var body=trunk[bones[first].Parent];
                var from=body.MultiplyPoint3x4(hip);
                float upper=(knee-hip).magnitude, lower=(claw-knee).magnitude;
                var aim=claws[leg]-from;
                float d=Clamp(aim.magnitude,Abs(upper-lower)+.001f,.999f*(upper+lower));
                var way=aim.normalized;
                float along=(upper*upper-lower*lower+d*d)/(2*d);
                // Knees stay out and up, on the side where the sculpt has them.
                var bent=Vector3.ProjectOnPlane(body.MultiplyVector(Vector3.ProjectOnPlane(knee-hip,claw-hip)),way).normalized;
                var mid=from+way*along+bent*Sqrt(Max(0,upper*upper-along*along));
                Put(rows,first,Turn(hip,Quaternion.FromToRotation(knee-hip,mid-from),from-hip));
                Put(rows,first+1,Turn(knee,Quaternion.FromToRotation(claw-knee,from+way*d-mid),mid-knee));
                Put(rows,first+2,Matrix4x4.Translate(from+way*d-claw));
            }
        }

        // Where each claw is. Phase alone says so: when it stops, all that stand keep their
        // place, and those in the air come down where they are.
        void Place(float u)
        {
            Vector2 d=animal.Travel.sqrMagnitude>.0001f?animal.Travel:Vector2.up;
            for(int leg=0;leg<claws.Length;leg++)
            {
                var home=bones[Legs+3*leg+2].Pivot;
                float beat=Repeat(u-home.z/Wave,1);
                bool stands=beat<Duty;
                float s=stands?beat/Duty:(beat-Duty)/(1-Duty);
                float ahead=Duty*(stands?.5f-s:SmoothStep(-.5f,.5f,s));
                var at=Quaternion.Euler(0,curve*ahead*Rad2Deg,0)*home+new Vector3(d.x,0,d.y)*(Stride*ahead);
                at.y=stands?0:.034f*going*Sin(PI*s);
                claws[leg]=at;
            }
        }

        public float Seconds {get;private set;}
        public float Lungs=>0;
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }
}
