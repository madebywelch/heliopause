Shader "Hidden/Heliopause/Lode Probe"
{
    // Evaluates the ground shader's own ore field at the points in a texture.
    Properties { _Points ("Points", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/CloudShadow.hlsl"
            #include "../SeaState.hlsl"
            #include "../Regional.hlsl"
            TEXTURE2D(_Points);
            struct Vertex { float4 positionCS : SV_POSITION; };
            Vertex Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Vertex o;
                o.positionCS = float4(uv*2-1,0,1);
                #if UNITY_UV_STARTS_AT_TOP
                o.positionCS.y = -o.positionCS.y;
                #endif
                return o;
            }
            float4 Frag(Vertex i) : SV_Target
            {
                float3 q = LOAD_TEXTURE2D(_Points,int2(i.positionCS.xy)).xyz;
                float thickness;
                float2 uv;
                float across = LodeAcross(0,q,thickness,uv);
                return float4(across,thickness,_LodeKind[0].w>=3 ? LodeCover(0,q.xz) : LodeSolid(0,q),LodeGap(0,q));
            }
            ENDHLSL
        }
    }
}
