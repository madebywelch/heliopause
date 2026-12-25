Shader "Heliopause/Galley"
{
    Properties { _Mode ("Fixture", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent-8" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Back ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
            CBUFFER_END

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
            };

            Varyings Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Varyings o;
                o.local=p;
                // The cylinder spans y=1 at the nozzle to y=-1 at the basin.
                // As the jet accelerates it narrows to conserve volume.
                if(_Mode<.5) p.xz*=pow(max(1,1+7.2*(1-p.y)),-.25);
                o.world=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(n);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if(_Mode<.5)
                {
                    float drop=saturate(.5-.5*i.local.y);
                    float phase=sqrt(1+14.4*drop)*10-_Time.y*14;
                    float3 n=normalize(i.normal);
                    float3 view=normalize(_WorldSpaceCameraPos-i.world);
                    float glint=.5+.5*sin(phase*3+n.x*7+n.z*4);
                    float edge=pow(1-saturate(dot(view,n)),2);
                    float2 uv=GetNormalizedScreenSpaceUV(i.clip);
                    float2 slope=mul((float3x3)UNITY_MATRIX_V,n).xy;
                    half3 background=SampleSceneColor(saturate(uv+slope*.008+float2(0,.003*sin(phase))));
                    half3 tint=lerp(background,half3(.31,.62,.71),.26);
                    tint+=half3(.68,.84,.96)*(.06+edge*.6+pow(glint,8)*.43);
                    return half4(tint,.78);
                }
                if(_Mode<1.5)
                {
                    // Short-lived ripples spread from the point of impact.
                    float r=length(i.local.xy)*2;
                    float wave=pow(.5+.5*cos(24*r-18*_Time.y),8);
                    float spray=1-smoothstep(0,.21+.025*sin(_Time.y*27),r);
                    return half4(.7,.84,.95,saturate(.42*wave+spray)*(1-smoothstep(.36,1,r)));
                }
                // Mirror both machined rings and the seven etched touch marks.
                float2 p=i.local.xy*.60;
                float r=length(p);
                float d=_Mode>2.5 ? min(abs(r-.151),abs(r-.171)) : min(abs(r-.131),abs(r-.193));
                float glow=exp(-d*67);
                float edgeDistance=1-smoothstep(.0015,.0035+fwidth(r),d);
                float led=max(abs(p.x-.259),abs(p.y-.023*clamp(round(p.y/.023),-3,3)));
                float on=_Mode>2.5 ? edgeDistance : max(edgeDistance,1-smoothstep(.005,.008,led));
                return half4(half3(1.7,.21,.032)*(.55+on),saturate(on+.43*glow));
            }
            ENDHLSL
        }
    }
}
