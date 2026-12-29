Shader "Heliopause/LifeStackIce"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        struct Shaft { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };
        Shaft Vert(float3 p : POSITION, float3 n : NORMAL)
        {
            Shaft o;
            o.world = TransformObjectToWorld(p);
            o.pos = TransformWorldToHClip(o.world);
            // Highland.shader holds its depth just inside the far clip. Follow
            // the same rule, or ranges far behind a shaft are drawn over it.
            float edge = UNITY_NEAR_CLIP_VALUE*.2*_ProjectionParams.y/(1-_ProjectionParams.y/_ProjectionParams.z);
            o.pos.z = max(o.pos.z,edge);
            o.normal = TransformObjectToWorldNormal(n);
            return o;
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma fragment Shade
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"

            half4 Shade(Shaft i) : SV_Target
            {
                float3 sight = i.world-_WorldSpaceCameraPos;
                float dist = length(sight), eye = max(.03,_WaterPlane.w+AirTangent(_WorldSpaceCameraPos).y);
                float3 ray = AirTangent(sight)/dist, n = SafeNormalize(i.normal);
                // The snow and the blue folds of the near towers, merged.
                float3 color = float3(.82,.90,.96)*(SampleSH(n)+_MainLightColor.rgb*saturate(dot(n,_MainLightPosition.xyz)));
                // The air of the ranges behind it, as in Highland.shader.
                float height = max(0,eye+ray.y*dist), rise = max(.001,abs(eye-height)/160);
                float mean = exp(-min(eye,height)/160)*(1-exp(-rise))/rise;
                float extinction = dist*_MarineFog.w;
                float fog = 1-exp(-min(36,extinction*extinction/(1+.6*extinction))*mean);
                color = lerp(color,HazeRadiance(PlanetVector(ray)),fog);
                return half4(ExteriorAir(color,i.world,dist,fog,1),1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma fragment Depth
            half4 Depth(Shaft i) : SV_Target { return i.pos.z; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Shaft i) : SV_Target { return half4(PackNormalWSToTexture(SafeNormalize(i.normal)),0); }
            ENDHLSL
        }
    }
}
