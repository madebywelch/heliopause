using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // The larva is one metre of the sculpt and its case 1.85, seven centimetres in all.
        static partial void Stitchcase(ref FaunaBuild b) => b=new() {
            Name="Stitchcase",Size=.03f,Bulk=2,Height=.57f,Stride=StitchcaseMotion.Period,
            Feet=new Vector3[]{new(.32f,0,.50f),new(.46f,0,.22f),new(.46f,0,.02f)},
            Chest=new(0,.27f,-.85f),Girth=new(.29f,.29f,.95f),Nape=new(0,.23f,.10f),Head=new(0,.21f,.28f),Cranium=new(.19f,.19f,.2f),
            Pose=(bones,_,id)=>new StitchcaseMotion(bones,id)
        };
    }

    // A water larva in a case of reed. It hauls the case in pulls: the legs walk on while
    // the case lies still, then it is dragged after them. Phase turns once for each pull,
    // and whoever moves it covers Speed*Period of ground in that time.
    // It cuts a strip to length and fastens it to the front rim, where such cases grow
    // (Hansell 1972, doi.org/10.1111/j.1469-7998.1972.tb01728.x).
    internal sealed class StitchcaseMotion : IFaunaPose
    {
        internal const float Period=1.1f, Pace=.009f;
        // One strip, from the ground to the rim. FaunaAct.Sew lasts this long.
        internal const float Sewing=Tight+.8f;
        const float Held=.8f, Cut=3.5f, Laid=4.8f, Tight=8.2f;
        const float Gape=30; // Degrees that each half of a torn case leans out
        const float Stuck=.45f, Duty=.62f; // Shares of a pull: the case lies still, a foot stands
        const float Deep=.8f, Rest=.1f, Mouth=-.13f; // How far it draws back, how far it sits in at ease, and where the case opens
        // stitchcase.py writes the joints in this order, stitchcase_split.py the last three.
        const int Root=0,Head=1,Jaw=2,Plume=4,Tail=6,Case=8,Strip=9,Silk=10,Legs=11,Halves=29,Reed=31;
        static readonly Vector3 Lips=new(0,.105f,.41f);
        static readonly Vector3[] Homes={new(.32f,0,.50f),new(.46f,0,.22f),new(.46f,0,.02f)};
        static readonly Vector3[] Tucks={new(.10f,.07f,.42f),new(.15f,.05f,.26f),new(.15f,.05f,.08f)};

        readonly FaunaRig.Bone[] bones;
        readonly uint id;
        FaunaContact animal;
        float pull,hide,sew,chew,thread;
        bool begun;

        internal StitchcaseMotion(FaunaRig.Bone[] bones,uint id) => (this.bones,this.id)=(bones,id);

        // A step shakes the bed further than a boot that stands still.
        internal static bool Hides(float metres,float speed) => metres<.12f+.5f*Min(1,speed);

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=begun?Max(0,seconds-Seconds):100;
            begun=true;
            Seconds=seconds;
            animal=a;
            void Ease(ref float value,float to,float rate) => value=Lerp(value,to,1-Exp(-rate*dt));
            float deep=Max(Max(a.Rest,a.Alarm),a.Act==FaunaAct.Freeze?1:.3f*a.Vigilance);
            // In at a stroke, out again by and by.
            hide=MoveTowards(hide,deep,dt*(deep<hide?.3f:deep>.5f?7:1.2f));
            bool sews=a.Act==FaunaAct.Sew && deep<.5f;
            if(sews) thread=a.ActAge;
            Ease(ref pull,a.Speed>.0001f?1:0,9);
            Ease(ref sew,sews?1:0,sews?9:5);
            Ease(ref chew,a.Speed<.0001f && !sews?a.Graze:0,5);
        }

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift,float size=1) =>
            Matrix4x4.TRS(pivot+shift-rotation*pivot*size,rotation,Vector3.one*size);

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        // What the shader needs to sway with a stem. Holds runs from 1 to 0 as it lets go.
        internal static void Tie(Span<Vector4> rows,int joint,in FaunaContact a,float holds)
        {
            rows[3*joint]=new Vector4(a.Reed.x,a.Reed.y,a.Reed.z,holds);
            rows[3*joint+1]=new Vector4(a.Reed.w,0,0,0);
            rows[3*joint+2]=default;
        }

        static float Step(float from,float to,float t) => SmoothStep(0,1,(t-from)/(to-from));

        public void Write(Span<Vector4> rows)
        {
            float scale=Max(.001f,animal.Scale), u=Repeat(animal.Phase/(2*PI),1);
            float ground=pull*Min(.35f,animal.Speed*Period/scale); // Covered in one pull
            float drag=Max(0,(u-Stuck)/(1-Stuck));
            float behind=ground*(.2f+(u<Stuck?-u:Lerp(-Stuck,0,SmoothStep(0,1,drag))));
            // The mouth lifts off the bed while the case slides on its tail.
            var shell=Turn(bones[Case].Pivot,Quaternion.Euler(-3.5f*pull*Sin(PI*drag),0,2*pull*Sin(2*PI*u)),new Vector3(0,0,behind));
            Put(rows,Case,shell);
            for(int i=0;i<2;i++) Put(rows,Halves+i,shell);
            Tie(rows,Reed,in animal,0);
            if(animal.Empty)
            {
                var gone=Matrix4x4.TRS(new Vector3(0,.15f,-1),Quaternion.identity,Vector3.zero);
                for(int i=0;i<Halves;i++) if(i!=Case) Put(rows,i,gone);
                for(int i=0;i<2;i++)
                    Put(rows,Halves+i,shell*Turn(bones[Halves+i].Pivot,Quaternion.Euler(0,0,(1-2*i)*Gape*animal.Split),Vector3.zero));
                Tie(rows,Reed,in animal,animal.Grip>0?1:0);
                return;
            }

            float inside=SmoothStep(0,1,hide), folded=Step(0,.5f,hide), open=1-inside;
            float work=sew*open, lay=work*Step(Cut,Laid,thread), hold=work*Step(0,Held,thread);
            float seam=Clamp01((thread-Laid)/(Tight-Laid)), stitch=lay*(thread<Tight?1:0);
            float back=Max(Deep*inside,Rest*(1-hold))+.32f*lay;
            float surge=.15f*ground*Sin(2*PI*u);
            // Inside it draws itself together and lies along the axis of the cone, which falls towards the tail.
            var root=Turn(bones[Root].Pivot,Quaternion.Euler(-7*inside,0,(1-inside)*1.5f*pull*Sin(2*PI*u)),
                new Vector3(0,.035f+.03f*lay-.04f*inside,Lerp(surge,behind,inside)-back))*Turn(bones[Root].Pivot,Quaternion.identity,Vector3.zero,1-.27f*inside);
            Put(rows,Root,root);

            float t=Seconds, own=id%17;
            float idle=open*(1-pull)*(1-work)*(1-chew);
            float nod=stitch*7*Sin(2*PI*6*seam)+chew*(15+4*Sin(9*t));
            float yaw=idle*16*Sin(.7f*t+own)*Sin(.31f*t+2*own)+pull*open*4*Sin(2*PI*u)+stitch*Lerp(-20,20,seam);
            float bow=Lerp(Lerp(0,14,hold),25,lay)+nod-3*pull+7*inside;
            var head=root*Turn(bones[Head].Pivot,Quaternion.Euler(bow,yaw,0),Vector3.zero);
            Put(rows,Head,head);
            float bite=Max(Max(chew,hold*(1-lay)),stitch), gape=5*idle*Max(0,Sin(.9f*t+own))+bite*(2+9*Sin((stitch>.5f?2*PI*6:0)*seam+(stitch>.5f?0:17*t)));
            float wave=(3+3*pull)*Sin(1.7f*t+own)-9*inside;
            for(int i=0;i<2;i++)
            {
                float side=2*i-1;
                Put(rows,Jaw+i,head*Turn(bones[Jaw+i].Pivot,Quaternion.Euler(0,side*gape,0),Vector3.zero));
                Put(rows,Plume+i,head*Turn(bones[Plume+i].Pivot,Quaternion.Euler(wave,side*.4f*wave,0),Vector3.zero));
            }
            // The abdomen narrows as it is drawn into the point of the cone.
            float thin=1-.30f*inside-.25f*lay;
            var belly=root;
            for(int i=0;i<2;i++)
            {
                var pivot=bones[Tail+i].Pivot;
                var bend=Quaternion.Euler(-4*open,(1-inside)*2*Sin(2*PI*u-i)*pull,0);
                belly*=Matrix4x4.Translate(pivot)*Matrix4x4.TRS(Vector3.zero,bend,i==0?new Vector3(thin,thin,1):Vector3.one)*Matrix4x4.Translate(-pivot);
                Put(rows,Tail+i,belly);
            }

            // The strip comes out of the silt, turns under the jaws and goes onto the rim.
            float turning=Clamp01((thread-Held)/(Cut-Held));
            var taken=Vector3.Lerp(new Vector3(0,-.02f,.60f),new Vector3(.05f*Sin(3*PI*turning),.10f,.52f),Step(.2f,Held,thread));
            var rim=shell.MultiplyPoint3x4(new Vector3(0,.045f,Mouth+Lerp(.05f,.005f,Step(Tight,Sewing,thread))));
            float over=Step(Cut,Laid,thread);
            var held=Vector3.Lerp(taken,rim,over)+new Vector3(0,.05f*Sin(PI*over),0);
            var turned=Quaternion.Euler(Lerp(180*SmoothStep(0,1,turning),180,over),35*(1-Step(.2f,Held,thread)),0);
            float grown=work>.01f && thread<Sewing?Step(0,.25f,thread)*Min(1,3*work):0;
            var strip=Matrix4x4.TRS(held,turned,Vector3.one*grown);
            Put(rows,Strip,strip);
            var lips=head.MultiplyPoint3x4(Lips);
            var knot=strip.MultiplyPoint3x4(new Vector3(lay>.5f?Lerp(-.12f,.12f,seam):0,-.034f,0));
            float spun=grown>0 && thread>Held && thread<Tight+.3f?1:0;
            Put(rows,Silk,Matrix4x4.TRS(lips,Quaternion.LookRotation(knot-lips+Vector3.forward*1e-5f),new Vector3(spun,spun,spun*(knot-lips).magnitude)));

            for(int leg=0;leg<6;leg++)
            {
                int pair=leg/2,first=Legs+3*leg;
                float side=2*(leg&1)-1;
                // The front and hind feet of one side stand together with the middle foot of the other.
                float beat=Repeat(u+((leg+pair)&1)*.5f,1);
                bool stands=beat<Duty;
                float s=stands?beat/Duty:(beat-Duty)/(1-Duty);
                float stride=ground*Duty;
                Vector3 hip=bones[first].Pivot,knee=bones[first+1].Pivot,toes=bones[first+2].Pivot;
                var foot=Mirror(Homes[pair],side);
                foot.z+=stride*(stands?.5f-s:SmoothStep(-.5f,.5f,s))-lay*(pair==1?.17f:pair==2?.07f:0);
                foot.y+=stands?0:.085f*pull*Sin(PI*s);
                if(pair==0)
                {
                    // It feels its way ahead, and takes the strip between its front feet.
                    foot.y+=idle*.05f*Max(0,Sin(1.3f*t+own+1.5f*side));
                    foot=Vector3.Lerp(foot,held+new Vector3(side*.135f,.012f,.01f),hold);
                }
                foot=Vector3.Lerp(foot,root.MultiplyPoint3x4(Mirror(Tucks[pair],side)),folded);
                var level=Quaternion.Euler(folded*35+(pair==0?-20*hold:0),0,0);
                // The last joint reaches from the ankle to the claws.
                var claws=Mirror(Claws[pair],side);
                var ankle=foot+level*(toes-claws);
                var from=root.MultiplyPoint3x4(hip);
                float upper=(knee-hip).magnitude, lower=(toes-knee).magnitude;
                var aim=ankle-from;
                float d=Clamp(aim.magnitude,Abs(upper-lower)+.001f,.999f*(upper+lower));
                ankle=from+aim.normalized*d;
                float along=(upper*upper-lower*lower+d*d)/(2*d);
                var bend=Vector3.ProjectOnPlane(new Vector3(side*.55f*(1-folded),1,.1f),aim).normalized;
                var mid=from+aim.normalized*along+bend*Sqrt(Max(0,upper*upper-along*along));
                Put(rows,first,Turn(hip,Quaternion.FromToRotation(knee-hip,mid-from),from-hip));
                Put(rows,first+1,Turn(knee,Quaternion.FromToRotation(toes-knee,ankle-mid),mid-knee));
                Put(rows,first+2,Turn(toes,level,ankle-toes));
            }
        }

        // Where the claws touch the ground in the sculpt.
        static readonly Vector3[] Claws={new(.3209f,0,.519f),new(.5056f,0,.2064f),new(.5121f,.0445f,-.1448f)};
        static Vector3 Mirror(Vector3 point,float side) => new(side*point.x,point.y,point.z);

        public float Seconds {get;private set;}
        public float Lungs=>.5f+.5f*Sin(Seconds*2);
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }
}
