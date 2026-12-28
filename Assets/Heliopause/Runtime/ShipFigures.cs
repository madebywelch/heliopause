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

        // The heaviest case that any depot hands out.
        [NoAutoStaticsCleanup]
        static float caseKg;
        public static float CaseKg
        {
            get
            {
                if(caseKg==0)
                    for(int from=0;from<OceanWorld.WorldCount;from++)
                    for(int to=0;to<OceanWorld.WorldCount;to++)
                        foreach(FreightKind kind in System.Enum.GetValues(typeof(FreightKind)))
                            caseKg=Mathf.Max(caseKg,new Shipment{Kind=kind,Origin=from,Destination=to}.Kilograms);
                return caseKg;
            }
        }

        public ShipFigures(ShipType ship)
        {
            Ship=ship;
            EmptyKg=ship.DryKg;
            Cases=ship.Carries ? CourierManifest.Limit : 0;
            CargoKg=Cases*CaseKg;
            Vehicles=ship.Trike ? 2 : 0;
            // The helm, and what else there is to sit on.
            Seats=1;
            if(ship.Deck!=null) foreach(var seat in new[]{ship.Deck.LoungeAft,ship.Deck.LoungeFore}) if(float.IsFinite(seat.x)) Seats++;
            // Both vehicles with a full supply of air, the cells issued with the ship and two in the Drover.
            float vehicles=ship.Trike ? VehicleSpec.Trike.Kilograms(TrikeTether.Capacity,CellLedger.Issued)+VehicleSpec.Drover.Kilograms(TrikeTether.Capacity,CellLedger.Bays) : 0;
            FullKg=EmptyKg+WaterState.FreshCapacity+CargoKg+vehicles+HomeLedger.Issued;
        }
    }
}
