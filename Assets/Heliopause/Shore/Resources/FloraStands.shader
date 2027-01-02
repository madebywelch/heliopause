Shader "Heliopause/FloraStands"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D_ARRAY(_Crowns);
        SAMPLER(sampler_Crowns);
        float4 _FloraUp, _GroundLight, _MarineFog, _SunObserver;
        float4 _CrownSizes[32];
        UNITY_INSTANCING_BUFFER_START(Stand)
            UNITY_DEFINE_INSTANCED_PROP(float4, _PlantCoverage)
        UNITY_INSTANCING_BUFFER_END(Stand)
        struct Corner
        {
            float3 pos : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Leaf
        {
            float4 clipPos : SV_POSITION;
            float3 uv : TEXCOORD0;
            float4 tint : TEXCOORD1;
            float fog : TEXCOORD2;
        };
        Leaf Vert(Corner v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float4 data = UNITY_ACCESS_INSTANCED_PROP(Stand,_PlantCoverage);
            float3 root = TransformObjectToWorld(0);
            float3 up = TransformObjectToWorldDir(float3(0,1,0),false);
            float3 ray = _WorldSpaceCameraPos-root;
            float d = length(ray);
            float3 right = SafeNormalize(cross(ray,up))*length(up);
            float2 size = _CrownSizes[(int)data.z].xy;
            float3 p = root + right*((v.pos.x-.5)*size.x) + up*((v.pos.y-.015)*size.y);
            float vertical = abs(dot(ray,normalize(up)))/max(1,d);
            Leaf o;
            o.clipPos = TransformWorldToHClip(p);
            o.uv = float3(v.pos.xy,data.z);
            float3 light = _SunObserver.w>0 ? _GroundLight.rgb : 1;
            float side = dot(normalize(right),_SunObserver.xyz)*(v.pos.x-.5);
            o.tint = float4(float3(.052,.116,.044)*light*(.42+.84*v.pos.y+.34*side),
                data.x*(1-smoothstep(.65,.95,vertical)));
            float air = d*_MarineFog.w*.71;
            o.fog = exp(-min(36,air*air));
            return o;
        }
        void Margin(Leaf i)
        {
            half cover = SAMPLE_TEXTURE2D_ARRAY(_Crowns,sampler_Crowns,i.uv.xy,i.uv.z).r;
            // Own the other half of Flora.shader's coverage during the handoff.
            float threshold = frac(52.982*frac(dot(floor(i.clipPos.xy),float2(.06711,.00584))));
            clip(saturate(cover*1.5)*i.tint.a-(1-threshold));
        }
        half4 Frag(Leaf i) : SV_Target
        {
            Margin(i);
            return half4(lerp(_MarineFog.rgb,i.tint.rgb,i.fog),1);
        }
        ENDHLSL

        // CameraResponse forces depth priming. Both prepasses must keep
        // exactly the same crown pixels as the forward pass.
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment DepthFrag

            float DepthFrag(Leaf i) : SV_Target
            {
                Margin(i);
                return i.clipPos.z;
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment NormalFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 NormalFrag(Leaf i) : SV_Target
            {
                Margin(i);
                return half4(PackNormalWSToTexture(normalize(_FloraUp.xyz)),0);
            }
            ENDHLSL
        }
    }
}
