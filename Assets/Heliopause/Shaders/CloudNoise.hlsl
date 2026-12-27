// Adapted from OpenCitizen (Source/PlanetCore/Private/Core/PlanetCloudNoise.cpp,
// https://github.com/adamkutak/openCitizen).
// Copyright (c) 2026 OpenCitizen Contributors. MIT License, full text in NOTICE.md.
#ifndef HELIOPAUSE_CLOUD_NOISE
#define HELIOPAUSE_CLOUD_NOISE
// Tileable volumes. Positions run from nought to one across the tile and
// every lattice divides it.
uint StirBits(uint v)
{
    v = (v^(v>>16))*0x7feb352du;
    v = (v^(v>>15))*0x846ca68bu;
    return v^(v>>16);
}

uint NoiseKey(int3 cell, int n, uint seed)
{
    uint3 c = uint3((cell%n+n)%n);
    return StirBits(c.x+StirBits(c.y+StirBits(c.z+seed*0x9e3779b1u)));
}

float KeyPart(uint bits) { return float(bits>>8)*(1.0/16777216.0); }
float Stretch(float v, float a, float b) { return saturate((v-a)/(b-a)); }

float TiledGradient(float3 p, int n, uint seed)
{
    p *= n;
    int3 cell = int3(floor(p));
    p = frac(p);
    float3 w = p*p*p*(p*(p*6-15)+10);
    float corner[8];
    for (int c=0;c<8;c++)
    {
        int3 o = int3(c&1,(c>>1)&1,c>>2);
        uint h = NoiseKey(cell+o,n,seed);
        float3 d = p-float3(o);
        float u = (h&8u)!=0 ? d.y : d.x, v = (h&4u)!=0 ? d.z : (h&8u)!=0 ? d.x : d.y;
        corner[c] = ((h&1u)!=0 ? -u : u)+((h&2u)!=0 ? -v : v);
    }
    float low = lerp(lerp(corner[0],corner[1],w.x),lerp(corner[2],corner[3],w.x),w.y);
    float high = lerp(lerp(corner[4],corner[5],w.x),lerp(corner[6],corner[7],w.x),w.y);
    return lerp(low,high,w.z);
}

float3 CellPoint(uint h) { return float3(KeyPart(h),KeyPart(StirBits(h^0x9e1u)),KeyPart(StirBits(h^0x3c5u))); }

// Round lobes: one in each cell, falling to nought where cells meet. The
// second result is alligator noise, the largest bump less the second largest:
// round heads that meet in sharp creases.
float2 TiledHeads(float3 p, int n, uint seed)
{
    p *= n;
    int3 cell = int3(floor(p));
    p = frac(p);
    float best = 9, first = 0, second = 0;
    for (int k=-1;k<=1;k++)
    for (int j=-1;j<=1;j++)
    for (int i=-1;i<=1;i++)
    {
        uint h = NoiseKey(cell+int3(i,j,k),n,seed);
        float d = length(float3(i,j,k)+CellPoint(h)-p);
        best = min(best,d);
        if (d>=1) continue;
        float t = 1-d, v = (.35+.65*KeyPart(StirBits(h^0x77bu)))*t*t*(3-2*t);
        if (v>first) { second = first; first = v; } else if (v>second) second = v;
    }
    return float2(saturate(1-best),first-second);
}

float Lobes(float3 p, int n, uint seed)
{
    return .625*TiledHeads(p,n,seed).x+.25*TiledHeads(p,n*2,seed+1u).x+.125*TiledHeads(p,n*4,seed+2u).x;
}

float SoftNoise(float3 p, int n, int octaves, uint seed)
{
    float sum = 0, amp = 1, total = 0;
    for (int i=0;i<octaves;i++)
    {
        sum += amp*TiledGradient(p,n<<i,seed+uint(i));
        total += amp;
        amp *= .5;
    }
    return saturate(.5+.62*sum/total);
}

float Alligator(float3 p, int n, uint seed)
{
    return saturate((TiledHeads(p,n,seed).y+.5*TiledHeads(p,n*2,seed+1u).y+.25*TiledHeads(p,n*4,seed+2u).y)/1.75*1.9);
}

// The same, inverted and drawn out along a curl field: threads and hooks.
float Curly(float3 p, int n, uint seed)
{
    const float e = 1.0/64.0;
    int c = max(n/2,2);
    float3 x = float3(e,0,0), y = float3(0,e,0), z = float3(0,0,e);
    uint a = seed+40u, b = seed+41u, d = seed+42u;
    float3 curl = float3(
        TiledGradient(p+y,c,d)-TiledGradient(p-y,c,d)-TiledGradient(p+z,c,b)+TiledGradient(p-z,c,b),
        TiledGradient(p+z,c,a)-TiledGradient(p-z,c,a)-TiledGradient(p+x,c,d)+TiledGradient(p-x,c,d),
        TiledGradient(p+x,c,b)-TiledGradient(p-x,c,b)-TiledGradient(p+y,c,a)+TiledGradient(p-y,c,a));
    return 1-Alligator(p+curl*(.10/(2*e*float(c*c))),n,seed);
}

// Soft noise heaped up into lobes: connected masses with round tops.
float4 ShapeNoise(float3 p)
{
    float heap = SoftNoise(p,4,4,21u)+.736*(Lobes(p,4,11u)-.5);
    return float4(Stretch(heap,.10,.92),Stretch(Lobes(p,8,31u),.10,.82),SoftNoise(p,3,3,41u),Stretch(Lobes(p,16,51u),.10,.82));
}

float4 DetailNoise(float3 p)
{
    return float4(Curly(p,4,61u),Curly(p,8,71u),Alligator(p,4,81u),Alligator(p,8,91u));
}
#endif
