Shader "Heliopause/Burrow"
{
    // The mouth of a burrow and the earth thrown out of it, laid on the floor by
    // ColonyField.cs. The spoil breaks up into crumbs where it meets the turf.
    Properties { _Soil ("Fresh earth, linear", Vector) = (.12,.085,.058,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Soil;
        CBUFFER_END
        struct Earth { float3 p : POSITION; float3 n : NORMAL; half4 part : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Crumb { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; float3 n : TEXCOORD1; float3 local : TEXCOORD2; float2 part : TEXCOORD3; };

        Crumb Lay(Earth v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Crumb o;
            o.p=TransformObjectToWorld(v.p);
            o.n=TransformObjectToWorldNormal(v.n);
            o.positionCS=TransformWorldToHClip(o.p);
            // Each mound has its own crumbs.
            float3 at=TransformObjectToWorld(float3(0,0,0));
            o.local=v.p+frac(at*.137)*3;
            o.part=v.part.rg;
            return o;
        }

        float Hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
        float Grain(float2 p)
        {
            float2 i=floor(p), f=frac(p);
            f=f*f*(3-2*f);
            return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
        }
        float Heap(float3 p) { return .34*Grain(p.xz*31)+.33*Grain(p.xz*96+5)+.33*Grain(p.xz*260+9); }
        // Single crumbs lie further out than the heap.
        void Scatter(Crumb i) { clip(.25*Heap(i.local)+.75*Grain(i.local.xz*210+3)-lerp(-.1,.93,smoothstep(0,.85,i.part.y))); }
        half4 Depth(Crumb i) : SV_Target { Scatter(i); return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Name "Burrow"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Lay
            #pragma fragment Shade
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../HideLight.hlsl"
            float _RainAmount;

            half4 Shade(Crumb i) : SV_Target
            {
                Scatter(i);
                float d=distance(_WorldSpaceCameraPos,i.p), heap=Heap(i.local), mouth=smoothstep(.2,.95,i.part.x);
                float3 n=SafeNormalize(i.n), up=TransformObjectToWorldDir(float3(0,1,0));
                float3 dx=ddx(i.p), dy=ddy(i.p);
                float rise=heap*.022*(1-smoothstep(6,25,d));
                float3 u=cross(dy,n), v=cross(n,dx);
                float det=dot(dx,u);
                n=SafeNormalize(n-(ddx(rise)*u+ddy(rise)*v)*sign(det)/max(1e-9,abs(det)));
                float3 view=GetWorldSpaceNormalizeViewDir(i.p);
                float wet=saturate(_RainAmount);
                float3 albedo=_Soil.rgb*(.55+.85*heap)*lerp(1,.62,wet);
                albedo=lerp(albedo,TurfPigment()*.7,.45*i.part.y);
                float open=1-.985*mouth;
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS),false);
                HideSurface surface=PrepareHide(albedo,n,view,lerp(.12,.5,wet),.03,0,0);
                float3 color=albedo*HideAmbient(n,up,GroundBounce(up))*open*(.55+.45*heap)*ao.indirectAmbientOcclusion;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                color+=HideLight(sun,surface,n,view)*open*open;
                if(_MarineFog.w<=0) return half4(color,1);
                float3 lit=BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction=d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Lay
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Lay
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Crumb i) : SV_Target { Scatter(i); return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}
