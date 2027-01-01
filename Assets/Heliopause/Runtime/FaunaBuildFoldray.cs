using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // Sculpted twenty times too large, 88 mm from tip to tip alive (hp-qwbu3).
        static partial void Foldray(ref FaunaBuild b) => b=new() {
            Name="Foldray",Size=FoldrayMotion.Size,Bulk=1.5f,Height=.17f,Feet=new Vector3[]{new(.066f,0,.174f)},
            MotionBounds=new Bounds(new Vector3(0,.1f,0),Vector3.one*2.1f),
            Chest=new(0,.082f,.02f),Girth=new(.09f,.075f,.22f),Nape=new(0,.10f,.15f),Head=new(0,.115f,.20f),Cranium=new(.045f,.045f,.07f),
            Pose=(bones,_,id)=>new FoldrayMotion(bones,id)
        };
    }

    // A small flyer on two long wings. Air is spread, strength of the beat, bank
    // (right wing down) and pitch (nose up), Leap is 1 off the ground, Rest 1 asleep and
    // Throat how full its crop is. Position is the ground under its belly, also in the air.
    // hp-qwbu3 reckons the wings: 880 mm2 carry .7 mN at 13 beats a second and 120 degrees
    // of sweep. It hovers as hawkmoths do, with the stroke laid level and the wing turned
    // over between the strokes. On the ground each wing swings back along the flank, its
    // ribs close and the outer half folds under the inner one.
    internal sealed class FoldrayMotion : IFaunaPose
    {
        internal const float Size=.05f;    // Metres alive for each metre of the pack
        internal const float Span=.088f;
        internal static float Beats => FaunaMotion.Wingbeats(13);
        internal const float Nudge=.55f;   // Seconds for one push at a pearl, Phase turns once in it
        internal const float Nose=.0131f;  // From its middle to the tip of the beak
        // foldray.py writes the joints in this order. Four of each wing: shoulder, forearm,
        // the hinge half way out and the tip. A cuff is the skin between flank and shoulder.
        const int Root=0,Head=1,Throat=2,Tail=3,Wings=5,Joints=4,Legs=13,Cuffs=17,Lids=19;

        readonly FaunaRig.Bone[] bones;
        readonly uint id;
        FaunaContact animal;
        float air,beat,flap,fold,sleep,roll,full,bank,pitch,wave,gulp;
        bool begun;

        internal FoldrayMotion(FaunaRig.Bone[] bones,uint id) => (this.bones,this.id)=(bones,id);

        // Wing beats and sleeping breaths counted from the hour alone, so that FoldrayAudio
        // finds the stroke that is drawn. A wing starts down at Down, a chest sinks at Out.
        internal const float Sleeping=.9f/(2*PI), Down=.28f, Out=.25f;
        static float Own(uint id) => id*2654435761u/4294967296f;
        internal static float Beat(uint id,float seconds) => seconds*Beats+Own(id);
        internal static float Breath(uint id,float seconds) => seconds*Sleeping+Own(id);

        // Below a pixel nothing is drawn, so a family far away costs nothing at all.
        internal static bool Seen(Vector3 at,Camera eyes) =>
            Span*eyes.pixelHeight>1.2f*2*Tan(eyes.fieldOfView*.5f*Deg2Rad)*(at-eyes.transform.position).magnitude;

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=begun?Max(0,seconds-Seconds):100;
            begun=true;
            Seconds=seconds;
            animal=a;
            void Ease(ref float value,float to,float rate) => value=Lerp(value,to,1-Exp(-rate*dt));
            if(full-a.Throat>.02f) gulp=1;
            Ease(ref air,a.Leap,16);
            // It throws the wings open and takes its time to put them away.
            Ease(ref fold,1-a.Leap,a.Leap>.5f?26:8);
            Ease(ref flap,a.Air.y*a.Leap,14);
            Ease(ref bank,a.Air.z*a.Leap,12);
            Ease(ref pitch,a.Air.w*a.Leap,14);
            Ease(ref sleep,a.Rest,1.6f);
            Ease(ref roll,a.Act==FaunaAct.Roll?1:0,9);
            Ease(ref full,a.Throat,2.2f);
            Ease(ref gulp,0,1.5f);
            beat=2*PI*Repeat(Beat(id,seconds),1);
            wave=Repeat(wave+Min(dt,1)*Lerp(2.1f,.9f,sleep),200*PI);
        }

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift,Vector3 scale) =>
            Matrix4x4.TRS(pivot+shift,rotation,scale)*Matrix4x4.Translate(-pivot);
        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift=default) => Turn(pivot,rotation,shift,Vector3.one);

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        // The left wing is the right one in a mirror.
        static Matrix4x4 Mirror(Matrix4x4 m)
        {
            (m.m01,m.m02,m.m03,m.m10,m.m20)=(-m.m01,-m.m02,-m.m03,-m.m10,-m.m20);
            return m;
        }

        public void Write(Span<Vector4> rows)
        {
            float ground=1-air,seed=Own(id),own=2*PI*seed;
            float push=roll*Sin(animal.Phase),breath=Lerp(Sin(wave+own),Sin(2*PI*Breath(id,Seconds)),sleep);
            // Flared to land, the feet come down and the stroke lies level.
            float gear=SmoothStep(0,1,InverseLerp(8,24,pitch));

            var shift=new Vector3(0,-.008f*flap*Sin(beat)+ground*(.003f*breath+.012f*(1-sleep)*(1-roll))-ground*.004f*sleep,ground*roll*.010f*push);
            var root=Turn(bones[Root].Pivot,Quaternion.Euler(-pitch+ground*(8*roll+8*sleep-7*(1-roll)*(1-sleep)),0,-bank),shift);
            Put(rows,Root,root);

            float look=ground*(1-roll)*(1-sleep)*Glance(id,Seconds);
            var head=root*Turn(bones[Head].Pivot,Quaternion.Euler(.55f*pitch*air+ground*(roll*(20+5*push)+12*sleep)+3*gulp*Sin(14*Seconds),look+roll*4*Sin(animal.Phase*.5f),0));
            Put(rows,Head,head);
            // Empty, the skin of the throat lies close under the jaw. A gulp runs through it.
            var crop=Vector3.Lerp(new(.62f,.42f,.70f),Vector3.one,full)*(1+.05f*gulp*Sin(19*Seconds)+.012f*breath);
            Put(rows,Throat,root*Turn(bones[Throat].Pivot,Quaternion.identity,Vector3.zero,crop));

            float steer=-.5f*bank,sway=Sin(.7f*wave+own),curl=(seed>.5f?7:-7)*sleep;
            var tail=root*Turn(bones[Tail].Pivot,Quaternion.Euler(air*(3+.2f*pitch-3*flap*Sin(beat-1.6f))+ground*(sway-2),steer+ground*(2*sway+curl),0));
            Put(rows,Tail,tail);
            Put(rows,Tail+1,tail*Turn(bones[Tail+1].Pivot,Quaternion.Euler(air*(2-4*flap*Sin(beat-2.3f)),steer+ground*(2*Sin(.7f*wave+own-.8f)+curl),0)));

            // Up and back, then down and ahead, around a line that leans further back to hover.
            float lean=Lerp(18,40,gear)*Deg2Rad,open=1-fold,sweep=flap*open*Lerp(46,58,gear);
            // The front edge leads both ways, and the tip lags behind the arm.
            float Feather(float late) => flap*open*(-26*Cos(beat-late)-9*gear);
            float glide=air*open*(1-flap)*Sin(5*Seconds+own);
            float lift=open*(11+4*gear)+.8f*sweep*Sin(beat)+1.5f*glide;
            var flying=Quaternion.AngleAxis(lift,new Vector3(0,Sin(lean),Cos(lean)))*Quaternion.Euler(.4f*Feather(0),0,0);
            // Front edge down along the flank, hind edge up on the back, close to the body all along.
            float slack=fold*(1-sleep)*(1.2f*sway+2*push);
            var hugging=Quaternion.Euler(0,2,0)*Quaternion.LookRotation(new(.5f,-.866f,0),new(.866f,.5f,0))*Quaternion.Euler(slack,0,0);
            var wing=Turn(bones[Wings+Joints].Pivot,Quaternion.Slerp(flying,hugging,fold),new Vector3(.024f,-.016f,.075f)*fold,
                new Vector3(Lerp(1,.88f,fold),Lerp(1,.30f,fold),Lerp(1,.54f,fold)));
            // In flight the cuff is the mean of trunk and shoulder. Folded it lies flat on the
            // flank, its hind end drawn in, and the wing covers the crease.
            var tuck=Turn(bones[Cuffs+1].Pivot,Quaternion.Euler(0,16,0),Vector3.zero,new Vector3(.1f,.4f,.7f));
            var cuff=Matrix4x4.identity;
            for(int i=0;i<12;i++) cuff[i%3,i/3]=Lerp(.5f*(cuff[i%3,i/3]+wing[i%3,i/3]),tuck[i%3,i/3],fold);
            Put(rows,Cuffs+1,root*cuff);
            Put(rows,Cuffs,root*Mirror(cuff));
            for(int k=0;k<Joints;k++)
            {
                if(k>0)
                {
                    float bend=.10f*sweep*Sin(beat-.55f*k)+(k==3?-2:1)*open+glide,hinge=k==1?-4*fold:k==2?-175*fold:0;
                    wing*=Turn(bones[Wings+Joints+k].Pivot,Quaternion.Euler(0,0,bend+hinge)*Quaternion.Euler(.3f*Feather(.35f*k),0,0),
                        k==2?new Vector3(0,-.022f*fold,0):Vector3.zero,
                        new Vector3(k==2?Lerp(1,.5f,fold):1,1,k==1?Lerp(1,.6f,fold):k==2?Lerp(1,.7f,fold):1));
                }
                Put(rows,Wings+Joints+k,root*wing);
                Put(rows,Wings+k,root*Mirror(wing));
            }

            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                int leg=Legs+2*i;
                Vector3 hip=bones[leg].Pivot,sole=bones[leg+1].Pivot;
                var free=root*Turn(hip,Quaternion.Euler(air*50*gear,0,0));
                // It shuffles at a pearl: one foot stands while the other is brought up.
                float u=Repeat(animal.Phase/(2*PI)+.5f*i,1),step=animal.Speed*Nudge/Max(.001f,animal.Scale);
                float along=u<.6f?.5f-u/.6f:SmoothStep(-.5f,.5f,(u-.6f)/.4f);
                var planted=sole+new Vector3(0,Lerp(-.034f,-.042f,sleep)+(step>0&&u>.6f?.012f*Sin(PI*(u-.6f)/.4f):0),.6f*step*along-.020f*sleep);
                var foot=Vector3.Lerp(planted,free.MultiplyPoint3x4(sole),air);
                var from=root.MultiplyPoint3x4(hip);
                float reach=Clamp((foot-from).magnitude/(sole-hip).magnitude,.8f,1.5f);
                Put(rows,leg,Turn(hip,Quaternion.FromToRotation(sole-hip,foot-from),from-hip,Vector3.one*reach));
                Put(rows,leg+1,Turn(sole,Quaternion.Euler(air*(50*gear-pitch),0,0),foot-sole));

                // A lid is a cap that lies inside the globe while the eye is open.
                float blink=Repeat(Seconds+7*seed,3.1f+2*seed),shut=Max(SmoothStep(0,1,(sleep-.35f)*2.5f),1-SmoothStep(0,1,Abs(blink-.09f)/.09f));
                Put(rows,Lids+i,head*Turn(bones[Lids+i].Pivot,Quaternion.Euler(0,0,side*100*(1-shut)),Vector3.zero,Vector3.one*Lerp(.86f,1,Clamp01(shut*8))));
            }
        }

        // Degrees to the right that it looks at rest, the same on every machine.
        internal static float Glance(uint id,float seconds)
        {
            float t=seconds/1.7f+id%7*.13f;
            static float At(uint id,int n)
            {
                uint h=(uint)n*2654435761u^id*2246822519u;
                h=(h^h>>15)*2246822519u;
                return ((h>>16)/65535f-.5f)*26;
            }
            int k=FloorToInt(t);
            return Lerp(At(id,k-1),At(id,k),SmoothStep(0,1,(t-k)*6));
        }

        public float Seconds {get;private set;}
        public float Lungs=>0;
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }

    // The way home, counted in seconds before the feet touch the lip. Nothing is
    // remembered, so whoever knows the hour of landing sees the same flight.
    internal static class FoldrayFlight
    {
        // One Knotbloom ration shared with Wickwing. Nectar is 25% sugar by mass.
        internal const int SugarMg=10, NectarMg=4*SugarMg, SipsPerRoot=50/SugarMg, PollenMg=10/SipsPerRoot;
        internal const float Cruise=1.15f; // Metres a second
        const float Brake=.75f, Low=.075f; // Seconds of slowing down, and metres over the ground

        internal static float Distance(float left) =>
            left<Brake ? Cruise*left*left/(2*Brake) : Cruise*(left-.5f*Brake);

        // Place from the lip with z back along the way it came. Bend is metres it swings
        // out to the right in the first metre. The lip stands at zero.
        internal static Vector3 Way(float left,float bend)
        {
            float d=Distance(Max(0,left));
            return new Vector3(bend*d*d/(1+.35f*d*d),Low*(1-Exp(-d*d/.012f))*(1+.16f*Sin(2.1f*d+1)),d);
        }

        // Fills in what the body does there. Out is the level way from the lip.
        internal static void Home(ref FaunaContact a,Vector3 lip,Vector3 @out,Vector3 up,float left,float bend)
        {
            var turn=Quaternion.LookRotation(@out,up);
            Vector3 way=Way(left,bend),next=Way(Max(0,left-.04f),bend),before=Way(left+.04f,bend);
            a.Position=lip+turn*way;
            var course=next-before;
            course.y=0;
            a.Forward=course.sqrMagnitude>1e-8f?(turn*course).normalized:-@out;
            a.Up=a.Normal=up;
            a.Leap=left>.03f?1:0;
            a.Speed=left>0?Cruise*Min(1,left/Brake):0;
            float flare=SmoothStep(0,1,InverseLerp(.62f,.22f,left));
            // At this speed the wings alone do not carry it, so between bursts it beats
            // lower and never quite stops. Heavy with nectar it eases off less.
            float burst=SmoothStep(0,1,InverseLerp(-.1f+.5f*(1-a.Throat),.35f+.5f*(1-a.Throat),Sin(3.4f*left)));
            float lean=Clamp((before.x-2*way.x+next.x)/.0016f/9,-1,1);
            a.Air=new Vector4(1,Max(Lerp(.45f,1,burst),flare),30*lean,34*flare+2);
        }
    }
}
