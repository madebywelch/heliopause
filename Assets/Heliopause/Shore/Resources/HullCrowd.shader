Shader "Heliopause/Hull crowd"
{
    // Other players' hulls from afar, drawn as HullSurface.shader draws one. A mesh
    // holds every finish but the glass, and a table takes the place of the materials.
    Properties
    {
        _BaseMap("Picture round the hull",2D)="white" {}
        [NoScaleOffset] _MakeMap("Roughness, height and bare metal",2D)="grey" {}
        _Engines("Starboard engine pair",Vector)=(3.66,1.45,-13.47,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="ComplexLit" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/HullCrowd.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _Engines;
        CBUFFER_END
        float4 _HullFinish[7*24]; // HullCrowd.Row writes it

        struct Attributes
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            float4 tag : TEXCOORD0;
            uint id : SV_InstanceID;
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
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
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #define GetMeshRenderingLayer() 1u
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            // The names that HullSurface.hlsl knows from its material.
            static float4 _BaseColor, _Tint, _EmissionColor;
            static float _Metallic, _Smoothness, _Grain, _Pitch, _Relief, _Wear, _Soil, _Deck, _Oil, _Shelter;
            static float _ClearCoatMask, _ClearCoatSmoothness, _Plating, _Field, _Veneer, _Turn;
            static const float _Handled=0, _Eroded=0;
            static const float4 _Scour=0, _ScourDust=0;
            static float4 hullTurn;
            void Look(uint finish,uint powered)
            {
                uint row=7*finish;
                float4 a=_HullFinish[row], b=_HullFinish[row+1], c=_HullFinish[row+2], d=_HullFinish[row+3],
                    e=_HullFinish[row+4], f=_HullFinish[row+5];
                _BaseColor=float4(a.rgb,1); _Metallic=a.a;
                _Tint=float4(b.rgb,1); _Smoothness=b.a;
                _Grain=c.x; _Pitch=c.y; _Relief=c.z; _Wear=c.w;
                _Soil=d.x; _Deck=d.y; _Oil=d.z; _Shelter=d.w;
                _ClearCoatMask=e.x; _ClearCoatSmoothness=e.y; _Plating=e.z; _Field=e.w;
                _EmissionColor=float4(f.rgb,1); _Veneer=f.a;
                float4 last=_HullFinish[row+6];
                _Turn=last.x;
                uint lamp=(uint)last.y;
                if(lamp!=0 && (lamp&powered)==0) _EmissionColor.rgb=0;
            }
            #define HULL_TABLE 1
            #include "../../Shaders/HullSurface.hlsl"
            // Snow lies by the axes of the hull, which no matrix knows here.
            float3 HullBack(float3 v) { return HullTurn(float4(-hullTurn.xyz,hullTurn.w),v); }
            #define TransformWorldToObjectNormal(v) HullBack(v)
            #define TransformWorldToObjectDir(v) HullBack(v)
            #define TransformObjectToWorldNormal(v) HullTurn(hullTurn,v)
            #include "../../Shaders/Snow.hlsl"
            #undef TransformWorldToObjectNormal
            #undef TransformWorldToObjectDir
            #undef TransformObjectToWorldNormal
            #include "../WetHull.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                nointerpolation float4 turn : TEXCOORD3;
                nointerpolation float batch : TEXCOORD4;
                nointerpolation uint3 finish : TEXCOORD5; // and snow, powered switches
            };

            Varyings Vert(Attributes v)
            {
                HullStand at=HullPose(v.tag,v.id);
                Varyings o;
                o.world=HullWorld(at,v.position);
                o.clip=TransformWorldToHClip(o.world);
                o.local=v.position;
                o.normal=v.normal;
                o.turn=at.turn;
                o.batch=v.tag.x;
                o.finish=uint3((uint)(v.tag.y*255+.5),at.snow,at.powered);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                Look(i.finish.x,i.finish.z);
                hullTurn=i.turn;
                float2 screen=GetNormalizedScreenSpaceUV(i.clip);
                half open=1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                open=SampleAmbientOcclusion(screen);
                #endif
                float3 normal=normalize(i.normal), face=HullTurn(i.turn,normal);
                half room=_Shelter;
                bool behind=dot(face,GetWorldSpaceNormalizeViewDir(i.world))<-.12;
                bool sheltered=behind || room>.05;
                SurfaceData s=Finish(i.local,normal,i.batch.xx,open,(Wear)0,0,sheltered);
                float wetness=0;
                // WetHull takes screen derivatives, before any per-pixel selection.
                [branch] if(_Field>0)
                {
                    SurfaceData wet=s;
                    wetness=WetHull(i.world,wet);
                    if(!sheltered) s=wet;
                }
                InputData d=(InputData)0;
                d.positionWS=i.world;
                d.positionCS=i.clip;
                d.normalWS=HullTurn(i.turn,s.normalTS);
                SnowOnHull(i.finish.y,i.world,i.local,face,sheltered,wetness,s,d.normalWS);
                d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world);
                d.shadowCoord=TransformWorldToShadowCoord(i.world,false);
                d.normalizedScreenSpaceUV=screen;
                d.preExposureMultiplier=GetPreExposureMultiplier();
                d.shadowMask=1;
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                d.bakedGI=SampleScreenSpaceGI(i.clip.xy,GetInvPreExposureMultiplier());
                #else
                d.bakedGI=max(0,EvaluateAmbientProbe(d.normalWS))*(1-room);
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
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            float4 Vert(Attributes v) : SV_POSITION
            {
                HullStand at=HullPose(v.tag,v.id);
                float3 world=HullWorld(at,v.position);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight=normalize(_LightPosition-world);
                #else
                float3 toLight=_LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world,HullTurn(at.turn,v.normal),toLight)));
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
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(Attributes v) : SV_POSITION { return TransformWorldToHClip(HullWorld(HullPose(v.tag,v.id),v.position)); }
            half Frag(float4 clip : SV_POSITION) : SV_Target { return clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                half3 normal : TEXCOORD0;
                nointerpolation uint finish : TEXCOORD1;
            };

            Varyings Vert(Attributes v)
            {
                HullStand at=HullPose(v.tag,v.id);
                Varyings o;
                o.clip=TransformWorldToHClip(HullWorld(at,v.position));
                o.normal=HullTurn(at.turn,v.normal);
                o.finish=(uint)(v.tag.y*255+.5);
                return o;
            }

            void Frag(Varyings i,out half4 normal : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                ,out uint layers : SV_Target1
            #endif
            )
            {
                normal=half4(PackNormalWSToTexture(normalize(i.normal)),0);
                #if defined(_WRITE_SMOOTHNESS)
                float4 coat=_HullFinish[7*i.finish+4];
                normal.a=lerp(_HullFinish[7*i.finish+1].a,coat.y,coat.x);
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                layers=EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
