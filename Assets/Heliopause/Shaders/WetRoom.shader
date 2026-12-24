Shader "Heliopause/Recirculating water"
{
    Properties { _Cycle ("Water cycle", Vector) = (0,1,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent-6" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                // Front and tail travel time, normalized flush time, flush active.
                float4 _Cycle;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
            };

            float Drain()
            {
                return smoothstep(.13,.52,_Cycle.z)*(1-smoothstep(.55,.96,_Cycle.z))*_Cycle.w;
            }

            Varyings Vert(float3 p : POSITION,float4 uv : TEXCOORD0)
            {
                Varyings o;
                if(uv.z<1.5)
                {
                    float fall=uv.z<.5 ? uv.x : 1;
                    float phase=uv.w;
                    float age=_Time.y-.51*fall;
                    float2 drift=sin(float2(13,19)*age+phase*float2(66,95))
                               +.38*sin(float2(41,33)*age+phase*float2(157,119));
                    p.xz+=drift*(fall*fall*.0065);
                    if(uv.z<.5)
                    {
                        float3 eye=TransformWorldToObject(GetCameraPositionWS())-p;
                        float2 across=float2(eye.z,-eye.x);
                        float width=(.0011+.0012*fall)*(.84+.39*phase);
                        p.xz+=across*rsqrt(max(.0001,dot(across,across)))*width*uv.y;
                    }
                }
                else
                {
                    float drop=Drain()*(uv.z<2.5 ? 1 : 1-uv.y);
                    float2 centre=float2(-1.248,-3.894);
                    p.xz=centre+(p.xz-centre)*(1-.32*drop);
                    p.y-=.029*drop;
                }
                o.position=TransformObjectToHClip(p);
                o.uv=uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float time=_Time.y;
                float2 p=i.uv.xy;
                float mode=i.uv.z;
                float phase=i.uv.w;
                if(mode<.5)
                {
                    float fall=p.x;
                    clip(min(_Cycle.x-fall,fall-_Cycle.y));
                    // The smooth core gives way to irregular, separated drops.
                    float age=fall-time/.51;
                    float beads=sin(age*(194+phase*78)+phase*66);
                    float pockets=sin(age*(117+phase*31)+phase*93);
                    float breakup=smoothstep(.12+.19*phase,.66,fall);
                    float drops=smoothstep(.16,1.20,beads+.66*pockets);
                    float edge=saturate(1-p.y*p.y);
                    float shine=pow(saturate(.5+.5*sin(age*71+phase*197)),5);
                    float alpha=lerp(.13,.014+.26*drops,breakup)*edge*(.72+.62*shine);
                    return half4(half3(.33,.36,.37)+shine*half3(.40,.38,.33),alpha);
                }
                if(mode<1.5)
                {
                    clip(_Cycle.x-.999);
                    // Broken, off-axis highlights on the wet grate.
                    float t=frac(time*(4+phase*4)+phase*58);
                    float2 axis=float2(cos(phase*31),sin(phase*31));
                    float2 q=float2(dot(axis,p),dot(float2(-axis.y,axis.x),p));
                    float dist=length(q*float2(1,1.31));
                    float crest=saturate(1-abs(dist-t)*7)*smoothstep(-.4,.7,q.x);
                    float hit=saturate(1-dist*3.4)*saturate(1-t*2);
                    return half4(.48,.52,.54,(hit*.19+crest*.12)*(1-t));
                }
                float rush=smoothstep(0,.12,_Cycle.z)*(1-smoothstep(.49,.87,_Cycle.z))*_Cycle.w;
                if(mode>2.5)
                {
                    float wave=.5+.5*cos(6.28319*(p.x*13+p.y*2-time*3.2));
                    float foam=.5+.5*sin(6.28319*(p.x*31+p.y*4-time*4.5));
                    return half4(half3(.61,.85,.94)+foam*.32,rush*(.16+wave*.29+foam*.19));
                }
                float r=length(p);
                clip(1-r);
                float a=atan2(p.y,p.x+.00001);
                float ripple=sin(a*6+24*r-20*time)*rush;
                float2 uv=GetNormalizedScreenSpaceUV(i.position);
                float3 refracted=SampleSceneColor(saturate(uv+p*(.004+ripple*.006)));
                float3 tint=lerp(refracted,float3(.15,.35,.42),.40);
                float luster=pow(.5+.5*sin(26*r+2*cos(a*5)+ripple),8);
                return half4(tint+luster*(.13+.49*rush)+.54*pow(r,13),.77);
            }
            ENDHLSL
        }
    }
}
