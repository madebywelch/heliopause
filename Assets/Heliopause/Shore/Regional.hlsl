#ifndef HELIOPAUSE_REGIONAL_TERRAIN
#define HELIOPAUSE_REGIONAL_TERRAIN
#include "../Shaders/TerrainNoise.hlsl"
#include "../Shaders/Geology.hlsl"
TEXTURE2D(_ShelfRelief); SAMPLER(sampler_ShelfRelief);
float4 _TerrainFocus;
float4 _GroundObserver; // Eye in ship-centred tangent metres when walking outside
float _GroundCoverage;
float _ShelfWidth;

// Only suppress the approach grid inside a fully resident circle of cells.
// The ring can still be filling after a jump or abrupt change of course.
float RegionalBlend(float distanceToEye)
{
    float end = clamp(_GroundCoverage,1,363);
    return smoothstep(max(0,end-105),end,distanceToEye);
}

float3 RegionalPoint(float2 xz)
{
    // Match the contact grid's arc coordinates in the overlap. At distance
    // converge on the sphere seen by the sky shader, including its curvature.
    float z = xz.y*lerp(_TerrainFocus.w,1,smoothstep(380,3200,length(xz-_GroundObserver.xz)));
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

// Tree roots share the 64 m patch, SiteSeed, and xorshift sequence used by
// FloraField.Grow. Test the four closest jitter cells together. Retain
// metre-scale coordinates even when the planetary origin is millions away.
uint _CanopySeed;
float4 _CanopyPatch;
float _CanopySpan;
float4 _TreeWindow;
TEXTURE2D(_TreeSites); SAMPLER(sampler_TreeSites);

float TreeSite(int2 cell)
{
    // _TreeWindow.xy is the ring offset and zw its lower inclusive cell.
    // Reject cells outside the window before wrapping the texture lookup.
    float2 offset = cell-_TreeWindow.zw;
    if (any(offset<0) || any(offset>=_CanopySpan)) return 0;
    float2 uv = (cell+_TreeWindow.xy+.5)/_CanopySpan;
    return round(SAMPLE_TEXTURE2D_LOD(_TreeSites,sampler_TreeSites,uv,0).r*255);
}

float4 CanopyDraw(inout uint4 state)
{
    state ^= state << 13;
    state ^= state >> 17;
    state ^= state << 5;
    return (state >> 8) * (1.0/16777216.0);
}

float2 CanopyRoot(float2 local, float fidelity, out float3 values, out float record)
{
    float2 uv = local*_CanopyPatch.z;
    int2 cell = (int2)floor(uv);
    float2 f = frac(uv);
    int2 side = (int2)step(.5,f)*2-1;
    int4 x = int4(0,side.x,0,side.x);
    int4 z = int4(0,0,side.y,side.y);
    uint4 h = _CanopySeed + (uint4)(x+cell.x)*1597334677u + (uint4)(z+cell.y)*2798796415u;
    h = (h ^ (h >> 16))*0x7feb352du;
    h = (h ^ (h >> 15))*0x846ca68bu;
    h = max(1u,(h ^ (h >> 16)) ^ 0xa341316cu);
    float4 dx = x+.1+.8*CanopyDraw(h)-f.x;
    float4 dz = z+.1+.8*CanopyDraw(h)-f.y;
    float4 d = dx*dx+dz*dz;
    float4 sites = 0;
    if (fidelity>0)
    {
        sites = float4(TreeSite(cell),TreeSite(cell+int2(side.x,0)),
                       TreeSite(cell+int2(0,side.y)),TreeSite(cell+side));
        // A rejected root must not cut a straight edge off its neighbour.
        d += (1-step(.5,abs(sites-1)))*fidelity;
    }
    int a = d.x<d.y ? 0 : 1, b = d.z<d.w ? 2 : 3;
    int i = d[a]<d[b] ? a : b;
    float4 threshold = CanopyDraw(h);
    float4 scale = CanopyDraw(h);
    float4 variant = CanopyDraw(h);
    values = float3(threshold[i],scale[i],variant[i]);
    record = sites[i];
    return float2(dx[i],dz[i])/_CanopyPatch.z;
}

float3 Canopy(float3 rock, float3 p, float3 q, float h, float2 xz, float slope, float distanceToEye)
{
    float fade = smoothstep(.75*_CanopyPatch.w,_CanopyPatch.w,distanceToEye);
    fade *= (1-smoothstep(1640,3040,distanceToEye))*smoothstep(.84,.90,slope);
    fade *= smoothstep(.32,.65,h-RegionalDatum(p));
    if (fade<=0 || _CanopyPatch.z<=0) return rock;

    float2 local = xz+_CanopyPatch.xy;
    float2 delta = 0;
    float3 site = 0;
    float detail = 1-smoothstep(580,1180,distanceToEye);
    float fidelity = _CanopySpan>0 ? 1-smoothstep(_CanopyPatch.w,_CanopyPatch.w+62,distanceToEye) : 0;
    float record = 0;
    if (detail>0) delta = CanopyRoot(local,fidelity,site,record);
    float2 centre = (floor((local+delta)/64)+.5)*64-local;
    float3 mid = p+PlanetVector(float3(centre.x,0,centre.y*_TerrainFocus.w))*detail;
    float3 domain = _WorldVariant>.5 ? _TerrainDomainB.xyz : _TerrainDomainA.xyz;
    float3 m = RotateBand(mid*.00054+domain*.013);
    float moisture = saturate(.45*WeatherDomain(_WorldVariant).w+.31*Field(m)+.24*Field(m*5.73)
        -.28*abs(mid.x)/1700000);
    float3 r = RotateBand(q);
    float3 district = abs(District(q,r,RotateBand(r)));
    float soil = district.z>=.125 && district.z>max(district.x,district.y) ? .62 : 1;
    float coverage = soil*lerp(.13,.85,moisture);
    float3 root = p+PlanetVector(float3(delta.x,0,delta.y*_TerrainFocus.w));
    float3 g = root*.047+domain*.00091;
    float clump = .63*Field(g)+.37*Field(g*.95);
    float density = coverage*lerp(.12,1.47,smoothstep(.28,.68,clump))*.55;
    float3 stand = lerp(float3(.053,.122,.084),float3(.43,.094,.032),_WorldVariant);
    float3 undergrowth = lerp(rock,stand,.55*density);
    float3 color = lerp(undergrowth,stand,.66*density);
    if (detail>0)
    {
        // Filter the edge of each spreading crown before the footprint
        // outgrows it. A common understorey holds the colour at distance.
        float radius = (1.67+1.93*site.y)*(.83+.35*clump);
        float2 uv = delta/radius;
        float mip = clamp(log2(max(1,distanceToEye*6/_ScreenParams.y)),0,2);
        float4 lobes = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
            float3(uv*.34+site.xy,site.z),mip);
        float radial = length(uv)+.87*(.52-lobes.g)+.55*(.47-lobes.r);
        // Match FloraField.Variant beyond the streamed sites. Through the
        // mesh handover use the actual occupancy and phenotype, even on rock.
        float water = Field(root*.019+domain*.00091)+.34*(moisture-.57)+.23*(soil-1)+.18*(site.z-.5);
        float variant = water<.42 ? 1 : water>.60 ? 2 : 0;
        float resolved = step(.5,record)*fidelity;
        float standing = lerp(step(site.x,density),step(2,record),resolved);
        float crown = (1-smoothstep(.59,1.05,radial))*standing;
        float3 weights = lerp(1-saturate(abs(variant-float3(0,1,2))),
                              1-saturate(abs(record-float3(2,3,4))),resolved);
        float3 green = weights.x*float3(.081,.22,.112)+weights.y*float3(.14,.21,.064)
            +weights.z*float3(.079,.17,.196);
        float3 amber = weights.x*float3(.72,.117,.031)+weights.y*float3(.53,.061,.088)
            +weights.z*float3(.83,.303,.051);
        float3 leaves = lerp(green,amber,_WorldVariant);
        float shade = saturate(.72-.42*radial+1.75*(lobes.a-.5)+.86*(lobes.b-.16)+.21*uv.x);
        float3 tree = lerp(undergrowth,leaves*(.13+1.45*shade),crown);
        color = lerp(color,tree,detail);
    }
    return lerp(rock,color,fade);
}

float3 RegionalRock(float3 p, float h, float footprint, float2 xz, float slope)
{
    float3 q = Domain(p,_WorldVariant);
    float mass = Continent(q);
    float detail = Field(RotateBand(q)*.00027);
    float3 rock = RegionalPalette(q,TerrainPalette(mass,h,detail,_WorldVariant),h);
    rock = ShelfTint(p,_WorldVariant)*Bedrock(q,rock,h,footprint)*(.52+.35*detail+.29*abs(Field(q*.0151)-.5));
    return Canopy(rock,p,q,h,xz,slope,footprint*max(1,_ScreenParams.y));
}

float3 RegionalLighting(float3 rock, float facing)
{
    float3 bounce = GroundLight()*(.59-.12*saturate(-facing));
    return rock*(bounce+.47*_MainLightColor.rgb*saturate(facing));
}

half4 RegionalColor(float3 pos, float h, float2 xz)
{
    float range = length(xz-_GroundObserver.xz);
    float distanceToEye = distance(_WorldSpaceCameraPos,pos);
    float coverage = RegionalBlend(distanceToEye)*(1-smoothstep(4450,5950,range))
        *(1-smoothstep(2050,4180,_TerrainFocus.z));
    // Let the sky's volumetric layer occlude distant terrain during entry.
    float overhead = smoothstep(_CloudLayer.x-100,_CloudLayer.y,_TerrainFocus.z);
    coverage *= 1-overhead*saturate(.24+_CloudLayer.z);
    float3 p = RegionalPoint(xz);
    clip(min(coverage-.002,h-RegionalDatum(p)));
    float footprint = distanceToEye/max(1,_ScreenParams.y);
    float3 normal = SafeNormalize(cross(ddy(pos),ddx(pos)));
    float3 rock = RegionalRock(p,h,footprint,xz,abs(TransformWorldToObjectDir(normal).y));
    float facing = dot(normal,_MainLightPosition.xyz);
    rock = RegionalLighting(rock,facing);
    float extinction = distanceToEye*_MarineFog.w;
    float fog = 1-exp(-min(36,extinction*extinction));
    return half4(ExteriorAir(lerp(rock,_MarineFog.rgb,fog),pos,distanceToEye,fog),coverage);
}
#endif
