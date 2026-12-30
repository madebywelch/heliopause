using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    internal struct HomePacket
    {
        public bool Received, HasHall;
        public double Epoch, Stored, Celsius, East, North;
        public int World;
        public HomeNight Night;

        internal bool Matches(HomeSite site) => Received && World==site.Anchor.World &&
            Math.Abs(East-site.Anchor.East)<.01 && Math.Abs(North-site.Anchor.North)<.01;
    }

    [Serializable]
    internal struct SatelliteRecord
    {
        public float Spin;
        public double SpinStart;
        public bool BrokenLeaf, BrokenRight;
        public int Id, World;
        public byte Home;
        public double Epoch, Charge, SilentSeconds;
        public double3 Position, Velocity;
        public Vector3 Normal;
        public Vector3 Across, Panels;
        public bool Open, Lost;
        public HomePacket Packet;

        internal bool Valid => Id>0 && (uint)World<OceanWorld.WorldCount &&
            Spin is >=0 and <=360 && SpinStart>=0 && SpinStart<=Epoch &&
            Epoch is >=0 and <=1e10 && Charge is >=0 and <=Satellite.Capacity &&
            SilentSeconds is >=0 and <=1e10 && math.lengthsq(Position) is >0 and <1e40 && math.lengthsq(Velocity)<1e20 &&
            Normal.sqrMagnitude is >.999f and <1.001f &&
            (Across==Vector3.zero || Across.sqrMagnitude is >.999f and <1.001f) &&
            Panels.x is >=0 and <=1 && Panels.y is >=0 and <=1 && Panels.z is >=-90 and <=90;
    }

    internal sealed partial class Satellite
    {
        // Joules. 12 Wh runs the 12 W radio for 60 minutes. At Vesper a
        // face-on pair gives 36 W, replacing a 47 minute shadow in 23.5 min.
        internal const double Capacity=12*3600;
        internal const double Radio=12;
        internal static double Output(double incidence,SolarLight sun) => 36*incidence*sun.Irradiance*sun.Visibility;
        internal readonly int Id;
        internal readonly byte Home;
        internal readonly Orbit Path;
        internal Vector3 Normal; // Front of both leaves, fixed in inertial axes.
        // Long axis in inertial coordinates and the left, right and tilt stops.
        // Old saves only know Normal and Open and have no long axis.
        internal Vector3 Across, Panels;
        internal bool Open;
        internal double Charge { get; private set; }
        double silentSeconds;
        internal HomePacket Packet { get; private set; }
        internal double SilentSeconds => silentSeconds;
        internal string Readout => Transmitting
            ? $"Satellite {Id}    {Math.Ceiling(100*Charge/Capacity)}% charge"
            : $"Satellite {Id}    Silent for {Avionics.TimeLeft((float)silentSeconds)}";

        // The radio ticks in whole seconds. Between ticks the ship keeps moving.
        internal double3 PositionNow => PositionAt(Math.Clamp(BinarySystem.Time,Path.Epoch,Path.Epoch+1));

        double3 PositionAt(double time)
        {
            double t=time-Path.Epoch;
            return Path.RelativePosition+t*(Path.RelativeVelocity+.5*t*
                BinarySystem.Acceleration(Path.World,Path.RelativePosition,Path.Epoch,out _));
        }

        internal bool Lost { get; private set; }
        internal bool Transmitting => !Lost && Charge>0;

        internal Satellite(int id,byte home,Orbit release,Vector3 normal,bool open)
        {
            (Id,Home,Path,Normal,Open,Charge)=(id,home,release.Preview(),normal.normalized,open,Capacity);
            Lost=Contact(Path);
        }

        internal Satellite(SatelliteRecord s)
        {
            (Across,Panels)=(s.Across,s.Panels);
            silentSeconds=s.SilentSeconds;
            Packet=s.Packet;
            (Spin,SpinStart,BrokenLeaf,BrokenRight)=(s.Spin,s.SpinStart,s.BrokenLeaf,s.BrokenRight);
            Path=new Orbit(s.World,s.Position,s.Velocity,s.Epoch);
            (Id,Home,Normal,Open,Charge,Lost)=(s.Id,s.Home,s.Normal,s.Open,s.Charge,s.Lost);
        }

        internal SatelliteRecord Capture() => new() {
            Across=Across, Panels=Panels, Id=Id, Home=Home, World=Path.World, Epoch=Path.Epoch,
            Position=Path.RelativePosition, Velocity=Path.RelativeVelocity,
            Spin=Spin, SpinStart=SpinStart, BrokenLeaf=BrokenLeaf, BrokenRight=BrokenRight,
            Normal=Normal, Open=Open, Charge=Charge, Lost=Lost, SilentSeconds=silentSeconds, Packet=Packet
        };

        internal static bool Contact(Orbit path)
        {
            int world=path.World;
            if(OceanWorld.HasAir(world)) return path.Altitude<=Squall.TopFor(world);
            if(path.Altitude>OceanWorld.Shape(world).Summit) return false;
            double radius=OceanWorld.RadiusOf(world);
            return path.Altitude<=OceanWorld.IntactHeight(world,path.Latitude*radius,path.Angle*radius,0);
        }

        internal double PanelFraction => (BrokenLeaf?0:.5)+(BrokenRight?0:.5);

        void Power(double seconds)
        {
            var sun=SolarSystem.At(Path.BarycentricPosition,Path.Epoch);
            // Average over the tumble to avoid aliasing a full turn per radio tick.
            double incidence=!Open ? 0 : Spin>0 ? .1 : Math.Max(0,Vector3.Dot(Normal,sun.PlanetDirection));
            Charge=Math.Clamp(Charge+seconds*(Output(incidence,sun)*PanelFraction-Radio),0,Capacity);
            silentSeconds=Charge>0?0:silentSeconds+seconds;
        }

        // Whole seconds from release or impact keep integration independent of frame
        // boundaries and saves. A lost path stops at the first contact epoch.
        internal int Advance(double until,int budget,HomeField homes=null)
        {
            int used=0;
            var site=homes?.Ledger.Find(Home);
            while(!Lost && used<budget && Path.Epoch+1<=until)
            {
                used++;
                previous=Capture();
                Path.Propagate(1,.5);
                if(Contact(Path)) { Lost=true; break; }
                Power(1);
                if(Transmitting && site is { Standing:true } && site.Anchor.World==Path.World &&
                    (!Packet.Matches(site) || Path.Epoch-Packet.Epoch>=60))
                    Receive(homes,site);
            }
            return used;
        }

        void Receive(HomeField homes,HomeSite site)
        {
            // Same horizon as the orbit preview, checked on the actual radio tick.
            var at=HomePower.Spot(site);
            var up=Orbit.Radial(at.Latitude,at.Longitude);
            double radius=OceanWorld.RadiusOf(at.World);
            if(math.dot(Path.RelativePosition,up)<=radius) return;
            // An attended home can be a fraction of a tick ahead. Never date
            // its current readings back to a pass during a long catch-up.
            if(site.Epoch>Path.Epoch && (site.Epoch-Path.Epoch>=1 ||
                math.dot(PositionNow,up)<=radius)) return;
            if(!homes.ReadAtPass(site,Path.Epoch)) return;
            var hall=HomeNights.Hall(site);
            var night=site.Nights.Finished;
            if(!night.Recorded && site.Nights.Running.Recorded)
            {
                night=site.Nights.Running;
                night.Partial=true;
            }
            Packet=new HomePacket { Received=true, Epoch=site.Epoch, World=at.World,
                East=site.Anchor.East, North=site.Anchor.North, Stored=site.Power.Stored,
                HasHall=hall!=null, Celsius=hall?.Celsius??0, Night=night };
        }
    }

    public sealed partial class Expedition
    {
        internal readonly List<Satellite> Satellites=new();
        int nextSatellite;

        internal void RestoreSatellites(SatelliteRecord[] records)
        {
            foreach(var satellite in Satellites) satellite.Hide();
            RelayHands=null;
            Satellites.Clear();
            nextSatellite=0;
            if(records==null) return;
            foreach(var record in records) Satellites.Add(new Satellite(record));
        }

        void AdvanceSatellites()
        {
            int budget=128;
            for(int i=0;i<Satellites.Count && budget>0;i++)
            {
                if(nextSatellite>=Satellites.Count) nextSatellite=0;
                budget-=Satellites[nextSatellite++].Advance(BinarySystem.Time,budget,Home);
            }
        }
    }
}
