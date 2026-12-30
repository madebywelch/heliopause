using System;
using static Heliopause.HomePower;

namespace Heliopause
{
    // One occupant in a settled home. No workshop jobs, refills or ship.
    // Copy the stores and brakes so looking ahead cannot change the live yard.
    internal sealed class HomeForecast
    {
        readonly HomePower bank=new();
        readonly HomeSpot at;
        readonly double epoch, weather, lights, air, conditioned;
        readonly (float room,bool lee,bool stopped)[] rotors;
        readonly HomeFitting[] collectors;
        readonly int panels, turbines;
        double elapsed;
        double spilled;

        internal readonly double Stored, Duration;
        internal double Low, Night;
        internal double ShortAt=double.PositiveInfinity;
        internal string Cause;
        internal bool Occupied => conditioned>0;
        internal bool Ready => elapsed>=Duration;

        internal HomeForecast(HomeSite site,double epoch,double weather)
        {
            this.epoch=epoch;
            this.weather=weather;
            at=Spot(site);
            Duration=SolarSystem.DayOf(at.World);
            var power=site.Power;
            bank.Batteries.AddRange(power.Batteries);
            bank.Reserves.AddRange(power.Reserves);
            foreach(var cell in power.Cells) bank.Cells.Add(new FuelCell { Charge=cell.Charge });
            Stored=Low=bank.Stored;
            lights=Lighting(site);
            foreach(var g in site.Air.Rooms)
            {
                if(g.Units==0) continue;
                double idle=UnitKW*g.Units+CellKW*g.Cells;
                air+=idle;
                if(!g.Exposed) conditioned+=idle;
            }
            if(Occupied) air+=BreathKW;
            collectors=new HomeFitting[power.Makers.Count];
            rotors=new (float,bool,bool)[power.Makers.Count];
            foreach(ushort id in power.Makers)
            {
                var f=site.Fittings[id];
                if(f.Kind!=HomeKind.Turbine) { if(!f.Folded) collectors[panels++]=f; }
                else rotors[turbines++]=(power.Room(id),(f.State&HomeFitting.Shade)!=0,(f.State&HomeFitting.Stopped)!=0);
            }
        }

        // Two-minute readings catch changes of wind and the turbine brake.
        // Spread the work across frames only while the page is open.
        internal void Advance()
        {
            for(int i=0;i<128 && !Ready;i++)
            {
                double dt=Math.Min(120,Duration-elapsed);
                var sky=new HomeSky(at,epoch+elapsed,(float)(weather+elapsed));
                if(sky.Star.Direction.y<=0) Night+=dt;
                double sun=0,wind=0;
                for(int j=0;j<panels;j++) sun+=HomeSources.Solar(sky,collectors[j],out _);
                for(int j=0;j<turbines;j++)
                {
                    ref var rotor=ref rotors[j];
                    wind+=HomeSources.Wind(sky,rotor.lee,ref rotor.stopped,out _,rotor.room);
                }
                float outside=WorldClimate.Celsius(at.World,at.Latitude,at.Longitude,at.Height,at.Height,epoch+elapsed);
                double heat=conditioned*WorldClimate.Keep(outside);
                double deficit=air+lights+heat-sun-wind;
                double before=bank.Stored;
                bank.Step(dt,sun,wind,new Load { Air=air+heat, Lights=lights });
                if(deficit<0) spilled+=Math.Max(0,-deficit*dt/3600*Efficiency-(bank.Stored-before));
                if(Cause==null && bank.Dark)
                {
                    bool limited=deficit*dt/3600<=before;
                    ShortAt=elapsed+(limited?0:3600*before/deficit);
                    Cause=limited?"Battery output too low":panels+turbines==0?"No generation":
                        bank.Capacity==0 || spilled>.001?"Too few batteries":
                        heat>=deficit?(outside<5?"Cold raises demand":"Cooling raises demand"):
                        turbines>0 && wind==0?(sky.Density==0?"No wind here":sky.Speed>HomeSources.Release?"Turbines braked":"Too little wind"):
                        panels>0 && sun==0?"No sunlight":turbines==0 || sun>=wind?"Too little sun":"Too little wind";
                    // Step sheds lights for the whole interval. The full load
                    // would have exhausted the store partway through it.
                    if(!limited) Low=0;
                }
                Low=Math.Min(Low,bank.Stored);
                elapsed+=dt;
            }
        }
    }
}
