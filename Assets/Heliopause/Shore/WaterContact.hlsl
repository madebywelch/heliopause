#ifndef HELIOPAUSE_WATER_CONTACT
#define HELIOPAUSE_WATER_CONTACT
#include "SeaState.hlsl"
#include "HullWater.hlsl"
TEXTURE2D(_SeaWake); SAMPLER(sampler_SeaWake);
float4 _SeaGrid, _FlightRotation, _WaterPlane;

// Resolve immersion and bubbles against the local patch, including jet wash.
// The mean hull plane only rejects points well beyond the largest crests.
float2 WaterContact(float3 ship)
{
    float depth = -dot(_WaterPlane,float4(ship,1));
    if (abs(depth) >= 12 || _SeaGrid.x <= 0) return float2(depth,0);
    float3 q = _FlightRotation.xyz;
    float3 p = ship + 2*cross(q,cross(q,ship)+_FlightRotation.w*ship);
    float column;
    float level = SeaSurface(p.xz,column).x;
    if (column <= 0) return float2(-100,0);
    float4 wake = SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_SeaWake,p.xz*_SeaGrid.x+.5,0);
    depth = level + wake.x*saturate(column*.65) - p.y - _SeaGrid.w;
    return float2(DepthAboard(ship,depth,_WaterPlane.y),wake.z);
}
#endif
