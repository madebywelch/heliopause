Shader "Heliopause/Scan windows"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_Pane);
            SAMPLER(sampler_Pane);
            float4 _PaneScale, _QuestCard, _OreIcon, _OreCaption;
            half _Exterior;
            struct Pixel { float4 position : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Pixel Vert(float3 vertex : POSITION,half4 color : COLOR)
            {
                Pixel o;
                o.position=TransformObjectToHClip(vertex);
                o.color=half4(SRGBToLinear(color.rgb),color.a);
                // Logical HUD pixels start at the top, render texture UVs below.
                o.uv=float2(vertex.x*_PaneScale.x,1-vertex.y*_PaneScale.y);
                return o;
            }
            bool InsideRect(float2 p, float4 bounds)
            {
                return all(p >= bounds.xy) && all(p < bounds.zw);
            }
            half4 Frag(Pixel i) : SV_Target
            {
                // Mask the fill, soft rim, wave and leaders in the same HUD coordinates.
                float2 hudPosition=float2(i.uv.x,1-i.uv.y)/_PaneScale.xy;
                if (InsideRect(hudPosition, _QuestCard) || InsideRect(hudPosition, _OreIcon) ||
                    InsideRect(hudPosition, _OreCaption)) discard;
                // A quarter texel each way leaves an isolated opening at
                // .75*.75 coverage. A straight pane edge still gets .75.
                half a=SAMPLE_TEXTURE2D(_Pane,sampler_Pane,i.uv-_PaneScale.zw).r;
                half b=SAMPLE_TEXTURE2D(_Pane,sampler_Pane,i.uv+_PaneScale.zw).r;
                clip((_Exterior ? 1-max(a,b) : min(a,b))-.7);
                return i.color;
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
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
            half4 Frag() : SV_Target { return half4(1,0,0,1); }
            ENDHLSL
        }
    }
}
