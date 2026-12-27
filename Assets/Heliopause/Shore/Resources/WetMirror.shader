Shader "Heliopause/Silvered Glass"
{
    Properties
    {
        [NoScaleOffset] _Reflection("Reflection", 2D) = "black" {}
        _Disc("Disc centre and inverse size", Vector) = (0,0,1,1)
    }
    SubShader
    {
        // After the opaque pass, which only shades what the prepass drew.
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Transparent-400" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Reflection);
            SAMPLER(sampler_Reflection);
            CBUFFER_START(UnityPerMaterial)
                float4 _Disc;
            CBUFFER_END

            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Output Vert(float3 positionOS:POSITION)
            {
                Output o;
                o.pos=TransformObjectToHClip(positionOS);
                o.uv=.5+float2(_Disc.x-positionOS.z,positionOS.y-_Disc.y)*_Disc.zw;
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                half3 reflection=SAMPLE_TEXTURE2D(_Reflection,sampler_Reflection,i.uv).rgb;
                return half4(reflection*half3(.90,.92,.935),1);
            }
            ENDHLSL
        }
    }
}
