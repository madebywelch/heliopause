using UnityEngine;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // A vehicle on the crane of the hauler. Four straps on its frame meet over its
    // balance in a ring that the hook takes. It never enters the manifest: it is the
    // same vehicle all the time, and only what moves it changes.
    public sealed partial class ShipCargo
    {
        // Closer to its wheels' ground than this it begins to lean with the slope.
        const float Lead=.04f;
        internal Vehicle Hanging { get; private set; }
        // Where it would stand if it came straight down, and whether it can.
        internal Pose Rest { get; private set; }
        internal bool Rests { get; private set; }
        Vector3 slip;
        Stamp? webbing;
        Transform straps;

        // The vehicle that the hook would find here, and its ring. Touching asks for one within reach.
        internal Vehicle Lift(Vector3 hook,bool touching,out Pose ring)
        {
            Vehicle found=null;
            ring=default;
            if(crane==null || Hanging!=null || game?.Crew?.Active==true) return null;
            float near=Expedition.CraneReach*Expedition.CraneReach;
            foreach(var vehicle in game.Vehicles)
            {
                if(!vehicle.Liftable) continue;
                var at=vehicle.Root.TransformPoint(vehicle.Spec.Ring);
                float up=hook.y-at.y, off=new Vector2(hook.x-at.x,hook.z-at.z).sqrMagnitude;
                if(off>=near || up<-.16f || touching && up>.16f) continue;
                (near,found,ring)=(off,vehicle,new Pose(at,vehicle.Root.rotation));
            }
            return found;
        }

        internal bool Hook(Vehicle vehicle)
        {
            if(vehicle?.Liftable!=true || crane==null || Hanging!=null || game.Freight?.Hoisted!=null) return false;
            vehicle.Hook();
            var ahead=vehicle.Root.forward;
            float turn=Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg;
            Hanging=vehicle;
            crane.Take(turn);
            crane.Carried=vehicle.Spec;
            crane.Load=vehicle.Kilograms+vehicle.FreightKg;
            crane.Tilt=vehicle.Root.rotation*Quaternion.Inverse(Quaternion.Euler(0,turn,0));
            slip=vehicle.Root.position-crane.Case().position;
            straps=(webbing??=Webbing(vehicle.Spec.Ring)).Instance(vehicle.Frame.Body);
            Look(0);
            return true;
        }

        internal bool SetDown() => Hanging!=null && Rests && Hanging.Place(Rest.position,Rest.rotation);

        // It stands somewhere again, whoever has put it there.
        internal void Unhook(Vehicle vehicle)
        {
            if(vehicle==null || Hanging!=vehicle) return;
            Hanging=null;
            if(straps) Object.Destroy(straps.gameObject);
            if(crane==null) return;
            crane.Carried=null;
            crane.Floor=null;
            crane.Tilt=Quaternion.identity;
            crane.Load=0;
        }

        // What lies below it. Over a slope the first wheel to touch turns it until all of them stand.
        void Look(float dt)
        {
            var at=crane.Case().position;
            var level=Quaternion.Euler(0,crane.Pose.Turn,0);
            Rests=Hanging.Lands(at,level,out var rest,out bool ground);
            if(!ground) rest.position.y=Mathf.Min(at.y,0);
            Rest=rest;
            float gap=at.y-rest.position.y;
            crane.Floor=ground ? crane.Pose.Drop+gap : null;
            var lean=Quaternion.identity;
            if(ground)
            {
                var slope=rest.rotation*Quaternion.Inverse(level);
                float rise=Hanging.Spec.HalfBase*Mathf.Tan(Quaternion.Angle(Quaternion.identity,slope)*Mathf.Deg2Rad);
                lean=Quaternion.Slerp(lean,slope,rise<.005f ? 1 : 1-(gap-Lead)/rise);
            }
            if(dt>0) crane.Tilt=Quaternion.Slerp(crane.Tilt,lean,1-Mathf.Exp(-12*dt));
        }

        void Swing(float dt)
        {
            var on=crane.Case();
            slip*=Mathf.Exp(-9*dt);
            Hanging.Root.SetPositionAndRotation(on.position+slip,on.rotation);
        }

        // From the ring to the head of the frame and to the rack. Millimetres.
        static Stamp Webbing(Vector3 ring)
        {
            var c=new FreightCasting();
            var top=ring*1000;
            var upright=Quaternion.Euler(-90,0,0);
            var across=Quaternion.Euler(0,90,0);
            for(int s=-1;s<=1;s+=2) c.Body(Steel,top+new Vector3(s*27,-26,0),12,12,64,6,2,upright);
            for(int s=0;s<2;s++) c.Body(Steel,top+new Vector3(0,s*-58+3,0),12,12,64,6,2,across);
            foreach(var foot in new[]{ new Vector3(-105,800,400),new Vector3(105,800,400),new Vector3(-150,716,-600),new Vector3(150,716,-600) })
            {
                var from=top+new Vector3(foot.x*.12f,-55,0);
                var way=foot-from;
                c.Body(Boot,(from+foot)*.5f,34,4,way.magnitude,2,.8f,Quaternion.LookRotation(way,Vector3.up));
                c.Body(Steel,foot,44,14,40,4,1.5f);
            }
            return new Stamp("Lifting straps",c);
        }
    }

    public abstract partial class Vehicle
    {
        internal bool Hung => game.Cargo.Hanging==this;
        internal bool Liftable => Spec.Ring!=default && Available && !Riding && !Loose && !InAir && !Hung && Mathf.Abs(speed)<.05f;

        internal void Hook()
        {
            DisconnectService();
            Fetch();
            speed=0;
            skid=Vector3.zero;
        }

        // Where all wheels would stand straight below a point, and whether there is room.
        internal bool Lands(Vector3 p,Quaternion level,out Pose at,out bool ground)
        {
            Physics.SyncTransforms();
            contact.Reset();
            // The roof and whatever else is over it carries nothing.
            ceiling=.3f;
            ground=SeatWheels(p,level,.01f,out var seat,out var turn,3.2f);
            ceiling=float.PositiveInfinity;
            at=ground ? new Pose(seat,turn) : new Pose(p,level);
            return ground && !Obstructed(seat,turn,out _);
        }

        // Where a save stands it while it hangs: on the deck below it, or else on the nearest free one.
        internal Pose? Shelf
        {
            get
            {
                if(Lands(Root.position,Quaternion.Euler(0,Root.eulerAngles.y,0),out var below,out _) && Hold.Holds(Spec,below.position,below.rotation)) return below;
                foreach(var berth in Berths())
                    if(Hold.Holds(Spec,berth.position,berth.rotation) && !Obstructed(berth.position,berth.rotation,out _)) return berth;
                return null;
            }
        }
    }
}
