Shader "Heliopause/Recirculating water"
{
    Properties
    {
        _Cycle ("Water cycle", Vector) = (0,1,0,0)
        _Pool ("Pool centre, aspect and height", Vector) = (-1.248,-3.894,.853,.353)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-6" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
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
                // Front and tail travel time, normalized flush time, flush active.
                float4 _Cycle, _Pool;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
            };

            // One pair per nozzle. The time coordinate is zero on a clear path.
            float4 _Hit[75], _Normal[75];

            float Rush()
            {
                return smoothstep(.01,.12,_Cycle.z)*(1-smoothstep(.60,.96,_Cycle.z))*_Cycle.w;
            }

            float Drain()
            {
                return smoothstep(.14,.52,_Cycle.z)*(1-smoothstep(.59,.97,_Cycle.z))*_Cycle.w;
            }

            Varyings Vert(float3 p : POSITION,float4 uv : TEXCOORD0)
            {
                Varyings o;
                float time=_Time.y;
                if(uv.z<1.5 || uv.z>3.5)
                {
                    int id=clamp(int(uv.w),0,74);
                    float4 hit=_Hit[id];
                    float phase=frac((id+1)*.618034);
                    uv.w=phase;
                    if(uv.z>3.5)
                    {
                        // Beads fan out from the first surface, never the hidden floor.
                        if(hit.w>0 && hit.w<=_Cycle.x && hit.w>=_Cycle.y)
                        {
                            float seed=frac(phase+uv.z*.38196);
                            float life=frac(time*(5+seed*3)+phase*87+uv.z*.27);
                            float t=life*.144;
                            float3 n=_Normal[id].xyz;
                            float3 fan=float3(cos(seed*71),.16,sin(seed*71));
                            float3 v=fan*.67+n*(.89-dot(n,fan)*.65);
                            p=hit.xyz+n*.004+v*t;
                            p.y-=4.905*t*t;
                            float3 eye=normalize(TransformWorldToObject(GetCameraPositionWS())-p);
                            float3 across=normalize(cross(eye,float3(.001,1,.001)));
                            float size=.0011+.001*seed;
                            p+=(across*uv.x+cross(across,eye)*uv.y*1.75)*size*(1-life*.68);
                            uv.w=life;
                        }
                    }
                    else
                    {
                        float fall=uv.z<.5 ? uv.x : 1;
                        float age=time-.51*fall;
                        float2 drift=sin(float2(13,19)*age+phase*float2(66,95))
                                   +.38*sin(float2(41,33)*age+phase*float2(157,119));
                        float motion=hit.w>0 ? saturate((hit.w-fall)*7) : 1;
                        p.xz+=drift*(fall*fall*.0065*motion);
                        if(hit.w>0 && fall>=hit.w)
                        {
                            p=hit.xyz;
                            uv.x=hit.w;
                        }
                        if(uv.z<.5)
                        {
                            float3 eye=TransformWorldToObject(GetCameraPositionWS())-p;
                            float2 across=float2(eye.z,-eye.x);
                            float width=(.0011+.0012*uv.x)*(.84+.39*phase);
                            p.xz+=across*rsqrt(max(.0001,dot(across,across)))*width*uv.y;
                        }
                    }
                }
                else
                {
                    float2 center=_Pool.xy;
                    float rush=Rush();
                    float drain=Drain();
                    float level=_Pool.w+.009*rush-.033*drain;
                    float radius=.100+(level-.3275)*.724;
                    if(_Pool.z>1)
                    {
                        radius=level<.266 ? lerp(.085,.119,saturate((level-.253)/.013))
                            : level<.29 ? lerp(.119,.148,(level-.266)/.024) : .148+.4*(level-.29);
                    }
                    // The low edge of the rinse film and the free surface meet
                    // at the changing waterline on the elliptical porcelain.
                    if(uv.z<2.5)
                    {
                        float r=length(uv.xy);
                        float dimple=.009*drain*exp(-r*r*10);
                        float wave=sin(uv.x*9+time*6)*cos(uv.y*11-time*5);
                        p.xz=center+uv.xy*float2(_Pool.z,1)*(radius+.001);
                        p.y=level-dimple+wave*(.00043+rush*.0022)*(1-r);
                    }
                    else if(uv.y<.1)
                    {
                        p.xz=center+(p.xz-center)*(radius/(_Pool.z>1?.141:.103));
                        p.y=level;
                    }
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
                if(mode>3.5)
                {
                    float bead=saturate(1-dot(p,p));
                    return half4(.84,.85,.79,bead*(1-phase)*.72);
                }
                float rush=Rush();
                if(mode>2.5)
                {
                    float u=p.x*6.28319;
                    float spiral=u+p.y*.85-time*4;
                    float lobe=.5+.5*cos(spiral*5+sin(u*7+time*3));
                    float streak=sin(spiral*29+p.y*4+sin(spiral*13));
                    float eddy=cos(spiral*73+time*8+sin(p.y*23+time*9));
                    float edge=smoothstep(.0,.04,p.y)*(1-smoothstep(.94,1,p.y));
                    float wash=(.07+.16*lobe+.11*streak*eddy+.06*eddy)*rush;
                    return half4(.38,.39,.36,saturate(wash)*edge);
                }
                // Small travelling waves while idle. During a flush, the
                // tangential inlet twists their normals into a draining vortex.
                float r=length(p);
                float a=atan2(p.y,p.x+.00001);
                float spin=smoothstep(0,1,_Cycle.z)*6.28319;
                float theta=a+rush*r*1.77-time*.16-spin;
                float2 q=float2(cos(theta),sin(theta))*r;
                float2 slope=cos(q*float2(8,13)+time*float2(1.63,-1.14));
                slope+=.52*sin(q.yx*float2(17,25)+q*13+time*float2(-1.56,2.17));
                slope+=.39*sin(p*34+p.yx*23-time*3.31);
                slope*=.012+.078*rush;
                slope+=p*(Drain()*.18*exp(-r*r*4)-.069*smoothstep(.91,1,r));
                float2 screen=GetNormalizedScreenSpaceUV(i.position);
                float3 beneath=SampleSceneColor(saturate(screen+slope*.066+p*.0025));
                float3 color=beneath*float3(.84,.91,.90)+float3(.007,.012,.013);
                // A moving reflection of the warm diffuser on the far side
                // of the pool, with only a thin meniscus against the bowl.
                float2 light=p+float2(.26,-.47)+slope*4;
                float glow=exp(-dot(light,light)*6);
                float sheen=exp(-dot(light*float2(1,4),light*float2(1,4))*14);
                float eddy=sin(q.x*26+q.y*7+sin(q.y*31))*cos(q.y*33-time*2);
                float bubbles=sin(q.x*127+q.y*73+eddy*5)*sin(q.y*137-q.x*87);
                float lace=smoothstep(.34,1.15,eddy+bubbles*.7)*smoothstep(.29,.94,r);
                color+=float3(.94,.79,.57)*(.048*glow+.21*sheen);
                color+=(.036+.16*lace)*rush+.025*smoothstep(.95,1,r);
                return half4(color,.84);
            }
            ENDHLSL
        }
    }
}
