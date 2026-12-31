#if UNITY_EDITOR
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // A single test reach. Snapshot the origin in Relief jobs, never read
    // the editor switch from a worker. No flight selects this reach.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class Freshwater
    {
        internal static double3 Origin; // east, height of pool, north
        internal static float Lip(float x)=>-1.45f+.16f*sin(1.7f*x)+.07f*cos(3.4f*x);
        internal const float ThrowDistance=5.2f; // metres downstream from the lip
        internal static float Centre(float z) => 2.2f*sin(.17f*z)+.7f*sin(.32f*z);
        internal static float Level(float z) => z>=0 ? 7+.09f*z+.65f*smoothstep(8,12,z) : .04f*min(0,z+23);

        // A hard sill interrupts the grade. Water scours a bowl at its foot,
        // then escapes through a narrow notch at the far end of the pool.
        internal static float Bed(float x,float z)
        {
            float d=abs(x-Centre(z));
            float bowl=3.8f*(1-length(float2(x/14,(z+12)/12)));
            float channel=.86f-.105f*d*d;
            float depth=z<0 ? max(channel,bowl) : channel;
            float bank=2.6f+.9f*sin(.41f*x+.13f*z)+.8f*cos(.36f*z);
            return Level(z)-max(depth,-bank)+.13f*sin(x*1.7f+z*.6f);
        }

        internal static bool Water(double east,double north,out float height)
        {
            height=0;
            if(Origin.y==0 || OceanWorld.World!=0) return false;
            float x=(float)(east-Origin.x),z=(float)(north-Origin.z);
            if(z < -34 || z>34 || abs(x)>17 || (z>=0 && abs(x-Centre(z))>5)) return false;
            height=(float)Origin.y+Level(z)+OpenOcean.Draft;
            return true;
        }
    }
}
#endif
