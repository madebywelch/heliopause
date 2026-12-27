#ifndef HELIOPAUSE_CLOUD_SHADOW
#define HELIOPAUSE_CLOUD_SHADOW
#include "AerialPerspective.hlsl"
// The way of the sunlight through the clouds, for all that stands in it. The
// volume follows the eye and is relit piece by piece as the weather moves. Each
// new one fades in over the one before, so no shadow ever moves in a step.
TEXTURE3D(_CloudSun);     // optical depth towards the sun and straight up
TEXTURE3D(_CloudSunPast); // the same from the page before
float4 _CloudLee;         // unit wind aloft, half width of the light volume
float4 _CloudTrade;       // unit wind of the whole planet, which no page turns
float4 _CloudShift;       // ship on the tangent plane of the maps, its east on their axes
float4 _CloudFade;        // from that plane to the middle of the volume, and of the one before
float4 _CloudBefore;      // half width of the one before, share of the new one

static const float CloudRoof = 13600; // nothing is drawn above
static const float LightReach = 368;  // finest cells from the middle to the rim

// Near by a cell resolves a single heap, at the rim a whole front. Cells double
// four times on the way out. All corners lie on one lattice, on which CloudAtlas
// moves the volume, so what stays in view is lit at the same places again.
float3 LightCell(float2 p, float width, float y)
{
    float2 x = abs(p)*(LightReach/width);
    float2 n = min(min(x,min(7+x/2,17+x/4)),min(28+x/8,40+x/16));
    return float3((sign(p)*min(n,63)+64.5)/128,y/CloudRoof);
}

float CloudShade(float depth) { return 1-exp(-.30*depth); }

// Optical depths over a point of the tangent plane. The light itself fades from
// page to page. The depth would hold back and then rush through the last of it.
float2 LightDepth(float2 p, float y)
{
    float2 past = SAMPLE_TEXTURE3D_LOD(_CloudSunPast,sampler_LinearClamp,LightCell(p+_CloudFade.zw,_CloudBefore.x,y),0).rg;
    float2 now = SAMPLE_TEXTURE3D_LOD(_CloudSun,sampler_LinearClamp,LightCell(p+_CloudFade.xy,_CloudLee.w,y),0).rg;
    return log(lerp(exp(-.30*past),exp(-.30*now),_CloudBefore.y))/-.30;
}

// Sunlight on a surface near the ship, relative to the light on the ship. The
// forecast already dims the sun itself for the cloud in front of the ship.
float CloudBeam(float3 pos)
{
    if (_CloudLee.w<=0) return 1;
    float3 p = AirTangent(pos);
    float2 turn = _CloudShift.zw, plane = _CloudShift.xy+float2(p.x*turn.x-p.z*turn.y,p.x*turn.y+p.z*turn.x);
    float shade = CloudShade(LightDepth(plane,max(0,dot(_WaterPlane,float4(pos,1)))).r);
    return (1-.68*shade)/(1-.68*_LocalSun.w);
}
#endif
