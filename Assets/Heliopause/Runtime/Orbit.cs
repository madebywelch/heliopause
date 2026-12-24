using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Position and velocity are planet-centred in metres and seconds. The
    // local flight frame is the same east/up/north basis as FlightScenery.
    public sealed class Orbit
    {
        const double Mu=5.2e12;
        internal const float Ceiling=600000;
        double3 position, velocity;
        double3 Up => math.normalize(position);
        double3 North => new(0,-Math.Sin(Angle),Math.Cos(Angle));
        double3 East => math.cross(Up,North);

        public static float GravityAt(double altitude)
        {
            double radius=OceanWorld.Radius+altitude;
            return (float)(Mu/(radius*radius));
        }

        internal static float CircularSpeed(double altitude) =>
            (float)Math.Sqrt(Mu/(OceanWorld.Radius+altitude));

        public Orbit(double angle=0,double latitude=0) : this(angle,latitude,ProximityFlight.OrbitHeight)
        {
            velocity=North*Math.Sqrt(Mu/(OceanWorld.Radius+ProximityFlight.OrbitHeight));
        }

        Orbit(double angle,double latitude,double altitude)
        {
            double r=OceanWorld.Radius+altitude;
            position=r*new double3(Math.Sin(latitude),Math.Cos(latitude)*Math.Cos(angle),Math.Cos(latitude)*Math.Sin(angle));
        }

        internal Orbit(ProximityFlight flight) : this(flight.Longitude,flight.Latitude,flight.Position.y)
        {
            velocity=Inertial(flight.Velocity);
        }

        // Altitude alone cannot turn a vertical climb into an orbit. Test the
        // predicted periapsis before changing frames and keep the actual velocity.
        public static bool TryCapture(ProximityFlight flight,out Orbit path)
        {
            path=null;
            double altitude=flight.Position.y;
            if(!flight.Active || flight.Guidance<0 || altitude<ProximityFlight.OrbitHeight) return false;
            var v=flight.Velocity;
            if(flight.Guidance>0 && (v-Vector3.forward*CircularSpeed(altitude)).sqrMagnitude>.0001f) return false;
            double radius=OceanWorld.Radius+altitude;
            double tangent=(double)v.x*v.x+(double)v.z*v.z;
            if(!Safe(Apsides(radius,tangent+(double)v.y*v.y,radius*radius*tangent))) return false;
            path=new Orbit(flight);
            return true;
        }

        public double Angle => Math.Atan2(position.z,position.y);
        public double Latitude => Math.Asin(math.clamp(Up.x,-1,1));
        public double Altitude => math.length(position)-OceanWorld.Radius;
        public double Speed => math.length(velocity);
        public Vector3 LocalVelocity => Local(velocity);

        Vector3 Local(double3 v) => new((float)math.dot(East,v),(float)math.dot(Up,v),(float)math.dot(North,v));
        public Vector3 Local(Vector3 v) => Local(new double3(v.x,v.y,v.z));
        double3 Inertial(Vector3 v) => East*v.x+Up*v.y+North*v.z;
        public Vector3 PlanetFrame(Vector3 v)
        {
            double3 w=Inertial(v);
            return new((float)w.x,(float)w.y,(float)w.z);
        }

        public (double low, double high) Apsides() =>
            Apsides(math.length(position),math.lengthsq(velocity),math.lengthsq(math.cross(position,velocity)));

        static (double low, double high) Apsides(double radius,double speedSquared,double angularMomentumSquared)
        {
            var a=1/(2/radius-speedSquared/Mu);
            var eccentricity=Math.Sqrt(Math.Max(0,1-angularMomentumSquared/(a*Mu)));
            return (a*(1-eccentricity)-OceanWorld.Radius,a*(1+eccentricity)-OceanWorld.Radius);
        }

        static bool Safe((double low,double high) apsides) =>
            apsides.low>=Squall.AtmosphereTop && apsides.high<=Ceiling && apsides.high>=apsides.low;

        public bool Burn(double deltaV,double pitch=0) =>
            TryBurn((math.normalize(velocity)*Math.Cos(pitch)-Up*Math.Sin(pitch))*deltaV);

        public bool Thrust(Vector3 localDeltaV) => TryBurn(Inertial(localDeltaV));

        // Suborbital burns may intersect the ground. Only inhibit acceleration
        // beyond the upper transfer limit. Drag and gravity act independently.
        internal bool Impulse(Vector3 drive,Vector3 drag)
        {
            if(drag.sqrMagnitude>0) velocity+=Inertial(drag);
            if(drive.sqrMagnitude==0) return true;
            var before=velocity;
            velocity+=Inertial(drive);
            if(math.lengthsq(velocity)<=math.lengthsq(before)) return true;
            var (low,high)=Apsides();
            if(high>=low && high<=Ceiling) return true;
            velocity=before;
            return false;
        }

        bool TryBurn(double3 change)
        {
            var before=velocity;
            velocity+=change;
            if(Safe(Apsides())) return true;
            velocity=before;
            return false;
        }

        public void Advance(double seconds)
        {
            if(!double.IsFinite(seconds)) return;
            while(seconds>0)
            {
                var dt=Math.Min(1,seconds);
                Kick(dt*.5);
                position+=velocity*dt;
                Kick(dt*.5);
                seconds-=dt;
            }
        }

        void Kick(double dt)
        {
            var r=math.length(position);
            velocity-=position*(Mu*dt/(r*r*r));
        }
    }
}
