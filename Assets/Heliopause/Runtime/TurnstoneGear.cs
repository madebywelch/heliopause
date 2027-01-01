using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A raked telescope with a round foot. Its channels carry the drawn pose, so
    // the rules that hold for them also hold for the legs.
    class TurnstoneLeg : GearLeg
    {
        readonly ShipRig ship;
        private protected readonly ChannelRig rig;
        private protected readonly ShipPlan.Leg leg;
        readonly ShipType.Tread shoe;
        readonly string extend,pitch,roll;
        // Metres along the leg for each metre up and down.
        readonly float rake;
        readonly KestrelModel model;
        readonly List<Mesh> fused=new();
        readonly List<Collider> solids=new();
        float folded;
        bool hard;

        internal TurnstoneLeg(ShipRig ship,KestrelModel model,int i,bool own)
        {
            this.ship=ship;
            rig=ship.Works;
            this.model=model;
            leg=ship.Plan.legs[i];
            shoe=model.Type.Shoe;
            (extend,pitch,roll)=("leg "+leg.name,"tilt X "+leg.name,"tilt Y "+leg.name);
            rake=leg.stowed!=0 ? 1 : 1/Mathf.Abs(ship.Plan.Find(ship.Plan.bodies,b=>b.name==leg.piston,leg.piston).axis.normalized.y);
            Parts=System.Array.ConvertAll(Bodies(leg),name=>ship.Body(name));
            if(own) foreach(var body in Parts) Fuse(body);
            if(own) Harden();
        }

        // The foot first, and everything else that shears off with it.
        private protected virtual string[] Bodies(ShipPlan.Leg leg) => new[]{ leg.foot,leg.piston };

        // One renderer to a body in the full level. What meets the ground and what
        // shears off looks for it there.
        void Fuse(Transform body)
        {
            var paints=new List<Material>();
            var layers=new List<CombineInstance>();
            var gone=new HashSet<Renderer>();
            foreach(var part in model.Parts)
            {
                if(part.Parent!=body.name) continue;
                paints.Add(part.Renderer.sharedMaterial);
                layers.Add(new CombineInstance{mesh=part.Mesh});
                gone.Add(part.Renderer);
            }
            if(layers.Count==0) throw new InvalidOperationException("Landing gear missing "+body.name);
            var mesh=new Mesh{name=body.name,indexFormat=IndexFormat.UInt32};
            mesh.CombineMeshes(layers.ToArray(),false,false);
            fused.Add(mesh);
            body.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=body.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=paints.ToArray();
            renderer.shadowCastingMode=ShadowCastingMode.TwoSided;
            model.Works.Detail.Join(gone.Contains,renderer);
        }

        internal override bool Free => !Parts[0].gameObject.activeSelf || rig.Refusal(extend,1)==null;

        // What one can touch. Another player's leg has it only once somebody walks near,
        // so that it can take its pose at any range.
        void Harden()
        {
            hard=true;
            foreach(var solid in ship.Plan.colliders)
            {
                if(Array.IndexOf(Bodies(leg),solid.body)<0) continue;
                var part=new GameObject("Landing "+solid.name).transform;
                part.SetParent(ship.Body(solid.body),false);
                part.SetLocalPositionAndRotation(solid.center,solid.rotation);
                if(solid.shape=="capsule")
                {
                    var capsule=part.gameObject.AddComponent<CapsuleCollider>();
                    (capsule.radius,capsule.height)=(solid.size.x,solid.size.y);
                    solids.Add(capsule);
                    continue;
                }
                var box=part.gameObject.AddComponent<BoxCollider>();
                box.size=solid.size;
                solids.Add(box);
            }
        }

        internal override void Solid(bool active)
        {
            if(active && !hard) Harden();
            foreach(var solid in solids) if(solid.enabled!=active) solid.enabled=active;
        }

        internal override Footprints.Sole Underside(float travel,Vector3 normal)
        {
            var foot=Quaternion.FromToRotation(Vector3.up,normal);
            float ball=leg.ankle.y-leg.sole.y;
            return new(Ankle(travel)-foot*Vector3.up*ball,foot,shoe.Half,shoe.Corner,false,Vector3.down,shoe.Rim);
        }

        // The rake carries the foot out while it goes down.
        private protected virtual Vector3 Ankle(float travel) => leg.ankle+new Vector3(Mathf.Sign(leg.sole.x)*Mathf.Sqrt(rake*rake-1)*travel,-travel,0);

        internal override void Pose(float travel,float fold,Vector3 normal,float sunk)
        {
            normal=Vector3.Slerp(normal,Vector3.up,Mathf.Clamp01(fold/.02f));
            rig.Send(pitch,0,Mathf.Atan2(-normal.z,normal.y)*Mathf.Rad2Deg);
            rig.Send(roll,0,Mathf.Asin(Mathf.Clamp(normal.x,-1,1))*Mathf.Rad2Deg);
            rig.Send(extend,fold>0 && fold>=folded ? Stowed : 0,Way(travel+sunk,fold));
            folded=fold;
        }

        private protected virtual float Stowed => 1;
        // Up from the ground a share of the whole retraction, down in metres.
        private protected virtual float Way(float travel,float fold)
        {
            float reach=travel*rake-leg.retract*fold;
            return reach>=0 ? -reach : -reach/leg.retract;
        }

        public override void Dispose()
        {
            foreach(var mesh in fused) UnityEngine.Object.Destroy(mesh);
        }
    }

    // An arm on a hinge with a shock strut behind it. It leans out, gives by leaning
    // further, and goes through straight down to the inside to lie in the belly. Its
    // channel counts the degrees from where the parked ship has it, inwards.
    sealed class SwingLeg : TurnstoneLeg
    {
        internal SwingLeg(ShipRig ship,KestrelModel model,int i,bool own):base(ship,model,i,own) {}

        private protected override string[] Bodies(ShipPlan.Leg leg) => new[]{ leg.foot,leg.piston,"Strut "+leg.name,"Rod "+leg.name };
        private protected override float Stowed => leg.stowed;

        float Long => (leg.ankle-leg.socket).magnitude;
        // Degrees from straight down when the ball hangs so far under its parked place.
        float Lean(float travel) => Mathf.Acos(Mathf.Clamp((leg.socket.y-leg.ankle.y+travel)/Long,-1,1))*Mathf.Rad2Deg;

        private protected override float Way(float travel,float fold) => Mathf.Lerp(Lean(0)-Lean(travel),leg.stowed,fold);

        private protected override Vector3 Ankle(float travel)
        {
            var flat=new Vector3(leg.ankle.x-leg.socket.x,0,leg.ankle.z-leg.socket.z).normalized;
            float a=Lean(travel)*Mathf.Deg2Rad;
            return leg.socket+flat*(Long*Mathf.Sin(a))+Vector3.down*(Long*Mathf.Cos(a));
        }
    }
}
