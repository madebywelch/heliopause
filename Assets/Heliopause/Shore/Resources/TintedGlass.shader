Shader "Heliopause/Tinted glass"
{
    // The dark coat on the outside of the Turnstone's cab. It lies over the pressure glass and shows only its
    // front, so the pilot looks out through clear panes while the nose stays dark from the ground.
    Properties
    {
        [MainColor] _BaseColor("Coat",Color)=(.035,.055,.062,1)
        _Cover("Light it keeps out",Range(0,1))=.9
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-9" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back ZWrite Off Offset -0.25, -1 Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _Cover;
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
                float mirror=.05+.95*pow(1-across,5);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                float lit=sun.shadowAttenuation*saturate(dot(n,sun.direction));
                float3 light=max(0,EvaluateAmbientProbe(n))+sun.color*lit;
                float glint=pow(saturate(dot(n,normalize(v+sun.direction))),1400)*30;
                float cover=saturate(_Cover+(1-_Cover)*mirror);
                float3 color=_BaseColor.rgb*light*_Cover+max(0,EvaluateAmbientProbe(reflect(-v,n)))*mirror+sun.color*lit*glint*mirror;
                return half4(color*GetPreExposureMultiplier(),cover);
            }
            ENDHLSL
        }
    }
}
