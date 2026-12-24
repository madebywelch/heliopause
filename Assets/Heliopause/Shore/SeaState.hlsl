#ifndef HELIOPAUSE_SEA_STATE_INCLUDED
#define HELIOPAUSE_SEA_STATE_INCLUDED
// Packed locally by SeaState.Sample so the phase stays precise across a planet.
float4 _Swell[10], _Shoal, _WaveScale, _WaveOffset;
float4 _FloorOrigin, _SurfDomain; // draft, shoaling frequency, cell spacing, breaking depth
TEXTURE2D(_FloorAtlas);

// IslandStream stores a 7 x 7 ring of 33 x 33 height samples. Interpolate
// on the same diagonal as the collision mesh. Bilinear filtering rounds off
// the ridges and can move a shoreline several metres across a shallow bank.
float3 SeaBed(float2 p)
{
    if (_FloorOrigin.z < .5) return float3(-100,0,0);
    float2 cell = (_FloorOrigin.xy+p)/(32*_SurfDomain.z);
    if (any(abs(floor(cell)) > 3)) return float3(-100,0,0);
    float2 slot = frac((_FloorOrigin.zw-1+floor(cell))/7)*7;
    float2 grid = frac(cell)*32;
    int2 texel = int2(round(slot))*33+int2(floor(grid));
    float2 t = frac(grid);
    bool upper = t.x+t.y >= 1;
    float apex = LOAD_TEXTURE2D(_FloorAtlas,texel+(upper ? int2(1,1) : int2(0,0))).r;
    float right = LOAD_TEXTURE2D(_FloorAtlas,texel+int2(1,0)).r;
    float top = LOAD_TEXTURE2D(_FloorAtlas,texel+int2(0,1)).r;
    float2 slope = upper ? apex-float2(top,right) : float2(right,top)-apex;
    return float3(apex + dot(slope,upper ? t-1 : t),slope/_SurfDomain.z);
}

// Mean tide, exposure and their derivatives in tangent metres.
float3 Tide(float2 p, out float3 exposure)
{
    exposure = float3(1,0,0);
    if (_Shoal.w <= 0) return 0;
    float2 radial = p+_Shoal.xy;
    float r = length(radial);
    float2 span = float2(_WaveScale.y-_WaveScale.x,_Shoal.w-_Shoal.z);
    float2 t = saturate((r-float2(_WaveScale.x,_Shoal.z))/span);
    float2 weight = t*t*(3-2*t), derivative = 6*t*(1-t)/span;
    float2 direction = radial/max(.001,r);
    exposure = float3(.13+.87*weight.x,direction*(.87*derivative.x));
    return float3(-_WaveScale.z*(1-weight.y),direction*(_WaveScale.z*derivative.y));
}

// Returns height relative to sea datum, dHeight/dX and dHeight/dZ.
float3 SeaSurface(float2 p, out float depth)
{
    float3 exposure;
    float3 tide = Tide(p,exposure);
    float3 floor = SeaBed(p);
    depth = tide.x - _SurfDomain.x - floor.x;
    if (depth <= 0) return tide;
    if (depth < _SurfDomain.w)
    {
        float weight, slope;
        sincos(depth*_SurfDomain.y,weight,slope);
        exposure.yz = exposure.yz*weight + exposure.x*(tide.yz-floor.yz)*(_SurfDomain.y*slope);
        exposure.x *= weight;
    }
    float3 wave = 0;
    [unroll] for (int i = 0; i < 10; ++i)
    {
        float4 w = _Swell[i];
        float s, c;
        sincos(dot(w.xy,p) + w.z,s,c);
        wave += w.w * float3(s+.24*(s*s-.5),w.xy*c*(1+.48*s));
    }
    return tide + float3(wave.x*exposure.x, wave.yz*exposure.x+wave.x*exposure.yz);
}
float3 SeaSurface(float2 p)
{
    float depth;
    return SeaSurface(p,depth);
}
#endif
