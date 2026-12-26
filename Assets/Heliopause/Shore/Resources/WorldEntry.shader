Shader "Heliopause/WorldEntry"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Resolve;
            CBUFFER_END

            // Keep the survey cells stable in screen space while the camera
            // moves. A tiny offset breaks a perfectly circular boundary.
            float Grain(float2 pixel)
            {
                float3 p=frac(pixel.xyx*float3(.1031,.1030,.0973));
                p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=input.texcoord;
                float2 size=_ScaledScreenParams.xy;
                float2 pos=uv*size;
                float radius=length(pos-size*.5)*2/length(size);
                float unit=max(1,size.y/800);
                float2 tile=floor(pos/(12*unit));
                float noise=Grain(tile);
                float frontier=lerp(-.14,1.22,_Resolve)-radius+.069*(noise-.5);
                half4 full=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                if(frontier>.21) return full;

                // Sample the same full HDR image on successively finer grids.
                float2 coarse=(tile+.5)*12*unit/size;
                float2 fine=(floor(pos/(3*unit))+.5)*3*unit/size;
                float3 a=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,coarse).rgb;
                float3 b=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,fine).rgb;
                float3 scene=lerp(a,b,smoothstep(-.21,.05,frontier));

                // Contours follow the actual metre elevations under the ship.
                float depth=SampleSceneDepth(uv);
                float distanceToEye=LinearEyeDepth(depth,_ZBufferParams);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 worldPosition=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                float level=worldPosition.y*.5;
                float contourDistance=abs(frac(level+.5)-.5);
                float contour=1-smoothstep(.01,.036,contourDistance);
                contour*=1-smoothstep(70,180,distanceToEye);
                float luminance=dot(scene,float3(.2126,.7152,.0722));
                float3 relief=lerp(scene,luminance*float3(.47,.86,.96),.63);
                relief*=.79+.15*noise+.06*Grain(floor(pos));
                relief+=float3(.034,.098,.108)*contour;
                float edge=1-smoothstep(.0,.065,abs(frontier-.025));
                relief+=float3(.095,.153,.143)*edge;
                return half4(lerp(relief,full.rgb,smoothstep(-.04,.21,frontier)),full.a);
            }
            ENDHLSL
        }
    }
}
