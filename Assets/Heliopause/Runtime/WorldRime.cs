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
        internal float water;

        internal RimePit(LifeLake.Mouth mouth)
        {
            active=true;
            x=mouth.East;
            z=mouth.North;
            along=mouth.Along;
            water=mouth.Height-LifeLake.Hall;
        }

        // Negative inside the air bell. The lid follows the local ground,
        // while each isolated pool stays level below its own rim.
        internal float Cut(double east,float y,double north,float surface)
        {
            float2 p=float2((float)(east-x),(float)(north-z));
            float flare=1.8f*smoothstep(1.3f,5.8f,surface-y);
            float2 radius=.5f*float2(LifeLake.Long,LifeLake.Broad)+flare;
            float2 q=float2(dot(p,along),dot(p,float2(-along.y,along.x)));
            return max(water-y,(length(q/radius)-1)*radius.y);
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
                const int reach=4;
                int left=Cell(m.East-reach,Spacing),right=Cell(m.East+reach,Spacing);
                int back=Cell(m.North-reach,Spacing),front=Cell(m.North+reach,Spacing);
                float low=m.Height-LifeLake.Hall,high=m.Height;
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
