Shader "Heliopause/Reeded glass"
{
    // The pane of an inner door. It shows the room behind it as that room is
    // drawn, bent by the reeds of the mesh and blurred by the frosted core, so
    // it goes dark with the lamps there and somebody walking past is a shape.
    Properties { _Tint ("Glass", Color) = (.6,.8,.8,1) }
    SubShader
    {
        // After everything solid and before the windows. Below 2900 it counts as a wall.
        Tags { "Queue"="Transparent-110" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Back ZWrite On Blend One Zero
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURECUBE(_CabinRadiance); SAMPLER(sampler_CabinRadiance);
            float4 _CabinMin, _CabinMax, _CabinProbe;
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
            CBUFFER_END

            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

            Varyings Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Varyings o;
                o.world=TransformObjectToWorld(p);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(n);
                return o;
            }

            static const int Taps=24;

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n=normalize(i.normal), ray=normalize(i.world-_WorldSpaceCameraPos);
                // The door stands across the ship: its reeds run up, its face looks fore and aft.
                float3 up=TransformObjectToWorldDir(float3(0,1,0)), across=TransformObjectToWorldDir(float3(1,0,0));
                float3 away=TransformObjectToWorldDir(float3(0,0,1));
                away*=dot(ray,away)<0 ? -1 : 1;

                // Each reed is a lens. It throws the view to the side by its slope.
                float3 seen=i.world+ray*.7-across*(dot(n,across)*.55);
                float turn=6.283185*InterleavedGradientNoise(i.pos.xy,0);
                half3 sum=0;
                float weight=0;
                [loop] for(int k=0;k<Taps;k++)
                {
                    float r=sqrt((k+.5)/Taps), a=turn+k*2.399963;
                    float3 p=seen+(across*cos(a)*.15+up*sin(a)*.13)*r;
                    float4 clip=TransformWorldToHClip(p);
                    float2 uv=clip.xy/clip.w*.5+.5;
                    #if UNITY_UV_STARTS_AT_TOP
                    uv.y=1-uv.y;
                    #endif
                    uv=clamp(uv,.002,.998);
                    // A hand, the frame or the wall on this side is not behind the pane.
                    float depth=LoadSceneDepth(uint2(uv*_CameraDepthTexture_TexelSize.zw));
                    #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                    #endif
                    float behind=dot(ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP)-i.world,away);
                    float w=smoothstep(.02,.06,behind);
                    // One bright lamp may not sparkle through a handful of taps.
                    float2 at=ClampAndScaleUVForBilinear(UnityStereoTransformScreenSpaceTex(uv),_CameraOpaqueTexture_TexelSize.xy);
                    sum+=min(SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture,sampler_CameraOpaqueTexture,at,0).rgb,4)*w;
                    weight+=w;
                }
                half3 light=weight>0 ? sum/weight*saturate(weight/3) : 0;

                // What the lamps on this side leave on the glass.
                half facing=saturate(dot(-ray,n));
                half3 gloss=0, body=0;
                if(_CabinProbe.w>0)
                {
                    float3 at=clamp(i.world,_CabinMin.xyz,_CabinMax.xyz);
                    float3 mirror=BoxProjectedCubemapDirection(reflect(ray,n),at,_CabinProbe,_CabinMin,_CabinMax);
                    gloss=SAMPLE_TEXTURECUBE_LOD(_CabinRadiance,sampler_CabinRadiance,mirror,2).rgb;
                    body=SAMPLE_TEXTURECUBE_LOD(_CabinRadiance,sampler_CabinRadiance,-away,5).rgb;
                }
                half3 glints=0;
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData=(InputData)0;
                inputData.positionWS=i.world;
                inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.pos);
                uint count=GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light lamp=GetAdditionalLight(lightIndex,i.world,half4(1,1,1,1));
                    half3 half_=normalize(lamp.direction-ray);
                    half spark=pow(saturate(dot(n,half_)),180)*step(0,dot(n,lamp.direction));
                    glints+=lamp.color*(min(lamp.distanceAttenuation,4)*lamp.shadowAttenuation*spark);
                LIGHT_LOOP_END
                #endif
                half fresnel=.04+.96*pow(1-facing,5);
                // The frosted core scatters room light along each reed. The frame
                // shades both ends of the 1.82 m pane (height above Swift's deck).
                float height=abs(TransformWorldToObject(i.world).y-1.069);
                half spread=lerp(.28,1,1-smoothstep(.05,.91,height));
                half ridge=saturate(1-3*abs(dot(n,across)));
                half room=Luminance(body);
                half scatter=room/(room+.055)*spread*(.55+.85*ridge);
                half3 core=light*.22+scatter;
                half3 color=core*_Tint.rgb*(1-fresnel)+gloss*fresnel+min(glints*.35,2);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
