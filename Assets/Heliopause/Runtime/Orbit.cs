using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // State is relative to the current primary in a shared, nonrotating basis.
    // Conversion to Unity's east/up/north frame happens at the pilot interface.
    public sealed partial class Orbit
    {
        double3 position,velocity;
        double3 Up => math.normalize(position);
        double3 North => new(0,-Math.Sin(Angle),Math.Cos(Angle));
        double3 East => math.cross(Up,North);
        double Mu => BinarySystem.Mu(World);
        double3 Companion => BinarySystem.Separation(World,Epoch);

        public int World {get;private set;}
        public double Epoch {get;private set;}
        public Quaternion FrameChange {get;private set;}=Quaternion.identity;
        public double3 BarycentricPosition => BinarySystem.Centre(World,Epoch)+position;
        public double3 BarycentricVelocity => BinarySystem.Velocity(World,Epoch)+velocity;
        internal double3 RelativePosition => position;
        public double Angle => Math.Atan2(position.z,position.y);
        public double Latitude => Math.Asin(math.clamp(Up.x,-1,1));
        public double Altitude => math.length(position)-OceanWorld.Radius;
        public double Speed => math.length(velocity);
        public Vector3 LocalVelocity => Local(velocity);
        public Vector3 LocalGravity => Local(BinarySystem.Acceleration(World,position,Companion,Epoch,out _,out _));

        public static float GravityAt(double altitude)
        {
            double radius=OceanWorld.Radius+altitude;
            return (float)(BinarySystem.Mu(OceanWorld.World)/(radius*radius));
        }

        public Orbit(double angle=0,double latitude=0,int world=-1)
            : this(angle,latitude,ProximityFlight.OrbitHeight,world)
        {
            velocity=North*Math.Sqrt(Mu/math.length(position));
        }

        Orbit(double angle,double latitude,double altitude,int world)
        {
            World=world<0?OceanWorld.World:world;
            Epoch=BinarySystem.Time;
            double r=OceanWorld.Radius+altitude;
            position=r*new double3(Math.Sin(latitude),Math.Cos(latitude)*Math.Cos(angle),Math.Cos(latitude)*Math.Sin(angle));
        }

        public Orbit(ProximityFlight flight) : this(flight.Longitude,flight.Latitude,flight.Position.y,OceanWorld.World)
        {
            velocity=Inertial(flight.Velocity);
        }

        internal Vector3 Local(double3 v) => new((float)math.dot(East,v),(float)math.dot(Up,v),(float)math.dot(North,v));
        public Vector3 Local(Vector3 v) => Local(new double3(v.x,v.y,v.z));
        double3 Inertial(Vector3 v) => East*v.x+Up*v.y+North*v.z;

        // Carry the heading along the great circle between successive tangent
        // planes. A fixed compass heading would spiral toward a geographic pole.
        internal float CourseChange(double3 previous)
        {
            var from=math.normalize(previous);
            var north=math.normalizesafe(new double3(0,-from.z,from.y),new double3(0,0,1));
            var up=Up;
            double denominator=1+math.dot(from,up);
            if(denominator<1e-12) return 0;
            var transported=north-(from+up)*(math.dot(north,up)/denominator);
            return (float)(Math.Atan2(math.dot(transported,East),math.dot(transported,North))*Mathf.Rad2Deg);
        }

        public Vector3 PlanetFrame(Vector3 v)
        {
            double3 w=Inertial(v);
            return new((float)w.x,(float)w.y,(float)w.z);
        }

        // In the binary's rotating frame an external force changes the Jacobi
        // integral by minus twice its specific work. Integrate that separately
        // from the trajectory to distinguish stellar perturbation from drift.
        public double StellarWork { get; private set; }
        double TidalPower(double3 tide) => math.dot(velocity-math.cross(BinarySystem.Spin(World),position),tide);

        public double Jacobi
        {
            get
            {
                var offset=BinarySystem.PairOffset(World,Epoch);
                var r=position+offset;
                var v=velocity+math.cross(BinarySystem.Spin(World),offset);
                return 2*(Mu/math.length(position)+BinarySystem.Mu(BinarySystem.Companion(World))/math.length(Companion-position)
                    +math.dot(BinarySystem.Spin(World),math.cross(r,v)))-math.lengthsq(v);
            }
        }

        double InverseAxis => 2/math.length(position)-math.lengthsq(velocity)/Mu;
        public bool IsBound => InverseAxis>0;
        public (double low,double high) Apsides()
        {
            double inv=InverseAxis;
            double p=math.lengthsq(math.cross(position,velocity))/Mu;
            double e=Math.Sqrt(Math.Max(0,1-p*inv));
            // p/(1+e) remains finite on a parabolic or hyperbolic trajectory.
            double periapsis=p/(1+e);
            return (periapsis-OceanWorld.Radius,inv>0?2/inv-periapsis-OceanWorld.Radius:double.PositiveInfinity);
        }

        public bool OrbitSafe
        {
            get
            {
                var (low,high)=Apsides();
                // Keep accelerated coasting well inside this primary's lobe.
                double lobe=BinarySystem.Distance(World)/(1+Math.Sqrt(BinarySystem.Mu(BinarySystem.Companion(World))/Mu));
                return low>Squall.TopFor(World) && high+OceanWorld.Radius<.8*lobe;
            }
        }

        public bool Burn(double deltaV,double pitch=0) =>
            TryBurn((math.normalizesafe(velocity,North)*Math.Cos(pitch)-Up*Math.Sin(pitch))*deltaV);

        internal void Separate(Vector3 displacement) => position+=Inertial(displacement);

        public bool Thrust(Vector3 localDeltaV) => TryBurn(Inertial(localDeltaV));
        internal bool Impulse(Vector3 drive,Vector3 drag) => Thrust(drive+drag);

        bool TryBurn(double3 change)
        {
            if(!double.IsFinite(math.lengthsq(velocity+change))) return false;
            velocity+=change;
            return true;
        }

        internal Orbit Preview() => (Orbit)MemberwiseClone();
        internal void Arrive(double epoch) => Epoch=epoch;
        public void Advance(double seconds) => Propagate(seconds,.5);

        internal void Propagate(double seconds,double maxStep)
        {
            if(!(seconds>0) || !(maxStep>0) || seconds-maxStep==seconds || !double.IsFinite(Epoch+seconds)) return;
            FrameChange=Quaternion.identity;
            var companion=Companion;
            var acceleration=BinarySystem.Acceleration(World,position,companion,Epoch,out var tide,out _);
            double power=TidalPower(tide);
            while(seconds>0)
            {
                double dt=Math.Min(maxStep,seconds);
                velocity+=acceleration*(.5*dt);
                position+=velocity*dt;
                Epoch+=dt;
                seconds-=dt;
                companion=Companion;
                acceleration=BinarySystem.Acceleration(World,position,companion,Epoch,out tide,out int dominant);
                velocity+=acceleration*(.5*dt);
                double previous=power;
                power=TidalPower(tide);
                StellarWork+=(previous+power)*(.5*dt);
                // Translate position and velocity at one epoch. Hysteresis in
                // Acceleration prevents oscillation at equal-pull boundaries.
                if(dominant!=World)
                {
                    var forward=North;
                    var up=Up;
                    bool changePair=dominant!=BinarySystem.Companion(World);
                    double previousFrame=changePair?Jacobi:0;
                    position-=BinarySystem.Separation(World,dominant,Epoch);
                    velocity+=BinarySystem.Velocity(World,Epoch)-BinarySystem.Velocity(dominant,Epoch);
                    World=dominant;
                    companion=Companion;
                    // The new pair has a different rotating reference energy.
                    if(changePair) StellarWork+=.5*(previousFrame-Jacobi);
                    acceleration=BinarySystem.Acceleration(World,position,companion,Epoch,out tide,out _);
                    power=TidalPower(tide);
                    FrameChange=Quaternion.LookRotation(Local(forward),Local(up))*FrameChange;
                }
            }
        }
    }
}
