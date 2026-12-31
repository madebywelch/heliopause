using System;
using UnityEngine;

namespace Heliopause
{
    // The surfaces of one ship that keep the air in and that people walk on, in
    // ship axes. Nothing here may touch a Unity object except Build, because the
    // plating asks from its workers.
    internal abstract class HullWalls
    {
        // Frames that can break stand between these stations. Beyond them the
        // keel and crown run out into fairings.
        internal readonly float Aft,Fore;
        protected HullWalls(float aft,float fore)
        {
            Aft=aft;
            Fore=fore;
        }

        internal abstract bool Outside(Vector3 feet);
        // The place on the lining behind a point on the skin or the hatch.
        internal abstract Vector3 Inside(Vector3 point,bool hatch=false);
        // Whether a blow along inward lands on the pressure vessel at all.
        internal abstract bool Loads(Vector3 point,Vector3 inward);
        // Whether it tears a door gasket. A gate that is not shut has none.
        internal abstract bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal);
        // Whether a torn gasket is that of the stern ramp and not the side door's.
        internal abstract bool Stern(Vector3 seal);
        // How far the skin can move before metal shows in a room.
        internal abstract float Clearance(Vector3 point);
        // Distance to the hatch and the glazing, which hold their shape.
        internal abstract float Openings(Vector3 point);
        // Height of the line that a broken frame folds round. Its folds stand
        // proud of the ship, so this has to run through the rooms.
        internal virtual float Axis(float z) => .9f;
        // Puts a point of the bent skin back behind the lining, if it came through.
        internal virtual Vector3 Behind(Vector3 rest,Vector3 bent) => bent;
        // The deck that people walk on, where it is flat.
        internal abstract bool Floor(float x,float z,out float y);
        // Doorways inside and out. The walls round them never bend.
        internal abstract Bounds[] Doors { get; }
        // Whether a point of the skin is on a side door that can tear, with the door shut,
        // and the inner face of the door behind it.
        internal virtual bool OnLeaf(Vector3 p) => false;
        internal Vector3 LeafInside(Vector3 p) => p+(Inside(p)-p).normalized*.10f;
        // Whether a broken frame leaves a ridge in the lining. Kestrel's splits.
        internal virtual bool Ridges => false;
        // From the floor to the ceiling of the room behind a spot on its lining.
        internal virtual float Headroom(Vector3 lining) => Inside(new(lining.x,9,lining.z)).y-Inside(new(lining.x,-9,lining.z)).y;
        // Whether a sheet of the shell with this normal is a plate of the skin.
        internal virtual bool Outer(Vector3 point,Vector3 normal) => true;
        // Colliders for walking, in and out.
        internal abstract void Build(Transform ship);

        // For a hull with a plan only. The outside as a drifting suit and its line
        // meet it, what the skin adds to the solids of the plan, the rooms that rain
        // must not enter with the lock first and the hold second, and roofs that no
        // solid stands for.
        internal virtual Bounds[] Drift => Array.Empty<Bounds>();
        internal virtual ReadOnlySpan<Bounds> Plates => default;
        internal virtual Bounds[] Dry => Array.Empty<Bounds>();
        internal virtual Bounds[] Roofs => Array.Empty<Bounds>();
        // Rooms between two bulkheads that are open below or above, out to
        // the middle of the plates. Earth can stand in each opening, but not in the room.
        internal virtual Bounds[] Yards => Array.Empty<Bounds>();
        // Whether a solid of the plan stands between a room and the rain.
        internal virtual bool Encloses(string solid) => false;
        // Where a blow without a place lands, from above or from below.
        internal virtual Vector3 Middle(bool above) => above ? new(0,3.2f,1) : new(0,-.35f,1);

        private protected static Bounds Box(float left,float right,float bottom,float top,float aft,float fore) =>
            new(new((left+right)*.5f,(bottom+top)*.5f,(aft+fore)*.5f),new(right-left,top-bottom,fore-aft));

        // The sheets of a wall stop one behind the other, in the order they were built.
        // On one plane their primed backs and painted fronts would show through each other.
        private protected static Vector3 Stacked(Bounds[] linings,Vector3 rest,Vector3 bent)
        {
            foreach(var lining in linings)
            {
                var room=lining;
                room.Expand(.04f);
                // What was built into the lining stays there.
                if(room.Contains(rest))
                {
                    if(room.Contains(bent)) return rest;
                    continue;
                }
                float away=Mathf.Max(Mathf.Max(room.min.x-rest.x,rest.x-room.max.x),Mathf.Max(room.min.y-rest.y,rest.y-room.max.y));
                float stop=away>0 ? Mathf.Min(away,.004f+.25f*away) : .004f;
                room.Expand(new Vector3(2*stop,2*stop,0));
                if(!room.Contains(bent)) continue;
                Vector3 low=bent-room.min, high=room.max-bent;
                float side=Mathf.Min(low.x,high.x), flat=Mathf.Min(low.y,high.y);
                if(side<flat) bent.x=low.x<high.x ? room.min.x : room.max.x;
                else bent.y=low.y<high.y ? room.min.y : room.max.y;
            }
            return bent;
        }

        // Distance of a point from the edge of a gasket, as (across, up).
        private protected static float Rim(float across,float up,float half,float height)
        {
            float a=Mathf.Abs(across)-half, b=Mathf.Abs(up-.5f*height)-.5f*height;
            return a>0 && b>0 ? Mathf.Sqrt(a*a+b*b) : Mathf.Abs(Mathf.Max(a,b));
        }
    }

    sealed class KestrelWalls : HullWalls
    {
        internal KestrelWalls():base(-11.6f,11.4f) {}

        internal override bool Outside(Vector3 feet) => KestrelWalk.Outside(feet);
        internal override Vector3 Inside(Vector3 point,bool hatch) => KestrelLiner.Inside(point,hatch);
        internal override bool Loads(Vector3 point,Vector3 inward) => KestrelLiner.Loads(point,inward);
        internal override bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal) =>
            KestrelLiner.Seal(point,inward,speed,out seal);
        internal override bool Stern(Vector3 seal) => false;
        internal override float Clearance(Vector3 point) => KestrelLiner.Clearance(point);
        internal override float Openings(Vector3 point) => KestrelLiner.Openings(point);
        internal override bool Floor(float x,float z,out float y)
        {
            y=.02f;
            return z>-9.2f && z<11.4f && Mathf.Abs(x)<Mathf.Abs(Inside(new(x<0 ? -9 : 9,1,z),false).x)-.05f;
        }
        // Engine room, washroom, lounge arch and the hold's door.
        static readonly Bounds[] doors={ Box(-.85f,.85f,0,2.1f,-5.5f,-5.3f), Box(-1.27f,-1.03f,0,2.1f,-3.95f,-2.68f), Box(-.72f,.72f,0,2.1f,-1.45f,-1.18f), Box(-.85f,.85f,0,2.1f,-9.7f,-9.3f) };
        internal override Bounds[] Doors => doors;
        internal override void Build(Transform ship) => KestrelWalk.Build(ship);
    }
}
