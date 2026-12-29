using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A vehicle that rolls over in the hold. VehicleTumble moves it. Here are the
    // walls, the ceiling, whatever else stands in there, and the people.
    public abstract partial class Vehicle
    {
        // Room that a standing pilot takes up, round and high, and how soon a plane counts.
        const float Girth=.36f, Tall=1.8f, Early=.1f;
        // Thrown slower than this from the side, the treads slip on the metal and nothing trips.
        const float Severe=2.5f;
        readonly Collider[] around=new Collider[48];
        // What it lies against, and which way was up when it came to rest.
        readonly List<(Collider by,Vector3 at)> props=new();
        Vector3 bedded;
        bool caged; // The solid shape reaches up to the masts.

        internal bool Caged => Loose && Left==null && !Gone && Ramp!=null && Hold.Room.size!=Vector3.zero && Hold.Room.Contains(Root.TransformPoint(Spec.Shape.Center));

        // A knock from the side. The deck goes away under the wheels and the weight
        // trips over them. It goes over if that lifts the weight past the wheels, else
        // it only slides. One that lies there already is thrown again.
        internal bool Topple(Vector3 kick)
        {
            if(Caged)
            {
                velocity=Vector3.ClampMagnitude(velocity+kick,6);
                still=0;
                return true;
            }
            if(!Ramp.Safe || Hold.Room.size==Vector3.zero || Mathf.Abs(Vector3.Dot(kick,Root.right))<Severe) return false;
            Carry();
            var springs=Frame.Springs;
            float gravity=Weight(out var vertical), side=Vector3.Dot(kick,Root.right);
            float wide=.5f*Spec.Track, high=springs.height, arm=wide*wide+high*high;
            float about=springs.rollInertia/Mass+arm, rate=Mathf.Abs(side)*high/about;
            var over=Root.right*Mathf.Sign(side);
            // A deck that leans the same way has done part of the lifting.
            float lift=gravity*(Mathf.Sqrt(arm)-high*Vector3.Dot(Root.up,vertical)+wide*Vector3.Dot(over,vertical));
            if(.5f*about*rate*rate<=lift) return false;
            Overturn();
            Bulk(true);
            spin=-Root.forward*(rate*Mathf.Sign(side));
            velocity=over*(rate*high)+Root.up*(rate*wide)+Root.forward*Vector3.Dot(kick,Root.forward);
            return true;
        }

        void Bulk(bool tall)
        {
            caged=tall;
            var box=new Bounds(Spec.Shape.Center,Spec.Shape.Size);
            if(tall) foreach(var mast in Spec.Shape.Masts) box.Encapsulate(mast);
            chassis.center=box.center;
            chassis.size=box.size;
        }

        // Whatever held it up has been taken away, or the ship leans another way.
        bool Slipped(Vector3 vertical)
        {
            if(Vector3.Dot(bedded,vertical)<.999f) return true;
            foreach(var (by,at) in props)
                if(!by || !by.enabled || !by.gameObject.activeInHierarchy || (by.transform.position-at).sqrMagnitude>1e-4f) return true;
            return false;
        }

        void FeelHold()
        {
            if(!caged) Bulk(true);
            beds.Clear();
            props.Clear();
            lay=Vector3.up;
            var room=Hold.Room;
            for(int i=0;i<corners.Length;i++)
            {
                var p=Root.TransformPoint(corners[i]);
                void Wall(Vector3 normal,Vector3 at)
                {
                    float round=Skin;
                    if(i>=12)
                    {
                        // A wheel is a disc, and thin when it lies flat.
                        var w=Spec.Wheels[i-12];
                        float along=Mathf.Abs(Vector3.Dot(normal,Root.right));
                        round=w.Radius*Mathf.Sqrt(Mathf.Max(0,1-along*along))+w.Half*along;
                    }
                    if(Vector3.Dot(p-at,normal)<round+Early)
                        beds.Add(new Touch { Local=corners[i], At=at, Normal=normal, Round=round, Wheel=i>=12 && normal==Vector3.up });
                }
                Wall(Vector3.up,room.min);
                Wall(Vector3.down,room.max);
                Wall(Vector3.right,room.min);
                Wall(Vector3.left,room.max);
                Wall(Vector3.back,room.max);
                if(Ramp.Safe) Wall(Vector3.forward,room.min);
            }
            int count=Physics.OverlapBoxNonAlloc(Root.TransformPoint(chassis.center),chassis.size*.5f,around,Root.rotation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var c=around[i];
                if(c==chassis || c.transform==game.transform || Road(c) || Ramp.SupportsWheels(c) || FoamClump.Shells.Contains(c.GetEntityId()) ||
                    !HullSweep.Inside(chassis,Root.position,Root.rotation,c,out var way,out float depth)) continue;
                Lean(c,way,depth);
                props.Add((c,c.transform.position));
            }
            if(game.Mounted is { } ride && ride!=this && Meets(Root.position,Root.rotation,ride,out var off,out float deep)) Lean(ride.chassis,off,deep);
            if(game.Seat==Expedition.Station.Walking) Person(game.transform.position);
            for(int i=0;i<people;i++) Person(crewFeet[i]);
        }

        // Where the side that went in meets the other shape.
        void Lean(Collider c,Vector3 way,float depth)
        {
            var into=Quaternion.Inverse(Root.rotation)*-way;
            var half=chassis.size*.5f;
            // A side that lies flat against it touches in its middle.
            float Reach(float along,float size) => Mathf.Abs(along)<.03f ? 0 : Mathf.Sign(along)*size;
            var p=Root.TransformPoint(chassis.center+new Vector3(Reach(into.x,half.x),Reach(into.y,half.y),Reach(into.z,half.z)));
            var face=p+way*depth;
            void Add(Vector3 at) => beds.Add(new Touch { Local=Root.InverseTransformPoint(at), At=face, Normal=way });
            if(!c.enabled || c is MeshCollider { convex:false }) { Add(p); return; }
            var near=c.ClosestPoint(p);
            Add(near-way*Vector3.Dot(near-p,way));
            // Every corner that is in it as well, or it would turn further in about the first.
            for(int i=0;i<8;i++)
            {
                var corner=Root.TransformPoint(chassis.center+Vector3.Scale(half,new((i&1)*2-1,(i&2)-1,(i&4)/2-1)));
                if(Vector3.Dot(face-corner,way)>0 && (c.ClosestPoint(corner)-corner).sqrMagnitude<1e-6f) Add(corner);
            }
        }

        // It never comes down on anybody, however little room that leaves it.
        void Person(Vector3 feet)
        {
            var box=new Bounds(chassis.center,chassis.size);
            for(float y=Girth;y<Tall;y+=.5f*Girth)
            {
                var p=feet+Vector3.up*y;
                var local=Root.InverseTransformPoint(p);
                var near=box.ClosestPoint(local);
                var gap=Root.rotation*(near-local);
                float far=gap.magnitude;
                if(far>Girth+Early) continue;
                var away=far>.001f ? gap/far : Vector3.ProjectOnPlane(Root.TransformPoint(box.center)-p,Vector3.up).normalized;
                if(away==Vector3.zero) away=Vector3.up;
                beds.Add(new Touch { Local=near, At=p+away*Girth, Normal=away, Person=true });
            }
        }

        // The free floor nearest to where it lies, the way its nose points or across.
        bool StandAboard()
        {
            ObserveCrew();
            var ahead=Vector3.ProjectOnPlane(Root.forward,Vector3.up);
            if(ahead.sqrMagnitude<.01f) ahead=Vector3.ProjectOnPlane(Root.up,Vector3.up);
            var from=new Vector3(Root.position.x,Hold.Deck,Root.position.z);
            for(int ring=0;ring<=58;ring++)
                for(int k=0,n=Mathf.Max(1,4*ring);k<n;k++)
                    for(int turn=0;turn<2;turn++)
                    {
                        var p=from+Quaternion.Euler(0,360f*k/n,0)*new Vector3(0,0,ring<10 ? .1f*ring : .25f*(ring-6));
                        var r=Quaternion.LookRotation(ahead,Vector3.up)*Quaternion.Euler(0,90*turn,0);
                        if(Hold.Holds(Spec,p,r) && Free(p,r) && Place(p,r)) return true;
                    }
            return false;
        }
    }
}
