Shader "Hidden/Heliopause/SeaProbe"
{
    Properties { _MainTex ("Places", 2D) = "black" {} }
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
            #include "Assets/Heliopause/Shore/SeaState.hlsl"
            TEXTURE2D(_MainTex);
            float4 Vert(float4 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position.xyz); }
            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                float2 p = LOAD_TEXTURE2D(_MainTex,int2(pixel.xy)).xy;
                float depth;
                float level = SeaSurface(p,depth).x;
                return float4(level,depth,p);
            }
            ENDHLSL
        }
    }
}
