Shader "Hidden/Look/CrownTrial"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D_ARRAY(_Crowns);
            SAMPLER(sampler_Crowns);
            float3 _StandUp, _GroundTint;
            float4 _MarineFog;
            float _FernEnd;
            struct Leaf
            {
                float4 clipPos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float4 tint : TEXCOORD1;
                float fog : TEXCOORD2;
            };
            Leaf Vert(float3 root:POSITION, float3 rect:TEXCOORD0, float3 uv:TEXCOORD1, float4 shade:COLOR)
            {
                float3 ray = _WorldSpaceCameraPos-root;
                float d = length(ray);
                float3 right = SafeNormalize(cross(ray,_StandUp));
                float3 p = root + right*rect.x + _StandUp*rect.y;
                float vertical = dot(ray,_StandUp);
                float reach = sqrt(max(0,d*d-(1-.56*.56)*vertical*vertical));
                float fade = uv.z==1 ? smoothstep(.75*_FernEnd,_FernEnd,d) : smoothstep(240,320,reach);
                fade *= 1-smoothstep(3250,3800,d);
                fade *= 1-smoothstep(.65,.95,abs(vertical)/max(1,d));
                Leaf o;
                o.clipPos = TransformWorldToHClip(p);
                o.uv = uv;
                o.tint = float4(shade.rgb*_GroundTint,fade*rect.z);
                float air = d*_MarineFog.w*.71;
                o.fog = exp(-min(36,air*air));
                return o;
            }
            half4 Frag(Leaf i) : SV_Target
            {
                half cover = SAMPLE_TEXTURE2D_ARRAY(_Crowns,sampler_Crowns,i.uv.xy,i.uv.z).r;
                return half4(lerp(_MarineFog.rgb,i.tint.rgb,i.fog),saturate(cover*1.5)*i.tint.a);
            }
            ENDHLSL
        }
    }
}
