Shader "Heliopause/Wet walls"
{
    // What a shower leaves on the walls, the floor and the pane around it: beads
    // that sit, a few that run, and a film over the tray. It only bends and
    // brightens what lies behind it, so it is as dark as the room.
    Properties
    {
        _Wet ("Wet, running", Vector) = (0,0,0,0)
        _Rose ("Shower head", Vector) = (0,2,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-7" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Wet, _Rose;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 uv : TEXCOORD0;
                float3 at : TEXCOORD1;
            };

            Varyings Vert(float3 p : POSITION,float3 uv : TEXCOORD0)
            {
                Varyings o;
                o.position=TransformObjectToHClip(p);
                o.uv=uv;
                o.at=p;
                return o;
            }

            float2 Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.xx+q.yz)*q.zy);
            }

            // Beads on a grid. The result bends the view and covers.
            float3 Beads(float2 p,float size,float share)
            {
                float2 cell=floor(p/size), h=Hash(cell+size*917);
                float r=size*(.16+.26*h.y);
                float2 q=(p-(cell+.5+(h.yx-.5)*.34)*size)/r;
                q.y*=.86;
                float d=length(q);
                float on=step(h.x,share)*smoothstep(1,.82,d);
                return float3(q*on*d,on);
            }

            // Drops that run down a lane of their own, with a tail that thins out.
            float3 Runs(float2 p,float share)
            {
                const float lane=.047, stretch=.52;
                float id=floor(p.x/lane);
                float2 h=Hash(float2(id,7));
                float y=p.y/stretch+_Time.y*(.16+.22*h.y)*_Wet.y+h.x*9;
                float row=floor(y);
                float2 g=Hash(float2(id,row));
                float x=(p.x/lane-id-.5)*lane+.006*sin(p.y*31+g.y*6)-(g.y-.5)*.018;
                float along=(y-row)*stretch;
                float2 q=float2(x,(along-.045)*.7)/.0058;
                float d=length(q);
                float body=smoothstep(1,.8,d);
                float tail=smoothstep(.0034,.0012,abs(x))*smoothstep(.045,.06,along)*smoothstep(.30,.05,along)*.55;
                float on=step(g.x,share);
                return float3(q*body*d+float2(x/.0034,0)*tail,max(body,tail))*on;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float near=1-smoothstep(.45,1.5,length(i.at.xz-_Rose.xz));
                float low=smoothstep(_Rose.y+.05,_Rose.y-.55,i.at.y);
                float wet=saturate(_Wet.x*1.25-.25*(1-near))*lerp(.35,1,near)*low;
                clip(wet-.004);
                float2 screen=GetNormalizedScreenSpaceUV(i.position);
                float2 bend;
                float cover, gloss;
                if(i.uv.z<.5)
                {
                    float3 a=Beads(i.uv.xy,.0135,wet*.62), b=Beads(i.uv.xy+3.7,.0062,wet*.5), c=Runs(i.uv.xy,wet*.8);
                    bend=a.xy+b.xy*.6+c.xy;
                    cover=saturate(max(a.z,max(b.z*.8,c.z)));
                    // One lamp under the ceiling draws a point near the top of each bead.
                    gloss=cover*pow(saturate(1-length(bend-float2(-.22,.40))*2.1),2);
                    cover=max(cover,.22*wet);
                }
                else
                {
                    float2 p=i.uv.xy;
                    float t=_Time.y;
                    float2 slope=cos(p.yx*float2(61,83)+t*float2(1.3,-1.7))+.6*sin(p*float2(127,97)+t*float2(2.3,1.9));
                    slope*=.10+.12*_Wet.y;
                    // Rings where the jets land.
                    if(_Wet.y>.5)
                    {
                        float2 cell=floor(p/.055), h=Hash(cell);
                        float age=frac(t*2.3+h.x*7);
                        float2 q=(p-(cell+.5+(h-.5)*.4)*.055)/.026;
                        float d=length(q);
                        slope+=q/max(d,.05)*sin((d-age)*17)*saturate(1-abs(d-age)*5)*(1-age)*near*1.1;
                    }
                    bend=slope;
                    cover=wet*(.55+.3*near);
                    gloss=pow(saturate(.5+.5*slope.y-.12*abs(slope.x)),7)*.8*wet;
                }
                float2 to=saturate(screen-bend*float2(.0045,.0080)*(i.uv.z>.5?1.4:1));
                half3 behind=SampleSceneColor(to);
                half luma=dot(behind,half3(.3,.6,.1));
                half3 color=behind*(i.uv.z>.5?.86:.93)+gloss*(luma*1.5+.02)*half3(1,.94,.84);
                return half4(color,cover);
            }
            ENDHLSL
        }
    }
}
