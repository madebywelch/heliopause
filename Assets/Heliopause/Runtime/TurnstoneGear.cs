using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A raked telescope with a round foot. Its channels carry the drawn pose, so
    // the rules that hold for them also hold for the legs.
    sealed class TurnstoneLeg : GearLeg
    {
        readonly TurnstoneRig rig;
        readonly ShipPlan.Leg leg;
        readonly ShipType.Tread shoe;
        readonly string extend,pitch,roll;
        // Metres along the leg for each metre up and down.
        readonly float rake;
        readonly KestrelModel model;
        readonly List<Mesh> fused=new();
        readonly List<Collider> solids=new();
        float folded;

        internal TurnstoneLeg(ShipRig ship,KestrelModel model,int i,bool own)
        {
            rig=ship.Works;
            this.model=model;
            leg=ship.Plan.legs[i];
            shoe=model.Type.Shoe;
            (extend,pitch,roll)=("leg "+leg.name,"tilt X "+leg.name,"tilt Y "+leg.name);
            rake=1/Mathf.Abs(ship.Plan.Find(ship.Plan.bodies,b=>b.name==leg.piston,leg.piston).axis.normalized.y);
            Parts=new[]{ ship.Body(leg.foot),ship.Body(leg.piston) };
            if(own) foreach(var body in Parts) Fuse(body);
            foreach(var solid in ship.Plan.colliders)
            {
                if(solid.body!=leg.foot && solid.body!=leg.piston) continue;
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
            if(layers.Count==0) throw new InvalidOperationException("Turnstone gear missing "+body.name);
            var mesh=new Mesh{name=body.name,indexFormat=IndexFormat.UInt32};
            mesh.CombineMeshes(layers.ToArray(),false,false);
            fused.Add(mesh);
            body.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=body.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=paints.ToArray();
            renderer.shadowCastingMode=ShadowCastingMode.TwoSided;
            model.Driller.Detail.Join(gone.Contains,renderer);
        }

        internal override bool Free => !Parts[0].gameObject.activeSelf || rig.Refusal(extend,1)==null;

        internal override void Solid(bool active)
        {
            foreach(var solid in solids) if(solid.enabled!=active) solid.enabled=active;
        }

        internal override Footprints.Sole Underside(float travel,Vector3 normal)
        {
            var foot=Quaternion.FromToRotation(Vector3.up,normal);
            float ball=leg.ankle.y-leg.sole.y;
            // The rake carries the foot out while it goes down.
            var ankle=leg.ankle+new Vector3(Mathf.Sign(leg.sole.x)*Mathf.Sqrt(rake*rake-1)*travel,-travel,0);
            return new(ankle-foot*Vector3.up*ball,foot,shoe.Half,shoe.Corner,false,Vector3.down);
        }

        internal override void Pose(float travel,float fold,Vector3 normal,float sunk)
        {
            // Up from the ground a share of the whole retraction, down in metres.
            float reach=(travel+sunk)*rake-leg.retract*fold;
            float to=reach>=0 ? -reach : -reach/leg.retract;
            normal=Vector3.Slerp(normal,Vector3.up,Mathf.Clamp01(fold/.02f));
            rig.Send(pitch,0,Mathf.Atan2(-normal.z,normal.y)*Mathf.Rad2Deg);
            rig.Send(roll,0,Mathf.Asin(Mathf.Clamp(normal.x,-1,1))*Mathf.Rad2Deg);
            rig.Send(extend,fold>0 && fold>=folded ? 1 : 0,to);
            folded=fold;
        }

        public override void Dispose()
        {
            foreach(var mesh in fused) UnityEngine.Object.Destroy(mesh);
        }
    }
}
