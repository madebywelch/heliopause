Shader "Hidden/Look/SurveyLayers"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend One One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float3 p:POSITION) : SV_POSITION { return TransformObjectToHClip(p); }
            float4 Frag() : SV_Target { return 1; }
            ENDHLSL
        }
    }
}
