Shader "Heliopause/Sight glass"
{
    // A glass as thick as a thumb. Its wall is clear where one looks straight through and green at the rim,
    // where the way through it is long. Reflections come from the sun, the sky and the lamp behind it.
    Properties
    {
        [MainColor] _BaseColor("Rim",Color)=(.50,.66,.58,1)
        _Strip("Lamp behind the glass",Range(0,1))=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-12" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _Strip;
            CBUFFER_END
            struct Pane { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

            Pane Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Pane o;
                o.world=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(n);
                return o;
            }

            half4 Frag(Pane i) : SV_Target
            {
                float3 n=normalize(i.normal), v=GetWorldSpaceNormalizeViewDir(i.world);
                float across=saturate(dot(n,v));
                float mirror=.04+.96*pow(1-across,5);
                // Share of the wall in the way of the eye: 0 in the middle, 1 at the outline.
                float wall=smoothstep(.62,.12,across);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                float3 sky=max(0,EvaluateAmbientProbe(reflect(-v,n)));
                float3 h=normalize(v+sun.direction);
                float glint=pow(saturate(dot(n,h)),900)*18+pow(saturate(dot(n,h)),90)*.35;
                float3 rim=_BaseColor.rgb*(max(0,EvaluateAmbientProbe(n))+.25*sun.color*sun.shadowAttenuation+float3(1,.80,.52)*.7*_Strip);
                float3 color=sky*mirror+sun.color*sun.shadowAttenuation*glint*(.3+mirror)+rim*(.05+.55*wall);
                float cover=saturate(.05+mirror+.55*wall);
                return half4(color*GetPreExposureMultiplier(),cover);
            }
            ENDHLSL
        }
    }
}
