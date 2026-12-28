using System;
using UnityEngine;

namespace Heliopause
{
    public abstract partial class Vehicle
    {
        // A flat pair of cells takes 160 seconds from the ship's bus. The
        // charger loses four percent as heat.
        const double ChargePerSecond=.06,AirPerSecond=10;
        const double KWhPerBreathSecond=.002;
        internal const double KWhPerCharge=1/.96;
        // Both service lines and the cell dock at once.
        internal const double MaxServiceKW=3600*((2*ChargePerSecond+FuelCells.DockPerSecond)*KWhPerCharge+2*AirPerSecond*KWhPerBreathSecond);
        internal bool Servicing { get; private set; }
        internal static bool InRange(VehicleSpec spec,Vector3 p,Quaternion r) => VehicleHold.Freighter.Serves(spec,p,r);
        internal bool CanService => Hold.Serves(Spec,Root.localPosition,Root.localRotation);
        bool ReadyAtPort => Available && Docked && !Powered && !Tether.Connected && CanService;
        bool NeedAir => Tether.Seconds<TrikeTether.Capacity;
        double Room => Fitted*FuelCell.Capacity;
        internal string MountPrompt => Riding ? "" : Servicing ? "R   Disconnect" : "F   "+(Dead?"Push":Spec.Verb);

        internal string ServicePrompt
        {
            get
            {
                if(Dead) return FloodPrompt;
                if(!Servicing) return !Docked ? "" : CanService ?
                    "R   Connect charger and O2" : "The hose does not reach. Park nearer to a reel";
                const string action="R   Disconnect";
                if(charge>=Room && !NeedAir) return action+(Fitted==0?"     No fuel cells":"     Charged")+"     O2 full";
                if(game.Power.ServiceBudget<=0) return action+"     Low ship power";
                if(NeedAir && !game.HullAir.Good && (game.Atmosphere.Exposed(ShipAir.Room.Cargo) ||
                    game.Atmosphere.Leaking(ShipAir.Room.Cargo))) return action+"     Seal hold for O2";
                if(NeedAir && game.Atmosphere.CargoSeconds(game.Hull.Air)<=0) return action+"     Ventilate hold for O2";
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
            if(!Available || !Docked || Powered || Tether.Connected) return $"Park {Spec.Callsign.ToLowerInvariant()} in hold";
            if(!CanService) return "The hose does not reach";
            Servicing=true;
            Frame.Service(true);
            return "Charger and O2 connected";
        }

        internal void DisconnectService()
        {
            if(!Servicing) return;
            Servicing=false;
            if(Root) Frame.Service(false);
        }

        internal void TickService(float dt)
        {
            if(!Servicing) return;
            if(!ReadyAtPort)
            {
                DisconnectService();
                return;
            }
            Frame.Service(true);
            // The ramp moves before this tick. The gas solver will see its
            // new aperture later in the same frame. Isolate immediately, unless
            // the air outside is as good.
            double before=charge, filled=before;
            Tether.Service(Ramp.Aperture>0 && !game.HullAir.Good ? null : game.Atmosphere,game.Hull.Air,game.Power,ref filled,dt,Room);
            Ledger.Fill(CellPlace.Bay,Peer,filled-before,Serial);
        }

        // Charging does not depend on a sealed hold. Give the air compressor
        // first call on the ship's remaining power.
        internal static void Transfer(ShipAir hold,ShipAir.Layout rooms,PowerSupply power,ref double charge,ref double air,float dt,
            double room=CellLedger.Bays*FuelCell.Capacity)
        {
            if(power==null || !(dt>0 && float.IsFinite(dt) && charge>=0 && charge<=room &&
                air is >=0 and <=TrikeTether.Capacity)) return;
            if(hold!=null)
            {
                double request=Math.Min(AirPerSecond*dt,Math.Min(hold.CargoSeconds(rooms),TrikeTether.Capacity-air));
                double filled=power.SupplyTrike(request,KWhPerBreathSecond);
                hold.ExtractCargoAir(rooms,filled);
                air+=filled;
            }
            charge+=power.SupplyTrike(Math.Min(ChargePerSecond*dt,room-charge),KWhPerCharge);
        }
    }
}
