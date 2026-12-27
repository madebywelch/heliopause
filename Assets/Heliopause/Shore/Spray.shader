Shader "Heliopause/Spindrift"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "ShipVolume.hlsl"
            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float _SheetFlash;
            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 p : TEXCOORD1;
                float4 tint : TEXCOORD2;
            };

            Vertex Vert(float4 position : POSITION, float2 uv : TEXCOORD0, float4 tint : COLOR)
            {
                Vertex o;
                o.p = TransformObjectToWorld(position.xyz);
                o.positionCS = TransformWorldToHClip(o.p);
                o.uv = uv*2-1;
                o.tint = tint;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float cover = saturate(1-dot(i.uv,i.uv));
                // Wind can carry spray onto the hull, never through the pressure wall.
                float distanceToHull = HullDistance(i.p);
                float depth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)),_ZBufferParams);
                float overlap = saturate((depth + TransformWorldToView(i.p).z)*7);
                float3 plume = i.p*.31 - float3(0,_Time.y*.7,0);
                float4 eddy = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,plume);
                float4 fleck = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    plume*4.1+.22*eddy.arg+float3(i.uv*.14,0));
                float torn = saturate(cover+eddy.g-.6+.35*(fleck.a-.5));
                float opacity = cover*torn*i.tint.a*smoothstep(0,.31,distanceToHull)*overlap;
                opacity *= .23+eddy.g+.54*fleck.b;
                // Dark drops are mud, which flies in lumps. Only mist tears.
                float lump = 1-smoothstep(.15,.25,max(i.tint.r,max(i.tint.g,i.tint.b)));
                float turn = atan2(i.uv.y,i.uv.x);
                float clod = 1-dot(i.uv,i.uv)*(1.6+.7*sin(2*turn+40*eddy.r)+.5*sin(5*turn+70*fleck.r));
                opacity = lerp(opacity,saturate(8*i.tint.a)*smoothstep(0,.25,clod)*smoothstep(0,.31,distanceToHull),lump);
                return half4(float3(.56,.70,.81)*i.tint.rgb*(1+_SheetFlash),opacity);
            }
            ENDHLSL
        }
    }
}
