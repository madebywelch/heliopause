using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Dewneck(ref FaunaBuild b) => b=new() {
            Name="Dewneck", Bulk=.5f, Height=.9f, Feet=Array.Empty<Vector3>(),
            Chest=new(0,.45f,0), Girth=new(.028f,.45f,.028f),
            MotionBounds=new Bounds(new(0,.4f,.85f),new(1,1.4f,2.8f)),
            Pose=(bones,_,_)=>new DewneckMotion(bones)
        };
    }

    // Position at the mouth of the tube, Forward along the next feeding line.
    internal sealed class DewneckMotion : IFaunaPose
    {
        const int Tip=30;
        const float Standing=.9f, Hidden=-.05f;
        readonly FaunaRig.Bone[] bones;
        float reach,lick,open,drift;

        internal DewneckMotion(FaunaRig.Bone[] bones) => this.bones=bones;

        internal static float Rise(float elapsed,float duration)
        {
            float steps=10*Clamp01(elapsed/Clamp(duration,20,40));
            return Lerp(Hidden,Standing,.1f*(Floor(steps)+SmoothStep(0,1,Repeat(steps,1)*1.8f)));
        }

        internal static float Sink(float from,float elapsed,float duration) =>
            SmoothStep(from,Hidden,(elapsed-.15f)/Clamp(duration,.8f,1.4f));

        internal static float Lick(float elapsed) => Min(2.2f,Standing+.004f*Max(0,elapsed));

        // Phase is exposed length in metres. Graze lowers the head before
        // extension. Alarm closes both valves before the shaft withdraws.
        public void Advance(in FaunaContact a,float seconds)
        {
            Seconds=seconds;
            reach=Clamp(a.Phase,Hidden,2.2f);
            lick=SmoothStep(0,1,(reach-.45f)/.4f)*Max(SmoothStep(0,1,a.Graze),SmoothStep(0,1,(reach-Standing)/.02f));
            open=SmoothStep(0,1,(reach-.3f)/.3f)*(1-Clamp01(a.Alarm));
            drift=Sin(a.ActAge*(2*PI/7.5f));
        }

        // Two quarter turns over the rim and a third onto the ground.
        static Vector3 Hoop(float s,out float angle)
        {
            const float r=.13f;
            float arc=Clamp((s-.14f)/r,0,1.5f*PI);
            angle=Min(arc,2*PI-arc)*Rad2Deg;
            if(arc<PI) return new(0,Min(s,.14f)+r*Sin(arc),r*(1-Cos(arc)));
            return new(0,.14f+r*Sin(arc),r*(3+Cos(arc))+Max(0,s-.14f-r*1.5f*PI));
        }

        public void Write(Span<Vector4> rows)
        {
            float stretch=Max(1,reach/Standing), radius=1/Sqrt(stretch);
            var scale=new Vector3(radius,radius,stretch);
            var point=Vector3.up*Min(0,reach-Standing);
            var turn=Quaternion.Euler(-90,0,0);
            var end=point;
            float bend=SmoothStep(0,1,(reach-.32f)/.58f);
            for(int i=0;i<=Tip;i++)
            {
                float z=bones[i].Pivot.z;
                float s=reach-(Standing-z)*stretch;
                float bow=bend*SmoothStep(0,1,(s-.38f)/.52f);
                float tilt=150*bow-24*bend*Sin(PI*Clamp01(s/.55f));
                var low=Hoop(s,out float angle);
                // Blend tangents before integrating. Blending positions alone
                // pinches the shaft where the two poses run opposite ways.
                float listen=8*drift*Clamp01(s/.2f)*(1-bend);
                var next=Quaternion.Euler(Lerp(tilt+listen,angle,lick)-90,22*drift*bow*(1-lick),0);
                if(i>0) point+=Quaternion.Slerp(turn,next,.5f)*Vector3.forward*(Standing/Tip*stretch);
                turn=next;
                end=Vector3.Lerp(point,low,SmoothStep(0,1,(lick-.8f)*5));
                Put(rows,i,end,turn,scale);
            }
            for(int side=0;side<2;side++)
            {
                int sign=2*side-1, valve=Tip+1+side*7;
                Put(rows,valve,end,turn*Quaternion.Euler(0,-sign*24*(1-open),0),Vector3.one);
                var lip=end;
                float length=Lerp(.12f,1,open);
                for(int j=0;j<6;j++)
                {
                    float hang=(1-lick)*(10+13*j+6*drift*sign);
                    var fold=turn*Quaternion.Euler(0,-sign*Lerp(81,hang,open),0);
                    if(j>0) lip+=fold*Vector3.right*(sign*.03f*length);
                    // Lower the ribbons past the valves to skim the crust.
                    var touch=Vector3.down*(.008f*lick*open*Clamp01(j*.5f));
                    Put(rows,valve+1+j,lip+touch,fold,new(length,1,Lerp(.4f,1,open)));
                }
            }
        }

        void Put(Span<Vector4> rows,int i,Vector3 point,Quaternion turn,Vector3 scale)
        {
            var matrix=Matrix4x4.TRS(point-turn*Vector3.Scale(bones[i].Pivot,scale),turn,scale);
            for(int row=0;row<3;row++) rows[3*i+row]=matrix.GetRow(row);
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
