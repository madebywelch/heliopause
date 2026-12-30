using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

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
        internal bool Crowded { get; private set; }
        Vector3 slip;
        LiftingStraps straps;

        // Where the hook is that a guest sees on the deck of that ship.
        internal Vector3? HookOf(int ship) => Crane!=null && game.CraneShip==ship ? Crane.Hook : null;

        internal struct LiftSearch
        {
            internal Vector3 Hook;
            internal bool Touching;
            internal float Near;
            internal Pose Ring;
            internal VehicleSpec Spec;
            internal int Serial;

            internal void Offer(int serial,VehicleSpec spec,Vector3 position,Quaternion rotation,Vector3 ring)
            {
                var at=position+rotation*ring;
                float up=Hook.y-at.y, off=new Vector2(Hook.x-at.x,Hook.z-at.z).sqrMagnitude;
                if(off>=Near || up<-.16f || Touching && up>.16f) return;
                (Near,Serial,Spec,Ring)=(off,serial,spec,new Pose(at,rotation));
            }
        }

        internal LiftSearch? Lift(Vector3 hook,bool touching,out Pose ring)
        {
            ring=default;
            if(Crane is not DrayCrane crane || crane.Carried!=null || game==null) return null;
            var search=new LiftSearch { Hook=hook,Touching=touching,Near=Expedition.CraneReach*Expedition.CraneReach };
            if(game.Crew?.Visiting==true) game.Crew.Get<CrewTrikes>().Offer(game.CraneShip,ref search);
            else foreach(var v in game.Vehicles)
                if(v.Liftable) search.Offer(v.Serial,v.Spec,v.Root.position,v.Root.rotation,v.Ring);
            if(shown.Where is SolarPallet.Place.Ramp or SolarPallet.Place.Deck)
                search.Offer(ArraySerial,ArrayLift,shown.Foot,shown.Pose.rotation,ArrayLift.Ring);
            ring=search.Ring;
            return search.Spec==null ? null : search;
        }

        internal bool Hoist(int serial,bool lift)
        {
            if(Crane is not DrayCrane crane) return false;
            if(game.Crew?.Visiting==true) return game.Crew.RequestHoist(serial,lift);
            if(serial==ArraySerial) return ArrayHoist(crane,lift);
            if(!lift)
            {
                if(Hanging?.Serial!=serial) return false;
                Look(0);
                return crane.Case().position.y-Rest.position.y<.06f && SetDown();
            }
            if(Lift(crane.Hook,true,out _)?.Serial!=serial) return false;
            foreach(var v in game.Vehicles) if(v.Serial==serial) return Hook(v);
            return false;
        }

        Transform guestLoad;
        internal int HangingSerial => LiftingArray ? ArraySerial : Hanging!=null ? Hanging.Serial : guestSerial;
        int guestSerial=-1;

        void MirrorLoad(int peer)
        {
            if(Crane is not DrayCrane crane) return;
            var crew=game.Crew;
            if(crew?.Visiting==true && crew.Get<CrewTrikes>().Hanging(peer,out var pose,out var root,out var ring,out float kg))
            {
                if(guestLoad!=root) crane.Take(pose.Rotation.eulerAngles.y);
                (guestLoad,guestSerial)=(root,pose.Serial);
                crane.Carried=VehicleSpec.Of(pose.Kind);
                crane.Ring=ring;
                crane.Load=kg;
                crew.Get<CrewCrane>().Landing(peer,guestSerial,crane,out var rest,out bool fits,out bool crowded);
                (Rest,Rests,Crowded)=(rest,fits,crowded);
            }
            else if(guestSerial>=0)
            {
                (guestLoad,guestSerial)=(null,-1);
                crane.Carried=null;
                crane.Floor=null;
            }
        }

        internal bool Hook(Vehicle vehicle)
        {
            if(vehicle?.Liftable!=true || Crane is not DrayCrane crane || crane.Carried!=null || Hanging!=null || game.Freight?.Hoisted!=null) return false;
            vehicle.Hook();
            var ahead=vehicle.Root.forward;
            float turn=Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg;
            Hanging=vehicle;
            crane.Take(turn);
            crane.Carried=vehicle.Spec;
            crane.Ring=vehicle.Ring;
            crane.Load=vehicle.Kilograms+vehicle.FreightKg;
            crane.Tilt=vehicle.Root.rotation*Quaternion.Inverse(Quaternion.Euler(0,turn,0));
            slip=vehicle.Root.position-crane.Case().position;
            straps=new LiftingStraps(vehicle.Spec,crane.Ring,vehicle.Frame.Body);
            Look(0);
            return true;
        }

        internal bool SetDown() => Hanging!=null && Rests && Hanging.Place(Rest.position,Rest.rotation);

        // It stands somewhere again, whoever has put it there.
        internal void Unhook(Vehicle vehicle)
        {
            if(vehicle==null || Hanging!=vehicle) return;
            Hanging=null;
            straps?.Dispose();
            straps=null;
            if(Crane is not DrayCrane crane) return;
            crane.Carried=null;
            crane.Floor=null;
            crane.Tilt=Quaternion.identity;
            crane.Load=0;
        }

        // What lies below it. Over a slope the first wheel to touch turns it until all of them stand.
        void Look(float dt)
        {
            var crane=(DrayCrane)Crane;
            Hanging.Watch();
            var at=crane.Case().position;
            var level=Quaternion.Euler(0,crane.Pose.Turn,0);
            Rests=Hanging.Lands(at,level,out var rest,out bool ground);
            if(!ground) rest.position.y=Mathf.Min(at.y,0);
            Rest=rest;
            float gap=at.y-rest.position.y;
            crane.Floor=ground ? crane.Pose.Drop+gap-Hanging.Droop : null;
            // It does not come down on a friend.
            Crowded=Hanging.Beside(at,level) || !game.Craning && game.Crew?.Active==true &&
                Vehicle.SuitGap(Hanging.Spec,Quaternion.Inverse(level)*(game.transform.position-at))<0;
            if(Crowded) (Rests,crane.Floor)=(false,Min(crane.Floor??crane.Pose.Drop,crane.Pose.Drop));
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
            var on=Crane.Case();
            slip*=Mathf.Exp(-9*dt);
            Hanging.Root.SetPositionAndRotation(on.position+slip,on.rotation);
            Hanging.Dangle(dt);
        }
    }

    // Four straps from the frame of a vehicle to one ring.
    sealed class LiftingStraps : System.IDisposable
    {
        internal readonly Vector3 Ring;
        readonly Stamp stamp;
        readonly Transform shown;

        internal LiftingStraps(VehicleSpec spec,Vector3 ring,Transform body)
        {
            Ring=ring;
            var c=new FreightCasting();
            // Millimetres.
            var top=ring*1000;
            var upright=Quaternion.Euler(-90,0,0);
            var across=Quaternion.Euler(0,90,0);
            for(int s=-1;s<=1;s+=2) c.Body(Steel,top+new Vector3(s*27,-26,0),12,12,64,6,2,upright);
            for(int s=0;s<2;s++) c.Body(Steel,top+new Vector3(0,s*-58+3,0),12,12,64,6,2,across);
            foreach(var lug in spec.Lugs)
                for(int s=-1;s<=1;s+=2)
                {
                    var foot=new Vector3(s*lug.x,lug.y,lug.z)*1000;
                    var from=top+new Vector3(foot.x*.12f,-55,0);
                    var way=foot-from;
                    c.Body(Boot,(from+foot)*.5f,34,4,way.magnitude,2,.8f,Quaternion.LookRotation(way,Vector3.up));
                    c.Body(Steel,foot,44,14,40,4,1.5f);
                }
            stamp=new Stamp("Lifting straps",c);
            shown=stamp.Instance(body);
        }

        public void Dispose()
        {
            if(shown) Object.Destroy(shown.gameObject);
            stamp.Dispose();
        }
    }

    public abstract partial class Vehicle
    {
        internal bool Hung => game.Cargo.Hanging==this;
        internal Vector3 Ring => Spec.Over(Kilograms,bed.Load);
        // How far its wheels sink when nothing bears on them.
        internal float Droop
        {
            get
            {
                float most=0;
                foreach(var wheel in Spec.Wheels) most=Mathf.Max(most,wheel.Rest);
                return most;
            }
        }
        // The straps take the weight off the springs.
        internal void Dangle(float dt)
        {
            Frame.Springs.Hang(Mathf.Exp(-9*dt));
            Frame.Pose();
        }

        // Friends about it, once a frame. Whether one stands where it would hang, and
        // whether it would come nearer to one there than it is.
        internal void Watch() => ObserveCrew();
        internal bool Beside(Vector3 p,Quaternion r)
        {
            for(int i=0;i<people;i++) if(SuitGap(Spec,Quaternion.Inverse(r)*(crewFeet[i]-p))<0) return true;
            return false;
        }
        internal bool Nears(Vector3 p,Quaternion r)
        {
            for(int i=0;i<people;i++)
            {
                float gap=SuitGap(Spec,Quaternion.Inverse(r)*(crewFeet[i]-p));
                if(gap<0 && gap<SuitGap(Spec,Root.InverseTransformPoint(crewFeet[i]))-.002f) return true;
            }
            return false;
        }

        internal bool Liftable => Available && !Riding && !Loose && !InAir && !Hung && Mathf.Abs(speed)<.05f;

        internal void Hook()
        {
            DisconnectService();
            Fetch();
            Lashed=false;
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
