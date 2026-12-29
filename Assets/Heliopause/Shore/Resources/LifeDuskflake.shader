Shader "Heliopause/LifeDuskflake"
{
    SubShader
    {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"

            float4x4 _Chimney;
            float4 _Flight;
            float _Visibility;
            float4 _Climb[300]; // Who it is, and how much of it shows

            struct Wing
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                nointerpolation float4 tint:TEXCOORD1;
                nointerpolation float detail:TEXCOORD2;
            };

            Wing Vert(uint corner:SV_VertexID,uint id:SV_InstanceID)
            {
                // Integer cycles per 64 s keep the paths continuous at clock wrap.
                float t=_Flight.z/64;
                float2 climb=_Climb[id].xy;
                float3 seed=frac((climb.x+1)*float3(.618034,.414214,.754878)+_Flight.w);
                float u=frac(seed.x+t*(6+floor(5*seed.y)));
                float h=5.6*u;
                float a=6.283185*(seed.z+t*(14+floor(21*seed.x)));
                float2 eddy=float2(sin(1.8*h-31.416*t),cos(1.4*h-25.133*t));
                float2 drift=_Flight.xy*(.38*u*u)+eddy*(.22*u);
                float2 orbit=float2(cos(a),sin(a))*(.02+sqrt(u)*(.08+.44*seed.y));
                float2 xz=drift+orbit+.06*u*float2(sin(4*a),cos(3*a));
                float3 p=mul(_Chimney,float4(xz.x,h,xz.y,1)).xyz;
                float3 view=TransformWorldToView(p);
                float4 centre=mul(UNITY_MATRIX_P,float4(view,1));
                float pixel=max(.00001,centre.w*2/(abs(UNITY_MATRIX_P[1][1])*_ScreenParams.y));
                float span=max(.016,1.4*pixel);
                float beat=sin(6.283185*(t*(760+floor(300*seed.z))+seed.y));
                float roll=.8*sin(a)+.3*beat;
                float2 axis=float2(cos(roll),sin(roll));
                uint c=corner==3?2:corner==4?1:corner==5?3:corner;
                float2 uv=float2(c&1,c>>1)*2-1;
                Wing o;
                o.detail=smoothstep(1,3,.016/pixel);
                view.xy+=span*(axis*uv.x*lerp(1,.72+.28*beat,o.detail)+float2(-axis.y,axis.x)*uv.y);
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.uv=uv;
                float flash=pow(abs(beat),8);
                float3 light=(GroundLight()+.5*_MainLightColor.rgb)*float3(1,1.12,1.32)*(.85+1.9*flash);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                if(centre.w<35 && centre.w>.01)
                {
                    InputData inputData=(InputData)0;
                    inputData.positionWS=p;
                    inputData.normalizedScreenSpaceUV=saturate(centre.xy/centre.w*float2(.5,.5*_ProjectionParams.x)+.5);
                    uint count=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp=GetAdditionalLight(lightIndex,p,half4(1,1,1,1));
                        light+=lamp.color*lamp.distanceAttenuation*(.8+2*flash);
                    LIGHT_LOOP_END
                }
                #endif
                float fade=smoothstep(0,.025,u)*(1-smoothstep(.78,1,u));
                o.tint=float4(light,fade*climb.y*_Visibility*lerp(.22,.92,o.detail));
                return o;
            }

            half4 Frag(Wing i):SV_Target
            {
                float2 q=float2(abs(i.uv.x),i.uv.y);
                float body=1-smoothstep(.8,1,length(q*float2(11,4)));
                float wing=length(float2((q.x-.49)*2.03,(q.y-.34*q.x)*2.7));
                float edge=1-smoothstep(.86,1,wing);
                float lace=.72+.28*cos(18*atan2(q.y,q.x+.01));
                float3 tint=lerp(i.tint.rgb,i.tint.rgb*lerp(lace,.12,body),i.detail);
                float alpha=lerp(1-smoothstep(0,1,length(q)),max(body,edge),i.detail);
                return half4(tint,alpha*i.tint.a);
            }
            ENDHLSL
        }
    }
}
