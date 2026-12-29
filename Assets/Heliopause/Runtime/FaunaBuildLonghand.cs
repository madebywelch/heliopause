using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Longhand(ref FaunaBuild b) => b=new() {
            Name="Longhand", Bulk=.5f, Height=.08f, Feet=Array.Empty<Vector3>(),
            Chest=new(0,.025f,1.25f), Girth=new(.04f,.04f,1.25f),
            Pose=(bones,_,_)=>new LonghandMotion(bones)
        };
    }

    // Position is the bore, Normal points out of the wall and Forward runs along it.
    internal sealed class LonghandMotion : IFaunaPose
    {
        const int Wrist=11;
        const float Length=2.5f, Hidden=-.16f;
        readonly FaunaRig.Bone[] bones;
        float reach,feel,grip;
        Vector4[] arm;

        internal LonghandMotion(FaunaRig.Bone[] bones) => this.bones=bones;

        // The caller supplies elapsed seconds and the reach at the instant of alarm.
        internal static float Slide(float elapsed) => Min(Length,Hidden+.08f*Max(0,elapsed));
        internal static float Snap(float start,float elapsed) => SmoothStep(start,Hidden,elapsed/.38f);

        public void Advance(in FaunaContact a,float seconds)
        {
            Seconds=seconds;
            arm=a.Arm;
            reach=Clamp(a.Phase,Hidden,Length);
            feel=a.ActAge;
            grip=SmoothStep(0,1,a.Graze)*SmoothStep(0,1,(reach-.25f)/.4f);
        }

        public void Write(Span<Vector4> rows)
        {
            var point=Vector3.zero;
            var turn=Quaternion.identity;
            for(int i=0;i<=Wrist;i++)
            {
                // Sample a stationary track by distance. The skin slides through
                // the opening instead of shrinking with the visible length.
                float z=bones[i].Pivot.z, s=z+reach-Length;
                float radius=Lerp(.04f,.01f,z/Length);
                float bend=4.8f*Max(0,s);
                float yaw=Asin(.4f*Sin(bend))*Rad2Deg;
                float pitch=-32*Clamp01((.12f-s)/.12f);
                // Second-order arc length correction for the sideways wave.
                var track=new Vector3(.4f/4.8f*(1-Cos(bend)),
                    radius+.55f*Min(0,s-.07f),s-.04f*Max(0,s)+.04f/9.6f*Sin(2*bend));
                var frame=Quaternion.Euler(pitch,yaw,0);
                if(arm!=null && s>0)
                {
                    int k=1;
                    while(k<arm.Length-1 && arm[k].w<s) k++;
                    Vector4 a=arm[k-1],b=arm[k];
                    Vector3 tangent=b-a;
                    track=Vector3.Lerp(a,b,InverseLerp(a.w,b.w,s))+Vector3.up*radius;
                    frame=Quaternion.FromToRotation(Vector3.forward,tangent);
                    // Only the web comes off the support to taste the surface.
                    if(i==Wrist)
                    {
                        track+=frame*new Vector3(.012f*Sin(3*feel),.014f*grip,0);
                        frame*=Quaternion.Euler(32*grip,10*Sin(2*feel),0);
                    }
                    point=track;
                    turn=frame;
                }
                else if(i>=Wrist-1 && arm==null)
                {
                    float probe=SmoothStep(0,1,(reach-.12f)/.45f);
                    float wave=Sin(2*feel-1.1f*(i-Wrist));
                    var curl=Quaternion.Euler((i==Wrist?45:-36)*grip,probe*(11*wave+34*grip),0);
                    var next=frame*curl;
                    float step=z-bones[i-1].Pivot.z;
                    var along=Quaternion.Slerp(turn,next,.5f)*Vector3.forward;
                    point=Vector3.Lerp(track,point+step*along,probe);
                    turn=next;
                }
                else
                {
                    point=track;
                    turn=frame;
                }
                Put(rows,i,point,turn);
            }
            for(int i=Wrist+1;i<bones.Length;i++)
            {
                float side=i-Wrist-3;
                float tap=6*Sin(3*feel+side);
                Put(rows,i,point,turn*Quaternion.Euler(tap+32*grip,-9*side*grip,0));
            }
        }

        void Put(Span<Vector4> rows,int i,Vector3 point,Quaternion turn)
        {
            var matrix=Matrix4x4.TRS(point-turn*bones[i].Pivot,turn,Vector3.one);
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
