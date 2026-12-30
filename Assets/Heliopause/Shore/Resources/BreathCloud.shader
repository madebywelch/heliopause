Shader "Heliopause/BreathCloud"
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
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_vertex _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _Centres[128], _Shapes[128];
            struct Mist
            {
                float4 pos:SV_POSITION;
                float3 uv:TEXCOORD0;
                half4 tint:TEXCOORD1;
            };

            Mist Vert(uint corner:SV_VertexID,uint id:SV_InstanceID)
            {
                float3 p=_Centres[id].xyz;
                float4 shape=_Shapes[id];
                float3 view=TransformWorldToView(p);
                float4 centre=TransformWorldToHClip(p);
                float3 up=float3(0,1,0);
                Light sun=GetMainLight(TransformWorldToShadowCoord(p));
                float3 light=max(0,SampleSH(up))+1.12*sun.color*sun.shadowAttenuation*saturate(sun.direction.y*9);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                if(centre.w>.01)
                {
                    InputData inputData=(InputData)0;
                    inputData.positionWS=p;
                    inputData.normalizedScreenSpaceUV=saturate(centre.xy/centre.w*float2(.5,.5*_ProjectionParams.x)+.5);
                    uint count=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp=GetAdditionalLight(lightIndex,p,half4(1,1,1,1));
                        light+=lamp.color*lamp.distanceAttenuation*.55;
                    LIGHT_LOOP_END
                }
                #endif
                uint c=corner==3?2:corner==4?1:corner==5?3:corner;
                float2 uv=float2(c&1,c>>1)*2-1;
                float radius=_Centres[id].w;
                // Fade before the eye enters the puff, including when running through it.
                float fade=smoothstep(radius*2,radius*3.6,-view.z);
                view.xy+=uv*radius;
                Mist o;
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.uv=float3(uv,shape.y);
                o.tint=half4(light,shape.x*fade*smoothstep(0,.08,shape.z));
                return o;
            }

            half4 Frag(Mist i):SV_Target
            {
                float2 q=i.uv.xy;
                float t=i.uv.z;
                q+=.09*sin(q.yx*7+t)+.04*cos(q*16-t);
                float density=saturate(1-dot(q,q));
                return half4(i.tint.rgb,i.tint.a*density*density);
            }
            ENDHLSL
        }
    }
}
