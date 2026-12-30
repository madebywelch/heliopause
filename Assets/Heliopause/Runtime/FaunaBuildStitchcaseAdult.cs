using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // A metre of the sculpt is a body from brow to tail.
        static partial void StitchcaseAdult(ref FaunaBuild b) => b=new() {
            Name="StitchcaseAdult",Size=StitchcaseAdultMotion.Size,Bulk=2.5f,Height=.40f,
            MotionBounds=new Bounds(new Vector3(0,.2f,0),Vector3.one*4),
            Feet=new Vector3[]{new(.315f,0,.475f),new(.50f,0,.01f),new(.42f,0,-.43f)},
            Chest=new(0,.24f,-.10f),Girth=new(.14f,.14f,.45f),Nape=new(0,.24f,.20f),Head=new(0,.23f,.32f),Cranium=new(.11f,.10f,.10f),
            Pose=(bones,_,id)=>new StitchcaseAdultMotion(bones,id)
        };
    }

    // The adult, for a few hours at dusk. StitchcaseEmergence fills in the contact: Rest is how
    // much of it still sits in the case, Maturity how far its wings have filled, Air spread,
    // beat and bank, Leap 1 off the stem, Grip the radius of the stem. Phase turns once
    // for each step it climbs, so a foot that holds the stem never slides.
    internal sealed class StitchcaseAdultMotion : IFaunaPose
    {
        internal const float Size=.026f;
        internal const float Pull=.009f; // Metres climbed in one turn of Phase
        internal const float Beats=10;   // A second. Slow for its size: Vesper pulls with a fifth of Earth's weight
        const float Duty=.62f;           // Share of a step that a foot stands
        // stitchcase_adult.py writes the joints in this order. Left comes before right.
        const int Root=0,Head=1,Tail=2,Feelers=4,Wings=10,Legs=22,Reed=40;
        // Where the claws are in the sculpt, where they hold a stem, lie in the case and hang in flight.
        static readonly Vector3[] Claws={new(.315f,.010f,.475f),new(.500f,.010f,.010f),new(.420f,.010f,-.430f)};
        static readonly Vector3[] Homes={new(.25f,0,.43f),new(.36f,0,.02f),new(.31f,0,-.36f)};
        static readonly Vector3[] Tucks={new(.085f,.115f,.43f),new(.12f,.10f,.16f),new(.10f,.10f,-.33f)};
        static readonly Vector3[] Trails={new(.10f,.06f,.33f),new(.20f,.02f,-.12f),new(.14f,.06f,-.50f)};

        readonly FaunaRig.Bone[] bones;
        readonly uint id;
        FaunaContact animal;

        internal StitchcaseAdultMotion(FaunaRig.Bone[] bones,uint id) => (this.bones,this.id)=(bones,id);

        // Nothing is remembered. The contact alone says how it stands, on every machine.
        public void Advance(in FaunaContact a,float seconds) => (animal,Seconds)=(a,seconds);

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift) =>
            Matrix4x4.TRS(pivot+shift-rotation*pivot,rotation,Vector3.one);
        static Vector3 Mirror(Vector3 point,float side) => new(side*point.x,point.y,point.z);
        static float Step(float from,float to,float t) => SmoothStep(0,1,(t-from)/(to-from));

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        public void Write(Span<Vector4> rows)
        {
            float scale=Max(.001f,animal.Scale),t=Seconds,own=id%17;
            float round=animal.Grip>0?animal.Grip/scale:30; // The stem in lengths of the sculpt
            float inside=animal.Rest,air=animal.Leap,grown=animal.Maturity,open=animal.Air.x;
            float u=Repeat(animal.Phase/(2*PI),1),stride=Pull/scale*Duty;
            float climbs=Clamp01(animal.Speed/.004f)*(1-air),still=(1-climbs)*(1-inside)*(1-air);
            // It pumps its body to fill the wings, then only breathes.
            float swells=4*grown*(1-grown),pump=(.5f+.5f*Sin(2.6f*t+own))*Lerp(.25f,1,swells);

            var root=Turn(bones[Root].Pivot,Quaternion.Euler(-3*swells*pump,2.5f*climbs*Sin(2*PI*u),3*climbs*Sin(2*PI*u)),
                new Vector3(.010f*climbs*Sin(2*PI*u),-.055f*inside-.012f*still*pump,0));
            Put(rows,Root,root);
            float look=still*13*Sin(.53f*t+own)*Sin(.23f*t+2*own)+5*climbs*Sin(PI*u*2+1);
            var head=root*Turn(bones[Head].Pivot,Quaternion.Euler(8*inside+3*still*Sin(.41f*t+own),look,0),Vector3.zero);
            Put(rows,Head,head);
            var tail=root;
            for(int i=0;i<2;i++)
            {
                tail*=Turn(bones[Tail+i].Pivot,Quaternion.Euler(-(3+4*i)*pump*(1-air)+3*inside-6*air,-2.5f*climbs*Sin(2*PI*u-.8f*i),0),Vector3.zero);
                Put(rows,Tail+i,tail);
            }

            for(int i=0;i<2;i++)
            {
                float side=2*i-1;
                // Laid back along the body in the case. Outside they reach ahead and feel the air in turn.
                float feel=(1-inside)*(1-.7f*air),sweep=feel*(10+6*climbs)*Sin((1.5f+1.6f*climbs)*t+own+1.9f*i);
                var last=head*Turn(bones[Feelers+3*i].Pivot,Quaternion.Euler(-166*SmoothStep(0,1,inside)-22*(1-inside)*(1-air)+sweep,
                    side*(23*inside+8*(1-inside)+4*feel*Sin(.9f*t+3*i+own)),0),Vector3.zero);
                Put(rows,Feelers+3*i,last);
                for(int k=1;k<3;k++)
                {
                    last*=Turn(bones[Feelers+3*i+k].Pivot,Quaternion.Euler(.45f*feel*(10+6*climbs)*Sin((1.5f+1.6f*climbs)*t+own+1.9f*i-.7f*k)+7*inside,side*3*feel,0),Vector3.zero);
                    Put(rows,Feelers+3*i+k,last);
                }
            }

            float beat=2*PI*Beats*t,folded=1-SmoothStep(0,1,open);
            for(int wing=0;wing<2;wing++)
            for(int i=0;i<2;i++)
            {
                float side=2*i-1;
                int first=Wings+6*wing+3*i;
                float late=beat-.35f*wing,flap=animal.Air.y*(56*Sin(late)+6),twist=animal.Air.y*22*Cos(late);
                // Folded, a pair makes a steep roof: the front edge low at the flank, the back edges
                // meeting over the spine, the hind wings under the fore wings.
                float yaw=Lerp(-6+8*wing,wing==0?85:87,folded),roof=(wing==0?-64:-58)*folded;
                var turn=Quaternion.AngleAxis(side*(roof+flap+10*(1-folded)),Vector3.forward)*Quaternion.AngleAxis(side*yaw,Vector3.up)*
                    Quaternion.AngleAxis(twist,Vector3.right);
                var shift=folded*new Vector3(side*(wing==0?.075f:.050f),wing==0?-.085f:-.090f,0);
                // Wet from the case the wings are short, crumpled pads. They fill from the hinge outwards.
                float full=Step(0,.85f,grown);
                var size=new Vector3(Lerp(.27f,1,full),1,Lerp(.38f,1,Step(.05f,.95f,grown))*(wing==1?Lerp(1,.72f,folded):1));
                var pivot=bones[first].Pivot;
                var last=root*Matrix4x4.TRS(pivot+shift,turn,size)*Matrix4x4.Translate(-pivot);
                Put(rows,first,last);
                for(int k=1;k<3;k++)
                {
                    float filled=k==1?Step(.15f,.75f,grown):Step(.40f,1,grown);
                    float curl=(k==1?-58:96)*(1-filled)*(1-.4f*inside),limp=-9*swells;
                    last*=Turn(bones[first+k].Pivot,Quaternion.Euler(0,0,side*(curl+limp-animal.Air.y*11*Cos(late-.5f*k))),Vector3.zero);
                    Put(rows,first+k,last);
                }
            }

            for(int leg=0;leg<6;leg++)
            {
                int pair=leg/2,first=Legs+3*leg;
                float side=2*(leg&1)-1;
                // The front and hind feet of one side hold together with the middle foot of the other.
                float s=Repeat(u+((leg+pair)&1)*.5f,1);
                bool holds=s<Duty;
                s=holds?s/Duty:(s-Duty)/(1-Duty);
                float along=stride*(holds?.5f-s:SmoothStep(-.5f,.5f,s)),raised=holds?0:.075f*Sin(PI*s);
                Vector3 hip=bones[first].Pivot,knee=bones[first+1].Pivot,toes=bones[first+2].Pivot;
                // Round the stem by the length of its arc.
                var home=Homes[pair];
                float bow=home.x/round,tall=round+raised;
                var foot=new Vector3(side*tall*Sin(bow),tall*Cos(bow)-round,home.z+along);
                var level=Quaternion.AngleAxis(-side*bow*Rad2Deg,Vector3.forward);
                // The front pair comes out of the case first.
                float tucked=Step(.62f-.27f*pair,.84f-.27f*pair,inside);
                foot=Vector3.Lerp(foot,root.MultiplyPoint3x4(Mirror(Tucks[pair],side)),tucked);
                foot=Vector3.Lerp(foot,root.MultiplyPoint3x4(Mirror(Trails[pair],side)),air);
                level=Quaternion.Slerp(level,Quaternion.Euler(pair==2?70*air:-20*tucked+50*air,0,0),Max(tucked,air));
                var ankle=foot+level*(toes-Mirror(Claws[pair],side));
                var from=root.MultiplyPoint3x4(hip);
                float upper=(knee-hip).magnitude,lower=(toes-knee).magnitude;
                var aim=ankle-from;
                float d=Clamp(aim.magnitude,Abs(upper-lower)+.001f,.999f*(upper+lower));
                ankle=from+aim.normalized*d;
                float reach=(upper*upper-lower*lower+d*d)/(2*d);
                // Knees stand out to the side, but press against the flanks inside the case.
                var out_=Vector3.ProjectOnPlane(new Vector3(side*Lerp(.75f,.15f,tucked),1,pair==2?-.25f:.1f),aim).normalized;
                var mid=from+aim.normalized*reach+out_*Sqrt(Max(0,upper*upper-reach*reach));
                Put(rows,first,Turn(hip,Quaternion.FromToRotation(knee-hip,mid-from),from-hip));
                Put(rows,first+1,Turn(knee,Quaternion.FromToRotation(toes-knee,ankle-mid),mid-knee));
                Put(rows,first+2,Turn(toes,level,ankle-toes));
            }
            StitchcaseMotion.Tie(rows,Reed,in animal,animal.Grip>0?1-air:0);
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
