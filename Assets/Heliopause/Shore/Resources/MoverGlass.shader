Shader "Heliopause/Mover glass"
{
    // The canister of the earth mover. Clear in the middle, and the sky runs
    // round its edges and down one side.
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-11" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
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
                float3 n = normalize(i.n), v = GetWorldSpaceNormalizeViewDir(i.world);
                float edge = 1-saturate(dot(n,v));
                float sheen = .055+.7*edge*edge*edge*edge;
                float3 light = GroundLight()*.5*(.35+.65*saturate(reflect(-v,n).y));
                float3 h = normalize(v+_MainLightPosition.xyz);
                float glint = pow(saturate(dot(n,h)),220)*saturate(_MainLightPosition.y*8);
                float strip = smoothstep(.06,.0,abs(dot(n,normalize(cross(v,float3(0,1,0))))+.55))*.22;
                return half4(light*(sheen+strip)+_MainLightColor.rgb*glint*.5,.10+.35*edge*edge*edge);
            }
            ENDHLSL
        }
    }
}
