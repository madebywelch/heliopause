#ifndef HELIOPAUSE_DOME_SKY
#define HELIOPAUSE_DOME_SKY
// Needs Lighting, MarineSky and AerialPerspective before it.
// Beyond the reach of the camera, the game's own sky over a plain
// band of land in the colour of its soil.
half3 Distance(float3 ray,float roughness)
{
    float3 r=AirTangent(ray);
    half3 sky=MarineSky(float3(r.x,max(r.y,.002),r.z),roughness);
    float3 sunlight=_MainLightColor.rgb*saturate(AirTangent(_MainLightPosition.xyz).y);
    half3 land=lerp(half3(.115,.125,.062),half3(.33,.20,.115),Aerosol(_WorldVariant))*
        (GroundLight()*.45+.5*sunlight);
    half3 haze=_MarineFog.w>0?_MarineFog.rgb:sky;
    land=lerp(haze,land,smoothstep(0,-.22,r.y));
    return lerp(land,sky,smoothstep(-.012,.012+roughness*.05,r.y));
}
#endif
