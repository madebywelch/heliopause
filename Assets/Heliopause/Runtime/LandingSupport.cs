using UnityEngine;

namespace Heliopause
{
    // Ground heights are in metres relative to the ground below the cabin.
    // A foot can carry compression only. The keel and travel stops are rigid.
    internal sealed class LandingSupport
    {
        // Low points of the lift nozzles, forebody, keel, drive cradles and
        // chines, in ship coordinates. Keep the centre probe for sharp crests.
        internal static readonly Vector3[] Belly={
            new(0,-.49f,0),
            new(-1.49f,-.63f,3.22f),new(1.49f,-.63f,3.22f),
            new(-1.49f,-.63f,2.88f),new(1.49f,-.63f,2.88f),
            new(-1.15f,-.63f,3.40f),new(1.15f,-.63f,3.40f),
            new(-1.15f,-.63f,2.69f),new(1.15f,-.63f,2.69f),
            new(-1.60f,-.47f,3.94f),new(1.60f,-.47f,3.94f),
            new(-.62f,-.27f,5.22f),new(.62f,-.27f,5.22f),
            new(-1.41f,-.49f,-2.5f),new(1.41f,-.49f,-2.5f),
            new(-1.43f,-.49f,-3.90f),new(1.43f,-.49f,-3.90f),
            new(-1.45f,-.49f,-5.44f),new(1.45f,-.49f,-5.44f),
            new(-.49f,-.49f,-5.4f),new(.49f,-.49f,-5.4f),
            new(-1.32f,-.37f,-6.34f),new(1.32f,-.37f,-6.34f),
            // Lift nozzle lips and the outer edges of their forward floodlights.
            new(-2.95f,-.24f,-5.92f),new(2.95f,-.24f,-5.92f),
            new(-2.81f,-.24f,-6.17f),new(2.81f,-.24f,-6.17f),
            new(-2.72f,-.27f,-5.19f),new(2.72f,-.27f,-5.19f),
            new(-3.40f,-.12f,-5.94f),new(3.40f,-.12f,-5.94f),
            new(-3.20f,-.10f,-.35f),new(3.20f,-.10f,-.35f),
            // The bow and drive shoulders carry the load during steep impacts.
            new(-2.96f,-.08f,1.44f),new(2.96f,-.08f,1.44f),
            new(-1.83f,-.35f,3.97f),new(1.83f,-.35f,3.97f),
            new(-1.22f,.22f,6.10f),new(1.22f,.22f,6.10f),
            new(-.76f,.41f,6.84f),new(.76f,.41f,6.84f),
            new(-.39f,.49f,7.10f),new(.39f,.49f,7.10f),
            new(-3.43f,-.02f,-6.32f),new(3.43f,-.02f,-6.32f),
            new(-3.69f,.50f,-7.33f),new(3.69f,.50f,-7.33f),
            new(-3.55f,.54f,-7.54f),new(3.55f,.54f,-7.54f),
            new(-3.04f,.74f,-8.29f),new(3.04f,.74f,-8.29f),
            new(-.54f,.21f,-7.20f),new(.54f,.21f,-7.20f)
        };
        internal readonly float[] grade=new float[Belly.Length];
        internal readonly float[] pad=new float[4];

        // Force units are one strut's spring rate. Loaded height on four feet
        // is the deck datum, so their combined preload balances the weight.
        const float Spring=LandingGear.UnloadedTravel;
        const float Weight=4*Spring;
        const float Stop=LandingGear.LoadedStop+.02f;

        internal float Height(Vector3 up,int mask,out float energy) =>
            Height(up,mask,grade,pad,out energy);

        internal static float FlatHeight(Vector3 up,int mask) => Height(up,mask,null,null,out _);

        static float Height(Vector3 up,int mask,float[] grade,float[] pad,out float energy)
        {
            var feet=LandingGear.Feet;
            float baseY=feet[0].y;
            float floor=float.NegativeInfinity;
            for(int i=0;i<Belly.Length;i++)
                floor=Mathf.Max(floor,(grade==null?0:grade[i])+baseY-Vector3.Dot(up,Belly[i]));

            // Find the free spring equilibrium, then enforce the hard stops.
            // Any foot extending beyond its free length drops out of the solve.
            System.Span<float> spring=stackalloc float[4];
            int count=0;
            for(int i=0;i<4;i++)
            {
                float surface=pad==null?0:pad[i];
                if((mask&(1<<i))==0 || !float.IsFinite(surface)) continue;
                float contact=surface+baseY-Vector3.Dot(up,feet[i]);
                floor=Mathf.Max(floor,contact+Stop*up.y);
                spring[count++]=contact+Spring*up.y;
            }
            int loaded=count;
            while(loaded>0)
            {
                float sum=0;
                for(int i=0;i<loaded;i++) sum+=spring[i];
                floor=Mathf.Max(floor,(sum-Weight)/loaded);
                int before=loaded;
                for(int i=loaded-1;i>=0;i--)
                    if(spring[i]<=floor) spring[i]=spring[--loaded];
                if(loaded==before) break;
            }

            float center=(feet[0].z+feet[2].z)*.5f;
            energy=Weight*(floor+center*up.z);
            for(int i=0;i<loaded;i++)
            {
                float compression=spring[i]-floor;
                energy+=.5f*compression*compression;
            }
            return floor;
        }

        // Minimize gravity plus spring energy over roll and pitch. An equal
        // change in height at each axle keeps diagonal failures unbiased.
        internal Vector3 Rest(int mask)
        {
            var feet=LandingGear.Feet;
            float ratio=(feet[1].x-feet[0].x)/(feet[0].z-feet[2].z);
            var best=Vector3.up;
            Height(best,mask,out float minimum);
            float step=.12f;
            for(int pass=0;pass<20 && step>.00025f;pass++)
            {
                var start=best;
                for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j++)
                {
                    if(i==0 && j==0) continue;
                    float x=start.x+i*step,z=start.z+j*step*ratio;
                    float square=1-x*x-z*z;
                    if(square<.59f) continue;
                    var up=new Vector3(x,Mathf.Sqrt(square),z);
                    Height(up,mask,out float energy);
                    if(energy>=minimum) continue;
                    best=up;
                    minimum=energy;
                }
                if(best==start) step*=.5f;
            }
            return best;
        }
    }
}
