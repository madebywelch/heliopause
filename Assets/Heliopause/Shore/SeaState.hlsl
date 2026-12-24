#ifndef HELIOPAUSE_SEA_STATE_INCLUDED
#define HELIOPAUSE_SEA_STATE_INCLUDED
// Packed locally by SeaState.Sample so the phase stays precise across a planet.
float4 _Swell[10], _Shoal, _WaveScale, _WaveOffset;

// Returns height relative to sea datum, dHeight/dX and dHeight/dZ.
float3 SeaSurface(float2 p)
{
    float3 wave = 0;
    [unroll] for (int i = 0; i < 10; ++i)
    {
        float4 w = _Swell[i];
        float s, c;
        sincos(dot(w.xy, p) + w.z, s, c);
        wave += w.w * float3(s + .24*(s*s-.5), w.xy*c*(1+.48*s));
    }
    if (_Shoal.w > 0)
    {
        float2 radial = p + _Shoal.xy;
        float r = length(radial);
        float2 span = float2(_WaveScale.y - _WaveScale.x, _Shoal.w - _Shoal.z);
        float2 t = saturate((r - float2(_WaveScale.x, _Shoal.z))/span);
        float2 weight = t*t*(3-2*t), slope = 6*t*(1-t)/span;
        float exposure = .13 + .87*weight.x;
        wave.yz = wave.yz*exposure + radial/max(.001,r) *
            (wave.x*.87*slope.x + _WaveScale.z*slope.y);
        wave.x = wave.x*exposure - _WaveScale.z*(1-weight.y);
    }
    return wave;
}
#endif
