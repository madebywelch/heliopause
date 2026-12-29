using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Thatchcurl(ref FaunaBuild b)
        {
            float[] wave={0,.5f,0,.5f,0};
            b=new() {
                Name="Thatchcurl", Bulk=.09f, Height=.046f,
                Chest=new(0,.021f,0), Girth=new(.037f,.019f,.055f),
                Nape=new(0,.016f,.034f), Head=new(0,.013f,.044f), Cranium=new(.012f,.009f,.012f),
                Feet=new Vector3[]{new(.018f,0,.032f),new(.026f,0,.021f),new(.035f,0,.003f),
                    new(.027f,0,-.025f),new(.017f,0,-.037f)},
                Stride=.024f, Cadence=1.2f, Step=.003f, Walking=wave, Trotting=wave, Bounding=wave, Pair=.5f,
                Pose=(bones,_,_)=>new ThatchcurlMotion(bones)
            };
        }
    }

    internal sealed class ThatchcurlMotion : IFaunaPose
    {
        readonly FaunaRig.Bone[] bones;
        readonly Vector4[] pose;
        internal ThatchcurlMotion(FaunaRig.Bone[] bones)
        {
            this.bones=bones;
            pose=new Vector4[bones.Length*3];
        }

        void Put(int i,float pitch,Vector3 shift)
        {
            var pivot=bones[i].Pivot;
            var turn=Quaternion.AngleAxis(pitch,Vector3.right);
            var matrix=Matrix4x4.TRS(pivot-turn*pivot+shift,turn,Vector3.one);
            for(int row=0;row<3;row++) pose[3*i+row]=matrix.GetRow(row);
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            Seconds=seconds;
            float hide=SmoothStep(0,1,a.Rest), scrape=Clamp01(a.Graze)*(1-hide);
            float walk=Clamp01(a.Speed/.02f)*(1-hide);
            float beat=Sin(a.Phase);
            var settle=Vector3.up*(.0007f*walk*beat*beat-.004f*hide);
            Put(0,0,settle);
            // Ten short legs alternate in two sets. Travel during stance equals
            // two fifths of a stride at the field's forward pace (1.25 times speed).
            var build=FaunaModels.Build(a.Species);
            int legs=2*build.Rows;
            for(int i=0;i<legs;i++)
            {
                float phase=FaunaModels.Cycle(a,i,out float duty);
                float swing=Clamp01((phase-duty)/(1-duty));
                float reach=swing>0?SmoothStep(-1,1,swing):1-2*phase/duty;
                var step=new Vector3(0,build.Step*Sin(PI*swing),.2f*build.Stride*reach);
                Put(i+1,0,walk*step);
            }
            float rake=Sin(11*a.ActAge);
            for(int i=0;i<2;i++)
            {
                float stroke=i==0?rake:-rake;
                Put(legs+1+i,-12-12*walk-(44+19*stroke)*scrape+20*hide,settle);
            }
            // Pull the mat forward before letting the rim fall over the face.
            var mat=settle+Vector3.back*((.047f-.023f*scrape)*(1-hide)-.012f*hide);
            Put(legs+3,0,mat);
            Put(legs+4,-12+16*scrape+60*SmoothStep(0,1,2*hide-1),mat);
        }

        public void Write(Span<Vector4> rows) => pose.CopyTo(rows);
        public float Seconds {get;private set;}
        public float Lungs=>0;
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }
}
