Shader "Heliopause/Dune skin"
{
    // Sand within a hundred metres of the eye, on a grid four times finer than the
    // contact mesh, so a brink keeps its line. DuneRocks.cs draws it and
    // Basalt.shader leaves the ground beneath it out.
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../ShoreReflection.hlsl"
        #include "../SeaState.hlsl"
        #include "../../Shaders/CloudShadow.hlsl"
        #include "../Regional.hlsl"
        #include "../SandPass.hlsl"
        float _SkinQuads;

        float3 SkinPoint(uint id)
        {
            uint wide = (uint)_SkinQuads+1;
            float2 at = float2(id%wide,id/wide);
            float2 xz = _DuneSkin.xy+(at*(2/_SkinQuads)-1)*_DuneSkin.z;
            return float3(xz.x,SkinHeight(xz),xz.y);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 local : TEXCOORD1;
            };

            Vertex Vert(uint id : SV_VertexID)
            {
                Vertex o;
                o.local = SkinPoint(id);
                o.p = mul(_DuneFrame,float4(o.local,1)).xyz;
                o.clip = TransformWorldToHClip(o.p);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float dist = distance(_WorldSpaceCameraPos,i.p);
                SandScene scene = (SandScene)0;
                scene.view = DuneDirection(GetWorldSpaceNormalizeViewDir(i.p));
                scene.sun = DuneDirection(_MainLightPosition.xyz);
                scene.dist = dist;
                scene.height = i.local.y;
                float2 at = i.local.xz;
                float3 bed = normalize(float3(-SeaBed(at).yz,1).xzy);
                scene.tread = FindImpression(at,bed,scene.view,scene.sun,dist);
                at += scene.tread.slide;
                scene.scar = ExcavatedStone(at,dist/max(1,_ScreenParams.y));
                scene.normal = bed;
                scene.form = scene.scar.a;
                float2 dx = ddx(at), dy = ddy(at), screenUV = GetNormalizedScreenSpaceUV(i.clip);
                scene.shadow = GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1)).shadowAttenuation*CloudBeam(i.p);
                scene.ao = GetScreenSpaceAmbientOcclusion(screenUV,false).indirectAmbientOcclusion;
                DuneSample dune = ReadDunes(at,dx,dy);
                return half4(DuneSurface(dune,at,dx,dy,scene,i.p,normalize(float3(-dune.slope.x,1,-dune.slope.y)),screenUV),1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;

            float4 Vert(uint id : SV_VertexID) : SV_POSITION
            {
                float3 local = SkinPoint(id), up = mul((float3x3)_DuneFrame,float3(0,1,0));
                float3 p = mul(_DuneFrame,float4(local,1)).xyz;
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,up,_LightDirection)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float2 at : TEXCOORD0;
            };

            Vertex Vert(uint id : SV_VertexID)
            {
                Vertex o;
                float3 local = SkinPoint(id);
                o.at = local.xz;
                o.clip = TransformWorldToHClip(mul(_DuneFrame,float4(local,1)).xyz);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 up = normalize(float3(-SeaBed(i.at).yz,1).xzy);
                return half4(PackNormalWSToTexture(mul((float3x3)_DuneFrame,up)),0);
            }
            ENDHLSL
        }
    }
}
