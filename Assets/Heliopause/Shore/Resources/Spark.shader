Shader "Heliopause/Spark"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // Hot droplets of metal, brightest at the leading end.
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Vertex { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; half4 tint : COLOR; };

            Vertex Vert(float4 position : POSITION,float2 uv : TEXCOORD0,half4 tint : COLOR)
            {
                Vertex o;
                o.clip=TransformObjectToHClip(position.xyz);
                o.uv=uv;
                o.tint=tint;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float across=1-abs(i.uv.y*2-1), along=smoothstep(0,.9,i.uv.x)*smoothstep(1,.94,i.uv.x);
                float heat=across*across*along;
                return half4(i.tint.rgb*(9*heat)+4*heat*heat,0);
            }
            ENDHLSL
        }
    }
}
