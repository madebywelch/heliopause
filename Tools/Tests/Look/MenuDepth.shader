Shader "Hidden/Look/MenuDepth"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _MenuNearest;

            // The nearest surface in the block and a little beyond it. The sky is zero.
            float4 Frag(Varyings input) : SV_Target
            {
                float near=0;
                for(int y=-4;y<=4;y++)
                for(int x=-4;x<=4;x++)
                {
                    float raw=SampleSceneDepth(input.texcoord+float2(x,y)/_ScreenParams.xy);
                    if(raw>0) near=max(near,_MenuNearest/LinearEyeDepth(raw,_ZBufferParams));
                }
                return near;
            }
            ENDHLSL
        }
    }
}
