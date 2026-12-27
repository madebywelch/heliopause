#ifndef HELIOPAUSE_LAMPS
#define HELIOPAUSE_LAMPS
// Headlamps, work lights and the ship's floods as they fall on water. Needs
// Lighting.hlsl and the keywords for additional lights.
struct Lamplight
{
    float3 matt;  // on foam, on a bed below and on whatever drifts between
    float3 glint; // mirrored by the surface
};

// Screen is the normalized place on the screen, by which lights are binned.
Lamplight FindLamps(float3 position, float2 screen, float3 n, float3 view, float gloss)
{
    Lamplight o = (Lamplight)0;
    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
        InputData inputData = (InputData)0;
        inputData.positionWS = position;
        inputData.normalizedScreenSpaceUV = screen;
        uint lightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(lightCount)
            Light lamp = GetAdditionalLight(lightIndex,position,half4(1,1,1,1),true);
            float3 beam = lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation);
            // Bubbles and silt catch light that only skims the surface.
            o.matt += beam*(.25+.75*saturate(dot(n,lamp.direction)));
            float3 h = normalize(view+lamp.direction);
            o.glint += beam*pow(saturate(dot(n,h)),gloss)*(.02+.98*pow(1-saturate(dot(view,h)),5))*(gloss*.12);
        LIGHT_LOOP_END
    #endif
    return o;
}
#endif
