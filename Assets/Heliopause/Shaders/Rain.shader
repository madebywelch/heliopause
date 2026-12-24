Shader "Heliopause/Rain"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shore/ShipVolume.hlsl"
            float4 _WaterPlane;
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings Vert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                Varyings o;
                o.position = TransformObjectToHClip(p);
                o.world = TransformObjectToWorld(p);
                o.uv = uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.world;
                clip(HullDistance(p)-.08);
                clip(dot(_WaterPlane,float4(p,1)));
                clip(dot(_WaterPlane,float4(_WorldSpaceCameraPos,1)));
                float2 f = 1-abs(i.uv*2-1);
                // Subpixel streaks alias to rows of dots. Reduce their contrast
                // and let distance haze carry the far rain instead.
                float2 width = fwidth(i.uv);
                float coverage = 1-smoothstep(.56,1.34,max(width.x,width.y));
                float fade = 1-smoothstep(6,19,distance(p,_WorldSpaceCameraPos));
                return half4(.55,.71,.86,.21*f.x*f.y*coverage*fade);
            }
            ENDHLSL
        }
    }
}
