using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // What the title says about a ship. Every number comes from the ship's own
    // entry and the rules that weigh it in flight, so none of them can go stale.
    // The title checks compare them with the ship once it stands there.
    public readonly struct ShipFigures
    {
        public readonly ShipType Ship;
        public readonly float EmptyKg, FullKg, CargoKg;
        public readonly int Cases, Vehicles, Seats;
        public Vector3 Size => Ship.Size;

        // Ordinary depot cases. Bulk loads and owner-filled ore boxes stow separately.
        [NoAutoStaticsCleanup]
        static float caseKg;
        public static float CaseKg
        {
            get
            {
                if(caseKg==0)
                    for(int from=0;from<OceanWorld.WorldCount;from++)
                    for(int to=0;to<OceanWorld.WorldCount;to++)
                        for(var kind=FreightKind.Dispatch;kind<=FreightKind.Wildlife;kind++)
                            caseKg=Mathf.Max(caseKg,new Shipment{Kind=kind,Origin=from,Destination=to}.Kilograms);
                return caseKg;
            }
        }

        public ShipFigures(ShipType ship)
        {
            Ship=ship;
            EmptyKg=ship.DryKg;
            Cases=ship.Carries ? CourierManifest.Limit : 0;
            // A ship with a rated load takes that much of anything, and cases are only a part of it.
            bool rated=!float.IsPositiveInfinity(ship.LoadKg);
            CargoKg=rated ? ship.LoadKg : Cases*CaseKg;
            Vehicles=ship.Trike ? 2 : 0;
            // The helm, and what else there is to sit on.
            Seats=1;
            if(ship.Deck!=null) foreach(var seat in new[]{ship.Deck.LoungeAft,ship.Deck.LoungeFore}) if(float.IsFinite(seat.x)) Seats++;
            // Both vehicles with a full supply of air, the cells issued with the ship and two in the Drover.
            float vehicles=ship.Trike ? VehicleSpec.Trike.Kilograms(TrikeTether.Capacity,CellLedger.Issued)+VehicleSpec.Drover.Kilograms(TrikeTether.Capacity,CellLedger.Bays) : 0;
            // A rated payload already includes every provision aboard. Otherwise
            // quote a free flight with its belt, stock, bars, vehicles and all cases.
            float belt=0;
            for(int i=1;i<Items.Count;i++) belt+=Items.Of((Inventory.Tool)i).Kg;
            float bars=0;
            foreach(var item in Expedition.FreeGoods) bars+=Expedition.FreeBars(item)*Items.Of(item).Kg;
            FullKg=EmptyKg+WaterState.FreshCapacity+CargoKg+(rated ? 0 : vehicles+HomeLedger.Issued+belt+bars);
        }
    }
}
