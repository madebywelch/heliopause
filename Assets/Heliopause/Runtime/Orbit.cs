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
        internal double3 Heading => math.normalize(velocity);
        double3 North => new(0,-Math.Sin(Angle),Math.Cos(Angle));
        double3 East => math.cross(Up,North);
        internal double Bearing => Math.Atan2(math.dot(velocity,East),math.dot(velocity,North));
        internal void CaptureBearing(double bearing) =>
            CaptureCourse(Math.Sin(bearing)*East+Math.Cos(bearing)*North);
        double Radius => OceanWorld.RadiusOf(World);
        double Mu => BinarySystem.Mu(World);
        double CircularSpeed => Math.Sqrt(Mu/math.length(position));

        public int World {get;private set;}
        public double Epoch {get;private set;}
        public Quaternion FrameChange {get;private set;}=Quaternion.identity;
        public double3 BarycentricPosition => BinarySystem.Centre(World,Epoch)+position;
        public double3 BarycentricVelocity => BinarySystem.Velocity(World,Epoch)+velocity;
        internal double3 RelativePosition => position;
        public double Angle => Math.Atan2(position.z,position.y);
        public double Latitude => Math.Asin(math.clamp(Up.x,-1,1));
        public double Altitude => math.length(position)-Radius;
        public double Speed => math.length(velocity);
        public Vector3 LocalVelocity => Local(velocity);
        // How something let go beside the ship pulls away from it, in the same
        // axes. The deck follows the local vertical, so a body on its own orbit
        // appears to curve as it drifts. Tiny, and the reason it never sits still.
        internal Vector3 Drift(Vector3 offset,Vector3 motion)
        {
            double radius=math.length(position), pull=Mu/(radius*radius*radius);
            var orbit=LocalVelocity;
            var along=new Vector3(orbit.x,0,orbit.z)/(float)radius;
            var plane=along.normalized;
            var turn=2*(Vector3.up*Vector3.Dot(along,motion)-along*motion.y);
            var outward=along.sqrMagnitude*(plane*Vector3.Dot(plane,offset)+Vector3.up*offset.y);
            return turn+outward-(float)pull*(offset-3*offset.y*Vector3.up);
        }

        public Vector3 LocalGravity => Local(BinarySystem.Acceleration(World,position,Epoch,out _));

        public static float GravityAt(double altitude) =>
            (float)BinarySystem.GravityAt(OceanWorld.World,altitude);

        // Everything that pulls on a thing near the ground, in its east, up and
        // north. The other worlds and the star add up to one per cent.
        internal static Vector3 Pull(double latitude,double angle,double altitude) =>
            new Orbit(angle,latitude,altitude,-1).LocalGravity;

        public Orbit(double angle=0,double latitude=0,int world=-1)
            : this(angle,latitude,ProximityFlight.OrbitHeightOf(world<0?OceanWorld.World:world),world)
        {
            velocity=North*CircularSpeed;
        }

        Orbit(double angle,double latitude,double altitude,int world)
        {
            World=world<0?OceanWorld.World:world;
            Epoch=BinarySystem.Time;
            position=(Radius+altitude)*Radial(latitude,angle);
        }

        internal static double3 Radial(double latitude,double angle) =>
            new(Math.Sin(latitude),Math.Cos(latitude)*Math.Cos(angle),Math.Cos(latitude)*Math.Sin(angle));

        internal void CaptureCourse(double3 tangent) =>
            velocity=math.normalize(tangent)*CircularSpeed;

        public Orbit(ProximityFlight flight) : this(flight.Longitude,flight.Latitude,flight.Position.y,OceanWorld.World)
        {
            velocity=Inertial(flight.Velocity);
        }

        internal Vector3 Local(double3 v) => new((float)math.dot(East,v),(float)math.dot(Up,v),(float)math.dot(North,v));
        public Vector3 Local(Vector3 v) => Local(new double3(v.x,v.y,v.z));
        internal double3 Inertial(Vector3 v) => East*v.x+Up*v.y+North*v.z;

        // Only the field's displacement vanishes on disengagement. Keep the
        // ship's launch speed along the lane until the destination captures it.
        internal Orbit Release(double3 point,Vector3 course,int destination,bool orbitalHop)
        {
            BinarySystem.Acceleration(World,point-BinarySystem.Centre(World,Epoch),Epoch,out int primary);
            var released=new Orbit(0,0,primary) {
                Epoch=Epoch, position=point-BinarySystem.Centre(primary,Epoch)
            };
            var axis=math.normalize(Inertial(course));
            double coast=orbitalHop ? 0 : primary!=destination ? 1 :
                math.smoothstep(0,800000,released.Altitude-ProximityFlight.OrbitHeightOf(primary));
            if(coast==1) released.velocity=axis*Speed;
            else
            {
                var up=released.Up;
                var tangent=axis-up*math.dot(axis,up);
                // A radial approach has no preferred orbit plane. Avoid
                // magnifying the heading's float roundoff into a random turn.
                tangent=math.lengthsq(tangent)<1e-12 ? released.North : math.normalize(tangent);
                // Blend heading and speed separately so turning into orbit
                // cannot bleed speed through vector cancellation.
                released.velocity=math.normalize(math.lerp(tangent,axis,coast))*math.lerp(released.CircularSpeed,Speed,coast);
            }
            released.FrameChange=Quaternion.LookRotation(released.Local(North),released.Local(Up));
            return released;
        }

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

        double InverseAxis => 2/math.length(position)-math.lengthsq(velocity)/Mu;
        public bool IsBound => InverseAxis>0;
        public (double low,double high) Apsides()
        {
            double inv=InverseAxis;
            double p=math.lengthsq(math.cross(position,velocity))/Mu;
            double e=Math.Sqrt(Math.Max(0,1-p*inv));
            // p/(1+e) remains finite on a parabolic or hyperbolic trajectory.
            double periapsis=p/(1+e);
            return (periapsis-Radius,inv>0?2/inv-periapsis-Radius:double.PositiveInfinity);
        }

        // At fixed radial speed, solve the energy equation at the two
        // turning radii. A sideways burn must put us between these limits.
        double TangentSquared(double turn)
        {
            double r=Radius+Altitude, radial=math.dot(velocity,Up);
            return 2*Mu*turn/(r*(r+turn))+radial*radial*turn*turn/((r-turn)*(r+turn));
        }

        internal double AirClearSpeed => Math.Sqrt(TangentSquared(Radius+Squall.TopFor(World)));
        internal bool NeedsOrbitBrake
        {
            get
            {
                double reach=BinarySystem.Reach(World);
                if(Radius+Altitude>=reach || Altitude<=Squall.TopFor(World)) return true;
                double ceiling=TangentSquared(reach);
                return TangentSquared(Radius+Squall.TopFor(World))>=ceiling ||
                    math.lengthsq(math.cross(Up,velocity))>=ceiling;
            }
        }

        public bool OrbitSafe
        {
            get
            {
                var (low,high)=Apsides();
                return low>Squall.TopFor(World) && high+Radius<BinarySystem.Reach(World);
            }
        }

        public bool Burn(double deltaV,double pitch=0) =>
            TryBurn((math.normalizesafe(velocity,North)*Math.Cos(pitch)-Up*Math.Sin(pitch))*deltaV);

        // Take over the path of a body the ship is resting on.
        internal void Moor(double3 point,double3 speed) => (position,velocity)=(point,speed);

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

        internal void Propagate(double seconds,double maxStep,double? epoch=null)
        {
            if(!(seconds>0) || !(maxStep>0) || seconds-maxStep==seconds || !double.IsFinite(Epoch+seconds)) return;
            // The pilot can traverse a safe orbit faster without advancing
            // the worlds. Sample their pull at the shared substep time.
            if(epoch.HasValue && (!double.IsFinite(epoch.Value) || epoch.Value<Epoch)) return;
            double rate=epoch.HasValue?(epoch.Value-Epoch)/seconds:1;
            FrameChange=Quaternion.identity;
            var acceleration=BinarySystem.Acceleration(World,position,Epoch,out _);
            while(seconds>0)
            {
                double dt=Math.Min(maxStep,seconds);
                velocity+=acceleration*(.5*dt);
                position+=velocity*dt;
                seconds-=dt;
                Epoch=epoch.HasValue && seconds==0?epoch.Value:Epoch+dt*rate;
                acceleration=BinarySystem.Acceleration(World,position,Epoch,out int dominant);
                velocity+=acceleration*(.5*dt);
                // Translate position and velocity at one epoch. Only the
                // bookkeeping changes. Hysteresis in Acceleration prevents
                // oscillation at equal-pull boundaries.
                if(dominant!=World)
                {
                    var forward=North;
                    var up=Up;
                    position-=BinarySystem.Separation(World,dominant,Epoch);
                    velocity+=BinarySystem.Velocity(World,Epoch)-BinarySystem.Velocity(dominant,Epoch);
                    World=dominant;
                    acceleration=BinarySystem.Acceleration(World,position,Epoch,out _);
                    FrameChange=Quaternion.LookRotation(Local(forward),Local(up))*FrameChange;
                }
            }
        }
    }
}
