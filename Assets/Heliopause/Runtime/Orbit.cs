using System;

namespace Heliopause
{
    // Distances in metres, times in seconds. An airless two-body approximation above the weather.
    public sealed class Orbit
    {
        const double Radius = 1_700_000;
        const double Mu = 5.2e12;
        double x = Radius + 145000, y, vx, vy;

        public Orbit(double angle=0)
        {
            double r=x,speed=Math.Sqrt(Mu/r);
            x=r*Math.Cos(angle);
            y=r*Math.Sin(angle);
            vx=-speed*Math.Sin(angle);
            vy=speed*Math.Cos(angle);
        }

        public double Angle => Math.Atan2(y, x);
        public double Altitude => Math.Sqrt(x*x + y*y) - Radius;
        public double Speed => Math.Sqrt(vx*vx + vy*vy);

        public (double low, double high) Apsides()
        {
            var a = 1 / (2 / (Altitude + Radius) - Speed * Speed / Mu);
            var h = x * vy - y * vx;
            var eccentricity = Math.Sqrt(Math.Max(0, 1 - h*h / (a*Mu)));
            return (a * (1 - eccentricity) - Radius, a * (1 + eccentricity) - Radius);
        }

        public bool Burn(double deltaV, double pitch = 0)
        {
            // Project the burn onto the prograde and radial axes of the orbital plane.
            double along = deltaV * Math.Cos(pitch) / Speed;
            double radial = deltaV * Math.Sin(pitch) / (Altitude + Radius);
            var before = (vx, vy);
            vx += vx * along - x * radial;
            vy += vy * along - y * radial;
            var (low, high) = Apsides();
            if (low >= 60000 && high <= 600000 && high >= low) return true;
            (vx, vy) = before;
            return false;
        }

        public void Advance(double seconds)
        {
            // Split long time-warp frames so drift stays bounded even at periapsis.
            while (seconds > 0)
            {
                var dt = Math.Min(1, seconds);
                Kick(dt * .5);
                x += vx * dt;
                y += vy * dt;
                Kick(dt * .5);
                seconds -= dt;
            }
        }

        void Kick(double dt)
        {
            var r = Altitude + Radius;
            var f = Mu * dt / (r*r*r);
            vx -= f*x;
            vy -= f*y;
        }
    }
}
