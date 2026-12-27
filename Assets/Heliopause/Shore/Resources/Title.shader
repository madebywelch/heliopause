Shader "Heliopause/Title"
{
    // The picture behind the menu: a world between the ship and its star, seen
    // from low orbit. Every vector is in one sky frame that looks along z, and
    // lengths there are planet radii. It reads only its own names, so the
    // landing site can get ready behind it without touching the image. Colours
    // leave tone mapped, which lets multisampling smooth the hull's edge
    // against the bright air.
    Properties
    {
        [HideInInspector] _TitleBlend("",Float)=0
        [HideInInspector] _TitleSolid("",Float)=1
    }
    SubShader
    {
        Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #pragma fragment Frag
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/TitleAir.hlsl"

        float4 _TitleEye;       // position, radians in a pixel
        float4 _TitleStar;      // direction, how much of it is clear of the ground
        float4 _TitleLens;      // half width and height of the view at one, seconds, iris
        float _TitleFlip;       // -1 where the target keeps its rows bottom up

        // The film of one camera for the sky and the ship.
        float3 Develop(float3 light)
        {
            light*=_TitleLens.w;
            // Very bright light loses its hue slowly, as film does.
            float peak=max(light.r,max(light.g,light.b));
            light=lerp(light,peak.xxx,.30*smoothstep(1.5,14,peak));
            light=light*(2.51*light+.03)/(light*(2.43*light+.59)+.14);
            return saturate(light);
        }

        // Noise of one step hides the steps an eight bit screen shows in the dark.
        float4 Finish(float3 colour,float2 pixel)
        {
            float a=frac(52.9829189*frac(dot(pixel,float2(.06711056,.00583715))));
            float b=frac(52.9829189*frac(dot(pixel+31.7,float2(.00583715,.06711056))));
            float3 print=LinearToSRGB(colour)+(a+b-1)*(1.0/255);
            return float4(SRGBToLinear(saturate(print)),1);
        }
        ENDHLSL

        Pass // sky
        {
            Name "Sky" ZWrite Off ZTest Always
            HLSLPROGRAM
            TEXTURE2D(_TitleClouds); SAMPLER(sampler_TitleClouds);
            TEXTURE2D(_TitleDetail); SAMPLER(sampler_TitleDetail);
            TEXTURE2D(_TitleDust); SAMPLER(sampler_TitleDust);
            TEXTURE2D(_TitleLoss); SAMPLER(sampler_TitleLoss);
            float4x4 _TitleGround;   // sky to the strip of ground that passes: along it, over it, across it
            float4 _TitleMoonlight;  // direction to the neighbour behind the ship, strength
            float4 _TitleAlong;      // along the edge, and how far the ground has passed
            float4 _TitleWorlds[2], _TitleHues[2];
            float4 _TitleBolts[2];   // place on the ground, strength
            float4 _TitleGlare, _TitleGlareFrom, _TitleGlint;
            static const float Power=6;

            struct Varyings { float4 pos : SV_POSITION; float2 at : TEXCOORD0; };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                float2 uv=float2((id<<1)&2,id&2);
                o.pos=float4(uv*2-1,UNITY_RAW_FAR_CLIP_VALUE,1);
                o.at=(uv*2-1)*float2(1,_TitleFlip);
                return o;
            }

            float3 Loss(float height,float mu)
            {
                return SAMPLE_TEXTURE2D_LOD(_TitleLoss,sampler_TitleLoss,
                    float2(sqrt(saturate(height/Lid)),(mu-LossSpan.x)/(LossSpan.y-LossSpan.x)),0).rgb;
            }

            float Forward(float cosine,float g)
            {
                float d=1+g*g-2*g*cosine;
                return .0796*(1-g*g)/(d*sqrt(d));
            }

            // Degrees along and across the strip that TitleMaps drew.
            float2 Chart(float3 n)
            {
                float3 q=mul((float3x3)_TitleGround,n);
                return float2(atan2(q.x,q.y),asin(clamp(q.z,-1,1)))*57.29578+float2(_TitleAlong.w,0);
            }

            // Cover and height of the cloud. fine fades as the surface turns away.
            float2 Deck(float2 chart,float2 dx,float2 dy,float fine)
            {
                float2 mass=SAMPLE_TEXTURE2D_GRAD(_TitleClouds,sampler_TitleClouds,float2(chart.x/48,(chart.y-3.5)/24),dx/float2(48,24),dy/float2(48,24)).rg;
                float2 near=SAMPLE_TEXTURE2D_GRAD(_TitleDetail,sampler_TitleDetail,chart/1.5,dx/1.5,dy/1.5).ga;
                float close=SAMPLE_TEXTURE2D_GRAD(_TitleDetail,sampler_TitleDetail,chart.yx/.6+.37,dx.yx/.6,dy.yx/.6).a;
                float fray=lerp(.5,.35*near.x+.35*near.y+.30*close,fine);
                // Thin at the rim and thicker inwards, never one flat sheet.
                return float2(smoothstep(.12,1.05,mass.x*(.40+1.2*fray)),mass.y*(.40+1.2*fray));
            }

            float3 Ground(float3 n,float3 ray,float drop,float fine)
            {
                float2 chart=Chart(n), dx=ddx(chart), dy=ddy(chart);
                float2 deck=Deck(chart,dx,dy,fine);
                float facing=dot(n,_TitleMoonlight.xyz);
                // Shade from the slope towards the light.
                float3 slope=mul((float3x3)_TitleGround,_TitleMoonlight.xyz-n*facing);
                float2 lean=normalize(slope.xz+1e-5)*max(.022,1.2*length(dy));
                float relief=clamp((deck.y-Deck(chart+lean,dx,dy,fine).y)*1.5,-.35,.45)*fine;
                float moon=saturate(facing)*_TitleMoonlight.w;
                float3 cool=float3(.60,.77,1);
                float3 sea=float3(.016,.028,.050)*moon*cool;
                // The lit edge lies on the water below it, broken by the swell.
                float swell=SAMPLE_TEXTURE2D_GRAD(_TitleDetail,sampler_TitleDetail,chart/float2(1.5,3),dx/float2(1.5,3),dy/float2(1.5,3)).a-.5;
                float path=dot(ray-_TitleStar.xyz,_TitleAlong.xyz)*57.29578;
                sea+=_TitleGlint.rgb*exp(-path*path/_TitleGlint.w)*exp(-7*drop)*saturate(.7+1.3*swell*fine);
                float3 colour=lerp(sea,float3(.60,.65,.72)*(.20+.80*deck.y+relief)*moon*cool,deck.x*.90);
                // The tops keep the star's light after the sea below has lost it.
                float mu=dot(n,_TitleStar.xyz);
                float3 last=Loss((1+8*deck.y)*Km,mu)*(saturate(mu)+.05)*Power*.5*(.3+.7*fine);
                colour+=last*lerp(float3(.03,.035,.04),(.45+.6*deck.y).xxx,deck.x);
                [loop] for(int i=0;i<2;i++)
                {
                    if(_TitleBolts[i].w<=0) continue;
                    float2 away=chart-_TitleBolts[i].xy;
                    float spread=dot(away,away)*_TitleBolts[i].z;
                    colour+=_TitleBolts[i].w*exp(-spread)*(.22+.78*deck.x)*(.45+.8*deck.y)*float3(.50,.62,1);
                }
                return colour;
            }

            // The lit shell along the line of sight, and what it leaves of the
            // light from beyond.
            float3 Air(float3 ray,float nearest,float low,float gather,out float3 through)
            {
                through=1;
                if(nearest<=0 || low>=Lid) return 0;
                float top=sqrt(max(0,(Lid-low)*(2+Lid+low)));
                bool solid=low<0;
                float bed=solid ? sqrt(max(0,-low*(2+low))) : 0;
                int steps=solid ? (bed>.2 ? 8 : 14) : 22;
                float cosine=dot(ray,_TitleStar.xyz);
                float clean=.0597*(1+cosine*cosine);
                float dusty=.80*Forward(cosine,.74)+.20*Forward(cosine,.93);
                // Deep in the shadow nothing in this column is lit.
                float3 middle=_TitleEye.xyz+ray*(nearest-bed);
                bool dark=dot(normalize(middle),_TitleStar.xyz)<-.36;
                float3 light=0;
                [loop] for(int i=0;i<steps;i++)
                {
                    float u=(i+.5)/steps, s, width;
                    if(solid)
                    {
                        u=1-u;
                        s=-(bed+(top-bed)*u*u);
                        width=(top-bed)*2*u/steps;
                    }
                    else
                    {
                        u=2*u-1;
                        s=top*u*abs(u);
                        width=top*4*abs(u)/steps;
                    }
                    float r=sqrt((1+low)*(1+low)+s*s), height=max(0,r-1);
                    float3 p=(_TitleEye.xyz+ray*(nearest+s))/r;
                    float thin=exp(-height/HR), mist=exp(-height/HM);
                    float shelf=max(0,exp(-height/OA)-exp(-height/OB));
                    float3 loss=Rayleigh*thin+Haze*mist*1.08+Ozone*shelf;
                    float3 sun=dark ? 0 : Loss(height,dot(p,_TitleStar.xyz))*(Power*gather);
                    // Light scattered more than once fills the blue of dusk.
                    float3 source=1.3*_TitleMoonlight.w*saturate(4*dot(p,_TitleMoonlight.xyz))*float3(.60,.77,1)*(.075*Rayleigh*thin+.08*Haze*mist)
                        +sun*(Rayleigh*thin*(clean+.045)+Haze*mist*dusty);
                    float3 kept=exp(-loss*width);
                    light+=through*source*(1-kept)/max(1e-5,loss);
                    through*=kept;
                }
                return light;
            }

            // Chord of a thin shell of air, seen edge on.
            float Shell(float low,float bottom,float top)
            {
                float a=sqrt(max(0,(top-low)*(2+top+low))), b=sqrt(max(0,(bottom-low)*(2+bottom+low)));
                return (a-b)*(low<0 ? 1 : 2);
            }

            // One star at most in each cell. Its light is fixed, so a finer
            // screen draws a smaller point and not a dimmer sky.
            float3 Points(float3 ray,float cells,float share,float strength)
            {
                float3 p=ray*cells, id=floor(p);
                uint3 k=(uint3)(int3)id*uint3(1597334677u,3812015801u,2798796415u);
                uint4 h=k.x+k.y+k.z+uint4(11u,71u,131u,197u);
                h=(h^(h>>16))*0x7feb352du; h=(h^(h>>15))*0x846ca68bu;
                float4 seed=(h^(h>>16))*(1.0/4294967296.0);
                float3 at=id+.3+.4*seed.xyz;
                float range=length(at);
                if(abs(range-cells)>.5 || seed.w>share) return 0;
                float3 off=ray-at/range;
                float width=max(_TitleEye.w*.74,.00034);
                float flux=min(34,pow(max(1e-4,seed.w/share),-.74));
                float t=frac(seed.w*917+seed.x*31);
                float3 tint=lerp(lerp(float3(1,.62,.36),float3(1,.88,.74),saturate(t*2)),float3(.68,.80,1),saturate(t*2-1));
                return tint*(strength*flux*exp(-dot(off,off)/(width*width)));
            }

            // Sunlight on the dust between the worlds, only while the edge hides
            // the disc.
            float3 Halo(float3 ray)
            {
                float r=max(1,length(cross(ray,_TitleStar.xyz))/Disc);
                if(dot(ray,_TitleStar.xyz)<=0) return 0;
                return float3(1,.95,.88)*(.9*pow(r,-3.2)+.20*pow(4+r,-1.25));
            }

            float3 Face(float3 ray,float low)
            {
                // The air bends light that grazes the ground, which presses the
                // disc a little flat, reddens its foot and softens its rim.
                float3 off=ray-_TitleStar.xyz*dot(ray,_TitleStar.xyz);
                float side=dot(off,_TitleAlong.xyz), up=length(off-_TitleAlong.xyz*side);
                float r=length(float2(side,up*1.14))/Disc;
                if(dot(ray,_TitleStar.xyz)<=0 || r>1.4) return 0;
                float mu=sqrt(saturate(1-r*r));
                return (1-smoothstep(.90,1.10,r))*lerp(float3(1,.42,.10),float3(1,.74,.40),saturate(low/(24*Km)))*(2.6+3.4*mu);
            }

            // A neighbour, lit from nearly behind. hue.w is how much ground shows.
            float4 Neighbour(float3 ray,float4 body,float4 hue)
            {
                float cosine=dot(ray,body.xyz), radial=length(cross(ray,body.xyz))/body.w;
                if(cosine<=0 || radial>1.03) return 0;
                float z=sqrt(saturate(1-radial*radial)), edge=max(_TitleEye.w/body.w,.004);
                float3 n=normalize((ray*cosine-body.xyz)/body.w-ray*z);
                float3 a=normalize(cross(body.xyz,float3(.3,1,.1))), b=cross(a,body.xyz);
                float2 chart=float2(atan2(dot(n,a),-dot(n,body.xyz)),asin(clamp(dot(n,b),-1,1)));
                float4 land=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,chart*float2(.13,.17)+.21,1.5);
                float4 rough=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,chart.yx*.42+.6,1);
                float bumps=((land.a-.5)*.9+(rough.a-.5)*.7+(rough.r-.3)*.25)*hue.w;
                float tone=1+.9*bumps;
                // Turned a little towards us, or the crescent is thinner than a
                // pixel. Hills along the line of night catch the light.
                float mu=dot(n,normalize(_TitleStar.xyz-body.xyz*.42))+.09*bumps;
                float day=saturate(mu*1.2);
                float3 lit=hue.rgb*tone*(day*sqrt(day)*.85+.02*smoothstep(-.10,.12,mu));
                lit+=float3(.62,.78,1)*tone*.0045*saturate(.35+dot(n,_TitleMoonlight.xyz));
                return float4(lit,1-smoothstep(1-edge,1+edge,radial));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 ray=normalize(float3(input.at*_TitleLens.xy,1));
                float pixel=_TitleEye.w;
                float nearest=-dot(_TitleEye.xyz,ray);
                float low=length(cross(_TitleEye.xyz,ray))-1;
                float foot=pixel*nearest;

                // Along the edge, in degrees from the star.
                float3 close=normalize(_TitleEye.xyz+ray*nearest);
                float2 rim=Chart(close);
                // A few far cloud tops stand up out of the line of the edge.
                float tall=0;
                if(nearest>0 && abs(low)<16*Km)
                {
                    float4 bank=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,float2(rim.x/24,.31),2);
                    float4 heads=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,float2(rim.x/6,.77),1.5);
                    tall=8*Km*smoothstep(.56,.80,bank.a)*(.45+.55*heads.a+.25*heads.r);
                }
                float solid=nearest>0 ? 1-smoothstep(-.6*foot,.6*foot,low-tall) : 0;

                // The glow belongs to the place where the star is.
                float along=dot(ray-_TitleStar.xyz,_TitleAlong.xyz)*57.29578;
                float gather=(exp(-along*along/120)*.90+.10)*(1+2.6*exp(-along*along/20));
                float3 through;
                float3 air=Air(ray,nearest,low,gather,through);
                if(low>0 && nearest>0)
                {
                    // Thin uneven sheets of haze, and one high silver one.
                    float up=low/Km;
                    float drift=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,float2(rim.x/48,.13),3).g-.5;
                    float2 at=float2(rim.x/16,.57);
                    float uneven=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,at,3).a;
                    float4 sheets=(up-float4(9,14.5,20.5,28)-float4(2.5,-3,3.5,-4)*drift)/float4(.75,.9,.8,1.3);
                    float layers=dot(exp(-sheets*sheets),float4(-.22,.26,-.16,.15)*float4(uneven,1-uneven,uneven,1-uneven)*1.8);
                    air*=1+layers;
                    // Red under blue reads as violet, which dusk from here never is.
                    float cold=smoothstep(3,15,up)*saturate((air.b-air.g)/max(1e-5,air.b));
                    air.r*=1-.62*cold;
                    air.g+=.08*cold*air.b;
                    // High up the light thins to a dark grey blue.
                    float level=dot(air,float3(.30,.50,.20));
                    air=lerp(air,level*float3(.74,.90,1.12),.55*smoothstep(8,30,up))*exp(-max(0,up-18)/24);
                    float veil=(up-57-5*drift)/2.1;
                    float ripples=SAMPLE_TEXTURE2D_LOD(_TitleDetail,sampler_TitleDetail,float2(rim.x/8,up/70),2).g;
                    air+=float3(.55,.70,.86)*.012*exp(-veil*veil*.25)*smoothstep(.10,.95,ripples)*Loss(57*Km,max(-.10,dot(close,_TitleStar.xyz)));
                }

                float3 colour=0;
                if(solid<1)
                {
                    float2 window=ray.xy/ray.z/float2(.72,.40)*.5+.5;
                    // The way down turns towards the rim of this picture.
                    float2 inside=saturate(5-5*abs(window*2-1));
                    float3 far=SAMPLE_TEXTURE2D_LOD(_TitleDust,sampler_TitleDust,window,0).rgb*inside.x*inside.y;
                    float3 space=.030*far*far;
                    float crowd=saturate(3*dot(far,.33));
                    space+=1.35*(Points(ray,31,.13,.034)+Points(ray.zxy,73,.08+.12*crowd,.013)+Points(ray.yzx,171,.03+.45*crowd,.0055));
                    space+=Halo(ray)*.55;
                    [loop] for(int i=0;i<2;i++)
                    {
                        float4 body=Neighbour(ray,_TitleWorlds[i],_TitleHues[i]);
                        space=lerp(space,body.rgb,body.a);
                    }
                    space+=Face(ray,low);
                    // A pixel on the edge sees space through both halves of the air.
                    colour=space*(1-solid)*(low<0 ? through : 1);
                }
                if(solid>0)
                {
                    float drop=sqrt(max(1e-6,-min(low,0)*(2+low)));
                    float range=nearest-drop;
                    float3 n=normalize(_TitleEye.xyz+ray*range);
                    // The surface turns edge on towards the limb. Its detail goes
                    // before it can smear, and haze covers the last of it.
                    float fine=smoothstep(.05,.24,drop);
                    colour+=solid*Ground(n,ray,drop,fine)*smoothstep(.0,.085,drop);
                }
                colour=colour*through+air;
                if(nearest>0)
                {
                    // Oxygen glows faintly all night, high above the weather.
                    colour+=float3(.40,.60,.30)*(Shell(low,50*Km,64*Km)*.010+Shell(low,54*Km,60*Km)*.012);
                }
                // The eye scatters a little of the star. Nothing with an edge.
                float bright=length(cross(ray,_TitleGlareFrom.xyz))/Disc;
                if(dot(ray,_TitleGlareFrom.xyz)>0) colour+=_TitleGlare.rgb*(.55/(1+bright*bright*.35)+.055*exp(-bright*.32)+.014*exp(-bright*.09));
                return Finish(Develop(max(0,colour)),input.pos.xy);
            }
            ENDHLSL
        }

        Pass // ship, its glass and the figure in it
        {
            Name "Ship" Blend One [_TitleBlend] ZWrite [_TitleSolid] ZTest LEqual
            HLSLPROGRAM
            float4x4 _TitleClip, _TitlePose; // ship to screen, ship to sky in metres
            float4 _TitleCentre, _TitleReach, _TitleNeck; // the model's box, and the figure's neck with its turn
            float4 _TitleFill, _TitleFillFrom;  // cool light of the neighbour behind the viewer
            float4 _TitleBand, _TitleBandFrom;  // the lit air: colour, and where it is brightest
            float4 _TitleSea, _TitleDown;       // blue from below, and the way down with the sine of the edge
            float4 _TitleBeam;                  // the star's own light, once it is up
            float4 _TitleShow;                  // how much of this hull is there, lamp strength, glass

            struct Attributes
            {
                float4 at : POSITION;
                float4 normal : NORMAL;
                float4 paint : TEXCOORD0; // root of the colour, contact shade
                float4 lamp : TEXCOORD1;  // root of the cabin's light, roughness
                float4 kind : TEXCOORD2;  // metal, glow, which part, how open right at the surface
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                // Taken at each sample. In the middle of a pixel that a sliver
                // of trim only grazes, they would run far out of range.
                sample float3 at : TEXCOORD0;
                sample float3 normal : TEXCOORD1;
                sample float4 paint : TEXCOORD2;
                sample float4 lamp : TEXCOORD3;
                sample float4 kind : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p=_TitleCentre.xyz+v.at.xyz*_TitleReach.xyz, n=v.normal.xyz;
                if(v.kind.z>.5)
                {
                    // The head turns on its neck and nothing else moves.
                    float s, c;
                    sincos(_TitleNeck.w,s,c);
                    float3 d=p-_TitleNeck.xyz;
                    p=_TitleNeck.xyz+float3(c*d.x+s*d.z,d.y,c*d.z-s*d.x);
                    n=float3(c*n.x+s*n.z,n.y,c*n.z-s*n.x);
                }
                o.pos=mul(_TitleClip,float4(p,1));
                o.pos.y*=_TitleFlip;
                // Two paints in one plane would take turns from frame to frame.
                // A few millimetres by paint settle which of them is in front.
                o.pos.z*=1+3e-5*frac(dot(v.paint.rgb,float3(37.1,17.3,71.9)));
                o.at=mul(_TitlePose,float4(p,1)).xyz;
                o.normal=mul((float3x3)_TitlePose,n);
                o.paint=float4(v.paint.rgb*v.paint.rgb,v.paint.a);
                o.lamp=float4(v.lamp.rgb*v.lamp.rgb,v.lamp.a);
                o.kind=v.kind;
                return o;
            }

            // What a surface that faces this way sees: sea below, the lit edge,
            // and nothing above it.
            float3 Surroundings(float3 d,float rough)
            {
                float over=dot(d,_TitleDown.xyz)-_TitleDown.w; // above zero is the world
                float wide=.035+.55*rough*rough;
                float strip=exp(-over*over/(wide*wide))*(.035/wide+.10);
                float toward=saturate(dot(d,_TitleBandFrom.xyz)*.5+.5);
                float3 glow=_TitleBand.rgb*strip*pow(toward,lerp(9,3,rough))*3.2;
                return glow+_TitleSea.rgb*smoothstep(-wide,wide*2+.1,over)*.6;
            }

            // Shaded at every sample. Trim narrower than a pixel would glitter
            // otherwise, and a ship covers too little of the picture to cost much.
            float4 Frag(Varyings i,uint each : SV_SampleIndex) : SV_Target
            {
                // Two hulls cross over in the pattern of their pixels.
                float mark=frac(52.9829189*frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
                clip(_TitleShow.x>0 ? _TitleShow.x-mark : mark+_TitleShow.x);
                float3 v=-normalize(i.at), n=normalize(i.normal);
                if(dot(n,v)<0) n=-n;
                float facing=saturate(dot(n,v)), slant=pow(1-facing,5);
                float3 mirror=reflect(-v,n);
                bool person=i.kind.z>.2;
                float3 bend=fwidth(n);
                float rough=saturate(max(.12,i.lamp.a)+min(.5,2*dot(bend,bend))), metal=i.kind.x, open=i.paint.a*lerp(.45,1,i.kind.w), clean=open*i.kind.w;
                if(_TitleShow.z>.5)
                {
                    float f=.04+.96*slant;
                    float3 seen=Surroundings(mirror,.05)*f*1.4+_TitleFill.rgb*f*.25;
                    return float4(Develop(seen),saturate(.10+f));
                }
                float3 paint=i.paint.rgb*(person ? .35 : 1);
                float3 body=paint*(1-metal), f0=lerp(.04,paint,metal);
                float f=saturate(slant*(1-rough*.55));
                float3 shine=f0+(1-f0)*f;
                float wrap=saturate(dot(n,_TitleFillFrom.xyz)*.62+.38);
                float3 light=_TitleFill.rgb*wrap*wrap;
                light+=_TitleSea.rgb*pow(saturate(dot(n,_TitleDown.xyz)*.5+.5),2);
                // The lit air is a long soft lamp behind the ship.
                float behind=saturate(dot(n,_TitleBandFrom.xyz)*.75+.25);
                light+=_TitleBand.rgb*behind*behind*.55;
                float3 colour=body*light*open+shine*Surroundings(mirror,rough)*clean*clean;
                colour+=shine*_TitleFill.rgb*.30*wrap*clean;
                // The star grazes the roof. Shade stands in for its shadow map.
                float lit=saturate(dot(n,_TitleStar.xyz)), clear_=smoothstep(.30,.80,clean);
                float3 halfway=normalize(_TitleStar.xyz+v);
                float a=rough*rough, nh=saturate(dot(n,halfway)), d=nh*nh*(a*a-1)+1;
                float spark=min(18,a*a/(3.14159*d*d)*.25/max(.08,lit*.8+facing*.2));
                colour+=_TitleBeam.rgb*lit*clear_*(body*.32+shine*spark);
                // The cabin keeps its own light.
                float3 lamp=i.lamp.rgb*_TitleReach.w*_TitleShow.y;
                colour+=(body+.25*f0)*lamp*(person ? .5 : 1);
                colour+=paint*i.kind.y*i.kind.y*8*_TitleShow.y*.55;
                return float4(Finish(Develop(max(0,colour)),i.pos.xy).rgb,1);
            }
            ENDHLSL
        }

        Pass // the finished picture, onto the screen
        {
            Name "Print" ZWrite Off ZTest Always
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            // Trim much thinner than a pixel breaks into dots, whatever the count
            // of samples. Four taps a third of a pixel out join them, as a lens does.
            float4 Frag(Varyings i) : SV_Target
            {
                float2 o=.34*_BlitTexture_TexelSize.xy;
                return .25*(SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,i.texcoord+o)+SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,i.texcoord-o)
                    +SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,i.texcoord+float2(o.x,-o.y))+SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,i.texcoord+float2(-o.x,o.y)));
            }
            ENDHLSL
        }
    }
}
