Shader "Heliopause/Fauna shade"
{
    SubShader
    {
        Tags { "Queue"="Transparent-100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // The depth prepass sees the bed even when water covers it.
            // Shade only the surface inside the box, once per pixel.
            Cull Front ZTest Always ZWrite Off
            Blend Zero OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Vertex
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Surface
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Surface Vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Surface o;
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.positionCS=TransformObjectToHClip(v.positionOS);
                return o;
            }

            half4 Frag(Surface i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 p=2*TransformWorldToObject(ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP));
                float footprint=1-smoothstep(.04,1,dot(p.xz,p.xz));
                float contact=1-smoothstep(.2,1,abs(p.y));
                return half4(0,0,0,.72*footprint*contact);
            }
            ENDHLSL
        }
    }
}
