Shader "Heliopause/Crane picture"
{
    // What the lens on the crane sees, on the glass of the control in the hand
    // and over the whole view while somebody drives with it.
    Properties
    {
        [NoScaleOffset] _MainTex("Picture",2D)="black"{}
        _Gain("Brightness",Float)=1
        [Enum(UnityEngine.Rendering.CompareFunction)] _Depth("Depth",Float)=4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+400" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off ZWrite Off ZTest [_Depth]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _Gain;
            struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 p : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.clip=TransformObjectToHClip(p);
                o.uv=uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb;
                // Dark glass is never quite black.
                return half4(min(c*_Gain,12)+half3(.0015,.0025,.003),1);
            }
            ENDHLSL
        }
    }
}
