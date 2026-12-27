#ifndef HELIOPAUSE_TERRAIN_NOISE
#define HELIOPAUSE_TERRAIN_NOISE
// This integer hash and voxel interpolation match OceanWorld.Noise.
float4 HashCell(uint4 h)
{
    h = (h ^ (h >> 16)) * 0x7feb352du;
    h = (h ^ (h >> 15)) * 0x846ca68bu;
    return (h ^ (h >> 16)) * (1.0/4294967296.0);
}

float Field(float3 p)
{
    // Take the fraction from the same floor. The two can round apart on a GPU
    // and lift a hairline of ground by a whole lattice step.
    float3 low = floor(p);
    int3 cell = (int3)low;
    uint3 index = (uint3)cell * uint3(1597334677u,3812015801u,2798796415u);
    uint4 h = index.x+index.y+index.z + uint4(0u,3812015801u,2798796415u,2315844920u);
    float3 w = p-low;
    w = w*w*(3-2*w);
    float4 a = lerp(HashCell(h),HashCell(h+1597334677u),w.x);
    float2 b = lerp(a.xz,a.yw,w.y);
    return lerp(b.x,b.y,w.z);
}

// Rotate adjacent noise bands off each other's axes. Projecting
// directly along the lattice reveals square cells in the cloud tops.
float3 RotateBand(float3 p)
{
    return mul(float3x3(.36,.48,-.80, -.80,.60,0, .48,.64,.60),p);
}

#endif
