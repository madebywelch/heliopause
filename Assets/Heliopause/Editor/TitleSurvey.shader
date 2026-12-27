// Numbers the triangles of a ship for TitleBaker.
Shader "Hidden/Heliopause/Title survey"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            StructuredBuffer<float3> _Points;
            float4x4 _Clip;
            struct Varyings { float4 pos : SV_POSITION; nointerpolation uint id : TEXCOORD0; };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.pos=mul(_Clip,float4(_Points[id],1));
                o.id=id/3+1;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target { return float4(i.id,0,0,1); }
            ENDHLSL
        }
    }
}
