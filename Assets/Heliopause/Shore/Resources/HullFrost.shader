Shader "Heliopause/Hull frost"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-54" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off Offset -0.25, -1
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/Snow.hlsl"

            float _Ice, _Visibility;

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 skin : TEXCOORD2;
            };

            Vertex Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Vertex o;
                o.world=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(n);
                o.skin=float4(p,.22*n.y+.12*n.z);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                // Ship-space coordinates keep the deposits attached through
                // pitch, docking and origin shifts. Exposed crowns ice first.
                float3 p=i.skin.xyz;
                float4 bank=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,p*.144);
                float3 vein=p*float3(.91,1.24,.47)+.09*bank.gba;
                float4 lace=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,vein);
                float4 grain=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,3.7*vein+.13*lace.bgr);
                float edge=.66*bank.g+.29*lace.g+.19*grain.a+.14*(1-lace.b);
                float amount=_Ice+i.skin.w+.83*(edge-.77);
                float width=.095+fwidth(amount);
                float veil=smoothstep(.40-width,.40+width,amount)*smoothstep(0,.31,_Ice);
                float3 n=normalize(i.normal);
                // New snow covers the frost wherever it lies.
                veil*=1-saturate(1.4*_SnowCoat.x*smoothstep(.3,.8,dot(n,_SnowUp.xyz)));
                float3 v=GetWorldSpaceNormalizeViewDir(i.world);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world,true),i.world,half4(1,1,1,1),true,true);
                float3 h=SafeNormalize(v+sun.direction);
                float sparkle=pow(saturate(dot(h,n)),58)*(.10+.65*grain.r);
                float3 direct=sun.color*sun.shadowAttenuation*saturate(dot(n,sun.direction));
                float3 sky=.33*GroundLight()+.14*_SheetFlash;
                float3 ice=lerp(float3(.33,.51,.64),float3(.83,.92,.97),saturate(edge-.16));
                float3 tint=(direct+sky)*ice+direct*sparkle;
                float opacity=veil*(.49+.33*lace.g+.12*grain.r)*_Visibility;
                return half4(tint*opacity,opacity);
            }
            ENDHLSL
        }
    }
}
