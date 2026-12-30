Shader "Heliopause/Bore ground"
{
    // Broken rock and pressed up mud round a drill hole. The first texture channel
    // says how far a corner lies inside the ragged rim in metres, the second how wet it is.
    Properties { _Tint ("Ground, linear", Vector) = (.108,.071,.043,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../../Shaders/MarineSky.hlsl"
        #include "../ShipVolume.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Tint;
        CBUFFER_END

        struct Corner { float4 p : POSITION; float3 n : NORMAL; float2 state : TEXCOORD0; };
        struct Vertex { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 n : TEXCOORD1; float3 local : TEXCOORD2; float2 state : TEXCOORD3; };

        Vertex Vert(Corner i)
        {
            Vertex o;
            o.world = TransformObjectToWorld(i.p.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.n = TransformObjectToWorldNormal(i.n);
            o.local = i.p.xyz;
            o.state = i.state;
            return o;
        }

        float4 Grain(Vertex i)
        {
            float4 grit = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*.83);
            grit = .5*grit+.5*SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.zxy*3.7+.2*grit.arg);
            clip(i.state.x+.5*(grit.g-.5)-.02);
            return grit;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            half4 Frag(Vertex i) : SV_Target
            {
                float4 grit = Grain(i);
                float4 crumbs = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.yzx*9.1+.13*grit.rgb);
                float3 flat = normalize(i.n);
                // Water fills the hollows first.
                float wet = i.state.y*smoothstep(.62,.40,grit.b);
                float3 n = normalize(flat+(.9*(grit.arg-.5)+.8*(crumbs.rga-.5))*(1-.85*wet));
                float3 soil = _Tint.rgb*(.5+.7*grit.r+.7*(crumbs.g-.5))*(1-.45*smoothstep(.5,.25,grit.b));
                soil *= 1-.62*i.state.y;
                float3 eye = normalize(_WorldSpaceCameraPos-i.world);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                float3 light = GroundLight()*(.34+.12*n.y)+sun.color*(sun.shadowAttenuation*.55*saturate(dot(n,sun.direction)));
                float rim = .03+.97*pow(1-saturate(dot(n,eye)),5);
                float3 shine = GroundLight()*(.35*rim)+sun.color*(sun.shadowAttenuation*rim*6*pow(saturate(dot(n,normalize(eye+sun.direction))),90));
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.world;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light lamp = GetAdditionalPerObjectLight(lightIndex,i.world);
                    light += lamp.color*(lamp.distanceAttenuation*.32*saturate(.1+.9*dot(n,lamp.direction)));
                    shine += lamp.color*(lamp.distanceAttenuation*rim*4*pow(saturate(dot(n,normalize(eye+lamp.direction))),90));
                LIGHT_LOOP_END
                #endif
                return half4(soil*light+wet*shine,1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Frag(Vertex i) : SV_Target
            {
                Grain(i);
                return half4(PackNormalWSToTexture(normalize(i.n)),0);
            }
            ENDHLSL
        }
    }
}
