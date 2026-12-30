using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Root is the contact plane found by the collision solver. The chassis
    // rides above it on its springs, and anything bolted down belongs to Body.
    internal abstract class VehicleModel : IDisposable
    {
        internal readonly VehicleSpec Spec;
        SnowCoat coat;
        internal SnowCoat Coat => coat??=new SnowCoat(Root,true);
        internal VehicleSprings Springs { get; }
        public Transform Root { get; protected set; }
        internal Transform Body { get; private protected set; }
        // Whatever the driver turns. The instruments and gloves follow it.
        internal Transform Fork { get; private protected set; }
        // What the instruments are bolted to.
        internal virtual Transform Console => Fork;
        // Where a boot stands on something that moves, port then starboard.
        internal virtual Transform Pedal(int side) => null;
        internal readonly Transform[] Mounts;
        // The swivel on the bottles that feeds a suit.
        internal Transform AirPort { get; private protected set; }
        private protected TrikeService service;
        internal VehicleHold Hold { get; private set; }=VehicleHold.Hauler;
        // Every kind is built the same. The ship it belongs to says where its line hangs.
        internal void Bind(VehicleHold hold)
        {
            Hold=hold??VehicleHold.Hauler;
            service.Hang(Hold.Outlet(Spec),Hold.Posts,end=>Hold.Outlet(Spec,end));
        }
        // What the rain lands on.
        internal abstract TrikeRelief Relief { get; }

        protected VehicleModel(VehicleSpec spec,VehicleSprings springs)
        {
            Spec=spec;
            Springs=springs;
            Mounts=new Transform[spec.Cargo.Length];
        }

        internal static VehicleModel Build(VehicleKind kind,Transform parent) =>
            kind==VehicleKind.Drover ? new DroverModel(parent) : new TrikeModel(parent);

        internal BoxCollider Contact()
        {
            var chassis=Root.gameObject.AddComponent<BoxCollider>();
            chassis.center=Spec.Shape.Center;
            chassis.size=Spec.Shape.Size;
            return chassis;
        }

        // The reel stays on the wall of the hold when the vehicle is elsewhere.
        internal void Visible(bool visible,bool here=true)
        {
            if(Root && Root.gameObject.activeSelf!=(visible && here)) Root.gameObject.SetActive(visible && here);
            service.Visible(visible);
        }

        // Advance the springs over a new contact plane, in the ship's frame. The
        // drawn ramp hangs below the solid one, and the wheels go down with it.
        internal void Suspend(Vector3 up,float gravity,Vector3 rampTip,Vector4 bed,float dt,SternGate ramp=null)
        {
            if(ramp!=null)
                for(int i=0;i<Spec.Wheels.Length;i++) bed[i]-=ramp.Drop(Root.localPosition+Root.localRotation*new Vector3(Spec.Wheels[i].X,0,Spec.Wheels[i].Z));
            Springs.Track(Root.localPosition,Root.localRotation,up,gravity,Vehicle.Soil(Hold,Spec,Root.localPosition,Root.localRotation,rampTip),bed,dt);
        }

        // Hang the model on the springs, once per frame.
        internal abstract void Pose();
        public abstract void Drive(float steerDegrees,float travelMetres,float speed=0);
        public abstract void SetPower(bool powered,bool headlamp);
        internal abstract Light Beam { get; }
        // Wet contacts dim every lamp together.
        internal abstract void Falter(float share);
        internal void Service(bool connected) => service.Show(connected);
        // What the driver's feet ask for, and a case locked down or let go.
        internal virtual void Press(float throttle,bool brake,float dt) {}
        internal virtual void Secure(int slot,bool loaded,bool bridge=false) {}
        // The driver sits down and straps in, or leaves the belt open.
        internal virtual void Buckle(bool worn) {}
        // What this vehicle adds to a rider's suit.
        internal virtual void Dress(Transform spine) {}
        public abstract void Dispose();

        private protected void Settle() => Body.SetLocalPositionAndRotation(new(0,Springs.Heave,0),
            Quaternion.Euler(-Springs.Pitch*Mathf.Rad2Deg,0,Springs.Roll*Mathf.Rad2Deg));

        private protected static Transform Node(Transform parent,string name,Vector3 position)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition=position;
            return t;
        }

        private protected static Material Lens(string name,Color color)
        {
            var m=new Material(FreightCase.Palette[FreightCase.Ink]){name=name};
            m.SetColor("_BaseColor",color);
            m.SetFloat("_Smoothness",.75f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",Color.black);
            return m;
        }

        internal static void Release(Object item)
        {
            if(!item) return;
            if(Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
