using System;
using UnityEngine;

namespace Heliopause
{
    // The driller's lower deck holds the open drill room, the lock and the workshop.
    // Steps climb from the workshop into the cab and on to the loft over the lock.
    // Everything aft of the drill room is machinery and carries no air.
    sealed class DrillerWalls : HullWalls
    {
        // The crew door's seal, the drill room's ends, and where the house begins.
        const float Plug=2.575f, Side=2.45f, Tail=.12f, Pool=4.14f, House=4.66f, Step=6.7f, Nose=10.9f;
        const float Low=2.18f, Raised=1.28f, Loft=2.28f, Overhead=3.72f, Beam=1.88f;

        internal DrillerWalls():base(-9,9.5f) {}

        internal override bool Outside(Vector3 feet)
        {
            float x=feet.x, y=feet.y, z=feet.z;
            // The doorway is as deep as the wall. Its plug seals the outer face.
            bool below=y is >-.25f and <2.2f && z is >Tail and <6.8f && x>-2.55f && x<(z is >4.55f and <5.55f ? Plug : 2.55f);
            bool above=Mathf.Abs(x)<2 && y<3.75f && z>House-.05f && z<Nose && y>(z>6.9f ? 1 : -.25f);
            return !below && !above;
        }

        internal override Vector3 Inside(Vector3 p,bool hatch)
        {
            if(hatch) return new(Side,p.y,p.z);
            if(p.z<Pool) return new(Mathf.Clamp(p.x,-Side,Side),Mathf.Clamp(p.y,.2f,Low),Mathf.Max(p.z,.2f));
            if(p.z>Step || p.y>Loft-.05f)
                return new(Mathf.Clamp(p.x,-Beam,Beam),Mathf.Clamp(p.y,p.z>Step ? Raised+.02f : Loft+.02f,Overhead),Mathf.Clamp(p.z,House+.08f,10.7f));
            return new(Mathf.Clamp(p.x,-Side,Side),Mathf.Clamp(p.y,.02f,Low),p.z);
        }

        internal override bool Loads(Vector3 p,Vector3 inward)
        {
            // The drill room has no air to lose.
            bool lower=p.z is >4 and <7 && Mathf.Abs(p.x)<2.85f && p.y is >-.5f and <2.6f;
            bool upper=p.z is >4.45f and <11.5f && Mathf.Abs(p.x)<2.25f && p.y is >.9f and <4.3f;
            return (lower || upper) && Vector3.Dot(inward,(Inside(p,false)-p).normalized)>.4f;
        }

        internal override bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal)
        {
            seal=default;
            if(point.x is <2.4f or >3.05f || inward.x>-.65f || speed*-inward.x<16) return false;
            seal=point+inward*((Plug-point.x)/inward.x);
            return Rim(seal.z-5.05f,seal.y-.012f,.5f,2.143f)<.05f;
        }

        internal override bool Stern(Vector3 seal) => false;

        // The backs of the linings of drill room, lower rooms and house.
        static readonly Bounds[] linings={
            Box(-2.5f,2.5f,.05f,2.24f,Tail,Pool), Box(-2.52f,2.52f,-.08f,2.21f,Pool,6.75f), Box(-1.94f,1.94f,1.2f,3.78f,House,9.4f), Box(-1.7f,1.7f,1.2f,3.4f,9.4f,10.7f)
        };

        internal override float Clearance(Vector3 p)
        {
            float free=(p-Inside(p,false)).magnitude-.08f;
            foreach(var lining in linings) free=Mathf.Min(free,Mathf.Sqrt(lining.SqrDistance(p)));
            return Mathf.Min(free,Openings(p));
        }

        // Crew door, canopy, the windows of cab, loft and workshop, and the open
        // sides of the drill room. Glass and frames hold their shape.
        static readonly Bounds[] frames={
            Box(-2.05f,2.05f,1.25f,3.45f,9.15f,11.35f), Box(1.75f,2.1f,2.1f,3.35f,5.2f,9.15f), Box(-.85f,.85f,2.3f,3.55f,4.55f,4.8f),
            Box(2.45f,2.65f,.9f,1.9f,4.6f,5.4f), Box(1.8f,2.7f,.05f,2.2f,1.35f,3.35f)
        };
        static readonly Bounds hatch=Box(2.1f,2.9f,-.1f,2.25f,4.4f,5.7f);

        internal override float Openings(Vector3 p)
        {
            float near=hatch.SqrDistance(p);
            var side=new Vector3(Mathf.Abs(p.x),p.y,p.z);
            foreach(var pane in frames) near=Mathf.Min(near,pane.SqrDistance(side));
            return Mathf.Sqrt(near);
        }

        // Through the lower rooms and the drill room, and forward through the cab.
        internal override float Axis(float z) => Mathf.Lerp(1.05f,2.45f,Mathf.InverseLerp(Step-.6f,Step+.6f,z));
        internal override bool Ridges => true;

        // The bow and the waist have an inner sheet round the rooms, which is no plate.
        internal override bool Outer(Vector3 p,Vector3 n)
        {
            if(p.z<Tail) return true;
            var beside=p-Inside(p,false);
            return beside.sqrMagnitude>4e-4f && Vector3.Dot(n,beside.normalized)>-.3f;
        }

        internal override Vector3 Behind(Vector3 rest,Vector3 bent)
        {
            foreach(var lining in linings)
            {
                var room=lining;
                room.Expand(.04f);
                if(!room.Contains(bent)) continue;
                // Frames, the floor of the loft and the walls between rooms stand in it.
                if(room.Contains(rest)) return rest;
                Vector3 low=bent-room.min, high=room.max-bent;
                float side=Mathf.Min(low.x,high.x), flat=Mathf.Min(low.y,high.y);
                if(side<flat) bent.x=low.x<high.x ? room.min.x-.004f : room.max.x+.004f;
                else bent.y=low.y<high.y ? room.min.y-.004f : room.max.y+.004f;
            }
            return bent;
        }

        // The loft lies over lock and workshop, so neither reaches from keel to roof.
        internal override float Headroom(Vector3 lining) => lining.z is >Pool and <=Step ? lining.y<Loft-.1f ? Low : Overhead-Loft : base.Headroom(lining);

        // Without the hole of the drill, the narrow bays beside it and the steps.
        internal override bool Floor(float x,float z,out float y)
        {
            float side=Mathf.Abs(x);
            // One step down before the door to the lock.
            y=z<Pool ? x is >1.18f and <2.1f && z>3.56f ? .05f : .18f : z<Step ? 0 : Raised;
            return z<Pool ? z is >.3f and <4 && side<(z is >1.05f and <3.65f ? 1.8f : 2.35f) && !(side<.85f && z is >1.45f and <3.2f) :
                z<Step ? z is >4.25f and <6.6f && side<2.4f && !(x<-1 && z>5.2f) :
                z is >6.95f and <10.3f && side<(z<9.55f ? 1.82f : 1.45f);
        }

        // Drill room, workshop and washroom, the steps up to the cab and to the loft.
        static readonly Bounds[] doors={
            Box(1.24f,2.04f,.05f,2.155f,4.02f,4.26f), Box(.22f,.42f,0,2.155f,4.48f,5.36f), Box(.74f,1.46f,Raised,3.46f,7.74f,7.92f),
            Box(-1.88f,-1,0,Raised,5.24f,7.22f), Box(-.64f,.26f,Raised,Loft,5.72f,7.2f)
        };
        internal override Bounds[] Doors => doors;

        internal override Vector3 Middle(bool above) => above ? new(0,3.85f,7.8f) : new(0,-.3f,-2.85f);

        // Her sweep follows the skin closely enough for a line.
        internal override Bounds[] Drift => ShipPlan.Load("TurnstonePlan").Hull;

        internal override Bounds[] Dry => dry;
        static readonly Bounds[] dry={
            Box(-2.48f,2.48f,0,2.18f,4.18f,6.66f), Box(-1.84f,1.84f,.18f,2.26f,.2f,4.1f), Box(-1.85f,1.85f,2.25f,3.7f,4.8f,6.75f), Box(-1.85f,1.85f,1.28f,3.7f,6.75f,9.6f),
            Box(-1.5f,1.5f,1.3f,3.1f,9.6f,10.7f)
        };

        // The drill room: both sides, the well below the drill and, above the slats, the gap
        // between the decks.
        internal override Bounds[] Yards => yards;
        static readonly Bounds[] yards={ Box(-2.63f,2.63f,.06f,2.36f,.16f,4.14f) };

        // The slats close the roof between the two decks once the tower is down.
        internal override Bounds[] Roofs => roofs;
        // The shoulders of lock, workshop and cab lean, and under the bays of the drill
        // room there is no floor. Without these the ground stood in all of them.
        static readonly Bounds[] roofs={
            Box(-1.4f,1.4f,2.2f,2.3f,.15f,4.75f), Box(-2.55f,2.55f,2.18f,2.24f,4.14f,6.75f), Box(-1.9f,1.9f,2.9f,3.3f,4.7f,9.5f), Box(-2.55f,2.55f,.04f,.18f,.16f,4.14f)
        };

        internal override bool Encloses(string name)
        {
            foreach(string part in new[]{ "Drill room","Lower floor","Cab floor","Loft floor","Deck port","Deck starboard","House ","Canopy ","Cabin overhead" })
                if(name.StartsWith(part,StringComparison.Ordinal)) return true;
            return false;
        }

        internal override void Build(Transform ship) => ship.GetComponentInChildren<KestrelModel>(true).Rig.Solidify(ship,default);
    }
}
