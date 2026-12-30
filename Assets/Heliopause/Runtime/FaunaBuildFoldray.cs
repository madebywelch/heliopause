using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // The fins span .955 m of the sculpt and five centimetres in all (hp-zlp5c).
        static partial void Foldray(ref FaunaBuild b) => b=new() {
            Name="Foldray",Size=FoldrayMotion.Span/.955f,Bulk=1.5f,Height=.30f,Feet=new Vector3[]{new(.14f,0,.235f)},
            MotionBounds=new Bounds(new Vector3(0,.2f,0),Vector3.one*1.5f),
            Chest=new(0,.19f,.02f),Girth=new(.30f,.08f,.26f),Nape=new(0,.2f,.24f),Head=new(0,.2f,.36f),Cranium=new(.12f,.05f,.13f),
            Pose=(bones,_,id)=>new FoldrayMotion(bones,id)
        };
    }

    // A small ray that beats two broad fins. Air is spread, strength of the beat, bank
    // (right fin down) and pitch (nose up), Leap is 1 off the ground, Rest 1 asleep and
    // Throat how full its crop is. Position is the ground under its soles, also in the air.
    // The wave runs out along each fin and the tip follows, as in rays that fly under
    // water (Rosenberger 2001, doi.org/10.1242/jeb.204.2.379).
    internal sealed class FoldrayMotion : IFaunaPose
    {
        internal const float Span=.05f;
        internal const float Beats=6;      // A second. It glides between bursts.
        internal const float Nudge=.55f;   // Seconds for one push at a pearl, Phase turns once in it
        internal const float Nose=.50f*Span/.955f; // From its middle to the tip of the snout
        // foldray.py writes the joints in this order.
        const int Root=0,Head=1,Throat=2,Tail=3,Fins=5,Legs=11,Lids=15;

        readonly FaunaRig.Bone[] bones;
        readonly uint id;
        FaunaContact animal;
        float air,beat,flap,sleep,roll,full,bank,pitch,wave,gulp;
        bool begun;

        internal FoldrayMotion(FaunaRig.Bone[] bones,uint id) => (this.bones,this.id)=(bones,id);

        // Wing beats and sleeping breaths counted from the hour alone, so that FoldrayAudio
        // finds the stroke that is drawn. A fin starts down at Down, a chest sinks at Out.
        internal const float Sleeping=.9f/(2*PI), Down=.35f, Out=.25f;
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

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift,float scale=1) =>
            Matrix4x4.TRS(pivot+shift-rotation*pivot*scale,rotation,Vector3.one*scale);

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        public void Write(Span<Vector4> rows)
        {
            float ground=1-air,seed=Own(id),own=2*PI*seed;
            float push=roll*Sin(animal.Phase),breath=Lerp(Sin(wave+own),Sin(2*PI*Breath(id,Seconds)),sleep);
            // Flared to land, the feet come forward. On the way they trail under the belly.
            float gear=SmoothStep(0,1,InverseLerp(8,24,pitch));

            var shift=new Vector3(0,-.030f*flap*Sin(beat)+ground*(.006f*breath-.045f*sleep-.018f*roll),ground*roll*.016f*push);
            var root=Turn(bones[Root].Pivot,Quaternion.Euler(-pitch+ground*(9*roll-2*(1-roll)*(1-sleep)),0,-bank),shift);
            Put(rows,Root,root);

            float look=ground*(1-roll)*(1-sleep)*Glance(id,Seconds);
            var head=root*Turn(bones[Head].Pivot,Quaternion.Euler(.55f*pitch*air+ground*(roll*(20+5*push)+5*sleep)+3*gulp*Sin(14*Seconds),look+roll*4*Sin(animal.Phase*.5f),0),Vector3.zero);
            Put(rows,Head,head);
            // Empty, the skin of the throat draws in. A gulp runs through it.
            float crop=Lerp(.60f,1.05f,full)*(1+.05f*gulp*Sin(19*Seconds)+.012f*breath);
            Put(rows,Throat,root*Turn(bones[Throat].Pivot,Quaternion.identity,Vector3.zero,crop));

            float steer=-.5f*bank,sway=Sin(.7f*wave+own);
            var tail=root*Turn(bones[Tail].Pivot,Quaternion.Euler(air*(4+.35f*pitch-9*flap*Sin(beat-1.6f))+ground*(8-15*sleep+2*sway),steer+ground*(5*sway+(seed>.5f?16:-16)*sleep),0),Vector3.zero);
            Put(rows,Tail,tail);
            Put(rows,Tail+1,tail*Turn(bones[Tail+1].Pivot,Quaternion.Euler(air*(3-11*flap*Sin(beat-2.3f))+ground*(6-6*sleep),steer+ground*(6*Sin(.7f*wave+own-.8f)+(seed>.5f?20:-20)*sleep),0),Vector3.zero));

            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                var last=root;
                for(int k=0;k<3;k++)
                {
                    float late=beat-.62f*k;
                    // Down with the front edge low, up with it high: that pushes air back.
                    float up=air*(Lerp(7-2*k,3,flap)+flap*(k==0?21:k==1?17:15)*Sin(late)+1.2f*(1-flap)*Sin(5*Seconds+k+side));
                    float twist=air*flap*(k==0?5:8)*Cos(late);
                    // On the ground they hang out to the sides. Asleep they lie over whoever is beside it.
                    float hang=k==0?-5:k==1?-9:-8,drape=k==0?-9:k==1?-15:-13;
                    up+=ground*(Lerp(hang,drape,sleep)+(k+1)*(.7f*breath+roll*2.2f*Sin(animal.Phase+side*1.2f-.5f*k)));
                    int joint=Fins+3*i+k;
                    last*=Turn(bones[joint].Pivot,Quaternion.Euler(twist,0,side*up),Vector3.zero);
                    Put(rows,joint,last);
                }

                int leg=Legs+2*i;
                Vector3 hip=bones[leg].Pivot,sole=bones[leg+1].Pivot;
                float swing=air*Lerp(76,-24,gear);
                var free=root*Turn(hip,Quaternion.Euler(swing,0,0),Vector3.zero);
                // It shuffles at a pearl: one foot stands while the other is brought up.
                float u=Repeat(animal.Phase/(2*PI)+.5f*i,1),step=animal.Speed*Nudge/Max(.001f,animal.Scale);
                float along=u<.6f?.5f-u/.6f:SmoothStep(-.5f,.5f,(u-.6f)/.4f);
                var planted=sole+new Vector3(-side*.02f*sleep,(step>0&&u>.6f?.02f*Sin(PI*(u-.6f)/.4f):0)+.05f*sleep,.6f*step*along-.03f*sleep);
                var foot=Vector3.Lerp(planted,free.MultiplyPoint3x4(sole)+new Vector3(0,.040f*(1-gear),-.02f*(1-gear)),air);
                var from=root.MultiplyPoint3x4(hip);
                Put(rows,leg,Turn(hip,Quaternion.FromToRotation(sole-hip,foot-from),from-hip));
                Put(rows,leg+1,Turn(sole,Quaternion.Euler(air*Lerp(34,-28,gear),0,0),foot-sole));

                // A lid is a cap that lies inside the globe while the eye is open.
                float blink=Repeat(Seconds+7*seed,3.1f+2*seed),shut=Max(SmoothStep(0,1,(sleep-.35f)*2.5f),1-SmoothStep(0,1,Abs(blink-.09f)/.09f));
                Put(rows,Lids+i,head*Turn(bones[Lids+i].Pivot,Quaternion.Euler(0,0,side*100*(1-shut)),Vector3.zero,Lerp(.86f,1,Clamp01(shut*8))));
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
            // Bursts of beats, then a glide. Heavy with nectar it glides less.
            float burst=SmoothStep(0,1,InverseLerp(-.1f+.5f*(1-a.Throat),.35f+.5f*(1-a.Throat),Sin(3.4f*left)));
            float lean=Clamp((before.x-2*way.x+next.x)/.0016f/9,-1,1);
            a.Air=new Vector4(1,Max(burst,flare),30*lean,34*flare+2);
        }
    }
}
