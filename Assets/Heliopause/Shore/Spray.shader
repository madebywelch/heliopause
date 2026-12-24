Shader "Heliopause/Spindrift"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ShipVolume.hlsl"
            float _SheetFlash;
            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 p : TEXCOORD1;
                float4 tint : TEXCOORD2;
            };

            Vertex Vert(float4 position : POSITION, float2 uv : TEXCOORD0, float4 tint : COLOR)
            {
                Vertex o;
                o.p = TransformObjectToWorld(position.xyz);
                o.positionCS = TransformWorldToHClip(o.p);
                o.uv = uv*2-1;
                o.tint = tint;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float cover = saturate(1-dot(i.uv,i.uv));
                // Wind can carry spray onto the hull, never through the pressure wall.
                float distanceToHull = HullDistance(i.p);
                float opacity = cover*cover*i.tint.a*smoothstep(0,.31,distanceToHull);
                return half4(float3(.56,.70,.81)*i.tint.rgb*(1+_SheetFlash),opacity);
            }
            ENDHLSL
        }
    }
}
