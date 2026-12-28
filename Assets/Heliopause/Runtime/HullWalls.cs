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
        // Whether a sheet of the shell with this normal is a plate of the skin.
        internal virtual bool Outer(Vector3 point,Vector3 normal) => true;
        // Colliders for walking, in and out.
        internal abstract void Build(Transform ship);
    }

    // Kestrel's accommodation, closed by its transom or by the freight stern.
    sealed class KestrelWalls : HullWalls
    {
        readonly bool stern;
        internal KestrelWalls(bool stern):base(stern ? -16.4f : -11.6f,11.4f) => this.stern=stern;

        internal override bool Outside(Vector3 feet) => KestrelWalk.Outside(feet,stern);
        internal override Vector3 Inside(Vector3 point,bool hatch) => KestrelLiner.Inside(point,hatch,stern);
        internal override bool Loads(Vector3 point,Vector3 inward) => KestrelLiner.Loads(point,inward,stern);
        internal override bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal) =>
            stern && gateShut && KestrelLiner.SternSeal(point,inward,speed,out seal) || KestrelLiner.Seal(point,inward,speed,out seal);
        internal override bool Stern(Vector3 seal) => seal.z<-17;
        internal override float Clearance(Vector3 point) => KestrelLiner.Clearance(point,stern);
        internal override float Openings(Vector3 point) => KestrelLiner.Openings(point);
        // The hold has a double wall. Its inner sheet shows between the ribs and is
        // no plate: torn, it would curl through the deck and the door frame.
        internal override bool Outer(Vector3 p,Vector3 n)
        {
            if(!stern || p.z>=-9.35f || n.z<-.7f) return true;
            var beside=p-KestrelLiner.Inside(p,false,true);
            beside.z=0;
            return beside.sqrMagnitude>4e-4f && Vector3.Dot(n,beside.normalized)>-.3f;
        }
        internal override void Build(Transform ship) => KestrelWalk.Build(ship,stern);
    }
}
