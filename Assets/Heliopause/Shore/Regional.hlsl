#ifndef HELIOPAUSE_REGIONAL_TERRAIN
#define HELIOPAUSE_REGIONAL_TERRAIN
#include "../Shaders/TerrainNoise.hlsl"
#include "../Shaders/Geology.hlsl"
TEXTURE2D(_ShelfRelief); SAMPLER(sampler_ShelfRelief);
float4 _TerrainFocus;
float _ShelfWidth;

float3 RegionalPoint(float2 xz)
{
    // Match the contact grid's arc coordinates in the overlap. At distance
    // converge on the sphere seen by the sky shader, including its curvature.
    float z = xz.y*lerp(_TerrainFocus.w,1,smoothstep(380,3200,length(xz)));
    float sag = (xz.x*xz.x+z*z)/3400000;
    return _SphereOrigin.xyz+PlanetVector(float3(xz.x,-sag,z));
}

float RegionalDatum(float3 p)
{
    float tide = _WorldVariant > .5 ? 0 : 1.52*(1-smoothstep(83,167,length(p)));
    return -.13-tide;
}

float RegionalElevation(float3 p, float sampleWidth)
{
    float3 q = Domain(p,_WorldVariant);
    float h = Ground(q,Continent(q),_WorldVariant,sampleWidth);
    if (_WorldVariant < .5 && dot(p,p)<.25*_ShelfWidth*_ShelfWidth)
    {
        float2 uv = p.xz/_ShelfWidth+.5;
        float shelf = SAMPLE_TEXTURE2D_LOD(_ShelfRelief,sampler_ShelfRelief,uv,0).r;
        h = shelf+RegionalDatum(p);
    }
    return h;
}

float3 RegionalRock(float3 p, float h, float footprint)
{
    float3 q = Domain(p,_WorldVariant);
    float mass = Continent(q);
    float detail = Field(RotateBand(q)*.00027);
    float3 rock = RegionalPalette(q,TerrainPalette(mass,h,detail,_WorldVariant),h);
    return ShelfTint(p,_WorldVariant)*Bedrock(q,rock,h,footprint)*(.52+.35*detail+.29*abs(Field(q*.0151)-.5));
}

half4 RegionalColor(float3 pos, float h, float2 xz)
{
    float range = length(xz);
    float distanceToEye = distance(_WorldSpaceCameraPos,pos);
    float coverage = smoothstep(258,363,distanceToEye)*(1-smoothstep(4450,5950,range))
        *(1-smoothstep(1490,2440,_TerrainFocus.z));
    // Let the sky's volumetric layer occlude distant terrain during entry.
    float overhead = smoothstep(_CloudLayer.x-100,_CloudLayer.y,_TerrainFocus.z);
    coverage *= 1-overhead*saturate(.24+_CloudLayer.z);
    float3 p = RegionalPoint(xz);
    clip(min(coverage-.002,h-RegionalDatum(p)));
    float footprint = distanceToEye/max(1,_ScreenParams.y);
    float3 rock = RegionalRock(p,h,footprint);
    float3 normal = SafeNormalize(cross(ddy(pos),ddx(pos)));
    float facing = dot(normal,_MainLightPosition.xyz);
    rock *= clamp(.73+.53*facing,.39,1.43);
    float extinction = distanceToEye*_MarineFog.w;
    float fog = 1-exp(-min(36,extinction*extinction));
    return half4(lerp(rock,_MarineFog.rgb,fog),coverage);
}
#endif
