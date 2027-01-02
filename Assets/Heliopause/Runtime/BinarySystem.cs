using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // Every world and the star move under one another's gravity alone. The
    // positions come from the ephemeris, in metres and simulated seconds from
    // their common centre of mass, in axes that never turn. A ship is kept
    // relative to one world and feels all the others.
    [AutoStaticsCleanup]
    public static partial class BinarySystem
    {
        public static double Time { get; private set; }
        public static double Mu(int world) => OceanWorld.Mu(world);

        // Revision zero is the catalogue field. Only local objects feel the
        // extra pull, never the worlds, the frame selection or the tide.
        internal const int CurrentGravity=1;
        internal const int DefaultGravity=CurrentGravity;
        internal const int FadeTop=50000;
        internal static int GravityRevision { get; set; } = DefaultGravity;
        internal static bool LocalGravity => DefaultGravity!=0 && GravityRevision!=0;

        static double ExtraGravity(int world,double height)
        {
            if(!LocalGravity || world!=0 || height>=FadeTop) return 0;
            double t=Math.Max(0,(height-10000)/(FadeTop-10000));
            double surface=OceanWorld.RadiusOf(world), scale=surface/(surface+height);
            return 8*(1-t)*(1-t)*(1+2*t)*scale*scale;
        }

        internal static double GravityAt(int world,double height)
        {
            double radius=OceanWorld.RadiusOf(world)+height;
            return Mu(world)/(radius*radius)+ExtraGravity(world,height);
        }

        // Mean separations over the century of the table. Planets on different
        // rings pass one another and stand behind the star in turn, which fees
        // and safe orbits must not follow. The last row is the star's.
        [NoAutoStaticsCleanup]
        static readonly double[,] Mean=
        {
            { 0, 218e6, 423e6, 423e6, 10.8e6 },
            { 218e6, 0, 407e6, 407e6, 218e6 },
            { 423e6, 407e6, 0, 16e6, 423e6 },
            { 423e6, 407e6, 16e6, 0, 423e6 },
            { 10.8e6, 218e6, 423e6, 423e6, 0 },
            { 200e6, 118.25e6, 398.5e6, 398.5e6, 200e6 }
        };
        public static double Distance(int a,int b) => Mean[a,b];
        // Mean time of one turn of a moon round its planet in seconds.
        public static double Month(int world) => world switch { 3=>107_200, 4=>82_900, _=>0 };

        // Axis of the ring round the star. Both moons circle against it,
        // within a dozen degrees. A ship at a moon lives longest on the plane of
        // the ring and against its moon, which is the sense of this axis.
        [NoAutoStaticsCleanup]
        internal static readonly double3 Pole=math.normalize(new double3(.65,-.635,-.418));

        // The largest orbit that no other body will disturb for long: about a
        // third of the way to where a heavier one takes over, and well inside
        // the path of a lighter one.
        public static double Reach(int world)
        {
            double reach=double.PositiveInfinity;
            for(int i=0;i<Ephemeris.Bodies;i++)
            {
                if(i==world) continue;
                double share=Mu(world)/Ephemeris.Mu(i);
                reach=Math.Min(reach,.35*Mean[i,world]*Math.Pow(share/(3+share/8),1.0/3));
            }
            return reach;
        }

        // The default jump leaves a satellite for its parent and otherwise
        // tours the planets.
        public static int Next(int world) => OceanWorld.Parent(world)>=0 ? OceanWorld.Parent(world) :
            (world+1)%OceanWorld.PlanetCount;

        // How strongly a body's pull counts when choosing the reference
        // world. A satellite holds its surroundings out to the sphere where
        // the parent's tide, not its pull, takes over.
        static double Claim(int world) => OceanWorld.Parent(world)<0 ? 1 :
            Math.Pow(Mu(OceanWorld.Parent(world))/Mu(world),.2);

        public static void Reset(double epoch=0) => Time=double.IsFinite(epoch)?epoch:0;
        public static void Advance(double seconds)
        {
            if(!(seconds>0) || !double.IsFinite(Time+seconds)) return;
            Time+=seconds;
            Ephemeris.Prepare(Time);
        }

        // A shared sky belongs to the session, including when the host rides
        // as a passenger. Network samples adjust its rate, never the pose of
        // a planet in a single frame. Local orbital acceleration is independent.
        internal sealed class CrewClock
        {
            internal const double MaxCorrection=.12;
            double stamp,received,last,epoch;

            internal void Start(double initial,double now)
            {
                if(!(initial is >=0 and <=1e10)) throw new ArgumentOutOfRangeException(nameof(initial));
                if(!double.IsFinite(now)) throw new ArgumentOutOfRangeException(nameof(now));
                stamp=epoch=initial;
                received=last=now;
            }

            internal bool Observe(double sample,double now)
            {
                if(!(sample is >=0 and <=1e10) || !double.IsFinite(now)) return false;
                if(sample<=stamp || now<last) return true;
                stamp=sample;
                received=now;
                return true;
            }

            internal double At(double now)
            {
                if(!double.IsFinite(now) || now<=last) return epoch;
                double dt=now-last;
                last=now;
                double error=(stamp-epoch)+(now-received)-dt;
                double correction=error*(1-Math.Exp(-2*dt));
                epoch+=dt+Math.Clamp(correction,-MaxCorrection*dt,MaxCorrection*dt);
                return epoch;
            }
        }

        internal static void Follow(CrewClock clock,double now) => Ephemeris.Prepare(Time=clock.At(now));

        public static double3 Centre(int world,double epoch) => Ephemeris.Places(epoch)[world];
        public static double3 Velocity(int world,double epoch) => Ephemeris.Speed(world,epoch);
        public static double3 Separation(int origin,int destination,double epoch)
        {
            var at=Ephemeris.Places(epoch);
            return at[destination]-at[origin];
        }

        // The body whose shadow comes closest to this globe, and the angle in
        // radians by which it still misses. Two shadows at once are very rare.
        internal static double3 Transit(int world,double epoch,out int blocker,out double miss)
        {
            var at=Ephemeris.Places(epoch);
            var centre=at[world];
            var sun=math.normalize(at[Ephemeris.Star]-centre);
            miss=double.PositiveInfinity;
            double3 result=default;
            blocker=world;
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                if(i==world) continue;
                var direction=at[i]-centre;
                double range=math.length(direction);
                double angle=Math.Acos(math.clamp(math.dot(sun,direction)/range,-1,1))-
                    Math.Asin((OceanWorld.RadiusOf(i)+OceanWorld.RadiusOf(world))/range);
                if(angle<miss) { miss=angle; result=direction; blocker=i; }
            }
            return result;
        }

        // The world itself falls freely, so another body acts only by the
        // difference between its pull on the ship and its pull on the world.
        internal static double3 Acceleration(int world,double3 position,double epoch,out int dominant)
        {
            var field=CatalogueAcceleration(world,position,epoch,out dominant);
            if(!LocalGravity || world!=0) return field;
            double radius=math.max(1,math.length(position));
            double extra=ExtraGravity(world,radius-OceanWorld.RadiusOf(world));
            return extra==0 ? field : field-position*(extra/radius);
        }

        static double3 CatalogueAcceleration(int world,double3 position,double epoch,out int dominant)
        {
            var at=Ephemeris.Places(epoch);
            var centre=at[world];
            double near=math.max(1,math.lengthsq(position)),pull=1.1*Claim(world)*Mu(world)/near;
            var acceleration=position*(-Mu(world)/(near*Math.Sqrt(near)));
            dominant=world;
            for(int i=0;i<Ephemeris.Bodies;i++)
            {
                if(i==world) continue;
                var origin=at[i]-centre;
                var offset=origin-position;
                double mu=Ephemeris.Mu(i),squared=math.lengthsq(offset),range=math.lengthsq(origin);
                // The star pulls hardest almost everywhere, but nobody stands
                // on it. Inside the photosphere bound the force so a final
                // damage tick cannot create NaNs.
                if(i==Ephemeris.Star) squared=math.max(SolarSystem.Radius*SolarSystem.Radius,squared);
                else
                {
                    double held=Claim(i)*mu/math.max(1,squared);
                    if(held>pull) { dominant=i; pull=held; }
                }
                if(squared>0) acceleration+=offset*(mu/(squared*Math.Sqrt(squared)))-origin*(mu/(range*Math.Sqrt(range)));
            }
            return acceleration;
        }

        // What the other bodies add to a world's own pull, up to 1.3% of it on
        // the ground of Cinder and 1% on Rime.
        internal static double3 Tide(int world,double3 position,double epoch)
        {
            double r=math.max(1,math.length(position));
            return CatalogueAcceleration(world,position,epoch,out _)+position*(Mu(world)/(r*r*r));
        }
    }
}
