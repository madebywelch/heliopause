using System;

namespace Heliopause
{
    public sealed partial class CargoTrike
    {
        // A flat pair of cells takes 160 seconds from the ship's bus. The
        // charger loses four percent as heat.
        const double ChargePerSecond=.06,AirPerSecond=10;
        const double KWhPerBreathSecond=.002;
        internal const double KWhPerCharge=1/.96;
        internal const double MaxServiceKW=3600*((ChargePerSecond+FuelCells.DockPerSecond)*KWhPerCharge+AirPerSecond*KWhPerBreathSecond);
        public bool Servicing { get; private set; }
        bool ReadyAtPort => Available && Docked && !Powered && !Tether.Connected && Model.CanService;
        bool NeedAir => Tether.Seconds<TrikeTether.Capacity;
        double Room => Fitted*FuelCell.Capacity;
        internal string MountPrompt => Riding ? "" : Servicing ? "R   Disconnect" : "F   Ride";

        internal string ServicePrompt
        {
            get
            {
                if(!Servicing) return !Docked ? "" : Model.CanService ?
                    "R   Connect charger and O2" : "Park closer to port wall for service";
                const string action="R   Disconnect";
                if(charge>=Room && !NeedAir) return action+(Fitted==0?"     No fuel cells":"     Charged")+"     O2 full";
                if(game.Power.ServiceBudget<=0) return action+"     Low ship power";
                if(NeedAir && (game.Atmosphere.Exposed(ShipAir.Room.Cargo) ||
                    game.Atmosphere.Leaking(ShipAir.Room.Cargo))) return action+"     Seal hold for O2";
                if(NeedAir && game.Atmosphere.CargoSeconds<=0) return action+"     Ventilate hold for O2";
                return $"{action}     {(Fitted==0?"No fuel cells":$"Fuel cells {100*charge/Room:0}%")}     O2 {100*Tether.Seconds/TrikeTether.Capacity:0}%";
            }
        }

        internal string ToggleService()
        {
            if(Servicing)
            {
                DisconnectService();
                return "Charger and O2 disconnected";
            }
            if(!Available || !Docked || Powered || Tether.Connected) return "Park trike in hold";
            if(!Model.CanService) return "Park closer to port wall";
            Servicing=true;
            Model.Service(true);
            return "Charger and O2 connected";
        }

        internal void DisconnectService()
        {
            if(!Servicing) return;
            Servicing=false;
            if(Root) Model.Service(false);
        }

        internal void TickService(float dt)
        {
            if(!Servicing) return;
            if(!ReadyAtPort)
            {
                DisconnectService();
                return;
            }
            Model.Service(true);
            // The ramp moves before this tick. The gas solver will see its
            // new aperture later in the same frame. Isolate immediately.
            double before=charge, filled=before;
            Tether.Service(Ramp.Aperture>0 ? null : game.Atmosphere,game.Power,ref filled,dt,Room);
            Ledger.Fill(CellPlace.Bay,game.FreightPeer,filled-before);
        }

        // Charging does not depend on a sealed hold. Give the air compressor
        // first call on the ship's remaining power.
        internal static void Transfer(ShipAir hold,PowerSupply power,ref double charge,ref double air,float dt,
            double room=CellLedger.Bays*FuelCell.Capacity)
        {
            if(power==null || !(dt>0 && float.IsFinite(dt) && charge>=0 && charge<=room &&
                air is >=0 and <=TrikeTether.Capacity)) return;
            if(hold!=null)
            {
                double request=Math.Min(AirPerSecond*dt,Math.Min(hold.CargoSeconds,TrikeTether.Capacity-air));
                double filled=power.SupplyTrike(request,KWhPerBreathSecond);
                hold.ExtractCargoAir(filled);
                air+=filled;
            }
            charge+=power.SupplyTrike(Math.Min(ChargePerSecond*dt,room-charge),KWhPerCharge);
        }
    }
}
