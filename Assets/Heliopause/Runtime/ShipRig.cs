using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The moving bodies of one hull that has a ShipPlan. Every mesh lies in deck
    // space in its parked pose, so a body at rest has no offset, and a child
    // starts from the pose of its parent. Tools/Blender/dray/pose.py does the
    // same sums, and the plan is checked against it there.
    sealed class ShipRig
    {
        internal readonly ShipPlan Plan;
        // Ship axes. The own ship's never moves.
        internal readonly Transform Root;
        readonly Dictionary<string,(Transform at,ShipPlan.Body body)> bodies=new();
        // The walking colliders that hang on the hull itself.
        internal Transform Structure {get;private set;}

        internal ShipRig(Transform root,ShipPlan plan)
        {
            Root=root;
            Plan=plan;
            var frame=new GameObject("Bodies").transform;
            frame.SetParent(root,false);
            // Parents may stand after their children in the table.
            void Add(ShipPlan.Body body)
            {
                if(bodies.ContainsKey(body.name)) return;
                var parent=frame;
                if(body.parent!="")
                {
                    if(!bodies.ContainsKey(body.parent)) Add(plan.Find(plan.bodies,b=>b.name==body.parent,"body "+body.parent));
                    parent=bodies[body.parent].at;
                }
                var at=new GameObject(body.name).transform;
                at.SetParent(parent,false);
                bodies.Add(body.name,(at,body));
            }
            foreach(var body in plan.bodies) Add(body);
            // The plate over the ramp hinge is drawn flat and stands up when shut.
            foreach(var body in plan.bodies)
                if(body.rest!=0 && body.kind=="hinge") Turn(body.name,body.rest);
        }

        internal Transform Body(string name) => name=="" ? Root :
            bodies.TryGetValue(name,out var found) ? found.at : throw new InvalidOperationException("Ship plan has no body "+name);

        // Hangs a part where it belongs. Coarser levels leave some bodies out,
        // but none may name one that the plan does not know.
        internal void Hang(KestrelModel.Part part) => part.Transform.SetParent(Body(part.Parent),false);

        internal void Slide(string name,float metres)
        {
            var (at,body)=bodies[name];
            at.localPosition=body.axis*metres;
        }

        internal void Turn(string name,float degrees)
        {
            var (at,body)=bodies[name];
            About(at,body.pivot,Quaternion.AngleAxis(degrees,body.axis));
        }

        internal void Tilt(string name,Quaternion turn)
        {
            var (at,body)=bodies[name];
            About(at,body.pivot,turn);
        }

        static void About(Transform at,Vector3 pivot,Quaternion turn) =>
            at.SetLocalPositionAndRotation(pivot-turn*pivot,turn);

        Vector3 In(Transform at,Vector3 rest) => Root.InverseTransformPoint(at.TransformPoint(rest));

        // Rams, rods and coils reach from a pin on their parent to a pin on the
        // body they work on. A coil also grows along its own line.
        internal void Follow(string name)
        {
            var (at,body)=bodies[name];
            var start=In(Body(body.parent),body.pivot);
            var way=In(Body(body.toward),body.point)-start;
            var rest=body.point-body.pivot;
            var turn=Quaternion.FromToRotation(rest,way);
            var scale=Vector3.one;
            if(body.kind=="stretch") scale.y=way.magnitude/rest.magnitude;
            at.SetPositionAndRotation(Root.TransformPoint(start-turn*Vector3.Scale(scale,body.pivot)),Root.rotation*turn);
            at.localScale=scale;
        }

        // Names of the bodies that only follow, for whoever moves the others.
        internal string[] Links(string prefix)
        {
            var found=new List<string>();
            foreach(var body in Plan.bodies)
                if(body.kind is "aim" or "stretch" && body.name.StartsWith(prefix,StringComparison.Ordinal)) found.Add(body.name);
            return found.ToArray();
        }

        // The cabin asks for its furniture and its ceiling by these names.
        static string Named(string name) => name switch
        {
            "Pilot seat"=>"Helm", "Bunk"=>"Berth", "Stair slope"=>"Steps", "Cab roof" or "Cell roof" or "Hold ceiling"=>"Cabin overhead", _=>name
        };

        // Boxes and capsules only. The terrain solver takes every mesh for ground.
        internal void Solidify(Transform ship)
        {
            if(Structure) return;
            Structure=new GameObject(KestrelWalk.StructureName).transform;
            Structure.SetParent(ship,false);
            foreach(var solid in Plan.colliders)
            {
                // The legs carry their own, which follow the ground.
                if(solid.body.StartsWith("Leg ",StringComparison.Ordinal)) continue;
                var part=new GameObject(Named(solid.name)).transform;
                part.SetParent(solid.body=="" ? Structure : Body(solid.body),false);
                part.SetLocalPositionAndRotation(solid.center,solid.rotation);
                if(solid.shape=="capsule")
                {
                    var capsule=part.gameObject.AddComponent<CapsuleCollider>();
                    capsule.radius=solid.size.x;
                    capsule.height=solid.size.y;
                }
                else part.gameObject.AddComponent<BoxCollider>().size=solid.size;
            }
            var roof=new GameObject("Hull plating");
            roof.transform.SetParent(Structure,false);
            foreach(var table in new[]{DrayWalls.Tops,DrayWalls.Pan})
                foreach(var plate in table)
                {
                    var shape=roof.AddComponent<BoxCollider>();
                    shape.center=plate.center;
                    shape.size=plate.size;
                }
        }

        internal BoxCollider Solid(string body,string name)
        {
            foreach(var shape in Body(body).GetComponentsInChildren<BoxCollider>(true))
                if(shape.name==name) return shape;
            throw new InvalidOperationException($"No solid {name} on {body}");
        }

        // One pad around the buttons on each face of a door's bulkhead. They are
        // 9 cm apart, too small to aim at from a walk.
        internal BoxCollider[] Switches(Transform frame,string door)
        {
            var plates=new List<Bounds>();
            foreach(var spot in Plan.Door(door).controls)
            {
                int near=plates.FindIndex(p=>p.SqrDistance(spot)<.12f*.12f);
                if(near<0) { plates.Add(new Bounds(spot,Vector3.zero)); continue; }
                var plate=plates[near];
                plate.Encapsulate(spot);
                plates[near]=plate;
            }
            var pads=new List<BoxCollider>();
            foreach(var plate in plates)
            {
                var pad=new GameObject(door+" switch").AddComponent<BoxCollider>();
                pad.transform.SetParent(frame,false);
                pad.transform.localPosition=plate.center;
                // One of them sits a hand's breadth behind the face of its wall.
                pad.size=plate.size+new Vector3(.08f,.20f,.17f);
                pads.Add(pad);
            }
            return pads.ToArray();
        }
    }
}
