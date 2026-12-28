#ifndef HELIOPAUSE_PACK_ICE
#define HELIOPAUSE_PACK_ICE
// The same chart carries a pilot's boots, the open water a hull left
// behind and the ceiling a swimmer sees. The last component is thickness.
TEXTURE2D(_PackIce);
float4 _PackFrame;
float PackOpening(float2 at)
{
    float2 uv=(at+_PackFrame.xy)*_PackFrame.z;
    float rim=max(abs(uv.x-.5),abs(uv.y-.5));
    return SAMPLE_TEXTURE2D_LOD(_PackIce,sampler_LinearClamp,uv,0).r*(1-smoothstep(.41,.5,rim));
}
#endif
