Shader "Heliopause/Boot tread"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-80" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            // Retain the basalt's texture, lighting, shadow and reflected sky.
            Blend DstColor Zero
            ColorMask RGB
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Vertex { float4 clip : SV_POSITION; float4 tread : TEXCOORD0; };
            Vertex Vert(float3 position : POSITION, float4 tread : TEXCOORD0)
            {
                Vertex v;
                v.clip = TransformObjectToHClip(position);
                v.tread = tread;
                return v;
            }

            float Grain(float2 p)
            {
                float3 h = frac(p.xyx*float3(.1031,.11369,.13787));
                h += dot(h,h.yzx+19.19);
                return frac((h.x+h.y)*h.z);
            }

            half4 Frag(Vertex v) : SV_Target
            {
                // Match the eleven pairs of angled rubber lugs in suit.py.
                // Positive x always points to the outside of this boot.
                float2 p = v.tread.xy;
                float row = clamp(floor((p.y+.092)/.030),0,10);
                float2 last = row < 1 ? float2(.069,-.003) : row < 4 ? float2(.072,0) :
                    row < 6 ? float2(.068,.004) : row < 8 ? float2(.078,.010) :
                    row < 9 ? float2(.078,.012) : float2(.067,.014);
                float2 q = float2(abs(p.x-last.y)-.452*last.x,p.y+.077-row*.030);
                q = float2(.98384*q.x+.17903*q.y,.98384*q.y-.17903*q.x);
                float2 d = abs(q)-float2(.425*last.x,.0105)+.0025;
                float sdf = length(max(d,0))+min(max(d.x,d.y),0)-.0025;
                float aa = max(.00045,.56*max(fwidth(p.x),fwidth(p.y)));
                float grit = Grain(floor(p*310+v.tread.w*100));
                float wear = Grain(floor(p*93+v.tread.w*43));
                sdf += (.5-wear)*.0017 + (.5-grit)*.0011;
                float rubber = 1-smoothstep(-aa,aa,sdf);
                float scatter = 1-smoothstep(-aa,.005+aa,sdf);
                float rim = max(0,scatter-rubber)*(.23+.09*sign(q.y));
                float load = 1-.31*(1-smoothstep(.01,.045,abs(p.y-.044)));
                float depth = .61*rubber+.12*scatter-rim;
                float strength = v.tread.z*load*(.57+.34*grit+.24*wear)*(1-smoothstep(.006,.014,aa));
                half pigment = 1-strength*depth;
                return half4(pigment,pigment,pigment,1);
            }
            ENDHLSL
        }
    }
}
