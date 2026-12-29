Shader "Heliopause/Home outline"
{
    Properties { _Color ("Light", Color) = (0,1,0,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            half4 _Color;
            float4 Vert(float3 positionOS : POSITION, float3 along : NORMAL, float2 size : TEXCOORD0) : SV_POSITION
            {
                float3 p=TransformObjectToWorld(positionOS);
                float3 eye=_WorldSpaceCameraPos-p;
                float3 side=cross(TransformObjectToWorldDir(along),eye);
                float width=max(abs(size.x),length(eye)*.8/_ScreenParams.y);
                return TransformWorldToHClip(p+SafeNormalize(side)*sign(size.x)*width);
            }
            half4 Frag() : SV_Target { return _Color; }
            ENDHLSL
        }
    }
}
