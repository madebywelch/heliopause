namespace Heliopause
{
    public readonly struct ShipMass
    {
        // Design masses. Drive and drag coefficients are calibrated against
        // a provisioned Kestrel with an empty freight rack.
        const float KestrelDry=14500, SounderDry=16300;
        const float Reference=KestrelDry+WaterState.FreshCapacity;
        readonly bool sounder;
        public float DryKg => sounder?SounderDry:KestrelDry;
        public readonly float WaterKg, TrikeKg, CargoKg, CellKg;
        public float PayloadKg => TrikeKg+CargoKg+CellKg;
        public float Kilograms => DryKg+WaterKg+PayloadKg;
        public float AccelerationScale => Reference/Kilograms;
        // The wider freighter presents more area to the air. Its aft hold
        // also adds more rotational inertia per kg than a midships rack.
        public float DragScale => AccelerationScale*(sounder?1.10f:1);
        // The struts are charged for the ship as delivered, with full tanks.
        internal float StrutLoad => Kilograms/(DryKg+WaterState.FreshCapacity);
        // Freight stands in the stern hold, 12 m behind the centre of the gear.
        internal float Trim => sounder?-12*PayloadKg/Kilograms:0;
        public float TurnScale => Reference/(Kilograms+(sounder?PayloadKg:0));

        internal ShipMass(bool sounder,WaterState water,float trikeKg,float cargoKg,float cellKg=0)
        {
            this.sounder=sounder;
            WaterKg=(float)(water.Fresh+water.Grey+water.Black);
            TrikeKg=trikeKg;
            CargoKg=cargoKg;
            CellKg=cellKg;
        }

        // Chassis with the empty bottle and whatever cells are fitted, plus one
        // kg of breathing gas when the tether supply is full. Charge weighs nothing.
        internal static float VehicleKg(float air,int cells) =>
            238+FuelCell.Kilograms*cells+air/TrikeTether.Capacity;
    }

    public sealed partial class Expedition
    {
        public ShipMass Mass
        {
            get
            {
                bool sounder=ObservedRamp!=null;
                bool visiting=Crew?.Visiting==true;
                int owner=visiting?Crew.Me.Aboard:FreightPeer;
                float bike=0;
                bool riding=false;
                if(sounder && visiting)
                {
                    if(Crew.Get<CrewTrikes>()?.TryPose(owner,out var pose)==true)
                    {
                        riding=pose.Riding;
                        if(CargoTrike.InBay(pose.Position,pose.Rotation))
                            bike=ShipMass.VehicleKg(pose.Air,Cells.Ledger.Count(CellPlace.Bay,owner));
                    }
                }
                else if(sounder && Trike!=null)
                {
                    riding=Trike.Riding;
                    if(Trike.Inside) bike=ShipMass.VehicleKg(Trike.Tether.Seconds,Trike.Fitted);
                }

                // A rider's case stays assigned to the rider in the ledger.
                // Only the manifest adds freight, never its visual duplicates.
                float cargo=0;
                var manifest=Freight;
                if(manifest!=null)
                    for(int i=0;i<manifest.Capacity;i++)
                    {
                        var job=manifest[i];
                        if(job==null || job.Stage==FreightStage.Pickup) continue;
                        if(job.Stage==FreightStage.Carried)
                        {
                            bool aboard=job.Carrier==owner && riding ? bike>0 :
                                job.Carrier==FreightPeer ? !Outside :
                                Crew?.Pilot(job.Carrier) is CrewPilot p && p.Aboard==owner && !p.Frame.Outside;
                            if(!aboard) continue;
                        }
                        cargo+=job.Kilograms;
                    }
                // Spares count in the dock, on the deck and in a pilot's hands.
                float spares=0;
                foreach(var cell in Cells.Ledger.All)
                    if(cell.Place is CellPlace.Dock or CellPlace.Deck ? cell.Ship==owner :
                        cell.Place==CellPlace.Hands && (cell.Ship==FreightPeer ? !Outside :
                            Crew?.Pilot(cell.Ship) is CrewPilot q && q.Aboard==owner && !q.Frame.Outside))
                        spares+=FuelCell.Kilograms;
                return new ShipMass(sounder,systems.Water,bike,cargo,spares);
            }
        }
    }
}
