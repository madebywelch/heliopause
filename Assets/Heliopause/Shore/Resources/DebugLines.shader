Shader "Heliopause/DebugLines"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Line { float4 position : POSITION; half4 color : COLOR; };
            struct Pixel { float4 position : SV_POSITION; half4 color : COLOR; };

            // Colours arrive as they are written, like those of the captions.
            Pixel Vert(Line v)
            {
                Pixel o;
                o.position=mul(UNITY_MATRIX_VP,mul(UNITY_MATRIX_M,float4(v.position.xyz,1)));
                o.color=half4(SRGBToLinear(v.color.rgb),v.color.a);
                return o;
            }
            half4 Frag(Pixel i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}
