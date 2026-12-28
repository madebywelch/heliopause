Shader "Heliopause/Heat shimmer"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "Shimmer"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _Shimmer;   // strength, seconds
            float4 _ShimmerUp; // up in the scene

            float Hash(float2 p) { return frac(sin(dot(p,float2(41.3,289.1)))*15731.743); }
            float Noise(float2 p)
            {
                float2 i=floor(p),f=p-i;
                f*=f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            // Hot air rises in thin sheets over open ground. The farther and the
            // lower a sight runs through it, the more it bends.
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv=i.texcoord;
                float depth=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
                float3 ray=ComputeWorldSpacePosition(uv,.5,UNITY_MATRIX_I_VP)-_WorldSpaceCameraPos;
                float rise=dot(normalize(ray),_ShimmerUp.xyz);
                float reach=smoothstep(35,420,depth);
                float low=exp2(-abs(rise)*(rise>0?34:9));
                float bend=_Shimmer.x*reach*low;
                [branch] if(bend<.002) return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv,0);
                float aspect=_ScreenParams.x/_ScreenParams.y;
                float2 p=float2(uv.x*aspect,uv.y);
                float t=_Shimmer.y;
                float a=Noise(float2(p.x*26,p.y*95-t*3.1))+.5*Noise(float2(p.x*61+7,p.y*210-t*6.7));
                float b=Noise(float2(p.x*23+31,p.y*88-t*2.7))+.5*Noise(float2(p.x*57+3,p.y*190-t*5.9));
                float2 shift=(float2(a,b)-.75)*float2(.0032/aspect,.0052)*bend;
                // Nothing near may be drawn into the far picture.
                float behind=LinearEyeDepth(SampleSceneDepth(uv+shift),_ZBufferParams);
                shift*=step(30,behind);
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv+shift,0);
            }
            ENDHLSL
        }
    }
}
