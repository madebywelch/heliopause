#ifndef HELIOPAUSE_SHORE_REFLECTION
#define HELIOPAUSE_SHORE_REFLECTION

#include "../Shaders/MarineSky.hlsl"
float4 _Gust;
float4 _JetMouth[6]; // ship-space origin, thrust after atmospheric attenuation
float4 _JetDirection[6];

float WindStrength()
{
    return saturate(_Gust.w / 15);
}

// The cone reaches both land and water, including grazing passes. Crosswind
// bends the stream progressively as mass is entrained downstream.
float WakePressure(float3 p, out float across)
{
    across = 0;
    if (dot(p,p) > 729) return 0;
    float total = 0;
    [unroll]
    for (int j = 0; j < 6; ++j)
    {
        float3 offset = p - _JetMouth[j].xyz;
        float3 axis = _JetDirection[j].xyz;
        float d = max(0,dot(offset,axis));
        float width = .45 + .24*d;
        float3 wind = _Gust.xyz - axis*dot(axis,_Gust.xyz);
        float3 radial = (offset-axis*d-wind*(.0015*d*d))/width;
        float reach = smoothstep(0,.32,d)*(1-smoothstep(6,17,d));
        float pressure = _JetMouth[j].w*reach*exp2(-1.35*dot(radial,radial))/(1+.019*d*d);
        total += pressure;
        across += radial.x*pressure;
    }
    across /= max(.0001,total);
    return min(1.4,total);
}

float3 StormReflection(float3 ray, float roughness)
{
    return MarineSky(ray,roughness);
}
#endif
