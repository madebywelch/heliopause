Shader "Heliopause/Dune skin"
{
    // Sand within a hundred metres of the eye, on a grid four times finer than the
    // contact mesh, so a brink keeps its line. DuneRocks.cs draws it and
    // Basalt.shader leaves the ground beneath it out.
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
        [HideInInspector] _DuneCuts ("Holes", 2D) = "black" {}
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
        #include "../ShipVolume.hlsl"
        #include "../ContactSurface.hlsl"
        float _SkinQuads;
        // One texel for every corner: metres from the four-metre bed to the finer
        // ground of a hole, and how far the ground has been moved there, plus a
        // thousand at each corner of a square that has been dug open.
        TEXTURE2D(_DuneCuts);
        float _DuneCut; // 1 while any of this ground has been moved

        float2 Cut(int2 at) { return LOAD_TEXTURE2D(_DuneCuts,clamp(at,0,(int)_SkinQuads)).rg; }
        float Shift(int2 at) { float moved = Cut(at).g; return moved>500 ? moved-1000 : moved; }

        // The volume draws a square that somebody has opened. A quad of this grid
        // belongs to one if all of its corners do.
        void ClipDug(float2 xz)
        {
            [branch] if (_DuneCut>0)
            {
                int2 at = (int2)floor(((xz-_DuneSkin.xy)/_DuneSkin.z+1)*.5*_SkinQuads);
                clip(500-min(min(Cut(at).g,Cut(at+int2(1,0)).g),min(Cut(at+int2(0,1)).g,Cut(at+1).g)));
            }
        }

        // The slope that the move has added comes back as well, whether the
        // four-metre bed is bent here, and whether this is a hole in dry ground.
        float3 SkinPoint(uint id, out float4 turned)
        {
            uint wide = (uint)_SkinQuads+1;
            int2 at = int2(id%wide,id/wide);
            float2 xz = _DuneSkin.xy+(at*(2/_SkinQuads)-1)*_DuneSkin.z, cut = 0;
            float moved = 0;
            turned = 0;
            [branch] if (_DuneCut>0)
            {
                cut = Cut(at);
                moved = Shift(at);
                turned.z = saturate(50*(abs(cut.x)+abs(moved)));
                turned.xy = .5*float2(Shift(at+int2(1,0))-Shift(at-int2(1,0)),Shift(at+int2(0,1))-Shift(at-int2(0,1)));
            }
            float height = SkinHeight(xz,cut);
            turned.w = moved!=0 && height-moved>-_SurfDomain.x ? 1 : 0;
            return float3(xz.x,height,xz.y);
        }
        float3 SkinPoint(uint id) { float4 ignored; return SkinPoint(id,ignored); }

        // The maps still have the slope of the whole dune. A hole adds its own.
        float3 SkinNormal(float2 at, float4 turned, out float moved)
        {
            float2 dx = ddx(at), dy = ddy(at), slope = SeaBed(at).yz;
            moved = smoothstep(.02,.12,dot(turned.xy,turned.xy)*4);
            // A bent bed shows its triangles, also beside the hole.
            [branch] if (turned.z>0) slope = lerp(slope,ReadDunes(at,dx,dy).slope+turned.xy,turned.z);
            return normalize(float3(-slope.x,1,-slope.y));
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
                float4 turned : TEXCOORD2;
            };

            Vertex Vert(uint id : SV_VertexID)
            {
                Vertex o;
                o.local = SkinPoint(id,o.turned);
                o.p = mul(_DuneFrame,float4(o.local,1)).xyz;
                o.clip = TransformWorldToHClip(o.p);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipHull(i.p);
                ClipDug(i.local.xz);
                float dist = distance(_WorldSpaceCameraPos,i.p);
                // The sand sea runs on under the real one, which has to cover it here
                // as it covers the ground in Basalt.shader.
                ClipContact(i.local.xz,i.local.y,dist,i.turned.w);
                SandScene scene = (SandScene)0;
                scene.view = DuneDirection(GetWorldSpaceNormalizeViewDir(i.p));
                scene.sun = DuneDirection(_MainLightPosition.xyz);
                scene.dist = dist;
                scene.height = i.local.y;
                float2 at = i.local.xz;
                float moved;
                float3 bed = SkinNormal(at,i.turned,moved);
                scene.tread = FindImpression(at,bed,scene.view,scene.sun,dist);
                at += scene.tread.slide;
                scene.normal = bed;
                float2 dx = ddx(at), dy = ddy(at), screenUV = GetNormalizedScreenSpaceUV(i.clip);
                scene.shadow = GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1)).shadowAttenuation*CloudBeam(i.p);
                scene.ao = GetScreenSpaceAmbientOcclusion(screenUV,false).indirectAmbientOcclusion;
                DuneSample dune = ReadDunes(at,dx,dy);
                scene.scar = ExcavatedStone(float3(at.x,i.local.y,at.y),dist/max(1,_ScreenParams.y),1-dune.cover,false,dune.cover);
                scene.form = max(scene.scar.a,moved);
                return half4(DigLight(DuneSurface(dune,at,dx,dy,scene,i.p,normalize(float3(-dune.slope.x,1,-dune.slope.y)),screenUV),i.p,dist),1);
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

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float2 at : TEXCOORD1;
            };

            Vertex Vert(uint id : SV_VertexID)
            {
                Vertex o;
                float3 up = mul((float3x3)_DuneFrame,float3(0,1,0));
                float3 local = SkinPoint(id);
                o.at = local.xz;
                o.p = mul(_DuneFrame,float4(local,1)).xyz;
                o.clip = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,up,_LightDirection)));
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipHull(i.p);
                ClipDug(i.at);
                return 0;
            }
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
                float3 local : TEXCOORD0;
                float3 p : TEXCOORD1;
                float4 turned : TEXCOORD2;
            };

            Vertex Vert(uint id : SV_VertexID)
            {
                Vertex o;
                o.local = SkinPoint(id,o.turned);
                o.p = mul(_DuneFrame,float4(o.local,1)).xyz;
                o.clip = TransformWorldToHClip(o.p);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipHull(i.p);
                ClipDug(i.local.xz);
                ClipContact(i.local.xz,i.local.y,distance(_WorldSpaceCameraPos,i.p),i.turned.w);
                float moved;
                return half4(PackNormalWSToTexture(mul((float3x3)_DuneFrame,SkinNormal(i.local.xz,i.turned,moved))),0);
            }
            ENDHLSL
        }
    }
}
