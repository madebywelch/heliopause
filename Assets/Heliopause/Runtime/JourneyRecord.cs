using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    internal sealed class JourneyRecord
    {
        internal const int Schema=1;
        public int Version;
        public uint Seed;
        // Saves from before ship numbers have only the flag. It is still
        // written, so that the build before this one can open these two ships.
        public int Ship;
        public bool Sounder;
        public int Credits, Focus;
        public Shipment[] Cargo;
        public Inventory.Tool[] Slots;
        public int Selected;
        public double Reserve, Suit, Oxygen;
        public int Target;
        // Older saves always held a target, chosen by the pilot or not.
        public bool Plotted;
        public List<SurfacePinRecord> SurfacePins;
        public double Epoch;
        public float Weather;
        public Mooring Port;
        public double Charge;
        public bool ReactorOn, Cooling;
        public float Heat, Integrity, Pressure;
        public ShipAir.State Air;
        public WaterState Tanks;
        public float TrikeAir;
        public TrikeRecord Trike;
        public FuelCell[] Cells;
        public int LostGear;
        public Vector3 FrameAnchor;
        public bool FrameEroded;
        public HullDamage.StrikeRecord[] Strikes;

        // Null for a ship this build does not know.
        internal ShipType Hull => Ship==0?ShipType.Of(Sounder):ShipType.Find(Ship);
        // Builds from before ship numbers would fly any later ship as a Kestrel.
        // Its saves carry a version they refuse.
        internal static int SchemaFor(int ship) => ship>ShipType.Sounder.Id?2:Schema;

        internal bool Valid()
        {
            var hull=Hull;
            if(hull==null || Sounder!=(hull==ShipType.Sounder)) return false;
            int capacity=hull.Bays;
            if(Version!=SchemaFor(Ship) || !Port.Valid || (uint)Target>=OceanWorld.WorldCount ||
                !SurfacePinRecord.Valid(SurfacePins) ||
                !(Epoch is >=0 and <=1e10 && Weather is >=0 and <=1e10f &&
                  Charge is >=0 and <=PowerSupply.CapacityKWh && Heat is >=0 and <=1 &&
                  Integrity is >=0 and <=100 && FrameAnchor.sqrMagnitude<10000 &&
                  Pressure is >=0 and <=250 && LostGear is >=0 and <=15 &&
                  Suit is >=0 and <=600 && Oxygen is >=0 and <=100 && Credits>=0) ||
                Air.Present && (!Air.Valid || !Tanks.Valid || !(TrikeAir is >=0 and <=TrikeTether.Capacity)) ||
                !Trike.Valid(hull.Trike) || !CellRecord.Valid(Cells,hull.Trike) || !Inventory.ValidPack(this) || Strikes==null || Strikes.Length>HullDamage.Limit ||
                Cargo==null || Cargo.Length>capacity) return false;
            foreach(var strike in Strikes) if(!strike.Valid) return false;
            foreach(var cargo in Cargo)
                if(cargo==null || cargo.Carrier>0 ||
                    cargo.Stage==FreightStage.Secured && !cargo.LoadedOnce ||
                    cargo.Stage==FreightStage.Pickup && cargo.LoadedOnce) return false;
            return new CourierManifest().Restore(Cargo,Credits,capacity,Focus);
        }
    }

    // Personal landmarks stay in planet-fixed radians. Never derive them from
    // a freight contract, a local terrain tile or the current flight target.
    [Serializable]
    internal struct SurfacePinRecord
    {
        public int World;
        public double Latitude, Longitude;

        internal static bool Valid(List<SurfacePinRecord> pins)
        {
            if(pins==null) return true; // Journeys written before surface pins.
            if(pins.Count>OceanWorld.WorldCount*StarMap.SurfacePinLimit) return false;
            for(int i=0;i<pins.Count;i++)
            {
                var pin=pins[i];
                if(!StarMap.ValidSurfacePin(pin.World,pin.Latitude,pin.Longitude)) return false;
                int count=1;
                for(int j=0;j<i;j++)
                {
                    var prior=pins[j];
                    if(prior.World!=pin.World) continue;
                    if(++count>StarMap.SurfacePinLimit ||
                        prior.Latitude==pin.Latitude && prior.Longitude==pin.Longitude) return false;
                }
            }
            return true;
        }
    }

    public sealed partial class StarMap
    {
        internal void CapturePins(JourneyRecord state)
        {
            state.SurfacePins=new(OceanWorld.WorldCount);
            // Replaying the entries oldest first tracks the last selected
            // landmark on each world without a separate active-pin index.
            for(int world=0;world<OceanWorld.WorldCount;world++)
                for(int i=0;i<SurfacePinCount(world);i++)
                    if(TrySurfacePin(world,i,out double lat,out double lon))
                        state.SurfacePins.Add(new SurfacePinRecord {World=world,Latitude=lat,Longitude=lon});
        }

        internal void RestorePins(List<SurfacePinRecord> pins)
        {
            ClearSurfacePins();
            if(pins==null) return;
            foreach(var pin in pins) SetSurfacePin(pin.World,pin.Latitude,pin.Longitude);
        }
    }

    // Every cell of a solo journey belongs to the one ship. Saves from before
    // the cells have none and keep a single charge in the trike's record.
    internal static class CellRecord
    {
        internal static bool Valid(FuelCell[] cells,bool sounder)
        {
            if(!(cells?.Length>0)) return true;
            if(!sounder || !CellLedger.Valid(cells)) return false;
            foreach(var cell in cells) if(cell.Home!=0 || cell.Ship>0) return false;
            return true;
        }
    }

    [Serializable]
    internal struct TrikeRecord
    {
        public bool Present, Parked;
        // Read from older saves only. First litres out of eight, then the
        // charge of a fixed battery, flagged so that zero can mean flat.
        public float Fuel, Charge;
        public bool Electric;
        public Vector3 Position;
        public Quaternion Rotation;

        const float FormerTank=8;

        // The earliest saves have neither field. A saved zero is a flat battery.
        internal readonly float KWh => !Present ? CargoTrike.BatteryKWh :
            Electric ? Charge : Fuel/FormerTank*CargoTrike.BatteryKWh;

        internal readonly bool Valid(bool sounder) => !Present ? !Parked && Fuel==0 && Charge==0 :
            sounder && Fuel is >=0 and <=FormerTank && Charge is >=0 and <=CargoTrike.BatteryKWh &&
            (!Parked || Quaternion.Dot(Rotation,Rotation) is >.999f and <1.001f &&
                CargoTrike.InBay(Position,Rotation));

        internal static TrikeRecord Capture(CargoTrike trike)
        {
            if(trike==null) return default;
            var record=new TrikeRecord { Present=true };
            // Continue always returns to the last safe landing. Only a
            // dismounted vehicle inside the bay has a pose tied to that deck.
            if(trike.Root && trike.Docked)
            {
                record.Position=trike.Root.position;
                record.Rotation=trike.Root.rotation;
                record.Parked=true;
            }
            return record;
        }

        internal readonly void Restore(CargoTrike trike,float oxygen)
        {
            if(trike==null) return;
            // Keep the air reserve, never a live service or suit connection.
            trike.DisconnectService();
            trike.Tether.Restore(oxygen);
            if(Parked && !trike.RestorePark(Position,Rotation))
                Debug.LogWarning("Saved trike position unavailable. Using the default cargo berth.");
        }
    }

    [Serializable]
    internal struct Mooring
    {
        public int World;
        public double East, North;
        public float Deck;
        public Quaternion Pose;

        internal bool Valid => (uint)World<OceanWorld.WorldCount &&
            Math.Abs(East)<=OceanWorld.Radius*Math.PI*.5+.01 && Math.Abs(North)<=OceanWorld.Radius*Math.PI+.01 &&
            Deck is >=-100 and <=10000 && Quaternion.Dot(Pose,Pose) is >.999f and <1.001f &&
            (Pose*Vector3.up).y>0;
    }

    public readonly partial struct LandingSite
    {
        internal static LandingSite Recover(Mooring port)
        {
            if(!OceanWorld.TryLand(port.World,port.East,port.North,out float deck,out var up))
                return Current; // Terrain generator changed. Use the seeded home clearing.
            Reserve(null);
            ReservationEpoch++;
            // Craters are local to a flight. Re-seat the ship if the old mark
            // would have put the landing gear below the regenerated surface.
            bool intact=Mathf.Abs(deck-port.Deck)<.6f;
            // A dune can stand where an older generator left level ground.
            if(!intact && up.y<.985f && Level(port,out var shifted)) return Current=shifted;
            var normal=intact?port.Pose*Vector3.up:up;
            var heading=Quaternion.FromToRotation(port.Pose*Vector3.up,normal)*port.Pose*Vector3.forward;
            return Current=new LandingSite(port.World,port.East,port.North,intact?port.Deck:deck,normal,heading);
        }

        // The nearest surveyed clearing, on a spiral out to about a kilometre.
        static bool Level(Mooring port,out LandingSite site)
        {
            const int step=OceanWorld.Spacing;
            for(int i=0;i<1200;i++)
            {
                double range=30*Math.Sqrt(i), angle=i*2.39996323;
                int x=(int)Math.Round((port.East+Math.Cos(angle)*range)/step)*step;
                int z=(int)Math.Round((port.North+Math.Sin(angle)*range)/step)*step;
                float y=OceanWorld.IntactHeight(port.World,x,z,0);
                if(y>=3 && Survey(port.World,x,z,y,out site,out _)) return true;
            }
            site=default;
            return false;
        }
    }

    public sealed partial class Inventory
    {
        internal static bool ValidPack(JourneyRecord data)
        {
            if(data.Slots?.Length!=SlotCount || (uint)data.Selected>=SlotCount ||
                !(data.Reserve is >=0 and <=Cartridge)) return false;
            int present=0;
            foreach(var tool in data.Slots)
            {
                if(tool==Tool.None) continue;
                if(tool is <Tool.Cartridge or >Tool.Detector || (present & (1<<(int)tool))!=0) return false;
                present|=1<<(int)tool;
            }
            return present==((1<<(int)Tool.Cartridge)|(1<<(int)Tool.Monocular)|(1<<(int)Tool.Detector));
        }

        internal void Capture(JourneyRecord state)
        {
            state.Slots=(Tool[])slots.Clone();
            state.Selected=Selected;
            state.Reserve=Reserve;
        }

        internal void Restore(JourneyRecord state)
        {
            Reset();
            state.Slots.CopyTo(slots,0);
            Selected=state.Selected;
            Reserve=state.Reserve;
            CountStored();
        }
    }

    public sealed partial class PowerSupply
    {
        internal double Charge => energy;
        internal void Restore(JourneyRecord state)
        {
            energy=state.Charge;
            // Resume parked with the drive shut down. Keep thermal lockout.
            Reactor?.Follow(new CrewFrame { ReactorOn=state.ReactorOn, ReactorHeat=state.Heat,
                ReactorCooling=state.Cooling });
        }
    }

    public sealed partial class HullDamage
    {
        [Serializable]
        internal struct StrikeRecord
        {
            public Vector3 Point, Normal;
            public float Speed;
            public bool Direct, Patched;
            internal bool Valid => Point.sqrMagnitude<10000 && Normal.sqrMagnitude is >.99f and <1.01f &&
                Speed>2 && float.IsFinite(Speed);
        }

        // Reapply contacts rather than serializing modified vertex buffers.
        // A long scrape can produce many tiny overlapping dents.
        internal const int Limit=64;
        readonly List<StrikeRecord> strikes=new();
        void RecordStrike(Vector3 point,Vector3 normal,float speed,bool direct)
        {
            if(strikes.Count==Limit)
            {
                int weakest=0;
                for(int i=1;i<Limit;i++) if(strikes[i].Speed<strikes[weakest].Speed) weakest=i;
                if(speed<=strikes[weakest].Speed) return;
                strikes.RemoveAt(weakest);
            }
            strikes.Add(new StrikeRecord { Point=point,Normal=normal,Speed=speed,Direct=direct });
        }

        internal void Capture(JourneyRecord state)
        {
            state.Integrity=Integrity;
            state.FrameAnchor=FrameAnchor;
            state.FrameEroded=FrameEroded;
            state.LostGear=0;
            state.Pressure=Pressure;
            state.Strikes=strikes.ToArray();
            for(int i=0;i<broken.Length;i++) if(broken[i]) state.LostGear|=1<<i;
        }

        internal void Restore(JourneyRecord state)
        {
            Pressure=state.Pressure;
            ambient=WorldAtmosphere.Pressure(OceanWorld.World,game.Altitude,game.weather.Airflow.PressureSeverity);
            strikes.AddRange(state.Strikes);
            foreach(var hit in strikes) Strike(hit.Point,hit.Normal,hit.Speed,hit.Direct,true,hit.Patched);
            for(int i=0;i<broken.Length;i++)
            {
                if((state.LostGear & (1<<i))==0) continue;
                broken[i]=true;
                LegsIntact--;
                foreach(var part in gear.Parts(i)) part.gameObject.SetActive(false);
            }
            gear.Refresh();
            Integrity=state.Integrity; // Includes fatigue and atmospheric corrosion.
            if(Integrity==0)
            {
                FrameEroded=state.FrameEroded;
                FrameAnchor=state.FrameAnchor;
                // Pre-0021 records retained the impacts but not the location
                // of the final load. Use the last known bearing when present.
                if(FrameAnchor==Vector3.zero && strikes.Count>0) FrameAnchor=strikes[^1].Point;
                LossPoint=FrameAnchor;
            }
        }
    }
}
