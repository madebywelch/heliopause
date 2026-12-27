#ifndef HELIOPAUSE_SURFACE_BRDF
#define HELIOPAUSE_SURFACE_BRDF
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/BSDF.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

struct DielectricSurface
{
    float roughness, f0, nv, lambdaV;
};

// Evaluate derivatives once, before the divergent per-pixel light loop.
// Unresolved surface slopes broaden the reflection instead of sparkling.
DielectricSurface Dielectric(float3 n, float3 view, float smoothness, float f0)
{
    DielectricSurface s;
    float filtered = GeometricNormalFiltering(smoothness,n,.19,.43);
    s.nv = max(.06,saturate(dot(n,view)));
    // The footprint stretches along the view ray at grazing angles.
    // Widen the lobe instead of clipping the light's HDR radiance.
    float roughness = PerceptualSmoothnessToRoughness(filtered);
    s.roughness = sqrt(roughness*roughness+.15*Pow4(1-s.nv));
    s.f0 = f0;
    s.lambdaV = GetSmithJointGGXPartLambdaV(s.nv,s.roughness);
    return s;
}

float3 SurfaceLight(Light lamp, DielectricSurface s, float3 n, float3 view, float3 albedo, float leaf)
{
    float cosine = dot(n,lamp.direction);
    float nl = saturate(cosine);
    float3 h = SafeNormalize(view+lamp.direction);
    float fresnel = F_Schlick(s.f0,saturate(dot(view,h)));
    // URP's Lambert term absorbs 1/pi into light intensity. Convert Unity's
    // normalized GGX distribution to the same irradiance convention.
    float specular = PI*fresnel*DV_SmithJointGGX(saturate(dot(n,h)),nl,s.nv,s.roughness,s.lambdaV);
    float3 reflected = (albedo*(1-fresnel)+specular)*nl;
    float forward = saturate(dot(-view,lamp.direction));
    float3 transmitted = albedo*float3(1,.91,.65)*(.52+.40*Pow4(forward))
                       * (leaf*saturate(-cosine)*(1-s.f0));
    return lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation)*(reflected+transmitted);
}

// Light crossing a leaf loses red and blue twice, so one between the eye and the
// lamp glows a purer yellow green than one lit from the front.
float3 LeafGlow(float3 albedo) { return .45*sqrt(albedo)*float3(.75,1,.35); }

// A thin blade reflects from its own cuticle but scatters with the crown around it.
float3 LeafLight(Light lamp, DielectricSurface s, float3 n, float3 body, float3 view, float3 albedo, float gloss)
{
    float cosine = dot(n,lamp.direction), nl = saturate(cosine);
    float3 h = SafeNormalize(view+lamp.direction);
    float fresnel = F_Schlick(s.f0,saturate(dot(view,h)));
    float specular = PI*fresnel*DV_SmithJointGGX(saturate(dot(n,h)),nl,s.nv,s.roughness,s.lambdaV);
    float3 reflected = albedo*((1-fresnel)*saturate(dot(body,lamp.direction)))+specular*nl*gloss;
    float forward = saturate(dot(-view,lamp.direction));
    float through = saturate((.25-cosine)*.8)*(.50+1.4*Pow4(forward)*forward*forward);
    return lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation)*(reflected+LeafGlow(albedo)*through);
}

#endif
