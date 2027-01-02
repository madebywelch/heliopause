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
        // Swift has metal paddles wherever there is no screen.
        internal readonly TouchPlate.Make Switches;
        // Ship axes. The own ship's never moves.
        internal readonly Transform Root;
        readonly Dictionary<string,(Transform at,ShipPlan.Body body)> bodies=new();
        // The walking colliders that hang on the hull itself.
        internal Transform Structure {get;private set;}
        readonly HashSet<Transform> guards=new();
        internal bool Guard(Transform part) => guards.Contains(part);

        // The channels that drive the bodies of a hull whose parts have to wait for
        // each other. Null where every script moves its own.
        internal readonly ChannelRig Works;

        internal static ShipRig Of(Transform root,ShipType ship) => new(root,ShipPlan.Load(ship.Plan),ship);

        ShipRig(Transform root,ShipPlan plan,ShipType ship)
        {
            Root=root;
            Plan=plan;
            Switches=ship==ShipType.Swift ? TouchPlate.Make.Paddle : TouchPlate.Make.Plate;
            if(ship.Channels)
            {
                Works=new(root,ship.Table());
                foreach(var body in plan.bodies) bodies.Add(body.name,(Works.At(body.name),body));
                Works.Set("parked");
                return;
            }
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

        internal string Under(string name) => bodies[name].body.parent;
        internal Transform Body(string name) => string.IsNullOrEmpty(name) ? Root :
            bodies.TryGetValue(name,out var found) ? found.at : throw new InvalidOperationException("Ship plan has no body "+name);

        // Hangs a part where it belongs. Coarser levels leave some bodies out,
        // but none may name one that the plan does not know. Stock that a hull with
        // channels hands from place to place is hung by its own script.
        internal void Hang(KestrelModel.Part part)
        {
            if(Works==null || bodies.ContainsKey(part.Parent)) part.Transform.SetParent(Body(part.Parent),false);
        }

        // The first box on the leaf of a door.
        internal BoxCollider Leaf(string door)
        {
            string body=Plan.Door(door).body;
            foreach(var shape in Body(body).GetComponentsInChildren<BoxCollider>(true))
                if(shape.name==door || shape.name==door+" leaf") return shape;
            throw new InvalidOperationException($"No leaf on {body}");
        }

        // Moves that leaf to a share of its way.
        internal void Open(string door,float stroke)
        {
            var opening=Plan.Door(door);
            if(Works!=null) Works.Send(opening.channel,stroke>0 ? 1 : 0,stroke);
            else Slide(opening.body,bodies[opening.body].body.max*stroke);
        }

        // Use the owner's mechanism for the exterior copy too. The
        // driller slides to port, the hauler and the van toward the bow.
        internal void Drawer(float stroke)
        {
            if(Works!=null) Works.Send("stores drawer",stroke>0 ? 1 : 0,stroke);
            else Slide(Joinery.StoreBody,bodies[Joinery.StoreBody].body.max*stroke);
        }

        // Nothing works the clamps for pods and the cab springs yet. When something
        // does, take their role out of this list.
        static bool Dead(string role) => role is "clamp" or "claw" or "wire" or "coil";
        // Needles are never at rest, so they stand alone as the large bodies do.
        static bool Large(ShipPlan.Body body) => body.name is "Pilot seat" or Joinery.StoreBody || body.role is "needle" or "blind" or "cloth" or "door" or "ramp" or "hoist" or "gimbal" or "barrel" or
            "rod" or "link" or "foot" or "retract" or "spring" or "stair" or "stick" or "cab";

        // Whether a body lies in its parked place nearly always, or for good. Then
        // one mesh on the body under it draws it with its neighbours.
        internal bool Rests(string name,out string on,out bool still)
        {
            on=name;
            still=false;
            if(name=="" || Works!=null) return false;
            bool dead=false, small=false;
            while(on!="")
            {
                var body=bodies[on].body;
                bool gone=Dead(body.role);
                // The rams of a claw hang on it.
                if(!gone && body.role is "barrel" or "rod" && body.parent!="") gone=Dead(bodies[body.parent].body.role);
                if(!gone && (body.room=="" || Large(body))) break;
                dead|=gone;
                small|=!gone;
                on=body.parent;
            }
            still=dead && !small;
            return dead || small;
        }

        // A gathered mesh and the bodies in it. Whichever of them moves leaves the
        // mesh and is drawn alone until it is back in its place. Other ships of the
        // class keep the whole mesh, so this one cuts a copy.
        sealed class Set
        {
            internal KestrelModel.Part Whole;
            internal List<(KestrelModel.Part part,int first)> Pieces;
            internal int[] Full, Left;
            internal Mesh Cut;
        }
        readonly Dictionary<string,List<(Set set,KestrelModel.Part part,int first)>> sets=new();
        readonly HashSet<string> away=new();

        internal void Bind(KestrelModel.Part whole,List<(KestrelModel.Part part,int first)> pieces)
        {
            var set=new Set{ Whole=whole,Pieces=pieces };
            foreach(var (part,first) in pieces)
                for(string name=part.Parent;name!=whole.Parent;name=Under(name))
                {
                    if(!sets.TryGetValue(name,out var list)) sets.Add(name,list=new());
                    list.Add((set,part,first));
                    if(away.Contains(name)) Lift(set,part,first);
                }
        }

        bool Out(KestrelModel.Part part,string on)
        {
            for(string name=part.Parent;name!=on;name=Under(name)) if(away.Contains(name)) return true;
            return false;
        }

        void Lift(Set set,KestrelModel.Part part,int first)
        {
            bool loose=Out(part,set.Whole.Parent);
            if(part.Idle!=loose) return;
            part.Idle=!loose;
            if(!set.Cut)
            {
                set.Full=set.Whole.Mesh.GetIndices(0);
                set.Left=(int[])set.Full.Clone();
                set.Cut=UnityEngine.Object.Instantiate(set.Whole.Mesh);
                set.Whole.Transform.GetComponent<MeshFilter>().sharedMesh=set.Cut;
            }
            int count=(int)part.Mesh.GetIndexCount(0);
            if(loose) Array.Clear(set.Left,first,count);
            else Array.Copy(set.Full,first,set.Left,first,count);
            set.Cut.SetIndices(set.Left,MeshTopology.Triangles,0,false);
            set.Cut.bounds=set.Whole.Mesh.bounds;
        }

        // The pieces of a set stand in the same room as the whole.
        internal IEnumerable<KestrelModel.Part> Pieces(KestrelModel.Part whole)
        {
            var seen=new HashSet<KestrelModel.Part>();
            foreach(var list in sets.Values)
                foreach(var (set,part,_) in list)
                    if(set.Whole==whole && seen.Add(part)) yield return part;
        }

        void Stir(string name,bool moved)
        {
            if(!sets.TryGetValue(name,out var list) || !(moved ? away.Add(name) : away.Remove(name))) return;
            foreach(var (set,part,first) in list) Lift(set,part,first);
        }

        internal void Release()
        {
            foreach(var list in sets.Values)
                foreach(var (set,_,_) in list) if(set.Cut) UnityEngine.Object.Destroy(set.Cut);
        }

        internal void Slide(string name,float metres)
        {
            var (at,body)=bodies[name];
            at.localPosition=body.axis*metres;
            Stir(name,metres!=0);
        }

        internal void Turn(string name,float degrees)
        {
            var (at,body)=bodies[name];
            About(at,body.pivot,Quaternion.AngleAxis(degrees,body.axis));
            Stir(name,degrees!=0);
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
            "Pilot seat" or "Pilot seat back" or "Helm back"=>"Helm", "Bunk"=>"Berth", "Dinette bench" or "Drill seat" or "Toilet bowl" or "Friend seat" or "Crane pilot seat" or "Door sill"=>"Settee", "Stair slope"=>"Steps", "Cab roof" or "Cell roof" or "Hold ceiling"=>"Cabin overhead", _=>name
        };

        // Boxes and capsules only. The terrain solver takes every mesh for ground.
        // Plates are what the skin adds to the boxes of the plan.
        internal void Solidify(Transform ship,ReadOnlySpan<Bounds> plates)
        {
            if(Structure) return;
            Structure=new GameObject(KestrelWalk.StructureName).transform;
            Structure.SetParent(ship,false);
            foreach(var solid in Plan.colliders)
            {
                // The legs carry their own, which follow the ground.
                if(Leg(solid.body)) continue;
                // The fitted suit closet replaces both blocks in Heron's store.
                if(Works?.Plan is HeronPlan && solid.name is "Store locker" or "Store low locker") continue;
                var part=new GameObject(Named(solid.name)).transform;
                part.SetParent(solid.body=="" ? Structure : Body(solid.body),false);
                part.SetLocalPositionAndRotation(solid.center,solid.rotation);
                if(solid.use=="guard") guards.Add(part);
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
            foreach(var plate in plates)
            {
                var shape=roof.AddComponent<BoxCollider>();
                shape.center=plate.center;
                shape.size=plate.size;
            }
        }

        // A leg and whatever hangs on it.
        internal bool Leg(string body)
        {
            if(body=="") return false;
            foreach(var leg in Plan.legs)
                if(body==leg.tube || body==leg.piston || body==leg.foot || body==leg.linkUpper || body==leg.linkLower) return true;
            return bodies.ContainsKey(body) && Leg(Under(body));
        }

        internal BoxCollider Solid(string body,string name)
        {
            foreach(var shape in Body(body).GetComponentsInChildren<BoxCollider>(true))
                if(shape.name==name) return shape;
            throw new InvalidOperationException($"No solid {name} on {body}");
        }

        // The control beside a door, on both faces of its wall.
        internal TouchPlate Control(string door,bool solid=true) => new(Root,Plan.Door(door).panels,Sign.Door,solid,make:Switches);
    }
}
