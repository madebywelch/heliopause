Shader "Heliopause/LightShafts"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "../../Shaders/AerialPerspective.hlsl"

        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(uint id : SV_VertexID)
        {
            Varyings o;
            o.positionCS=GetFullScreenTriangleVertexPosition(id);
            o.uv=GetFullScreenTriangleTexCoord(id);
            return o;
        }

        float3 Sight(float2 uv)
        {
            return ComputeWorldSpacePosition(uv,UNITY_NEAR_CLIP_VALUE,UNITY_MATRIX_I_VP)-_WorldSpaceCameraPos;
        }
        ENDHLSL

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            float4 _ShaftAir; // scattering per metre, reach

            float4 Frag(Varyings i) : SV_Target
            {
                float depth=LinearEyeDepth(SampleSceneDepth(i.uv),_ZBufferParams);
                float3 sight=Sight(i.uv);
                float slant=length(sight)/max(1e-5,-TransformWorldToViewDir(sight).z);
                float3 ray=normalize(sight);
                float reach=min(depth*slant,_ShaftAir.y);
                // Spend half of the samples on the first quarter of the ray.
                float jitter=InterleavedGradientNoise(i.positionCS.xy,0);
                float seen=0, beam=0, last=0;
                const int Steps=16;
                [loop]
                for(int k=0;k<Steps;k++)
                {
                    float t=(k+1)/float(Steps), end=reach*t*t, stride=end-last;
                    float3 p=_WorldSpaceCameraPos+ray*(last+jitter*stride);
                    last=end;
                    float density=dot(_WaterPlane,float4(p,1))<0 ? 0 : _ShaftAir.x;
                    float lit=SampleMainLightRealtimeShadow(TransformWorldToShadowCoord(p,true),true);
                    float scatter=exp(-seen)*density*stride;
                    seen+=density*stride;
                    beam+=scatter*lit;
                }
                return float4(beam,depth,0,0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_ShaftMarch);
            float4 _ShaftMarch_TexelSize;

            // The jitter repeats over about four pixels. Averaging that tile
            // removes it, and the depth weight keeps beams off nearer edges.
            half4 Frag(Varyings i) : SV_Target
            {
                float depth=LinearEyeDepth(SampleSceneDepth(i.uv),_ZBufferParams);
                int2 corner=int2(floor(i.uv*_ShaftMarch_TexelSize.zw-1.5)), last=int2(_ShaftMarch_TexelSize.zw)-1;
                float sum=0, weight=1e-4;
                [unroll] for(int y=0;y<4;y++)
                [unroll] for(int x=0;x<4;x++)
                {
                    float2 tap=LOAD_TEXTURE2D(_ShaftMarch,clamp(corner+int2(x,y),0,last)).rg;
                    float w=rcp(.02+abs(tap.g-depth)/depth);
                    sum+=tap.r*w;
                    weight+=w;
                }
                float cosine=dot(normalize(Sight(i.uv)),_MainLightPosition.xyz);
                return half4(_MainLightColor.rgb*(.25*SunPhase(cosine)*sum/weight),0);
            }
            ENDHLSL
        }
    }
}
