using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Four telescopes with round feet, as every hull with a plan has them. For
    // flight they rise into the frame. There is no well and no door.
    sealed class RoundGear : Undercarriage
    {
        // The numbers of the plan, at hand before Unity can read a table: height of
        // the ball over the sole, how far a foot sinks and gives, and how far it tilts.
        readonly Func<ShipType> ship;
        readonly float ball,sink,bump,tilt;
        Vector3[] feet;

        internal RoundGear(Func<ShipType> ship,float ball,float sink,float bump,float tilt,float room=0) =>
            (this.ship,this.ball,this.sink,this.bump,this.tilt,Room)=(ship,ball,sink,bump,tilt,room);
        internal override float Room {get;}

        internal override float Ankle => ball;
        internal override float LoadedStop => -bump;
        internal override float UnloadedTravel => sink;
        internal override Vector3[] Feet
        {
            get
            {
                if(feet!=null) return feet;
                var legs=ship().Legs;
                var soles=new Vector3[legs.Length];
                for(int i=0;i<soles.Length;i++) soles[i]=legs[i].Sole;
                return feet=soles;
            }
        }
        internal override Vector3 Socket(int i) => ship().Legs[i].Socket;
        internal override Vector3 Toe(int i) => Vector3.forward;
        internal override GearLeg Build(KestrelModel model,int i) => Leg(model.Rig,model,i,true);
        internal static GearLeg Leg(ShipRig rig,KestrelModel model,int i,bool own)
        {
            if(rig.Works==null) return new DrayLeg(rig,model,i,own);
            if(model.Type==ShipType.Heron) return new HeronLeg(rig,model,i,own);
            return rig.Plan.legs[i].stowed!=0 ? new SwingLeg(rig,model,i,own) : new TurnstoneLeg(rig,model,i,own);
        }

        // Rays under a round foot: its middle, a ring halfway out and its rim. The
        // answer changes smoothly with the pose, so a parked ship comes to rest.
        // A swept plate flips between two edges of one triangle and never does.
        const int Ring=8;
        internal override float GroundLimit(int i,ref RaycastHit[] hits,out Vector3 normal,Transform frame)
        {
            float radius=ship().Shoe.Half.x;
            var joint=Feet[i]+Vector3.up*ball;
            Vector3 up=Vector3.up, right=Vector3.right, ahead=Vector3.forward;
            if(frame)
            {
                joint=frame.TransformPoint(joint);
                (up,right,ahead)=(frame.up,frame.right,frame.forward);
            }
            Span<Vector2> spots=stackalloc Vector2[2*Ring+1];
            Span<float> levels=stackalloc float[2*Ring+1];
            for(int k=1;k<spots.Length;k++)
            {
                float turn=2*Mathf.PI*(k-1)/Ring, reach=radius*(k<=Ring?.93f:.5f);
                spots[k]=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*reach;
            }
            // Ground under each, from the ball, and the slope of its rim.
            var slope=Vector2.zero;
            bool whole=true;
            // Swift's rubber tread extends 4 mm below the datum in swift/ship.py.
            float tread=ship()==ShipType.Swift?.004f:0;
            for(int k=0;k<spots.Length;k++)
            {
                levels[k]=LandingGear.Height(joint+right*spots[k].x+ahead*spots[k].y,ref hits,up,tread);
                whole&=float.IsFinite(levels[k]);
                if(k is >0 and <=Ring) slope+=spots[k]*(levels[k]*2/(Ring*spots[k].sqrMagnitude));
            }
            if(!whole) slope=Vector2.zero;
            slope=Vector2.ClampMagnitude(slope,Mathf.Tan(tilt*Mathf.Deg2Rad));
            normal=(up-right*slope.x-ahead*slope.y).normalized;
            // The sole hangs a ball's height below the joint, square to it.
            float hang=ball*Mathf.Sqrt(1+slope.sqrMagnitude), limit=float.PositiveInfinity;
            for(int k=0;k<spots.Length;k++) limit=Mathf.Min(limit,Vector2.Dot(slope,spots[k])-hang-levels[k]);
            if(frame) normal=frame.InverseTransformDirection(normal);
            return limit;
        }
    }

    // The Heron kneels on the same feet that carry her standing. The folded
    // shoe is a rigid bearing of the hull, with no free stroke left below it.
    sealed class HeronLeg : TurnstoneLeg
    {
        internal HeronLeg(ShipRig rig,KestrelModel model,int i,bool own):base(rig,model,i,own) {}

        private protected override float Way(float travel,float fold) => base.Way(travel*(1-fold),fold);
    }

    sealed class DrayLeg : GearLeg
    {
        readonly ShipRig rig;
        readonly ShipPlan.Leg leg;
        readonly List<Mesh> fused=new();
        readonly List<Collider> solids=new();
        readonly Vector3 top,low;
        readonly ShipType.Tread shoe;

        internal DrayLeg(ShipRig rig,KestrelModel model,int i,bool own)
        {
            this.rig=rig;
            leg=rig.Plan.legs[i];
            shoe=model.Type.Shoe;
            // The two torque links hang between a pin on the tube and one on the
            // piston, and their knee points away from the hull.
            top=rig.Plan.Find(rig.Plan.bodies,b=>b.name==leg.linkUpper,leg.linkUpper).pivot;
            low=rig.Plan.Find(rig.Plan.bodies,b=>b.name==leg.linkLower,leg.linkLower).pivot;
            var names=new[]{ leg.foot,leg.piston,leg.linkLower,leg.linkUpper,leg.tube };
            Parts=Array.ConvertAll(names,name=>Fuse(name,model,own));
            foreach(var solid in rig.Plan.colliders)
            {
                if(Array.IndexOf(names,solid.body)<0) continue;
                var part=new GameObject("Landing "+solid.name).transform;
                part.SetParent(rig.Body(solid.body),false);
                part.SetLocalPositionAndRotation(solid.center,solid.rotation);
                Collider shape;
                if(solid.shape=="capsule")
                {
                    var capsule=part.gameObject.AddComponent<CapsuleCollider>();
                    (capsule.radius,capsule.height)=(solid.size.x,solid.size.y);
                    shape=capsule;
                }
                else
                {
                    var box=part.gameObject.AddComponent<BoxCollider>();
                    box.size=solid.size;
                    shape=box;
                }
                solids.Add(shape);
            }
            // The knee of the two links stands out beside the tube.
            for(int k=2;k<4;k++)
            {
                var knee=Parts[k].gameObject.AddComponent<BoxCollider>();
                (knee.center,knee.size)=(fused[k].bounds.center,fused[k].bounds.size);
                solids.Add(knee);
            }
        }

        // One renderer to a body. What meets the ground and what shears off
        // looks for it there, and a leg takes a fifth of the draws.
        Transform Fuse(string name,KestrelModel model,bool own)
        {
            var body=rig.Body(name);
            var paints=new List<Material>();
            var layers=new List<CombineInstance>();
            foreach(var part in model.Parts)
            {
                if(part.Parent!=name || part.Path!="Dray/Gear") continue;
                paints.Add(part.Renderer.sharedMaterial);
                layers.Add(new CombineInstance{mesh=part.Mesh});
                if(own) part.Idle=true;
            }
            if(layers.Count==0) throw new InvalidOperationException("Dray gear missing "+name);
            var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};
            mesh.CombineMeshes(layers.ToArray(),false,false);
            fused.Add(mesh);
            body.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=body.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=paints.ToArray();
            renderer.shadowCastingMode=ShadowCastingMode.TwoSided;
            if(own) model.Struts.Add(renderer);
            return body;
        }

        internal override void Solid(bool active)
        {
            foreach(var solid in solids) if(solid.enabled!=active) solid.enabled=active;
        }

        internal override Footprints.Sole Underside(float travel,Vector3 normal)
        {
            var foot=Quaternion.FromToRotation(Vector3.up,normal);
            float ball=leg.ankle.y-leg.sole.y;
            return new(leg.sole+Vector3.up*(ball-travel)-foot*Vector3.up*ball,foot,shoe.Half,shoe.Corner,false,Vector3.down);
        }

        internal override void Pose(float travel,float fold,Vector3 normal,float sunk)
        {
            travel+=sunk;
            rig.Slide(leg.tube,leg.retract*fold);
            rig.Slide(leg.piston,-travel);
            rig.Tilt(leg.foot,Quaternion.FromToRotation(Vector3.up,Vector3.Slerp(normal,Vector3.up,Mathf.Clamp01(3*fold))));
            // Both links are rods of one length. The knee is where their circles
            // meet. Each is a child of the member that holds its pin.
            var foot=low+Vector3.down*travel;
            var along=top-foot;
            float outboard=Mathf.Sign(leg.sole.x), half=.5f*along.magnitude;
            var side=new Vector3(along.y,-along.x,0).normalized*outboard;
            var knee=(top+foot)*.5f+side*Mathf.Sqrt(Mathf.Max(0,leg.linkLength*leg.linkLength-half*half));
            var rest=top-low;
            float parked=.5f*rest.magnitude;
            var bent=(top+low)*.5f+new Vector3(rest.y,-rest.x,0).normalized*(outboard*Mathf.Sqrt(Mathf.Max(0,leg.linkLength*leg.linkLength-parked*parked)));
            rig.Tilt(leg.linkUpper,Quaternion.FromToRotation(bent-top,knee-top));
            rig.Tilt(leg.linkLower,Quaternion.FromToRotation(bent-low,knee-foot));
        }

        public override void Dispose()
        {
            foreach(var mesh in fused) UnityEngine.Object.Destroy(mesh);
        }
    }
}
