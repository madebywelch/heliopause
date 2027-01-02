using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // One candidate resistant bed per 32 drainage edges. The edge itself
    // supplies the head, width and direction. Both relief samplers read this
    // same tangent frame, including the displacement from the baked river.
    struct RiverFalls
    {
        internal float4 centre, upstream; // w = scale and pool elevation
        internal static uint Edge(uint slot)
        {
            uint hash = slot * 2654435769u;
            return slot * 32 + (hash >> 27);
        }

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        internal struct Locate : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ReliefNode> nodes;
            [WriteOnly] public NativeArray<RiverFalls> sites;
            public double radius;

            public void Execute(int slot)
            {
                uint t = Edge((uint)slot);
                var a = nodes[(int)t];
                var b = nodes[(int)(a.next & 0xffffff)];
                float width = .05f * ((a.width & 65535) + (b.width & 65535));
                if (width < 14 || width > 24 || b.height < Relief.Drowned + 8) return;
                double3 start = new(a.x,a.y,a.z), end = new(b.x,b.y,b.z);
                float span = (float)distance(start,end);
                float grade = 1.5f * (a.height - b.height) / max(span,1);
                if (grade < .065f || grade > .18f) return;
                // Invert the coast and valley displacements as in ReliefOutlet.
                // Two stations give the local heading even on a meander.
                double3 across = normalize(cross(start,end));
                float wa = Relief.OpenWidth(.1f * (a.width & 65535));
                float wb = Relief.OpenWidth(.1f * (b.width & 65535));
                double3 Station(float u)
                {
                    float swing = Relief.Swing(t,u,span,wa,wb,width,out _,out _);
                    return lerp(start,end,u) + across * swing;
                }
                if (!Invert(Station(.5f),out var up) || abs(up.x) > .72 ||
                    !Invert(Station(.5f - 16/span),out var above)) return;
                double3 axis = (above-up)*radius;
                if (length(axis) < 9 || length(axis) > 26) return;
                float scale = clamp((width-8)*.13f,1,1.65f);
                sites[slot] = new RiverFalls {
                    centre = float4(float3(up*radius),scale),
                    upstream = float4(float3(normalize(axis)),.5f*(a.height+b.height)-Relief.Drowned-3.5f*scale)
                };
            }

            readonly bool Invert(double3 target,out double3 up)
            {
                up = normalize(target);
                for(int i=0;i<24;i++)
                {
                    var delta = target-Relief.ChannelPoint(up,radius,4);
                    delta -= up*dot(delta,up);
                    if(lengthsq(delta)<.04) return true;
                    up = normalize(up+delta/radius);
                }
                return false;
            }
        }

        // Convert planet metres to the local grid's latitude and longitude
        // arc metres. The renderer and the contact query use the same pose.
        internal readonly double2 Origin
        {
            get
            {
                double3 p = centre.xyz;
                return double2(atan2(p.x,length(p.yz)),Wrap(atan2(p.z,p.y)-ReliefMap.Turn,1))*ReliefMap.Radius;
            }
        }
        internal static double Wrap(double arc,double radius) =>
            abs(arc)<=PI_DBL*radius ? arc : System.Math.IEEERemainder(arc,2*PI_DBL*radius);

        internal readonly Vector2 Heading
        {
            get
            {
                float3 up = normalize(centre.xyz);
                float3 north = normalize(float3(0,-up.z,up.y));
                return new Vector2(dot(upstream.xyz,cross(up,north)),dot(upstream.xyz,north));
            }
        }

        // The fine strip lies above the four-metre river triangles. Follow
        // the ballistic sheets down to each landing, including the wet shelf.
        internal const float Pitch=2.05f, Flight=1.1f;
        internal static float Lip(float x) => -1.45f+.16f*sin(1.7f*x)+.07f*cos(3.4f*x);
        internal static float Width(int step) => 2.5f+step*1.15f;
        internal readonly float Stage(double east,double north,float standing)
        {
            var offset = double2(east,north)-Origin;
            float2 d = float2((float)offset.x,(float)Wrap(offset.y,ReliefMap.Radius))/centre.w;
            var dir = Heading;
            float x = d.x*dir.y-d.y*dir.x, z = d.x*dir.x+d.y*dir.y;
            if(abs(x)>5.2f || z>6 || z< -7) return standing;
            float run = Lip(x)-z;
            int step = clamp((int)floor(run/Pitch),0,2);
            float travel = run-step*Pitch, v = saturate(travel/Flight);
            float wash = saturate((travel-Flight)/(Pitch-Flight));
            float approach = saturate(-run/(6-Lip(x)));
            float width = Width(step)+.35f*v+.8f*wash+1.5f*approach;
            if(abs(x)>width || travel>Pitch) return standing;
            float level = upstream.w + centre.w*(7-(step+v*v)*(7f/3))+OpenOcean.Draft;
            if(step<2 && wash>0)
                level+=centre.w*.09f*sin(PI*wash)*(1+.4f*sin(16.5f*(1+x/width)));
            return max(standing,level-.06f*centre.w*approach);
        }
    }
}
