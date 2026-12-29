using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Thimbleback(ref FaunaBuild b) => b=new() {
            Name="Thimbleback", Size=.18f, Height=.544f,
            Chest=new(0,.21f,-.06f), Girth=new(.21f,.14f,.42f),
            Nape=new(0,.205f,.235f), Head=new(0,.235f,.37f), Cranium=new(.15f,.09f,.13f),
            Feet=new Vector3[]{new(.132f,0,.255f),new(.206f,0,-.014f),new(.119f,0,-.277f)},
            Stride=.14f, Cadence=1.1f, Step=.032f, Walking=new[]{1f,.5f,0}, Pair=.5f,
            Bounding=new[]{1f,.5f,0}, Pose=(bones,_,_)=>new ThimblebackMotion(bones)
        };
    }

    internal sealed class ThimblebackMotion : IFaunaPose
    {
        readonly FaunaRig.Bone[] bones;
        FaunaContact animal;

        internal ThimblebackMotion(FaunaRig.Bone[] bones) => this.bones=bones;

        public void Advance(in FaunaContact a,float seconds)
        {
            animal=a;
            Seconds=seconds;
        }

        static void Put(Span<Vector4> rows,int index,Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift) =>
            Matrix4x4.TRS(pivot+shift-rotation*pivot,rotation,Vector3.one);

        public void Write(Span<Vector4> rows)
        {
            // The rump stays square to the tunnel as the chin folds under.
            float tuck=SmoothStep(0,1,animal.Rest);
            float grip=animal.Act==FaunaAct.Carry ? SmoothStep(0,1,animal.ActAge/.18f) : 0;
            float walk=Clamp01(FaunaModels.Pace(animal)/.31f)*(1-tuck);
            var shift=new Vector3(.007f*Sin(animal.Phase)*walk,
                -.042f*tuck-.005f*Cos(2*animal.Phase)*walk,0);
            Put(rows,0,Matrix4x4.Translate(shift));
            var head=Turn(bones[1].Pivot,Quaternion.Euler(32*tuck-7*grip+35*animal.Graze-30*animal.Vigilance,animal.Gaze.Turn,0),
                shift-Vector3.forward*(.065f*tuck));
            Put(rows,1,head);
            Put(rows,2,head*Turn(bones[2].Pivot,Quaternion.Euler(-4*(1-grip)+28*animal.Alarm,0,0),Vector3.zero));
            // Lay the same blade on the path until the lips reach it.
            var mouth=bones[3].Pivot;
            if(animal.BladeAhead>0 || animal.Act==FaunaAct.Carry && animal.Graze>0)
            {
                var lifted=head.MultiplyPoint3x4(mouth);
                var course=Quaternion.Euler(0,animal.BladeTurn*Rad2Deg,0);
                var fallen=course*new Vector3(0,.025f,.44f+animal.BladeAhead/animal.Scale);
                var blade=course*Quaternion.Euler(Lerp(-23,-7,grip),0,0);
                Put(rows,3,Matrix4x4.TRS(Vector3.Lerp(fallen,lifted,grip)-blade*mouth,blade,Vector3.one));
            }
            else Put(rows,3,head*Matrix4x4.TRS(mouth*(1-grip),Quaternion.identity,Vector3.one*grip));

            for(int leg=0;leg<6;leg++)
            {
                int hip=4+3*leg;
                var start=bones[hip].Pivot;
                var knee=bones[hip+1].Pivot;
                var foot=bones[hip+2].Pivot;
                var step=FaunaModels.Foot(animal,leg)-FaunaModels.Foot(animal.Species,leg);
                step=Vector3.Lerp(step,new Vector3(-foot.x*.22f,0,-foot.z*.12f),tuck);
                var aim=foot+step-start-shift;
                float upper=(knee-start).magnitude, lower=(foot-knee).magnitude;
                float d=Clamp(aim.magnitude,Abs(upper-lower)+.0001f,upper+lower);
                float along=(upper*upper-lower*lower+d*d)/(2*d);
                var bend=Vector3.ProjectOnPlane(knee-start,aim).normalized;
                var joint=start+shift+aim.normalized*along+bend*Sqrt(Max(0,upper*upper-along*along));
                Put(rows,hip,Turn(start,Quaternion.FromToRotation(knee-start,joint-start-shift),shift));
                Put(rows,hip+1,Turn(knee,Quaternion.FromToRotation(foot-knee,foot+step-joint),joint-knee));
                Put(rows,hip+2,Matrix4x4.Translate(step));
            }
        }

        public float Seconds {get;private set;}
        public float Lungs=>.5f+.5f*Sin(Seconds*5);
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }
}
