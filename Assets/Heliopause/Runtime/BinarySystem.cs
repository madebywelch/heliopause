using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // Two close binaries share a stellar orbit. Each pair has its own
    // analytical circular solution about a moving centre of mass. Lengths
    // are metres, epochs are simulated seconds and mu is GM in m³/s².
    [AutoStaticsCleanup]
    public static partial class BinarySystem
    {
        readonly struct Pair
        {
            internal readonly double Distance,Rate,Total;
            internal readonly double3 Spin;
            readonly double3 start,tangent;

            internal Pair(int first,double3 initial)
            {
                start=initial;
                Distance=math.length(start);
                Total=Mu(first)+Mu(first+1);
                tangent=math.normalize(math.cross(new double3(1,0,0),start))*Distance;
                Rate=Math.Sqrt(Total/(Distance*Distance*Distance));
                Spin=math.normalize(math.cross(start,tangent))*Rate;
            }

            internal double3 Offset(double epoch)
            {
                double angle=Rate*(epoch%(2*Math.PI/Rate));
                return start*Math.Cos(angle)+tangent*Math.Sin(angle);
            }
        }

        static readonly Pair Inner=new(0,new double3(6750000,7950000,22600000));
        static readonly Pair Outer=new(2,new double3(17600000,8250000,6500000));
        static Pair SystemFor(int world) => world<2 ? Inner : Outer;
        public static int Companion(int world) => world^1;
        public static double Time { get; private set; }
        public static double Period => 2*Math.PI/Inner.Rate;
        public static double Mu(int world) => OceanWorld.Mu(world);
        internal static double Distance(int world) => SystemFor(world).Distance;
        internal static double3 Spin(int world) => SystemFor(world).Spin;

        public static void Reset(double epoch=0) => Time=double.IsFinite(epoch)?epoch:0;
        public static void Advance(double seconds)
        {
            if(seconds>0 && double.IsFinite(Time+seconds)) Time+=seconds;
        }

        internal static double3 Separation(int origin,double epoch)
        {
            var relative=SystemFor(origin).Offset(epoch);
            return (origin&1)==0?relative:-relative;
        }

        public static double3 Separation(int origin,int destination,double epoch) =>
            destination==Companion(origin) ? Separation(origin,epoch) : Centre(destination,epoch)-Centre(origin,epoch);

        internal static double3 PairOffset(int world,double epoch) =>
            Separation(world,epoch)*(-Mu(Companion(world))/SystemFor(world).Total);

        public static double3 Centre(int world,double epoch)
        {
            var offset=PairOffset(world,epoch);
            return world<2 ? offset : SolarSystem.Secondary(epoch)+offset;
        }

        public static double3 Velocity(int world,double epoch)
        {
            var local=math.cross(Spin(world),PairOffset(world,epoch));
            return world<2 ? local : SolarSystem.SecondaryVelocity(epoch)+local;
        }

        static double3 Attraction(double3 offset,double mu)
        {
            double d=math.length(offset);
            return d>0?offset*(mu/(d*d*d)):default;
        }

        // Subtract this pair's acceleration from the stellar and distant
        // planetary forces. Keep their combined work separate from the local
        // two-body potential. The same offsets select a new gravity frame.
        internal static double3 Acceleration(int world,double3 position,double3 companion,double epoch,
            out double3 tide,out int dominant)
        {
            int sibling=Companion(world);
            var pair=SystemFor(world);
            var relative=position-companion*(Mu(sibling)/pair.Total);
            var separation=SolarSystem.Secondary(epoch);
            var other=world<2 ? separation : -separation;
            int first=world<2 ? 2 : 0;
            var distant=SystemFor(first);
            var delta=distant.Offset(epoch);
            var toFirst=other-relative-delta*(Mu(first+1)/distant.Total);
            var toSecond=toFirst+delta;
            tide=SolarSystem.Tide(relative,epoch,world<2?default:separation)
                +Attraction(toFirst,Mu(first))+Attraction(toSecond,Mu(first+1))
                -other*(distant.Total/(SolarSystem.Distance*SolarSystem.Distance*SolarSystem.Distance));

            int strongest=world;
            double pull=1.1*Mu(world)/math.max(1,math.lengthsq(position));
            void Consider(int body,double3 offset)
            {
                double candidate=Mu(body)/math.max(1,math.lengthsq(offset));
                if(candidate<=pull) return;
                strongest=body;
                pull=candidate;
            }
            Consider(sibling,companion-position);
            Consider(first,toFirst);
            Consider(first+1,toSecond);
            dominant=strongest;
            return tide+Attraction(-position,Mu(world))+Attraction(companion-position,Mu(sibling))
                -companion*(Mu(sibling)/(pair.Distance*pair.Distance*pair.Distance));
        }
    }
}
