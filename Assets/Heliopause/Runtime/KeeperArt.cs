using System;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal enum KeeperPose { Hop, Carry, Rake, Sit, Flee, Watch, Plug, Rest, Hold }

    // All distances inside the rig are millimetres. The origin is between the
    // feet and +Z is forward. Each joint is the frame of a cross section of skin.
    internal sealed partial class KeeperArt : IDisposable
    {
        const int Pelvis=0, Waist=1, Chest=2, Neck=3, Skull=4, Leg=5, Arm=13, Load=21;
        const float Tau=2*PI;
        static readonly int Bones=Shader.PropertyToID("_KeeperBones");
        static readonly int Coat=Shader.PropertyToID("_KeeperCoat");
        static readonly int Lamp=Shader.PropertyToID("_KeeperLamp");
        readonly MaterialPropertyBlock props=new();
        readonly Matrix4x4[] rig=new Matrix4x4[Load+1];
        readonly Mesh[] levels=new Mesh[4];
        readonly Material material=new(Resources.Load<Shader>("KeeperArt")) {name="Hearthkeeper"};
        readonly Motion[] actors=new Motion[16];

        // Only changes of behaviour need easing. Never filter the gait itself:
        // that would slide planted feet, particularly at low frame rates.
        sealed class Motion
        {
            internal readonly Matrix4x4[] last=new Matrix4x4[Load],from=new Matrix4x4[Load];
            internal int frame=-1;
            internal uint seed;
            internal KeeperPose pose;
            internal float start;

            internal void Join(Matrix4x4[] target,KeeperPose next,uint id,float seconds)
            {
                if(frame<0 || frame<Time.frameCount-2 || seed!=id) start=seconds-1;
                else if(next!=pose)
                {
                    Array.Copy(last,from,Load);
                    start=seconds;
                }
                seed=id;
                pose=next;
                frame=Time.frameCount;
                float t=Repeat(seconds-start,900)/(pose==KeeperPose.Flee?.09f:.24f);
                if(t<1)
                {
                    t=SmoothStep(0,1,t);
                    for(int i=0;i<Load;i++)
                    {
                        Vector3 p=Vector3.Lerp(from[i].GetColumn(3),target[i].GetColumn(3),t);
                        target[i]=Matrix4x4.TRS(p,Quaternion.Slerp(from[i].rotation,target[i].rotation,t),Vector3.one);
                    }
                }
                Array.Copy(target,last,Load);
            }
        }

        RenderParams Prepare(float distance,out Mesh mesh)
        {
            int level=distance<4?0:distance<13?1:distance<36?2:3;
            mesh=levels[level]??=new Sculpt(level).Build();
            return new RenderParams(material) {matProps=props,receiveShadows=true,lightProbeUsage=LightProbeUsage.Off,
                shadowCastingMode=level<3?ShadowCastingMode.On:ShadowCastingMode.Off};
        }

        // Only submesh 1 belongs to the abandoned bundle. Keep its joint
        // above the rig floor and sink the whole draw into the moss.
        internal void Drop(Vector3 ground,Quaternion rotation,float distance,float exposure)
        {
            if(!(exposure>0)) return;
            rig[Load]=Matrix4x4.Translate(Vector3.up*110);
            props.SetMatrixArray(Bones,rig);
            props.SetVector(Coat,Vector4.zero);
            props.SetVector(Lamp,Vector4.zero);
            var draw=Prepare(distance,out var mesh);
            float height=SmoothStep(-.11f,.083f,exposure);
            var origin=ground+rotation*Vector3.up*(height-.11f);
            Graphics.RenderMesh(draw,mesh,1,Matrix4x4.TRS(origin,rotation,Vector3.one));
        }

        internal void Draw(int slot,Vector3 feet,Quaternion rotation,float distance,uint seed,
            KeeperPose pose,float seconds,float amount,float snow,bool inLamp,float ventGlow=0)
        {
            var actor=actors[slot]??=new Motion();
            // Unrelated size, pigment and timing even for sequential IDs.
            uint code=unchecked(seed*2654435761u);
            float tint=(code&255)/255f, size=.94f+.12f*((code>>8)&255)/255f;
            float clock=seconds+Tau*(code>>16)/65536f;
            float blink=pose==KeeperPose.Rest?1:Clamp01(1-Abs(Repeat(clock*1.4f,Tau)-PI)*14);
            Animate(pose,clock,Clamp01(amount),inLamp);
            actor.Join(rig,pose,seed,seconds);
            props.SetMatrixArray(Bones,rig);
            props.SetVector(Coat,new Vector4(tint,Clamp01(snow),inLamp?1:0,blink));
            // Caps sit on the wall just below the wet rim. Their height
            // relative to the feet changes as the watcher climbs the vent.
            float glow=pose==KeeperPose.Watch?Clamp01(ventGlow):0;
            props.SetVector(Lamp,new Vector4(glow,Lerp(.50f,.24f,amount)-.15f,0,0));
            var draw=Prepare(distance,out var mesh);
            var at=Matrix4x4.TRS(feet,rotation,Vector3.one*size);
            Graphics.RenderMesh(draw,mesh,0,at);
            if(pose is KeeperPose.Carry or KeeperPose.Hold or KeeperPose.Plug) Graphics.RenderMesh(draw,mesh,1,at);
        }

        void Frame(int bone,Vector3 p,Vector3 axis)
        {
            // Preserve the lateral axis even on a nearly vertical spine.
            var up=Vector3.Cross(axis,Vector3.right);
            rig[bone]=Matrix4x4.TRS(p,Quaternion.LookRotation(axis,up),Vector3.one);
        }

        void Limb(int root,Vector3 start,Vector3 elbow,Vector3 wrist,Vector3 end,Vector3 direction)
        {
            var a=(elbow-start).normalized;
            var b=(wrist-elbow).normalized;
            Frame(root,start,a);
            Frame(root+1,elbow,a+b);
            Frame(root+2,wrist,b+direction);
            Frame(root+3,end,direction);
        }

        void Animate(KeeperPose pose,float clock,float phase,bool lit)
        {
            bool carry=pose==KeeperPose.Carry, plugging=pose==KeeperPose.Plug;
            bool flee=pose==KeeperPose.Flee, hop=pose==KeeperPose.Hop || flee;
            bool rake=pose==KeeperPose.Rake, rest=pose==KeeperPose.Rest;
            bool watch=pose==KeeperPose.Watch, sit=pose is KeeperPose.Sit or KeeperPose.Hold || watch;
            float breathe=Sin(3.4f*clock), gaze=lit?0:Sin(clock*1.15f)*Sin(clock*.49f);
            float stroke=Sin(phase*Tau), stride=Cos(phase*Tau);
            float lean=carry?10*stride:rake?5:0;
            // Contact takes the first fifth of the bound. At 1.92 m/s² a 45 cm/s
            // launch gives 5.3 cm of clearance and 0.47 s in the air.
            float flight=Clamp01((phase-.18f)/.82f);
            float lift=hop?(flee?42:53)*4*flight*(1-flight):0;
            float nod=hop?13*stroke:carry?4*Abs(stroke):rake?5*stride:0;
            float push=plugging?SmoothStep(0,1,.5f-.5f*stride):0;
            float reach=rake?SmoothStep(0,1,1-phase/.70f)+SmoothStep(0,1,(phase-.70f)/.30f):0;
            float bob=nod+2*breathe;
            float erect=sit?(watch?SmoothStep(0,1,phase):1):0;
            Vector3 hip,belly,chest,neck,head;
            float pitch,turn=gaze*(sit?31:7);
            if(sit)
            {
                hip=new(0,110,-23);
                belly=new(0,158+28*erect,-9);
                chest=new(0,196+68*erect+breathe,33);
                neck=new(0,228+88*erect+breathe,51);
                head=new(0,267+108*erect+breathe*2,80);
                pitch=9+gaze*6;
            }
            else if(carry || plugging)
            {
                hip=new(lean,119+nod,-133);
                belly=new(lean,160+bob,-52);
                chest=new(lean,202+bob-26*push,42+23*push);
                neck=new(lean,239+bob-38*push,109+31*push);
                head=new(lean,270+bob-42*push,165+42*push);
                pitch=7+5*push;
            }
            else
            {
                hip=new(0,134+lift-nod,-143);
                belly=new(0,146+lift+breathe,-62);
                chest=new(lean,(rest?99:rake?133:148)+bob+lift,42+12*reach);
                neck=new(lean,chest.y-(rest?23:rake?11:0),112+15*reach);
                head=new(lean+gaze*4,neck.y-(rake?15:rest?14:0),159+19*reach);
                pitch=rest?16:rake?22:9-nod*.45f;
                if(rest)
                {
                    // Curl round the inside forearm, with the chin on the paw.
                    hip=new(-24,113,-124);
                    belly=new(-14,115+breathe,-49);
                    chest=new(22,100+breathe,35);
                    neck=new(64,82+breathe,92);
                    head=new(106,66+breathe,106);
                    turn=73;
                }
            }
            Frame(Pelvis,hip,belly-hip);
            Frame(Waist,belly,chest-hip);
            Frame(Chest,chest,neck-belly);
            Frame(Neck,neck,head-chest);
            rig[Skull]=Matrix4x4.TRS(head,Quaternion.Euler(pitch,turn,gaze*4),Vector3.one);
            rig[Load]=Matrix4x4.TRS(new Vector3(lean,143+bob-46*push,194+97*push),
                Quaternion.Euler(push*70,0,stroke*4),Vector3.one);

            for(int side=-1;side<=1;side+=2)
            {
                int offset=side<0?0:4;
                // Loaded hind feet are half a stride apart. Recover one while
                // the other is planted. Both hind feet trail on a fast bound.
                float swing=carry?Max(0,side*stroke):0;
                float rear=sit?73:rest?-49:carry?-43-42*stride*side:-102;
                if(hop) rear+=(flee?107:67)*Sin((flight-.5f)*Tau)*Sin(flight*PI);
                float above=14+lift+26*swing;
                var foot=new Vector3(side*86,above,rear);
                var knee=new Vector3(side*86,hip.y-29+8*swing,hip.z+57+(rear+102)*(sit?0:.3f));
                var ankle=foot+new Vector3(0,16+11*swing,-54);
                Limb(Leg+offset,hip+new Vector3(54*side,-14,0),knee,ankle,foot,Vector3.forward);

                var shoulder=chest+new Vector3(41*side,-18,-4);
                Vector3 hand,elbow,wrist,direction;
                if(sit && pose!=KeeperPose.Hold)
                {
                    hand=new(side*35,chest.y-70+side*8,126);
                    elbow=new(side*94,chest.y-63,51);
                    wrist=hand+new Vector3(31*side,-11,-28);
                    direction=new Vector3(-side*.77f,.34f,.63f).normalized;
                }
                else if(carry || plugging || pose==KeeperPose.Hold)
                {
                    // Both palms cup the lower half. Stagger the grips as
                    // weight shifts onto the supporting hind foot.
                    float grip=side*(4+stride*3);
                    hand=new(lean+side*78,98+bob-46*push+grip,230+97*push-grip);
                    elbow=new(lean+side*106,109+bob-28*push+grip,111+70*push);
                    wrist=hand+new Vector3(side*7,-21,-41);
                    direction=new Vector3(-side*.25f,.48f,.84f).normalized;
                }
                else
                {
                    float recover=rake && side>0?Sin(PI*Clamp01((phase-.7f)/.3f)):0;
                    float ahead=rest?99:rake && side>0?122+123*reach:139;
                    if(hop) ahead+=(flee?112:74)*Sin((.5f-flight)*Tau)*Sin(flight*PI);
                    hand=new(side*95,17+lift+32*recover,ahead);
                    elbow=new(side*110,Mathf.Lerp(shoulder.y,hand.y,.43f),Mathf.Lerp(shoulder.z,hand.z,.24f)-17);
                    wrist=hand+new Vector3(side*6,21,-37);
                    direction=new Vector3(-side*.11f,-.14f+.37f*recover,1).normalized;
                }
                Limb(Arm+offset,shoulder,elbow,wrist,hand,direction);
            }
        }

        public void Dispose()
        {
            foreach(var mesh in levels) if(mesh) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(material);
        }
    }
}
