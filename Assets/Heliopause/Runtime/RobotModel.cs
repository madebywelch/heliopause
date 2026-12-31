using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Part=Heliopause.RobotKit.Part;

namespace Heliopause
{
    // A building robot as one sees and hears it. Whoever runs it hands over a
    // RobotState every frame. Belts, lean, joints, hoses, dust, sparks and
    // sounds all follow from that, so every player gets the same picture.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class RobotModel : IDisposable
    {
        internal const float Plate=1.5f, Thick=.08f;
        // Metres from the middle of the robot to the middle of the plate, straight ahead, when it takes or lays one.
        internal const float Ahead=1.64f;
        // The torch reaches points between these distances from the middle of the robot, up to Side degrees off its nose.
        internal const float Near=1.10f, Far=1.60f, Side=50;
        // Share of the job at which the magnet takes hold or lets go.
        internal const float Lifted=.30f, Stowed=.96f, Raised=.03f, Laid=.80f;
        // The bead grows between these shares of Weld.
        internal const float Strike=.18f, Quench=.86f;
        // Good lengths of the jobs in seconds.
        internal const float TakeTime=6.5f, LayTime=7.5f, WeldTime=4.5f, RiseTime=6, ShakeTime=2.2f;
        internal static readonly Vector3 Size=new(.95f,.62f,1.52f); // Solid box, standing on the ground, middle at z .02
        internal const float Mass=95;
        const float Blend=.9f, Reach=1.05f;

        internal Transform Root { get; private set; }
        BoxCollider hull;
        BoxCollider boom,stick,tool;
        internal bool Arm(Collider hit) => hit && (hit==boom || hit==stick || hit==tool);

        // Use the same sliding joints as the drawing, even on a guest between updates.
        internal Collider MakeSolid()
        {
            hull=body.gameObject.AddComponent<BoxCollider>();
            hull.size=new(Size.x,Size.y-.06f,Size.z);
            hull.center=new(0,Size.y/2+.03f,.02f);
            boom=upper.gameObject.AddComponent<BoxCollider>();
            stick=fore.gameObject.AddComponent<BoxCollider>();
            tool=head.gameObject.AddComponent<BoxCollider>();
            // The torch sits 115 degrees from the magnet, above the wrist.
            tool.center=new(0,.01f,.025f);
            tool.size=new(.28f,.30f,.21f);
            return hull;
        }

        static void Link(BoxCollider box,float length)
        {
            box.center=new(0,0,length*.5f);
            box.size=new(.17f,.10f,length+.08f);
        }

        // The two bars a hand may grip, in world space.
        internal Vector3 Grip(int side) => body.TransformPoint(new(side*.336f,.563f,.332f));
        internal static Mesh PlateMesh(int level) { RobotKit.Load(); return RobotKit.Shape(Part.Plate,level); }
        internal static Material[] PlateCoats(int level) { RobotKit.Load(); return RobotKit.Coats(Part.Plate,level); }

        readonly Transform parent,body,blade,turret,upper,fore,wrist,head,pads,plate;
        readonly Transform elbow,extension;
        readonly Transform[] push=new Transform[2],pushRod=new Transform[2];
        readonly RobotTrack[] belts=new RobotTrack[2];
        readonly RobotHose[] hoses=new RobotHose[4]; // The last is the sleeve again, seen from farther away.
        readonly VehicleDetail detail;
        readonly MeshFilter sleeve;
        readonly Material ring,lens;
        readonly Light lamp;
        readonly RobotFire fire;
        internal (Transform at,Bounds box) Spoil => fire.Spoil;
        readonly RobotSound sound;
        readonly Expedition game;
        readonly int number;
        static int made;

        RobotState was;
        RobotPose pose,from;
        RobotPose.Joints joints;
        float blending=1,clock,down=1,glowing;
        Color light;
        bool fresh=true,held,shown=true;
        // Lean of the hull over its belts, and what the arm and the drive do to it.
        Vector3 plane,groundPlane; // Height, pitch and roll of the ground under it.
        Vector2 lean,rocking;
        float pace,puffing,poseTime;
        readonly RaycastHit[] hits=new RaycastHit[6];
        readonly float[,] ground=new float[2,4];
        Vector3 felt=Vector3.positiveInfinity;
        float feltAt;
        static readonly float[] Feet={.33f,.115f,-.10f,-.315f};

        internal static RobotModel Build(Transform parent,Expedition game=null) => new(parent,game);

        // Metal needs the skinning kernel and the lamp and hull draws. Each
        // level of running gear has its own renderer, so show them together.
        internal void Rehearse()
        {
            detail.enabled=false;
            foreach(var gear in Root.GetComponentsInChildren<SkinnedMeshRenderer>()) gear.enabled=true;
            Show(new RobotState { Position=new(0,-.6f,3),Heading=90 },1f/60);
        }

        RobotModel(Transform parent,Expedition game)
        {
            RobotKit.Load();
            (this.parent,this.game,number)=(parent,game,made++);
            ring=RobotKit.Lens("Robot ring",new Color(.86f,.82f,.74f));
            lens=RobotKit.Lens("Robot lamp",new Color(.80f,.80f,.76f));
            Root=Node(parent,"Robot",default);
            detail=Root.gameObject.AddComponent<VehicleDetail>();
            detail.Slack=Array.ConvertAll(RobotKit.Slack,s=>1000*s);
            body=Node(Root,"Hull",default);
            Hang(body,Part.Hull);
            var at=RobotKit.At;
            blade=Node(body,"Blade",at.Hinge);
            var share=Node(blade,"Share",-at.Hinge);
            Hang(share,Part.Blade);
            turret=Node(body,"Turret",at.Turret);
            Hang(turret,Part.Turret);
            upper=Node(turret,"Upper arm",new(0,RobotKit.Shoulder,0));
            Hang(upper,Part.Upper);
            elbow=Node(upper,"Elbow slide",default);
            Hang(elbow,Part.Elbow);
            fore=Node(elbow,"Forearm",default);
            Hang(fore,Part.Fore);
            extension=Node(fore,"Wrist slide",default);
            Hang(extension,Part.Extension);
            wrist=Node(extension,"Wrist",default);
            Hang(wrist,Part.Wrist);
            head=Node(wrist,"Head",default);
            Hang(head,Part.Head);
            pads=Node(head,"Magnets",default);
            Hang(pads,Part.Pads);
            plate=Node(body,"Plate",at.Rack+new Vector3(0,Thick,0));
            Hang(plate,Part.Plate);
            plate.gameObject.SetActive(false);

            var gear=Node(body,"Running gear",default).gameObject.AddComponent<SkinnedMeshRenderer>();
            var bones=new Transform[RobotKit.Bones.Length];
            for(int i=0;i<bones.Length;i++) bones[i]=Node(body,RobotKit.Bones[i].part.ToString(),default);
            int next=0;
            Transform Bone() => bones[next++];
            for(int s=0;s<2;s++)
            {
                belts[s]=new RobotTrack(2*s-1,Bone);
                (push[s],pushRod[s])=(Bone(),Bone());
            }
            (gear.bones,gear.rootBone,gear.quality)=(bones,body,SkinQuality.Bone1);
            gear.localBounds=new Bounds(new(0,.5f,0),new(2.2f,2f,2.6f));
            var (shapes,coats)=Looks(null);
            detail.Add(gear,shapes,coats);

            // A ribbed sleeve with the cables of the head, a thin one beside it and the wire.
            hoses[0]=new RobotHose(body,"Sleeve",RobotKit.Coat(0),220,6,.0125f,true);
            hoses[1]=new RobotHose(body,"Gas hose",RobotKit.Coat(0),34,5,.0075f,false);
            hoses[2]=new RobotHose(body,"Welding wire",RobotKit.Wire,34,5,.0052f,false);
            hoses[3]=new RobotHose(body,"Sleeve afar",RobotKit.Coat(0),30,4,.013f,false);
            hoses[3].Skin.enabled=false;
            Mesh fine=hoses[0].Shape, plain=hoses[3].Shape;
            sleeve=hoses[0].Skin.GetComponent<MeshFilter>();
            detail.Add(hoses[0].Skin,new[]{fine,plain,plain,plain});
            for(int i=1;i<3;i++) detail.Add(hoses[i].Skin,new[]{hoses[i].Shape,hoses[i].Shape,null,null});

            lamp=Node(body,"Headlamp",new(.185f,.398f,.65f)).gameObject.AddComponent<Light>();
            lamp.type=LightType.Spot;
            lamp.transform.localRotation=Quaternion.Euler(14,0,0);
            (lamp.innerSpotAngle,lamp.spotAngle,lamp.intensity,lamp.range)=(34,84,9,13);
            lamp.color=new Color(1,.93f,.82f);
            lamp.enabled=false;
            fire=new RobotFire(parent,game);
            if(game) sound=new RobotSound(game,body,head);
        }

        static Transform Node(Transform parent,string name,Vector3 position)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition=position;
            return t;
        }

        void Hang(Transform on,Part part)
        {
            on.gameObject.AddComponent<MeshFilter>();
            var (shapes,coats)=Looks(part);
            detail.Add(on.gameObject.AddComponent<MeshRenderer>(),shapes,coats);
        }

        (Mesh[],Material[][]) Looks(Part? part)
        {
            var shapes=new Mesh[RobotKit.Slack.Length];
            var coats=new Material[shapes.Length][];
            for(int i=0;i<shapes.Length;i++) (shapes[i],coats[i])=(RobotKit.Shape(part,i),RobotKit.Coats(part,i,ring,lens));
            return (shapes,coats);
        }

        // Once a frame.
        internal void Show(in RobotState s,float dt)
        {
            if(!Root) return;
            clock+=dt;
            fresh|=(s.Position-was.Position).sqrMagnitude>1.5f*1.5f;
            var eyes=game?game.eyes:Camera.main;
            float away=eyes?(Root.position-eyes.transform.position).magnitude:0;
            bool close=away<22;

            var heading=Quaternion.Euler(0,s.Heading,0);
            float moved=0, turned=0;
            if(!fresh)
            {
                var ahead=heading*Vector3.forward;
                moved=Vector3.Dot(s.Position-was.Position,ahead);
                turned=DeltaAngle(was.Heading,s.Heading)*Deg2Rad;
            }
            // Only a stationary, distant placement can hold a pose for up to 1/30 s.
            // Keep the solid links with the drawing and check release and sound every frame.
            poseTime+=dt;
            if(fresh || close || poseTime>=1f/30 || s.Job!=RobotJob.Lay || was.Job!=s.Job ||
                s.Fallen!=0 || was.Fallen!=0 || !s.Position.Equals(was.Position) || s.Heading!=was.Heading ||
                s.Share<was.Share || Passed(s,Raised) || Passed(s,Laid) || s.Share>=1)
            {
                Stand(s,heading,moved,away,poseTime);
                for(int i=0;i<2;i++) belts[i].Pose(s.Fallen==0?moved-(2*i-1)*RobotKit.Side*turned:0,poseTime,away<60);
                Move(s,poseTime);
                poseTime=0;
            }
            Carry(s,close);
            if(fresh || close || (Time.frameCount+number)%4==0 && away<60)
            {
                bool fine=fresh || away<12 || sleeve.sharedMesh==hoses[0].Shape;
                if(hoseDirty || fine && !fineReady)
                {
                    Hoses(fine);
                    fineReady=fine;
                    hoseDirty=false;
                }
            }
            Lights(s,dt);
            Work(s,moved,turned,away,dt);
            was=s;
            fresh=false;
        }

        // ---------------------------------------------------------------- hull

        void Stand(in RobotState s,Quaternion heading,float moved,float away,float dt)
        {
            float roll=s.Fallen*(s.Job==RobotJob.Rise?1-RobotPose.Ease(.26f,.82f,s.Share):1);
            var at=s.Position;
            if(Abs(roll)>.01f)
            {
                // It rolls about the edge that it lies on, never through the ground.
                var turn=Quaternion.Euler(0,0,-roll);
                at+=heading*Rolled(roll,turn);
                Root.SetLocalPositionAndRotation(at,heading*turn);
                body.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                (plane,felt)=(Vector3.zero,Vector3.positiveInfinity);
                return;
            }
            if(fresh || was.Fallen!=0 || !at.Equals(was.Position) || s.Heading!=was.Heading)
                Root.SetLocalPositionAndRotation(at,heading);
            Feel(s,away,dt);
            plane=fresh?groundPlane:plane+(groundPlane-plane)*(1-Exp(-9*dt));
            // The hull nods when it starts and stops, and gives way under the arm.
            float speed=dt>0?moved/dt:0, surge=dt>0?Clamp((speed-pace)/dt,-4,4):0;
            pace=fresh?0:Lerp(pace,speed,1-Exp(-10*dt));
            float load=held?1:.18f, side=pose.Yaw*Deg2Rad;
            var push=new Vector2(1.5f*load*Cos(side)*pose.Out-.9f*surge*.45f,1.5f*load*Sin(side)*pose.Out);
            if(s.Job==RobotJob.Shake)
            {
                float u=s.Share, force=RobotPose.Ease(0,.15f,u)*(1-RobotPose.Ease(.60f,.95f,u));
                push+=new Vector2(.5f*Sin(clock*47),2.6f*Sin(clock*2*PI*5.2f))*force*2.2f;
            }
            for(int n=0,steps=Clamp(CeilToInt(dt/.012f),1,6);n<steps;n++)
            {
                float h=dt/steps;
                rocking+=((push-lean)*260-rocking*13)*h;
                lean+=rocking*h;
            }
            if(fresh) (lean,rocking)=(push,default);
            if(s.Fallen!=0) (plane,lean)=(Vector3.zero,default);
            body.SetLocalPositionAndRotation(new(0,plane.x,0),Quaternion.Euler(-plane.y*Rad2Deg+lean.x,0,plane.z*Rad2Deg-lean.y));
            // Wheels keep to the ground while the hull leans.
            for(int i=0;i<2;i++)
                for(int k=0;k<4;k++)
                {
                    float flat=plane.x+plane.y*Feet[k]+plane.z*(2*i-1)*RobotKit.Side;
                    float hull=lean.x*Deg2Rad*Feet[k]+lean.y*Deg2Rad*(2*i-1)*RobotKit.Side;
                    belts[i].Rise[k]=Clamp(ground[i,k]-flat+hull,-.022f,.030f);
                }
        }

        static readonly Vector2[] Rim={new(.475f,0),new(.475f,.365f),new(.275f,.60f),new(-.275f,.60f),new(-.475f,.365f),new(-.475f,0)};
        internal static Vector3 Brace(float fallen) => new(Sign(fallen)*1.18f,0,.62f);
        static Vector3 Rolled(float roll,Quaternion turn)
        {
            float side=Sign(roll), along=Rim[0].x, best=float.PositiveInfinity;
            var at=Vector3.zero;
            for(int i=0;i<Rim.Length;i++)
            {
                if(i>0) along+=Vector2.Distance(Rim[i-1],Rim[i]);
                var corner=turn*new Vector3(side*Rim[i].x,Rim[i].y,0);
                if(corner.y>=best-1e-4f) continue;
                best=corner.y;
                at=new(side*along-corner.x,-corner.y,0);
            }
            return at;
        }

        // The ground under both belts, looked at again when it has moved on.
        void Feel(in RobotState s,float away,float dt)
        {
            feltAt-=dt;
            if(!fresh && away>70 || (felt-s.Position).sqrMagnitude<.004f*.004f && Abs(DeltaAngle(was.Heading,s.Heading))<.05f && feltAt>0) return;
            (felt,feltAt)=(s.Position,.35f);
            var up=parent.up;
            for(int i=0;i<2;i++)
                for(int k=0;k<4;k++)
                {
                    // The outermost feel for an edge before the wheels are on it.
                    var foot=Root.TransformPoint(new((2*i-1)*RobotKit.Side,0,Feet[k]*1.25f));
                    int n=Physics.RaycastNonAlloc(foot+up*.55f,-up,hits,.85f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                    float best=float.PositiveInfinity;
                    for(int h=0;h<n;h++)
                    {
                        if(hits[h].distance>=best || hits[h].collider==hull || Arm(hits[h].collider)) continue;
                        best=hits[h].distance;
                        if(i==0 && k==3) fire.Feel(hits[h],.35f);
                    }
                    ground[i,k]=best<.86f?Clamp(.55f-best,-.25f,.25f):0;
                }
            groundPlane=Fit();
        }

        // Height, rise ahead and rise to starboard of the plane through them.
        Vector3 Fit()
        {
            float mean=0, ahead=0, side=0, long_=0;
            for(int i=0;i<2;i++)
                for(int k=0;k<4;k++)
                {
                    mean+=ground[i,k]/8;
                    ahead+=ground[i,k]*Feet[k];
                    side+=ground[i,k]*(2*i-1);
                    long_+=Feet[k]*Feet[k];
                }
            return new(mean,Clamp(ahead/long_,-.5f,.5f),Clamp(side/(8*RobotKit.Side),-.5f,.5f));
        }

        // ---------------------------------------------------------------- arm

        // A place in the frame of the parent as the arm sees it, with the tool straight down on it.
        RobotPose Goal(Vector3 target,float tilt=-90)
        {
            var p=body.InverseTransformPoint(parent.TransformPoint(target))-RobotKit.At.Turret;
            var d=body.InverseTransformDirection(-parent.up);
            float yaw=Atan2(p.x,p.z), along=d.x*Sin(yaw)+d.z*Cos(yaw);
            return new(yaw*Rad2Deg,Sqrt(p.x*p.x+p.z*p.z),p.y,Atan2(d.y,along)*Rad2Deg+(tilt+90));
        }

        float Square(in RobotState s,float yaw)
        {
            float off=Repeat(s.Turn-s.Heading-yaw+45,90)-45;
            return off;
        }

        static float Dice(int n) => Repeat(Sin(n*12.9898f)*43758.5453f,1)*2-1;

        // It looks from one thing to the next and keeps still in between.
        Vector2 Glance(float every)
        {
            float t=clock/every+number*.37f;
            int k=FloorToInt(t);
            float go=RobotPose.Ease(0,.16f,t-k);
            return Vector2.Lerp(new(Dice(k-1+97*number),Dice(3*k-2)),new(Dice(k+97*number),Dice(3*k+1)),go);
        }

        RobotPose Wanted(in RobotState s)
        {
            float u=s.Share;
            switch(s.Job)
            {
                case RobotJob.Take:
                case RobotJob.Lay:
                {
                    var goal=Goal(s.Target);
                    goal.Swivel=Square(s,goal.Yaw);
                    return s.Job==RobotJob.Take?RobotPose.Take(goal,u):RobotPose.Lay(goal,u);
                }
                case RobotJob.Weld:
                {
                    float front=InverseLerp(Strike,Quench,u);
                    var goal=Goal(Vector3.Lerp(s.Target,s.End,front),-78);
                    goal.Tool=1;
                    goal.Up+=.007f+.12f*(1-RobotPose.Ease(.07f,Strike-.01f,u))+.14f*RobotPose.Ease(Quench+.015f,.96f,u);
                    return goal;
                }
                case RobotJob.Rise:
                {
                    float out_=RobotPose.Ease(0,.22f,u)*(1-RobotPose.Ease(.80f,.94f,u));
                    var hand=s.Position+Quaternion.Euler(0,s.Heading,0)*Brace(s.Fallen);
                    return RobotPose.Lerp(RobotPose.Folded,Goal(hand),out_);
                }
                case RobotJob.Watch when !s.Laden:
                {
                    var p=body.InverseTransformPoint(parent.TransformPoint(s.Target))-RobotKit.At.Turret;
                    var look=Glance(2.9f);
                    float far=Sqrt(p.x*p.x+p.z*p.z);
                    // Keep the slides in so the forearm clears the fork when looking close.
                    return new(Clamp(Atan2(p.x,p.z)*Rad2Deg,-120,120)+7*look.x,.60f,.44f+.03f*look.y,Clamp(Atan2(p.y-.55f,Max(.3f,far-.5f))*Rad2Deg,-65,20)+7*look.y,0,9*look.x,fold:1);
                }
                case RobotJob.Shake when !s.Laden:
                {
                    var p=RobotPose.Folded;
                    float force=RobotPose.Ease(0,.15f,u)*(1-RobotPose.Ease(.60f,.95f,u));
                    p.Up+=.09f*force;
                    p.Yaw+=5*force*Sin(clock*2*PI*5.2f+1.2f);
                    return p;
                }
            }
            return RobotPose.Folded;
        }

        void Move(in RobotState s,float dt)
        {
            if(!fresh && s.Job==RobotJob.Rest && was.Job==RobotJob.Rest && blending==1 && down==1 && !s.Blade)
            {
                swing=0;
                return;
            }
            if(!fresh && s.Job!=was.Job)
            {
                from=pose;
                blending=0;
            }
            float duration=s.Job==RobotJob.Rest?RobotPlan.Ease:Blend;
            blending=fresh?1:Min(1,blending+dt/duration);
            var want=Wanted(s);
            // However fast the job goes, the arm is there when the work begins.
            float begun=s.Job switch { RobotJob.Take=>s.Share/.22f, RobotJob.Lay=>s.Share/.06f, RobotJob.Weld=>s.Share/(Strike-.02f), RobotJob.Rise=>s.Share/.2f, _=>0 };
            float w=RobotPose.Ease(0,1,Max(blending,begun));
            if(w<1)
            {
                var p=RobotPose.Lerp(from,want,w);
                // Lift clear of the rack before slewing or rolling the head.
                p.Up+=Max(Abs(want.Tool-from.Tool)*.34f,Abs(want.Fold-from.Fold)*1.12f)*w*(1-w);
                want=p;
            }
            pose=want;
            var next=pose.Solve();
            float quick=dt>0 && !fresh?Max(Abs(DeltaAngle(joints.Yaw,next.Yaw)),Max(Abs(next.Upper-joints.Upper),Max(Abs(next.Fore-joints.Fore),.5f*Max(Abs(next.Head-joints.Head),Abs(next.Roll-joints.Roll)))))/dt:0;
            swing=quick;
            bool slide=fresh || joints.UpperLength!=next.UpperLength || joints.ForeLength!=next.ForeLength;
            if(slide)
            {
                elbow.localPosition=Vector3.forward*next.UpperLength;
                extension.localPosition=Vector3.forward*next.ForeLength;
                if(boom)
                {
                    Link(boom,next.UpperLength);
                    Link(stick,next.ForeLength);
                }
            }
            // The clips are in hull space. Driving and suspension alone never bend a hose.
            hoseDirty|=slide || next.Yaw!=joints.Yaw || next.Upper!=joints.Upper || next.Fore!=joints.Fore;
            turret.localRotation=Quaternion.Euler(0,next.Yaw,0);
            upper.localRotation=Quaternion.Euler(-next.Upper,0,0);
            fore.localRotation=Quaternion.Euler(next.Upper-next.Fore,0,0);
            if(fresh || next.Roll!=joints.Roll) wrist.localRotation=Quaternion.Euler(0,0,next.Roll);
            head.localRotation=Quaternion.Euler(-next.Head,0,0);
            if(fresh || next.Swivel!=joints.Swivel) pads.localRotation=Quaternion.Euler(0,0,next.Swivel);
            joints=next;

            // The blade is the foot for heavy work ahead, and parks a hand above the ground otherwise.
            bool brace=s.Blade || s.Job==RobotJob.Take && s.Share<.62f || s.Job==RobotJob.Lay && s.Share is >.10f and <.90f || s.Job==RobotJob.Weld;
            float before=down;
            down=fresh?(brace?0:1):MoveTowards(down,brace?0:1,dt/.7f);
            // Both ends of each ram ride on the hull while the blade stays put.
            if(!fresh && before==down) return;
            if(before>0 && down==0 && sound!=null) sound.Thud();
            var tilt=Quaternion.Euler(-15*SmoothStep(0,1,down),0,0);
            blade.localRotation=tilt;

            // Both rams are hull children. Pitching the blade leaves their lateral spacing unchanged.
            var at=RobotKit.At;
            for(int i=0;i<2;i++)
            {
                var side=new Vector3(2*i-1,1,1);
                var a=Vector3.Scale(at.PushBody,side);
                var b=at.Hinge+tilt*(Vector3.Scale(at.PushBlade,side)-at.Hinge);
                var way=b-a;
                var up=Vector3.Cross(way,Vector3.right);
                push[i].SetLocalPositionAndRotation(a,Quaternion.LookRotation(way,up));
                pushRod[i].SetLocalPositionAndRotation(b,Quaternion.LookRotation(-way,up));
            }
        }
        float swing;

        // The plate goes with the magnet, and lies on the rack in between.
        void Carry(in RobotState s,bool close)
        {
            bool take=s.Job==RobotJob.Take, lay=s.Job==RobotJob.Lay;
            bool now=take?s.Share>=Lifted && s.Share<Stowed:lay && s.Share>=Raised && s.Share<Laid;
            bool on=now || (take?s.Share>=Stowed:lay?s.Share<Raised:s.Laden);
            if(plate.gameObject.activeSelf!=on) plate.gameObject.SetActive(on);
            if(now) plate.SetPositionAndRotation(head.TransformPoint(0,0,RobotKit.Face),Quaternion.LookRotation(pads.up,-head.forward));
            else if(on) plate.SetLocalPositionAndRotation(RobotKit.At.Rack+new Vector3(0,Thick,0),Quaternion.Euler(0,180,0));
            held=now;
            if(fresh || was.Job!=s.Job || sound==null) return;
            if(take && Passed(s,Lifted) || lay && Passed(s,Raised) || lay && Passed(s,Laid)) sound.Clack();
            if(take && Passed(s,Stowed-.01f) || lay && Passed(s,.77f)) sound.Land();
        }

        bool Passed(in RobotState s,float share) => was.Share<share && s.Share>=share;

        // ---------------------------------------------------------------- hoses

        // In the drawing's order: starboard, ahead, up.
        static Vector3 P(float x,float y,float z) => new(x,z,y);
        Vector3 On(Transform link,float x,float y,float z) => body.InverseTransformPoint(link.TransformPoint(P(x,y,z)));

        bool hoseDirty,fineReady;
        void Hoses(bool near)
        {
            // Keep the loops outside the axle caps even when the slides are home.
            float l=joints.UpperLength, r=joints.ForeLength-RobotKit.Short+RobotKit.Roll;
            for(int k=0;k<2;k++)
            {
                float d=.024f*k, x=.114f+.023f*k;
                Span<Vector3> way=stackalloc Vector3[]
                {
                    On(turret,.086f,k==0?-.085f:-.050f,.069f), On(turret,.142f,-.082f+d,.115f),
                    On(turret,.158f+.023f*k,.01f,.200f), On(upper,.142f+.023f*k,.083f,.026f-d),
                    On(upper,.068f,.18f,.014f-d), On(upper,.068f,.33f,.014f-d),
                    On(upper,x,l-.085f,.024f-d), On(upper,x,l,.046f-d),
                    On(fore,x,.059f,.033f-d), On(fore,.067f,.145f,.012f-d),
                    On(fore,.067f,.19f,.012f-d), On(fore,.064f,r-.048f,.012f-d),
                    On(fore,.052f,r-.024f,.012f-d)
                };
                // VehicleDetail may swap the sleeve after this, so whatever could be shown has to be right.
                if(k==0)
                {
                    if(near) hoses[0].Run(way);
                    hoses[3].Run(way);
                }
                else hoses[1].Run(way);
            }
            {
                Span<Vector3> way=stackalloc Vector3[]
                {
                    On(turret,-.154f,.052f,.235f), On(turret,-.128f,.090f,.285f),
                    On(upper,-.070f,.165f,.025f), On(upper,-.060f,.32f,.022f),
                    On(upper,-.102f,l-.08f,.026f), On(upper,-.108f,l,.044f),
                    On(fore,-.101f,.065f,.028f), On(fore,-.049f,.125f,.014f)
                };
                hoses[2].Run(way);
            }
        }

        // ---------------------------------------------------------------- light, sparks and sound

        void Lights(in RobotState s,float dt)
        {
            var want=s.Ring switch
            {
                RobotRing.Working=>new Color(1,.19f,.004f)*1.7f, RobotRing.Charging=>new Color(.03f,.80f,.24f)*1.3f, RobotRing.Help=>new Color(1,.025f,.008f)*2.2f,
                RobotRing.Resting=>new Color(1,.74f,.46f)*1.5f, _=>Color.black
            };
            if(s.Ring==RobotRing.Help) want*=.62f+.38f*Sin(clock*2*PI*.55f);
            // Cut power immediately, even if the robot stopped halfway through a job.
            bool dark=s.Ring==RobotRing.Dark;
            var next=fresh || dark?want:Color.Lerp(light,want,1-Exp(-7*dt));
            if(next!=light || fresh || s.Ring!=was.Ring)
            {
                light=next;
                ring.SetColor("_EmissionColor",light);
                float most=Max(light.r,Max(light.g,light.b));
                // The red band remains visible in sunlight or a pilot's lamp.
                ring.SetColor("_BaseColor",dark?new Color(.92f,.055f,.018f):most>.05f?Color.Lerp(new Color(.30f,.29f,.27f),light/most,.55f):new Color(.12f,.12f,.12f));
            }
            float lit=dark?0:fresh?(s.Lamp?1:0):MoveTowards(glowing,s.Lamp?1:0,dt*4);
            if(lit!=glowing || fresh)
            {
                glowing=lit;
                lamp.enabled=lit>0;
                lamp.intensity=9*lit;
                lens.SetColor("_EmissionColor",new Color(4.2f,3.8f,3.2f)*lit);
            }
        }

        static readonly VehicleSpec Tread=new()
        {
            // Two belts of 18.5 cm carry it. This is all that the ruts ask for.
            Name="robot", Base=2, Track=2*.365f, Radius=.125f, HalfBase=0, Dry=Mass-FuelCell.Kilograms*CellLedger.Bays,
            Wheels=new[]{new VehicleSpec.Wheel{X=-.365f,Z=0,Radius=.125f,Half=Bars,Drive=.5f},new VehicleSpec.Wheel{X=.365f,Z=0,Radius=.125f,Half=Bars,Drive=.5f}},
            Body=new(0,.3f,.2f,.1f), Rider=new(0,.3f,.1f,.1f), Cargo=new VehicleSpec.Lump[]{new(-.57f,.62f,.02f,.03f,30)}
        };
        internal const float Bars=.0925f; // Half a belt. TyreTread prints bars instead of lugs at this width.

        void Work(in RobotState s,float moved,float turned,float away,float dt)
        {
            float u=s.Share;
            bool burning=s.Ring!=RobotRing.Dark && s.Job==RobotJob.Weld && u>=Strike && u<Quench && away<120;
            float pace=dt>0 && was.Job==RobotJob.Weld?Max(.05f,(u-was.Share)/dt/(Quench-Strike)):.33f;
            fire.Weld(burning,s.Panel,s.Target,s.End,InverseLerp(Strike,Quench,u),pace,dt);
            if(!game || !(dt>0)) return;
            float speed=(Abs(moved)+Abs(turned)*RobotKit.Side)/dt;
            fire.Push(body,away<42?s.Litres:0);
            if(away<90 && s.Fallen==0)
            {
                var up=parent.up;
                Footprints.Roll(game,900+number%64,new RollingGear(Root.position,Root.rotation,0,0,s.Laden?30:0,default,Tread),dt);
                if(away<45)
                {
                    puffing+=dt*speed*3.2f;
                    if(puffing>1)
                    {
                        puffing=0;
                        int side=UnityEngine.Random.value<.5f?-1:1;
                        fire.Raise(body.TransformPoint(side*RobotKit.Side,.05f,-.55f*Sign(moved+.0001f)),Root.forward*(.12f*Sign(moved)*speed)+up*.16f,.30f,.16f);
                        if(s.Blade) fire.Raise(body.TransformPoint(side*.25f,.05f,BladePush.Reach),Root.forward*.2f+up*.10f,.22f,.22f);
                    }
                    if(s.Job==RobotJob.Shake && u<.7f && UnityEngine.Random.value<dt*22)
                        fire.Raise(body.TransformPoint(UnityEngine.Random.Range(-.45f,.45f),.42f,UnityEngine.Random.Range(-.6f,.5f)),body.right*UnityEngine.Random.Range(-.5f,.5f)+up*.1f,.24f,.24f);
                    // Air under a landing plate has to go somewhere.
                    if(s.Job==RobotJob.Lay && was.Job==RobotJob.Lay && Passed(s,.765f))
                        for(int i=0;i<14;i++)
                        {
                            float a=i*2*PI/14;
                            var rim=new Vector3(Cos(a),0,Sin(a));
                            rim/=Max(Abs(rim.x),Abs(rim.z));
                            var way=parent.TransformDirection(Quaternion.Euler(0,s.Turn,0)*rim);
                            fire.Raise(parent.TransformPoint(s.Target)-up*.05f+way*.74f,way*.75f+up*.10f,.34f,.42f);
                        }
                }
            }
            fire.Drift(dt);
            sound.Tick(speed,swing,s.Laden,burning,dt);
        }

        // Out of sight, silent and free.
        internal void Visible(bool on)
        {
            if(!Root || shown==on) return;
            shown=on;
            Root.gameObject.SetActive(on);
            fresh=true;
            if(on) return;
            sound?.Stop();
            fire.Quiet();
        }

        // Triangles and draws as it is seen now, for the checks.
        internal (int triangles,int batches) Cost() => detail.Cost();

        public void Dispose()
        {
            fire.Dispose();
            foreach(var hose in hoses) hose.Dispose();
            if(Root) VehicleModel.Release(Root.gameObject);
            VehicleModel.Release(ring);
            VehicleModel.Release(lens);
        }
    }
}
