using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // The forehand carries the plough. Above walking pace the hind pair
        // gathers under it, then launches the animal in a long, low bound.
        static partial void Lowmane(ref FaunaBuild b) => b=new() {
            Name="Lowmane",Bulk=1.09f,Pose=(bones,build,id)=>new LowmaneMotion(bones,build,id),Acts=Grazer,
            // The shared solver rolls 50 mm ahead of the stance point.
            // The wide claws end 68 and 66 mm ahead of their centres.
            Feet=new Vector3[]{new(.220f,0,.574f),new(.209f,0,-.638f)},
            Stride=1.72f,Cadence=1.31f,Trot=new(.90f,1.38f),Bound=new(.94f,1.65f),Walking=Pacing,Trotting=Diagonal,Bounding=new[]{.536f,0},Pair=.92f,
            Track=.103f,Gap=.265f,Step=.114f,Touchdown=0,KneelBy=.496f,SitBy=.498f,TuckOut=1,Folded=new[]{.43f,-.39f},
            Tucked=new Fold[]{new(10,-51,87,109,112),new(-24,10,-77,-56,-53)},Slack=new Fold[]{new(6,-10,12,30,38),new(6,10,-8,16,24)},
            Flank=new(.90f,.378f),Height=.76f,Wrist=new(45,74),Shank=new(14,29),Vault=1.13f,Swagger=1.36f,Rear=1.16f,Sling=1.65f,
            Carry=new(-3,2,7,-18),Face=new(3,4,-7,-11),Nod=1.11f,Lip=new(0,-.077f,.033f),Stoop=.115f,Crop=.125f,Skull=20,
            Gape=1.07f,Swivel=46,Nibble=64,Flag=new(1,11),Swish=.65f,
            Chest=new(0,.962f,-.035f),Girth=new(.334f,.421f,.90f),Nape=new(0,1.15f,.51f),Head=new(0,.91f,1.216f),Cranium=new(.165f,.193f,.285f),Bow=45
        };

        static FaunaGesture? Grazer(FaunaAct act,float t)
        {
            if(act==FaunaAct.Graze)
            {
                // Push the brow across a fresh patch before taking the next mouthful.
                float u=Repeat(t,9.6f);
                if(u is <.8f or >3.6f) return null;
                float press=Sin(PI*(u-.8f)/2.8f);
                return new FaunaGesture {Reach=true,LipHeight=.121f-.022f*press,Face=9+25*press,
                    NeckYaw=19*press*Sin(2.6f*(u-2.2f)),Lean=.16f*press};
            }
            if(act==FaunaAct.Bask)
            {
                // Head high, mouth open, breath quick and shallow.
                float pant=.5f+.5f*Sin(t*9);
                return new FaunaGesture {Neck=-9+2*Sin(t*.31f),Face=-5,Jaw=4+3*pant,Swell=.3f*pant,Tail=5};
            }
            if(act!=FaunaAct.Ring) return null;
            // Lean into the weather, lifting the shield now and then to look over it.
            float look=SmoothStep(0,1,InverseLerp(.58f,1,Sin(t*.82f)));
            return new FaunaGesture {Neck=23-17*look,Face=22-16*look,NeckYaw=look*13*Sin(t*1.13f),
                Lean=.29f-.16f*look,Tail=-5,Crest=.38f};
        }
    }

    // Three sections of skirt hang from each flank. The roots follow the
    // ribs, the tips swing behind the shoulder and gather as the legs fold.
    internal sealed class LowmaneMotion : IFaunaPose
    {
        const int Extra=6;
        readonly FaunaMotion body;
        readonly FaunaRig.Bone[] bones;
        readonly int count;
        float step,pace,turn,fold,air;

        internal LowmaneMotion(FaunaRig.Bone[] bones,FaunaBuild build,uint id)
        {
            this.bones=bones;
            count=bones.Length-Extra;
            body=new FaunaMotion(bones[..count],build,id);
        }

        public float Seconds => body.Seconds;
        public float Lungs => body.Lungs;
        public float Crest => body.Crest;
        public float Young => body.Young;
        public float Old => body.Old;
        public float Flush => body.Flush;
        public float Dead => body.Dead;

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=seconds-body.Seconds;
            bool cooling=a.Act==FaunaAct.Stand && a.Focus==Vector2.zero && !a.Dead;
            // The field can nominate a patch before the animal reaches it.
            // Keep the brow clear while walking to it or raising the alarm.
            if(a.Act==FaunaAct.Graze && (a.Graze<.55f && a.Lip<FaunaGestures.FanLip || a.Vigilance>.6f))
            {
                var seeking=a;
                seeking.Act=FaunaAct.Free;
                body.Advance(in seeking,seconds);
            }
            else if(cooling)
            {
                // The shared stand hangs its head over the dead. This one airs itself.
                var airing=a;
                airing.Act=FaunaAct.Bask;
                body.Advance(in airing,seconds);
            }
            else body.Advance(in a,seconds);
            float track=dt is >=0 and <.25f ? 1-Exp(-9*dt) : 1;
            air=Lerp(air,cooling?1:0,dt is >=0 and <.25f ? 1-Exp(-1.5f*dt) : 1);
            step=a.Phase;
            pace=Lerp(pace,Clamp01(FaunaModels.Pace(in a)*.32f)*(1-Dead),track);
            turn=Lerp(turn,Clamp(a.TurnRate,-1,1)*(1-Dead),track);
            fold=a.Rest;
        }

        public void Write(Span<Vector4> rows)
        {
            body.Write(rows[..(count*3)]);
            for(int i=0;i<Extra;i++)
            {
                var bone=bones[count+i];
                int start=3*bone.Parent;
                float side=i<3?-1:1,phase=step-.63f*(i%3);
                float across=side*(.039f*pace*Sin(phase)+.03f*Lungs)-.065f*turn+side*.16f*air; // Held off the ribs in the heat
                float back=pace*(.081f+.093f*Cos(phase-.9f));
                // The coat of a calf is present from birth, but has a shorter fringe.
                float length=1-.17f*Young;
                if(fold>0)
                {
                    var m=rows[start+1];
                    float height=m.x*bone.Pivot.x+m.y*bone.Pivot.y+m.z*bone.Pivot.z+m.w;
                    length=Clamp((height-.032f)/.73f,.18f,length);
                    across+=side*.175f*fold;
                }
                // Shear and shorten about the fixed root in the parent frame.
                for(int r=0;r<3;r++)
                {
                    var m=rows[start+r];
                    float lift=m.y*(length-1)-across*m.x+back*m.z;
                    m.y+=lift;
                    m.w-=lift*bone.Pivot.y;
                    rows[(count+i)*3+r]=m;
                }
            }
        }
    }
}
