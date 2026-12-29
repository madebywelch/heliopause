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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _AirMass;
            float _RainAmount;
            CBUFFER_START(UnityPerMaterial)
                float4 _Stream;
                float3 _Rime; // plume height, opacity, night bank radius
            CBUFFER_END
            struct Mist { float4 pos:SV_POSITION; float3 uv:TEXCOORD0; float3 color:TEXCOORD1; float opacity:TEXCOORD2; };

            Mist Slice(float3 v:POSITION)
            {
                float power=_Stream.x, lamp=_Stream.y, index=_Stream.z, clock=_Stream.w;
                float3 up=TransformObjectToWorldDir(float3(0,1,0));
                float light=saturate(dot(_MainLightPosition.xyz,up)*9);
                float3 sky=max(0,SampleSH(up));
                Mist o;
                o.color=sky*.54+_MainLightColor.rgb*(.25*light);
                // Over snow the fog has to be as bright as the snow, or it reads as smoke.
                if(_Rime.y>0) o.color=sky*.9+_MainLightColor.rgb*(.75*light);
                if(_Rime.z>0)
                {
                    // One sheet over the whole view, Bank() measures the fog behind each pixel.
                    // Dozens of thin layers would lose their blue to rounding in the HDR target.
                    o.pos=v.z<.5?float4(v.xy,UNITY_NEAR_CLIP_VALUE,1):0;
                    // Snow bounce softens the sunset tint. Keep the bank dark when the sky goes dark.
                    float grey=dot(sky,float3(.2126,.7152,.0722));
                    o.color=lerp(grey.xxx,sky,.3)*float3(2.8,3.1,3.4);
                    o.uv=0;
                    o.opacity=0;
                    return o;
                }
                float t=frac((v.z+frac(clock*3+index))/36);
                float length=_Rime.x>0?_Rime.x:1.18+power*lerp(13,25,saturate(_RainAmount));
                float h=length*t*t;
                float2 gust=_AirMass.xy;
                float2 drift=gust*(.057*h*h)/(1+h*.49);
                float2 spin=float2(sin(h*1.31-clock*1.6+index),cos(h*.7-clock+index));
                drift+=spin*(.027+.08*h);
                float3 p=TransformObjectToWorld(float3(drift.x,h+.048,drift.y));
                float radius=(.23+.143*h)*(.92+.18*sin(h*2-clock*2+index));
                if(_Rime.x>0) radius*=(_Rime.x<3?2.8:1)*(.55+.45*power);
                float3 world=p+(UNITY_MATRIX_I_V._m00_m10_m20*v.x+UNITY_MATRIX_I_V._m01_m11_m21*v.y)*radius;
                o.pos=TransformWorldToHClip(world);
                o.uv=float3(v.xy,h*1.5-clock*1.4+index);
                o.color+=lamp*float3(.013,.13,.089)*saturate(1-h);
                o.opacity=(.032+.205*power)*smoothstep(0,.14,t)*(1-smoothstep(.18,1,t));
                if(_Rime.x>0) o.opacity*=_Rime.y;
                return o;
            }

            // Cut a level sheet out of the dense middle of the ellipsoid.
            // At the top the centre still has 75% density, but the rim fades to zero.
            float Bank(float2 uv)
            {
                float3 ray=normalize(ComputeWorldSpacePosition(uv,.5,UNITY_MATRIX_I_VP)-_WorldSpaceCameraPos);
                float ground=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)/max(.01,dot(ray,-UNITY_MATRIX_I_V._m02_m12_m22));
                float3 scale=float3(_Rime.z,6,_Rime.z);
                float3 eye=TransformWorldToObject(_WorldSpaceCameraPos)/scale, way=TransformWorldToObjectDir(ray)/scale;
                float a=dot(way,way), b=dot(eye,way), c=dot(eye,eye)-1, root=b*b-a*c;
                if(root<=0) return 0;
                root=sqrt(root);
                float from=max(0,(-b-root)/a), to=min(ground,(-b+root)/a);
                if(abs(way.y)>1e-7)
                {
                    float2 caps=(float2(-.5,.5)-eye.y)/way.y;
                    from=max(from,min(caps.x,caps.y));
                    to=min(to,max(caps.x,caps.y));
                }
                else if(abs(eye.y)>.5) return 0;
                if(to<=from) return 0;
                // Integrate 1-r^2 about the midpoint to avoid subtracting distant cubes.
                float span=to-from;
                float3 mid=eye+way*(from+.5*span);
                float metres=span*(1-dot(mid,mid)-a*span*span/12);
                return 1-exp(-.085*_Rime.y*max(0,metres));
            }

            half4 Fog(Mist i):SV_Target
            {
                if(_Rime.z>0) return half4(i.color,Bank(GetNormalizedScreenSpaceUV(i.pos)));
                float r=dot(i.uv.xy,i.uv.xy);
                float shape=.82+.13*sin(i.uv.x*9+i.uv.z)*cos(i.uv.y*7+i.uv.z*1.9)+.05*cos(i.uv.y*18+i.uv.z);
                return half4(i.color,i.opacity*(1-smoothstep(.012,.98,r/shape)));
            }
            ENDHLSL
        }
    }
}
