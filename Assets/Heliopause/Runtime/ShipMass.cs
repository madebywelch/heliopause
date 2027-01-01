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
        // All that has been put into her: goods, stock, cases, vehicles and what her pilot carries.
        internal float LoadKg => PayloadKg+StoreKg;
        internal readonly float RatedKg;
        // Nothing up to the load that she is built for, and all at twice as much.
        internal float Strain => float.IsPositiveInfinity(RatedKg) ? 0 : UnityEngine.Mathf.Clamp01((LoadKg-RatedKg)/RatedKg);
        // Swift's lift jets carry the extra weight on Vesper separately from
        // the 30 kN drive. Use geometric altitude, even over high ground.
        const double VesperMuAtDelivery=7.20e12;
        internal static float LiftReserve(float altitude)
        {
            if(OceanWorld.World!=0 || Fleet.Active!=ShipType.Swift) return 0;
            double r=OceanWorld.Radius+altitude;
            return System.Math.Max(0,Orbit.GravityAt(altitude)-(float)(VesperMuAtDelivery/(r*r)));
        }

        internal float LiftAt(float altitude) => Lift+LiftReserve(altitude);

        // Base lift before the reserve, in m/s². Below the original pull of
        // gravity the ship stays down, or sinks if it is up already. Too much load takes
        // it down to what Vesper pulls with, so where less pulls she still gets away.
        internal float Lift
        {
            get
            {
                float most=ship.LiftKN*1000/Kilograms, strain=Strain;
                if(strain<=0) return most;
                // Swift already compensates for the extra pull in LiftReserve.
                double r=OceanWorld.RadiusOf(0);
                float pull=(float)(ship==ShipType.Swift ? VesperMuAtDelivery/(r*r) : BinarySystem.GravityAt(0,0));
                return UnityEngine.Mathf.Min(most,strain>=1 ? .98f*pull : pull*(1+3*(1-strain)*(1-strain)));
            }
        }
        // The struts are charged for the ship as delivered, with full tanks. Overloaded
        // she goes down on them for everybody to see, a good hand at twice her load.
        internal float StrutLoad => Kilograms/ship.ParkedKg+1.9f*Strain;
        // What the payload weighs where it stands, in kg m to starboard and ahead of the middle of the gear.
        readonly UnityEngine.Vector2 moment;
        // The racks for stock lie low amidships and do not trim or turn her.
        internal float Trim => (ship.Balance*(Kilograms-StoreKg-PayloadKg)+moment.y)/(Kilograms-StoreKg);
        // Metres that the load moves her centre to starboard.
        internal float List => moment.x/(Kilograms-StoreKg);
        float TurnKg => Kilograms-StoreKg+ship.CargoInertia*PayloadKg;
        public float TurnScale => (Reference-Stocked)/TurnKg;
        readonly float? yawAdjustmentKg;
        internal float? FreightYawScale => (Reference-Stocked)/(TurnKg+yawAdjustmentKg);

        internal ShipMass(ShipType ship,WaterState water,float trikeKg,float cargoKg,float cellKg=0,float storeKg=Stocked,float trail=0,UnityEngine.Vector2? moment=null,float? rated=null,float? yawAdjustmentKg=null)
        {
            this.ship=ship;
            WaterKg=(float)(water.Fresh+water.Grey+water.Black);
            TrikeKg=trikeKg;
            CargoKg=cargoKg;
            CellKg=cellKg;
            StoreKg=storeKg;
            this.trail=trail;
            RatedKg=rated??ship.LoadKg;
            this.yawAdjustmentKg=yawAdjustmentKg;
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
                        if(!vehicle.Aboard) continue;
                        within|=vehicle.Riding;
                        bike+=vehicle.Kilograms;
                        Weigh(vehicle.Kilograms,vehicle.Root.position);
                    }

                // A rider's case stays assigned to the rider in the ledger.
                // Only the manifest adds freight, never its visual duplicates.
                float cargo=ship==ShipType.Turnstone ? Well.Kg : 0;
                if(cargo>0) Weigh(cargo,null);
                if(!visiting && ship==ShipType.Heron && Cargo.House.State!=0 && Cargo.Controller is HeronCrane frame)
                {
                    cargo+=Greenhouse.LoadKg;
                    Weigh(Greenhouse.LoadKg,frame.RoofCentre);
                }
                float? yawAdjustmentKg=null;
                if(ship==ShipType.Dray && Cargo.ArrayPosition is UnityEngine.Vector3 pallet)
                {
                    float kg=ShipCargo.ArrayLift.Dry;
                    cargo+=kg;
                    Weigh(kg,pallet);
                    float z=pallet.z-LandingSupport.Midships-ship.Balance;
                    yawAdjustmentKg=kg*((pallet.x*pallet.x+z*z)/ship.Inertia.y-ship.CargoInertia);
                }
                var manifest=Freight;
                if(manifest!=null)
                    for(int i=0;i<manifest.Capacity;i++)
                    {
                        var job=manifest[i];
                        if(job==null || job.OnGround) continue;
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
                        if(ship==ShipType.Dray && job.Aboard)
                        {
                            // Replace the fixed cargo allowance with m*r² about the dry hull's
                            // yaw axis, in equivalent kg using its moment per unit mass.
                            float x=job.Rest.x, z=job.Rest.z-LandingSupport.Midships-ship.Balance;
                            yawAdjustmentKg=(yawAdjustmentKg??0)+job.Kilograms*((x*x+z*z)/ship.Inertia.y-ship.CargoInertia);
                        }
                        Weigh(job.Kilograms,job.Aboard ? job.Rest : job.Stage==FreightStage.Slung && ship.Slings is { } bay && job.Bed<bay.Count ? LoadSlings.Along(bay,job,job.Haul).position : job.Stage==FreightStage.Strapped ? Owned(job.Bed/VehicleBed.Receivers)?.Root.position : null);
                    }
                if(weather && weather.TryGetComponent<FloraField>(out var field) && field.HasCases)
                {
                    foreach(var plug in field.ParkedCases)
                        if(plug.spot.deck==owner)
                        {
                            cargo+=KeeperCase.Kilograms;
                            Weigh(KeeperCase.Kilograms,plug.spot.Local.position);
                        }
                    foreach(int peer in field.CaseCarriers)
                        WeighCase(peer,field.CarriedSedge(peer,out var held) && held.loose?KeeperCase.WetClodKg:KeeperCase.Kilograms);
                    if(field.CarryingPair(field.Keeper)) WeighCase(field.Keeper);

                    void WeighCase(int peer,float kg=KeeperCase.Kilograms)
                    {
                        if(peer==FreightPeer)
                        {
                            if(Outside) return;
                            Weigh(kg,transform.position);
                        }
                        else if(Crew?.Pilot(peer) is CrewPilot pilot && pilot.Aboard==owner && !pilot.Frame.Outside)
                            Weigh(kg,pilot.Frame.Feet);
                        else return;
                        cargo+=kg;
                    }
                }
                // Spares count in the dock, on the deck and in a pilot's hands.
                float spares=0;
                foreach(var cell in Cells.Ledger.All)
                    if(cell.Place is CellPlace.Dock or CellPlace.Deck ? cell.Ship==owner :
                        cell.Place==CellPlace.Hands && (cell.Ship==FreightPeer ? !Outside :
                            Crew?.Pilot(cell.Ship) is CrewPilot q && q.Aboard==owner && !q.Frame.Outside))
                        spares+=FuelCell.Kilograms;
                Weigh(spares,null);
                // Racks stay with a ship. Packs travel with pilots, including guests.
                var ledger=Home.Ledger;
                float goods=visiting && !ledger.Provisioned(owner)?HomeLedger.Issued:System.Math.Min(HomeLedger.Issued,ledger.Stock(owner));
                if(!visiting) goods+=Stores.Kg;
                if(Foam?.Filler.HasGun==true) goods+=Items.Of(Inventory.Tool.Foam).Kg;
                if(!Outside || riding && within) goods+=Pack.Store.Kg;
                if(Crew?.Active==true) goods+=Crew.Get<CrewMakers>()?.GuestKg(owner)??0;
                return new ShipMass(ship,systems.Water,bike,cargo,spares,goods,Trailing,moment,!visiting && Poor && ship==ShipType.Swift?PoorLoad:null,yawAdjustmentKg);
            }
        }

        bool Berthed(int owner,int serial) => Crew?.Visiting==true ?
            Crew.Get<CrewTrikes>()?.TryPose(owner,serial,out var pose)==true && (pose.Hung || Crew.Pilot(owner)?.Hull.Garage?.Holds(VehicleSpec.Of(pose.Kind),pose.Position,pose.Rotation)==true) :
            Owned(serial) is { Aboard:true };
    }
}
