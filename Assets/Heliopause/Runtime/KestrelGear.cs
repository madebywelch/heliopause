using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The export is in ship metres. Rebase once at the machined pivot of each
    // rigid group, so the complete gear can move without updating 596 parts.
    sealed class KestrelGear : IDisposable
    {
        internal const float Ankle=.244f;
        // The export shows the struts 54 mm short of straight torque links.
        // At rest the hull rides this much lower, a third of the way down.
        internal const float Sag=.075f;
        static Vector3 Sole(int i) => ShipType.Kestrel.Legs[i].Sole;
        // The rake draws each shoe inboard as its piston slides home.
        internal static readonly Vector3[] Feet={ Loaded(0),Loaded(1),Loaded(2),Loaded(3) };
        static Vector3 Loaded(int i) => Sole(i)+Axis(i)*(Sag/Axis(i).y);
        internal static Vector3 Socket(int i) => ShipType.Kestrel.Legs[i].Socket;
        static Vector3 Joint(int i) => Feet[i]+Vector3.up*Ankle;
        static Vector3 Axis(int i) => (Socket(i)-Sole(i)-Vector3.up*(.14f+Ankle)).normalized;
        internal static Vector3 Toe(int i) => Vector3.ProjectOnPlane(Sole(i)-Socket(i),Vector3.up).normalized;

        enum Piece { Shoe, Slider, Piston, Guides, Lower, Upper, Body, Socket }
        readonly Segment[] pieces=new Segment[(int)Piece.Socket+1];
        // Shear off at the bearing. The rolled lip remains integral to the hull.
        internal readonly Transform[] Parts=new Transform[(int)Piece.Socket];
        readonly Vector3 socket,ankle,hinge,axis,toe,plane,a,b,c;
        readonly float length;
        readonly ShipType ship;
        readonly Quaternion shaft;
        readonly BoxCollider shoe,brace;
        readonly CapsuleCollider leg;

        static Piece Group(string parent,string name)
        {
            if(parent.Contains("Lower torque link")) return Piece.Lower;
            if(parent.Contains("Upper torque link")) return Piece.Upper;
            int suffix=name.LastIndexOf('.');
            if(suffix>0 && int.TryParse(name.AsSpan(suffix+1),out _)) name=name[..suffix];
            if(name is "Load spreading boss" or "Socket tub" or "Rolled fairing lip" or "Countersunk socket screw") return Piece.Socket;
            if(!parent.Contains("Sliding piston")) return Piece.Body;
            if(name=="Hard chromed piston") return Piece.Piston;
            if(name=="Guide shaft") return Piece.Guides;
            if(name is "Ankle boot" or "Piston heel" or "Piston seating band" or "Swivel head" or "Heel lug"
                or "Fork boot" or "Fork web" || name.StartsWith("Lower anchor",StringComparison.Ordinal)) return Piece.Slider;
            return Piece.Shoe;
        }

        sealed class Segment
        {
            public readonly Mesh mesh;
            public readonly Transform pivot;
            readonly MeshRenderer renderer;
            readonly Bounds restBounds;
            Vector3[] source,clamped;
            bool modified;

            public Segment(Transform root,string name,List<KestrelModel.Part> parts,Vector3 origin,Quaternion rotation,bool replace)
            {
                if(parts.Count==0) throw new InvalidOperationException("Kestrel gear missing "+name);
                var buckets=new Dictionary<Material,List<CombineInstance>>();
                var toLocal=Matrix4x4.TRS(origin,rotation,Vector3.one).inverse;
                foreach(var p in parts)
                {
                    var paint=p.Renderer.sharedMaterial;
                    if(!buckets.TryGetValue(paint,out var list)) buckets.Add(paint,list=new());
                    list.Add(new CombineInstance { mesh=p.Mesh,transform=toLocal });
                }
                var paints=new Material[buckets.Count];
                var sub=new CombineInstance[buckets.Count];
                int index=0;
                foreach(var group in buckets)
                {
                    var layer=new Mesh { indexFormat=IndexFormat.UInt32 };
                    layer.CombineMeshes(group.Value.ToArray(),true,true);
                    paints[index]=group.Key;
                    sub[index++]=new CombineInstance{mesh=layer};
                }
                mesh=new Mesh { name=name,indexFormat=IndexFormat.UInt32 };
                mesh.CombineMeshes(sub,false,false);
                restBounds=mesh.bounds;
                foreach(var part in sub) UnityEngine.Object.Destroy(part.mesh);
                var obj=new GameObject(name);
                pivot=obj.transform;
                pivot.SetParent(root,false);
                pivot.SetLocalPositionAndRotation(origin,rotation);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=paints;
                if(replace) foreach(var part in parts) part.Renderer.enabled=false;
            }

            // Bound hidden geometry behind the opaque liner during the short
            // cassette lift. The upper cylinder must never reach the salon.
            public void InsideWell(bool lifting,float mouth)
            {
                // Most pieces pass completely behind the socket before their
                // upper edge can reach the deck. Only clip a spanning piece.
                const float ceiling=-.18f;
                var toShip=Matrix4x4.TRS(pivot.localPosition,pivot.localRotation,pivot.localScale);
                float top=mouth;
                if(lifting)
                {
                    var e=restBounds.extents;
                    float center=toShip.MultiplyPoint3x4(restBounds.center).y;
                    float span=Mathf.Abs(toShip.m10)*e.x+Mathf.Abs(toShip.m11)*e.y+Mathf.Abs(toShip.m12)*e.z;
                    if(center-span>=mouth)
                    {
                        renderer.enabled=false;
                        return;
                    }
                    top=center+span;
                }
                if(!lifting || top<=ceiling)
                {
                    if(modified) mesh.vertices=source;
                    modified=false;
                    renderer.enabled=true;
                    return;
                }
                source??=mesh.vertices;
                clamped??=new Vector3[source.Length];
                var vertical=toShip.inverse.MultiplyVector(Vector3.up);
                bool visible=false;
                for(int i=0;i<source.Length;i++)
                {
                    var p=source[i];
                    float over=toShip.m10*p.x+toShip.m11*p.y+toShip.m12*p.z+toShip.m13-ceiling;
                    if(over<0) visible=true;
                    clamped[i]=p-vertical*Mathf.Max(0,over);
                }
                renderer.enabled=visible;
                if(visible)
                {
                    mesh.vertices=clamped;
                    modified=true;
                }
            }
        }

        internal KestrelGear(KestrelModel model,int i,Transform receiver=null)
        {
            ship=model.Type;
            socket=Socket(i);
            hinge=socket-Vector3.up*.14f;
            ankle=Sole(i)+Vector3.up*Ankle;
            toe=Toe(i);
            axis=Axis(i);
            length=(hinge-ankle).magnitude;
            plane=Vector3.ProjectOnPlane(toe,axis).normalized;
            shaft=Quaternion.FromToRotation(Vector3.forward,axis);
            Vector3 At(float t,float offset=0) => ankle+axis*(t*length)+plane*offset;
            a=At(.094f,.215f);
            b=At(.363f,.45f);
            c=At(.641f,.308f);

            var groups=new List<KestrelModel.Part>[pieces.Length];
            for(int n=0;n<groups.Length;n++) groups[n]=new();
            foreach(var p in model.Parts)
            {
                if(!p.Parent.Contains("undercarriage")) continue;
                int side=(p.Parent.Contains("starboard")?1:0)+(p.Parent.Contains("Aft")?2:0);
                if(side==i) groups[(int)Group(p.Parent,p.Name)].Add(p);
            }
            var root=receiver ? receiver : model.transform;
            void Bind(Piece group,Vector3 pivot,bool piston=false)
            {
                int slot=(int)group;
                pieces[slot]=new Segment(root,$"Landing {i} {group}",groups[slot],pivot,piston?shaft:Quaternion.identity,!receiver);
                if(slot<Parts.Length) Parts[slot]=pieces[slot].pivot;
            }
            Bind(Piece.Socket,socket);
            Bind(Piece.Body,hinge);
            Bind(Piece.Shoe,ankle);
            Bind(Piece.Slider,ankle);
            Bind(Piece.Piston,At(.144f),true);
            Bind(Piece.Guides,At(.112f),true);
            Bind(Piece.Lower,a);
            Bind(Piece.Upper,c);
            var tread=new GameObject("Landing tread").transform;
            tread.SetParent(root,false);
            shoe=tread.gameObject.AddComponent<BoxCollider>();
            shoe.size=new Vector3(.88f,.16f,1.39f);
            var barrel=new GameObject("Landing shock").transform;
            barrel.SetParent(root,false);
            leg=barrel.gameObject.AddComponent<CapsuleCollider>();
            leg.radius=.3f;
            // The brace spreads forward of the shock, well inside its corners.
            var body=pieces[(int)Piece.Body].mesh.bounds;
            brace=Parts[(int)Piece.Body].gameObject.AddComponent<BoxCollider>();
            brace.center=body.center;
            brace.size=body.size-new Vector3(.24f,0,.24f);
        }

        internal void Deploy(bool present)
        {
            foreach(var part in Parts) part.gameObject.SetActive(present);
        }

        internal void Solid(bool active)
        {
            if(shoe.enabled!=active) shoe.enabled=leg.enabled=brace.enabled=active;
        }

        // Middle of the underside while the leg is down.
        internal Footprints.Sole Underside(float travel,Vector3 normal)
        {
            var foot=Quaternion.FromToRotation(Vector3.up,normal);
            return new(ankle+axis*((Sag-travel)/axis.y)+foot*(toe*ship.Shoe.Lead-Vector3.up*Ankle),foot*Quaternion.LookRotation(toe),
                ship.Shoe.Half,ship.Shoe.Corner,false,-axis/axis.y);
        }

        // Kilograms on one shoe. The gas in the strut weighs the ship, so the
        // stroke that everybody sees is enough to know the load.
        internal float Load(float travel) => .25f*ship.ParkedKg*
            Mathf.Min(2.5f,LandingSupport.Gas.Charged.Load(LandingGear.UnloadedTravel-travel));

        // The drawn shoe stands in its own dent. The solid one stays on the surface.
        internal void Pose(float travel,float fold,Vector3 normal,float sunk=0)
        {
            var up=Vector3.up;
            // Pack the shock first, then align the long axis of the tread
            // with its oval well and hoist the cassette behind the lip.
            float pack=Mathf.SmoothStep(0,1,fold/.42f);
            float lift=Mathf.SmoothStep(0,1,(fold-.30f)/.70f);
            float stroke=Mathf.Lerp((Sag-travel-sunk)/axis.y,.233f*length,pack);
            var shift=axis*stroke;
            var pivot=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(axis,up),lift);
            var yaw=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(toe,Vector3.forward*Mathf.Sign(toe.z)),lift);
            var bearing=yaw*pivot;
            var mount=hinge+up*((length-stroke+.165f)*lift);
            var lower=mount+bearing*(ankle+shift-hinge);
            var foot=yaw*Quaternion.FromToRotation(up,Vector3.Slerp(normal,up,pack));
            void Move(Piece id,Vector3 pos,Quaternion orientation)
            {
                Parts[(int)id].SetLocalPositionAndRotation(pos,orientation);
            }
            Move(Piece.Body,mount,bearing);
            Move(Piece.Slider,lower,bearing);
            Move(Piece.Shoe,lower,foot);
            void Ram(Piece id,float t,float span,float slack)
            {
                Move(id,lower+bearing*axis*(length*t),bearing*shaft);
                Parts[(int)id].localScale=new Vector3(1,1,1-slack/(length*span));
            }
            // The chrome slides whole into the chamber. It is modelled to end
            // at the wiper, so cover the last few centimetres of extension.
            // The guide rods end in open glands and always need trimming.
            Ram(Piece.Piston,.144f,.392f,Mathf.Min(0,stroke));
            Ram(Piece.Guides,.112f,.483f,stroke);

            // The same two fixed link lengths as the Blender mechanism.
            var start=a+shift;
            var run=c-start;
            float l2=(b-a).sqrMagnitude;
            float x=.5f*(l2-(b-c).sqrMagnitude+run.sqrMagnitude)/run.magnitude;
            var along=run.normalized;
            var outward=Vector3.ProjectOnPlane(plane,along).normalized;
            var elbow=start+along*x+outward*Mathf.Sqrt(Mathf.Max(0,l2-x*x));
            Move(Piece.Lower,lower+bearing*(a-ankle),bearing*Quaternion.FromToRotation(b-a,elbow-start));
            Move(Piece.Upper,mount+bearing*(c-hinge),bearing*Quaternion.FromToRotation(b-c,elbow-c));
            for(int i=0;i<Parts.Length;i++) pieces[i].InsideWell(lift>0,socket.y-.01f);
            var solid=lower+bearing*axis*(sunk*(1-pack)/axis.y);
            shoe.transform.SetLocalPositionAndRotation(solid-foot*up*(Ankle-.08f),foot*Quaternion.LookRotation(toe));
            leg.transform.SetLocalPositionAndRotation((mount+solid)*.5f,Quaternion.FromToRotation(up,mount-solid));
            leg.height=length-stroke-sunk*(1-pack)/axis.y+.15f;
        }

        internal static float GroundLimit(int i,ref RaycastHit[] hits,out Vector3 normal,Transform frame=null)
        {
            var ankle=frame ? frame.TransformPoint(Joint(i)) : Joint(i);
            var along=frame ? frame.TransformDirection(Toe(i)) : Toe(i);
            var up=frame ? frame.up : Vector3.up;
            var across=Vector3.Cross(up,along);
            var x=across*.34f;
            var z=along*.53f;
            float lb=LandingGear.Height(ankle-x-z,ref hits,up),rb=LandingGear.Height(ankle+x-z,ref hits,up);
            float lf=LandingGear.Height(ankle-x+z,ref hits,up),rf=LandingGear.Height(ankle+x+z,ref hits,up);
            var slope=Vector3.zero;
            if(float.IsFinite(lb+rb+lf+rf))
                slope=across*((lb-rb+lf-rf)/1.36f)+along*((lb-lf+rb-rf)/2.12f);
            normal=(up+Vector3.ClampMagnitude(slope,.213f)).normalized;

            // Sweep the full tread, including its chamfered toe and heel,
            // along the inclined piston. A centre ray misses small ledges.
            var axis=frame ? frame.TransformDirection(Axis(i)) : Axis(i);
            var tilt=Quaternion.FromToRotation(up,normal)*Quaternion.LookRotation(along,up);
            const float lift=1.55f;
            var start=ankle-normal*(Ankle-.023f)+axis*lift;
            float limit=float.PositiveInfinity;
            for(int pass=0;pass<3;pass++)
            {
                float width=pass==0?.446f:pass==1?.363f:.285f;
                float front=pass==0?.607f:pass==1?.676f:.742f;
                float aft=pass==0?.537f:pass==1?.615f:.707f;
                var center=start+tilt*Vector3.forward*((front-aft)*.5f);
                var half=new Vector3(width,.023f,(front+aft)*.5f);
                int count;
                while((count=Physics.BoxCastNonAlloc(center,half,-axis,hits,tilt,lift+.45f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                    Array.Resize(ref hits,hits.Length*2);
                limit=Mathf.Min(limit,LandingGear.Nearest(hits,count));
            }
            if(frame) normal=frame.InverseTransformDirection(normal);
            return (limit-lift)*Vector3.Dot(axis,up)-.0006f;
        }

        public void Dispose()
        {
            foreach(var piece in pieces) UnityEngine.Object.Destroy(piece.mesh);
        }
    }
}
