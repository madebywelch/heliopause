using System;
using UnityEngine;

namespace Heliopause
{
    // How one class of ship stands. Travel is metres that a shoe sinks below
    // its parked place, less than zero when the strut is driven in.
    internal abstract class Undercarriage
    {
        // Height of the ball joint above the sole.
        internal abstract float Ankle {get;}
        internal abstract float LoadedStop {get;}
        internal abstract float UnloadedTravel {get;}
        // Soles under the empty ship at rest, port and starboard, fore and aft.
        internal abstract Vector3[] Feet {get;}
        internal abstract Vector3 Socket(int i);
        // The long axis of a shoe.
        internal abstract Vector3 Toe(int i);
        // Kilograms on one shoe. The gas in the strut weighs the ship, so the
        // stroke that everybody sees is enough to know the load.
        internal float Load(ShipType ship,float travel) => .25f*ship.ParkedKg*
            Mathf.Min(2.5f,LandingSupport.Gas.Of(this).Load(UnloadedTravel-travel));
        // Height under the soles without which the legs cannot fold.
        internal virtual float Room => 0;
        internal abstract GearLeg Build(KestrelModel model,int i);
        // Travel at which the shoe meets the ground, and the ground's slope there.
        internal abstract float GroundLimit(int i,ref RaycastHit[] hits,out Vector3 normal,Transform frame=null);
    }

    internal abstract class GearLeg : IDisposable
    {
        // What shears off with the leg. The shoe comes first.
        internal Transform[] Parts {get;private protected set;}
        // These live meshes replace the exported parts that CrewDisplay hides.
        internal virtual void Hide(Action<Transform> hide)
        {
            foreach(var part in Parts) hide(part);
        }
        internal abstract void Solid(bool active);
        // Whether it may fold now. Otherwise the gear waits, down.
        internal virtual bool Free => true;
        // Middle of the underside while the leg is down.
        internal abstract Footprints.Sole Underside(float travel,Vector3 normal);
        // The drawn shoe stands in its own dent, sunk metres deep.
        internal abstract void Pose(float travel,float fold,Vector3 normal,float sunk=0);
        public abstract void Dispose();

        internal void Deploy(bool present)
        {
            foreach(var part in Parts) part.gameObject.SetActive(present);
        }
    }

    // Kestrel's raked struts, which Sounder stands on too.
    sealed class CutterGear : Undercarriage
    {
        internal override float Ankle => KestrelGear.Ankle;
        internal override float LoadedStop => -.257f;
        internal override float UnloadedTravel => .129f;
        internal override Vector3[] Feet => KestrelGear.Feet;
        internal override Vector3 Socket(int i) => KestrelGear.Socket(i);
        internal override Vector3 Toe(int i) => KestrelGear.Toe(i);
        internal override GearLeg Build(KestrelModel model,int i) => new KestrelGear(model,i);
        internal override float GroundLimit(int i,ref RaycastHit[] hits,out Vector3 normal,Transform frame) =>
            KestrelGear.GroundLimit(i,ref hits,out normal,frame);
    }
}
