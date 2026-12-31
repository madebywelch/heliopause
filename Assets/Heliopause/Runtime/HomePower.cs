using System;
using System.Collections.Generic;

namespace Heliopause
{
    internal enum HomeLever : byte { Off, FromShip, ToShip }

    // One sum for a whole home. Stores in kWh, flows in kW. Whatever stands on
    // the lattice is wired through its frames, so nobody lays a wire.
    internal sealed partial class HomePower
    {
        internal const double Battery=12, Reserve=1.2, BatteryKW=60, Efficiency=.96, CableKW=90, Keep=.25;
        // A soil press lives on what sun and wind have to spare. It never runs
        // on a battery or on a ship, so it leaves nobody in the dark, and a
        // home that has it is worth its panels.
        internal const double PressKW=1.5, Pressing=200; // kg of stock for each kWh.
        internal const double UnitKW=.10, CellKW=.03, FillKW=.80, BreathKW=.36, SuitKW=3.6, LampKW=.015, PanelKW=.02, DoorKW=.005;
        const double Rest=10, Wake=.05; // Seconds of a thin surplus, or kWh in store, before the lamps come back.

        internal struct Store { internal ushort Id; internal double Charge; }
        internal struct Load { internal double Air, Heating, Lights, Press, Heat, Cases; internal float Outside; }
        // What the last step did, for the panel and the crew.
        internal struct Flow { internal double Sun, Wind, Ship, Air, Lights, Charging, Draining, Press, Heat; }

        internal readonly List<Store> Batteries=new(), Reserves=new();
        // Fuel cells in the docks of this home. The cell ledger owns them.
        internal readonly List<FuelCell> Cells=new();
        // Energy on its way in from a ship, and on its way out to one.
        internal double Line { get; private set; }
        internal double Out { get; private set; }
        internal bool Dark { get; private set; }
        internal bool PanelsPowered => !Dark && Now.Lights>0;
        // Part of its load that the air gets, from 0 to 1.
        internal float Share { get; private set; }=1;
        internal float HeaterShare=1;
        internal Flow Now;
        double lit, trend, pressed, heated;
        internal int Presses { get; private set; }
        // Totals of a session. Made and received equal used, given, stored and lost.
        internal double Produced, Received, Used, Given, Lost;

        internal double Capacity => Batteries.Count*Battery+Reserves.Count*Reserve+Cells.Count*FuelCell.Capacity;
        internal double Stored => Sum(Batteries)+Sum(Reserves)+InCells;
        // Stored and in the line. A check adds this up.
        internal double Held => Stored+Line;
        internal float Full => Capacity>0?(float)(Stored/Capacity):0;
        internal int Percent => Capacity<=0 || Stored<=0?0:Stored>=Capacity-1e-6?100:Math.Clamp((int)Math.Round(100*Stored/Capacity),1,99);
        double InCells { get { double sum=0; foreach(var c in Cells) sum+=c.Charge; return sum; } }

        static double Sum(List<Store> list)
        {
            double sum=0;
            foreach(var s in list) sum+=s.Charge;
            return sum;
        }

        internal double Of(ushort battery)
        {
            foreach(var s in Batteries) if(s.Id==battery) return s.Charge;
            return 0;
        }

        // The stores follow the fittings. A new store is empty, or taking one
        // down and setting it up again would fill it. The small reserve in the
        // door of a shelter is filled by the kit that it comes out of.
        internal void Follow(HomeSite site)
        {
            double spilt=0, small=0, before=Stored-Received;
            for(int i=Batteries.Count-1;i>=0;i--)
                if(!site.Fittings.TryGetValue(Batteries[i].Id,out var f) || f.Kind!=HomeKind.Battery) { spilt+=Batteries[i].Charge; Batteries.RemoveAt(i); }
            for(int i=Reserves.Count-1;i>=0;i--)
                if(!site.Parts.TryGetValue(Reserves[i].Id,out var p) || p.Kind!=HomeKind.FieldDoor) { small+=Reserves[i].Charge; Reserves.RemoveAt(i); }
            makers.Clear();
            Presses=0;
            foreach(var f in site.Fittings.Values)
                if(f.Kind==HomeKind.Battery) Add(Batteries,f.Id);
                else if(f.Kind==HomeKind.Press) Presses++;
                else if(HomeShape.Skyward(f.Kind)) makers.Add(f.Id);
            foreach(var p in site.Parts.Values) if(p.Kind==HomeKind.FieldDoor) Add(Reserves,p.Key);
            // The rest of the bank takes what a battery held, as far as it has
            // room. Doors do the same among themselves, so one that is moved
            // keeps its charge.
            Fill(Batteries,Battery,spilt,double.PositiveInfinity);
            Fill(Reserves,Reserve,small,double.PositiveInfinity);
            Crowd(site);
            Lost+=before+Received-Stored;
        }

        static void Add(List<Store> list,ushort id)
        {
            foreach(var s in list) if(s.Id==id) return;
            list.Add(new Store { Id=id });
        }

        // What the reserve in one door still holds.
        internal double Small(ushort door)
        {
            foreach(var s in Reserves) if(s.Id==door) return s.Charge;
            return 0;
        }

        internal void Set(ushort id,bool battery,double charge)
        {
            var list=battery?Batteries:Reserves;
            for(int i=0;i<list.Count;i++)
                if(list[i].Id==id && charge>=0 && charge<=(battery?Battery:Reserve)+1e-9)
                {
                    Received+=charge-list[i].Charge;
                    list[i]=new Store { Id=id, Charge=charge };
                }
        }

        // A guest hears how full the bank is, not each battery in it.
        internal void Level(float bank,float small)
        {
            for(int i=0;i<Batteries.Count;i++) Batteries[i]=new Store { Id=Batteries[i].Id, Charge=bank*Battery };
            for(int i=0;i<Reserves.Count;i++) Reserves[i]=new Store { Id=Reserves[i].Id, Charge=small*Reserve };
        }

        // Equal shares, with a full store's share passed to the others.
        static double Fill(List<Store> list,double most,double kWh,double each)
        {
            double left=kWh;
            Span<double> taken=stackalloc double[list.Count];
            for(int pass=0;pass<4 && left>1e-13;pass++)
            {
                int open=0;
                for(int i=0;i<list.Count;i++) if(list[i].Charge<most && taken[i]<each) open++;
                if(open==0) break;
                double share=left/open;
                for(int i=0;i<list.Count;i++)
                {
                    var s=list[i];
                    double given=Math.Min(share,Math.Min(most-s.Charge,each-taken[i]));
                    if(!(given>0)) continue;
                    s.Charge+=given;
                    taken[i]+=given;
                    left-=given;
                    list[i]=s;
                }
            }
            return kWh-Math.Max(0,left);
        }

        // In proportion to charge, so that all of them reach empty together.
        static double Drain(List<Store> list,double kWh,double keep=0)
        {
            double held=0;
            foreach(var s in list) held+=Math.Max(0,s.Charge-keep);
            if(!(kWh>0 && held>0)) return 0;
            double part=Math.Min(1,kWh/held);
            for(int i=0;i<list.Count;i++)
            {
                var s=list[i];
                s.Charge-=part*Math.Max(0,s.Charge-keep);
                list[i]=s;
            }
            return Math.Min(kWh,held);
        }

        double DrainCells(double kWh)
        {
            double held=InCells;
            if(!(kWh>0 && held>0)) return 0;
            double keep=Math.Max(0,1-kWh/held);
            foreach(var c in Cells) c.Charge*=keep;
            return Math.Min(kWh,held);
        }

        double FillCells(double kWh)
        {
            double left=kWh;
            for(int pass=0;pass<4 && left>1e-13;pass++)
            {
                int open=0;
                foreach(var c in Cells) if(c.Charge<FuelCell.Capacity) open++;
                if(open==0) break;
                double share=left/open;
                foreach(var c in Cells)
                {
                    double given=Math.Min(share,FuelCell.Capacity-c.Charge);
                    if(!(given>0)) continue;
                    c.Charge+=given;
                    left-=given;
                }
            }
            return kWh-Math.Max(0,left);
        }

        static double Room(List<Store> list,double most,double each)
        {
            double room=0;
            foreach(var s in list) room+=Math.Min(each,most-s.Charge);
            return room;
        }
        double CellRoom(double dt) => Math.Min(FuelCells.DockPerSecond*dt,Cells.Count*FuelCell.Capacity-InCells);

        // What the cable should bring in the next step: the load that the sun
        // and the wind leave open, and as much as the stores can take.
        internal double Want(double dt)
        {
            if(!(dt>0) || !double.IsFinite(dt)) return 0;
            double h=dt/3600;
            double room=Room(Reserves,Reserve,double.PositiveInfinity)+(Room(Batteries,Battery,BatteryKW*h*Efficiency)+CellRoom(dt))/Efficiency;
            return Math.Clamp((asked.Air+asked.Heating+asked.Lights+asked.Heat+asked.Cases-made)*h+room-Line,0,CableKW*h);
        }

        internal double CaseKWh { get; private set; }
        Load asked;
        // The crew snapshot carries delivered flows only.
        internal double? Demand { get; private set; }
        double made;

        // The ship has paid for this already.
        internal void Book(double kWh)
        {
            if(!(kWh>0) || !double.IsFinite(kWh)) return;
            Line+=kWh;
            Received+=kWh;
        }

        // Taken by the ship out of what was held ready for it.
        internal void Collect(double kWh) => Out=Math.Max(0,Out-Math.Max(0,kWh));

        // The plug is out. What was still on its way stays at home.
        internal void Unplug()
        {
            Line+=Out;
            Given-=Out;
            Out=0;
        }

        // Sources first, then the ship, batteries, docked cells and last the
        // small reserves. A surplus runs the other way. Room is what a ship
        // on the end of the cable could still take, in kWh.
        internal void Step(double dt,double sun,double wind,in Load load,HomeLever lever=HomeLever.Off,double room=0)
        {
            if(!(dt>0) || !double.IsFinite(dt) || !(sun>=0) || !(wind>=0)) return;
            double h=dt/3600;
            asked=load;
            Demand=load.Air+load.Heating+load.Lights+load.Heat+load.Cases+load.Press;
            made=sun+wind;
            double line=Line, supply=made*h+line, before=Stored;
            double heating=load.Heating*h, air=load.Air*h+heating, lights=load.Lights*h;
            double ready=Math.Min(Sum(Batteries),Batteries.Count*BatteryKW*h)+InCells+Sum(Reserves);
            // The lamps go before the air does, and come back once something is
            // left over. Without the pause they would flicker.
            if(supply+ready<air+lights-1e-12) { Dark=true; lit=0; }
            else if(Dark && ((lit+=dt)>Rest && supply>1.1*(air+lights) || lit>1 && (before>Wake || supply>2*(air+lights)))) Dark=false;
            double need=air+(Dark?0:lights);
            // Only the surplus after essential loads can reach the floor lead.
            CaseKWh=Math.Min(load.Cases*h,Math.Max(0,supply+ready-need));
            double left=need+CaseKWh;
            double direct=Math.Min(supply,left);
            supply-=direct;
            left-=direct;
            double bank=Batteries.Count*BatteryKW*h, drawn=Drain(Batteries,Math.Min(left,bank));
            left-=drawn;
            bank-=drawn;
            double cells=DrainCells(left);
            left-=cells;
            double small=Drain(Reserves,left);
            left=Math.Max(0,left-small);
            if(left<1e-13) left=0;
            // The room heater yields to breathing before the pumps slow.
            HeaterShare=heating>0?(float)Math.Clamp(1-left/heating,0,1):1;
            Share=air>heating?(float)Math.Clamp((air-left)/(air-heating),0,1):1;
            Used+=need+CaseKWh-left;

            // Furnaces take what the lamps leave and the bank down to a quarter, so
            // a melt never costs anybody the light or the air.
            double melt=load.Heat>0 && !Dark?load.Heat*h:0, heat=Math.Min(supply,melt);
            supply-=heat;
            double lent=Drain(Batteries,Math.Min(melt-heat,bank),Battery*Keep);
            bank-=lent;
            drawn+=lent;
            heat+=lent;
            heated+=heat;
            Used+=heat;

            // The presses come first once the bank could last a night.
            double work=load.Press>0 && Sum(Batteries)>=Batteries.Count*Battery*Keep-1e-9?Math.Min(load.Press*h,Math.Min(supply,made*h)):0;
            supply-=work;
            pressed+=work;
            Used+=work;

            double charged=Fill(Reserves,Reserve,supply,double.PositiveInfinity);
            supply-=charged;
            double sent=0;
            if(lever==HomeLever.ToShip && room>Out)
            {
                double most=Math.Min(CableKW*h,room-Out);
                sent=Math.Min(most,supply);
                supply-=sent;
                double own=Drain(Batteries,Math.Min(most-sent,bank),Battery*Keep);
                drawn+=own;
                sent+=own;
                Out+=sent;
                Given+=sent;
            }
            // One part in twenty-five of every charge turns to heat.
            double stored=supply>0?Fill(Batteries,Battery,supply*Efficiency,BatteryKW*h*Efficiency):0;
            supply-=stored/Efficiency;
            double docked=supply>1e-13?FillCells(Math.Min(CellRoom(dt),supply*Efficiency)):0;
            supply=Math.Max(0,supply-docked/Efficiency);
            Docking=docked>0;
            Lost+=(stored+docked)*(1/Efficiency-1);
            charged+=(stored+docked)/Efficiency;
            // The line keeps what no store had room for. The panels just idle.
            Line=Math.Min(supply,line);
            Produced+=made*h-(supply-Line);
            Now=new Flow { Sun=sun, Wind=wind, Ship=(line-Line-sent)/h, Air=(air-left)/h, Lights=(need-air)/h, Charging=charged/h, Draining=(drawn+cells+small)/h, Press=work/h, Heat=heat/h };
            double slope=(Stored-before)/h;
            trend=dt>=60?slope:trend+(slope-trend)*(1-Math.Exp(-dt/3));
        }

        // What the furnaces have been given since the last ask.
        internal double Heated()
        {
            double kWh=heated;
            heated=0;
            return kWh;
        }

        // Whole kilograms that the presses have finished since the last ask.
        internal int Harvest()
        {
            int kg=(int)Math.Min(1e6,pressed*Pressing);
            pressed-=kg/Pressing;
            return kg;
        }

        // True while the docked cells take a charge.
        internal bool Docking { get; private set; }
        // Less than a lamp's worth either way is no direction, and days to come of it no news.
        internal const double Still=.02;
        // Net flow into the stores, smoothed so that a gust does not change the forecast.
        internal double Trend => trend;

        // On a guest's machine the host's word replaces every step.
        internal void Hear(in Flow flow,float share,bool dark,bool docking,double slope)
        {
            Docking=docking;
            Demand=null;
            Now=flow;
            Share=share;
            Dark=dark;
            trend=slope;
        }

        // What hangs on the lamp circuit can run. A home without a load is never Dark.
        internal bool Live => !Dark && (Now.Lights>0 || Stored>0 || Now.Sun+Now.Wind+Now.Ship>0);
        // Hands move a door without power. Its sensor and closer need the grid.
        internal bool Closes(in HomePart door) => door.Is(HomePart.AutoClose) && Live;

        // Rounded as a person would say it.
        internal static string About(double hours)
        {
            if(!(hours>0)) return "0 min";
            double minutes=hours*60;
            if(minutes<57.5) return $"{Math.Max(5,(int)Math.Round(minutes/5)*5)} min";
            if(hours<47.5) return $"{Math.Max(1,(int)Math.Round(hours))} h";
            return hours<=24*99?$"{(int)Math.Round(hours/24)} days":"over 99 days";
        }

        internal string Sentence(HomeLever lever,bool cabled)
        {
            if(Share<.995f) return Share<.01f?"No power. Closed air holds":$"Too little power. Air runs at {100*Share:0}%";
            if(Capacity<=0) return Now.Sun+Now.Wind+Now.Ship>0?"No battery. Runs on what comes in":"No battery";
            if(cabled && lever==HomeLever.ToShip && Now.Ship<-.05) return "Charging the ship";
            if(Stored>=Capacity-.005*Capacity && trend>-Still) return "Full";
            if(trend>Still) return $"Charging. Full in about {About((Capacity-Stored)/trend)}";
            if(trend<-Still) return Stored<=0?"No power. Closed air holds":$"On battery. About {About(Stored/-trend)} left";
            return Stored>0?"Steady":"Empty. Runs on what comes in";
        }
    }
}
