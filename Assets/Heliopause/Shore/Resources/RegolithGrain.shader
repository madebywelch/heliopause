Shader "Heliopause/Regolith grain"
{
    // A streak of dust in flight, lit like the ground it left.
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _PlanetLight, _PlanetTint;

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 tint : TEXCOORD2;
            };

            Vertex Vert(float4 position : POSITION, float2 uv : TEXCOORD0, half4 tint : COLOR)
            {
                Vertex o;
                o.p = TransformObjectToWorld(position.xyz);
                o.clip = TransformWorldToHClip(o.p);
                o.uv = uv*2-1;
                o.tint = tint;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float body = saturate(1-dot(i.uv,i.uv));
                clip(body-.01);
                float3 ray = normalize(i.p-_WorldSpaceCameraPos);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.p));
                // Grains against the light glow. With it they match the ground.
                float phase = 1.15+.9*pow(saturate(dot(ray,sun.direction)),6)+.35*pow(saturate(-dot(ray,sun.direction)),4);
                float3 light = sun.color*sun.shadowAttenuation*phase+_PlanetLight.w*_PlanetTint.rgb+.004;
                return half4(lerp(float3(.18,.176,.169),float3(.31,.304,.293),i.tint.r)*light,i.tint.a*smoothstep(0,.5,body));
            }
            ENDHLSL
        }
    }
}
