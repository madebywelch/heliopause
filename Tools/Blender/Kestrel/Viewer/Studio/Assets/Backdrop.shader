Shader "Kestrel/Backdrop"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct V{float4 pos:SV_POSITION;float3 ray:TEXCOORD0;};
            V Vert(float3 p:POSITION){V o;o.pos=TransformObjectToHClip(p);o.ray=p;return o;}
            half4 Frag(V i):SV_Target
            {
                float3 a=normalize(i.ray);
                float3 sky=lerp(float3(.30,.38,.46),float3(.029,.049,.075),smoothstep(-.055,.29,a.y));
                sky+=float3(.40,.33,.25)*pow(saturate(dot(a,normalize(float3(-.84,.14,-.62)))),5);
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
}
