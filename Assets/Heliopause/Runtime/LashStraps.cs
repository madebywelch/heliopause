using System;
using System.Collections.Generic;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Every strap that holds a case or a vehicle in the own ship. Many things take one off:
    // hands, the crane, a driver, a fall. None of them has to know what becomes of it, because
    // whatever was lashed a moment ago and no longer is gives its strap back here.
    internal sealed class LashStraps
    {
        readonly Expedition game;
        readonly HashSet<string> cases=new();
        readonly HashSet<Vehicle> vehicles=new();
        readonly Predicate<string> off;
        readonly Predicate<Vehicle> free;

        internal LashStraps(Expedition game)
        {
            this.game=game;
            off=id =>
            {
                for(int i=0;i<game.Manifest.Capacity;i++) if(game.Manifest[i] is { Lashed:true } job && job.Id==id) return false;
                return true;
            };
            free=vehicle =>
            {
                if(vehicle.Lashed) return false;
                // It slid or was driven out from under it. The strap must not hold again by itself.
                vehicle.Lashed=false;
                return true;
            };
        }

        internal void Settle()
        {
            int loose=cases.RemoveWhere(off)+vehicles.RemoveWhere(free);
            Count();
            for(;loose>0;loose--) Return();
        }

        void Count()
        {
            for(int i=0;i<game.Manifest.Capacity;i++) if(game.Manifest[i] is { Lashed:true } job) cases.Add(job.Id);
            foreach(var vehicle in game.Vehicles) if(vehicle.Lashed) vehicles.Add(vehicle);
        }

        // After loading. What the save holds down has its strap, and what was there before is gone.
        internal void Recount()
        {
            cases.Clear();
            vehicles.Clear();
            Count();
        }

        // A guest undoes it and keeps the strap.
        internal void Handed(Shipment job) => cases.Remove(job.Id);

        internal void Return()
        {
            if(game.Pack.Store.Add(Tool.Strap,Inventory.BeltSize)) return;
            game.CrewNotice(game.Stores.Add(Tool.Strap) ? "Pack full. The strap is in the ship stores" : "Pack and ship stores are full. The strap is lost");
        }
    }

    public sealed partial class Expedition
    {
        LashStraps straps;
        internal LashStraps Straps => straps??=new LashStraps(this);
    }
}
