Shader "Heliopause/Mover lamp"
{
    // A small lamp that shows its own colour and lights nothing.
    Properties { _Glow ("Light", Color) = (1,.8,.5,1) }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Glow;
            CBUFFER_END
            struct Vertex { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 n : TEXCOORD1; };
            Vertex Vert(float4 p : POSITION, float3 n : NORMAL)
            {
                Vertex o;
                o.world = TransformObjectToWorld(p.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.n = TransformObjectToWorldNormal(n);
                return o;
            }
            half4 Frag(Vertex i) : SV_Target
            {
                // Readable in the sun and no glare at night.
                float facing = saturate(dot(normalize(i.n),GetWorldSpaceNormalizeViewDir(i.world)));
                float day = dot(_MainLightColor.rgb,float3(.25,.6,.15))*saturate(_MainLightPosition.y+.1);
                return half4(_Glow.rgb*(.25+.75*facing)*(.35+.9*day),1);
            }
            ENDHLSL
        }
    }
}
