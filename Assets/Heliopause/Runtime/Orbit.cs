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
        double3 position, velocity;
        double3 Up => math.normalize(position);
        double3 North => new(0,-Math.Sin(Angle),Math.Cos(Angle));
        double3 East => math.cross(Up,North);

        public Orbit(double angle=0,double latitude=0)
        {
            double r=OceanWorld.Radius+ProximityFlight.OrbitHeight;
            position=r*new double3(Math.Sin(latitude),Math.Cos(latitude)*Math.Cos(angle),Math.Cos(latitude)*Math.Sin(angle));
            velocity=North*Math.Sqrt(Mu/r);
        }

        public double Angle => Math.Atan2(position.z,position.y);
        public double Latitude => Math.Asin(math.clamp(Up.x,-1,1));
        public double Altitude => math.length(position)-OceanWorld.Radius;
        public double Speed => math.length(velocity);
        public Vector3 LocalVelocity => Local(velocity);

        Vector3 Local(double3 v) => new((float)math.dot(East,v),(float)math.dot(Up,v),(float)math.dot(North,v));
        public Vector3 Local(Vector3 v) => Local(new double3(v.x,v.y,v.z));
        public Vector3 PlanetFrame(Vector3 v)
        {
            double3 w=East*v.x+Up*v.y+North*v.z;
            return new((float)w.x,(float)w.y,(float)w.z);
        }

        public (double low, double high) Apsides()
        {
            var a=1/(2/math.length(position)-math.lengthsq(velocity)/Mu);
            var eccentricity=Math.Sqrt(Math.Max(0,1-math.lengthsq(math.cross(position,velocity))/(a*Mu)));
            return (a*(1-eccentricity)-OceanWorld.Radius,a*(1+eccentricity)-OceanWorld.Radius);
        }

        public bool Burn(double deltaV,double pitch=0) =>
            TryBurn((math.normalize(velocity)*Math.Cos(pitch)-Up*Math.Sin(pitch))*deltaV);

        public bool Thrust(Vector3 localDeltaV) =>
            TryBurn(East*localDeltaV.x+Up*localDeltaV.y+North*localDeltaV.z);

        bool TryBurn(double3 change)
        {
            var before=velocity;
            velocity+=change;
            var (low,high)=Apsides();
            if(low>=60000 && high<=600000 && high>=low) return true;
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
