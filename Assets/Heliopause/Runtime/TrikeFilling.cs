using System;

namespace Heliopause
{
    public sealed partial class CargoTrike
    {
        const double FuelPerSecond=.05,AirPerSecond=10;
        const double KWhPerLitre=12,KWhPerBreathSecond=.002;
        internal const double MaxServiceKW=3600*(FuelPerSecond*KWhPerLitre+AirPerSecond*KWhPerBreathSecond);
        public bool Servicing { get; private set; }
        bool ReadyAtPort => Available && Docked && !Powered && !Tether.Connected && Model.CanService;
        bool NeedAir => Tether.Seconds<TrikeTether.Capacity;

        internal string ServicePrompt
        {
            get
            {
                if(!Servicing) return !Docked ? "" : Model.CanService ?
                    "R   Connect service hose" : "Park closer to port wall for service";
                const string action="R   Disconnect";
                if(fuel>=FuelCapacity && !NeedAir) return action+"     Both tanks full";
                if(game.Power.ServiceBudget<=0) return action+"     Low ship power";
                if(NeedAir && (game.Atmosphere.Exposed(ShipAir.Room.Cargo) ||
                    game.Atmosphere.Leaking(ShipAir.Room.Cargo))) return action+"     Seal hold for O2";
                if(NeedAir && game.Atmosphere.CargoSeconds<=0) return action+"     Ventilate hold for O2";
                return $"{action}     Fuel {fuel:0.00} L     O2 {100*Tether.Seconds/TrikeTether.Capacity:0}%";
            }
        }

        internal string ToggleService()
        {
            if(Servicing)
            {
                DisconnectService();
                return "Service hose disconnected";
            }
            if(!Available || !Docked || Powered || Tether.Connected) return "Park trike in hold";
            if(!Model.CanService) return "Park closer to port wall";
            Servicing=true;
            Model.Service(true);
            return "Service hose connected";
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
            Tether.Service(Ramp.Aperture>0 ? null : game.Atmosphere,game.Power,ref fuel,dt);
        }

        // Separate check valves keep the fuel synthesizer usable in an
        // unsealed hold. Give the air compressor first call on battery power.
        internal static void Transfer(ShipAir hold,PowerSupply power,ref double fuel,ref double air,float dt)
        {
            if(power==null || !(dt>0 && float.IsFinite(dt) && fuel is >=0 and <=FuelCapacity &&
                air is >=0 and <=TrikeTether.Capacity)) return;
            if(hold!=null)
            {
                double request=Math.Min(AirPerSecond*dt,Math.Min(hold.CargoSeconds,TrikeTether.Capacity-air));
                double filled=power.SupplyTrike(request,KWhPerBreathSecond);
                hold.ExtractCargoAir(filled);
                air+=filled;
            }
            fuel+=power.SupplyTrike(Math.Min(FuelPerSecond*dt,FuelCapacity-fuel),KWhPerLitre);
        }
    }
}
