Shader "Heliopause/Passage"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-60" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _Stretch;
            float4 _Passage; // distance, intensity, boundary pulse, signed direction
            struct Vertex
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : TEXCOORD1;
            };

            Vertex Vert(float3 p : POSITION,float2 uv : TEXCOORD0,float2 seed : TEXCOORD1)
            {
                float veil=step(1,seed.y);
                float weight=frac(seed.y);
                float radius=23+105*seed.x;
                float advance=_Passage.x*(.76+.46*weight);
                float z=frac(p.z-advance)-.5;
                float fade=1-smoothstep(.33,.48,abs(z));
                float intensity=_Passage.y;
                float pulse=_Passage.z;
                float lengthScale=lerp(29,156,veil)*(.22+weight)*intensity*(1+1.1*pulse)*_Stretch;
                float width=radius*lerp(.003+.006*weight,lerp(.05,.48,seed.x),veil);
                float3 v=float3(p.xy*radius+float2(-p.y,p.x)*width*uv.x,z*1024+uv.y*lengthScale);
                Vertex o;
                o.pos=TransformObjectToHClip(v);
                o.uv=float2(uv.x,uv.y*_Passage.w);
                half3 blue=lerp(half3(.088,.29,.98),half3(.28,.87,1),weight);
                half3 color=lerp(blue,half3(.78,.47,.99),smoothstep(.65,.99,seed.x));
                color+=weight*weight*weight*.45;
                o.tint=half4(color*fade*intensity*(.14+weight*weight)*(1+pulse*2.3),veil);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float x=i.uv.x;
                float y=i.uv.y;
                float glow=exp2(-6*x*x);
                float filament=exp2(-96*x*x);
                float trail=(1-abs(y))*(1-.72*y);
                float field=lerp(filament*1.7+glow*.22,glow*.052,i.tint.a);
                return half4(i.tint.rgb*(field*trail),0);
            }
            ENDHLSL
        }
    }
}
