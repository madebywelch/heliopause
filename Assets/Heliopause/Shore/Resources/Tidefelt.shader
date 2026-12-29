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
        #include "../../Shaders/TerrainNoise.hlsl"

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

        // Ragged edges stay inside the tide: they only ever take away.
        float Fray(Vertex i)
        {
            float fray=.65*Field(i.local*3.1)+.35*Field(i.local*11.3);
            clip(min(i.band.x,1-i.band.x)-.05*fray);
            return fray-.5;
        }

        // Metres of slime over the rock: clumps, wrinkles, and drawn out threads
        // that fade before they are thinner than a pixel.
        float Slime(float3 p,float threads)
        {
            return .034*Field(p*float3(8,5,8))+.013*Field(RotateBand(p)*27)
                 + threads*.0025*Field(p*float3(90,13,90));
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
                float fray=Fray(i);
                float strand=i.band.y;
                float3 n=normalize(i.normal);
                float3 chalk=float3(.79,.72,.60);
                float3 mat=chalk*strand;
                float gloss=.8;
                float threads=saturate(1.6-90*length(fwidth(i.local)));
                if(strand<=0)
                {
                    const float e=.003;
                    float slime=Slime(i.local,threads);
                    float3 slope=float3(Slime(i.local+float3(e,0,0),threads),Slime(i.local+float3(0,e,0),threads),
                                        Slime(i.local+float3(0,0,e),threads))-slime;
                    slope/=e;
                    n=normalize(n-slope+n*dot(slope,n));
                    float thick=smoothstep(.012,.036,slime);
                    float h=i.band.x+.16*fray+.10*(thick-.5);
                    float3 rust=lerp(float3(.13,.026,.008),float3(.50,.135,.03),thick);
                    mat=lerp(float3(.012,.009,.007),chalk*lerp(.10,.62,thick),smoothstep(.22,.30,h));
                    mat=lerp(mat,rust,smoothstep(.73,.79,h));
                    gloss=lerp(.93,.82,thick);
                }
                n=TransformObjectToWorldNormal(n);
                DielectricSurface film=Dielectric(n,v,gloss,.035);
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
                Fray(i);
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
                Fray(i);
                return half4(PackNormalWSToTexture(TransformObjectToWorldNormal(i.normal)),0);
            }
            ENDHLSL
        }
    }
}
