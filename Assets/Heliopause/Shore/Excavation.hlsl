#ifndef HELIOPAUSE_EXCAVATION
#define HELIOPAUSE_EXCAVATION

// These metres are relative to the ship's tangent origin, not the tile.
// A mark can cross a streaming seam and the ship can turn over it.
int _ImpactCount;
float4 _Impact[16], _Furrow[16];

struct Excavation
{
    float delta;
    float exposure;
    float rim;
    float2 track;
    float seed;
};

// Mirror ImpactField. The physical grid and its height atlas have already
// been displaced. Only the independent approach mesh needs delta again.
Excavation FindExcavation(float2 xz)
{
    Excavation hit = (Excavation)0;
    [loop] for (int i=0; i<min(_ImpactCount,16); ++i)
    {
        float4 mark = _Impact[i], furrow = _Furrow[i];
        float2 axis = furrow.xy, p = xz-mark.xy;
        float along = dot(p,axis);
        float back = clamp(-along,0,furrow.z);
        float t = back/max(.001,furrow.z);
        float cut = smoothstep(0,.62,t);
        float2 q = (p+axis*back)/(mark.w*(1-.56*cut));
        if (dot(q,q)>2.56) continue;
        float r = length(q)*(1+.085*sin(q.x*4+furrow.w*6)*sin(q.y*5-furrow.w*4));
        if (r>=1.46) continue;
        float bowl = saturate(1-r*r);
        float ridge = 1-smoothstep(0,.42,abs(r-1.04));
        float fade = 1-.54*cut-.23*t;
        hit.delta += mark.z*fade*(.28*ridge*(1+.30*clamp(dot(q,axis),-1,1))-bowl*bowl);
        float intensity = saturate((bowl+.70*ridge)*sqrt(fade));
        if (intensity<=hit.exposure) continue;
        hit.exposure = intensity;
        hit.rim = ridge;
        hit.track = float2(along,dot(p,float2(-axis.y,axis.x)));
        hit.seed = furrow.w;
    }
    return hit;
}

// Cut faces expose successive mineral beds. Scoring follows the incoming
// hull and gives way to pale fines and fractured clasts on the raised lip.
float4 ExcavatedStone(float2 xz, float footprint)
{
    Excavation hit = FindExcavation(xz);
    if (hit.exposure<=0) return 0;
    float2 uv = hit.track;
    float3 p = float3(uv,hit.delta);
    float lod = log2(max(1,footprint*3));
    float4 split = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p/float3(37,29,17)+hit.seed,lod);
    float4 dust = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p.zxy/float3(9,16,7)+.18*split.arg+hit.seed,lod+1);
    float4 streak = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p*float3(.024,.45,.12)+.048*dust.bgr+hit.seed,lod);
    float grain = .41*split.r+.30*dust.a+.29*dust.g;
    float cover = smoothstep(.038,.81,hit.exposure*(.29+1.37*grain));
    float crack = 1-smoothstep(.025,.125,split.b);
    float chips = 1-smoothstep(.028,.134,dust.b);
    float fracture = (.55*crack+.45*chips)*(1-smoothstep(.05,.5,footprint));
    float gouge = (1-smoothstep(.038,.145,streak.b))*smoothstep(.21,.63,streak.r)
                * (1-smoothstep(.034,.14,footprint));
    float face = saturate(-hit.delta*.54);
    float3 fresh = lerp(float3(.145,.174,.181),float3(.373,.166,.066),Biome(_WorldVariant));
    float3 powder = lerp(float3(.26,.29,.27),float3(.445,.275,.141),Biome(_WorldVariant));
    float beds = .47+.59*split.g+.39*dust.r;
    float3 rock = fresh*beds*(1-.43*face);
    float fines = saturate(hit.rim*(.26+.47*split.a)+.33*dust.g*(1-face));
    float3 stone = lerp(rock,powder,fines)*_RockMinerals.rgb*(.20+1.5*grain);
    if (_WorldVariant>2.5) stone = FrostedStone(stone,.18+.75*fines);
    stone *= (1-.63*fracture)*(1-.47*gouge*(1-hit.rim));
    return float4(stone,cover);
}
#endif
