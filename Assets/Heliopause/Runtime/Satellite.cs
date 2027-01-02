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
        public double SpinStart, GasUsed;
        public Vector3 SpinAxis;
        public bool BrokenLeaf, BrokenRight;
        public int Id, World;
        public ushort Home;
        public double Epoch, Charge, SilentSeconds;
        public double3 Position, Velocity;
        public Vector3 Normal;
        public Vector3 Across, Panels;
        public bool Open, Lost;
        public HomePacket Packet;

        internal bool Valid => Id>0 && Home<=HomeLedger.Homes && (uint)World<OceanWorld.WorldCount &&
            GasUsed is >=0 and <=Satellite.Tank &&
            (SpinAxis.sqrMagnitude==0 || SpinAxis.sqrMagnitude is >.999f and <1.001f) &&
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
        internal readonly ushort Home;
        internal readonly Orbit Path;
        internal Vector3 Normal; // Leaf normal at SpinStart, in inertial axes.
        // Long axis in inertial coordinates and the left, right and tilt stops.
        // Old saves only know Normal and Open and have no long axis.
        internal Vector3 Across, Panels;
        internal bool Open;
        internal double Charge { get; private set; }
        double silentSeconds;
        internal HomePacket Packet { get; private set; }
        internal double SilentSeconds => silentSeconds;
        internal string Readout
        {
            get
            {
                string power=Transmitting?$"{Math.Ceiling(100*Charge/Capacity)}% charge":
                    $"Silent {Avionics.TimeLeft((float)silentSeconds)}";
                return $"Satellite {Id} · {power} · {Math.Ceiling(100*(Tank-gasUsed)/Tank)}% gas";
            }
        }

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

        internal Satellite(int id,ushort home,Orbit release,Vector3 normal,bool open)
        {
            (Id,Home,Path,Normal,Open,Charge)=(id,home,release.Preview(),normal.normalized,open,Capacity);
            Lost=Contact(Path);
        }

        internal Satellite(SatelliteRecord s)
        {
            (Across,Panels)=(s.Across,s.Panels);
            (spinAxis,gasUsed)=(s.SpinAxis,s.GasUsed);
            silentSeconds=s.SilentSeconds;
            Packet=s.Packet;
            (Spin,SpinStart,BrokenLeaf,BrokenRight)=(s.Spin,s.SpinStart,s.BrokenLeaf,s.BrokenRight);
            Path=new Orbit(s.World,s.Position,s.Velocity,s.Epoch);
            (Id,Home,Normal,Open,Charge,Lost)=(s.Id,s.Home,s.Normal,s.Open,s.Charge,s.Lost);
        }

        internal SatelliteRecord Capture() => new() {
            Across=Across, Panels=Panels, Id=Id, Home=Home, World=Path.World, Epoch=Path.Epoch,
            Position=Path.RelativePosition, Velocity=Path.RelativeVelocity,
            Spin=Spin, SpinStart=SpinStart, SpinAxis=spinAxis, GasUsed=gasUsed, BrokenLeaf=BrokenLeaf, BrokenRight=BrokenRight,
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

        // NASA Small Spacecraft Technology 2018, table 4-3, Marotta nitrogen
        // jets (65 s Isp). Opposed jets give torque alone. Effective inertia
        // 0.60 kg m², arm 18 cm. Store grams spent so older saves start full.
        internal const double Tank=20;
        const double GramsPerDegree=.60*Math.PI/180*1000/(.18*65*9.80665);
        double gasUsed;
        internal bool HasGas => gasUsed<Tank;
        Vector3 spinAxis, puff;
        double fired=-1;

        Vector3 LongAxis => Across.sqrMagnitude>.9f ? Across :
            Vector3.Cross(Mathf.Abs(Normal.y)>.99f?Vector3.forward:Vector3.up,-Normal).normalized;

        Quaternion Drift(double epoch) => Spin==0 ? Quaternion.identity :
            Quaternion.AngleAxis((float)(((epoch-SpinStart)*Spin)%360),spinAxis==Vector3.zero?LongAxis:spinAxis);

        void Settle(double epoch)
        {
            var turn=Drift(epoch);
            Across=(turn*LongAxis).normalized;
            Normal=(turn*Normal).normalized;
            SpinStart=epoch;
        }

        // One impulse decision per radio tick, including during catch-up.
        // Coast until the next second would take the leaves farther from the sun.
        void Point(Vector3 sun,Vector3 front)
        {
            float speed;
            if(Spin>0)
            {
                if(Spin<=3 && Vector3.Dot(Drift(Path.Epoch+1)*Normal,sun)>Vector3.Dot(front,sun)) return;
                speed=-Mathf.Min(Spin,6);
                if(spinAxis==Vector3.zero) spinAxis=LongAxis;
            }
            else
            {
                if(Vector3.Dot(front,sun)>.99939083f) return; // Two degrees.
                float angle=Vector3.Angle(front,sun);
                var axis=Vector3.Cross(front,sun).normalized;
                spinAxis=axis==Vector3.zero?LongAxis:axis;
                // Fine tracking uses a much smaller pair of start/stop pulses.
                speed=angle/Mathf.Ceil(angle/(angle<5?.05f:3f));
            }
            Settle(Path.Epoch);
            double cost=Math.Abs(speed)*GramsPerDegree;
            if(cost>=Tank-gasUsed)
            {
                speed*=(float)((Tank-gasUsed)/cost);
                gasUsed=Tank;
            }
            else gasUsed+=cost;
            Spin+=speed;
            fired=Path.Epoch;
            puff=spinAxis*speed;
        }

        void Power(double seconds,bool steer=false)
        {
            var sun=SolarSystem.At(Path.BarycentricPosition,Path.Epoch);
            var front=Drift(Path.Epoch)*Normal;
            if(steer && Open && Charge>0 && HasGas && sun.Visibility>0)
                Point(sun.PlanetDirection,front);
            // Average a fast tumble to avoid aliasing a full turn per radio tick.
            double incidence=!Open ? 0 : Spin>3 ? .1 : Math.Max(0,Vector3.Dot(front,sun.PlanetDirection));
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
                Power(1,true);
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
