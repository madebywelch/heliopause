namespace Heliopause
{
    public readonly struct ShipMass
    {
        // Drive and drag coefficients are calibrated against a provisioned
        // Kestrel with an empty freight rack. Building stock is aboard on
        // delivery, so the ship flies lighter as it is used.
        const float Stocked=HomeLedger.Issued;
        static float Reference => ShipType.Kestrel.ParkedKg;
        readonly ShipType ship;
        // Doors held out into the stream, as a share of the whole hull.
        readonly float trail;
        public float DryKg => ship.DryKg;
        public readonly float WaterKg, TrikeKg, CargoKg, CellKg, StoreKg;
        public float PayloadKg => TrikeKg+CargoKg+CellKg;
        public float Kilograms => DryKg+WaterKg+PayloadKg+StoreKg;
        public float AccelerationScale => Reference*ship.Drive/Kilograms;
        public float DragScale => Reference/Kilograms*ship.Drag*(1+trail);
        // What the lift engines give this load, in m/s². Below the local pull of
        // gravity the ship stays down, or sinks if it is up already.
        internal float Lift => ship.LiftKN*1000/Kilograms;
        // The struts are charged for the ship as delivered, with full tanks.
        internal float StrutLoad => Kilograms/ship.ParkedKg;
        // What the payload weighs where it stands, in kg m to starboard and ahead of the middle of the gear.
        readonly UnityEngine.Vector2 moment;
        // The racks for stock lie low amidships and do not trim or turn her.
        internal float Trim => (ship.Balance*(Kilograms-StoreKg-PayloadKg)+moment.y)/(Kilograms-StoreKg);
        // Metres that the load moves her centre to starboard.
        internal float List => moment.x/(Kilograms-StoreKg);
        public float TurnScale => (Reference-Stocked)/(Kilograms-StoreKg+ship.CargoInertia*PayloadKg);

        internal ShipMass(ShipType ship,WaterState water,float trikeKg,float cargoKg,float cellKg=0,float storeKg=Stocked,float trail=0,UnityEngine.Vector2? moment=null)
        {
            this.ship=ship;
            WaterKg=(float)(water.Fresh+water.Grey+water.Black);
            TrikeKg=trikeKg;
            CargoKg=cargoKg;
            CellKg=cellKg;
            StoreKg=storeKg;
            this.trail=trail;
            this.moment=moment??new UnityEngine.Vector2(0,ship.CargoArm*(trikeKg+cargoKg+cellKg));
        }

        // Chassis with the empty bottle and whatever cells are fitted, plus one
        // kg of breathing gas when the tether supply is full. Charge weighs nothing.
        internal static float VehicleKg(float air,int cells) =>
            VehicleSpec.Trike.Kilograms(air,cells);
    }

    public sealed partial class Expedition
    {
        public ShipMass Mass
        {
            get
            {
                var ship=ObservedHull;
                bool visiting=Crew?.Visiting==true;
                int owner=visiting?Crew.Me.Aboard:FreightPeer;
                float bike=0;
                bool riding=false,within=false;
                // Anything without a place of its own rides where cargo usually does.
                var moment=UnityEngine.Vector2.zero;
                void Weigh(float kg,UnityEngine.Vector3? at) => moment+=kg*(at is UnityEngine.Vector3 p ? new UnityEngine.Vector2(p.x,p.z-LandingSupport.Midships) : new UnityEngine.Vector2(0,ship.CargoArm));
                if(ship.Trike && visiting)
                    Weigh(bike=Crew.Get<CrewTrikes>()?.Stowed(owner,out riding,out within)??0,null);
                else if(!visiting)
                    foreach(var vehicle in Vehicles)
                    {
                        riding|=vehicle.Riding;
                        if(!vehicle.Inside) continue;
                        within|=vehicle.Riding;
                        bike+=vehicle.Kilograms;
                        Weigh(vehicle.Kilograms,vehicle.Root.position);
                    }

                // A rider's case stays assigned to the rider in the ledger.
                // Only the manifest adds freight, never its visual duplicates.
                float cargo=ship==ShipType.Turnstone ? Well.Kg : 0;
                if(cargo>0) Weigh(cargo,null);
                var manifest=Freight;
                if(manifest!=null)
                    for(int i=0;i<manifest.Capacity;i++)
                    {
                        var job=manifest[i];
                        if(job==null || job.Stage is FreightStage.Pickup or FreightStage.Ground) continue;
                        if(job.Stage==FreightStage.Carried)
                        {
                            bool aboard=job.Carrier==owner && riding ? within :
                                job.Carrier==FreightPeer ? !Outside :
                                Crew?.Pilot(job.Carrier) is CrewPilot p && p.Aboard==owner && !p.Frame.Outside;
                            if(!aboard) continue;
                        }
                        else if(job.Stage==FreightStage.Strapped && !Berthed(owner,job.Bed/VehicleBed.Receivers)) continue;
                        else if(job.Stage==FreightStage.Slung && !LoadSlings.Borne(job)) continue;
                        cargo+=job.Kilograms;
                        Weigh(job.Kilograms,job.Aboard ? job.Rest : job.Stage==FreightStage.Slung && ship.Slings is { } bay && job.Bed<bay.Count ? LoadSlings.Along(bay,job,job.Haul).position : job.Stage==FreightStage.Strapped ? Owned(job.Bed/VehicleBed.Receivers)?.Root.position : null);
                    }
                // Spares count in the dock, on the deck and in a pilot's hands.
                float spares=0;
                foreach(var cell in Cells.Ledger.All)
                    if(cell.Place is CellPlace.Dock or CellPlace.Deck ? cell.Ship==owner :
                        cell.Place==CellPlace.Hands && (cell.Ship==FreightPeer ? !Outside :
                            Crew?.Pilot(cell.Ship) is CrewPilot q && q.Aboard==owner && !q.Frame.Outside))
                        spares+=FuelCell.Kilograms;
                Weigh(spares,null);
                // A guest flies the captain's ship, whose racks only the captain sees.
                // Stock beyond full racks comes from the test menu and weighs nothing.
                float goods=visiting?System.Math.Min(HomeLedger.Issued,Home.Ledger.Provisioned(owner)?Home.Ledger.Stock(owner):HomeLedger.Issued):
                    System.Math.Min(HomeLedger.Issued,Home.Ledger.Stock(FreightPeer))+Stores.Kg;
                return new ShipMass(ship,systems.Water,bike,cargo,spares,goods,Trailing,moment);
            }
        }

        bool Berthed(int owner,int serial) => Crew?.Visiting==true ?
            Crew.Get<CrewTrikes>()?.TryPose(owner,serial,out var pose)==true && Crew.Pilot(owner)?.Hull.Garage?.Holds(VehicleSpec.Of(pose.Kind),pose.Position,pose.Rotation)==true :
            Owned(serial)?.Inside==true;
    }
}
