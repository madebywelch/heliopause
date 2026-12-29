using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Mender(ref FaunaBuild b) => b=new() {
            Name="Mender", Bulk=.25f, Height=.28f,
            Chest=new(0,.14f,0), Girth=new(.15f,.08f,.225f),
            Feet=new Vector3[]{new(.20f,0,.40f),new(.45f,0,.15f),new(.43f,0,-.15f)},
            Stride=.20f, Cadence=1, Step=.04f, Walking=new[]{1f,.5f,0}, Pair=.5f,
            Bounding=new[]{1f,.5f,0}, Pose=(bones,_,_)=>MenderMotion.Of(bones)
        };
    }

    // As with Stonepip, solve once per skeleton. FaunaRig writes each pose
    // immediately after Advance, so the whole troupe shares one player.
    internal sealed class MenderMotion : IFaunaPose
    {
        const int Steps=24, Scrape=Steps+1, Lift=Steps+2;
        static MenderMotion shared;
        readonly FaunaRig.Bone[] bones;
        readonly Vector4[][] frames=new Vector4[Lift+1][];
        int frame,next;
        float mix,weight,tuck;
        bool loaded;

        internal static MenderMotion Of(FaunaRig.Bone[] bones) =>
            shared!=null && shared.bones==bones ? shared : shared=new MenderMotion(bones);

        MenderMotion(FaunaRig.Bone[] bones)
        {
            this.bones=bones;
            var a=new FaunaContact {Species=FaunaKinds.Mender,Scale=1,Travel=Vector2.up};
            for(int i=0;i<=Lift;i++)
            {
                a.Speed=i>=Steps?0:.32f;
                a.Phase=i*(2*PI/Steps);
                var rows=frames[i]=new Vector4[3*bones.Length];
                var trunk=bones[0].Pivot;
                Carry(a,i>=Steps,out var lean,out var shift);
                Put(rows,0,lean,trunk+shift-lean*trunk);
                for(int leg=0;leg<6;leg++)
                {
                    // Each chain in mender.py is upper, shin, foot. The two
                    // spades stay parallel to the ice throughout the stroke.
                    int hip=1+3*leg;
                    var socket=bones[hip].Pivot;
                    var start=trunk+shift+lean*(socket-trunk);
                    var knee=start+lean*(bones[hip+1].Pivot-socket);
                    var ankle=bones[hip+2].Pivot;
                    var step=FaunaModels.Step(a,leg)-FaunaModels.Foot(a.Species,leg);
                    if(leg<2 && i>=Scrape)
                        step=i==Scrape?new Vector3(0,0,.085f):new Vector3(leg==0?.07f:-.07f,.095f,-.06f);
                    var aim=ankle+step-start;
                    float d=aim.magnitude;
                    float thigh=(knee-start).sqrMagnitude, shank=(ankle-bones[hip+1].Pivot).sqrMagnitude;
                    float along=(thigh-shank+d*d)/(2*d);
                    var bend=Vector3.ProjectOnPlane(knee-start,aim).normalized;
                    var joint=start+aim.normalized*along+bend*Sqrt(Max(0,thigh-along*along));
                    var upper=Quaternion.FromToRotation(knee-start,joint-start)*lean;
                    var shin=Quaternion.FromToRotation(ankle-bones[hip+1].Pivot,ankle+step-joint);
                    Put(rows,hip,upper,start-upper*socket);
                    Put(rows,hip+1,shin,joint-shin*bones[hip+1].Pivot);
                    Put(rows,hip+2,Quaternion.identity,step);
                }
            }
        }

        // Front and rear foot of one side stand with the middle foot of the
        // other. The shell settles while the load changes tripods and is highest
        // midway through a stance, as measured in walking flies
        // (elifesciences.org/articles/65878). It leans over the feet that carry
        // it and dips towards the middle one, which stands alone on its side.
        static void Carry(in FaunaContact a,bool still,out Quaternion lean,out Vector3 shift)
        {
            (lean,shift)=(Quaternion.identity,Vector3.zero);
            if(still) return;
            float load=0;
            for(int leg=0;leg<6;leg++) load+=(leg is 0 or 3 or 4?1:-1)*FaunaModels.Stance(a,leg)/3;
            float held=SmoothStep(0,1,Abs(load));
            load=Sign(load)*held;
            shift=new(-.005f*load,Lerp(-.008f,.004f,held),0);
            lean=Quaternion.Euler(0,0,-1.5f*load);
        }

        static void Put(Vector4[] rows,int bone,Quaternion turn,Vector3 shift)
        {
            var m=Matrix4x4.TRS(shift,turn,Vector3.one);
            for(int i=0;i<3;i++) rows[3*bone+i]=m.GetRow(i);
        }

        public void Advance(in FaunaContact a,float seconds)
        {
            Seconds=seconds;
            tuck=a.Rest;
            loaded=a.CarryingFrost;
            if(a.Feeding)
            {
                frame=Scrape;
                next=Lift;
                mix=.5f+.5f*Cos(a.Phase);
                weight=1;
                return;
            }
            float at=Repeat(a.Phase/(2*PI),1)*Steps;
            frame=(int)at%Steps;
            next=(frame+1)%Steps;
            mix=at-Floor(at);
            weight=SmoothStep(0,1,FaunaModels.Pace(a)/.31f);
        }

        public void Write(Span<Vector4> rows)
        {
            for(int i=0;i<rows.Length;i++)
            {
                var moving=Vector4.LerpUnclamped(frames[frame][i],frames[next][i],mix);
                rows[i]=weight==1?moving:Vector4.LerpUnclamped(frames[Steps][i],moving,weight);
                if(loaded && i>=3 && i<21) rows[i]=frames[Lift][i];
                // Draw the legs in under the shell to pass through the door.
                if(tuck>0 && i>=3 && i%3==0)
                    rows[i]*=1-.47f*tuck;
            }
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
