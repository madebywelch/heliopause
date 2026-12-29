using System;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal sealed class PulseGround
    {
        // Cubic radii concentrate samples near impact. Increasing the
        // bearing count with each ring keeps cells roughly as wide as deep.
        // Pairs of rings have 4,4,8,8,... bearings. Including the centre
        // an even N rings take (N+1)^2 samples. Both resolutions are even.
        const int Most=84;
        static int Bearings(int ring) => 4*((ring+1)/2);
        static int Cube(int i) => i*i*i;
        int rings;
        readonly float[] ground=new float[(Most+1)*(Most+1)];
        float range;

        // Prepare on a terrain worker, then hand off the completed field.
        internal void Prepare(in Place origin,float radius)
        {
            range=0;
            ground[0]=IntactHeight(origin.World,origin.East,origin.North,0);
            if(!float.IsFinite(radius) || radius<=0) return;
            // Vesper relief is the most expensive terrain to sample.
            rings=Highland(origin.World)?Most/2:Most;
            int at=1;
            for(int ring=1;ring<=rings;ring++)
            {
                double metres=(double)radius*Cube(ring)/Cube(rings);
                int count=Bearings(ring);
                for(int i=0;i<count;i++)
                {
                    double angle=2*Math.PI*i/count;
                    ground[at++]=IntactHeight(origin.World,origin.East+metres*Math.Sin(angle),
                        origin.North+metres*Math.Cos(angle),0);
                }
            }
            range=radius;
        }

        // Clockwise turns from north. Interpolate in metres between rings.
        internal float Height(float turn,float metres)
        {
            if(range==0 || metres<=0 || !float.IsFinite(metres) || !float.IsFinite(turn)) return ground[0];
            double bearing=turn-Math.Floor(turn);
            double distance=Math.Min(1,(double)metres/range)*Cube(rings);
            int ring=Math.Min(rings-1,(int)Math.Cbrt(distance));
            double span=Cube(ring+1)-Cube(ring);
            double t=(distance-Cube(ring))/span;
            double a=At(ring,bearing), b=At(ring+1,bearing);
            // Scale the two centred slopes by this interval in the uneven grid.
            double m=ring==0?b-a:(b-At(ring-1,bearing))*span/(Cube(ring+1)-Cube(ring-1));
            double n=ring+1==rings?b-a:(At(ring+2,bearing)-a)*span/(Cube(ring+2)-Cube(ring));
            return (float)Blend(a,b,m,n,t);
        }

        double At(int ring,double bearing)
        {
            if(ring==0) return ground[0];
            int count=Bearings(ring), start=1+count*(ring/2);
            double position=bearing*count;
            int i=(int)position;
            if(i==count) return ground[start];
            double a=ground[start+i], b=ground[start+(i+1)%count];
            double t=position-i;
            double m=(b-ground[start+(i+count-1)%count])*.5;
            double n=(ground[start+(i+2)%count]-a)*.5;
            return Blend(a,b,m,n,t);
        }

        // Clamp the Hermite curve to the two local samples at cliffs.
        static double Blend(double a,double b,double m,double n,double t)
        {
            double h=a+t*(m+t*(3*(b-a)-2*m-n+t*(m+n+2*(a-b))));
            return Math.Clamp(h,Math.Min(a,b),Math.Max(a,b));
        }
    }
}
