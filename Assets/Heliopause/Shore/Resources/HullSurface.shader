Shader "Heliopause/Hull surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Figured veneer",2D)="white" {}
        [MainColor] _BaseColor("Finish",Color)=(1,1,1,1)
        _Tint("Raised fibre",Color)=(1,1,1,1)
        [HDR] _EmissionColor("Heat",Color)=(0,0,0,0)
        _Metallic("Metallic",Range(0,1))=0
        _Smoothness("Smoothness",Range(0,1))=.5
        _ClearCoatMask("Coat",Range(0,1))=0
        _ClearCoatSmoothness("Coat smoothness",Range(0,1))=.88
        _Grain("Relief slice",Float)=0
        _Pitch("Relief repeats per metre",Float)=2.2
        _Relief("Relief slope",Float)=.05
        _Turn("Grain runs vertically",Float)=0
        _Veneer("Mapped figure",Float)=0
        _Wear("Bare edges",Range(0,1))=0
        _Soil("Soiling",Range(0,1))=0
        _Plating("Exterior plating",Range(0,1))=0
        _Field("Weather exposure",Range(0,1))=0
        _Deck("Foot traffic",Range(0,1))=0
        _Shelter("Closed room, negative for loose cargo",Range(-1,1))=0
        _Shift("Pattern offset",Vector)=(0,0,0,0)
        _Engines("Starboard engine pair",Vector)=(3.66,1.45,-13.47,0)
        _Eroded("Paint lost to acid and heat",Range(0,1))=0
        _Cull("Cull",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="ComplexLit" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // One layout for every pass keeps the SRP batcher and resident drawer.
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor, _Tint, _EmissionColor;
        float4 _Shift, _Engines;
        half _Metallic, _Smoothness, _ClearCoatMask, _ClearCoatSmoothness;
        half _Grain, _Pitch, _Relief, _Turn, _Veneer;
        half _Wear, _Soil, _Plating, _Field, _Deck, _Shelter, _Eroded;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_local _ _CRUMPLED
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/HullSurface.hlsl"

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                #ifdef _CRUMPLED
                half4 wear : TEXCOORD1;
                float3 rest : TEXCOORD2;
                half4 way : TEXCOORD3;
                half4 dust : TEXCOORD4;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float2 uv : TEXCOORD3;
                #ifdef _CRUMPLED
                half4 wear : TEXCOORD4;
                half3 way : TEXCOORD5;
                half3 dust : TEXCOORD6;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Cases and the trike travel. Shade them only inside the hold,
            // which stays fixed because the world moves around the ship.
            half Room(float3 world)
            {
                if(_Shelter>=0) return _Shelter;
                float3 inside=saturate((float3(2.3,1.5,4.2)-abs(world-float3(0,1.33,-13.4)))*5);
                return -_Shelter*min(inside.x,min(inside.y,inside.z));
            }

            Varyings Vert(Attributes v)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.world=TransformObjectToWorld(v.position);
                o.clip=TransformWorldToHClip(o.world);
                o.local=v.position;
                o.normal=v.normal;
                o.uv=v.uv;
                #ifdef _CRUMPLED
                // Joints, scratches and grain stay on the metal as it folds.
                o.local=v.rest;
                o.wear=v.wear;
                o.way=v.way.xyz*2-1;
                o.dust=v.dust.rgb;
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 screen=GetNormalizedScreenSpaceUV(i.clip);
                half open=1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                open=SampleAmbientOcclusion(screen);
                #endif
                float3 normal=normalize(i.normal);
                #ifdef _CRUMPLED
                // Where plates are missing, the opposite side shows its inside.
                bool within=dot(TransformObjectToWorldNormal(normal),GetWorldSpaceNormalizeViewDir(i.world))<-.15;
                if(within) { normal=-normal; i.wear.yw=0; }
                Wear wear;
                wear.crush=i.wear.x; wear.scrape=i.wear.y; wear.eaten=i.wear.z; wear.soil=i.wear.w;
                wear.way=i.way;
                wear.dust=i.dust;
                #else
                Wear wear=(Wear)0;
                #endif
                SurfaceData s=Finish(i.local+_Shift.xyz,normal,i.uv,open,wear);
                #ifdef _CRUMPLED
                if(within)
                {
                    // Anticorrosive primer, as on the frames.
                    s.albedo=half3(.10,.118,.056)*(.75+.5*dot(s.albedo,.333));
                    s.metallic=s.clearCoatMask=0;
                    s.smoothness=.3;
                }
                #endif

                InputData d=(InputData)0;
                d.positionWS=i.world;
                d.positionCS=i.clip;
                d.normalWS=TransformObjectToWorldNormal(s.normalTS);
                d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world);
                d.shadowCoord=TransformWorldToShadowCoord(i.world,false);
                d.normalizedScreenSpaceUV=screen;
                d.preExposureMultiplier=GetPreExposureMultiplier();
                d.shadowMask=1;
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                d.bakedGI=SampleScreenSpaceGI(i.clip.xy,GetInvPreExposureMultiplier());
                #else
                // The probe volume in the scene was baked for another hull.
                // Rooms take a share of the open sky instead.
                d.bakedGI=max(0,EvaluateAmbientProbe(d.normalWS))*(1-Room(i.world));
                #endif
                half4 color=UniversalFragmentPBR(d,s,false,true,false,_ClearCoatMask>0,true,false,true);
                color.rgb=ClampExposed(d.preExposureMultiplier*BlendDistanceFog(color.rgb,i.clip));
                return half4(color.rgb,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world=TransformObjectToWorld(v.position);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight=normalize(_LightPosition-world);
                #else
                float3 toLight=_LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(
                    ApplyShadowBias(world,TransformObjectToWorldNormal(v.normal),toLight)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return TransformObjectToHClip(v.position);
            }

            half Frag(float4 clip : SV_POSITION) : SV_Target { return clip.z; }
            ENDHLSL
        }

        // The geometric normal keeps occlusion steady. Smoothness goes to
        // alpha for the screen-space reflections, as in URP Lit.
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_local _ _CRUMPLED
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                #ifdef _CRUMPLED
                half4 wear : TEXCOORD1;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 clip : SV_POSITION;
                half3 normal : TEXCOORD0;
                #ifdef _CRUMPLED
                half dull : TEXCOORD1;
                float3 world : TEXCOORD2;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.clip=TransformObjectToHClip(v.position);
                o.normal=TransformObjectToWorldNormal(v.normal);
                #ifdef _CRUMPLED
                o.dull=max(max(v.wear.x,v.wear.y),max(v.wear.z,v.wear.w));
                o.world=TransformObjectToWorld(v.position);
                #endif
                return o;
            }

            void Frag(Varyings i,out half4 normal : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                ,out uint layers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #ifdef _CRUMPLED
                if(dot(normalize(i.normal),GetWorldSpaceNormalizeViewDir(i.world))<-.15) i.normal=-i.normal;
                #endif
                normal=half4(PackNormalWSToTexture(normalize(i.normal)),0);
                #if defined(_WRITE_SMOOTHNESS)
                normal.a=lerp(_Smoothness,_ClearCoatSmoothness,_ClearCoatMask);
                #ifdef _CRUMPLED
                normal.a*=1-saturate(1.6*i.dull); // creased metal mirrors nothing
                #endif
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                layers=EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
