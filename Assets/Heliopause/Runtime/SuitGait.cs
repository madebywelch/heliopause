using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // How a remote walker's stride follows from the feet the network sent. One
    // copy for a full suit and for a face in the crowd, so a person can pass
    // from one to the other in the middle of a step.
    internal struct SuitGait
    {
        internal float Phase, Weight, Length, Stance, Airborne, Look;
        internal float3 Direction;

        // Travel is in the walker's own frame.
        internal void Step(float3 travel,bool grounded,bool crouched,float pitch,bool snap,float step,bool swimming=false)
        {
            float aim=clamp(pitch,-36,41);
            Look=snap?aim:lerp(Look,aim,1-exp(-17*step));
            travel.y=0;
            float speed=min(5,length(travel));
            float drive=swimming?.34f+.4f*saturate(speed):grounded && speed>.045f?saturate(speed/1.12f):0;
            float low=crouched?1:0;
            var way=speed>1e-5f?normalize(travel):0;
            if(snap)
            {
                Weight=drive;
                Direction=way;
                Stance=low;
                Airborne=grounded?0:1;
                Phase=.5f;
            }
            Stance=Toward(Stance,low,step/.19f);
            Airborne=lerp(Airborne,grounded?0:1,1-exp(-15*step));
            if(drive>0)
            {
                if(Weight==0) Phase=travel.x<-.35f?1.5f:.5f;
                // Without a bottom the legs turn over slowly.
                Direction=lerp(Direction,swimming?float3(0,0,1):way,Weight==0?1:1-exp(-13*step));
                if(swimming) speed=.5f*(.35f+.75f*drive);
                float full=swimming?.5f:Stride(speed,Direction);
                Length=Weight==0 || snap?full:lerp(Length,full,1-exp(-12*step));
                Phase=Wrap(Phase+speed*step/Length);
            }
            Weight=Toward(Weight,drive,step/(drive>Weight?.155f:.265f));
        }

        static float Toward(float a,float b,float most) => abs(b-a)<=most?b:a+sign(b-a)*most;
        internal static float Wrap(float phase) => phase-2*floor(phase*.5f);
        static float Stride(float speed,float3 way) => (.42f+.159f*speed)*(1-.16f*abs(way.x)-.11f*max(0,-way.z));
    }

    // The same joints, boot placement and knee solver as SuitRig, on a plane of
    // ground and without a scene. SuitRig stays the reference. CrowdChecks
    // compares the two joint by joint.
    internal static class SuitPose
    {
        // Bones in rest pose metres, +Z forward, left before right.
        internal const int Chest=0, Helmet=1, Arm=2, Forearm=4, Glove=6, Leg=8, Shin=10, Boot=12, Bones=14;
        // Pivots of the right side. The left is mirrored.
        static readonly float3 Shoulder=float3(.224f,1.343f,-.008f), Elbow=float3(.290f,1.063f,.042f), Wrist=float3(.272f,.893f,.256f),
            Hip=float3(.114f,.875f,0), Knee=float3(.139f,.486f,.031f), Ankle=float3(.156f,.171f,.012f);

        internal static float3 Pivot(int bone)
        {
            if(bone==Chest) return float3(0,.875f,0);
            if(bone==Helmet) return 0;
            var p=(bone&~1) switch { Arm=>Shoulder, Forearm=>Elbow, Glove=>Wrist, Leg=>Hip, Shin=>Knee, _=>Ankle };
            return (bone&1)==0?float3(-p.x,p.yz):p;
        }

        // Turn and shift of rest pose points into the walker's frame.
        internal struct Bone { internal quaternion Turn; internal float4 Shift; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static quaternion Euler(float x,float y,float z) => Unity.Mathematics.quaternion.EulerZXY(radians(float3(x,y,z)));

        static quaternion Between(float3 a,float3 b)
        {
            a=normalize(a); b=normalize(b);
            float w=1+dot(a,b);
            return w<1e-6f?new Unity.Mathematics.quaternion(1,0,0,0):normalize(new Unity.Mathematics.quaternion(float4(cross(a,b),w)));
        }

        static Bone Set(quaternion turn,float3 at,float3 pivot) => new() { Turn=turn,Shift=float4(at-rotate(turn,pivot),0) };

        static float Stroke(float phase,float distance,float limit)
        {
            float half=abs(distance)*.5f, reach=min(half,limit), ratio=max(1,half/limit);
            float travel=phase<1?1-2*phase*ratio/(1+phase*(ratio-1)):2*smoothstep(0,1,phase-1)-1;
            return (distance<0?-1:1)*reach*travel;
        }

        // Slope is metres of rise per metre along x and z under the feet.
        static void Place(int side,float phase,in SuitGait g,float weight,float2 slope,float3 rest,out float3 foot,out quaternion boot)
        {
            float3 travel=g.Direction;
            float lateral=abs(travel.x);
            float width=.156f+.083f*lateral*weight;
            float dx=Stroke(phase,travel.x*g.Length,.129f*lateral+.001f);
            float dz=Stroke(phase,travel.z*g.Length,travel.z<0?.27f:.315f);
            var toe=Unity.Mathematics.quaternion.RotateY(radians((12*travel.x+side*(3+9*lateral))*weight));
            foot=rest+float3(side*width+dx*weight,0,.012f+dz*weight+g.Airborne*side*.072f);
            var normal=float3(0,1,0);
            if(g.Airborne<.5f)
            {
                foot.y+=clamp(dot(slope,foot.xz)-foot.y,-.12f,.13f);
                normal=normalize(float3(-slope.x,1,-slope.y));
            }
            float start=lerp(.96f,.66f,saturate(unlerp(.68f,1.1f,g.Length)));
            float swing=saturate(unlerp(start,2,phase));
            float arc=sin(PI*swing), lift=arc*arc*weight;
            float roll=15*travel.z*sin(2*PI*swing)*lift;
            boot=mul(mul(Between(float3(0,1,0),normal),toe),Euler(roll,0,0));
            float height=.116f+.035f*saturate(unlerp(.72f,1.12f,g.Length))-.029f*lateral;
            foot+=.171f*rotate(boot,float3(0,1,0))+float3(0,height*lift+g.Airborne*(.086f+side*.025f),0);
        }

        static float Drop(float3 foot,float3 hips,int side,float reach)
        {
            var d=foot-hips-float3(.114f*side,.875f,0);
            return max(0,-d.y-sqrt(max(0,reach*reach-d.x*d.x-d.z*d.z)));
        }

        // Rest is the height of the suit's origin over the soles.
        internal static void Solve(in SuitGait g,float2 slope,float3 rest,float breath,NativeArray<Bone> bones,int to)
        {
            float aloft=g.Airborne;
            float weight=smoothstep(0,1,g.Weight), crouch=smoothstep(0,1,g.Stance);
            float wave=cos(g.Phase*PI), forward=g.Direction.z*weight, across=g.Direction.x*weight;
            float sway=-(.014f+.009f*abs(g.Direction.x))*sin(g.Phase*PI)*weight;
            var hips=rest+float3(sway,-.405f*crouch-.007f*weight,-.095f*crouch);
            Place(-1,g.Phase,g,weight,slope,rest,out var left,out var leftBoot);
            Place(1,SuitGait.Wrap(g.Phase+1),g,weight,slope,rest,out var right,out var rightBoot);
            float reach=length(Knee-Hip)+length(Ankle-Knee)-.002f;
            hips.y-=min(.19f,max(Drop(left,hips,-1,reach),Drop(right,hips,1,reach)));
            var torso=Euler(27*crouch+3*forward-.4f*breath,7*across-5*wave*forward,-3*across+58*sway);
            var spine=hips+float3(0,.875f,0);
            bones[to+Chest]=Set(torso,spine,Pivot(Chest));
            // The bubble turns a little about the soft neck.
            var origin=spine+rotate(torso,float3(0,-.875f,0));
            var neck=origin+rotate(torso,float3(0,1.40f,0));
            var nod=Unity.Mathematics.quaternion.AxisAngle(rotate(torso,float3(1,0,0)),radians(g.Look*SuitRig.NeckGive));
            bones[to+Helmet]=Set(mul(nod,torso),neck+rotate(nod,origin-neck),0);
            Limb(0,-1,wave,left,leftBoot);
            Limb(1,1,-wave,right,rightBoot);

            void Limb(int hand,int side,float swingWave,float3 foot,quaternion boot)
            {
                var flip=float3(side,1,1);
                var shoulder=spine+rotate(torso,(Shoulder-float3(0,.875f,0))*flip+float3(0,.0045f,-.001f)*breath);
                float swing=swingWave*(18*forward+4*abs(across))-6*aloft+9*crouch;
                var arm=Euler(swing-.6f*breath,5*across,side*(3*weight+7*aloft+.9f*breath)-4*across*swingWave);
                var elbow=shoulder+rotate(arm,(Elbow-Shoulder)*flip);
                var forearm=mul(arm,Euler(-11*weight-19*aloft-30*crouch,0,0));
                var wrist=elbow+rotate(forearm,(Wrist-Elbow)*flip);
                bones[to+Arm+hand]=Set(arm,shoulder,Pivot(Arm+hand));
                bones[to+Forearm+hand]=Set(forearm,elbow,Pivot(Forearm+hand));
                bones[to+Glove+hand]=Set(forearm,wrist,Pivot(Glove+hand));

                float3 upper=(Knee-Hip)*flip, lower=(Ankle-Knee)*flip, hip=hips+Hip*flip;
                var target=foot-hip;
                float a=lengthsq(upper), b=lengthsq(lower);
                float span=clamp(length(target),.55f-.37f*crouch,sqrt(a)+sqrt(b));
                var axis=normalize(target);
                float along=(a-b+span*span)/(2*span);
                var ahead=rotate(boot,float3(0,0,1));
                var bend=normalizesafe(ahead-axis*dot(ahead,axis));
                var joint=axis*along+bend*sqrt(max(0,a-along*along));
                var thigh=Between(upper,joint);
                var shin=Between(lower,axis*span-joint);
                var knee=hip+rotate(thigh,upper);
                bones[to+Leg+hand]=Set(thigh,hip,Pivot(Leg+hand));
                bones[to+Shin+hand]=Set(shin,knee,Pivot(Shin+hand));
                bones[to+Boot+hand]=Set(boot,knee+rotate(shin,lower),Pivot(Boot+hand));
            }
        }
    }
}
