using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Pressure in kPa and filtered oxygen as a percentage of a full reserve
    // at sea level. Exterior gas can supply pressure without being breathable.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Only immutable hull layouts are shared.
    public sealed class ShipAir
    {
        public enum Room { Cabin, Engineering, Cargo, WetRoom }
        internal const double Standard=101.3f;
        const int All=15;
        struct Gas
        {
            public double Pressure, Oxygen;
            public float Leak, Opening;
        }

        readonly Gas[] gas=new Gas[4];
        internal const float Comfort=21;
        // Pressure frames arrive independently of the ship's systems on a visit.
        readonly double[] heat=new double[4];
        public float Celsius(Room room) => (float)heat[(int)room];

        [Serializable]
        internal struct Temperatures
        {
            public float Cabin, Engineering, Cargo, Wet;
            static bool Safe(float value) => value is >=-273.15f and <=1000;
            internal readonly bool Valid => Safe(Cabin) && Safe(Engineering) && Safe(Cargo) && Safe(Wet);
        }

        internal Temperatures TemperaturesNow => new()
        {
            Cabin=Celsius(Room.Cabin), Engineering=Celsius(Room.Engineering),
            Cargo=Celsius(Room.Cargo), Wet=Celsius(Room.WetRoom)
        };

        internal void WarmStart() => Array.Fill(heat,Comfort);

        internal void FollowHeat(Temperatures t)
        {
            heat[(int)Room.Cabin]=t.Cabin;
            heat[(int)Room.Engineering]=t.Engineering;
            heat[(int)Room.Cargo]=t.Cargo;
            heat[(int)Room.WetRoom]=t.Wet;
        }

        int pumps, exposed, leaks;
        float fresh;

        public ShipAir() => Reset((float)Standard,100);

        public enum Control { Hatch, Ramp, Engineering, Cargo, WetRoom }
        public readonly struct Door
        {
            public readonly Control Control;
            public readonly Room A;
            public readonly Room? B; // null is the exterior
            // Where the sill lies between two rooms. Sound passes through there.
            internal readonly Vector3 Sill;
            // Its name in the plan of a hull that has one.
            internal readonly string Leaf;
            // What the crew calls it.
            internal readonly string Title;

            internal Door(Control control,Room a,Room? b=null,Vector3 sill=default,string leaf=null,string title=null)
            {
                Leaf=leaf;
                Title=title;
                Control=control;
                A=a;
                B=b;
                Sill=sill;
            }
        }

        // Part of the deck plan, bounded by the closed leaves of its doors.
        internal readonly struct Zone
        {
            internal readonly Room Room;
            readonly float aft,fore,starboard,port,top;
            internal Zone(Room room,float fore,float starboard=float.PositiveInfinity,float aft=float.NegativeInfinity,float port=float.NegativeInfinity,float top=float.PositiveInfinity)
            {
                Room=room;
                this.aft=aft;
                this.fore=fore;
                this.starboard=starboard;
                this.port=port;
                this.top=top;
            }
            internal bool Holds(Vector3 p) => p.z<fore && p.x<starboard && p.z>=aft && p.x>=port && p.y<top;
        }

        // Each walk-through leaf has one connection, including exterior gates.
        // The first zone that holds a point names its room, and the rest is cabin.
        public sealed class Layout
        {
            readonly Door[] doors;
            readonly Zone[] plan;
            readonly float[] volumes;
            readonly double[] thermalScale=new double[4];
            internal double ThermalScale(Room room) => thermalScale[(int)room];
            internal readonly int Active;
            // Behind the side door.
            internal readonly Room Entry;
            // The door between the hold and the rest, or far aft without a hold.
            internal readonly float Bulkhead=float.NegativeInfinity;

            public readonly ShipType.Rooms Volumes;
            public ReadOnlySpan<Door> Doors => doors;
            public float Volume(Room room) => volumes[(int)room];

            // The hold has no outer door and always breathes the air outside.
            internal readonly bool Airy;

            internal string Leaf(Control control) => Array.Find(doors,door=>door.Control==control).Leaf;
            internal string Title(Control control) => Array.Find(doors,door=>door.Control==control).Title;

            internal Layout(ShipType.Rooms rooms,Door[] doors,Zone[] plan,bool airy=false)
            {
                Airy=airy;
                Volumes=rooms;
                this.doors=doors;
                Entry=Array.Find(doors,door=>door.Control==Control.Hatch).A;
                this.plan=plan;
                foreach(var door in doors) if(door.Control==Control.Cargo) Bulkhead=door.Sill.z;
                volumes=new[] {rooms.Cabin,rooms.Engineering,rooms.Hold,rooms.Washroom};
                for(int i=0;i<volumes.Length;i++)
                {
                    if(volumes[i]<=0) continue;
                    Active|=1<<i;
                    thermalScale[i]=Math.Pow(volumes[i]/15d,1d/3);
                }
            }

            public Room At(Vector3 point)
            {
                foreach(var zone in plan) if(zone.Holds(point)) return zone.Room;
                return Room.Cabin;
            }
        }

        // Match the moving leaves rather than their thicker jambs. Surveyor's
        // three telescoping panels in cabin.py overlap on 56 mm centres.
        internal static readonly Door[] SurveyorDoors={
            new(Control.Hatch,Room.Cabin),
            new(Control.WetRoom,Room.WetRoom,Room.Cabin,new(-.745f,0,-3.1f)),
            new(Control.Engineering,Room.Cabin,Room.Engineering,new(0,0,EngineeringDoor.PlaneFor(false)))
        };
        internal static readonly Zone[] SurveyorPlan={
            new(Room.Engineering,EngineeringDoor.PlaneFor(false)),
            new(Room.WetRoom,-3.6535f,-.689f),new(Room.WetRoom,-3.2765f,-.745f),new(Room.WetRoom,-2.284f,-.801f)
        };
        // Kestrel/Game/aft.py uses a single plane.
        internal static readonly Door[] CutterDoors={
            new(Control.Hatch,Room.Cabin),
            new(Control.WetRoom,Room.WetRoom,Room.Cabin,new(-1.314f,0,-3.31f)),
            new(Control.Engineering,Room.Cabin,Room.Engineering,new(0,0,EngineeringDoor.PlaneFor(true)))
        };
        internal static readonly Zone[] CutterPlan={
            new(Room.Engineering,EngineeringDoor.PlaneFor(true)),new(Room.WetRoom,-1.54f,-1.314f)
        };
        // The hauler's side door opens into the works lock, which stands between
        // the hold and the crew.
        internal static readonly Door[] HaulerDoors={
            new(Control.Hatch,Room.Engineering,leaf:"Crew door"),
            new(Control.WetRoom,Room.WetRoom,Room.Cabin,new(-.236f,0,10.795f),"Toilet door","washroom"),
            new(Control.Engineering,Room.Cabin,Room.Engineering,new(.06f,0,7.723f),"Cell door"),
            new(Control.Cargo,Room.Engineering,Room.Cargo,new(0,0,4.6f),"Hold door"),
            new(Control.Ramp,Room.Cargo,leaf:"Ramp")
        };
        internal static readonly Zone[] HaulerPlan={
            new(Room.Cargo,4.6f),new(Room.Engineering,7.723f),new(Room.WetRoom,11.225f,-.236f,9.70f)
        };

        // The driller's side door opens into the lock, and a second one leads from
        // there to the drill room, which takes the place of a hold and lies open to
        // the air. The bunk lies over the lock.
        internal static readonly Door[] DrillerDoors={
            new(Control.Hatch,Room.Engineering,leaf:"Crew door"),
            new(Control.WetRoom,Room.WetRoom,Room.Cabin,new(1.09f,1.28f,7.84f),"Toilet door","utility room"),
            new(Control.Engineering,Room.Cabin,Room.Engineering,new(.3f,0,4.92f),"Shop door","workshop door"),
            new(Control.Cargo,Room.Engineering,Room.Cargo,new(1.64f,0,4.14f),"Pool door","drill room door"),
            new(Control.Ramp,Room.Cargo)
        };
        internal static readonly Zone[] DrillerPlan={
            new(Room.Cargo,4.14f,top:2.25f),new(Room.Engineering,6.69f,aft:4.14f,port:.3f,top:2.2f),new(Room.WetRoom,7.815f,aft:6.74f,port:.695f)
        };

        // The Heron's bunk has an open ladder to the cab. The store occupies
        // the small-room slot below it. The suspended load has no air of its own.
        internal static readonly Door[] HeronDoors={
            new(Control.Hatch,Room.Engineering,leaf:"Door"),
            new(Control.Engineering,Room.Cabin,Room.Engineering,new(.46f,2.45f,9.72f),"Lock door","inner lock door"),
            new(Control.WetRoom,Room.WetRoom,Room.Cabin,new(.52f,2.45f,7.825f),"Store door","store door")
        };
        internal static readonly Zone[] HeronPlan={
            // The lock leaf runs on the aisle side of the jamb.
            new(Room.Engineering,10.12f,aft:9.32f,port:.425f),new(Room.Engineering,10.46f,aft:9.02f,port:.46f),
            new(Room.WetRoom,8.25f,aft:7.42f,port:.52f,top:4.91f),new(Room.WetRoom,8.96f,aft:8.25f,port:.52f)
        };

        // The van's porch is her lock. Helm and cabin lie before and behind it, each with a
        // door of its own, and the utility room opens to the cabin. The cabin takes the place of
        // a hold: it is the other room behind the lock.
        internal static readonly Door[] VanDoors={
            new(Control.Hatch,Room.Engineering,leaf:"Door"),
            new(Control.WetRoom,Room.WetRoom,Room.Cargo,new(.42f,0,-1.80f),"Door washroom","utility room"),
            new(Control.Engineering,Room.Cabin,Room.Engineering,new(-.10f,0,1.13f),"Door helm","door to the helm"),
            new(Control.Cargo,Room.Engineering,Room.Cargo,new(-.10f,0,-1.13f),"Door cabin","door to the cabin"),
            // The window in her roof. She has no ramp.
            new(Control.Ramp,Room.Cargo)
        };
        internal static readonly Zone[] VanPlan={
            new(Room.WetRoom,-1.13f,aft:-2.68f,port:.42f),new(Room.Cargo,-1.13f),new(Room.Engineering,1.13f)
        };

        static int Bit(Room r) => 1<<(int)r;
        public float Pressure(Room r) => (float)gas[(int)r].Pressure;
        public float Oxygen(Room r) => (float)gas[(int)r].Oxygen;
        public bool Pumping(Room r) => (pumps&Bit(r))!=0;
        public bool Exposed(Room r) => (exposed&Bit(r))!=0;
        public bool Leaking(Room r) => (leaks&Bit(r))!=0;

        internal enum Cause { None, Switch, Door, Leak, Power, Pump }

        // Why a room is not pumped, the first that holds. Without power nobody can tell how the switch stands.
        internal Cause Why(Room room,bool power,bool fan,bool sound) =>
            power && !fan ? Cause.Switch : Exposed(room) ? Cause.Door : Leaking(room) ? Cause.Leak :
            !power ? Cause.Power : !sound ? Cause.Pump : Cause.None;

        [Serializable]
        public struct State
        {
            public bool Present;
            public float CabinPressure, EngineeringPressure, CargoPressure, WetPressure;
            public float CabinOxygen, EngineeringOxygen, CargoOxygen, WetOxygen;
            public int Pumps, Exposed, Leaks;

            static bool Safe(float p,float o) => p is >=0 and <=250 && o is >=0 and <=100 &&
                o*Standard<=100*p+.01;
            public bool Valid => Present && ((Pumps|Exposed|Leaks)&~All)==0 && (Pumps&(Exposed|Leaks))==0 &&
                Safe(CabinPressure,CabinOxygen) && Safe(EngineeringPressure,EngineeringOxygen) &&
                Safe(CargoPressure,CargoOxygen) && Safe(WetPressure,WetOxygen);
        }

        public State Capture() => new()
        {
            Present=true, Pumps=pumps, Exposed=exposed, Leaks=leaks,
            CabinPressure=Pressure(Room.Cabin), CabinOxygen=Oxygen(Room.Cabin),
            EngineeringPressure=Pressure(Room.Engineering), EngineeringOxygen=Oxygen(Room.Engineering),
            CargoPressure=Pressure(Room.Cargo), CargoOxygen=Oxygen(Room.Cargo),
            WetPressure=Pressure(Room.WetRoom), WetOxygen=Oxygen(Room.WetRoom)
        };

        public bool Restore(State state)
        {
            if(!state.Valid) return false;
            gas[(int)Room.Cabin]=new Gas { Pressure=state.CabinPressure,Oxygen=state.CabinOxygen };
            gas[(int)Room.Engineering]=new Gas { Pressure=state.EngineeringPressure,Oxygen=state.EngineeringOxygen };
            gas[(int)Room.Cargo]=new Gas { Pressure=state.CargoPressure,Oxygen=state.CargoOxygen };
            gas[(int)Room.WetRoom]=new Gas { Pressure=state.WetPressure,Oxygen=state.WetOxygen };
            pumps=state.Pumps;
            exposed=state.Exposed;
            leaks=state.Leaks;
            return true;
        }

        public void Reset(float pressure,float oxygen)
        {
            if(!(pressure is >=0 and <=250 && oxygen is >=0 and <=100)) return;
            WarmStart();
            pumps=exposed=leaks=0;
            for(int i=0;i<gas.Length;i++)
                gas[i]=new Gas {Pressure=pressure,Oxygen=Math.Min(oxygen,100*pressure/Standard)};
        }

        // Exposure and pump lockout follow the same paths as the gas.
        static int Connected(int mask,ReadOnlySpan<Door> doors,ReadOnlySpan<float> stroke)
        {
            if(mask==0) return 0;
            int previous;
            do
            {
                previous=mask;
                foreach(var door in doors)
                {
                    if(door.B is not Room other || stroke[(int)door.Control]<=0) continue;
                    int pair=Bit(door.A)|Bit(other);
                    if((mask&pair)!=0) mask|=pair;
                }
            } while(mask!=previous);
            return mask;
        }

        internal static int Reached(Room room,Layout layout,float engineering,float cargo,float wet) =>
            Connected(Bit(room),layout.Doors,stackalloc float[] {0,0,engineering,cargo,wet});

        // The oxygen a room comes to rest at with the rooms its open inner doors
        // reach. Someone in a doorway breathes this within a second, whichever
        // side of the sill they stand on.
        public float Settled(Room room,Layout layout,float engineering=0,float cargo=0,float wet=0)
        {
            int joined=Reached(room,layout,engineering,cargo,wet);
            double oxygen=0,volume=0;
            for(int i=0;i<gas.Length;i++)
            {
                if((joined&(1<<i))==0) continue;
                oxygen+=gas[i].Oxygen*layout.Volume((Room)i);
                volume+=layout.Volume((Room)i);
            }
            return (float)(oxygen/volume);
        }

        void Exchange(Room a,Room b,Layout layout,double apertureTime)
        {
            if(apertureTime<=0) return;
            // Relax without overshoot. Both rooms approach the same
            // volume-weighted mean, even when the smaller room is full.
            double t=1-Math.Exp(-4*apertureTime);
            double va=layout.Volume(a),vb=layout.Volume(b);
            ref var first=ref gas[(int)a];
            ref var second=ref gas[(int)b];
            double dp=(second.Pressure-first.Pressure)*t/(va+vb);
            double air=(second.Oxygen-first.Oxygen)*t/(va+vb);
            double warmth=(heat[(int)b]-heat[(int)a])*t/(va+vb);
            heat[(int)a]+=warmth*vb;
            heat[(int)b]-=warmth*va;
            first.Pressure+=dp*vb;
            second.Pressure-=dp*va;
            first.Oxygen+=air*vb;
            second.Oxygen-=air*va;
        }

        // Share of the flow of a hole that the pump sends after it. Every hole then keeps
        // about 6 kPa over the outside, which nobody can breathe but everybody can hear.
        const double Trickle=.25;

        // Fresh is the oxygen that comes in through an opening, 0 where nobody
        // can breathe the air outside.
        public void Step(float dt,float ambient,bool ventilation,Layout layout,
            float hatch=0,float ramp=0,float engineering=0,float cargo=0,float wet=0,
            IReadOnlyList<HullDamage.Opening> holes=null,float fresh=0,bool landed=false)
        {
            if(!(dt>0) || !float.IsFinite(dt) || !(ambient is >=0 and <=250) || !(fresh is >=0 and <=100)) return;
            this.fresh=fresh;
            ReadOnlySpan<float> stroke=stackalloc float[] {hatch,ramp,engineering,cargo,wet};
            foreach(float v in stroke) if(!(v is >=0 and <=1)) return;
            for(int i=0;i<gas.Length;i++) gas[i].Leak=gas[i].Opening=0;
            int exterior=0;
            foreach(var door in layout.Doors)
            {
                float opening=stroke[(int)door.Control];
                if(door.B!=null || opening<=0) continue;
                gas[(int)door.A].Opening+=opening;
                exterior|=Bit(door.A);
            }
            exposed=Connected(exterior,layout.Doors,stroke);
            int damaged=0;
            if(holes!=null)
                for(int i=0;i<holes.Count;i++)
                {
                    var hole=holes[i];
                    Room room=layout.At(hole.Point);
                    ref var air=ref gas[(int)room];
                    air.Leak=Math.Min(55,air.Leak+hole.Rate);
                    damaged|=Bit(room);
                }
            leaks=Connected(damaged,layout.Doors,stroke);
            pumps=ventilation ? layout.Active&~(exposed|leaks) : 0;

            // Exchange is stable on long frames. Substeps improve agreement
            // across multiple open doors and have a bounded cost after a stall.
            int count=(int)Math.Clamp(Math.Ceiling(dt*30d),1,90);
            double h=dt/(double)count;
            for(int step=0;step<count;step++)
            {
                foreach(var door in layout.Doors)
                    if(door.B is Room other) Exchange(door.A,other,layout,stroke[(int)door.Control]*h);
                for(int i=0;i<gas.Length;i++)
                {
                    var room=(Room)i;
                    var opening=gas[i].Opening;
                    ref var air=ref gas[i];
                    if(opening>0 || air.Leak>0)
                    {
                        double delta=ambient-air.Pressure;
                        double rate=90*opening+air.Leak*Math.Sqrt(Math.Abs(delta)/Standard);
                        double stir=(70*opening+air.Leak*100/Standard)*h;
                        // In breathable air on the pad, let even a torn gasket refill
                        // an empty room in under three seconds. Keep the flight curve aloft.
                        if(landed && fresh>0 && air.Leak>0)
                        {
                            rate=Math.Max(rate,40);
                            stir=Math.Max(stir,40*h);
                        }
                        air.Pressure+=Math.Clamp(delta,-rate*h,rate*h);
                        // In good air on the ground a hole stays silent.
                        if(ventilation && !Exposed(room) && !(landed && fresh>0))
                            air.Pressure+=Math.Clamp(Standard-air.Pressure,0,Trickle*air.Leak*h);
                        air.Oxygen+=Math.Clamp(fresh-air.Oxygen,-stir,stir);
                    }
                    else if(Pumping(room))
                    {
                        air.Pressure+=Math.Clamp(Standard-air.Pressure,-4.2*h,4.2*h);
                        air.Oxygen+=8*h;
                    }
                    else continue;
                    air.Oxygen=Math.Clamp(air.Oxygen,0,Math.Min(100,100*air.Pressure/Standard));
                }
            }
        }

        // The heater needs air to warm, and a room open to the outside only wastes it.
        internal bool Holds(Room room) => !Exposed(room) && Pressure(room)>=2;

        // Like HomeAir.Condition, one thermal mass per room. For equal insulation
        // volume / surface scales with length. A sealed 15 m³ room loses 63% of
        // its temperature difference in 30 minutes, six times slower in vacuum.
        // Pumps play no part in this. The heater is a heat pump and also cools,
        // so one switch decides about temperature. Gains are kW from people and
        // machines in each room.
        internal void Condition(double dt,Layout layout,float outside,bool vacuum,bool heater,ReadOnlySpan<double> gains)
        {
            if(!float.IsFinite(outside)) return;
            for(int i=0;i<heat.Length;i++)
            {
                var room=(Room)i;
                double volume=layout.Volume(room);
                if(volume<=0) continue;
                double scale=layout.ThermalScale(room), thin=vacuum?6:1;
                double hull=1/(1800*scale*thin);
                // A standard puncture rates 25 kPa/s. Even at equal pressure
                // an opening conducts heat. No continuing blast into vacuum.
                double gap=(gas[i].Opening/30+gas[i].Leak/7500)*15/volume/thin;
                double rate=hull+gap, target=outside+2*gains[i]*hull/rate;
                if(heater && Holds(room))
                {
                    // It makes up for an intact hull. A hole works against it.
                    double work=1/((heat[i]<Comfort ? 45 : 120)*scale);
                    rate=work+gap;
                    target=(Comfort*work+outside*gap)/rate;
                }
                heat[i]+=(target-heat[i])*(1-Math.Exp(-dt*rate));
            }
        }

        internal void Breathe(Room room,Layout layout,double demand,float minimum)
        {
            if(Pumping(room) || Exposed(room) || Oxygen(room)<minimum) return;
            ref var air=ref gas[(int)room];
            air.Oxygen=Math.Max(0,air.Oxygen-demand*layout.Volume(Room.Cabin)/layout.Volume(room));
        }

        // The bottle holds seconds of breathing at nominal exertion. Use the
        // original 25 points per ten minutes regardless of the visor limit.
        static double CargoPerSecond(Layout layout) => (25.0/600)*
            layout.Volume(Room.Cabin)/layout.Volume(Room.Cargo);

        // An open hold in good air never runs out. A minute is more than any step takes.
        internal double CargoSeconds(Layout layout) => Exposed(Room.Cargo) || Leaking(Room.Cargo) ? fresh>0 ? 60 : 0 :
            Math.Max(0,gas[(int)Room.Cargo].Oxygen-80)/CargoPerSecond(layout);

        internal void ExtractCargoAir(Layout layout,double seconds)
        {
            if(!(seconds>0 && double.IsFinite(seconds))) return;
            double amount=Math.Min(CargoSeconds(layout),seconds)*CargoPerSecond(layout);
            ref var air=ref gas[(int)Room.Cargo];
            air.Oxygen-=amount;
            air.Pressure-=amount*Standard/100;
        }
    }

    public sealed partial class Expedition
    {
        internal const double BreathDemand=(100-MinimumAir)/CabinEndurance;
        const double BodyKW=.1;
        public ShipAir Atmosphere { get; }=new();
        public ShipAir.Room AirRoom => ObservedHull.Air.At(transform.position);
        // Around the hull and around the player's own head. They can be a
        // mountain apart.
        OutsideAir hullAir, headAir;
        internal ref readonly OutsideAir HullAir => ref hullAir;
        // This breath comes from the open air, out there or through a door.
        internal bool OpenAir => !OnSuit && !Choking && (HomeRoom is HomeAir.Gas gas ? gas.Exposed && Home.Fresh :
            Outside || hullAir.Good && (Atmosphere.Exposed(AirRoom) || Atmosphere.Leaking(AirRoom)));
        internal float OpenOxygen => Outside?headAir.Oxygen:hullAir.Oxygen;
        // The sea, half a hand before it reaches the chin.
        bool Drowning => Waters.Under(transform.position+transform.up*(Height-.35f))>0;
        // In a closed room of a home its own air unit does the work.
        HomeAir.Gas HomeRoom => Outside?Home?.Gas:null;
        internal bool Pumping => HomeRoom is HomeAir.Gas gas ? gas.Pumping : Atmosphere.Pumping(AirRoom);

        void SimulateAir(float dt)
        {
            var layout=Hull.Air;
            float ambient=AmbientPressure;
            Atmosphere.Step(dt,ambient,systems.IsOn("Ventilation") && damage.Integrity>0,layout,
                hatch:Mathf.Max(HatchAperture,Bleeds(layout.Entry)?Bleed:0),
                ramp:layout.Airy?1:Mathf.Max(Skylight?.Aperture??SternDraught,Bleeds(ShipAir.Room.Cargo)?Bleed:0),engineering:Bay.Door.Aperture,
                cargo:Bay.CargoDoor?.Aperture??0,wet:joinery.WetAperture,holes:damage.Leaks,fresh:hullAir.Fresh,
                landed:!InOrbit && !Hovering && !WaterSite);
            double demand=BreathDemand*dt;
            Span<double> gains=stackalloc double[4];
            gains[(int)ShipAir.Room.Cabin]=systems.WasteHeat;
            void Live(Vector3 at,Span<double> warm)
            {
                var room=layout.At(at);
                warm[(int)room]+=BodyKW;
                Atmosphere.Breathe(room,layout,demand,MinimumAir);
            }
            if(!Outside) Live(transform.position,gains);
            if(Crew?.Active==true)
                foreach(var p in Crew.Pilots)
                    if(p.Peer!=Crew.LocalPeer && p.Aboard==Crew.LocalPeer && !p.Frame.Outside) Live(p.Frame.Feet,gains);
            Atmosphere.Condition(dt,layout,Elements.HullOutside,InOrbit || ambient<2,systems.Heating,gains);
        }

        public void RestoreAir(ShipAir.State state)
        {
            if(Atmosphere.Restore(state)) RefreshAir();
        }

        public static bool NeedsSuit(bool exposed,float breath,float pressure,bool bare) =>
            exposed || !OutsideAir.Breathable(breath,pressure,bare);

        internal float AmbientPressure => WorldAtmosphere.Pressure(OceanWorld.World,Altitude,weather.Airflow.PressureSeverity);

        // Judge the air after open rooms mix, so the visor and the lamps
        // agree even while crossing a sill.
        bool RoomNeedsSuit(ShipAir.Room room,bool bare)
        {
            float breath=Atmosphere.Settled(room,ObservedHull.Air,Bay.Door.Aperture,
                Bay.CargoDoor?.Aperture??0,joinery.WetAperture);
            return NeedsSuit(Atmosphere.Exposed(room) && !hullAir.Good,breath,Atmosphere.Pressure(room),bare);
        }

        void DoorLamps(bool bare)
        {
            var layout=ObservedHull.Air;
            foreach(var door in layout.Doors)
            {
                var plate=door.Control switch
                {
                    ShipAir.Control.Hatch => steps?.DoorPanel,
                    ShipAir.Control.Ramp => Skylight?.Panel,
                    ShipAir.Control.Engineering => Bay.Door.Panel,
                    ShipAir.Control.Cargo => Bay.CargoDoor?.Panel,
                    ShipAir.Control.WetRoom => joinery.WetPanel,
                    _ => null
                };
                if(plate==null) continue;
                plate.PowerDoor(Power.Live);
                if(Power.Live && door.B is ShipAir.Room other)
                    plate.ShowAir(layout,door.A,!RoomNeedsSuit(door.A,bare),!RoomNeedsSuit(other,bare));
            }
        }

        internal void RefreshAir()
        {
            var room=AirRoom;
            // Two metres over the deck a hatch is under water.
            hullAir.Read(OceanWorld.World,Altitude,weather.Airflow,InOrbit || WaterSite && Local.WaveHeight-Local.Position.y>2,hullAir.Good);
            cabinOxygen=Atmosphere.Oxygen(room);
            float pressure=Atmosphere.Pressure(room);
            bool bare=!OnSuit && !Choking;
            if(HomeRoom is HomeAir.Gas gas)
            {
                cabinOxygen=gas.Oxygen;
                OnSuit=!OutsideAir.Breathable(CabinOxygen,(float)gas.Pressure,bare);
            }
            else if(Outside)
            {
                float altitude=InOrbit?Altitude:Local.Position.y+(Rotation*(transform.position+transform.up*Height)).y;
                headAir.Read(OceanWorld.World,altitude,weather.LocalAir,InOrbit || Drowning,bare);
                if(headAir.Good) cabinOxygen=headAir.Fresh;
                OnSuit=!headAir.Good;
            }
            else OnSuit=RoomNeedsSuit(room,bare);
            DoorLamps(bare);
            Breathe();
            damage.ReadPressure(pressure,AmbientPressure);
        }
    }
}
