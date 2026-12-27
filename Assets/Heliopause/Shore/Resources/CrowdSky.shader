Shader "Hidden/Heliopause/Crowd sky"
{
    // One side of the small cube that every distant dome reflects.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Fill
            #pragma fragment Look
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../../Shaders/DomeSky.hlsl"
            int _Side;
            float4 _DomeMix; // see BubbleGlass
            float _Share;
            // What the most prominent helmet saw last, once there is one.
            TEXTURECUBE(_DomeNext);
            SAMPLER(sampler_DomeNext);
            struct Pixel { float4 at : SV_POSITION; float2 p : TEXCOORD0; };
            Pixel Fill(uint i : SV_VertexID)
            {
                Pixel o;
                o.p=float2(i==1?3:-1,i==2?3:-1);
                o.at=float4(o.p,.5,1);
                return o;
            }
            half4 Look(Pixel i) : SV_Target
            {
                float u=i.p.x, v=i.p.y;
                float3 ray=_Side==0?float3(1,v,-u):_Side==1?float3(-1,v,u):_Side==2?float3(u,1,-v):
                    _Side==3?float3(u,-1,v):_Side==4?float3(u,v,1):float3(-u,v,-1);
                half3 seen=_DomeMix.y>.01?SAMPLE_TEXTURECUBE_LOD(_DomeNext,sampler_DomeNext,ray,2).rgb:Distance(normalize(ray),.03);
                return half4(min(seen,64),_Share);
            }
            ENDHLSL
        }
    }
}
