#ifndef HELIOPAUSE_SHORE_REFLECTION
#define HELIOPAUSE_SHORE_REFLECTION

TEXTURE2D(_Squall);
SAMPLER(sampler_Squall);
float _SheetFlash;
// The weather system integrates the wind once per frame. Using displacement
// instead of speed * time prevents the water jumping when a gust changes.
float4 _Gust;
float4 _WindDrift;
float WindStrength()
{
    return saturate(_Gust.w / 15);
}

// Match the surface panorama's horizon and bearing in Horizon.shader.
// Explicit mip selection keeps the reflected horizon stable as rain distorts it.
float3 StormReflection(float3 ray, float roughness)
{
    float azimuth = atan2(-ray.z, ray.x) / TWO_PI;
    float elevation = asin(clamp(ray.y,-1,1)) / PI;
    float2 uv = float2(frac(azimuth+.556), clamp(.397 + elevation*1.32,.34,.98));
    float3 sky = SAMPLE_TEXTURE2D_LOD(_Squall,sampler_Squall,uv,1.6+roughness*4).rgb;
    return sky*(1.42 + _SheetFlash * 3) + _SheetFlash * float3(.11,.16,.23);
}
#endif
