Shader "Heliopause/Visor"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        ENDHLSL

        Pass
        {
            Name "Soften"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                // Overlapping bilinear taps keep a bright pixel from flickering
                // as it crosses the coarse grid.
                float2 e=_BlitTexture_TexelSize.xy;
                half3 c=0;
                [unroll] for(int y=-1;y<=1;y++)
                [unroll] for(int x=-1;x<=1;x++)
                    c+=SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,i.texcoord+float2(x,y)*1.5*e,0).rgb*
                        ((2-abs(x))*(2-abs(y))/16.0);
                return half4(min(c,60),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Glass"
            HLSLPROGRAM
            #pragma vertex Look
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D_X(_VisorSoft);
            TEXTURE2D_X(_VisorHaze);
            TEXTURE2D(_VisorIce); // when ice arrives, how high it stands, which way it leans
            SAMPLER(sampler_VisorIce);
            float4 _VisorSoft_TexelSize, _VisorHaze_TexelSize;
            float4 _VisorBreath; // fresh fog, standing film, exertion, seconds
            float4 _VisorState;  // height of the rim, rain on the glass, sway in half heights
            float4 _VisorRain;   // screen wind, runoff clock, shock of a pressure change
            float _VisorHaste;   // how far the rim runs while a shutter is open
            float _VisorDrip;    // seconds of rain on the glass
            float4 _VisorPath;   // arc wiped by a glove: middle, mean radius, half its width
            float4 _VisorSwipe;  // where it began and has come to, rain since, streaks left
            float _VisorDeep;    // metres of water over the eye
            float4 _VisorFrost;  // ice inside, how far it reached before it thawed, thaw, breath
            float4 _VisorRime;   // ice outside, and what grew where a glove was
            float _VisorSheet;   // 1 as the dome breaks the surface, 0 once the sheet has run off

            struct Eye
            {
                float4 positionCS : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                nointerpolation float3 sun : TEXCOORD1;
                nointerpolation float3 sky : TEXCOORD2;
                nointerpolation float3 near : TEXCOORD3; // light thrown back from what lies ahead, as by a lamp
            };

            half3 Scene(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,saturate(uv),0).rgb; }
            half3 Soft(float2 uv)
            {
                // A rotated square of taps hides the quarter-size grid.
                float2 e=_VisorSoft_TexelSize.xy*.6;
                return .25*(SAMPLE_TEXTURE2D_X_LOD(_VisorSoft,sampler_LinearClamp,saturate(uv+float2(e.x,.4*e.y)),0).rgb+
                    SAMPLE_TEXTURE2D_X_LOD(_VisorSoft,sampler_LinearClamp,saturate(uv-float2(e.x,.4*e.y)),0).rgb+
                    SAMPLE_TEXTURE2D_X_LOD(_VisorSoft,sampler_LinearClamp,saturate(uv+float2(-.4*e.x,e.y)),0).rgb+
                    SAMPLE_TEXTURE2D_X_LOD(_VisorSoft,sampler_LinearClamp,saturate(uv-float2(-.4*e.x,e.y)),0).rgb);
            }
            half3 Haze(float2 uv)
            {
                float2 e=_VisorHaze_TexelSize.xy*.75;
                return .25*(SAMPLE_TEXTURE2D_X_LOD(_VisorHaze,sampler_LinearClamp,saturate(uv+e),0).rgb+
                    SAMPLE_TEXTURE2D_X_LOD(_VisorHaze,sampler_LinearClamp,saturate(uv-e),0).rgb+
                    SAMPLE_TEXTURE2D_X_LOD(_VisorHaze,sampler_LinearClamp,saturate(uv+float2(e.x,-e.y)),0).rgb+
                    SAMPLE_TEXTURE2D_X_LOD(_VisorHaze,sampler_LinearClamp,saturate(uv+float2(-e.x,e.y)),0).rgb);
            }

            Eye Look(Attributes v)
            {
                Varyings full=Vert(v);
                Eye o;
                o.positionCS=full.positionCS;
                o.texcoord=full.texcoord;
                // Sample clear of the wearer's own helmet, which casts a shadow
                // over the eye. Light from behind the head never reaches the glass.
                float3 sun=_MainLightPosition.xyz;
                float lit=0;
                [unroll] for(int k=1;k<=3;k++)
                    lit+=MainLightRealtimeShadow(TransformWorldToShadowCoord(_WorldSpaceCameraPos+sun*(.3*k)));
                o.sun=_MainLightColor.rgb*(lit/3)*smoothstep(-.35,.15,dot(sun,-UNITY_MATRIX_V[2].xyz));
                // Water has scattered the beam before it reaches the glass.
                if(_VisorDeep>.02) o.sun*=.12*exp(-.3*_VisorDeep);
                o.sky=(Haze(float2(.5,.8))+Haze(float2(.2,.66))+Haze(float2(.8,.66)))/3;
                o.near=max(0,Haze(float2(.5,.42))-.6*o.sky);
                return o;
            }

            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float2 Hash2(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.xx+q.yz)*q.zy);
            }
            float Noise(float2 p)
            {
                float2 c=floor(p), f=p-c;
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(c),Hash(c+float2(1,0)),f.x),lerp(Hash(c+float2(0,1)),Hash(c+1),f.x),f.y);
            }
            float Clumps(float2 p)
            {
                return (Noise(p)*4+Noise(p*2.07+11)*2+Noise(p*4.3+31))/7;
            }

            // A field of round droplets. Returns the lens normal and coverage.
            float3 Droplets(float2 p,float amount,float swell)
            {
                float2 c=floor(p);
                float3 result=0;
                [unroll] for(int y=0;y<=1;y++)
                [unroll] for(int x=0;x<=1;x++)
                {
                    float2 id=c+float2(x,y)-step(frac(p),.5);
                    float2 h=Hash2(id);
                    float keep=Hash(id+71.3);
                    float r=swell*(.16+.32*frac(keep*7.7))*smoothstep(0,.3,amount-keep);
                    float2 d=p-id-.12-.76*h;
                    float m=smoothstep(r,r*.55,length(d))*step(.001,r);
                    if(m>result.z) result=float3(d/max(r,.01),m);
                }
                return result;
            }

            // Where p lies on a wiped arc: distance inside its edge, radius, angle.
            float3 Arc(float2 p)
            {
                float2 d=p-_VisorPath.xy;
                float r=length(d), a=atan2(d.x,d.y);
                float ragged=Noise(float2(a*11,r*4))-.5;
                float across=_VisorPath.w-abs(r-_VisorPath.z);
                float along=min((a-_VisorSwipe.x)*sign(_VisorSwipe.y-_VisorSwipe.x),(_VisorSwipe.y-a)*sign(_VisorSwipe.y-_VisorSwipe.x))*r;
                return float3(min(across,along)+.07*ragged,r,a);
            }
            // The water left on the glass at p. A drop asks for its own middle, or
            // the edge of the wipe would cut it. That only matters near the edge,
            // so inside is where the pixel lies.
            float Water(float2 p,float inside)
            {
                [branch] if(abs(inside)<.2) inside=Arc(p).x;
                return lerp(_VisorState.y,_VisorSwipe.z,smoothstep(-.015,.03,inside));
            }

            // A glove leaves threads of water along its path, and beads where
            // it pushed the rest aside. They break up as they dry.
            float3 Streaks(float2 p,float3 arc)
            {
                float left=_VisorSwipe.w;
                float3 sum=0;
                float2 outward=(p-_VisorPath.xy)/max(arc.y,.01);
                [unroll] for(int k=0;k<2;k++)
                {
                    float g=(arc.y+.02*Noise(float2(arc.z*2.7,k*7+3)))*(k==0?21:47)+k*9.3;
                    float id=floor(g);
                    float2 h=Hash2(float2(id,k*5+2.3));
                    float thick=smoothstep(0,.5,1.3*left-.7*h.x-.75*Noise(float2(arc.z*(6+9*h.y),id*3.7)))*smoothstep(0,.05,arc.x);
                    float x=(frac(g)-.3-.4*h.y)/max((.10+.18*h.y)*thick,.004);
                    float m=thick*smoothstep(1,.45,abs(x))*(k==0?.55:.4);
                    if(m>sum.z) sum=float3(outward*(.35*x),m);
                }
                float ridge=smoothstep(.085,.01,abs(arc.x-.01));
                float3 bead=Droplets(p*21+float2(Noise(p*9),Noise(p*9+5))*.5,left*(.15*step(0,arc.x)+.85*ridge),.95);
                if(bead.z>sum.z) sum=bead;
                return sum;
            }

            // Beads grow where rain lands and break into runs that drag a wake.
            float3 Rain(float2 p,float2 wind,float inside)
            {
                float3 sum=0;
                [unroll] for(int k=0;k<2;k++)
                {
                    float2 g=p*(k==0?9:19)+k*37.1;
                    float2 id=floor(g);
                    float2 h=Hash2(id);
                    float life=_VisorDrip*(.05+.11*h.x)+h.y*17;
                    float age=frac(life);
                    float2 place=Hash2(id+floor(life)*3.7);
                    float2 d=frac(g)-(.25+.5*place);
                    // Each one shrinks as it dries, the first ones early.
                    float here=smoothstep(0,.10,.82*Water(p-d/(k==0?9:19),inside)-Hash(id+floor(life)*1.9+5));
                    d+=.10*(float2(Noise(g*5),Noise(g*5+9))-.5);
                    d.y*=.86;
                    float r=here*(.09+.17*place.x)*smoothstep(0,.04,age)*(1-smoothstep(.55,1,age));
                    float m=smoothstep(r,r*.72,length(d))*step(.004,r);
                    if(m>sum.z) sum=float3(d/max(r,.01),m);
                }
                // Lean the tracks with the wind across the glass.
                float2 lean=float2(p.x+p.y*clamp(wind.x*1.6,-1.1,1.1),p.y);
                float2 g=lean*float2(5.5,.62);
                float column=floor(g.x);
                float seed=Hash(float2(column,3.1));
                float fall=_VisorRain.z*(.22+.4*seed)+seed*19;
                g.y+=fall+.16*sin(fall*5.1+seed*6);
                float2 id=float2(column,floor(g.y));
                float2 h=Hash2(id+9.7);
                float along=frac(g.y);
                float meander=.5+.23*(h.x-.5)+.07*sin(lean.y*9+seed*31)+.03*sin(lean.y*23+seed*7);
                float2 d=float2((frac(g.x)-meander)/5.5,(along-.22)/.62);
                float head=length(d*float2(1,d.y>0?.45:.8));
                float here=smoothstep(0,.10,.9*Water(p-d,inside)-.08-h.y);
                float r=(.026+.014*h.x)*max(here,.01);
                float m=here*smoothstep(r,r*.7,head);
                if(m>sum.z) sum=float3(d*float2(1,.6)/r,m);
                // A wake of thinning beads stays behind the drop.
                here=smoothstep(0,.10,.9*Water(p,inside)-.08-h.y);
                float trail=here*step(.24,along)*(1-smoothstep(.3,.97,along));
                float beadY=frac(lean.y*17+seed)-.5;
                float2 q=float2(d.x*17,beadY);
                float w=trail*smoothstep(.27,.12,length(q)*(1+.6*along));
                if(w>sum.z) sum=float3(q*3.4,w);
                float film=trail*smoothstep(.017,.004,abs(d.x))*.35;
                if(film>sum.z) sum=float3(d.x*48,0,film);
                return sum;
            }

            // Hairlines are only bright where they lie across the light.
            float Scratches(float2 p,float2 sun)
            {
                float glint=0;
                [unroll] for(int k=0;k<3;k++)
                {
                    float2 g=p*(1.5+1.1*k)+k*float2(13.7,5.3);
                    float2 id=floor(g), h=Hash2(id+k*19.1);
                    float a=3.14159*Hash(id+4.7+k);
                    float2 axis=float2(cos(a),sin(a)), d=frac(g)-.3-.4*h;
                    float across=dot(d,float2(-axis.y,axis.x))+.16*h.x*pow(dot(d,axis),2);
                    float w=max(.0016,fwidth(g.x)*.6);
                    float hair=smoothstep(w,0,abs(across))*smoothstep(.42,.1,abs(dot(d,axis))/(.4+h.y));
                    float2 away=normalize(p-sun+.0001);
                    glint+=hair*pow(1-abs(dot(away,axis)),3)*(.35+.65*h.y);
                }
                return glint;
            }

            // The rim of the glass as one line, from left to right below the view and
            // up both sides, with wide round corners. Returns the way along it, the
            // distance from it and how far ice may get there.
            float3 Rim(float2 p,float aspect)
            {
                const float R=.62;
                float side=p.x<0?-1:1;
                float2 q=float2(abs(p.x)-(aspect-R),-p.y-(1-R));
                float along,away;
                if(q.x>0 && q.y>0) { along=R*atan2(q.x,q.y); away=R-length(q); }
                else if(q.x>q.y) { along=R*1.5708-q.y; away=R-q.x; }
                else { along=q.x; away=R-q.y; }
                float reach=lerp(1,.30,smoothstep(-.35,.95,along))*(1-smoothstep(-.45,.65,p.y));
                float s=side*(along+aspect-R);
                return float3(s,away,reach*(.80+.20*sin(s*2.3+1)*sin(s*5.1+.4)));
            }

            // Snow and drops that froze to the outside: a crust of grains, dull and
            // white, thick at the rim and crumbling towards the middle.
            half3 Crust(half3 color,float2 uv,float2 p,float3 rim,float2 light,float forward,Eye i)
            {
                float amount=_VisorRime.x;
                [branch] if(_VisorPath.w>0) amount=lerp(amount,_VisorRime.y,smoothstep(-.03,.05,Arc(p).x));
                // It builds up on the side that the wind comes from.
                amount*=rim.z*(1-.35*clamp(_VisorRain.x*p.x,-1,1));
                float edge=.62*(Clumps(p*float2(6.3,8.1)+3)-.5)+.10*(Noise(p*47)-.5);
                float age=amount-rim.y/.34-edge*saturate(amount*4);
                [branch] if(age<-.02) return color;
                float grain=Noise(p*88)*.6+Noise(p*171+7)*.4;
                float shade=grain-Noise((p+light*.006)*88)*.6-.2;
                float cover=smoothstep(-.02,.10,age)*smoothstep(.62,.30,grain-1.6*age);
                float deep=saturate(age*2.2);
                half3 lit=.98*max(i.sky,Haze(uv))+i.sun*(.035+.30*forward)+.25*i.near;
                lit*=.84+.60*shade;
                return lerp(color,lerp(Soft(uv),lit,.62+.34*deep),cover*(.55+.40*deep));
            }

            // Breath that froze to the inside. Needles and feathers are clear ice: they
            // bend what is behind them, gather light along their ridges and flash where
            // a face happens to stand right for the sun. The film between them scatters.
            half3 Feathers(half3 color,float2 uv,float2 p,float3 rim,float2 toSun,float2 light,float forward,Eye i)
            {
                float4 ice=SAMPLE_TEXTURE2D_LOD(_VisorIce,sampler_VisorIce,float2(rim.x/6.4+.5,rim.y/.80),.8); // far out of focus, this close to the eye
                // Out in the corners, beyond the round of the rim, older ice lies across.
                [branch] if(rim.y<.05)
                {
                    float2 q=float2(p.x*.83+p.y*.56,p.y*.83-p.x*.56);
                    float4 old=SAMPLE_TEXTURE2D_LOD(_VisorIce,sampler_VisorIce,float2(q.x/6.4+.31,.03+.16*abs(frac(q.y*1.5)*2-1)),.8);
                    old.r*=.8;
                    ice=lerp(old,ice,smoothstep(-.02,.05,rim.y));
                }
                float thaw=_VisorFrost.z;
                float age=_VisorFrost.x*rim.z-ice.r;
                // Fresh mist spreads just past the needles. It also scatters light
                // out of view, so it still shows when sky and snow are equally bright.
                float pulse=_VisorFrost.w*smoothstep(.02,.10,_VisorFrost.x*rim.z);
                float puff=smoothstep(-.10-.12*pulse,0,age)*(1-smoothstep(0,.03,age));
                color=lerp(color,.55*lerp(Haze(uv),i.sky,.30),.40*pulse*puff);

                // Where it has thawed, water hangs in beads and runs down to the rim.
                float melted=smoothstep(0,.05,_VisorFrost.y*rim.z-ice.r)*smoothstep(.02,-.01,age);
                [branch] if(melted>.01)
                {
                    float3 bead=Droplets(p*34+.4*float2(Noise(p*9),Noise(p*9+4)),.75,.9);
                    float column=floor(p.x*13);
                    float2 h=Hash2(float2(column,5.7));
                    float down=frac(_VisorBreath.w*(.10+.12*h.x)+h.y);
                    float2 d=float2((frac(p.x*13)-.3-.4*h.x)/13+.004*sin(rim.y*60+h.y*9),rim.y-lerp(.34,-.03,down)*_VisorFrost.y*rim.z);
                    float drop=smoothstep(.013,.007,length(d*float2(1,d.y>0?.45:.9)));
                    float trail=smoothstep(.006,.002,abs(d.x))*smoothstep(0,.02,d.y)*smoothstep(.16,.02,d.y);
                    if(drop>bead.z) bead=float3(d*70,drop);
                    if(trail*.5>bead.z) bead=float3(d.x*120,0,trail*.5);
                    half3 clear=Scene(uv-bead.xy*.022);
                    float2 spot=bead.xy-float2(-.25,.5);
                    clear=clear*(1.03-.4*dot(bead.xy,bead.xy)*.5)+(.4*i.sky+.2*i.sun)*exp2(-20*dot(spot,spot));
                    color=lerp(color,clear,saturate(bead.z)*melted*.85);
                }

                float cover=smoothstep(-.012,.030,age);
                [branch] if(cover<=0) return color;
                float2 lean=(ice.ba-.5)*2;
                float ridge=saturate(ice.g*2.1), deep=saturate(age*2.4);
                float body=lerp(.16+.56*deep,1,ridge)*(1-.45*thaw);
                half3 haze=Haze(uv);
                // The edges of a crystal part the colours of what is behind.
                float2 off=lean*.030;
                half3 through=Soft(uv+off);
                through=half3(Soft(uv+off*1.25).r,through.g,Soft(uv+off*.75).b);
                half3 glow=.92*max(i.sky,haze)+.25*i.near+i.sun*(.03+.42*forward);
                float relief=dot(lean,light);
                glow*=.80+.95*relief+.42*ridge;
                half3 look=lerp(through*(1-.12*ridge),glow,saturate(.34+.30*deep+.45*ridge)*(1-.5*thaw));
                color=lerp(color,look,cover*body*.94);

                // Faces of the crystals, each turned its own way.
                float2 g=p*120, id=floor(g);
                float2 h=Hash2(id)-.5, at=frac(g)-.5-.4*h;
                float face=smoothstep(.45,.05,length(at))*smoothstep(.15,.6,ridge)*(1-thaw);
                float2 m=lean*.5+h*1.5-toSun*.42;
                half3 tint=.65+.35*cos(6.2832*(Hash(id+3.3)+float3(0,.33,.67)));
                color+=i.sun*tint*(exp2(-70*dot(m,m))*face*cover*.55);
                m=lean*.5+h*1.5-float2(-.1,.55);
                color+=(i.near*.8+i.sky*.2)*(exp2(-60*dot(m,m))*face*cover);
                return color;
            }

            half4 Frag(Eye i) : SV_Target
            {
                float2 uv=i.texcoord;
                float aspect=_ScreenParams.x/_ScreenParams.y;
                // Half screen heights, so zooming the eye leaves the glass alone.
                float2 screen=(uv*2-1)*float2(aspect,1);
                float2 p=screen-_VisorState.zw;
                half3 clear=Scene(uv);

                // The shell turns about the ears, so its rim crosses the view as
                // a line that bows away from the middle. It is a hand's width
                // from the eye, far out of focus, and it is gone in a third of a
                // second. Everything on the glass rides up with it.
                float rim=_VisorState.x*(1+.09*screen.x*screen.x), over=screen.y-rim;
                float blur=.028+_VisorHaste;
                float glass=smoothstep(-blur,blur,over);
                float gasket=smoothstep(-.14-blur,-.14+blur,over)*(1-glass);
                [branch] if(glass+gasket<=0) return half4(clear,1);
                p.y-=_VisorState.x+1.35;

                // A bubble has no frame. Its glass is only noticed where the
                // sightline starts to graze it, far out towards the corners.
                float2 reach=p/float2(aspect,1);
                float2 outward=normalize(p+.0001);
                float far=smoothstep(.62,1.42,length(reach));

                float3 ray=normalize(mul((float3x3)UNITY_MATRIX_I_V,
                    float3((uv*2-1)/float2(UNITY_MATRIX_P[0][0],abs(UNITY_MATRIX_P[1][1])),-1)));
                float facing=saturate(dot(ray,_MainLightPosition.xyz));
                float3 view=mul((float3x3)UNITY_MATRIX_V,_MainLightPosition.xyz);
                float2 sunAt=view.xy/max(.05,-view.z)*abs(UNITY_MATRIX_P[1][1]);

                // Curved glass bends the view slightly as it turns away.
                float2 bend=outward*far*far*.007*float2(1/aspect,1);
                half3 color=far>0?Scene(uv-bend):clear;

                // The sea slides off a dome as one sheet. Its ragged upper lip
                // falls across the view and tears into tongues on the way.
                [branch] if(_VisorSheet>.004)
                {
                    float gone=1-_VisorSheet;
                    float2 flow=float2(p.x*2.6+.35*sin(p.y*2.1+5*gone),p.y*.55+2.4*gone);
                    float body=Noise(flow)*.62+Noise(flow*float2(2.3,1.7)+9)*.38;
                    float lip=1.25-3.1*gone*(.55+.9*Noise(float2(p.x*3.1,2.7)));
                    float sheet=smoothstep(.10,-.14,p.y-lip)*(1-smoothstep(.55,1,gone));
                    float2 e=float2(.07,0);
                    float2 slope=float2(Noise(flow+e)-Noise(flow-e),Noise(flow+e.yx)-Noise(flow-e.yx))*3.2;
                    float rim=exp(-pow((p.y-lip)*16,2))*(1-gone);
                    float2 off=(slope*.016+float2(0,rim*.030))*float2(1/aspect,1);
                    half3 through=lerp(Scene(uv+off),Soft(uv+off*1.6),.25+.35*body);
                    through*=.93+.16*slope.y;
                    through+=(.30*i.sky+.20*i.sun)*pow(saturate(.5+.9*slope.y),6)*.5+rim*.10*i.sky;
                    color=lerp(color,through,sheet*.96);
                }

                float3 lens=0;
                [branch] if(max(_VisorState.y,_VisorSwipe.w)>.001)
                {
                    float3 arc=float3(-1,0,0);
                    [branch] if(_VisorPath.w>0) arc=Arc(p);
                    [branch] if(arc.x<.2 || _VisorSwipe.z>0) lens=Rain(p,_VisorRain.xy,arc.x);
                    [branch] if(_VisorSwipe.w>0 && arc.x>-.1)
                    {
                        float3 streak=Streaks(p,arc);
                        if(streak.z>lens.z) lens=streak;
                    }
                    // Each bead is a short lens that shows the scene inverted.
                    half3 through=lerp(Scene(uv-lens.xy*.030),Soft(uv-lens.xy*.05),.35);
                    float rim=saturate(dot(lens.xy,lens.xy));
                    half3 bead=through*(1.04-.62*rim*rim);
                    float2 spot=lens.xy-float2(-.25,.5);
                    bead+=(.5*i.sky+i.sun*.25)*exp2(-22*dot(spot,spot));
                    color=lerp(color,bead,lens.z*.93);
                }

                // Ice stands on the glass and does not trail the head as water does.
                float2 still=screen-float2(0,_VisorState.x+1.35);
                float3 edge=0;
                [branch] if(max(_VisorFrost.y,_VisorRime.x)>.002)
                {
                    edge=Rim(still,aspect);
                    [branch] if(_VisorRime.x>.002 && edge.y<.5 && edge.z>0)
                    {
                        float forward=.0312/pow(max(.02,1.608-1.56*facing),1.5);
                        color=Crust(color,uv,still,edge,normalize(sunAt-screen+.0001),forward,i);
                    }
                }

                // Skin oil left by gloves and cloths. It shows against light and
                // changes where the breath can hold.
                float grease=Clumps(p*float2(2.1,3.4)+float2(.8*p.y,0));
                float wipe=Noise(float2(dot(p,float2(.42,.91))*34,dot(p,float2(.91,-.42))*1.7));
                float smear=smoothstep(.42,.86,grease)*(.45+.55*wipe)*(1+.8*far);
                float c=facing;
                float halo=.030*pow(c,5)+.10*pow(c,40);
                color+=i.sun*halo*(.22+1.5*smear);
                float glare=.55*pow(c,14)+.10*pow(c,3);
                [branch] if(glare>.004) color+=i.sun*glare*Scratches(p,sunAt);

                // Air washed up over the glass holds the breath down against the
                // ring. A level line on a dome bows across the view, so the
                // fog ends on an arc: a tenth of the view at rest and a fifth
                // after a sprint.
                float bow=(p.y+1+.075*p.x*p.x)/(.10+.34*_VisorBreath.x*_VisorBreath.x);
                float2 drift=float2(.03,-.05)*_VisorBreath.w;
                float cloud=.5, fog=0;
                // The foot of the glass never dries. It only shows on the way up.
                [branch] if(p.y<-1)
                {
                    cloud=Clumps(p*float2(3.1,4.2));
                    fog=.21*smoothstep(-1.02,-1.30,p.y+.10*(cloud-.5))*(.7+.6*cloud);
                }
                // Exertion keeps to a low arc of the glass, seven tenths as thick.
                float veil=lerp(.70,1,_VisorRain.w);
                [branch] if(bow<1.3)
                {
                    cloud=Clumps(p*float2(3.1,4.2)+drift);
                    fog+=(.40*_VisorBreath.x+.06*_VisorBreath.y)*(1-smoothstep(.35,1,bow+.30*(cloud-.5)))*(.82+.36*cloud+.22*smear);
                }
                // A change of pressure takes the whole dome.
                [branch] if(_VisorRain.w>.004)
                {
                    float2 mouth=(p-float2(.03,-1.02))/float2(1.02,.78);
                    float plume=exp(-1.35*dot(mouth,mouth));
                    float cold=exp(-3.1*max(0,p.y+1+.16*(1-p.x*p.x)))+.55*smoothstep(.55,1.1,length(p))*smoothstep(.75,-.55,p.y);
                    cloud=Clumps(p*1.9+drift);
                    float breach=(1.18*_VisorBreath.x*plume+_VisorBreath.y*(.95*cold+.42*plume))*(.74+.52*cloud+.22*smear);
                    // Always leave a usable window around the crosshair.
                    breach*=lerp(.42,1,smoothstep(.10,.62,length(p*float2(.72,1))));
                    fog=max(fog,breach*_VisorRain.w);
                }
                [branch] if(fog>.015)
                {
                    float ragged=Noise(p*13+drift*3)*.6+Noise(p*37)*.4-.5;
                    float film=smoothstep(.05,.56,fog+.16*(cloud-.5)+.10*ragged*smoothstep(.02,.2,fog));
                    half3 soft=Soft(uv), haze=Haze(uv), sky=i.sky;
                    // Only at the fringe are separate droplets far enough apart
                    // to see. Deeper in they merge and scatter as one sheet.
                    float fringe=smoothstep(.02,.20,fog)*(1-.72*smoothstep(.32,.8,film));
                    float3 fine=Droplets(p*108+.3*float2(Noise(p*17),Noise(p*17+4)),.25+.8*smoothstep(.02,.42,fog),1);
                    // Large drops need time to gather, low on the standing film.
                    float3 coarse=Droplets(p*41+7.7+.35*float2(Noise(p*9),Noise(p*9+4)),.75*smoothstep(.10,.55,_VisorBreath.y*saturate(1-bow)*(.6+.8*cloud)),.8);
                    float grain=Hash(floor(p*250));
                    half3 spread=lerp(soft,haze,smoothstep(.1,.75,film));
                    float light=lerp(.62,1,smoothstep(-1.05,-.35,p.y));
                    // Forward scattering, normalised over the sphere (g = .78).
                    float forward=.0312/pow(max(.02,1.608-1.56*c),1.5);
                    half3 glow=.80*sky+.14*haze+i.sun*(.045+.5*forward);
                    half3 mist=lerp(spread*(1-.30*film),glow*light,.62*film);
                    mist*=1+.10*film*(grain-.5)+.09*film*(cloud-.5);
                    color=lerp(color,mist,saturate(film*1.12)*veil);
                    half3 drop=lerp(Soft(uv-fine.xy*.022),glow*light,.24)*(1.05-.35*dot(fine.xy,float2(0,-.8)));
                    color=lerp(color,drop,fine.z*fringe*.58*veil);
                    drop=lerp(Soft(uv-coarse.xy*.035),glow*light,.18)*(1.02+.42*coarse.y);
                    drop+=(.22*sky+.10*i.sun)*exp2(-14*dot(coarse.xy-float2(-.2,.45),coarse.xy-float2(-.2,.45)));
                    color=lerp(color,drop,coarse.z*.62*veil);
                }

                [branch] if(_VisorFrost.y>.002 && edge.y<.40 && edge.z>0)
                {
                    float forward=.0312/pow(max(.02,1.608-1.56*c),1.5);
                    color=Feathers(color,uv,still,edge,sunAt-screen,normalize(sunAt-screen+.0001),forward,i);
                }

                // The far side of the dome is a concave mirror. It returns the
                // bright scene inverted, squeezed into a band by the curve.
                float fresnel=.010+.075*far*far;
                float2 back=.5-reach*float2(.42,.36)/(.55+.6*dot(reach,reach));
                half3 ghost=SAMPLE_TEXTURE2D_X_LOD(_VisorHaze,sampler_LinearClamp,saturate(back),0).rgb;
                color=color*(1-fresnel)+ghost*fresnel;
                // Fine dust on the outside lifts the edge of the view a little.
                float dust=far*(.35+.65*smoothstep(.3,.8,Clumps(p*3.1+5)))*(.55+.45*Noise(p*150));
                color=lerp(color,.55*i.sky+.35*ghost,.055*dust);

                // The coat takes a little of the light. It is only noticed when
                // the world below the rim is brighter and cleaner without it.
                color*=half3(.945,.955,.950);
                color=lerp(clear,color,glass);
                // A dark seal, and over it the polished foot of the glass, which
                // gathers the sky and the sun into one line.
                [branch] if(gasket+glass*step(over,.4)>.002)
                {
                    color=lerp(color,.05*i.sky+.012*i.sun,.93*gasket);
                    float foot=(over-.03)/(.020+.6*blur), dim=.034/(.020+.6*blur);
                    float along=screen.x-sunAt.x;
                    color+=exp(-foot*foot)*dim*(1.15*i.sky+.9*i.sun*exp(-along*along*2.2));
                }
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
