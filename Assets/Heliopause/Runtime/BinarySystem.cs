using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // Analytic circular solution for two mutually gravitating bodies. Lengths
    // are metres, epochs are simulated seconds, and mu is GM in m³/s².
    [AutoStaticsCleanup]
    public static partial class BinarySystem
    {
        const double Vesper=5.2e12, Ochre=3.9e12, Total=Vesper+Ochre;
        static readonly double3 Start=new(6750000,7950000,22600000);
        static readonly double3 Tangent=math.normalize(math.cross(new double3(1,0,0),Start))*math.length(Start);
        internal static readonly double Distance=math.length(Start);
        static readonly double Rate=Math.Sqrt(Total/(Distance*Distance*Distance));
        internal static readonly double3 Spin=math.normalize(math.cross(Start,Tangent))*Rate;

        public static double Time { get; private set; }
        public static double Period => 2*Math.PI/Rate;
        public static double Mu(int world) => world==0?Vesper:Ochre;

        public static void Reset(double epoch=0) => Time=double.IsFinite(epoch)?epoch:0;
        public static void Advance(double seconds)
        {
            if(seconds>0 && double.IsFinite(Time+seconds)) Time+=seconds;
        }

        internal static double3 Separation(int origin,double epoch)
        {
            double angle=Rate*(epoch%Period);
            var relative=Start*Math.Cos(angle)+Tangent*Math.Sin(angle);
            return origin==0?relative:-relative;
        }

        public static double3 Centre(int world,double epoch) =>
            Separation(world,epoch)*(-Mu(1-world)/Total);

        public static double3 Velocity(int world,double epoch) => math.cross(Spin,Centre(world,epoch));

        static double3 Attraction(double3 offset,double mu)
        {
            double d=math.length(offset);
            return d>0?offset*(mu/(d*d*d)):default;
        }

        // In a translating, nonrotating primary frame subtract the attraction
        // the companion exerts on the origin itself. The remainder is tidal.
        internal static double3 Acceleration(int world,double3 position,double3 companion,double epoch,out double3 tide)
        {
            double mu=Mu(1-world);
            tide=SolarSystem.Tide(position-companion*(mu/Total),epoch);
            return tide+Attraction(-position,Mu(world))+Attraction(companion-position,mu)
                -companion*(mu/(Distance*Distance*Distance));
        }
    }
}
