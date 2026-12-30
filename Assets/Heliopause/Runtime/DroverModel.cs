using System.Collections.Generic;
using UnityEngine;
using static Heliopause.DroverKit;

namespace Heliopause
{
    // The Drover as it is drawn. Four corners hang from the sprung frame, each
    // a reflection of one drawing. Arms, dampers, rods and gaiters follow the
    // hub that the springs report. Nothing here is measured by the solver.
    internal sealed class DroverModel : VehicleModel
    {
        const int Case=2, Leads=4;
        readonly Material head,tail,reverse;
        readonly VehicleDetail detail;
        readonly Wheel[] corners=new Wheel[4];
        readonly VehicleTyre[] tyres=new VehicleTyre[4];
        readonly Transform shaft,go,stop;
        readonly GameObject loose,worn;
        readonly Transform[] soles=new Transform[2];
        readonly Transform[] straps=new Transform[Case];
        readonly Transform span; // Both belts of the one case over two receivers.
        bool spanned;
        readonly Transform[,] clamps=new Transform[Case,2];
        readonly float[] latch=new float[Case];
        readonly bool[] held=new bool[Case];
        readonly TrikeLines leads,brakes;
        const float BeamPower=30, WorkPower=5, WashPower=7;
        readonly Light beam,work,wash;
        readonly Vector3 axis,pinion;
        bool markers,backing,braking,posed;
        float bar,pace,drive,brake,wasBar,wasPace;
        internal override Transform Console => Body;
        internal override TrikeRelief Relief => DroverKit.Relief;
        internal override Transform Pedal(int side) => soles[side<0?0:1];

        internal DroverModel(Transform parent):base(VehicleSpec.Drover,new VehicleSprings(VehicleSpec.Drover))
        {
            Load();
            head=Lens("Driving lights",new Color32(191,220,227,255));
            tail=Lens("Rear markers",new Color32(229,59,24,255));
            reverse=Lens("Reversing lights",new Color32(214,220,220,255));
            Root=Node(parent,"Drover",Vector3.zero);
            detail=Root.gameObject.AddComponent<VehicleDetail>();
            detail.Slack=Slack;
            Body=Node(Root,"Chassis",Vector3.zero);
            Hang(Body,"Frame",Part.Frame,Vector3.zero);
            Hang(Body,"Cockpit",Part.Cockpit,Vector3.zero);
            Hang(Body,"Bed",Part.Bed,Vector3.zero);
            loose=Hang(Body,"Belt open",Part.Loose,Vector3.zero).gameObject;
            worn=Hang(Body,"Belt",Part.Worn,Vector3.zero).gameObject;
            worn.SetActive(false);
            axis=(At.Wheel-At.Column).normalized;
            pinion=(At.Column-At.Pinion).normalized;
            var tread=Looks(Part.Tyre);
            for(int i=0;i<corners.Length;i++)
            {
                var w=Spec.Wheels[i];
                corners[i]=new Wheel(this,w.X<0?-1:1,w.Z<0?-1:1,tread);
                tyres[i]=corners[i].Tyre;
            }
            for(int i=0;i<Mounts.Length;i++)
            {
                float z=Spec.Cargo[i].Z;
                Mounts[i]=Node(Body,"Case receiver "+(i+1),new(0,At.Clamp.z+.036f+FreightCase.Size.y*.5f,z));
                straps[i]=Hang(Body,"Straps "+(i+1),Part.Straps,new(0,At.Clamp.z,z));
                straps[i].gameObject.SetActive(false);
                for(int s=0;s<2;s++)
                {
                    clamps[i,s]=Bone(Body,"Clamps "+(i+1),Part.Clamps,new((2*s-1)*At.Clamp.x,At.Clamp.y,z));
                    clamps[i,s].localScale=new(2*s-1,1,1);
                }
            }
            span=Node(Body,"Bed straps",new(0,At.Clamp.z,.5f*(Spec.Cargo[0].Z+Spec.Cargo[1].Z)));
            span.gameObject.AddComponent<MeshFilter>();
            detail.Add(span.gameObject.AddComponent<MeshRenderer>(),Belts,Looks(Part.Straps).coats);
            span.gameObject.SetActive(false);
            Fork=Bone(Body,"Steering wheel",Part.Wheel,At.Wheel);
            shaft=Bone(Body,"Steering shaft",Part.Shaft,At.Pinion);
            // Drive to starboard, brake to port, as in the ships.
            stop=Bone(Body,"Brake pedal",Part.Stop,Mirror(At.Heel,-1,1));
            go=Bone(Body,"Drive pedal",Part.Go,At.Heel);
            for(int i=0;i<2;i++)
            {
                soles[i]=Node(i==0?stop:go,"Sole",new(0,At.Ankle.y-At.Heel.y,At.Ankle.z-At.Heel.z));
                soles[i].localRotation=Quaternion.Euler(-Pitch,0,0);
            }
            var gear=Node(Body,"Running gear",Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
            gear.bones=bones.ToArray();
            gear.rootBone=Body;
            gear.quality=SkinQuality.Bone1;
            var (joined,paints)=Looks(null);
            gear.localBounds=new Bounds(new(0,.52f,-.02f),new(1.62f,1.02f,2.56f));
            detail.Add(gear,joined,paints);
            leads=new TrikeLines(Body,"Motor leads",FreightCase.Palette[FreightCase.Lock],0,Leads,.0075f);
            brakes=new TrikeLines(Body,"Brake lines",FreightCase.Palette[FreightCase.Ink],0,Leads,.004f);
            foreach(var line in new[]{leads,brakes}) detail.Add(line.Skin,new[]{line.Shape,line.Shape,null,null});
            beam=Lamp("Driving beam",new(0,.521f,1.20f),Quaternion.Euler(5,0,0),32,68,BeamPower,26);
            // The four lamps under the hoop, a pair to a light. Behind, they
            // cover the bed and the ground astern. The pair in front starts
            // ahead of the dash, so it does not dazzle on the driver's sleeves.
            work=Lamp("Bed lamps",new(0,1.55f,-.72f),Quaternion.Euler(52,180,0),70,128,WorkPower,9);
            wash=Lamp("Side wash",new(0,1.50f,.85f),Quaternion.Euler(24,0,0),50,140,WashPower,12);
            AirPort=Node(Body,"Air swivel",At.Swivel);
            AirPort.localRotation=Quaternion.Euler(-90,0,0);
            service=new TrikeService(parent,this);
            Pose();
        }

        Light Lamp(string name,Vector3 at,Quaternion facing,float inner,float outer,float intensity,float range)
        {
            var light=Node(Body,name,at).gameObject.AddComponent<Light>();
            light.enabled=false;
            light.type=LightType.Spot;
            light.transform.localRotation=facing;
            light.innerSpotAngle=inner;
            light.spotAngle=outer;
            light.intensity=intensity;
            light.range=range;
            light.color=head.GetColor("_BaseColor");
            return light;
        }

        static Vector3 Mirror(Vector3 p,int side,int end) => new(side*p.x,p.y,end*p.z);

        // In the order the kit joined them.
        readonly List<Transform> bones=new();
        Transform Bone(Transform parent,string name,Part part,Vector3 position)
        {
            if(Bones[bones.Count].part!=part) throw new System.InvalidOperationException($"{name} is not bone {bones.Count} of the Drover");
            var t=Node(parent,name,position);
            bones.Add(t);
            return t;
        }

        internal IEnumerable<(Transform arm,Mesh mesh)> Arms()
        {
            for(int i=0;i<bones.Count;i++)
            {
                var part=Bones[i].part;
                if(part is Part.Lower or Part.Upper) yield return (bones[i],Shape(part,0));
            }
        }

        Transform Hang(Transform parent,string name,Part part,Vector3 position)
        {
            var t=Node(parent,name,position);
            t.gameObject.AddComponent<MeshFilter>();
            var (shapes,coats)=Looks(part);
            detail.Add(t.gameObject.AddComponent<MeshRenderer>(),shapes,coats);
            return t;
        }

        (Mesh[] shapes,Material[][] coats) Looks(Part? part)
        {
            var shapes=new Mesh[Slack.Length];
            var coats=new Material[Slack.Length][];
            for(int i=0;i<shapes.Length;i++) (shapes[i],coats[i])=(Shape(part,i),Coats(part,i,head,tail,reverse));
            return (shapes,coats);
        }

        // One corner. Its parts live in the drawing's own frame, reflected into
        // place. The wheel does not, so its lettering reads from both sides.
        sealed class Wheel
        {
            internal readonly VehicleTyre Tyre;
            readonly int side,end;
            readonly Transform lower,upper,upright,guard,damper,rod,coil,tie,rack,gaiter,hub;

            internal Wheel(DroverModel model,int side,int end,(Mesh[],Material[][]) tread)
            {
                (this.side,this.end)=(side,end);
                string name=(end>0?"Front ":"Rear ")+(side<0?"port":"starboard");
                var corner=Node(model.Body,name+" corner",new(0,0,end*At.Hub.z));
                corner.localScale=new(side,1,end);
                lower=model.Bone(corner,"Lower arm",Part.Lower,At.LowIn);
                upper=model.Bone(corner,"Upper arm",Part.Upper,At.UpIn);
                upright=model.Bone(corner,"Upright",Part.Upright,At.LowOut);
                guard=model.Bone(corner,"Mudguard",Part.Mudguard,Vector3.zero);
                // Its flap trails the wheel at both ends.
                guard.localScale=new(1,1,end);
                damper=model.Bone(corner,"Damper",Part.Damper,At.ShockTop);
                rod=model.Bone(corner,"Damper rod",Part.Rod,At.ShockLow);
                coil=model.Bone(rod,"Spring",Part.Coil,new(0,At.Coil.y,0));
                tie=model.Bone(corner,"Tie rod",Part.Tie,At.Rack);
                rack=model.Bone(corner,"Rack end",Part.Rack,At.Rack);
                gaiter=model.Bone(corner,"Gaiter",Part.Gaiter,new(At.Travel.z,At.Rack.y,At.Rack.z));
                hub=Node(model.Body,name+" hub",Vector3.zero);
                var turning=Node(hub,name+" wheel",Vector3.zero);
                var (shapes,coats)=tread;
                Tyre=new VehicleTyre(model.Coat,turning,shapes[0],coats[0],.190f,.252f,At.Hub.y);
                model.detail.Add(turning.GetComponent<SkinnedMeshRenderer>(),shapes,coats);
            }

            internal void Pose(float rise,float steer,TrikeLines leads,TrikeLines brakes,int line)
            {
                var at=Solve(rise,steer*side*end);
                lower.localRotation=Quaternion.Euler(0,0,at.Lower);
                upper.localRotation=Quaternion.Euler(0,0,at.Upper);
                upright.SetLocalPositionAndRotation(at.Low,at.Knuckle);
                guard.SetLocalPositionAndRotation(at.Hub,at.Knuckle);
                var strut=At.ShockTop-at.Foot;
                var lean=Quaternion.FromToRotation(Vector3.up,strut);
                damper.localRotation=lean;
                rod.SetLocalPositionAndRotation(at.Foot,lean);
                // Only the live turns of the coil are squeezed.
                coil.localScale=new(1,1+(strut.magnitude-At.Ball.y)/At.Coil.z,1);
                tie.SetLocalPositionAndRotation(at.Rack,Quaternion.FromToRotation(Vector3.right,at.Tie-at.Rack));
                rack.localPosition=at.Rack;
                gaiter.localScale=new((at.Rack.x-At.Ball.x-At.Travel.z)/At.Coil.x,1,1);
                var q=at.Knuckle;
                var centre=new Vector3(0,0,end*At.Hub.z);
                hub.SetLocalPositionAndRotation(centre+Mirror(at.Hub,side,end),new Quaternion(q.x*end,q.y*side*end,q.z*side,q.w));
                if(!leads.Skin.enabled) return;
                for(int i=0;i<2;i++)
                {
                    // Tools/Blender/drover.py checks this same curve against the wheel, spring and arms.
                    var lift=new Vector3(0,.016f*i,0);
                    Vector3 a=At.Pigtail+lift, d=at.Low+q*(At.Gland+.8f*lift-At.LowOut);
                    Vector3 b=a+new Vector3(.070f,.008f,-.040f), c=d+q*new Vector3(-.030f,.010f,-.112f);
                    (i==0?leads:brakes).Curve(line,centre+Mirror(a,side,end),centre+Mirror(b,side,end),centre+Mirror(c,side,end),centre+Mirror(d,side,end),Vector3.up);
                }
            }
        }

        internal override void Pose()
        {
            bool still=posed && !Springs.Moving && bar==wasBar && pace==wasPace;
            for(int i=0;i<Case;i++)
            {
                float next=Mathf.MoveTowards(latch[i],held[i]?1:0,Time.deltaTime/.35f);
                if(posed && next==latch[i]) continue;
                latch[i]=next;
                straps[i].gameObject.SetActive(next>.5f && !spanned);
                if(i==0) span.gameObject.SetActive(next>.5f && spanned);
                float open=100*(1-Mathf.SmoothStep(0,1,next));
                for(int s=0;s<2;s++) clamps[i,s].localRotation=Quaternion.Euler(0,0,(1-2*s)*open);
            }
            if(still) return;
            (posed,wasBar,wasPace)=(true,bar,pace);
            Settle();
            for(int i=0;i<corners.Length;i++) corners[i].Pose(Springs[i].Offset,Spec.Turn(i,bar,pace),leads,brakes,i);
            if(leads.Skin.enabled)
            {
                leads.Upload();
                brakes.Upload();
            }
            var up=Root.up;
            for(int i=0;i<tyres.Length;i++) tyres[i].Press(Springs[i].Squash,up);
        }

        public override void Drive(float steerDegrees,float travelMetres,float speed=0)
        {
            (bar,pace)=(steerDegrees,speed);
            Fork.localRotation=Quaternion.AngleAxis(steerDegrees*Ratio,axis);
            shaft.localRotation=Quaternion.AngleAxis(steerDegrees*Ratio,pinion);
            if(travelMetres==0) return;
            // Each hub runs at the length of its own arc about the turn.
            float nose=Mathf.Tan(Spec.Turn(Spec.Nose.a,bar,pace)*Mathf.Deg2Rad), rear=Mathf.Tan(Spec.Turn(Spec.Tail.a,bar,pace)*Mathf.Deg2Rad);
            float turn=(nose-rear)/Spec.Base;
            for(int i=0;i<tyres.Length;i++)
            {
                var w=Spec.Wheels[i];
                float slew=w.Z>0?nose:rear;
                tyres[i].Roll(travelMetres*(1-turn*w.X)*Mathf.Sqrt(1+slew*slew)*Mathf.Rad2Deg/w.Radius);
            }
        }

        internal override void Press(float throttle,bool brake,float dt)
        {
            float push=1-Mathf.Exp(-14*dt);
            drive+=(Mathf.Abs(throttle)-drive)*push;
            this.brake+=((brake?1:0)-this.brake)*push;
            go.localRotation=Quaternion.Euler(Stroke*drive,0,0);
            stop.localRotation=Quaternion.Euler(Stroke*this.brake,0,0);
            Light(markers,throttle<0,brake);
        }

        // The kind of belt changes with a new load, never while the old one opens.
        internal override void Secure(int slot,bool loaded,bool bridge=false)
        {
            held[slot]=loaded;
            if(!loaded || spanned==bridge) return;
            spanned=bridge;
            for(int i=0;i<Case;i++) straps[i].gameObject.SetActive(latch[i]>.5f && !spanned);
            span.gameObject.SetActive(latch[0]>.5f && spanned);
        }

        internal override void Dress(Transform spine) =>
            Union.Instance(spine).SetLocalPositionAndRotation(Spec.Seat.Inlet,Quaternion.Euler(-90,0,0));

        internal override void Buckle(bool on)
        {
            loose.SetActive(!on);
            worn.SetActive(on);
        }

        public override void SetPower(bool powered,bool headlamp)
        {
            bool light=powered && headlamp;
            if(beam.enabled!=light)
            {
                beam.enabled=work.enabled=wash.enabled=light;
                head.SetColor("_EmissionColor",light?new Color(3.4f,4f,4.2f)*steady:Color.black);
            }
            Light(powered,backing,braking);
        }

        // Tail lamps brighten under the brake. A white pair shows reverse.
        void Light(bool powered,bool back,bool stopping)
        {
            if(markers==powered && backing==back && braking==stopping) return;
            (markers,backing,braking)=(powered,back,stopping);
            Mark();
        }

        void Mark()
        {
            tail.SetColor("_EmissionColor",!markers?Color.black:(braking?new Color(5.6f,.12f,.03f):new Color(2.1f,.04f,.01f))*steady);
            reverse.SetColor("_EmissionColor",markers && backing?new Color(2.2f,2.3f,2.2f)*steady:Color.black);
        }

        internal override Light Beam => beam;
        float steady=1;
        internal override void Falter(float share)
        {
            if(share==steady) return;
            (beam.intensity,work.intensity,wash.intensity)=(BeamPower*share,WorkPower*share,WashPower*share);
            steady=share;
            if(beam.enabled) head.SetColor("_EmissionColor",new Color(3.4f,4f,4.2f)*share);
            Mark();
        }

        public override void Dispose()
        {
            service.Dispose();
            leads.Dispose();
            brakes.Dispose();
            if(Root) Release(Root.gameObject);
            Release(head);
            Release(tail);
            Release(reverse);
        }
    }
}
