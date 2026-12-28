using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Everything on wheels that this pilot owns, the trike first. A Sounder
    // carries one of each kind from the start of a journey.
    internal sealed class Garage : IDisposable
    {
        readonly Expedition game;
        readonly List<Vehicle> vehicles=new();
        int issuedTo=int.MinValue;
        internal List<Vehicle> All => vehicles;

        internal Garage(Expedition game) { this.game=game; }

        internal void Add(Vehicle vehicle)
        {
            vehicles.Add(vehicle);
            issuedTo=int.MinValue;
        }

        // A session gives the pilot a new number and an empty ledger. The host
        // names these same cells when it first hears of the vehicle.
        internal void Tick()
        {
            if(issuedTo==game.FreightPeer) return;
            issuedTo=game.FreightPeer;
            foreach(var vehicle in vehicles) if(vehicle.Serial>0) game.Cells.Ledger.Equip(issuedTo,vehicle.Serial);
        }

        // Those that stand on a planet, where it is now in the frame of the ship.
        internal void Track()
        {
            if(game.Crew?.Visiting==true) return;
            foreach(var vehicle in vehicles) vehicle.Track();
        }

        internal Vehicle Find(int serial)
        {
            foreach(var vehicle in vehicles) if(vehicle.Serial==serial) return vehicle;
            return null;
        }

        // Where the last save had them. No vehicle is solid until all of them
        // stand, so they may have swapped places since they were built. If two
        // would share a spot, both go back to their berths.
        internal void Restore(JourneyRecord state)
        {
            foreach(var vehicle in vehicles) vehicle.Solid=false;
            foreach(var vehicle in vehicles)
            {
                bool trike=vehicle==game.Trike;
                var record=trike?state.Trike:state.Drover;
                // Before the Drover came aboard the trike may have stood in its berth.
                if(!state.Drover.Present) record.Parked=false;
                record.Restore(vehicle,!record.Present || !state.Air.Present?TrikeTether.Capacity:trike?state.TrikeAir:state.DroverAir);
            }
            foreach(var vehicle in vehicles) vehicle.Solid=true;
            foreach(var vehicle in vehicles)
                if(vehicle.Crowded)
                {
                    foreach(var each in vehicles) if(each.Left==null) each.Return();
                    break;
                }
        }

        public void Dispose()
        {
            foreach(var vehicle in vehicles) vehicle.Dispose();
            vehicles.Clear();
        }
    }

    public sealed partial class Expedition
    {
        Garage garage;
        internal Garage Garage => garage??=new Garage(this);
        internal List<Vehicle> Vehicles => Garage.All;
        internal Vehicle Owned(int serial) => Garage.Find(serial);
        internal Vehicle Mounted => Any(v=>v.Riding);
        // Hands at the ramp switch can always bring one home, wherever and however
        // it lies, so a lost vehicle never strands a journey. One in sight comes first.
        Vehicle Winched => CargoRamp?.Open==true && Crew is { Visiting:false } ?
            Any(v=>v.Available && !v.Riding && !v.Inside)??Any(v=>v.Owned && !v.Gone && !v.Riding && !v.Inside) : null;
        string WinchPrompt => Winched is Vehicle stray ? stray.Here ? $"     R   Winch {stray.Spec.Callsign} home" : $"     R   Have the {stray.Spec.Callsign} brought back" : "";
        // The one in reach lies on its side.
        internal bool Toppled => Seat==Station.Walking && focus==Use.Vehicle && Any(v=>v.Hit(new Ray(eyes.transform.position,eyes.transform.forward)))?.Resting==true;
        internal bool VehicleOnRamp => Any(v=>v.BlocksRamp)!=null;
        // The one that presses on the plants around the player.
        internal Vehicle Afield => Mounted is { Available:true, Docked:false } ride ? ride : Any(v=>v.Available && !v.Docked);

        Vehicle Any(Func<Vehicle,bool> which)
        {
            foreach(var vehicle in Garage.All) if(which(vehicle)) return vehicle;
            return null;
        }

        // Freight keeps what its beacons find. Any depot hands it back.
        void CollectVehicles()
        {
            if(Any(v=>v.Gone) is Vehicle found && Depot.Attending(this) && found.ToBerth())
                Notify("Freight returned the "+found.Spec.Name+" to the hold",4);
        }

        void Winch()
        {
            if(Winched is not Vehicle stray) return;
            string news=stray.Spec.Callsign+(stray.Here?" winched home":" brought back by freight");
            Notify(stray.ToBerth()?news:"Clear the hold for the "+stray.Spec.Callsign,2.4f);
        }

        // One hose at a time. The one already on the belt keeps its wearer.
        double Tethered(float dt,double demand)
        {
            var worn=Any(v=>v.Connected);
            if(worn!=null) demand=worn.Tether.Tick(dt,demand);
            foreach(var vehicle in Vehicles) if(vehicle!=worn) demand=vehicle.Tether.Tick(dt,demand);
            return demand;
        }
        internal TrikeTether AirLine => (Any(v=>v.Connected)??Any(v=>v.Tether.ShowDisplay))?.Tether;
    }
}
