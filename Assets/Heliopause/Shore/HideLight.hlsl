#ifndef HELIOPAUSE_HIDE_LIGHT
#define HELIOPAUSE_HIDE_LIGHT
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/BSDF.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

TEXTURE2D_ARRAY(_HideRelief); SAMPLER(sampler_HideRelief);

struct HideSample
{
    float3 slope; // Rest-space height gradient, metres per metre
    float height, id;
};

// One projection. along and across are the rest-space directions of the
// texture axes, so the slope returns to rest space without a tangent frame.
void ProjectHide(float3 p, float3 dx, float3 dy, float3 along, float3 across, float layer, float weight, inout HideSample o)
{
    if (weight<.02) return;
    float3x2 plane = transpose(float2x3(along,across))/.36;
    float4 s = SAMPLE_TEXTURE2D_ARRAY_GRAD(_HideRelief,sampler_HideRelief,mul(p,plane),layer,mul(dx,plane),mul(dy,plane));
    float2 slope = (s.xy-.5)*4;
    o.slope += weight*(slope.x*along+slope.y*across);
    o.height += weight*s.z;
    o.id += weight*s.w;
}

// The coat runs back and down the flank, straight down the legs and chest.
HideSample SampleHide(float3 p, float3 dx, float3 dy, float3 n, float layer, float limb)
{
    HideSample o = (HideSample)0;
    float3 w = abs(n);
    w *= w*w;
    w = max(0,w/dot(w,1)-.04);
    w /= dot(w,1);
    ProjectHide(p,dx,dy,float3(0,-.36,-.933),float3(0,.933,-.36),layer,w.x*(1-limb),o);
    ProjectHide(p,dx,dy,float3(0,-1,0),float3(0,0,1),layer,w.x*limb,o);
    ProjectHide(p,dx,dy,float3(0,0,-1),float3(1,0,0),layer,w.y,o);
    ProjectHide(p,dx,dy,float3(0,-1,0),float3(1,0,0),layer,w.z,o);
    return o;
}

struct HideSurface
{
    float3 albedo, wrap;
    float roughness, f0, nv, lambdaV, coat;
};

HideSurface PrepareHide(float3 albedo, float3 n, float3 v, float smoothness, float f0, float3 wrap, float coat)
{
    HideSurface s;
    s.albedo = albedo;
    s.wrap = wrap;
    s.nv = max(.06,saturate(dot(n,v)));
    s.roughness = max(.03,PerceptualSmoothnessToRoughness(GeometricNormalFiltering(smoothness,n,.16,.30)));
    s.f0 = f0;
    s.lambdaV = GetSmithJointGGXPartLambdaV(s.nv,s.roughness);
    s.coat = coat;
    return s;
}

// Light enters living tissue and leaves it further round the form, red the
// furthest. Hair adds a halo where the light grazes or comes from behind.
float3 HideLight(Light lamp, HideSurface s, float3 n, float3 v)
{
    float cosine = dot(n,lamp.direction), nl = saturate(cosine);
    float3 h = SafeNormalize(v+lamp.direction);
    float fresnel = F_Schlick(s.f0,saturate(dot(v,h)));
    float specular = PI*fresnel*DV_SmithJointGGX(saturate(dot(n,h)),nl,s.nv,s.roughness,s.lambdaV);
    float3 diffuse = saturate((cosine+s.wrap)/((1+s.wrap)*(1+s.wrap)))*(1-fresnel);
    float graze = Pow4(1-s.nv);
    diffuse += s.coat*graze*(.30*saturate(.4+.6*cosine)+.85*Pow4(saturate(-dot(v,lamp.direction))));
    return lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation)*(s.albedo*diffuse+specular*nl*(1-.5*s.coat));
}

// The regional ground pigments that Flora.shader blends distant turf into.
float3 TurfPigment()
{
    if (_WorldVariant>2.5) return float3(.27,.33,.36);
    return lerp(float3(.105,.157,.122),float3(.44,.254,.126),Biome(_WorldVariant));
}

float3 GroundBounce(float3 up)
{
    return TurfPigment()*(.34*GroundLight()+.42*_MainLightColor.rgb*saturate(dot(up,_MainLightPosition.xyz)));
}

float3 HideAmbient(float3 n, float3 up, float3 bounce)
{
    return lerp(bounce,GroundLight()*float3(.47,.55,.62),.5+.5*dot(n,up));
}

// What a wet surface sees: sky above a dim line of vegetation, then ground.
float3 HideMirror(float3 ray, float roughness, float3 bounce)
{
    ray = AirTangent(ray);
    float3 sky = MarineSky(float3(ray.x,max(ray.y,.02),ray.z),roughness)*lerp(.4,1,smoothstep(.02,.24,ray.y));
    return lerp(bounce*.7,sky,smoothstep(-.05-.4*roughness,.03+.4*roughness,ray.y));
}
#endif
