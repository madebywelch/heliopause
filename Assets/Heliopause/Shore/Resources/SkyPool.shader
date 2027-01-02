Shader "Heliopause/SkyPool"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../TubeRoof.hlsl"

            float4 _Basin; // Water centre relative to the opening, radius in metres

            struct Varyings
            {
                float4 clipPosition : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 bank : TEXCOORD1;
            };

            Varyings Vert(float3 position : POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position);
                o.clipPosition=TransformWorldToHClip(o.world);
                o.bank=position.xz;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                // The bank intersects the plane before its edge. The depth
                // test leaves the actual stones and gravel above the water.
                float radius=length(i.bank);
                clip(1-radius);
                float3 view=TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(i.world));
                float3 ray=float3(-view.x,view.y,-view.z);
                float3 q=_Basin.xyz+float3(i.bank.x,0,i.bank.y)*_Basin.w;
                float aperture=ThroughRoof(q,ray);
                float fresnel=.02+.98*pow(1-saturate(view.y),5);
                // Same daylight response as the wet floor under the shaft.
                fresnel=saturate(fresnel*(1+11*aperture*smoothstep(0,.25,_LocalSun.x)));
                float depth=saturate(.36-.57*smoothstep(.38,.97,radius));
                float scatter=1-exp2(-3*depth/max(.24,view.y));
                float3 tint=GroundLight()*float3(.012,.058,.066);
                float3 reflected=lerp(GroundLight()*float3(.009,.013,.016),MarineSky(ray,.01),aperture);
                return float4(reflected*fresnel+tint*scatter*(1-fresnel),lerp(scatter,1,fresnel));
            }
            ENDHLSL
        }
    }
}
