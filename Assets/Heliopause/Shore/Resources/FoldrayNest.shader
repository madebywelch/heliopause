Shader "Heliopause/Foldray nest"
{
    // Stone, dry blades and pearls of FoldrayNest.cs in one mesh and one material.
    Properties
    {
        // Of the ground, see Weather.Rock.
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #define FOG_EXP2 1 // Weather.cs never switches the fog off
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        struct Corner { float3 p : POSITION; float3 n : NORMAL; float4 colour : COLOR; float2 kind : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Laid
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float3 local : TEXCOORD2;
            float3 rest : TEXCOORD3;
            float4 colour : TEXCOORD4; // alpha is how open to the sky
            float2 kind : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Laid Lay(Corner v)
        {
            Laid o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            o.p=TransformObjectToWorld(v.p);
            o.n=TransformObjectToWorldNormal(v.n);
            o.positionCS=TransformWorldToHClip(o.p);
            o.local=v.p;
            o.rest=v.n;
            o.colour=v.colour;
            o.kind=v.kind;
            return o;
        }
        half4 Depth(Laid i) : SV_Target { return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Lay
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../HideLight.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Micro); SAMPLER(sampler_Micro);

            half4 Frag(Laid i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 v=GetWorldSpaceNormalizeViewDir(i.p),n=SafeNormalize(i.n),up=TransformObjectToWorldDir(float3(0,1,0));
                float3 albedo=i.colour.rgb,wrap=0;
                float smoothness=.22,f0=.03;
                if(i.kind.x<.5)
                {
                    float3 rest=SafeNormalize(i.rest),w=rest*rest,q=i.local*2.6+.37;
                    w*=w; w/=dot(w,1);
                    float3 grain=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.zy).rgb*w.x
                        +SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.xz).rgb*w.y+SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.xy).rgb*w.z;
                    float2 nx=SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.zy).rg*2-1,ny=SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.xz).rg*2-1,
                        nz=SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.xy).rg*2-1;
                    float3 bump=float3(0,nx.yx)*w.x+float3(ny.x,0,ny.y)*w.y+float3(nz,0)*w.z;
                    rest=SafeNormalize(rest+.8*bump);
                    n=TransformObjectToWorldNormal(rest);
                    // As the boulders of this ground, see DuneRocks.shader.
                    float tone=dot(grain,1/3.)/.052;
                    albedo=float3(.150,.145,.140)*clamp(tone,.35,1.9);
                    // Lichen on what lies open, moss in the seams above it.
                    float patchy=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.local.xz*.9+.11).g/.052,open=saturate(rest.y*2.4-1.3)*i.colour.a;
                    albedo=lerp(albedo,float3(.33,.35,.29)*(.7+.3*tone),.75*open*smoothstep(1.25,1.7,patchy));
                    albedo=lerp(albedo,float3(.075,.095,.030)*(.6+.4*tone),.85*open*smoothstep(.85,.55,patchy));
                }
                else if(i.kind.x<1.5) { smoothness=.34; wrap=float3(.20,.16,.10); }
                else { smoothness=.60; f0=.036; wrap=float3(.42,.38,.32); }
                float2 screenUV=GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(screenUV,false);
                float open=i.colour.a*ao.indirectAmbientOcclusion;
                HideSurface surface=PrepareHide(albedo,n,v,smoothness,f0,wrap,0);
                float3 bounce=GroundBounce(up);
                float3 colour=albedo*HideAmbient(n,up,bounce)*open;
                colour+=HideMirror(reflect(-v,n),surface.roughness,bounce)*(f0+.25*Pow4(1-surface.nv)*smoothness)*open;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p));
                colour+=HideLight(sun,surface,n,v)*lerp(1,ao.directAmbientOcclusion,.8);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=screenUV;
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1));
                        colour+=HideLight(lamp,surface,n,v);
                    LIGHT_LOOP_END
                #endif
                if(_MarineFog.w<=0) return half4(colour,1);
                float d=distance(_WorldSpaceCameraPos,i.p),extinction=d*_MarineFog.w*.71;
                float3 lit=BlendDistanceFogColorFromEyeDepth(colour,d*.71,unity_FogColor.rgb);
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Shadow
            #pragma fragment Depth
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection,_LightPosition;
            Laid Shadow(Corner v)
            {
                Laid o=Lay(v);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 way=SafeNormalize(_LightPosition-o.p);
                #else
                    float3 way=_LightDirection;
                #endif
                o.positionCS=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,o.n,way)));
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Lay
            #pragma fragment Depth
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Lay
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Laid i) : SV_Target { return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}
