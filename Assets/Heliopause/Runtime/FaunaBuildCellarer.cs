using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        static partial void Cellarer(ref FaunaBuild b) => b=new() {
            Name="Cellarer",Bulk=.32f,Height=.11f,Stride=.20f,Feet=Array.Empty<Vector3>(),
            Chest=new(0,.066f,0),Girth=new(.075f,.045f,.12f),
            Pose=(bones,_,_)=>CellarerMotion.Of(bones)
        };
    }

    internal sealed class CellarerMotion : IFaunaPose
    {
        const int Run=0,Lick=12,Guard=20,Knock=21,Slip=25,Tall=31,Fallen=32,Asleep=33,Dig=34,End=46;
        // cellarer.py writes five axial joints followed by six hip, knee, toe chains.
        const int Arms=5,Middle=Arms+6,Rear=Middle+6;
        static CellarerMotion shared;
        readonly FaunaRig.Bone[] bones;
        readonly Vector4[][] frames=new Vector4[End][];
        readonly Matrix4x4[] pose;
        readonly Vector4[] climb;
        bool climbing;
        int a,b;
        float blend;

        internal static CellarerMotion Of(FaunaRig.Bone[] bones) =>
            shared!=null && shared.bones==bones ? shared : shared=new CellarerMotion(bones);

        CellarerMotion(FaunaRig.Bone[] bones)
        {
            this.bones=bones;
            pose=new Matrix4x4[bones.Length];
            climb=new Vector4[bones.Length*3];
            for(int i=Run;i<Lick;i++) frames[i]=Pose(run:i/12f);
            for(int i=Lick;i<Guard;i++) frames[i]=Pose(lick:.5f-.5f*Cos((i-Lick)*PI/4));
            frames[Guard]=Pose();
            frames[Knock]=frames[Guard];
            frames[Knock+1]=Pose(knock:-.35f);
            frames[Knock+2]=Pose(knock:1);
            frames[Knock+3]=frames[Guard];
            for(int i=Slip;i<Tall;i++) frames[i]=Pose(slip:(i-Slip)/5f);
            for(int i=Dig;i<End;i++) frames[i]=Pose(dig:(i-Dig)/12f);
            frames[Tall]=Pose(stand:true);
            frames[Fallen]=Pose(dead:true);
            frames[Asleep]=Pose(asleep:true);
        }

        // A call is one strike. The town schedules the intervals between strikes.
        public void Advance(in FaunaContact animal,float seconds)
        {
            Seconds=seconds;
            climbing=animal.Act==FaunaAct.Walk && animal.CaseTravel!=0;
            if(climbing)
            {
                Pose(run:animal.Phase/(2*PI),travel:animal.CaseTravel);
                return;
            }
            if(animal.Dead) { Sample(Fallen,Asleep,0); return; }
            if(animal.Rest>0) { Sample(Asleep,Dig,0); return; }
            float t=Max(0,animal.ActAge);
            switch(animal.Speed>0 && animal.Act==FaunaAct.Free?FaunaAct.Walk:animal.Act)
            {
                case FaunaAct.Walk: Sample(Run,Lick,animal.Phase/(2*PI)); break;
                case FaunaAct.Dig: Sample(Dig,End,t/.48f); break;
                case FaunaAct.Lick: Sample(Lick,Guard,t/.36f); break;
                case FaunaAct.Call: Sample(Knock,Slip,t/.27f,false); break;
                case FaunaAct.Lie: Sample(Slip,Tall,t/.42f,false); break;
                case FaunaAct.Stand: Sample(Tall,Fallen,0); break;
                default: Sample(Guard,Knock,0); break;
            }
        }

        void Sample(int start,int end,float cycle,bool loop=true)
        {
            float f=loop?Repeat(cycle,1)*(end-start):Clamp01(cycle)*(end-start-1);
            int i=FloorToInt(f);
            a=start+i;
            b=a+1<end?a+1:loop?start:a;
            blend=f-i;
        }

        public void Write(Span<Vector4> rows)
        {
            if(climbing) { climb.AsSpan().CopyTo(rows); return; }
            for(int i=0;i<rows.Length;i++) rows[i]=Vector4.LerpUnclamped(frames[a][i],frames[b][i],blend);
        }

        public float Seconds {get;private set;}
        public float Lungs=>0;
        public float Crest=>0;
        public float Young=>0;
        public float Old=>0;
        public float Flush=>0;
        public float Dead=>0;

        Vector4[] Pose(float dig=-1,float run=-1,float lick=-1,float knock=0,float slip=0,bool stand=false,bool dead=false,bool asleep=false,float travel=0)
        {
            var rows=travel==0?new Vector4[bones.Length*3]:climb;
            var path=travel==0?default:new CellarerPath(Sign(travel));
            float distance=Abs(travel);
            var origin=travel==0?default:path.Body(distance);
            var toBody=travel==0?Quaternion.identity:Quaternion.Inverse(path.Facing(distance));
            void Set(int i,Vector3 at,Quaternion turn)
            {
                pose[i]=Matrix4x4.TRS(at-turn*bones[i].Pivot,turn,Vector3.one);
                for(int k=0;k<3;k++) rows[i*3+k]=pose[i].GetRow(k);
            }
            void Joint(int i,float pitch,float yaw,Vector3 shift=default)
            {
                var parent=pose[bones[i].Parent];
                Set(i,parent.MultiplyPoint3x4(bones[i].Pivot+shift),parent.rotation*Quaternion.Euler(pitch,yaw,0));
            }

            bool moving=run>=0;
            float bend=moving?8*Cos(2*PI*run):0;
            float lift=moving?.003f*Sin(2*PI*run)*Sin(2*PI*run):0;
            if(stand) lift=.014f;
            if(dead || asleep) lift=-.028f;
            float dip=dig>=0?.65f-.35f*Cos(2*PI*dig):lick>=0?1:0;
            float dive=SmoothStep(0,1,slip);
            var root=bones[0].Pivot;
            Set(0,root+new Vector3(0,lift-.39f*dive,.11f*dive),Quaternion.Euler(78*dive,-bend,0));
            Joint(1,8*dip+4*knock,2*bend);
            Joint(2,moving?2:14+6*dip+4*Max(0,lick)+15*knock-12*dive,-bend);
            Joint(3,Max(0,lick)*12,0,Vector3.forward*(Max(0,lick)*.011f));
            Joint(4,-10*dive,-1.5f*bend);

            for(int i=Arms;i<bones.Length;i+=3)
            {
                var body=pose[bones[i].Parent];
                var hip=bones[i].Pivot;
                var knee=bones[i+1].Pivot;
                var ankle=bones[i+2].Pivot;
                var start=body.MultiplyPoint3x4(hip);
                var foot=ankle;
                if(stand) foot.x=hip.x+(ankle.x-hip.x)*.3f;
                if(dead) foot.x*=1.25f;
                if(asleep) foot.x*=.85f;
                if(dig>=0 && i<Middle)
                {
                    // Reach above the sand, then rake back under load.
                    float angle=2*PI*dig;
                    foot+=new Vector3(0,.012f+.023f*Cos(angle),.048f*Sin(angle));
                }
                else if(moving && i<Middle) foot=body.MultiplyPoint3x4(ankle+new Vector3(0,.018f,.012f));
                else if(moving)
                {
                    // Opposite diagonals. Stance travels back half a stride.
                    float u=Repeat(run+((hip.x<0)==(i<Rear)?0:.5f),1);
                    foot.z+=u<.5f?.05f-.20f*u:-.05f*Cos(2*PI*(u-.5f));
                    foot.y+=.021f*Max(0,-Sin(2*PI*u));
                }
                else if(slip>0)
                {
                    var folded=new Vector3(ankle.x*.48f,ankle.y+.025f,ankle.z-.028f);
                    foot=body.MultiplyPoint3x4(Vector3.Lerp(ankle,folded,Min(1,slip*3)));
                }
                if(travel!=0)
                {
                    // Stance subtracts exactly the distance the body advances.
                    // Transform back from the fixed tread even across the hinge.
                    var contact=path.At(distance+foot.z,-Sign(travel)*foot.x);
                    var target=toBody*(contact-origin);
                    if(i<Middle) foot.y=Max(foot.y,target.y+ankle.y+.008f);
                    else foot=target+Vector3.up*foot.y;
                }
                // Preserve the bend plane as the whole animal tips into the shaft.
                var rest=ankle-hip;
                var reach=foot-start;
                var offset=knee-hip;
                float along=Vector3.Dot(offset,rest)/rest.sqrMagnitude;
                var mid=start+reach*along+Quaternion.FromToRotation(rest,reach)*(offset-rest*along)*(stand?.1f:1);
                Set(i,start,Quaternion.FromToRotation(knee-hip,mid-start));
                Set(i+1,mid,Quaternion.FromToRotation(ankle-knee,foot-mid));
                Set(i+2,foot,slip>0?body.rotation:Quaternion.identity);
            }
            return rows;
        }
    }
}
