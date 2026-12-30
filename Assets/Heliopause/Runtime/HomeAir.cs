using System;
using System.Collections.Generic;

namespace Heliopause
{
    // The ship's own gas on a changing plan. Pressure in kPa, filtered oxygen
    // as a percentage of a full reserve. One cell of a room is one share.
    internal sealed class HomeAir
    {
        internal const double Standard=101.3;
        internal const float Breathable=OutsideAir.Least;
        const double FillOxygen=4, FillPressure=4.2, Spill=18, Porch=3;

        internal sealed class Gas
        {
            internal double Pressure, Oxygen;
            // Both conditioning and crew snapshots supply readings. A paused feed
            // is different from a fresh reading at the same temperature.
            double celsius;
            internal int Readings { get; private set; }
            internal double Celsius
            {
                get => celsius;
                set { celsius=value; Readings++; }
            }
            internal HomeShape.Room Room;
            internal ushort Heater;
            internal int Target;
            internal bool Cooling, Blocked;
            internal const double COP=2;
            // Signed heat into the room per electrical kW.
            internal double HeatPerKW => Cooling?-COP:1;
            internal double Exhaust(double kw) => Cooling?kw*(COP+1):0;
            internal bool Venting, ThroughDoor;
            internal Gas Forecast;
            internal Gas Copy() => (Gas)MemberwiseClone();

            // Until a bed supplies its own band, use the habitat's 5 C coping margin.
            internal double Limit => Target-5;
            internal string HeatFault(double outside,float share)
            {
                if(Target==0) return null;
                if(Blocked) return "Outlet blocked";
                if(Venting) return "Open to outside";
                if(ThroughDoor) return "Leak via door";
                if(share<.999f && Demand(outside,0)>0) return share<.01f?"No power":"Low power";
                if(Loss*(Target-outside)/HeatPerKW>MaxKW) return Cooling?"Cooler too small":"Heater too small";
                if(Cooling) return null;
                return Celsius<=Limit?"Room cold":null;
            }

            internal double Loss; // kW per degree
            // Match the unpowered shell's 60 second time constant.
            internal double Mass => .004*60*Cells; // kW seconds per degree
            internal double Demand(double outside,double seconds) =>
                Target==0 || Blocked?0:Math.Clamp((Loss*(Target-outside)+Mass*(Target-Celsius)/Math.Max(10,seconds))/HeatPerKW,0,MaxKW);

            // Holding cost from sunset to sunrise, excluding initial warm-up.
            internal double Night(in WorldClimate.Day day)
            {
                const int samples=32;
                double hours=day.Length/7200, sum=0;
                for(int i=0;i<samples;i++)
                {
                    double outside=day.At(day.Sunset+(i+.5)*day.Length/(2*samples));
                    sum+=Math.Clamp(Loss*(Target-outside)/HeatPerKW,0,MaxKW);
                }
                return sum*hours/samples;
            }

            internal int Units;      // Air units and shelter doors standing in it.
            internal bool Exposed;   // Joined to the open air through a door.
            internal bool Pumping;
            internal int Cells => Room.Cells.Count;

            // In a sealed room pressure raises the oxygen cap faster than the pump adds oxygen.
            internal double SecondsToOpen(float share) =>
                (OutsideAir.Ample-Oxygen)*Cells/(FillOxygen*Units*share);
        }

        // A door joins two rooms, or a room and the open air.
        internal struct Door { internal ushort A, B; internal float Aperture; }
        internal const ushort Outdoors=ushort.MaxValue;

        readonly List<Gas> rooms=new();
        readonly Dictionary<ushort,Gas> cells=new();
        internal IReadOnlyList<Gas> Rooms => rooms;
        // Pressure of the ground outside, for cells that have just been closed in.
        internal double Ambient=94;

        internal Gas Of(ushort room)
        {
            foreach(var g in rooms) if(g.Room.Id==room) return g;
            return null;
        }
        internal Gas At(HomeShape.Room room) => room==null?null:Of(room.Id);

        // A new plan takes the mean of its cells. Splitting or joining rooms
        // neither makes nor loses air, and a new room starts with outside air.
        // Fresh is the oxygen in that, 0 where nobody can breathe it.
        internal void Follow(List<HomeShape.Room> plan,double fresh,double outside)
        {
            cells.Clear();
            foreach(var g in rooms) foreach(var cell in g.Room.Cells) cells[cell]=g;
            rooms.Clear();
            foreach(var room in plan)
            {
                double pressure=0, oxygen=0, temperature=0;
                foreach(var cell in room.Cells)
                {
                    cells.TryGetValue(cell,out var g);
                    pressure+=g?.Pressure??Ambient;
                    oxygen+=g?.Oxygen??fresh;
                    temperature+=g?.Celsius??outside;
                }
                rooms.Add(new Gas { Room=room, Pressure=pressure/room.Cells.Count, Oxygen=oxygen/room.Cells.Count, Celsius=temperature/room.Cells.Count });
            }
        }

        internal const int MaxTarget=40;
        internal const double MaxKW=2;
        internal readonly List<(Gas A,Gas B)> Passages=new();

        internal void ResetHeat()
        {
            preview=null;
            Passages.Clear();
            foreach(var g in rooms)
            {
                g.Heater=0;
                g.Cooling=g.Blocked=false;
                g.Target=0;
                g.Venting=g.ThroughDoor=false;
                g.Forecast=null;
                g.Loss=.004*g.Cells;
            }
        }

        // Trace exterior openings only when the plan changes. A porch passes
        // the warning on, but only its own shell gets the extra heat loss.
        internal void TraceLeaks()
        {
            bool changed;
            do
            {
                changed=false;
                foreach(var (a,b) in Passages)
                {
                    bool left=a.Venting || a.ThroughDoor, right=b.Venting || b.ThroughDoor;
                    if(left==right) continue;
                    (left?b:a).ThroughDoor=true;
                    changed=true;
                }
            } while(changed);
        }

        // Run the same thermostat and door mixing on a private copy, holding
        // weather and supply fixed. Reuse the plan until a wall or door changes.
        HomeAir preview;
        internal const int Horizon=180;
        internal double SecondsToLimit(Gas room,double outside,float air,float heat)
        {
            if(room.Celsius<=room.Limit) return 0;
            if(room.Forecast==null)
            {
                preview=new HomeAir();
                foreach(var g in rooms) preview.rooms.Add(g.Forecast=g.Copy());
                foreach(var (a,b) in Passages) preview.Passages.Add((a.Forecast,b.Forecast));
            }
            foreach(var g in rooms)
            {
                g.Forecast.Celsius=g.Celsius;
                g.Forecast.Units=g.Units;
                g.Forecast.Exposed=g.Exposed;
            }
            const double step=.25;
            for(double t=step;t<=Horizon;t+=step)
            {
                preview.Condition(step,outside,air,heat);
                if(room.Forecast.Celsius<=room.Limit) return t;
            }
            return double.PositiveInfinity;
        }

        internal double Heating(double seconds,double outside)
        {
            double kw=0;
            foreach(var g in rooms) kw+=g.Demand(outside,seconds);
            return kw;
        }

        // One thermal mass per room. In a minute an unpowered shell loses
        // 63% of the difference to outside. Full conditioning recovers in
        // seconds. Blend rates so a weak supply never snaps the temperature.
        internal const double Comfort=20;
        internal void Condition(double seconds,double outside,float share,float heaterShare=0)
        {
            foreach(var g in rooms)
            {
                if(g.Target>0)
                {
                    // Implicit heat loss keeps a long step away stable. At the
                    // target the delivered watts exactly replace the loss.
                    double kw=g.Demand(outside,seconds)*heaterShare;
                    g.Celsius+=seconds*(kw*g.HeatPerKW+g.Loss*(outside-g.Celsius))/(g.Mass+seconds*g.Loss);
                    continue;
                }
                double power=g.Units>0 && !g.Exposed?share:0;
                double leak=(1-power)/60, active=power/10, rate=leak+active;
                double target=(outside*leak+Comfort*active)/rate;
                g.Celsius+=(target-g.Celsius)*(1-Math.Exp(-seconds*rate));
            }
            foreach(var (a,b) in Passages)
            {
                double mix=(b.Celsius-a.Celsius)*(1-Math.Exp(-seconds/4))/(a.Cells+b.Cells);
                a.Celsius+=mix*b.Cells;
                b.Celsius-=mix*a.Cells;
            }
        }

        internal void Set(ushort room,double pressure,double oxygen)
        {
            if(Of(room) is not Gas g || !(pressure is >=0 and <=250) || !(oxygen is >=0 and <=100)) return;
            g.Pressure=pressure;
            g.Oxygen=Math.Min(oxygen,100*pressure/Standard);
        }

        internal void CatchUp(double away,double ambient,List<Door> doors,float supply,double fresh)
        {
            // Open doors and torn panels pass air even when the pumps are off.
            if(!(supply>.01f) && !doors.Exists(d => d.Aperture>0 && d.A!=d.B)) return;
            const int steps=64;
            double time=Math.Min(away,512*30);
            for(int i=0;i<steps;i++) Step(time/steps,ambient,doors,supply,fresh);
        }

        // Supply runs from 0 to 1, the share of the power the units ask for.
        internal void Step(double dt,double ambient,IReadOnlyList<Door> doors,float supply,double fresh=0)
        {
            if(!(dt>0) || !double.IsFinite(dt) || !(ambient is >=0 and <=250) || !(fresh is >=0 and <=100)) return;
            Ambient=ambient;
            foreach(var g in rooms) g.Exposed=false;
            foreach(var d in doors)
                if(d.Aperture>0 && (d.A==Outdoors)!=(d.B==Outdoors) && Of(d.A==Outdoors?d.B:d.A) is Gas g) g.Exposed=true;
            foreach(var g in rooms) g.Pumping=g.Units>0 && supply>0 && !g.Exposed;
            int count=(int)Math.Clamp(Math.Ceiling(dt*30),1,90);
            double h=dt/count;
            for(int step=0;step<count;step++)
            {
                foreach(var d in doors)
                {
                    if(d.Aperture<=0) continue;
                    var a=d.A==Outdoors?null:Of(d.A);
                    var b=d.B==Outdoors?null:Of(d.B);
                    if(a!=null && b!=null && a!=b) Exchange(a,b,4*d.Aperture*h);
                    else if((a==null)!=(b==null))
                    {
                        // Slow enough to walk through. The stir at a door reaches
                        // no deeper into a hall than into a hut, so even one cell
                        // keeps most of its air when somebody goes out.
                        var g=a??b;
                        double lost=Spill*d.Aperture*h/(g.Cells+Porch);
                        g.Oxygen+=Math.Clamp(fresh-g.Oxygen,-lost,lost);
                        g.Pressure+=Math.Clamp(ambient-g.Pressure,-lost,lost);
                    }
                }
                foreach(var g in rooms)
                {
                    if(g.Pumping)
                    {
                        double rate=supply*g.Units*h/g.Cells;
                        g.Pressure+=Math.Clamp(Standard-g.Pressure,-FillPressure*rate,FillPressure*rate);
                        g.Oxygen+=FillOxygen*rate;
                    }
                    g.Oxygen=Math.Clamp(g.Oxygen,0,Math.Min(100,100*g.Pressure/Standard));
                }
            }
        }

        // Both rooms approach the same mean, however unequal they are.
        static void Exchange(Gas a,Gas b,double time)
        {
            double t=1-Math.Exp(-time);
            int all=a.Cells+b.Cells;
            double dp=(b.Pressure-a.Pressure)*t/all, air=(b.Oxygen-a.Oxygen)*t/all;
            a.Pressure+=dp*b.Cells;
            b.Pressure-=dp*a.Cells;
            a.Oxygen+=air*b.Cells;
            b.Oxygen-=air*a.Cells;
        }
    }
}
