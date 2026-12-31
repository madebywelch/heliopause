using UnityEngine;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        public CargoTrike Trike { get; private set; }
        public Drover Drover { get; private set; }
        Vehicle driving;

        // The captain owns one of each for the lifetime of their ship.
        // Boarding changes the observed deck, never who owns what is parked.
        void EnsureVehicles()
        {
            if(!Hull.Trike || AtTitle || Crew is not { Visiting:false, Connecting:false }) return;
            Cells.Provision();
            if(Trike!=null) return;
            Garage.Add(Trike=new CargoTrike(this));
            Garage.Add(Drover=new Drover(this));
        }

        internal float VehicleReach => ReachFor(Use.Vehicle);

        bool AimVehicle(Ray ray)
        {
            foreach(var vehicle in Vehicles)
            {
                if(!vehicle.Hit(ray)) continue;
                Prompt=vehicle.Offer;
                OfferLash(vehicle);
                if(vehicle.Resting || !vehicle.Loose && !vehicle.Hung && Cells.Held==null) focus=Use.Vehicle;
                return true;
            }
            return false;
        }

        // The one that the hose at hand would serve: the one on it, or else the
        // nearest that stands still within its length.
        Vehicle reeled;
        bool AimReel(Ray ray)
        {
            reeled=null;
            if(Outside || Crew?.Visiting==true || Cells.Held!=null || Hull.Garage is not VehicleHold hold || !hold.AtReel(ray,out var reel,VehicleReach)) return false;
            float near=float.PositiveInfinity;
            foreach(var vehicle in Vehicles)
            {
                if(!vehicle.Servicing && !(vehicle.Docked && vehicle.CanService)) continue;
                float far=(vehicle.Root.position-ray.origin).sqrMagnitude+(vehicle.Servicing ? hold.Outlet(vehicle.Spec,vehicle.Root.TransformPoint(vehicle.Spec.Hold.Socket))==reel ? -400 : 400 : 0);
                if(far<near) (near,reeled)=(far,vehicle);
            }
            Prompt=reeled!=null ? reeled.ServicePrompt+"     "+reeled.Spec.Callsign : "No vehicle within reach of the hose";
            focus=Use.Vehicle;
            return true;
        }

        void UseVehicle()
        {
            var ray=new Ray(eyes.transform.position,eyes.transform.forward);
            foreach(var vehicle in Vehicles)
            {
                if(!vehicle.Hit(ray)) continue;
                if(vehicle.Resting) vehicle.Heave();
                else Mount(vehicle);
                return;
            }
        }

        internal void Mount(Vehicle vehicle)
        {
            if(Seat!=Station.Walking || Cells.Held!=null) return;
            if(!vehicle.Mount())
            {
                if(vehicle.Servicing) Notify("R   Disconnect charger and O2",1.8f);
                else if(vehicle.CrewBlocked) Notify("Seat occupied",1.8f);
                else if(vehicle.Spec.Straps && Manifest.CarriedBy(FreightPeer)!=null) Notify("No free receiver for this case",1.8f);
                return;
            }
            driving=vehicle;
            motor.enabled=false;
            Feet.Reset();
            if(suit) suit.gameObject.SetActive(false);
            Pack.Hide();
            pointer.Release();
            Seat=Station.Riding;
            eyes.fieldOfView=ViewAngle;
            yaw=0;
            pitch=20;
            focus=Use.None;
            Prompt="";
            SwitchSound(true);
        }

        void TickTrike(Hands k,float dt)
        {
            EnsureVehicles();
            Garage.Tick();
            if(Vehicles.Count==0) return;
            // The ship can have been set down somewhere else since the last frame.
            // What stands on the planet stays there, or the water and the ground
            // at the new place would move it and it would be left there instead.
            Garage.Track();
            if(weather.DebugPanel.Open) k=null;
            foreach(var vehicle in Vehicles)
            {
                // The ship can also leave the ground without a hand on the controls.
                if((Hovering || InOrbit) && vehicle.Left==null && !vehicle.Riding && !vehicle.Inside && !vehicle.OnShip) vehicle.Leave();
                if(!vehicle.Here) continue;
                // A case that came aboard on the bed counts as loaded.
                if(vehicle.Docked) Manifest.Board(this,vehicle.Serial);
                vehicle.ShowCells(dt);
                vehicle.ShowFreight();
                vehicle.ShowLash();
                vehicle.Coat.Tick(this,vehicle.Inside || vehicle.Hung,vehicle.Riding?.02f:0,dt);
            }
            // A rescue can take the driver out between two frames. They still
            // have to be stood up beside the vehicle they were in.
            var ride=Seat==Station.Riding ? driving : null;
            bool service=Seat==Station.Walking && focus is Use.Vehicle or Use.Cell or Use.Freight && k?.Down(Act.Service)==true;
            if(Seat==Station.Walking && focus==Use.Stern && k?.Down(Act.Service)==true) Winch();
            CollectVehicles();
            foreach(var vehicle in Vehicles)
            {
                if(vehicle==ride || !vehicle.Here || vehicle.Hung) continue;
                if(service && (vehicle==reeled || (vehicle.Docked || vehicle.Servicing || vehicle.Dead) && vehicle.Hit(new Ray(eyes.transform.position,eyes.transform.forward))))
                    Notify(vehicle.Rescue()??vehicle.ToggleService(),1.6f);
                vehicle.TickService(dt);
                vehicle.Soak(dt);
                vehicle.Settle(dt);
                vehicle.ServiceDisplay();
            }
            if(ride==null) return;
            bool outside=LookFromBehind(ride,k,dt);
            if(k?.Pointing==true)
            {
                float zoom=Zooming?27:ViewAngle;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,zoom,1-Mathf.Exp(-16*dt));
                if(outside) { }
                else if(!pointer.Free && !HelmPointer.Option(k))
                {
                    var look=k.Glance(Settings,dt)*(eyes.fieldOfView/ViewAngle);
                    yaw=Mathf.Clamp(yaw+look.x,-172,172);
                    pitch=Mathf.Clamp(pitch-look.y,-63,72);
                }
                else
                {
                    yaw=Mathf.Clamp(yaw+pointer.Pan.x*dt,-172,172);
                    pitch=Mathf.Clamp(pitch-pointer.Pan.y*dt,-63,72);
                }
                if(k.Down(Act.Click)) SetPointer(false);
            }
            if(k!=null && ride.CanDrive && k.Down(Act.Dismount))
            {
                if(!ride.TryLeave(motor,out string reason)) Notify(reason,1.7f);
                else if(Vehicle.ExitRefusal(notice)) remaining=0;
            }
            // Behind the loading view the ground may still be on its way.
            if(!Boarding || GroundLaid)
            {
                ride.Soak(dt);
                ride.Tick(k,dt);
            }
            if(ride.Riding)
            {
                if(!ride.Loose) Footprints.Roll(this,0,ride.Gear,dt);
                var root=ride.Root;
                transform.SetPositionAndRotation(root.position,root.rotation);
                if(outside) ride.PlaceBehind(eyes.transform,eyes.fieldOfView,eyes.aspect,eyes.nearClipPlane,dt);
                else ride.PlaceEyes(eyes.transform,yaw,pitch,dt);
                Target=ride.Guide;
                return;
            }

            Seat=Station.Walking;
            eyes.fieldOfView=ViewAngle;
            Target=null;
            transform.position=ride.Exit;
            var ahead=ride.Resting ? transform.rotation : ride.Root.rotation;
            var facing=Quaternion.Inverse(Feet.Facing(0))*ahead;
            yaw=facing.eulerAngles.y;
            pitch=9;
            transform.rotation=Feet.Facing(yaw);
            eyes.transform.SetLocalPositionAndRotation(new(0,Height,.11f),Quaternion.Euler(pitch,0,0));
            motor.enabled=!Feet.GravityWalk;
            if(suit) suit.gameObject.SetActive(true);
            SwitchSound(false);
            Focus();
        }
    }
}
