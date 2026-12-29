using System;
using System.Collections.Generic;
using Unity.Mathematics;
using static Unity.Mathematics.math;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // One mouth fits within reach of an eight metre plot. Keep absolute
    // coordinates in doubles until the sample is relative to the lip.
    internal struct RimePit
    {
        internal bool active;
        double x,z;
        float2 along;
        internal float low;
        internal const float Radius=4.8f, Landing=2.4f, Roof=5.2f, Bed=-1.2f;

        internal RimePit(LifeLake.Mouth mouth)
        {
            active=true;
            x=mouth.East;
            z=mouth.North;
            along=mouth.Along;
            low=mouth.Height-LifeLake.Hall;
        }

        float2 Local(double east,double north)
        {
            float2 p=float2((float)(east-x),(float)(north-z));
            return float2(dot(p,along),dot(p,float2(-along.y,along.x)));
        }

        // The shaft lands on the rock shelf. The bed drops away across the crack.
        static float Floor(float2 q) => lerp(Landing,Bed,smoothstep(.75f,3.5f,q.y));
        internal float Bottom(double east,double north) => low+Floor(Local(east,north));

        // Negative inside. Keep the neck thin and let the ice curl down
        // into the pool at the far lip. The wall closes below low water.
        internal float Cut(double east,float y,double north,float surface)
        {
            float2 q=Local(east,north);
            float h=y-low;
            float neck=(length(q/(.5f*float2(LifeLake.Long,LifeLake.Broad)))-1)*(.5f*LifeLake.Broad);
            float wall=length(q)-Radius+.16f*sin(3*q.x+q.y)*sin(2*q.y-h);
            float roof=clamp(surface-low-1.15f,Roof-.5f,Roof-.45f*smoothstep(2,Radius,length(q)));
            float bell=max(wall,h-roof);
            return max((Floor(q)-h)*.45f,min(neck,bell));
        }
    }

    internal sealed partial class LifeLake
    {
        internal static bool InBell(double east,float height,double north,out GroundField field)
        {
            field=default;
            if(OceanWorld.World!=Home || !GroundLedger.TryField(east,north,out field) || !field.pit.active) return false;
            var pit=field.pit;
            return height>=pit.low+RimePit.Bed-.1f && height<pit.low+Hall &&
                pit.Cut(east,height,north,field.At(east,north).height)<.05f;
        }

        // Equilibrium tilt along the lake, projected onto its two opposite
        // ends. Limit the excursion in a bell to leave air under the ledge.
        internal float PoolLevel(Mouth mouth,double time)
        {
            int parent=OceanWorld.Host(Home);
            double radius=RadiusOf(Home),a=East/radius,b=North/radius;
            double3 separation=BinarySystem.Separation(Home,parent,time);
            double distance=length(separation);
            double3 u=separation/distance;
            double3 east=double3(cos(a),-sin(a)*cos(b),-sin(a)*sin(b));
            double3 north=double3(0,-sin(b),cos(b));
            double3 end=(Way.x*east+Way.y*north)*(mouth.Set?1:-1);
            double ratio=radius/distance;
            double k=BinarySystem.Mu(parent)/BinarySystem.Mu(Home)*ratio*ratio*ratio;
            double tilt=1.5*k*Width*dot(u,Orbit.Radial(a,b))*dot(u,end);
            const float half=(RimePit.Roof-1.5f)*.5f;
            return mouth.Height-Hall+half+clamp((float)tilt,-half,half);
        }
    }

    public static partial class GroundLedger
    {
        // Only the transient mesh index changes. No strokes or save entries.
        static readonly List<LifeLake> lakes=new();
        internal static World RimeWorld => Make(LifeLake.Home);
        internal static void Rime(World world,double east,double north)
        {
            LifeLake.Around(east,north,640,lakes);
            foreach(var lake in lakes)
            foreach(var m in lake.Mouths)
            {
                if(m.Tower || Math.Abs(m.East-east)>96 || Math.Abs(ImpactField.Wrap(LifeLake.Home,m.North-north))>96) continue;
                if(!world.mouths.Add((m.East,m.North))) continue;
                // Leave the join with the coarse terrain beyond the widest
                // part of the bell, including the neighbouring contour cells.
                const int reach=6;
                int left=Cell(m.East-reach,Spacing),right=Cell(m.East+reach,Spacing);
                int back=Cell(m.North-reach,Spacing),front=Cell(m.North+reach,Spacing);
                float low=m.Height-LifeLake.Hall+RimePit.Bed,high=m.Height;
                for(int i=left;i<=right+1;i++)
                for(int j=back;j<=front+1;j++)
                {
                    float h=Node(LifeLake.Home,world,i,j).height;
                    low=min(low,h);
                    high=max(high,h);
                    if(i>right || j>front) continue;
                    world.open.Add((i,j));
                    world.index.Add((Cell(i*Spacing,Chunk),Cell(j*Spacing,Chunk)));
                }
                Wake(world,null,left*Spacing,low,back*Spacing,(right+1)*Spacing,high,(front+1)*Spacing);
            }
        }
    }
}
