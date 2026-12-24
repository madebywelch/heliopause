#ifndef HELIOPAUSE_MARINE_SKY
#define HELIOPAUSE_MARINE_SKY
float _WorldVariant;

// Only the uninterrupted storm front is sampled from the reference sky.
// Cover the original painted disc with the adjacent cloud bank, including
// in glossy rock and water reflections.
float StormMask(float2 uv)
{
    float2 delta = (uv - float2(.617,.626))/float2(.094,.091);
    return 1-smoothstep(.86,1.27,length(delta));
}

float3 StormTint(float3 color)
{
    float grey = dot(color,float3(.24,.64,.12));
    return lerp(color,grey*float3(1.44,1.04,.72)+float3(.015,.011,.006),_WorldVariant);
}
#endif
