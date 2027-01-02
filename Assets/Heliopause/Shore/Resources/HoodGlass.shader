// The window in the hood of the cabin suit. Smoked blue from outside, with the face
// in shadow behind it. Only the outside is drawn, so the wearer looks out through clear glass.
Shader "Heliopause/Hood glass"
{
    Properties
    {
        _BaseColor("Colour",Color)=(.13,.32,.46,1)
        // Read by Throng.cs, for people too far off to see a face.
        _Smoothness("Smoothness",Range(0,1))=.95
        _Metallic("Metallic",Range(0,1))=0
        _Kind("Kind",Float)=2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Cull Back ZWrite Off
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ _CROWD _CROWD_LOOSE
        #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
        #include "../../Shaders/Crowd.hlsl"
        #include "../../Shaders/MarineSky.hlsl"
        #include "../../Shaders/AerialPerspective.hlsl"
        #if CROWD
            TEXTURECUBE(_DomeSky); SAMPLER(sampler_DomeSky);
            #define Distance(ray,roughness) SAMPLE_TEXTURECUBE_LOD(_DomeSky,sampler_DomeSky,ray,2).rgb
        #else
            #include "../../Shaders/DomeSky.hlsl"
        #endif
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Smoothness, _Metallic, _Kind;
        CBUFFER_END
        struct Blown
        {
            float4 p : POSITION;
            float3 n : NORMAL;
            #if CROWD
                float4 tag : TEXCOORD0;
                uint id : SV_InstanceID;
            #endif
        };
        struct Pane
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            nointerpolation half share : TEXCOORD2;
            nointerpolation uint worn : TEXCOORD3; // as SuitSkin packs it
        };
        Pane Look(Blown v)
        {
            Pane o;
            o.share=1;
            #if CROWD
                Stand at=Pose(v.tag,v.id);
                // A hood that is down lies in its collar.
                if(((at.worn>>16)&255)==255) at.size=0;
                o.p=at.shift+Turn(at.turn,v.p.xyz)*at.size;
                o.n=Turn(at.turn,v.n);
                o.share=at.tab.a;
                o.worn=at.worn;
            #else
                o.worn=unity_RendererUserValue;
                o.p=TransformObjectToWorld(v.p.xyz);
                o.n=TransformObjectToWorldNormal(v.n);
            #endif
            o.positionCS=TransformWorldToHClip(o.p);
            return o;
        }
        half Fresnel(float nv) { return .04+.96*pow(1-nv,5); }
        // What the smoke lets through: little, and of red the least. Skin turns cool behind it.
        half3 Through(float nv)
        {
            return pow(half3(.17,.28,.38),1+.4*(1/max(.25,nv)-1))*(1-Fresnel(nv));
        }
        ENDHLSL

        // URP draws this pass first. It filters the face, the next one adds the light on the glass.
        Pass
        {
            Name "Smoke"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend Zero SrcColor
            HLSLPROGRAM
            #pragma vertex Look
            #pragma fragment Filter
            half4 Filter(Pane i) : SV_Target
            {
                #ifdef _CROWD_LOOSE
                    Fray(i.positionCS.xy,i.share);
                #endif
                return half4(Through(saturate(dot(normalize(i.n),GetWorldSpaceNormalizeViewDir(i.p)))),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Hood"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One One, Zero One
            HLSLPROGRAM
            #pragma vertex Look
            #pragma fragment Shade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            half4 Shade(Pane i) : SV_Target
            {
                #ifdef _CROWD_LOOSE
                    Fray(i.positionCS.xy,i.share);
                #endif
                float3 n=normalize(i.n), v=GetWorldSpaceNormalizeViewDir(i.p), L=_MainLightPosition.xyz;
                float nv=saturate(dot(n,v));
                half fresnel=Fresnel(nv);
                half3 sun=_MainLightColor.rgb*MainLightRealtimeShadow(TransformWorldToShadowCoord(i.p+n*.02));
                half3 light=SampleSH(n)+sun*(.25+.35*saturate(dot(n,L)));
                half3 glow=_BaseColor.rgb*light*.33;
                float3 r=reflect(-v,n);
                half3 scene;
                [branch] if((i.worn>>24)&1) scene=Distance(r,.06);
                else scene=GlossyEnvironmentReflection(r,i.p,.06,1,GetNormalizedScreenSpaceUV(i.positionCS),true);
                float3 h=normalize(v+L);
                half3 color=glow+scene*fresnel+sun*(2.5*pow(saturate(dot(n,h)),900)+.05*pow(saturate(dot(n,h)),40));
                // What shows through has its own fog already.
                half cover=1-dot(Through(nv),half3(.3,.6,.1));
                return half4(BlendDistanceFog(color/cover,i.positionCS)*cover,0);
            }
            ENDHLSL
        }
    }
}
