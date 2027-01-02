Shader "Heliopause/Hull survey"
{
    SubShader
    {
        Tags { "Queue"="Transparent+40" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "SurveyGlass.hlsl"
            struct SamplePoint { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normal : TEXCOORD1; };
            float4 _Anchors[16];
            float _Stations, _Shell;
            float _DamageCount;

            SamplePoint Vertex(float3 positionOS:POSITION, float3 normal:NORMAL)
            {
                SamplePoint o;
                o.positionWS=TransformObjectToWorld(positionOS);
                o.normal=TransformObjectToWorldNormal(normal);
                o.positionCS=TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 Fragment(SamplePoint i) : SV_Target
            {
                float3 p=i.positionWS;
                float3 normal=SafeNormalize(i.normal);
                float3 view=SafeNormalize(GetCameraPositionWS()-p);
                float damage=0, fault=0;
                [loop] for(int k=0;k<(int)_DamageCount;k++)
                {
                    float3 offset=p-_Anchors[k].xyz;
                    float radius=_Anchors[k].w;
                    float strength=saturate(1-dot(offset,offset)/(radius*radius));
                    damage=max(damage,strength);
                    // Negative radii are cosmetic dents and sealed cracks.
                    if(radius>0) fault=max(fault,strength);
                }
                return SurveyGlass(p,normal,view,_Stations,_Shell,damage,fault);
            }
            ENDHLSL
        }
    }
}
