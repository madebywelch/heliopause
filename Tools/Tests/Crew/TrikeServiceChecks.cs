using System;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckTrikeService()
        {
            const ShipAir.Room bay=ShipAir.Room.Cargo;
            var power=new PowerSupply();
            var gas=new ShipAir();
            double charge=0,air=0,share=(double)ShipType.Dray.Volumes.Cabin/ShipType.Dray.Volumes.Hold;
            void Fill(float dt) => CargoTrike.Transfer(gas,ShipType.Dray.Air,power,ref charge,ref air,dt);
            static void Close(double actual,double expected,string reason)
            {
                if(!(Math.Abs(actual-expected)<.0001))
                    throw new InvalidOperationException($"{reason}. Expected {expected}, got {actual}");
            }

            Fill(-1);
            Fill(float.NaN);
            Fill(float.PositiveInfinity);
            Close(power.Charge,PowerSupply.CapacityKWh,"Invalid service tick charged the pack");
            Close(air+charge,0,"Invalid service tick delivered something");

            gas.Step(.01f,100,true,ShipType.Dray.Air,ramp:.1f);
            Fill(1);
            Close(air,0,"Exposed bay supplied oxygen");
            Close(charge,.06,"Charger stalled with open ramp");
            var leak=gas.Capture();
            leak.Exposed=0;
            leak.Leaks=1<<(int)bay;
            if(!gas.Restore(leak)) throw new InvalidOperationException("Invalid test hold");
            Fill(1);
            Close(air,0,"A leaking hold supplied oxygen");
            gas.Reset(101.3f,100);
            power=new PowerSupply();
            charge=0;
            Fill(1);
            Close(air,10,"Compressor throughput");
            Close(charge,.06,"Charger throughput");
            Close(gas.Oxygen(bay),100-10*25d/600*share,"Bottled gas missing from hold balance");
            Close(gas.Pressure(bay),gas.Oxygen(bay)*1.013,"Hold pressure did not follow gas extraction");
            Close(gas.Oxygen(ShipAir.Room.Engineering),100,"Closed bulkhead supplied gas");
            Close(power.Charge,PowerSupply.CapacityKWh-.0825,"Service energy was free");
            power.Tick(1,3,false,0,0);
            Close(power.Draw,300,"Service load absent from helm meter");
            Close(power.Charge,PowerSupply.CapacityKWh-.0825-3d/3600,"Service energy billed twice");
            power.Tick(1,0,false,0,0);
            Close(power.Draw,0,"Idle service load persisted");

            Fill(500);
            Close(air,TrikeTether.Capacity,"Compressor stopped short of a full bottle");
            // One bottle leaves her large hold breathable. A second one meets the limit.
            air=0;
            Fill(500);
            Close(gas.Oxygen(bay),80,"Compressor deprived crew of breathable air");
            Close(air,20*600/(25*share)-TrikeTether.Capacity,"Unventilated bay supplied unlimited oxygen");
            Close(charge,CargoTrike.BatteryKWh,"Charge exceeded capacity");
            double remaining=power.Charge;
            Fill(1);
            Close(power.Charge,remaining,"Stopped line continued billing");
            if(!gas.Capture().Valid) throw new InvalidOperationException("Invalid pressure after extraction");

            power=new PowerSupply();
            gas.Reset(101.3f,100);
            air=charge=0;
            for(int i=0;i<640;i++)
            {
                Fill(.25f);
                gas.Step(.25f,101.3f,true,ShipType.Dray.Air);
                power.Tick(.25,0,false,0,0);
            }
            Close(charge,CargoTrike.BatteryKWh,"Repeated charge");
            Close(air,TrikeTether.Capacity,"Repeated compressor fill");
            Close(power.Charge,PowerSupply.CapacityKWh-12.4,"Combined refill energy");
            Fill(60);
            Close(power.Charge,PowerSupply.CapacityKWh-12.4,"Full service consumed energy");

            power=new PowerSupply();
            power.Tick(3600,2375.99f,false,0,0);
            double budget=power.Charge-24;
            air=charge=0;
            Fill(1);
            Close(air,budget/.002,"Last available power did not go to oxygen");
            Close(charge,0,"Low power delivered free charge");
            Close(power.Charge,24,"Compressor spent the emergency reserve");
            Fill(1);
            Close(air,budget/.002,"Exhausted pack supplied free oxygen");
        }
    }
}
