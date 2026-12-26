Shader "Heliopause/Submersion"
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
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "../Immersion.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.texcoord;
                half4 color=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                float3 eye=_WorldSpaceCameraPos;
                float3 nearPoint=ComputeWorldSpacePosition(uv,UNITY_NEAR_CLIP_VALUE,UNITY_MATRIX_I_VP);
                float2 wet=WaterContact(nearPoint);
                if(wet.x<-.032) return color;
                float3 ray=normalize(nearPoint-eye);
                float range=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)/max(.001,-TransformWorldToViewDir(ray).z);
                float3 sea=ImmersionLight(color.rgb,eye,ray,range,max(0,wet.x),wet.y);
                return half4(lerp(color.rgb,sea,smoothstep(-.032,.046,wet.x)),color.a);
            }
            ENDHLSL
        }
    }
}
