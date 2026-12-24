#ifndef HELIOPAUSE_SHORE_REFLECTION
#define HELIOPAUSE_SHORE_REFLECTION

TEXTURE2D(_Squall);
SAMPLER(sampler_Squall);
float _SheetFlash;
// The weather system integrates the wind once per frame. Using displacement
// instead of speed * time prevents the water jumping when a gust changes.
float4 _Gust;
float4 _WindDrift;
float4 _Exhaust;
float4 _LiftWash; // port bow jet, inner and outer spacing, main outlet height
float4 _JetAxis;  // main jet direction, starboard bow jet
float WindStrength()
{
    return saturate(_Gust.w / 15);
}

// Atmospheric entrainment widens the jet downstream. Its centre bends with the
// crosswind, and the pressure reaching a surface drops as clearance increases.
float WakePressure(float3 p, out float across)
{
    across = 0;
    if (_Exhaust.y <= 0 || _Exhaust.x+_LiftWash.x+_JetAxis.w <= 0 || dot(p,p)>900) return 0;
    // All four swivel axes are parallel, so one projection gives downstream
    // travel and perpendicular distance for each of the four nozzle centres.
    float2 offset = p.yz-float2(_LiftWash.w,_Exhaust.w);
    float d = max(0,dot(offset,_JetAxis.yz));
    float width = .42+.23*d;
    float reach = smoothstep(0,.60,d)*(1-smoothstep(5,16,d));
    float x = p.x-_Gust.x*.003*d*d;
    float2 dx = (abs(x)-_LiftWash.yz)/width;
    float dy = dot(offset,float2(-_JetAxis.z,_JetAxis.y))/width;
    float2 lobes = exp2(-1.3*(dx*dx+dy*dy));
    float jet = reach*_Exhaust.x*saturate(lobes.x+lobes.y);
    across = sign(x)*dot(dx,lobes)/max(.0001,lobes.x+lobes.y);
    // A roll pulse may light only one of the two bow thrusters.
    float2 lateral = p.x - float2(-1.151,1.151);
    float dz = p.z - 3.045;
    float2 bow = float2(_LiftWash.x,_JetAxis.w)*exp2(-.90*(lateral*lateral+dz*dz)-.44*abs(p.y+.62));
    float lift = bow.x+bow.y;
    if (lift>jet) across = dot(lateral,bow)/max(.0001,lift);
    return (jet+lift)*_Exhaust.y;
}

#include "../Shaders/MarineSky.hlsl"

// Match the surface panorama's horizon and bearing in Horizon.shader.
// Explicit mip selection keeps the reflected horizon stable as rain distorts it.
float3 StormReflection(float3 ray, float roughness)
{
    float azimuth = atan2(-ray.z, ray.x) / TWO_PI;
    float elevation = asin(clamp(ray.y,-1,1)) / PI;
    float2 uv = float2(frac(azimuth+.551), clamp(.398 + elevation*1.66,.34,.98));
    float3 sky = SAMPLE_TEXTURE2D_LOD(_Squall,sampler_Squall,uv,1.6+roughness*4).rgb;
    float3 bank = SAMPLE_TEXTURE2D_LOD(_Squall,sampler_Squall,float2(uv.x-.354,uv.y),1.6+roughness*4).rgb;
    sky = StormTint(lerp(sky,bank,StormMask(uv)));
    return sky*(1.18 + _SheetFlash * 3) + _SheetFlash * float3(.11,.16,.23);
}
#endif
