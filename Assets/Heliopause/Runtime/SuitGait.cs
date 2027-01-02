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

        quaternion heading;
        float left, right, progress;
        int swinging;
        bool follow;
        internal bool Turning { get; private set; }

        // A stationary walker rotates about the same point on the ground or deck.
        // Keep each boot's heading relative to the hips until it leaves the floor.
        void Pivot(quaternion facing,bool standing,float dt)
        {
            Turning=false;
            var previous=heading;
            heading=standing?facing:default;
            if(!standing || lengthsq(previous.value)==0)
            {
                left=right=progress=0;
                swinging=0;
                return;
            }
            var ahead=rotate(mul(conjugate(facing),previous),float3(0,0,1));
            float delta=degrees(atan2(ahead.x,ahead.z));
            Turning=swinging!=0 || abs(delta)>.001f;
            left+=delta;
            right+=delta;
            float turn=abs(left)>abs(right)?left:right;
            if(swinging==0)
            {
                if(abs(turn)<22) return;
                swinging=turn<0?1:-1;
                follow=true;
            }
            // The ankles sit 156 mm out and 105 mm behind the root. At 48
            // degrees the trailing ankle still clears the centre by 26 mm.
            // Finish sooner on a fast turn, before that limit is reached.
            left=clamp(left,-48,48);
            right=clamp(right,-48,48);
            float planted=swinging<0?right:left;
            progress=min(1,max(progress+dt/.16f,(abs(planted)-28)/20));
            if(progress<1) return;
            if(swinging<0) left=0;
            else right=0;
            swinging=follow?-swinging:0;
            follow=false;
            progress=0;
        }

        internal struct BootTurn
        {
            internal float Yaw, Lift;
            internal float3 Step;
            internal readonly float3 Around(float3 sole) =>
                Step+(Yaw==0?sole:rotate(Unity.Mathematics.quaternion.RotateY(radians(Yaw)),sole));
        }

        internal readonly BootTurn Boot(int side)
        {
            float t=swinging==side?progress:0;
            return new BootTurn { Yaw=(side<0?left:right)*(1-smoothstep(0,1,t)), Lift=.055f*sin(PI*t) };
        }

        // Where the chin and the back of the head still clear the glass.
        internal static float Nod(float degrees) => clamp(degrees,-30,32);

        // Share a glance between the neck and the trunk. In a crouch the
        // chest already faces the ground. Looking level must undo that bend.
        internal readonly void Glance(out float lean,out float neck)
        {
            float relative=Look-27*smoothstep(0,1,Stance);
            lean=clamp(sign(relative)*max(0,abs(relative)-8)/3,-12,12);
            neck=Nod(relative-lean);
        }

        // Travel is in the walker's own frame. Lope is how far a step carries here.
        internal void Step(float3 travel,quaternion facing,bool grounded,bool crouched,float pitch,float lope,bool snap,float step,bool swimming=false)
        {
            float aim=clamp(pitch,-36,41);
            Look=snap?aim:lerp(Look,aim,1-exp(-17*step));
            travel.y=0;
            float speed=min(Footing.GroundSprint,length(travel));
            float drive=swimming?.34f+.4f*saturate(speed):grounded?Legs.Drive(speed):0;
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
                float full=swimming?.5f:Legs.Stride(speed,Direction,lope);
                float was=Weight==0 || snap?full:Length;
                Length=lerp(was,full,1-exp(-12*step));
                Phase=Wrap(Legs.Next(Phase,speed*step,was,Length));
            }
            Weight=Toward(Weight,drive,step/(drive>Weight?.155f:.36f));
            if(snap) heading=default;
            Pivot(facing,grounded && !swimming && Weight==0,min(step,.15f));
        }

        static float Toward(float a,float b,float most) => abs(b-a)<=most?b:a+sign(b-a)*most;
        internal static float Wrap(float phase) => phase-2*floor(phase*.5f);
    }

    // The same joints, boot placement and knee solver as SuitRig, on a plane of
    // ground and without a scene. SuitRig stays the reference. CrowdChecks
    // compares the two joint by joint.
    internal static class SuitPose
    {
        // Bones in rest pose metres, +Z forward, left before right.
        internal const int Chest=0, Helmet=1, Arm=2, Forearm=4, Glove=6, Leg=8, Shin=10, Boot=12, Face=14, Bones=15;
        // ManModel's head joint in the fitted suit.
        internal static float3 FacePivot => float3(0,1.557f,.012f);
        // Pivots of the right side. The left is mirrored.
        static readonly float3 Shoulder=float3(.224f,1.343f,-.008f), Elbow=float3(.290f,1.063f,.042f), Wrist=float3(.272f,.893f,.256f),
            Hip=float3(.114f,.875f,0), Knee=float3(.139f,.486f,.031f), Ankle=float3(.156f,.171f,.012f);

        internal static float3 Pivot(int bone)
        {
            if(bone==Chest) return float3(0,.875f,0);
            if(bone==Helmet || bone==Face) return 0;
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

        internal struct Grip
        {
            internal float Tuck, Lift, Hang;
            internal bool Scoped;
            internal quaternion Rotation;
        }

        internal static float3 Point(Bone bone,int k) => rotate(bone.Turn,Pivot(k))+bone.Shift.xyz;

        // CrewSuit.PlaceGrip in the body frame. A case hangs from the arm.
        // For an instrument the sight sets the target and the wrist sets the mount.
        internal static void Hold(in SuitGait gait,ref Grip grip,NativeArray<Bone> bones,int row)
        {
            var shoulder=Point(bones[row+Arm+1],Arm+1);
            var upper=Elbow-Shoulder;
            var lower=Wrist-Elbow;
            var arm=bones[row+Arm+1].Turn;
            var fore=mul(inverse(arm),bones[row+Forearm+1].Turn);
            if(grip.Hang>0)
                arm=slerp(Unity.Mathematics.quaternion.identity,arm,grip.Hang);
            else
            {
                float t=grip.Tuck, drop=.47f*gait.Stance;
                var turn=Euler(gait.Look,0,0);
                var at=float3(.042f,1.59f-drop,.095f)+rotate(turn,grip.Scoped?float3(0,-.115f,.19f):float3(.16f,-.32f,.38f));
                at=lerp(at,float3(.50f,1.20f-drop,.06f),t)+float3(.20f*t*(1-t),0,0);
                turn=Euler(lerp(gait.Look,55,t),90*t,0);
                var target=at+rotate(turn,(float3)ToolGrip.Cuff)-shoulder;
                float a=length(upper), b=length(lower);
                if(!grip.Scoped && t==0) target.z=max(target.z,b);
                var axis=normalizesafe(target,float3(0,0,1));
                float reach=clamp(length(target),abs(a-b)+.001f,a+b-.001f);
                var pole=float3(.7f,-1,-.2f);
                var bend=normalizesafe(pole-axis*dot(pole,axis));
                float along=(a*a-b*b+reach*reach)/(2*reach);
                var joint=axis*along+bend*sqrt(max(0,a*a-along*along));
                var raised=Between(upper,joint);
                var bent=Between(lower,axis*reach-joint);
                float lift=smoothstep(0,1,grip.Lift);
                arm=slerp(arm,raised,lift);
                fore=slerp(fore,mul(inverse(raised),bent),lift);
                grip.Rotation=slerp(Euler(65,90,0),turn,lift);
            }
            fore=mul(arm,fore);
            var elbow=shoulder+rotate(arm,upper);
            var wrist=elbow+rotate(fore,lower);
            bones[row+Arm+1]=Set(arm,shoulder,Shoulder);
            bones[row+Forearm+1]=Set(fore,elbow,Elbow);
            // The mount supplies the closed glove.
            bones[row+Glove+1]=new(){Turn=fore,Shift=float4(wrist,-1)};
        }

        // Slope is metres of rise per metre along x and z under the feet.
        static void Place(int side,float phase,in SuitGait g,float weight,float2 slope,float3 rest,out float3 foot,out quaternion boot)
        {
            float3 travel=g.Direction;
            float lateral=abs(travel.x);
            weight=Legs.Settle(weight,phase);
            float width=.156f+.083f*lateral*weight;
            float stand=Legs.Contact(travel,g.Length), reach=g.Length*Legs.Stroke(phase,stand);
            var turn=g.Boot(side);
            var toe=Unity.Mathematics.quaternion.RotateY(radians(turn.Yaw+(12*travel.x+side*(3+9*lateral))*weight));
            foot=turn.Around(rest+float3(side*width+travel.x*reach*weight,0,.012f+travel.z*reach*weight+g.Airborne*side*.072f));
            var normal=float3(0,1,0);
            if(g.Airborne<.5f)
            {
                foot.y+=clamp(dot(slope,foot.xz)-foot.y,-.12f,.13f);
                normal=normalize(float3(-slope.x,1,-slope.y));
            }
            float swing=saturate(unlerp(min(.96f,stand),2,phase));
            float lift=Legs.Lift(sin(PI*swing),stand)*weight;
            float roll=15*travel.z*sin(2*PI*swing)*lift;
            boot=mul(mul(Between(float3(0,1,0),normal),toe),Euler(roll,0,0));
            float height=.116f+.035f*saturate(unlerp(.72f,1.12f,g.Length))-.029f*lateral;
            foot+=.171f*rotate(boot,float3(0,1,0))+float3(0,turn.Lift+height*lift+Legs.Home(weight,reach)+g.Airborne*(.086f+side*.025f),0);
        }

        static float Drop(float3 foot,float3 hips,int side,float reach)
        {
            var d=foot-hips-float3(.114f*side,.875f,0);
            return max(0,-d.y-sqrt(max(0,reach*reach-d.x*d.x-d.z*d.z)));
        }

        static void Trunk(quaternion torso,float3 spine,float glance,NativeArray<Bone> bones,int to)
        {
            bones[to+Chest]=Set(torso,spine,Pivot(Chest));
            // The bubble turns a little about the soft neck.
            var origin=spine+rotate(torso,float3(0,-.875f,0));
            var neck=origin+rotate(torso,float3(0,1.40f,0));
            var nod=Unity.Mathematics.quaternion.AxisAngle(rotate(torso,float3(1,0,0)),radians(glance*SuitRig.NeckGive));
            var dome=mul(nod,torso);
            var baseOfDome=neck+rotate(nod,origin-neck);
            bones[to+Helmet]=Set(dome,baseOfDome,0);
            var face=mul(torso,Euler(glance,0,0));
            bones[to+Face]=Set(face,baseOfDome+rotate(dome,FacePivot),FacePivot);
        }

        static void Stand(int hand,int side,float3 hips,float3 foot,quaternion boot,float least,float splay,NativeArray<Bone> bones,int to)
        {
            var flip=float3(side,1,1);
            float3 upper=(Knee-Hip)*flip, lower=(Ankle-Knee)*flip, hip=hips+Hip*flip;
            var target=foot-hip;
            float a=lengthsq(upper), b=lengthsq(lower);
            float span=clamp(length(target),least,sqrt(a)+sqrt(b));
            var axis=normalize(target);
            float along=(a-b+span*span)/(2*span);
            var ahead=rotate(boot,float3(side*splay,0,1));
            var bend=normalizesafe(ahead-axis*dot(ahead,axis));
            var joint=axis*along+bend*sqrt(max(0,a-along*along));
            var thigh=Between(upper,joint);
            var shin=Between(lower,axis*span-joint);
            var knee=hip+rotate(thigh,upper);
            bones[to+Leg+hand]=Set(thigh,hip,Pivot(Leg+hand));
            bones[to+Shin+hand]=Set(shin,knee,Pivot(Shin+hand));
            bones[to+Boot+hand]=Set(boot,knee+rotate(shin,lower),Pivot(Boot+hand));
        }

        // All targets in the frame of the feet. Sample the mutable ship ladder
        // and the glove asset here, before the job starts.
        internal struct HoldPoint
        {
            internal float3 At, Along, Offset;
            internal float Slant, Shut;
            internal bool Bar;
        }
        internal struct Ladder
        {
            internal float3 Left, Right;
            internal HoldPoint A, B;
            internal float Lean, Splay, Cuff;
        }

        internal static Ladder Targets(Rungway way,UnityEngine.Vector3 feet)
        {
            float u=way.Find(feet.y);
            var back=UnityEngine.Quaternion.Inverse(way.Facing);
            var (left,right,_)=way.Boots(u);
            var (a,b)=way.Hands(u);
            return new Ladder {
                Left=back*(left-feet),Right=back*(right-feet),Lean=way.Lean(u),Splay=way.Splay,
                A=Target(a),B=Target(b),Cuff=Heliopause.Glove.Wrist.z };

            HoldPoint Target(Rungway.Hand hand)
            {
                var grip=Heliopause.Glove.Grip(hand.Bar?Heliopause.Glove.Shape.Handle:Heliopause.Glove.Shape.Rope);
                if(hand.Bar) grip.position+=new UnityEngine.Vector3(-.001f,0,.003f);
                return new HoldPoint { At=back*(hand.At-feet),Along=back*hand.Along,Shut=hand.Shut,Bar=hand.Bar,
                    Offset=grip.position-Heliopause.Glove.Wrist,Slant=asin((grip.rotation*UnityEngine.Vector3.up).z) };
            }
        }

        // LineHands.Solve. Turn the palm around the bar towards the forearm
        // after each two-link solve. Keep the last solve for Bend.
        static float Reach(HoldPoint h,int side,float3 spine,quaternion trunk,float breath,float cuff,out float3 shoulder,
            out float3 elbow,out float3 wrist,out quaternion palm)
        {
            var flip=float3(side,1,1);
            shoulder=spine+rotate(trunk,(Shoulder-Pivot(Chest))*flip+float3(0,.0045f,-.001f)*breath);
            float upper=length(Elbow-Shoulder), lower=length(Wrist-Elbow)+cuff;
            var pole=rotate(trunk,float3(side*.86f,-.42f,-.28f));
            var across=normalizesafe(Plane(h.At-shoulder-rotate(trunk,float3(side*.16f,-.2f,0)),h.Along));
            sincos(h.Slant,out float s,out float c);
            float missing=0;
            elbow=wrist=default;
            palm=Unity.Mathematics.quaternion.identity;
            for(int i=0;i<5;i++)
            {
                var z=h.Along*s+across*c;
                palm=Unity.Mathematics.quaternion.LookRotationSafe(z,(h.Along-z*s)/c);
                var to=h.At-rotate(palm,h.Offset*flip)-shoulder;
                missing=max(0,length(to)-(upper+lower-.002f));
                float far=clamp(length(to),.12f,upper+lower-.002f);
                var axis=normalizesafe(to);
                wrist=shoulder+axis*far;
                float a=(upper*upper-lower*lower+far*far)/(2*far);
                elbow=shoulder+axis*a+normalizesafe(Plane(pole,axis))*sqrt(max(0,upper*upper-a*a));
                var next=Plane(wrist-elbow,h.Along);
                if(i<4 && lengthsq(next)>1e-5f)
                {
                    next=normalize(next);
                    float angle=acos(clamp(dot(across,next),-1,1));
                    across=normalizesafe(across*cos(.7f*angle)+normalizesafe(Plane(next,across))*sin(.7f*angle));
                }
            }
            return h.Bar?missing:0;
        }

        static float3 Plane(float3 v,float3 n) => v-n*dot(v,n);

        internal static void Climb(Ladder ladder,float glance,float3 rest,float breath,NativeArray<Bone> bones,int to)
        {
            var left=ladder.Left+float3(0,.171f,0);
            var right=ladder.Right+float3(0,.171f,0);
            var hips=rest+float3(0,0,-.03f);
            float span=length(Knee-Hip)+length(Ankle-Knee)-.002f;
            hips.y-=min(.34f,max(Drop(left,hips,-1,span),Drop(right,hips,1,span)));
            var spine=hips+Pivot(Chest);
            float bow=5+22*ladder.Lean-.4f*breath;
            var trunk=Euler(bow,0,0);
            for(int i=0;i<6 && bow<30;i++)
            {
                float missing=max(Short(ladder.A,-1),Short(ladder.B,1));
                if(missing<.0003f) break;
                bow=min(30,bow+degrees(missing)/.5f);
                trunk=Euler(bow,0,0);
            }
            Trunk(trunk,spine,glance,bones,to);
            Bend(0,-1,left,ladder.A);
            Bend(1,1,right,ladder.B);

            float Short(HoldPoint h,int side) => h.Bar?Reach(h,side,spine,trunk,breath,ladder.Cuff,out _,out _,out _,out _):0;

            void Bend(int hand,int side,float3 foot,HoldPoint h)
            {
                Stand(hand,side,hips,foot,Unity.Mathematics.quaternion.identity,.2f,ladder.Splay,bones,to);
                Reach(h,side,spine,trunk,breath,ladder.Cuff,out var shoulder,out var joint,out var end,out var palm);
                var flip=float3(side,1,1);
                var upper=(Elbow-Shoulder)*flip;
                var lower=(Wrist-Elbow)*flip;
                var arm=mul(Between(rotate(trunk,upper),joint-shoulder),trunk);
                var fore=mul(Between(rotate(trunk,lower),end-joint),trunk);
                var elbow=shoulder+rotate(arm,upper);
                bones[to+Arm+hand]=Set(arm,shoulder,Pivot(Arm+hand));
                bones[to+Forearm+hand]=Set(fore,elbow,Pivot(Forearm+hand));
                // Hide the resting glove. Its row carries the working hand.
                bones[to+Glove+hand]=new(){Turn=palm,Shift=float4(elbow+rotate(fore,lower),-1)};
            }
        }

        // Rest is the height of the suit's origin over the soles.
        internal static void Solve(in SuitGait g,float2 slope,float3 rest,float breath,NativeArray<Bone> bones,int to,bool suited=true)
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
            g.Glance(out float lean,out float glance);
            var torso=Euler(27*crouch+lean+3*forward-.4f*breath,7*across-5*wave*forward,-3*across+58*sway);
            var spine=hips+float3(0,.875f,0);
            Trunk(torso,spine,glance,bones,to);
            Limb(0,-1,wave,left,leftBoot);
            Limb(1,1,-wave,right,rightBoot);

            void Limb(int hand,int side,float swingWave,float3 foot,quaternion boot)
            {
                var flip=float3(side,1,1);
                var shoulder=spine+rotate(torso,(Shoulder-float3(0,.875f,0))*flip+float3(0,.0045f,-.001f)*breath);
                float swing=swingWave*(18*forward+4*abs(across))-6*aloft+9*crouch;
                float hang=suited?(1-crouch)*(1-aloft):0;
                var arm=Euler(16*hang+swing-.6f*breath,5*across,side*(3*hang+3*weight+7*aloft+.9f*breath)-4*across*swingWave);
                var elbow=shoulder+rotate(arm,(Elbow-Shoulder)*flip);
                var forearm=mul(arm,Euler(19*hang-11*weight-19*aloft-30*crouch,0,0));
                var wrist=elbow+rotate(forearm,(Wrist-Elbow)*flip);
                bones[to+Arm+hand]=Set(arm,shoulder,Pivot(Arm+hand));
                bones[to+Forearm+hand]=Set(forearm,elbow,Pivot(Forearm+hand));
                bones[to+Glove+hand]=Set(forearm,wrist,Pivot(Glove+hand));

                Stand(hand,side,hips,foot,boot,.55f-.37f*crouch,0,bones,to);
            }
        }
    }
}
