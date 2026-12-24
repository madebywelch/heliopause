#ifndef HELIOPAUSE_MARINE_SKY
#define HELIOPAUSE_MARINE_SKY
float _WorldVariant, _SheetFlash;
float4 _WeatherA, _WeatherB; // advected coordinates in metres, column humidity
float4 _MarineFog;           // matching streamed terrain extinction and color
float4 _AirMass;             // aerosol fractions, simulation seconds, local air density
float4 _SphereOrigin, _SphereEast, _SphereNorth, _CloudLayer, _WindDrift;
TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
static const float3 Sun = float3(.774,.53,.346);

float4 WeatherDomain(float world) { return lerp(_WeatherA,_WeatherB,world); }
float Aerosol(float world) { return lerp(_AirMass.x,_AirMass.y,world); }

float3 PlanetVector(float3 v)
{
    if (_SphereOrigin.w == 0) return v;
    float3 up = cross(_SphereNorth.xyz,_SphereEast.xyz);
    return v.x * _SphereEast.xyz + v.y * up + v.z * _SphereNorth.xyz;
}

// Shared background radiance for the sky, exposed water and wet rock. At low
// elevation, long slant paths through precipitation soften the advancing fronts.
float3 MarineSky(float3 ray, float roughness)
{
    float storm = _CloudLayer.z;
    float dust = Aerosol(_WorldVariant);
    float elevation = max(0,ray.y);
    float3 direction = PlanetVector(ray);
    float3 front = _SphereOrigin.xyz + WeatherDomain(_WorldVariant).xyz;
    float3 p = front + direction * (max(300,_CloudLayer.x)/(.13+elevation));
    float4 bank = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/28800,roughness*2.3);
    float4 detail = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p/5130 + .071*bank.bga,roughness*2.7+.31);
    float veil = saturate(.39*bank.g + .21*bank.r + .24*detail.g + .16*detail.a);
    float horizon = exp2(-elevation*lerp(6,12,storm)/max(.48,_AirMass.w));
    float3 horizonLight = lerp(float3(.248,.367,.53),float3(.56,.369,.217),dust);
    float3 upper = lerp(float3(.059,.154,.33),float3(.25,.192,.137),dust);
    float3 sky = lerp(upper,horizonLight,horizon);
    float3 rain = lerp(float3(.015,.029,.056),float3(.076,.045,.027),dust);
    float cover = smoothstep(.26,.94,.64*storm+.56*veil);
    float3 overcast = rain*(.55+veil) + horizonLight*(.13+.31*horizon)*(1.21-veil);
    sky = lerp(sky,overcast,cover);
    float cosine = saturate(dot(direction,Sun));
    float light = pow(cosine,10) * .31 + pow(cosine,lerp(380,24,roughness)) * .69;
    sky += float3(1,.76,.47) * light * (1-.93*cover) * (.58+.42*veil);
    return sky + _SheetFlash*float3(.24,.33,.51)*(.49+veil);
}
#endif
