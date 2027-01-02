using System;
using System.Collections.Generic;
using Unity.Mathematics;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static class ReliefOutlet
    {
        internal const int Edge = 1285390;
        internal const int Samples = 512;
        internal static double Year => 2*Math.PI*Math.Sqrt(Math.Pow(SolarSystem.MeanDistance(0),3)/SolarSystem.Mu);

        // Single headwater cell. Sample rain at the spring over one orbit.
        // Model assumptions: full rain delivers 5 mm/h. After evaporation and
        // quick runoff, 30% recharges a linear reservoir with one orbit of lag.
        // Solve the periodic initial storage, so a dry year cannot invent flow.
        internal static (double rainMm, double low, double high) Budget(int2 spring)
        {
            double dt = Year/Samples, retained = Math.Exp(-1.0/Samples);
            double side = Radius*Math.PI/(2*Relief.N); // same nominal area as bake.c
            double lat = spring.x/Radius, lon = spring.y/Radius;
            var point = Point(lat,lon);
            var recharge = new double[Samples];
            double rain = 0, stored = 0;
            for (int i = 0; i < Samples; i++)
            {
                double time = i*dt;
                if (WorldClimate.Celsius(0,lat,lon,6,0,time) > 0)
                {
                    double mm = new Squall.FrontReading(0,point,(float)time,0,natural:true).Rain * 5 * dt/3600;
                    rain += mm;
                    recharge[i] = mm * .001 * side * side * .30;
                }
                stored = stored*retained + recharge[i];
            }
            stored /= 1 - Math.Exp(-1);
            double low = double.PositiveInfinity, high = 0;
            foreach (double input in recharge)
            {
                double discharge = stored*(1-retained)/dt;
                low = Math.Min(low,discharge);
                high = Math.Max(high,discharge);
                stored = stored*retained + input;
            }
            return (rain,low,high);
        }

        // Well-mixed column with surface heat exchange (assume 30 W/m²/K).
        // Repeat one orbit to equilibrium. Treat any freezing as a failed
        // liquid screen rather than predicting ice thickness or salt depression.
        internal static double ColdWater(int2 p)
        {
            double dt = Year/Samples, keep = Math.Exp(-30*dt/(4.18e6*Depth(p)));
            var air = new float[Samples];
            double water = 0;
            for (int i = 0; i < Samples; i++)
            {
                air[i] = WorldClimate.Celsius(0,p.x/Radius,p.y/Radius,0,0,i*dt);
                water = keep*water + (1-keep)*air[i];
            }
            water /= 1-Math.Pow(keep,Samples);
            double cold = water;
            foreach (float temperature in air)
            {
                water = keep*water + (1-keep)*temperature;
                cold = Math.Min(cold,water);
            }
            return cold;
        }

        // Start six metres above the drowned coast. Invert the meander and coast
        // offsets in the tangent plane. Reject folds that fail to converge.
        static bool Source(ReliefNode a, ReliefNode b, out int2 start)
        {
            start = default;
            double3 land = new(a.x, a.y, a.z), sea = new(b.x, b.y, b.z);
            double u = .5;
            for (int i = 0; i < 16; i++)
                u -= (u*u*(3-2*u) - (1 - (Relief.Drowned+6)/a.height)) / (6*u*(1-u));
            double3 target = math.lerp(land, sea, u);
            double3 up = math.normalize(target);
            for (int i = 0; i < 32; i++)
            {
                var delta = target - Relief.ChannelPoint(up, Radius, ReliefMap.SurfaceRevision);
                delta -= up * math.dot(delta, up);
                if (math.length(delta) < .25)
                {
                    double2 angle = new(Math.Asin(up.x), Math.Atan2(up.z, up.y) - ReliefMap.Turn);
                    start = (int2)math.round(angle * (Radius / Spacing)) * Spacing;
                    return true;
                }
                up = math.normalize(up + delta / Radius);
            }
            return false;
        }

        internal static float Depth(int2 p) => Waterline(p.x,p.y) - OpenOcean.Draft - IntactHeight(p.x,p.y);

        // TU Delft, Hydrology of Catchments, eq. 4.15. Integrate d(log S)/dx
        // = -Q/(A D) upstream from marine water at 5 m. Assume a well-mixed
        // channel, D = 1 m²/s and a parabolic wetted section cut into the
        // baked bed (half-width W and incision as in Relief.Valleys).
        internal static double SaltFraction(List<int2> path, int station, double discharge)
        {
            var node = ReliefMap.Nodes[Edge];
            double width = 3.2 * (node.width & 65535)/32;
            double incision = .06*width + .8;
            double resistance = 0;
            for (int i = path.Count-1; i > station; i--)
            {
                double depth = .5*(Depth(path[i])+Depth(path[i-1]));
                double area = 4.0/3 * width * Math.Min(1, Math.Sqrt(depth/incision)) * depth;
                resistance += math.distance((double2)path[i],(double2)path[i-1])/area;
            }
            return Math.Exp(-discharge*resistance);
        }

        // Only edges of the contact triangles. A diagonal across the other
        // split can jump a dry ridge. Stop on any sink, including a flat.
        internal static List<int2> Trace()
        {
            if (World != 0 || ReliefMap.Revision < 2 || !ReliefMap.Covers(0)) return null;
            var a = ReliefMap.Nodes[Edge];
            var b = ReliefMap.Nodes[(int)(a.next & 0xffffff)];
            if (a.height <= Relief.Drowned+6 || b.height >= 0 || !Source(a,b,out var p)) return null;
            float depth = Depth(p);
            if (depth >= -1) return null;
            var path = new List<int2>();
            for (int step = 0; step < 512; step++)
            {
                path.Add(p);
                if (depth >= 5) return path;
                int2 next = p;
                double best = 0;
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    if (x == z) continue;
                    int2 q = p + new int2(x,z)*Spacing;
                    double slope = (Depth(q)-depth) / Math.Sqrt(x*x+z*z);
                    if (slope > best) (best,next) = (slope,q);
                }
                if (best == 0) return null;
                p = next;
                depth = Depth(p);
            }
            return null;
        }
    }
}
