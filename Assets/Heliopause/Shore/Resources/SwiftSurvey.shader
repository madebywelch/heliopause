Shader "Heliopause/Swift survey"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            // The first frame may be held indefinitely on a healthy ship.
            #pragma editor_sync_compilation
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SurveyGlass.hlsl"
            float4x4 _SurveyView;
            float4 _SurveyScale;
            struct SamplePoint { float4 clip:SV_POSITION; float3 p:TEXCOORD0; float3 normal:TEXCOORD1; };
            SamplePoint Vert(float3 positionOS:POSITION,float3 normal:NORMAL)
            {
                SamplePoint o;
                o.p=TransformObjectToWorld(positionOS);
                o.normal=TransformObjectToWorldNormal(normal);
                float3 q=mul(_SurveyView,float4(o.p,1)).xyz;
                o.clip=float4(q.xy*_SurveyScale.xy,.5+q.z/14,1);
                #if UNITY_REVERSED_Z
                    o.clip.z=1-o.clip.z;
                #endif
                #if UNITY_UV_STARTS_AT_TOP
                    o.clip.y=-o.clip.y;
                #endif
                return o;
            }
            half4 Frag(SamplePoint i):SV_Target
            {
                half4 glass=SurveyGlass(i.p,SafeNormalize(i.normal),-_SurveyView[2].xyz,1.33,1,0,0);
                // Only the nearest surface writes here. Lift the faint single layer.
                glass.a=saturate(.34+glass.a);
                return glass;
            }
            ENDHLSL
        }
    }
}
