Shader "Heliopause/Blocked fitting"
{
    Properties
    {
        _Compare ("Stencil comparison", Float) = 8
        _Pass ("Stencil operation", Float) = 2
        _Channels ("Colour channels", Float) = 0
        _Shift ("Stroke direction", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-19" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // The held preview writes depth. Keep the line visible across it.
            ZWrite Off ZTest Always ColorMask [_Channels]
            Stencil { Ref 1 ReadMask 1 WriteMask 1 Comp [_Compare] Pass [_Pass] }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Shift;
            float4 Vert(float3 position : POSITION) : SV_POSITION
            {
                float4 p=TransformObjectToHClip(position);
                p.xy+=_Shift.xy*p.w*max(4.0,_ScaledScreenParams.y*.007)/_ScaledScreenParams.xy;
                return p;
            }
            half4 Frag() : SV_Target { return half4(2.0,.095,.025,1); }
            ENDHLSL
        }
    }
}
