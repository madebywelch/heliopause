using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // A rigidly rotating four-body solution in metres and simulated seconds.
    // Shape is the mass-centred central configuration for the catalogue GM
    // values. Unit length is the initial Vesper to Ochre vector. The test
    // recomputes each body's gravitational acceleration from all three peers.
    [AutoStaticsCleanup]
    public static partial class BinarySystem
    {
        static readonly double3 Axis=new(6750000,7950000,22600000);
        static readonly double Length=math.length(Axis);
        static readonly double3 Across=math.normalize(math.cross(new double3(1,0,0),Axis))*Length;
        static readonly double Rate=Math.Sqrt(12.179870001496926e12/(Length*Length*Length));
        internal static readonly double3 Spin=math.normalize(math.cross(Axis,Across))*Rate;

        static double2 Shape(int world) => world switch
        {
            0 => new(-.4495740168775954, .4525851856063222),
            1 => new( .5504259831224045, .4525851856063222),
            2 => new(-.3732535232854756,-.5618034929026248),
            3 => new( .5813621798569326,-.4807136296340274),
            _ => throw new ArgumentOutOfRangeException(nameof(world))
        };

        public static double Time { get; private set; }
        public static double Period => 2*Math.PI/Rate;
        public static double Mu(int world) => OceanWorld.Mu(world);
        internal static double Distance(int a,int b) => Length*math.distance(Shape(a),Shape(b));
        public static int Next(int world) => (world+1)%OceanWorld.WorldCount;

        public static void Reset(double epoch=0) => Time=double.IsFinite(epoch)?epoch:0;
        public static void Advance(double seconds)
        {
            if(seconds>0 && double.IsFinite(Time+seconds)) Time+=seconds;
        }

        // A shared sky belongs to the session, including when the host rides
        // as a passenger. Network samples adjust its rate, never the pose of
        // a planet in a single frame. Local orbital acceleration is independent.
        internal sealed class CrewClock
        {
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
                epoch+=dt+Math.Clamp(correction,-.12*dt,.12*dt);
                return epoch;
            }
        }

        internal static void Follow(CrewClock clock,double now) => Time=clock.At(now);

        readonly struct Plane
        {
            readonly double3 x,y;
            internal Plane(double epoch)
            {
                double phase=Rate*(epoch%Period),c=Math.Cos(phase),s=Math.Sin(phase);
                x=Axis*c+Across*s;
                y=Across*c-Axis*s;
            }

            internal double3 Point(int world)
            {
                var shape=Shape(world);
                return x*shape.x+y*shape.y;
            }
        }

        public static double3 Centre(int world,double epoch) => new Plane(epoch).Point(world);
        public static double3 Velocity(int world,double epoch) => math.cross(Spin,Centre(world,epoch));
        public static double3 Separation(int origin,int destination,double epoch)
        {
            var plane=new Plane(epoch);
            return plane.Point(destination)-plane.Point(origin);
        }

        // Only one of the widely separated discs can eclipse the star at once.
        internal static double3 Transit(int world,double epoch)
        {
            var plane=new Plane(epoch);
            var centre=plane.Point(world);
            var sun=SolarSystem.Centre(epoch)-centre;
            double best=double.NegativeInfinity;
            double3 result=default;
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                if(i==world) continue;
                var direction=plane.Point(i)-centre;
                double score=math.dot(sun,math.normalize(direction));
                if(score>best) { best=score; result=direction; }
            }
            return result;
        }

        internal static double3 Acceleration(int world,double3 position,double epoch,out double3 tide,out int dominant)
        {
            var plane=new Plane(epoch);
            var centre=plane.Point(world);
            tide=SolarSystem.Tide(centre+position,epoch);
            // Remove the acceleration of this translating planet frame.
            var acceleration=tide+centre*(Rate*Rate);
            dominant=world;
            double pull=1.1*Mu(world)/math.max(1,math.lengthsq(position));
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                var delta=plane.Point(i)-centre-position;
                double squared=math.lengthsq(delta);
                if(squared>0) acceleration+=delta*(Mu(i)/(squared*Math.Sqrt(squared)));
                double candidate=Mu(i)/math.max(1,squared);
                if(candidate>pull) { dominant=i; pull=candidate; }
            }
            return acceleration;
        }
    }
}
