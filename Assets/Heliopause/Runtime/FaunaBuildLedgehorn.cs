using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // Short exact steps over stiff legs. It hardly ever trots: it walks, or it
        // goes in bounds with the feet in pairs. The blades do much of the work.
        static partial void Ledgehorn(ref FaunaBuild b) => b=new() {
            Name="Ledgehorn",Bulk=.8f,Grip=1,Poise=.35f,Feet=new Vector3[]{new(.092f,0,.310f),new(.100f,0,-.332f)},
            Stride=1.02f,Cadence=1.36f,Trot=new(1.7f,2.5f),Bound=new(2.0f,3.0f),Walking=Pacing,Trotting=Diagonal,Bounding=new[]{.55f,0},Pair=.965f,
            Track=.034f,Gap=.20f,Step=.092f,KneelBy=.372f,SitBy=.405f,Folded=new[]{.235f,-.205f},
            Tucked=new Fold[]{new(12,-62,86,106,110),new(-22,20,-78,-58,-54)},Slack=new Fold[]{new(6,-10,12,30,38),new(6,10,-8,16,24)},
            Flank=new(.62f,.150f),Height=.42f,Wrist=new(60,88),Shank=new(18,34),Vault=.8f,Swagger=1.1f,Rear=1.25f,Sling=2.1f,
            Carry=new(-3,2,8,-30),Face=new(2,3,-7,-8),Nod=1.1f,Lip=new(0,-.048f,.019f),Stoop=.125f,Crop=.075f,Skull=27,Gape=.8f,Swivel=62,Nibble=104,
            Flag=new(4,34),Swish=.7f,
            Chest=new(0,.67f,-.02f),Girth=new(.152f,.235f,.49f),Nape=new(0,.80f,.31f),Head=new(0,.885f,.735f),Cranium=new(.080f,.125f,.185f),Bow=72,
            Pose=(bones,build,id)=>new ClimberMotion(bones,build,id),Acts=Horns
        };

        // How far each hoof tips to lie flat on a slope that the body does not follow,
        // and how much of that slope the trunk takes up.
        public float Grip,Poise=.62f;

        // Rams rise together, hang for a breath and drop horn on horn.
        internal const float Rise=.72f, Drop=.26f;
        static FaunaGesture? Horns(FaunaAct act,float t)
        {
            switch(act)
            {
                case FaunaAct.Display:
                    // Broadside and tall, chin in, so that the horns show their sweep.
                    return new FaunaGesture {Neck=-24,Face=20,Crest=.8f,Lean=-2,Tail=22};
                case FaunaAct.Rear:
                    float up=SmoothStep(0,1,t/Rise);
                    return new FaunaGesture {Rear=up,Neck=-6*up,Face=34*up,Crest=.7f,Tail=30};
                case FaunaAct.Clash:
                    float fall=Clamp01(t/Drop),spent=SmoothStep(0,1,(t-Drop-.10f)/.7f);
                    return new FaunaGesture {Rear=1-fall,Neck=Lerp(26,-4,spent),Face=Lerp(48,6,spent),Lean=9*fall*(1-spent),Crest=.7f,Tail=30*(1-spent)};
                case FaunaAct.Shove:
                    return new FaunaGesture {Neck=30,Face=42,Lean=4,Crest=.5f};
                case FaunaAct.Lick:
                    return new FaunaGesture {Reach=true,LipHeight=.16f,Face=8,Jaw=4+4*Sin(t*7)};
                case FaunaAct.Call:
                    return new FaunaGesture {Neck=-10,Face=-14,Jaw=t<.55f?15:0};
                default: return null;
            }
        }
    }

    // The shared motion with three bones more. Horns grow through life, a ram's
    // twice as heavy as a ewe's, and only the old have a beard.
    internal sealed class ClimberMotion : IFaunaPose
    {
        const int Extra=3;
        readonly FaunaMotion body;
        readonly Matrix4x4[] grown=new Matrix4x4[Extra];
        readonly int[] holder=new int[Extra];
        readonly Vector3[] pivot=new Vector3[Extra];
        readonly int count;
        readonly uint id;
        float horns=1,beard;

        internal ClimberMotion(FaunaRig.Bone[] bones,FaunaBuild build,uint id)
        {
            this.id=id;
            count=bones.Length-Extra;
            for(int i=0;i<Extra;i++) (holder[i],pivot[i])=(bones[count+i].Parent,bones[count+i].Pivot);
            body=new FaunaMotion(bones[..count],build,id);
        }

        internal static float Horns(in FaunaContact a)
        {
            // Without a life of its own, as on a bench, it is a ram in its prime.
            if(a.LifespanYears<=0) return 1;
            float grown=Clamp01(a.Maturity), years=SmoothStep(0,1,InverseLerp(.18f,.62f,a.AgeYears/a.LifespanYears));
            return grown*(a.Male?Lerp(.62f,1.04f,years):Lerp(.52f,.66f,years));
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            body.Advance(in a,seconds);
            horns=Max(.04f,Horns(in a));
            beard=body.Old*(a.Male?1:.55f)*(.75f+.25f*(id%7)/6f);
        }

        public void Write(Span<Vector4> rows)
        {
            body.Write(rows[..(count*3)]);
            for(int i=0;i<Extra;i++)
            {
                // Follow the skull or the jaw, sized about the root.
                float size=i<2?horns:beard;
                for(int r=0;r<3;r++)
                {
                    var m=rows[holder[i]*3+r];
                    var turn=new Vector3(m.x,m.y,m.z);
                    m.w+=Vector3.Dot(turn,pivot[i])*(1-size);
                    rows[(count+i)*3+r]=new Vector4(m.x*size,m.y*size,m.z*size,m.w);
                }
            }
        }

        public float Seconds => body.Seconds;
        public float Lungs => body.Lungs;
        public float Crest => body.Crest;
        public float Young => body.Young;
        public float Old => body.Old;
        public float Flush => body.Flush;
        public float Dead => body.Dead;
        internal Vector3 Posed(string bone,Vector3 rest) => body.Posed(bone,rest);
    }
}
