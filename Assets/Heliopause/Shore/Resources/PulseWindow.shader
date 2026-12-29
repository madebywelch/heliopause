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
            float4 _PaneScale;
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
            half4 Frag(Pixel i) : SV_Target
            {
                // A quarter texel each way leaves an isolated opening at
                // .75*.75 coverage. A straight pane edge still gets .75.
                half a=SAMPLE_TEXTURE2D(_Pane,sampler_Pane,i.uv-_PaneScale.zw).r;
                half b=SAMPLE_TEXTURE2D(_Pane,sampler_Pane,i.uv+_PaneScale.zw).r;
                clip(min(a,b)-.7);
                return i.color;
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float3 vertex : POSITION) : SV_POSITION { return TransformObjectToHClip(vertex); }
            half4 Frag() : SV_Target { return half4(1,0,0,1); }
            ENDHLSL
        }
    }
}
