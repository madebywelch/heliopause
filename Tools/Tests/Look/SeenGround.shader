Shader "Hidden/Look/SeenGround"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // Where the finished pixel lies, in metres from the ship.
            float4 Frag(Varyings input) : SV_Target
            {
                float depth=SampleSceneDepth(input.texcoord);
                return float4(ComputeWorldSpacePosition(input.texcoord,depth,UNITY_MATRIX_I_VP),depth);
            }
            ENDHLSL
        }
    }
}
