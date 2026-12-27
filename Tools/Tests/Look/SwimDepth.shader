Shader "Hidden/Heliopause/Swim Depth"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 Frag(Varyings i) : SV_Target
            {
                return LOAD_TEXTURE2D_X(_BlitTexture,uint2(i.positionCS.xy)).r;
            }
            ENDHLSL
        }
    }
}
