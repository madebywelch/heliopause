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
        public readonly float WaterKg, TrikeKg, CargoKg;
        public float PayloadKg => TrikeKg+CargoKg;
        public float Kilograms => DryKg+WaterKg+PayloadKg;
        public float AccelerationScale => Reference/Kilograms;
        // The wider freighter presents more area to the air. Its aft hold
        // also adds more rotational inertia per kg than a midships rack.
        public float DragScale => AccelerationScale*(sounder?1.10f:1);
        public float TurnScale => Reference/(Kilograms+(sounder?PayloadKg:0));

        internal ShipMass(bool sounder,WaterState water,float trikeKg,float cargoKg)
        {
            this.sounder=sounder;
            WaterKg=(float)(water.Fresh+water.Grey+water.Black);
            TrikeKg=trikeKg;
            CargoKg=cargoKg;
        }

        // Chassis including the empty bottle, fuel at 0.75 kg/L and one
        // kg of breathing gas when the tether supply is full.
        internal static float VehicleKg(float fuel,float air) => 280+.75f*fuel+air/TrikeTether.Capacity;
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
                            bike=ShipMass.VehicleKg(pose.Fuel,pose.Air);
                    }
                }
                else if(sounder && Trike!=null)
                {
                    riding=Trike.Riding;
                    if(Trike.Inside) bike=ShipMass.VehicleKg(Trike.FuelLitres,Trike.Tether.Seconds);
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
                return new ShipMass(sounder,systems.Water,bike,cargo);
            }
        }
    }
}
