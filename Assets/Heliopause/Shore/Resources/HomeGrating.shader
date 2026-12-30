Shader "Heliopause/Home grating"
{
    // A steel floor from further off. Bars that are finer than a pixel beat against the
    // screen and draw arcs across the floor, so a plate as bright as the bars are together
    // fades in over them. It asks how large a pixel is on the floor and not how far the floor is,
    // so nothing jumps and every screen gets as much of the real steel as it can show.
    SubShader
    {
        Tags { "Queue"="Transparent-30" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #define FOG_EXP2 1 // As in HullSurface
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            float4 _HomeFinish[64];

            struct Attributes { float3 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 local : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.world=TransformObjectToWorld(v.position);
                o.clip=TransformWorldToHClip(o.world);
                o.local=v.position.xz;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                // The bars of HomeSteel, near level: how far apart, how wide and how tall.
                const float pitch=.0784, wide=.0188, tall=.0298;
                float pixel=length(float2(ddx(i.local.y),ddy(i.local.y)))/pitch;
                float fade=smoothstep(.10,.30,pixel);
                clip(fade-.004);
                float3 view=GetWorldSpaceNormalizeViewDir(i.world), eye=TransformWorldToObjectDir(view);
                // At a slant the flank of each bar covers the gap behind it, and what is still open
                // shows the ground in the shade below.
                float gap=pitch-wide, flank=min(gap,tall*abs(eye.z)/max(.02,eye.y));
                float3 up=TransformObjectToWorldNormal(float3(0,1,0)), side=TransformObjectToWorldNormal(float3(0,0,eye.z<0?-1:1));

                SurfaceData s=(SurfaceData)0;
                s.albedo=_HomeFinish[4].rgb*.9;
                s.metallic=_HomeFinish[4].a*.9;
                s.smoothness=_HomeFinish[5].a-.1;
                s.occlusion=1;
                s.alpha=1;
                InputData d=(InputData)0;
                d.positionWS=i.world;
                d.positionCS=i.clip;
                d.normalWS=up;
                d.viewDirectionWS=view;
                d.shadowCoord=TransformWorldToShadowCoord(i.world,false);
                d.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clip);
                d.preExposureMultiplier=GetPreExposureMultiplier();
                d.shadowMask=1;
                d.bakedGI=max(0,EvaluateAmbientProbe(up));
                half3 sky=d.bakedGI, top=UniversalFragmentPBR(d,s,false,true,false,false,true,false,true).rgb;
                Light sun=GetMainLight(d.shadowCoord,i.world,1);
                BRDFData steel;
                InitializeBRDFData(s.albedo,s.metallic,0,s.smoothness,s.alpha,steel);
                // Rust, dust and the cross bars take a share of the glint.
                top=max(0,top-.35*LightingPhysicallyBased(steel,sun,up,view));
                d.normalWS=side;
                d.bakedGI=max(0,EvaluateAmbientProbe(side));
                half3 face=UniversalFragmentPBR(d,s,false,true,false,false,true,false,true).rgb;
                // The next bar keeps the sun from the lower part of it, and a part of the sky.
                float3 ray=TransformWorldToObjectDir(sun.direction);
                float seen=min(tall,gap*eye.y/max(.001,abs(eye.z))), lit=saturate(gap*max(0,ray.y)/max(.001,abs(ray.z))/max(.001,seen));
                half3 direct=LightingPhysicallyBased(steel,sun,side,view);
                face=.75*max(0,face-direct)+lit*direct;
                half3 color=(wide*top+flank*face+(gap-flank)*sky*half3(.08,.07,.055))/pitch;
                color=ClampExposed(d.preExposureMultiplier*BlendDistanceFog(color,i.clip));
                return half4(color,fade*.98);
            }
            ENDHLSL
        }
    }
}
