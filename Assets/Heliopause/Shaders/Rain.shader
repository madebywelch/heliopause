Shader "Heliopause/Rain"
{
    Properties { [HideInInspector] _Runoff("Surface water",Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shore/ShipVolume.hlsl"
            #include "../Shore/WaterContact.hlsl"
            float _Runoff;
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; half alpha : COLOR; float2 clearance : TEXCOORD2; };
            Varyings Vert(float3 p:POSITION,float2 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(p);
                o.world = TransformObjectToWorld(p);
                o.uv = uv;
                o.alpha = tint.a;
                o.clearance = -float2(WaterContact(o.world).x, WaterContact(_WorldSpaceCameraPos).x);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.world;
                clip(i.clearance);
                float2 f = 1-abs(i.uv*2-1);
                float range = distance(p,_WorldSpaceCameraPos);
                if (_Runoff > .5)
                {
                    // Thin specular rim over the darker core of a moving bead.
                    float rim = smoothstep(.04,.38,f.y)*(1-smoothstep(.38,.84,f.y));
                    float glint = pow(saturate(1-i.uv.x),5);
                    float intensity = .11+rim*.65+glint*.45;
                    float alpha = smoothstep(.01,.31,f.y)*smoothstep(0,.18,f.x)*(1-i.uv.x)*i.alpha*(1-smoothstep(5,21,range));
                    return half4(half3(.62,.81,1)*intensity,alpha*.65);
                }
                clip(HullDistance(p)-.02);
                // Subpixel streaks alias to rows of dots. Reduce their contrast
                // and let distance haze carry the far rain instead.
                float2 width = fwidth(i.uv);
                float coverage = 1-smoothstep(.56,1.34,max(width.x,width.y));
                float fade = 1-smoothstep(6,19,range);
                return half4(.55,.71,.86,.23*f.x*f.y*coverage*fade*i.alpha);
            }
            ENDHLSL
        }
    }
}
