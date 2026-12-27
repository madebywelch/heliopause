#ifndef HELIOPAUSE_CLOUD_SHADOW
#define HELIOPAUSE_CLOUD_SHADOW
#include "AerialPerspective.hlsl"
// The way of the sunlight through the clouds, for all that stands in it. The
// volume follows the eye and is relit piece by piece as the weather moves.
TEXTURE3D(_CloudSun); // optical depth towards the sun and straight up
float4 _CloudLee;     // unit wind aloft, half width of the light volume
float4 _CloudShift;   // ship over the middle of the volume, in tangent metres

static const float CloudRoof = 13600; // nothing is drawn above
static const float LightCurve = 3.2;  // how closely the volume crowds the eye

// Near by a cell resolves a single heap, at the rim a whole front.
float3 LightCell(float2 p, float y)
{
    float2 q = log(1+abs(p)/_CloudLee.w*(exp(LightCurve)-1))/LightCurve;
    return float3(sign(p)*min(q,1)*.5+.5,y/CloudRoof);
}

float CloudShade(float depth) { return 1-exp(-.30*depth); }

// Sunlight on a surface near the ship, relative to the light on the ship. The
// forecast already dims the sun itself for the cloud in front of the ship.
float CloudBeam(float3 pos)
{
    if (_CloudLee.w<=0) return 1;
    float3 p = AirTangent(pos);
    float3 cell = LightCell(p.xz+_CloudShift.xy,max(0,dot(_WaterPlane,float4(pos,1))));
    float shade = CloudShade(SAMPLE_TEXTURE3D_LOD(_CloudSun,sampler_LinearClamp,cell,0).r);
    return (1-.68*shade)/(1-.68*_LocalSun.w);
}
#endif
