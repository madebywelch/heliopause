using System;
using UnityEngine;

namespace Heliopause
{
    // Only the cab and the bunk above it carry air. The crane hangs under
    // an open spine. Its load, the legs and the engines all stand outside.
    sealed class HeronWalls : HullWalls
    {
        // Heights in the drawing are measured from the ground under the feet.
        internal const float Deck=2.45f;
        const float Ceiling=4.8f, Bunk=5.02f, SealX=1.8f, DoorZ=9.7f;

        internal HeronWalls():base(-11.3f,11.7f) {}

        // The rear pane slopes toward the crane. The nose narrows around the helm.
        static float Rear(float y) => 6.06f+.11f-(y-2.12f)*(1.18f/3.2f);
        static float Beam(float z) => z<8.8f ? Mathf.Lerp(1.56f,1.68f,Mathf.InverseLerp(5.6f,8.8f,z)) :
            z<10.8f ? Mathf.Lerp(1.68f,1.6f,(z-8.8f)*.5f) : Mathf.Lerp(1.6f,.69f,Mathf.InverseLerp(10.8f,12.6f,z));
        static float Head(float z) => Mathf.Lerp(Ceiling,4.03f,Mathf.InverseLerp(11.1f,12.6f,z));
        static float Roof(float z) => z<7 ? Mathf.Lerp(6.85f,6.3f,Mathf.InverseLerp(5.4f,7,z)) :
            Mathf.Lerp(6.3f,5.45f,Mathf.InverseLerp(7,8.9f,z));

        // Only the ladder passes through the solid deck between the two.
        static bool Ladder(Vector3 p) => p.x is >=-.72f and <=.14f && p.z is >=7.4f and <=8.2f;

        internal override bool Outside(Vector3 feet)
        {
            float x=feet.x,y=feet.y,z=feet.z;
            if(y>Ceiling+.04f)
                return z is <5.38f or >8.25f || Mathf.Abs(x)>1.2f || y>Roof(z)+.05f || y<Bunk-.06f && !Ladder(feet);
            if(y<Deck-.2f || z<Rear(y)-.08f || z>12.6f || y>Head(z)+.04f) return true;
            if(x>0 && Mathf.Abs(z-DoorZ)<.475f && y<4.52f) return x>SealX;
            return Mathf.Abs(x)>Beam(z)+.045f;
        }

        internal override Vector3 Inside(Vector3 p,bool hatch)
        {
            if(hatch) return new(1.7f,p.y,p.z);
            if(p.y>=Ceiling && p.y<=Bunk && Ladder(p)) return p;
            float y=Mathf.Clamp(p.y,Deck,Head(p.z));
            float z=Mathf.Clamp(p.z,Rear(y),12.6f), side=Beam(z);
            var cab=new Vector3(Mathf.Clamp(p.x,-side,side),y,z);
            if(p.y<=Ceiling && p.z>=6.1f) return cab;
            float along=Mathf.Clamp(p.z,5.4f,8.22f);
            var bunk=new Vector3(Mathf.Clamp(p.x,-1.09f,1.09f),Mathf.Clamp(p.y,Bunk,Roof(along)),along);
            return (p-bunk).sqrMagnitude<(p-cab).sqrMagnitude ? bunk : cab;
        }

        internal override bool Loads(Vector3 p,Vector3 inward)
        {
            bool cab=Mathf.Abs(p.x)<2.1f && p.y is >1.9f and <5.45f && p.z>Rear(p.y)-.35f && p.z<13.2f;
            // The fore arms meet the spine at the back of the bunk, z 5.38.
            bool bunk=Mathf.Abs(p.x)<1.45f && p.z is >5.38f and <8.5f && p.y>4.8f && p.y<Roof(p.z)+.35f;
            return (cab || bunk) && Vector3.Dot(inward,(Inside(p,false)-p).normalized)>.4f;
        }

        internal override bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal)
        {
            seal=default;
            if(point.x is <1.58f or >2.15f || inward.x>-.65f || speed*-inward.x<16) return false;
            seal=point+inward*((SealX-point.x)/inward.x);
            return Mathf.Abs(Gasket(seal))<.05f;
        }

        // Negative inside the 170 mm corner round the outside of the plug.
        internal static float Gasket(Vector3 point)
        {
            float across=Mathf.Max(0,Mathf.Abs(point.z-DoorZ)-.305f);
            float up=Mathf.Max(0,Mathf.Abs(point.y-3.495f)-.855f);
            return Mathf.Sqrt(across*across+up*up)-.17f;
        }

        internal override bool Stern(Vector3 seal) => false;

        // The nose, rear pane, side glass at the crane and both portholes.
        static readonly Bounds[] frames={
            Box(0,1.85f,2.34f,4.65f,10.72f,13.05f), Box(0,1.47f,2.32f,5.04f,4.9f,6.15f),
            Box(1.44f,1.9f,3,4.44f,6.1f,7.5f), Box(.92f,1.32f,5.62f,6.18f,6.6f,7.3f)
        };

        internal override float Openings(Vector3 p)
        {
            float near=doors[0].SqrDistance(p);
            p.x=Mathf.Abs(p.x);
            foreach(var frame in frames) near=Mathf.Min(near,frame.SqrDistance(p));
            return Mathf.Sqrt(near);
        }

        internal override float Clearance(Vector3 p) => Mathf.Min((p-Inside(p,false)).magnitude-.04f,Openings(p));
        internal override float Axis(float z) => Mathf.Lerp(6.2f,3.6f,Mathf.InverseLerp(4.8f,6.9f,z));
        internal override bool Ridges => true;
        internal override float Headroom(Vector3 p) => p.y>=Bunk ? Roof(p.z)-Bunk : Head(p.z)-Deck;

        internal override bool Outer(Vector3 p,Vector3 n)
        {
            if(p.z<4.9f || Mathf.Abs(p.x)>2.1f) return true;
            var side=p-Inside(p,false);
            return side.sqrMagnitude>4e-4f && Vector3.Dot(n,side.normalized)>-.3f;
        }

        internal override Vector3 Behind(Vector3 rest,Vector3 bent)
        {
            var lining=Inside(rest,false);
            var outward=rest-lining;
            if(outward.sqrMagnitude<.004f*.004f) return rest;
            outward.Normalize();
            return bent+outward*Mathf.Max(0,.004f-Vector3.Dot(bent-lining,outward));
        }

        // The flat runs of HeronPlan.walk. No extra floor under the ladder or
        // through the lockers. The bunk is reached by climbing, not walking.
        internal override bool Floor(float x,float z,out float y)
        {
            y=Deck;
            if(x is >-1 and <.4f) return z is >7.45f and <10.6f && !(x<-.63f && z is >7.49f and <8.11f);
            if(x<.4f) return false;
            if(z is >9.02f and <10.46f) return x<1.7f && (x>.52f || z is >9.33f and <10.11f);
            // The suit closet replaces the store's cupboards.
            return z is >7.45f and <8.62f && x<.71f && (x>.56f || z<8.2f);
        }

        // Outer door, lock, store and ladder hatch.
        static readonly Bounds[] doors={
            Box(1.55f,1.95f,2.35f,4.65f,9.15f,10.25f), Box(.39f,.53f,Deck,4.54f,9.32f,10.12f),
            Box(.47f,.57f,Deck,4.46f,7.438f,8.212f), Box(-.8f,.18f,Ceiling-.05f,Bunk+.04f,7.36f,8.24f)
        };
        internal override Bounds[] Doors => doors;
        internal override Vector3 Middle(bool above) => above ? new(0,5.1f,10) : new(0,2.12f,9);
        internal override Bounds[] Drift => ShipPlan.Load("HeronPlan").Hull;

        // The rain catcher uses the first liner for the open hatch. Leave its
        // starboard face free of the other liners.
        internal override Bounds[] Dry => dry;
        static readonly Bounds[] dry={
            Box(.46f,1.7f,Deck,Ceiling,9.02f,10.46f), Box(-1.6f,.46f,Deck,Ceiling,6.1f,10.46f),
            Box(.46f,1.6f,Deck,Ceiling,6.1f,9.02f), Box(-1.42f,1.42f,Deck,4.66f,10.46f,11.65f),
            Box(-.92f,.92f,Deck,4.03f,11.65f,12.45f), Box(-1.05f,1.05f,Bunk,6.18f,5.4f,7.2f),
            Box(-1,1,Ceiling,5.7f,7.2f,8.2f)
        };

        internal override bool Encloses(string name) => name.StartsWith("Cab ",StringComparison.Ordinal) ||
            name.StartsWith("Bunk ",StringComparison.Ordinal) || name.StartsWith("Ceiling ",StringComparison.Ordinal) ||
            name is "Nose pane" or "Rear pane" or "Nose floor" or "Threshold";

        internal override void Build(Transform ship) => ship.GetComponentInChildren<KestrelModel>(true).Rig.Solidify(ship,default);
    }
}
