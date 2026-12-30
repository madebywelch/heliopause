using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Tuftling(ref FaunaBuild b) => b=new() {
            Name="Tuftling",Size=.18f,Bulk=1.5f,Height=.9f,Stride=.45f,KneelBy=.09f,SitBy=.09f,Feet=new Vector3[]{new(.165f,0,.03f)},
            Chest=new(0,.45f,-.03f),Girth=new(.42f,.42f,.45f),Nape=new(0,.5f,.02f),Head=new(0,.61f,.36f),Cranium=new(.2f,.2f,.2f),
            Pose=(bones,_,id)=>new TuftlingMotion(bones,id)
        };
    }

    // A ball of wool on two feet. It has no wings: it hops, and gets onto a back by
    // jumping. Whoever moves it says how far a jump has come: Air.x is the crouch before
    // it, Leap runs from 0 to 1 while the feet are off the ground, Air.y is the landing.
    // Air.z is the length of the jump, from 0 for a hop to 1 for a leap onto a back.
    internal sealed class TuftlingMotion : IFaunaPose
    {
        // tuftling.py writes the joints in this order.
        const int Root=0,Head=1,Jaw=2,Crest=3,Foot=4;
        const float Shut=-30; // Jaw, from the sculpted gape
        internal const float Bout=2.8f, Pecks=1.7f, Beat=2.2f; // Seconds of one bout, of its pecking, and pecks a second
        internal const float Call=.42f; // How long the bill stays open

        readonly FaunaRig.Bone[] bones;
        readonly uint id;
        FaunaContact animal;
        float alert,rest,down,yaw,gape;
        bool begun;

        internal TuftlingMotion(FaunaRig.Bone[] bones,uint id) => (this.bones,this.id)=(bones,id);

        static bool Bows(in FaunaContact a) => a.Act==FaunaAct.Dig && Repeat(a.ActAge,Bout)<Pecks;

        // The turn of the head that is drawn is the one it sees by.
        internal static void Look(ref FaunaContact a,float seconds,float turn)
        {
            bool bows=Bows(in a);
            a.Gaze.Turn=bows || a.Rest>.5f?0:Clamp(turn+(a.Alarm>.5f?0:PocketbillMotion.Glance(a.Id,seconds)),-55,55);
            a.Gaze.Bow=bows?1:0;
            a.Gaze.Shut=a.Rest;
            float angle=a.Gaze.Turn*Deg2Rad;
            a.Gaze.Facing=a.Direction*Cos(angle)+new Vector2(a.Direction.y,-a.Direction.x)*Sin(angle);
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=begun?Max(0,seconds-Seconds):100;
            begun=true;
            Seconds=seconds;
            animal=a;
            void Ease(ref float value,float to,float rate) => value=Lerp(value,to,1-Exp(-rate*dt));
            Ease(ref alert,Max(a.Vigilance,a.Alarm),14);
            Ease(ref rest,a.Rest,2.5f);
            Ease(ref down,Bows(in a)?1:0,13);
            Ease(ref yaw,a.Gaze.Turn,22);
            Ease(ref gape,a.Act==FaunaAct.Call && a.ActAge<Call?1:0,30);
        }

        static Matrix4x4 Turn(Vector3 pivot,Quaternion rotation,Vector3 shift,Vector3 size) =>
            Matrix4x4.TRS(pivot+shift,rotation,size)*Matrix4x4.Translate(-pivot);

        static void Put(Span<Vector4> rows,int index,in Matrix4x4 matrix)
        {
            for(int i=0;i<3;i++) rows[3*index+i]=matrix.GetRow(i);
        }

        public void Write(Span<Vector4> rows)
        {
            float s=animal.Leap, crouch=animal.Air.x, landing=animal.Air.y, far=animal.Air.z;
            bool flies=s>0;
            float stroke=down*(.5f-.5f*Cos(animal.ActAge*Beat*2*PI));
            float breath=.011f*Sin(Seconds*Lerp(5.5f,2.2f,rest));
            float squash=.17f*crouch+.20f*landing+.10f*rest-.05f*alert+(flies?-.07f*Sin(PI*s):0);
            // The body sinks into its wool and widens as it does.
            var size=new Vector3(1+.45f*squash+breath,1-squash+breath,1+.35f*squash+breath);
            float middle=bones[Root].Pivot.y;
            float pitch=6*crouch+(flies?Lerp(-9-15*far,7+9*far,s):0)+7*landing+down*(33+13*stroke)-7*alert*(1-down);
            float sink=(middle-.10f)*squash+.075f*rest+.05f*down+.02f*stroke;
            var root=Turn(bones[Root].Pivot,Quaternion.Euler(pitch,0,0),new Vector3(0,-sink,.05f*crouch+.03f*down),size);
            Put(rows,Root,root);

            float nod=down*(17+15*stroke)-.7f*pitch*(1-down)+12*rest-15*gape;
            float tilt=(1-Max(rest,Max(alert,down)))*.2f*PocketbillMotion.Glance(id+1,Seconds);
            var head=root*Turn(bones[Head].Pivot,Quaternion.Euler(nod,(1-down)*yaw,tilt),new Vector3(0,.02f*alert-.02f*rest,0),Vector3.one);
            Put(rows,Head,head);
            // It shivers as it calls, and a pecking bill opens at the ground.
            float open=gape*(1+.16f*Sin(Seconds*70))+.45f*down*(1-stroke);
            Put(rows,Jaw,head*Turn(bones[Jaw].Pivot,Quaternion.Euler(Lerp(Shut,4,open),0,0),Vector3.zero,Vector3.one));
            float wind=1.4f*Sin(Seconds*3.1f+id%9);
            Put(rows,Crest,head*Turn(bones[Crest].Pivot,Quaternion.Euler(-13*alert+9*rest+wind+(flies?-12*(s-.4f):0)+10*landing,0,0),
                Vector3.zero,new Vector3(1,1+.16f*alert-.10f*rest,1)));

            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                // They trail after the push, fold under the wool and reach out for the landing.
                float reach=flies?(2*s-1)*(2*s-1):0;
                var shift=flies?new Vector3(0,.045f-.115f*reach,Lerp(-.12f,.10f,s)*(1+.4f*far)):Vector3.zero;
                float toes=flies?Lerp(46,-22,SmoothStep(0,1,s)):0;
                Put(rows,Foot+i,Turn(bones[Foot+i].Pivot,Quaternion.Euler(toes,side*4*squash,0),shift,Vector3.one));
            }
        }

        public float Seconds {get;private set;}
        public float Lungs=>.5f+.5f*Sin(Seconds*5);
        float IFaunaPose.Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;
    }
}
