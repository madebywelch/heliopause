Shader "Heliopause/Bubble"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ _CROWD _CROWD_LOOSE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/Crowd.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4x4 _Rest; // object space to the wearer's rest pose, in metres
        CBUFFER_END
        struct Blown
        {
            float4 p : POSITION;
            float3 n : NORMAL;
            #if CROWD
                float4 mark : TEXCOORD0; // bone, polished edge
                uint id : SV_InstanceID;
            #else
                float2 mark : TEXCOORD0;
            #endif
        };
        struct Pane
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float3 rest : TEXCOORD2;
            float cut : TEXCOORD3; // 1 on the polished edge
            nointerpolation float up : TEXCOORD7; // how far the visor is open
            #if CROWD
                nointerpolation float4 turn : TEXCOORD4;
                nointerpolation uint worn : TEXCOORD5;
                nointerpolation half share : TEXCOORD6;
            #endif
        };
        Pane Look(Blown v)
        {
            Pane o;
            #if CROWD
                Stand at=Pose(v.mark,v.id);
                o.p=at.shift+Turn(at.turn,v.p.xyz)*at.size;
                o.n=Turn(at.turn,v.n);
                o.turn=at.turn;
                o.worn=at.worn;
                o.share=at.tab.a;
                v.mark.x=at.paint;
            #else
                o.p=TransformObjectToWorld(v.p.xyz);
                o.n=TransformObjectToWorldNormal(v.n);
            #endif
            o.rest=mul(_Rest,float4(v.p.xyz,1)).xyz;
            o.cut=v.mark.x;
            #if CROWD
                uint worn=o.worn;
            #else
                uint worn=unity_RendererUserValue;
            #endif
            o.up=((worn>>16)&255)/255.0;
            o.positionCS=TransformWorldToHClip(o.p);
            return o;
        }
        float _CrowdSnow;
        // The front half of the shell turns up about the ears and slides over
        // the crown. A mirror looks the same wherever it slides, so what is
        // passed is simply not drawn. Returns the metres to the open edge.
        float Raise(Pane i)
        {
            [branch] if(i.up<=0) return 1;
            float2 d=i.rest.zy-float2(.006,1.556);
            float edge=lerp(-1.62,1.32,smoothstep(0,1,i.up)), turn=atan2(d.y,d.x);
            float left=turn<-1.5708?-d.x:turn>1.5708?1:max((turn-edge)*length(d),-d.x);
            clip(left);
            return left;
        }
        half4 Depth(Pane i) : SV_Target
        {
            Raise(i);
            #ifdef _CROWD_LOOSE
                Fray(i.positionCS.xy,i.share);
            #endif
            return i.positionCS.z;
        }
        ENDHLSL

        Pass
        {
            Name "Bubble"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Look
            #pragma fragment Shade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #if !CROWD
                #include "../../Shaders/DomeSky.hlsl"
            #endif

            // The surroundings as seen from one helmet, and the pass before it.
            TEXTURECUBE(_DomeLast);
            TEXTURECUBE(_DomeNext);
            SAMPLER(sampler_DomeNext);
            float4 _DomeEye[2];                // capture point
            float4 _DomeLow[2], _DomeHigh[2];  // clear space around it
            float4 _DomeMix;                   // cross-fade, strength, texels per radian, shoulders
            float4 _DomeRain;                  // runoff clock
            // The wearer from above, 90 cm square: cloth and cover, normal and height.
            TEXTURE2D(_DomeCloth);
            TEXTURE2D(_DomeShape);
            SAMPLER(sampler_DomeCloth);

            float Hash(float3 p)
            {
                p=frac(p*.1031);
                p+=dot(p,p.zyx+31.32);
                return frac((p.x+p.y)*p.z);
            }
            float2 Hash2(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.xx+q.yz)*q.zy);
            }
            float Noise(float3 x)
            {
                float3 i=floor(x), f=x-i;
                f=f*f*(3-2*f);
                float4 a=float4(Hash(i),Hash(i+float3(1,0,0)),Hash(i+float3(0,1,0)),Hash(i+float3(1,1,0)));
                float4 b=float4(Hash(i+float3(0,0,1)),Hash(i+float3(1,0,1)),Hash(i+float3(0,1,1)),Hash(i+1));
                a=lerp(a,b,f.z);
                a.xy=lerp(a.xz,a.yw,f.x);
                return lerp(a.x,a.y,f.y);
            }

            // Follow the ray to the ground or wall it would meet, then look at
            // that point from where the picture was taken. Without this the
            // boots of the world slide about under a moving helmet.
            half3 Picture(int k,float3 p,float3 r,float lod)
            {
                float3 wall=(lerp(_DomeLow[k].xyz,_DomeHigh[k].xyz,step(0,r))-p)/(abs(r)<1e-4?1e-4:r);
                float t=max(.3,min(wall.x,min(wall.y,wall.z)));
                float3 d=p+r*t-_DomeEye[k].xyz;
                return k==0?SAMPLE_TEXTURECUBE_LOD(_DomeLast,sampler_DomeNext,d,lod).rgb:
                    SAMPLE_TEXTURECUBE_LOD(_DomeNext,sampler_DomeNext,d,lod).rgb;
            }

            #if CROWD
                // Everyone but the nearest two shares one picture of that.
                TEXTURECUBE(_DomeSky);
                SAMPLER(sampler_DomeSky);
                #define Distance(ray,roughness) SAMPLE_TEXTURECUBE_LOD(_DomeSky,sampler_DomeSky,ray,log2(max(1,max(spread,(roughness)*.9)*_DomeSkyTexels))).rgb
                float _DomeSkyTexels;
            #endif

            half3 Around(float3 p,float3 r,float roughness,float spread,bool outside,float2 screen)
            {
                float near=_DomeMix.y*(1-smoothstep(5,9,distance(p,_DomeEye[1].xyz)));
                half3 far=0;
                [branch] if(near<1)
                    far=outside?Distance(r,roughness):GlossyEnvironmentReflection(r,p,roughness,1,screen,true);
                [branch] if(near>0)
                {
                    float lod=log2(max(1,max(spread,roughness*.9)*_DomeMix.z));
                    half3 seen=Picture(1,p,r,lod);
                    [branch] if(_DomeMix.x<1) seen=lerp(Picture(0,p,r,lod),seen,_DomeMix.x);
                    far=lerp(far,seen,near);
                }
                return far;
            }

            // The wearer is left out of the picture, but a dome this size always
            // shows its own ring and shoulders. Trace the plan of the real ones.
            float2 Plan(float3 p) { return p.xz/.9+.5; }
            half4 Body(float3 p,float3 r,float3 x,float3 y,float3 z,float shadow)
            {
                const float top=1.46, foot=.75;
                if(_DomeMix.w<.5 || p.y>top && r.y>=0) return 0;
                float2 side=((r.xz<0?-.448:.448)-p.xz)/(abs(r.xz)<1e-4?1e-4:r.xz);
                float from=p.y>top?(top-p.y)/r.y:0, to=min(side.x,side.y);
                if(r.y<0) to=min(to,(foot-p.y)/r.y);
                if(to<=from) return 0;
                float before=from, after=from;
                bool hit=false;
                [loop] for(int k=1;k<=28 && !hit;k++)
                {
                    before=after;
                    float u=k/28.0;
                    after=lerp(from,to,u*(.35+.65*u));
                    float3 at=p+r*after;
                    hit=at.y<SAMPLE_TEXTURE2D_LOD(_DomeShape,sampler_DomeCloth,Plan(at),0).w;
                }
                if(!hit) return 0;
                [unroll] for(int j=0;j<6;j++)
                {
                    float mid=.5*(before+after);
                    float3 at=p+r*mid;
                    if(at.y<SAMPLE_TEXTURE2D_LOD(_DomeShape,sampler_DomeCloth,Plan(at),0).w) after=mid; else before=mid;
                }
                float3 at=p+r*after;
                // A coarser mip softens the open end of a sleeve.
                half4 cloth=SAMPLE_TEXTURE2D_LOD(_DomeCloth,sampler_DomeCloth,Plan(at),1);
                half cover=SAMPLE_TEXTURE2D_LOD(_DomeCloth,sampler_DomeCloth,Plan(at),3).a;
                float3 n=SAMPLE_TEXTURE2D_LOD(_DomeShape,sampler_DomeCloth,Plan(at),0).xyz;
                n=normalize(n+float3(0,1e-3,0));
                // Real cloth has no hard outline where it turns out of sight.
                cover=smoothstep(.45,.85,cover)*smoothstep(0,.28,-dot(n,r));
                float3 L=float3(dot(_MainLightPosition.xyz,x),dot(_MainLightPosition.xyz,y),dot(_MainLightPosition.xyz,z));
                // The dome shades the shoulder on its far side.
                float3 o=at-float3(0,1.575,.014);
                float past=dot(o,L), miss=sqrt(max(0,dot(o,o)-past*past));
                float open=past<0?smoothstep(.130,.165,miss):1;
                half fold=.72+.5*Noise(at*float3(42,42,42));
                float3 world=n.x*x+n.y*y+n.z*z;
                half3 light=SampleSH(world)*.85+_MainLightColor.rgb*saturate(dot(n,L))*shadow*open;
                // Cloth close under the ring lies in its contact shadow.
                light*=lerp(.42,1,smoothstep(.155,.235,length(at.xz-float2(0,.014))));
                return half4(cloth.rgb/max(.01,cloth.a)*light*fold,cover);
            }

            // Beads hang on the crown and break into runs down the sides.
            float3 Rain(float2 q,float wet)
            {
                float3 sum=0;
                [unroll] for(int k=0;k<2;k++)
                {
                    float2 g=q*(k==0?95:190)+k*37.1;
                    float2 id=floor(g);
                    float2 h=Hash2(id);
                    float life=_DomeRain.x*(.04+.09*h.x)+h.y*17, age=frac(life);
                    float2 place=Hash2(id+floor(life)*3.7);
                    float r=step(Hash2(id+floor(life)*1.9+5).x,wet*.75)*(.12+.22*place.x)*
                        smoothstep(0,.05,age)*(1-smoothstep(.6,1,age));
                    float2 d=frac(g)-(.3+.4*place);
                    float m=smoothstep(r,r*.7,length(d))*step(.01,r);
                    if(m>sum.z) sum=float3(d/max(r,.01),m);
                }
                float2 g=q*float2(46,5.5);
                float column=floor(g.x), seed=Hash2(float2(column,3.1)).x;
                float fall=_DomeRain.x*(.35+.6*seed)+seed*19;
                g.y+=fall+.16*sin(fall*5.1+seed*6);
                float2 h=Hash2(float2(column,floor(g.y))+9.7);
                float here=step(h.y,.75*wet-.05), along=frac(g.y);
                float2 d=float2((frac(g.x)-.5-.2*(h.x-.5)-.09*sin(q.y*70+seed*31))/46,(along-.2)/5.5);
                float r=.0021+.0012*h.x, m=here*smoothstep(r,r*.6,length(d*float2(1,d.y>0?.5:.85)));
                if(m>sum.z) sum=float3(d/r,m);
                float trail=here*step(.2,along)*(1-smoothstep(.3,.95,along))*smoothstep(.0015,.0004,abs(d.x))*.5;
                if(trail>sum.z) sum=float3(d.x*700,0,trail);
                return sum;
            }

            half4 Shade(Pane i,bool front : SV_IsFrontFace) : SV_Target
            {
                float left=Raise(i);
                #if CROWD
                    #ifdef _CROWD_LOOSE
                        Fray(i.positionCS.xy,i.share);
                    #endif
                    uint worn=i.worn;
                #else
                    uint worn=unity_RendererUserValue;
                #endif
                float wet=((worn>>8)&255)/255.0;
                bool outside=(worn>>24)&1;
                float3 v=GetWorldSpaceNormalizeViewDir(i.p), n=normalize(i.n);
                float2 screen=GetNormalizedScreenSpaceUV(i.positionCS);
                float3 q=i.rest;
                // World directions of the wearer's own axes.
                #if CROWD
                    float3 x=Turn(i.turn,float3(1,0,0)), y=Turn(i.turn,float3(0,1,0)), z=Turn(i.turn,float3(0,0,1));
                #else
                    float3 x=normalize(mul((float3x3)UNITY_MATRIX_M,_Rest[0].xyz));
                    float3 y=normalize(mul((float3x3)UNITY_MATRIX_M,_Rest[1].xyz));
                    float3 z=normalize(mul((float3x3)UNITY_MATRIX_M,_Rest[2].xyz));
                #endif
                float3 L=_MainLightPosition.xyz;
                float shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.p+n*.02));
                half3 sun=_MainLightColor.rgb*shadow;
                float footprint=max(length(ddx(q)),length(ddy(q)));

                // Unrolled coordinates in metres for marks on the glass.
                float3 up=float3(q.x,q.y-1.56,q.z-.012);
                float polar=acos(clamp(up.y/max(.01,length(up)),-1,1));
                float turn=atan2(up.x,up.z);
                float2 sheet=float2(turn*.150,-polar*.165);

                // Gloves and cloths leave faint arcs. They only show in glare.
                float smear=smoothstep(.40,.85,Noise(q*float3(23,15,23)))*(.4+.6*Noise(q*float3(70,260,70)));
                float fine=saturate(1.6-footprint*1500);
                float dust=smoothstep(1.555,1.450,q.y+.03*smear)*(.35+.65*Noise(q*41));
                dust*=lerp(.45,smoothstep(.45,.75,Noise(q*900)),fine)*(1-.8*wet);

                half3 rain=0;
                [branch] if(wet>.01)
                {
                    rain=Rain(sheet,wet)*float3(1,1,smoothstep(.0,.35,polar));
                    float3 side=normalize(z*-up.x+x*up.z);
                    float3 fall=normalize(cross(side,n));
                    n=normalize(n+(side*rain.x+fall*(fall.y<0?-rain.y:rain.y))*rain.z*.34);
                }

                float nv=saturate(dot(n,v)), rim=pow(1-nv,4);
                float3 r=reflect(-v,n);
                float spread=max(length(ddx(r)),length(ddy(r)))*.55;
                float rough=.0008+.003*smear;

                half3 scene=Around(i.p,r,rough,spread,outside,screen);
                float3 local=float3(dot(r,x),dot(r,y),dot(r,z));
                [branch] if(local.y<.3)
                {
                    half4 body=Body(q,local,x,y,z,shadow);
                    scene=lerp(scene,body.rgb,body.a);
                }

                // A smoked shell with a vapour-deposited coat. Face on it keeps
                // well under half of the light, so shade goes deep and nothing
                // inside shows. It closes to a mirror only at the very edge.
                float graze=smoothstep(.42,.05,nv);
                half3 coat=lerp(half3(.415,.382,.340),half3(.95,.95,.94),graze*graze);
                float path=sqrt(1-(1-nv*nv)*.52);
                half3 film=.5+.5*cos(6.2832*(float3(1.55,1.86,2.24)*path*1.5+float3(.02,.10,.22)));
                coat*=lerp(1,.74+.52*film,.55*smoothstep(.70,.15,nv));
                // Dark glass swallows what is dim beside the daylight first.
                half3 ambient=SampleSH(n);
                half level=dot(scene,half3(.3,.6,.1))/max(.01,dot(ambient,half3(.3,.6,.1)));
                half3 color=scene*coat*lerp(.62,1,smoothstep(0,.9,level));

                // The inner wall returns a second, fainter picture. The glass
                // between shifts it sideways, and most of all near the edge.
                float3 skew=v-n*nv;
                float3 inner=reflect(-v,normalize(n+skew*(.060/(.22+nv))));
                float second=.135*smoothstep(.02,.30,nv);
                color+=second*half3(1,.93,.80)*Around(i.p,inner,.004,spread,outside,screen);
                // Just inside the edge the sightline runs along the wall itself.
                color*=1-.55*smoothstep(.40,.29,nv)*smoothstep(.13,.24,nv);

                // The sun is brighter than any picture can hold.
                float off=length(r-L), px=fwidth(off);
                float disc=smoothstep(.019+px,.012-px*.5,off)*saturate(.019/max(px,.004));
                float echo=length(inner-L), ex=fwidth(echo);
                disc+=.10*second/.135*smoothstep(.024+ex,.012-ex*.5,echo)*saturate(.019/max(ex,.004));
                float glare=1.3*exp(-off*off/.0011)+.12*exp(-off/.09);
                float hair=0;
                float fade=exp(-off/.10)*(1-smoothstep(.25,.50,off));
                [branch] if(fade*fine>.01)
                    [unroll] for(int k=0;k<5;k++)
                    {
                        float2 g=sheet*(58+23*k)+k*float2(13.7,5.3), id=floor(g), h=Hash2(id+k*19.1);
                        float a=3.14159*Hash2(id+4.7+k).x;
                        float2 axis=float2(cos(a),sin(a)), d=frac(g)-.3-.4*h, f=frac(g);
                        float across=dot(d,float2(-axis.y,axis.x))+.5*(h.x-.5)*pow(dot(d,axis),2);
                        float w=max(.006,fwidth(g.x)*.6);
                        // Fade out before the next cell, or the ends show a grid.
                        float2 inside=smoothstep(0,.25,f)*smoothstep(1,.75,f);
                        float cut=smoothstep(w,0,abs(across))*inside.x*inside.y*saturate(.010/w+.25);
                        // A scratch glints where it lies across the light.
                        float3 along=normalize(axis.x*cross(n,float3(0,1,0))+axis.y*cross(cross(n,float3(0,1,0)),n)+1e-4);
                        hair+=cut*pow(1-abs(dot(along,normalize(v+L))),6)*(.3+.7*h.y);
                    }
                // Under cloud the light still falls, but no disc shows.
                half3 beam=sun*(1-smoothstep(.30,.85,_LocalSun.w));
                color+=beam*(24*disc+glare*(.05+.6*smear)+hair*fine*.20*fade);

                half3 wash=ambient+sun*saturate(dot(n,L))*.8;
                half3 soil=lerp(half3(.20,.17,.125),half3(.38,.22,.115),Aerosol(_WorldVariant));
                color=lerp(color,soil*wash,.34*dust);
                // The crown of the dome is cool enough to hold a cap of snow.
                #if CROWD
                    float snow=outside*_CrowdSnow;
                #else
                    float snow=(worn&255)/255.0;
                #endif
                [branch] if(snow>.02)
                    color=lerp(color,half3(.65,.695,.74)*wash,smoothstep(.34,.60,1.25*snow*smoothstep(.62,.97,up.y/max(.01,length(up)))+.5*(Noise(q*70)-.5)));
                float2 spot=rain.xy-float2(-.2,-.45);
                color+=rain.z*(.10*ambient+.35*sun)*exp2(-16*dot(spot,spot));
                // The ring shades the last millimetres of glass.
                color*=lerp(.28,1,smoothstep(1.4375,1.4455,q.y));

                // Ground and polished, the edge pipes light around the rim.
                float fillet=exp(-pow((dot(n,y)-.62)/.24,2));
                half3 edge=(ambient*.42*fillet+sun*(.05*fillet+5*pow(saturate(dot(n,normalize(v+L))),40)))*half3(.86,.97,.92)+
                    scene*(.10+.22*fillet+.5*rim);
                color=lerp(color,edge*lerp(.25,1,smoothstep(1.4330,1.4365,q.y)),i.cut);
                [branch] if(i.up>0)
                {
                    // Seen from inside, the shell has a dark quilted lining.
                    if(!front)
                    {
                        half quilt=.75+.25*smoothstep(.02,.16,min(frac(turn*2.6),frac(polar*2.9)));
                        color=half3(.050,.050,.054)*quilt*(ambient+sun*saturate(-dot(n,L)));
                    }
                    // The seal round the opening, with a bright line where it turns.
                    float glint=exp(-pow((left-.0052)/.0011,2));
                    half3 seal=half3(.030,.030,.032)*(ambient+sun*.6)+glint*(.22*ambient+.18*sun);
                    color=lerp(seal,color,smoothstep(.0068,.0078,left));
                }
                return half4(BlendDistanceFog(color,i.positionCS),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Shadow
            #pragma fragment Depth
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            Pane Shadow(Blown v)
            {
                Pane o=Look(v);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 light=normalize(_LightPosition-o.p);
                #else
                    float3 light=_LightDirection;
                #endif
                o.positionCS=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,o.n,light)));
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Look
            #pragma fragment Depth
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Look
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Pane i,bool front : SV_IsFrontFace) : SV_Target
            {
                Raise(i);
                #ifdef _CROWD_LOOSE
                    Fray(i.positionCS.xy,i.share);
                #endif
                return half4(PackNormalWSToTexture(normalize(front?i.n:-i.n)),0);
            }
            ENDHLSL
        }
    }
}
