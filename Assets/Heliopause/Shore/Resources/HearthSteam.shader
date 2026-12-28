Shader "Heliopause/HearthSteam"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "Vent condensation"
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Slice
            #pragma fragment Fog
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _AirMass;
            float _RainAmount;
            CBUFFER_START(UnityPerMaterial)
                float4 _Stream;
            CBUFFER_END
            struct Mist { float4 pos:SV_POSITION; float3 uv:TEXCOORD0; float3 color:TEXCOORD1; float opacity:TEXCOORD2; };

            Mist Slice(float3 v:POSITION)
            {
                float power=_Stream.x, lamp=_Stream.y, index=_Stream.z, clock=_Stream.w;
                float t=frac((v.z+frac(clock*3+index))/36);
                float length=1.18+power*lerp(13,25,saturate(_RainAmount));
                float h=length*t*t;
                float2 gust=_AirMass.xy;
                float2 drift=gust*(.057*h*h)/(1+h*.49);
                float2 spin=float2(sin(h*1.31-clock*1.6+index),cos(h*.7-clock+index));
                drift+=spin*(.027+.08*h);
                float3 p=TransformObjectToWorld(float3(drift.x,h+.048,drift.y));
                float radius=(.23+.143*h)*(.92+.18*sin(h*2-clock*2+index));
                float3 world=p+(UNITY_MATRIX_I_V._m00_m10_m20*v.x+UNITY_MATRIX_I_V._m01_m11_m21*v.y)*radius;
                float light=saturate(dot(_MainLightPosition.xyz,TransformObjectToWorldDir(float3(0,1,0)))*9);
                float3 sky=max(0,SampleSH(TransformObjectToWorldDir(float3(0,1,0))));
                Mist o;
                o.pos=TransformWorldToHClip(world);
                o.uv=float3(v.xy,h*1.5-clock*1.4+index);
                o.color=sky*.54+_MainLightColor.rgb*(.25*light)+lamp*float3(.013,.13,.089)*saturate(1-h);
                o.opacity=(.032+.205*power)*smoothstep(0,.14,t)*(1-smoothstep(.18,1,t));
                return o;
            }

            half4 Fog(Mist i):SV_Target
            {
                float r=dot(i.uv.xy,i.uv.xy);
                float shape=.82+.13*sin(i.uv.x*9+i.uv.z)*cos(i.uv.y*7+i.uv.z*1.9)+.05*cos(i.uv.y*18+i.uv.z);
                return half4(i.color,i.opacity*(1-smoothstep(.012,.98,r/shape)));
            }
            ENDHLSL
        }
    }
}
