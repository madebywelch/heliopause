Shader "Hidden/ProbeNow"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VP
            #pragma fragment FP
            #include "Bend.hlsl"

            struct Varying { float4 pos : SV_POSITION; };
            Varying VP(float3 v : POSITION)
            {
                Varying o;
                o.pos=TransformObjectToHClip(v);
                return o;
            }

            // Trace a root, stem, two branch attachments, leaf tip and blade.
            float4 FP(Varying o) : SV_Target
            {
                int i=(int)o.pos.x;
                Bud v=(Bud)0;
                v.pos=float3(0,i==0 ? 0:i==5?.31:7,0);
                v.normal=float3(0,0,1);
                v.color=1;
                v.blade=float4(0,1,i>=4?.17:0,320);
                v.joint=float4(i>=2 && i<5 ? 1:0,i>=3 && i<5 ? 1:0,.36,i==5?3:0);
                float fade,hue;
                float3 tilt;
                float3 p=Bend(v,(Harm)0,fade,hue,tilt);
                return float4(p-TransformObjectToWorld(v.pos),length(tilt));
            }
            ENDHLSL
        }
    }
}
