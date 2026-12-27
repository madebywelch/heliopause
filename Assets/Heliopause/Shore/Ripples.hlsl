#ifndef HELIOPAUSE_RIPPLES
#define HELIOPAUSE_RIPPLES

// The window of surface that Waters.cs keeps around the observer, in the
// tangent frame of the ship. The sea and the ground that shows its last
// centimetres both read it, so a ring runs on over the waterline.
float4 _WadeFrame; // centre, inverse span, texel. Zero while nobody wades.
TEXTURE2D(_WadeMap); // height, vertical speed, entrained air, water thrown on dry ground

struct Stir
{
    float2 slope;
    float height, foam, wet;
};

Stir FindStir(float2 p)
{
    Stir o = (Stir)0;
    float2 uv = (p-_WadeFrame.xy)*_WadeFrame.z+.5;
    float2 rim = abs(uv-.5);
    float edge = max(rim.x,rim.y);
    [branch] if (_WadeFrame.z <= 0 || edge >= .49) return o;
    float2 e = float2(_WadeFrame.w,0);
    float fade = 1-smoothstep(.36,.49,edge);
    o.slope = float2(
        SAMPLE_TEXTURE2D_LOD(_WadeMap,sampler_LinearClamp,uv+e,0).x-SAMPLE_TEXTURE2D_LOD(_WadeMap,sampler_LinearClamp,uv-e,0).x,
        SAMPLE_TEXTURE2D_LOD(_WadeMap,sampler_LinearClamp,uv+e.yx,0).x-SAMPLE_TEXTURE2D_LOD(_WadeMap,sampler_LinearClamp,uv-e.yx,0).x)
        *(.5*fade*_WadeFrame.z/_WadeFrame.w);
    float4 here = SAMPLE_TEXTURE2D_LOD(_WadeMap,sampler_LinearClamp,uv,0)*fade;
    o.height = here.x;
    o.foam = here.z;
    o.wet = here.w;
    return o;
}
#endif
