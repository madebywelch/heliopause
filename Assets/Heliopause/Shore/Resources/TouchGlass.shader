// The lit fields on the glass of a helm. Only light, the glass itself belongs to the
// ship. Same 32 bits as TouchPlate.shader, same colours and blending as Instrument.shader.
Shader "Heliopause/Touch glass"
{
    Properties
    {
        [NoScaleOffset] _Signs("Symbols",2DArray)="" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Mount
            #pragma fragment Shade
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D_ARRAY(_Signs);
            SAMPLER(sampler_Signs);
            // Where the last finger landed and how long ago, and how bright the cabin lets screens be.
            float4 _TouchPress;
            float _TouchLight;

            struct Pane { float4 positionCS:SV_POSITION; float3 p:TEXCOORD0; float4 face:TEXCOORD1; };
            Pane Mount(float3 p:POSITION,float4 face:TEXCOORD0)
            {
                Pane o;
                o.p=TransformObjectToWorld(p);
                o.positionCS=TransformWorldToHClip(o.p);
                o.face=face;
                return o;
            }

            static const half3 Ink=half3(.91,.95,.95), Quiet=half3(.48,.65,.69), Cyan=half3(.22,.90,.94), Amber=half3(1,.59,.19);

            half4 Shade(Pane i):SV_Target
            {
                float2 mm=i.face.xy;
                float px=max(1.e-4,max(length(ddx(mm)),length(ddy(mm))));
                float count=i.face.w, x=mm.x+36*count, field=clamp(floor(x/72),0,count-1);
                float2 at=float2(x-72*field-36,mm.y);
                uint k=(uint)field, bits=unity_RendererUserValue;
                uint icon=(bits>>(5*k))&31, state=(bits>>(20+3*k))&7;
                // Without power the glass is dark.
                if(state==0) return 0;

                // Off is an empty outline, on is filled, and half is filled half way up.
                float2 q=abs(at)-float2(31,41)+5;
                float edge=length(max(q,0))+min(max(q.x,q.y),0)-5;
                float soft=max(.15,px*.6);
                float line_=smoothstep(soft,-soft,abs(edge+.6)-.6);
                float inside=smoothstep(soft,-soft,edge+.6);
                float2 uv=(at-float2(0,4))/48+.5;
                // Distance to the middle of the line, four millimetres either way.
                float sign_=(.5-SAMPLE_TEXTURE2D_ARRAY(_Signs,sampler_Signs,saturate(uv),icon).r)*8;
                sign_=smoothstep(soft,-soft,sign_)*step(max(abs(uv.x-.5),abs(uv.y-.5)),.5);
                float2 b=abs(at-float2(0,-29))-float2(15,1.1);
                float bar=smoothstep(max(.2,px*.75),0,max(b.x,b.y));
                float run=smoothstep(5,3.5,abs(at.x-11*sin(_Time.y*2.6)));

                half3 tone=state==5 ? Amber : Cyan, mark=state==1 ? Quiet : state==5 ? Amber : Ink;
                half fill=state==3 ? .09 : state==2 ? .09*step(at.y,0) : state==4 ? .035 : state==5 ? .05 : 0;
                half rim=state==1 ? .38 : .95;
                half under=state==1 ? 0 : state==4 ? .15+.85*run : 1;
                // The light answers under the finger and runs out in a third of a second.
                float age=_TouchPress.w;
                if(age>=0)
                {
                    float r=length(i.p-_TouchPress.xyz)*1000;
                    fill+=.25*(1-smoothstep(.04,.36,age))*exp(-r*r/(2*pow(9+34*age,2)))*step(r,46);
                }

                // Lay fill, outline, bar and symbol over each other, not premultiplied.
                half4 c=half4(tone,saturate(fill)*inside);
                c=half4(lerp(c.rgb,state==1 ? Quiet : tone,line_),max(c.a,line_*rim));
                c=half4(lerp(c.rgb,tone,bar),max(c.a,bar*under));
                c=half4(lerp(c.rgb,mark,sign_),max(c.a,sign_*(state==1 ? .8 : 1)));
                c.a*=_TouchLight;
                return c;
            }
            ENDHLSL
        }
    }
}
