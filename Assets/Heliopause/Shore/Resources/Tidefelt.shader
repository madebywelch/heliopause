Shader "Heliopause/Tidefelt"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+1" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../../Shaders/SurfaceBRDF.hlsl"

        struct Vertex
        {
            float4 clipPos : SV_POSITION;
            float3 local : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float2 band : TEXCOORD2;
        };

        Vertex Vert(float3 p:POSITION,float3 n:NORMAL,float2 band:TEXCOORD0)
        {
            Vertex o;
            o.clipPos=TransformObjectToHClip(p);
            o.local=p;
            o.normal=n;
            o.band=band;
            return o;
        }

        float Folds(Vertex i)
        {
            float2 q=i.local.xz;
            float y=i.local.y;
            float folds=sin(dot(q,float2(11,17))+sin(y*8))+sin(dot(q,float2(27,-21))-y*13);
            clip(min(i.band.x,1-i.band.x)-.004*abs(folds));
            return folds;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            half4 Frag(Vertex i):SV_Target
            {
                float3 p=TransformObjectToWorld(i.local);
                float3 v=GetWorldSpaceNormalizeViewDir(p);
                float folds=Folds(i);
                float2 q=i.local.xz;
                float y=i.local.y;
                float threads=sin(193*q.x+folds+y*5)*sin(247*q.y-y*9);
                float h=i.band.x+.017*folds+.009*threads;
                float3 chalk=float3(.79,.72,.60);
                float3 mat=lerp(float3(.012,.009,.007),chalk,smoothstep(.22,.33,h));
                mat=lerp(mat,float3(.48,.113,.024),smoothstep(.72,.81,h));
                mat=lerp(mat,chalk,i.band.y)*(.84+.12*folds+.22*threads);
                float3 n=TransformObjectToWorldNormal(normalize(i.normal+float3(.09*threads,.07*folds,-.08*threads)));
                DielectricSurface film=Dielectric(n,v,.72,.035);
                float3 color=0;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=p;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clipPos);
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,p,half4(1,1,1,1),true);
                        color+=SurfaceLight(lamp,film,n,v,mat,0);
                    LIGHT_LOOP_END
                #endif
                return half4(color,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Depth
            half4 Depth(Vertex i):SV_Target
            {
                Folds(i);
                return i.clipPos.z;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Vertex i):SV_Target
            {
                Folds(i);
                return half4(PackNormalWSToTexture(TransformObjectToWorldNormal(i.normal)),0);
            }
            ENDHLSL
        }
    }
}
