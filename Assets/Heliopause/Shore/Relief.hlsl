#ifndef HELIOPAUSE_RELIEF
#define HELIOPAUSE_RELIEF
// Height and slope of the open country, surveyed by GroundRelief.cs. A texel
// belongs to one spot of the planet and keeps its value while that spot is in
// reach, whatever grid of triangles is laid over it.
TEXTURE2D_ARRAY(_ReliefHeights); SAMPLER(sampler_ReliefHeights);
TEXTURE2D_ARRAY(_ReliefSlopes); SAMPLER(sampler_ReliefSlopes);
#define RELIEFS 3
float4 _Relief[RELIEFS]; // Texture coordinates of the ship, one over the span, metres per texel

// Share of map k at so many metres from the observer, out of what is left.
float ReliefShare(float2 offset, int k)
{
    return 1-smoothstep(.34,.44,max(abs(offset.x),abs(offset.y))*_Relief[k].z);
}

float ReliefHeight(float2 xz, float2 offset, float width)
{
    float left = 1, h = 0;
    [loop] for (int k=0; k<RELIEFS && left>0; ++k)
    {
        float weight = left*ReliefShare(offset,k);
        if (weight<=0) continue;
        h += weight*SAMPLE_TEXTURE2D_ARRAY_LOD(_ReliefHeights,sampler_ReliefHeights,
            _Relief[k].xy+xz*_Relief[k].z,k,log2(max(1,width/_Relief[k].w))).r;
        left -= weight;
    }
    return h;
}

// Up in the tangent frame, and how much of it the maps know. The hardware
// filters them along a grazing view when it is given the derivatives of xz.
float4 ReliefNormal(float2 xz, float2 offset, float2 dx, float2 dy)
{
    float left = 1;
    float2 slope = 0;
    [loop] for (int k=0; k<RELIEFS && left>0; ++k)
    {
        float weight = left*ReliefShare(offset,k);
        if (weight<=0) continue;
        slope += weight*SAMPLE_TEXTURE2D_ARRAY_GRAD(_ReliefSlopes,sampler_ReliefSlopes,
            _Relief[k].xy+xz*_Relief[k].z,k,dx*_Relief[k].z,dy*_Relief[k].z).rg;
        left -= weight;
    }
    return float4(normalize(float3(-slope.x,1,-slope.y)),1-left);
}
#endif
