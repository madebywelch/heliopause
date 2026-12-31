Shader "Heliopause/OreRay"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Vertex { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; half3 tint : COLOR; };
            Vertex Vert(float4 position : POSITION,float2 uv : TEXCOORD0,half4 tint : COLOR)
            {
                Vertex o;
                o.clip=TransformObjectToHClip(position.xyz);
                o.uv=uv;
                o.tint=tint.rgb;
                return o;
            }
            // Ribbons have x=0. On vapour and hot spots both axes fall off.
            half4 Frag(Vertex i) : SV_Target
            {
                float f=saturate(1-dot(i.uv,i.uv));
                return half4(i.tint*f*f*f,0);
            }
            ENDHLSL
        }
    }
}
