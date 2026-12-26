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
        public bool Sounder;
        public int Credits, Focus;
        public Shipment[] Cargo;
        public Inventory.Tool[] Slots;
        public int Selected;
        public double Reserve, Suit, Oxygen;
        public int Target;
        public double Epoch;
        public float Weather;
        public Mooring Port;
        public double Charge;
        public bool ReactorOn, Cooling;
        public float Heat, Integrity, Pressure;
        public int LostGear;
        public HullDamage.StrikeRecord[] Strikes;

        internal bool Valid()
        {
            int capacity=Sounder?3:1;
            if(Version!=Schema || !Port.Valid || (uint)Target>=OceanWorld.WorldCount ||
                !(Epoch is >=0 and <=1e10 && Weather is >=0 and <=1e10f &&
                  Charge is >=0 and <=PowerSupply.CapacityKWh && Heat is >=0 and <=1 &&
                  Integrity is >=0 and <=100 && Pressure is >=0 and <=250 && LostGear is >=0 and <=15 &&
                  Suit is >=0 and <=600 && Oxygen is >=0 and <=100 && Credits>=0) ||
                !Inventory.ValidPack(this) || Strikes==null || Strikes.Length>HullDamage.Limit ||
                Cargo==null || Cargo.Length>capacity) return false;
            foreach(var strike in Strikes) if(!strike.Valid) return false;
            foreach(var cargo in Cargo)
                if(cargo==null || cargo.Carrier>0 ||
                    cargo.Stage==FreightStage.Secured && !cargo.LoadedOnce ||
                    cargo.Stage==FreightStage.Pickup && cargo.LoadedOnce) return false;
            return new CourierManifest().Restore(Cargo,Credits,capacity,Focus);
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
            return Current=new LandingSite(port.World,port.East,port.North,intact?port.Deck:deck,
                intact?port.Pose*Vector3.up:up);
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
                Mark(LandingGear.Feet[i]+Vector3.up*.35f,"Strut lost",.95f,true);
                foreach(var part in gear.Parts(i)) part.gameObject.SetActive(false);
            }
            gear.Refresh();
            Integrity=state.Integrity; // Includes fatigue and atmospheric corrosion.
            if(Integrity==0 && CanSeal) Fault="Structural frame failed";
        }
    }
}
