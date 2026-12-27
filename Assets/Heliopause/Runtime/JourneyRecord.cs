using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    internal sealed class JourneyRecord
    {
        // 2: up to 24 named places on a world. Builds from before that refuse more
        // than eight, so they must see a newer flight instead of a broken one.
        internal const int Schema=2;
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
        // Missing from journeys before the frame showed where it broke.
        public HullDamage.FrameRecord[] Frames;
        public float Erosion;
        // Deflated bundles of FloraTread. Older saves have none.
        public string[] Trodden;

        // Null for a ship this build does not know.
        internal ShipType Hull => Ship==0?ShipType.Of(Sounder):ShipType.Find(Ship);
        // Builds from before ship numbers would fly any later ship as a Kestrel.
        // Its saves carry a version they refuse.
        internal static int SchemaFor(int ship) => ship>ShipType.Sounder.Id?Schema+1:Schema;

        internal bool Valid()
        {
            var hull=Hull;
            if(hull==null || Sounder!=(hull==ShipType.Sounder)) return false;
            int capacity=hull.Bays;
            if(Version<1 || Version>SchemaFor(Ship) || !Port.Valid || (uint)Target>=OceanWorld.WorldCount ||
                !(Epoch is >=0 and <=1e10 && Weather is >=0 and <=1e10f &&
                  Charge is >=0 and <=PowerSupply.CapacityKWh && Heat is >=0 and <=1 &&
                  Integrity is >=0 and <=100 && FrameAnchor.sqrMagnitude<10000 &&
                  Pressure is >=0 and <=250 && LostGear is >=0 and <=15 &&
                  Suit is >=0 and <=600 && Oxygen is >=0 and <=100 && Credits>=0) ||
                Air.Present && (!Air.Valid || !Tanks.Valid || !(TrikeAir is >=0 and <=TrikeTether.Capacity)) ||
                !Trike.Valid(hull.Trike) || !CellRecord.Valid(Cells,hull.Trike) || !Inventory.ValidPack(this) || Strikes==null || Strikes.Length>HullDamage.Limit ||
                Trodden?.Length>FloraTread.Capacity ||
                Cargo==null || Cargo.Length>capacity) return false;
            foreach(var strike in Strikes) if(!strike.Valid) return false;
            if(!(Erosion is >=0 and <=1) || Frames?.Length>HullDamage.FrameLimit) return false;
            if(Frames!=null) foreach(var frame in Frames) if(!(frame.Point.sqrMagnitude<10000)) return false;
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
        // Empty in saves from before places had names. RestorePins cleans or
        // drops whatever does not hold up. A place never costs the journey.
        public string Name;
        public int Kind;
        public bool Followed;
    }

    public sealed partial class StarMap
    {
        internal void CapturePins(JourneyRecord state)
        {
            state.SurfacePins=new(OceanWorld.WorldCount);
            for(int world=0;world<OceanWorld.WorldCount;world++)
                for(int i=0;i<SurfacePinCount(world);i++)
                {
                    var place=Place(world,i);
                    state.SurfacePins.Add(new SurfacePinRecord {World=world,Latitude=place.Latitude,Longitude=place.Longitude,
                        Name=place.Name,Kind=(int)place.Kind,Followed=Followed(world)==i});
                }
        }

        internal void RestorePins(List<SurfacePinRecord> pins)
        {
            ClearSurfacePins();
            if(pins==null) return;
            foreach(var pin in pins)
            {
                int index=AddPlace(pin.World,new Landmark {Latitude=pin.Latitude,Longitude=pin.Longitude,
                    Name=pin.Name,Kind=Landmark.ValidKind(pin.Kind)?(PlaceKind)pin.Kind:PlaceKind.Flag});
                // Older saves listed the followed pin of each world last.
                if(index>=0 && (pin.Followed || string.IsNullOrEmpty(pin.Name))) followed[pin.World]=index;
            }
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
            public bool Direct, Patched, Slap;
            public Vector3 Slide; // along the skin, in ship axes
            public int Ground;    // what it struck, see HullWound.Ground
            internal bool Valid => Point.sqrMagnitude<10000 && Normal.sqrMagnitude is >.99f and <1.01f &&
                Speed>2 && float.IsFinite(Speed) && Slide.sqrMagnitude<100000 && Ground is >=0 and <=HullWound.Ground.Limit;
        }

        // A place where the load-bearing frame gave way. It stays bent under
        // its brace until a full service.
        [Serializable]
        internal struct FrameRecord
        {
            public Vector3 Point;
            public bool Eroded, Braced;
        }
        internal const int FrameLimit=4;
        readonly List<FrameRecord> frames=new();

        // Reapply contacts rather than serializing modified vertex buffers.
        // A long scrape can produce many tiny overlapping dents.
        internal const int Limit=64;
        readonly List<StrikeRecord> strikes=new();
        void RecordStrike(in StrikeRecord hit)
        {
            if(strikes.Count==Limit)
            {
                int weakest=0;
                for(int i=1;i<Limit;i++) if(strikes[i].Speed<strikes[weakest].Speed) weakest=i;
                if(hit.Speed<=strikes[weakest].Speed) return;
                strikes.RemoveAt(weakest);
            }
            strikes.Add(hit);
        }

        internal void Capture(JourneyRecord state)
        {
            state.Integrity=Integrity;
            state.FrameAnchor=FrameAnchor;
            state.FrameEroded=FrameEroded;
            state.LostGear=0;
            state.Pressure=Pressure;
            state.Strikes=strikes.ToArray();
            state.Frames=frames.ToArray();
            state.Erosion=Erosion;
            for(int i=0;i<broken.Length;i++) if(broken[i]) state.LostGear|=1<<i;
        }

        internal void Restore(JourneyRecord state)
        {
            Pressure=state.Pressure;
            ambient=WorldAtmosphere.Pressure(OceanWorld.World,game.Altitude,game.weather.Airflow.PressureSeverity);
            strikes.AddRange(state.Strikes);
            foreach(var hit in strikes) Strike(hit,true);
            Erosion=state.Erosion;
            skin.Erode(Erosion);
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
            if(state.Frames?.Length>0) frames.AddRange(state.Frames);
            else if(Integrity==0) frames.Add(new FrameRecord { Point=FrameAnchor,Eroded=FrameEroded });
            foreach(var frame in frames) Show(frame);
        }
    }
}
