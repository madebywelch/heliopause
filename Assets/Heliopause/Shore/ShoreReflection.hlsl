#ifndef HELIOPAUSE_SHORE_REFLECTION
#define HELIOPAUSE_SHORE_REFLECTION

#include "../Shaders/MarineSky.hlsl"
float4 _Gust;
float4 _JetMouth8[8]; // ship-space origin, thrust after atmospheric attenuation
float4 _JetDirection8[8]; // nozzle axis and gas return depth in metres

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
    for (int j = 0; j < 8; ++j)
    {
        float3 offset = p - _JetMouth8[j].xyz;
        float3 axis = _JetDirection8[j].xyz;
        float axial = dot(offset,axis);
        float d = max(0,axial);
        float coupling = smoothstep(0,.32,d);
        float depth = _JetDirection8[j].w;
        float vent = (depth>0 ? 1-smoothstep(0,max(depth,.001),-axial) : 0) * (1-coupling);
        float width = .45 + .24*d + 1.3*vent;
        float3 wind = _Gust.xyz - axis*dot(axis,_Gust.xyz);
        float3 radial = (offset-axis*axial-wind*(.0015*d*d))/width;
        float reach = (coupling+vent)*(1-smoothstep(6,17,d));
        float pressure = _JetMouth8[j].w*reach*exp2(-1.35*dot(radial,radial))/(1+.019*d*d);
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
