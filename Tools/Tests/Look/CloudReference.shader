Shader "Hidden/Heliopause/CloudReference"
{
    // The clouds without any shortcut: every pixel of the screen marched, many
    // times over in a third of the usual strides, with no memory. The gathered
    // image is held against this.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Blend One One
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shaders/Observer.hlsl"
            #include "../Shaders/TerrainNoise.hlsl"
            #include "../Shaders/CloudBanks.hlsl"
            float4x4 _ReferenceView;
            float4 _ReferencePass; // offset, share of the mean, angle of a gathered pixel
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.pos = GetFullScreenTriangleVertexPosition(id);
                o.uv = GetFullScreenTriangleTexCoord(id);
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                Observer eye = Observe(ComputeWorldSpacePosition(i.uv,UNITY_RAW_FAR_CLIP_VALUE,_ReferenceView)-_WorldSpaceCameraPos);
                // Hills may stand this high. Nothing below them is compared.
                if (eye.rayY<.055) return float4(0,0,0,-_ReferencePass.y);
                float distance, offset = frac(52.9829189*frac(dot(i.pos.xy,float2(.06711056,.00583715)))+_ReferencePass.x);
                return _ReferencePass.y*CloudRay(eye.origin,eye.direction,eye.rayY,eye.height,eye.ground,eye.world,offset,_ReferencePass.z,600,.3,distance);
            }
            ENDHLSL
        }
    }
}
