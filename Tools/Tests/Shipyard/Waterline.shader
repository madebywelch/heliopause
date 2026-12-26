Shader "Hidden/Shipyard/Waterline"
{
    Properties { _MainTex ("Sample positions", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shore/HullWater.hlsl"
            TEXTURE2D(_MainTex);

            float4 Vert(float4 p : POSITION) : SV_Position { return TransformObjectToHClip(p.xyz); }
            float Frag(float4 screen : SV_Position) : SV_Target
            {
                return WaterHullDistance(LOAD_TEXTURE2D(_MainTex,int2(screen.xy)).xyz);
            }
            ENDHLSL
        }
    }
}
