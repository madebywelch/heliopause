Shader "Heliopause/Maker haze"
{
    // Hot air over the mouth of a furnace. It only bends what lies behind it.
    Properties { _Heat("Heat",Range(0,1))=0 }
    SubShader
    {
        Tags { "Queue"="Transparent-30" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Heat;
            CBUFFER_END
            struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float depth : TEXCOORD1; };

            // A standing sheet that turns to the eye. Its foot is the origin.
            Varyings Vert(float3 position : POSITION)
            {
                Varyings o;
                float3 foot=TransformObjectToWorld(float3(0,0,0)), up=TransformObjectToWorldDir(float3(0,1,0));
                float3 side=normalize(cross(up,_WorldSpaceCameraPos-foot)+1e-5);
                float3 world=foot+side*position.x+up*position.y;
                o.clip=TransformWorldToHClip(world);
                o.uv=position.xy;
                o.depth=-TransformWorldToView(world).z;
                return o;
            }

            float Hash(float2 p) { float3 q=frac(p.xyx*.1031); q+=dot(q,q.yzx+33.33); return frac((q.x+q.y)*q.z); }
            float Noise(float2 x)
            {
                float2 i=floor(x), w=x-i;
                w=w*w*(3-2*w);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),w.x),lerp(Hash(i+float2(0,1)),Hash(i+1),w.x),w.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p=i.uv, screen=GetNormalizedScreenSpaceUV(i.clip);
                float rise=_Time.y*.55;
                float a=Noise(float2(p.x*15,p.y*7-rise*7))+.5*Noise(float2(p.x*34+9,p.y*15-rise*17));
                float b=Noise(float2(p.x*15+31,p.y*7-rise*7.6))+.5*Noise(float2(p.x*34+57,p.y*15-rise*18));
                float wide=.16+.10*p.y;
                float seen=_Heat*smoothstep(wide,wide*.35,abs(p.x))*smoothstep(0,.07,p.y)*smoothstep(.85,.2,p.y);
                float2 bend=(float2(a,b)-.75)*seen*.013/max(.4,i.depth);
                bend.x*=_ScreenParams.y/_ScreenParams.x;
                // What stands in front of the hot air must not smear into it.
                float behind=LinearEyeDepth(SampleSceneDepth(screen+bend),_ZBufferParams);
                if(behind<i.depth) bend=0;
                return half4(SampleSceneColor(screen+bend),saturate(seen*4));
            }
            ENDHLSL
        }
    }
}
