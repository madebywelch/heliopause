using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Hemling(ref FaunaBuild b)
        {
            // Each sole represents a group of suckers along the rim.
            float[] wave={.8f,.6f,.4f,.2f,0};
            b=new() {
                Name="Hemling", Bulk=.085f, Height=.04f,
                Chest=new(0,.018f,0), Girth=new(.05f,.022f,.075f),
                Nape=new(0,.011f,.05f), Head=new(0,.009f,.065f), Cranium=new(.021f,.009f,.014f),
                Feet=new Vector3[]{new(.024f,0,.058f),new(.044f,0,.029f),new(.05f,0,0),
                    new(.044f,0,-.029f),new(.025f,0,-.058f)},
                Stride=.008f, Cadence=1.5f, Step=.0012f, Walking=wave, Trotting=wave, Bounding=wave, Pair=.5f,
                Pose=(bones,_,_)=>new HemlingMotion(bones)
            };
        }
    }

    internal sealed class HemlingMotion : IFaunaPose
    {
        readonly FaunaRig.Bone[] bones;
        readonly Vector4[] pose;

        internal HemlingMotion(FaunaRig.Bone[] bones)
        {
            this.bones=bones;
            pose=new Vector4[bones.Length*3];
        }

        void Put(int i,Vector3 scale,Vector3 shift)
        {
            var matrix=Matrix4x4.TRS(shift,Quaternion.identity,scale);
            for(int row=0;row<3;row++) pose[3*i+row]=matrix.GetRow(row);
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            Seconds=seconds;
            var build=FaunaModels.Build(a.Species);
            float shut=SmoothStep(0,1,a.Rest);
            float feed=Clamp01(a.Graze)*(1-shut);
            float rasp=Sin(seconds*9+a.Id%17)*feed;
            // Pull the rim under the plates before the shell settles against the wall.
            float tuck=SmoothStep(0,1,shut*2);
            var rim=Vector3.Lerp(Vector3.one,new(.7f,.24f,.7f),tuck);
            Put(0,new(1,1-.59f*shut+.012f*rasp,1),Vector3.zero);
            int legs=2*build.Rows;
            float walk=Clamp01(a.Speed/.00033f)*(1-tuck);
            for(int i=0;i<legs;i++)
            {
                float phase=FaunaModels.Cycle(a,i,out float duty);
                float swing=Clamp01((phase-duty)/(1-duty));
                float reach=swing>0?SmoothStep(-1,1,swing):1-2*phase/duty;
                Put(i+1,rim,walk*new Vector3(0,build.Step*Sin(PI*swing),.2f*build.Stride*reach));
            }
            for(int i=legs+1;i<bones.Length;i++)
            {
                float side=Sign(bones[i].Pivot.x);
                Put(i,rim,(1-tuck)*new Vector3(.002f*side*rasp,.001f*feed*(1+side*rasp),.003f*rasp));
            }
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
