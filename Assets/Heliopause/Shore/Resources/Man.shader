Shader "Heliopause/Man"
{
    Properties
    {
        _BaseColor("Colour",Color)=(1,1,1,1)
        _Smoothness("Smoothness",Range(0,1))=.3
        _Metallic("Metallic",Range(0,1))=0
        // 0 skin, 1 jersey, 2 knitted wool, 3 eye, 4 hair, 5 lashes
        _Layer("Layer",Float)=0
        _Kind("What the crowd takes it for",Float)=4
        [NoScaleOffset] _Skin("Skin",2D)="white" {}
        [NoScaleOffset] _Fringe("Lashes",2D)="black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        // A shirt shows its inside at the neck, and a lash has no thickness.
        Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Smoothness, _Metallic, _Layer, _Kind;
        CBUFFER_END
        TEXTURE2D(_Skin); SAMPLER(sampler_Skin);
        TEXTURE2D(_Fringe); SAMPLER(sampler_Fringe);

        // The same word for each wearer that the suit reads, see SuitSkin.
        struct Wear { float swell, wet, dipped, snow; };
        Wear Worn()
        {
            uint v=unity_RendererUserValue;
            Wear w;
            w.swell=(v&255)/127.5;
            w.wet=((v>>8)&255)/255.0;
            w.dipped=((v>>26)&31)/15.5;
            w.snow=((v>>16)&255)/255.0;
            return w;
        }

        struct Skin
        {
            float4 p : POSITION;
            float3 n : NORMAL;
            float4 lean : TANGENT;   // where a lid goes when it shuts and how far, or how a hair lies
            float4 place : TEXCOORD0; // the picture, then hem or height in the hair, then open sky
            float4 rest : TEXCOORD1;  // metres as he was made, then where hair grows
            float4 restN : TEXCOORD2; // and how long it is there
        };
        struct Fit
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float4 place : TEXCOORD2;
            float4 rest : TEXCOORD3;
            float4 restN : TEXCOORD4;
            float3 lean : TEXCOORD5;
        };

        float Hash(float3 p)
        {
            p=frac(p*.1031);
            p+=dot(p,p.zyx+31.32);
            return frac((p.x+p.y)*p.z);
        }

        // A blink every few seconds, now and then two, and never at the same beat.
        float Lid()
        {
            float t=_Time.y+7.31*Hash(float3(unity_RendererUserValue&3,3,5));
            float beat=4.3, n=floor(t/beat), at=t-n*beat;
            float start=.4+2.9*Hash(float3(n,1.7,2.3));
            float twice=Hash(float3(n,5.1,.7))>.82?.32:9;
            float a=at-start, b=a-twice;
            float shut=smoothstep(0,.075,a)*(1-smoothstep(.10,.25,a));
            return max(shut,smoothstep(0,.075,b)*(1-smoothstep(.10,.25,b)));
        }

        Fit Dress(Skin v)
        {
            Fit o;
            float3 p=v.p.xyz;
            Wear worn=Worn();
            if(_Layer!=4 && v.lean.w>1.e-5) p+=v.lean.xyz*(v.lean.w*Lid());
            o.p=TransformObjectToWorld(p);
            o.n=TransformObjectToWorldNormal(v.n);
            o.lean=TransformObjectToWorldDir(v.lean.xyz);
            // The ribs rise with each breath, the belly a little after them.
            float3 r=v.rest.xyz;
            float ribs=smoothstep(1.10,1.24,r.y)*(1-smoothstep(1.40,1.50,r.y))*(1-smoothstep(.15,.20,abs(r.x)));
            float belly=smoothstep(1.00,1.06,r.y)*(1-smoothstep(1.14,1.22,r.y))*(1-smoothstep(.12,.17,abs(r.x)));
            if(_Layer<1.5) o.p+=o.n*(worn.swell*(.0042*ribs+.0030*belly)*(v.restN.z>-.3?1:.25));
            o.place=v.place;
            o.rest=v.rest;
            o.restN=v.restN;
            o.positionCS=TransformWorldToHClip(o.p);
            return o;
        }

        // Where hair grows is painted beside the colour of the skin. From further
        // off a few thicker strands stand for many, so none is thinner than a pixel.
        float Strand(Fit i,float grows,out float root)
        {
            float t=i.place.z;
            float2 q=i.place.xy*2100;
            float px=max(length(ddx(q)),length(ddy(q)));
            float step_=exp2(floor(max(0,log2(max(px,1.e-3)*1.35))));
            q/=step_;
            float2 cell=floor(q), f=q-cell-.5;
            float tall=Hash(float3(cell,1)), thick=.46+.16*Hash(float3(cell,2));
            float2 off=(float2(Hash(float3(cell,3)),Hash(float3(cell,4)))-.5)*.44;
            root=tall;
            float dense=smoothstep(.04,.80,grows);
            float there=step(Hash(float3(cell,5)),dense*1.2-.02);
            float reach=(.62+.38*tall)*lerp(.30,1,dense);
            return there*step(t,reach)*step(length(f-off),thick*(1.25-.70*t/reach));
        }

        // At his outline a pixel looks through many hairs, one behind the other. Strand would
        // hit or miss by chance there and leave dots. These hairs are counted along the
        // outline alone, so every shell and every depth agrees where one stands.
        float Rim(Fit i,float3 n,float3 v,float grows,out float root)
        {
            float t=i.place.z;
            float3 up=TransformObjectToWorldDir(float3(0,1,0));
            float3 side=normalize(cross(up,v)+1.e-4);
            float2 way=normalize(float2(dot(n,side),dot(n,cross(v,side)))+1.e-5);
            float px=130*max(length(ddx(way)),length(ddy(way)));
            // At least two pixels wide, or the slanted ones fall apart into dots again.
            float step_=exp2(floor(max(0,log2(max(px,1.e-3)*4))));
            // They lean a little, and stand in tufts of a few.
            float q=(130*atan2(way.x,way.y)+3*t)/step_, cell=floor(q), f=q-cell-.5;
            float g=q/3.7, c=floor(g), high=lerp(Hash(float3(c,6,1)),Hash(float3(c+1,6,1)),smoothstep(0,1,g-c));
            root=Hash(float3(cell,1,2));
            float dense=smoothstep(.04,.80,grows);
            float reach=(.45+.30*root+.25*high)*lerp(.30,1,dense);
            return step(Hash(float3(cell,5,3)),dense*1.2-.02)*step(t,reach)*step(abs(f),.75-.40*t/reach);
        }

        struct Hair { float root; float4 scalp; };
        Hair Trim(Fit i,bool seen=true)
        {
            Hair hair;
            hair.root=.5;
            hair.scalp=0;
            if(_Layer>4.5)
            {
                clip(SAMPLE_TEXTURE2D_BIAS(_Fringe,sampler_Fringe,i.place.xy,-.7).r-.44);
            }
            else if(_Layer>3.5 && i.place.z>.001)
            {
                hair.scalp=SAMPLE_TEXTURE2D(_Skin,sampler_Skin,i.place.xy);
                float3 n=normalize(i.n), v=GetWorldSpaceNormalizeViewDir(i.p);
                float there=Strand(i,hair.scalp.a,hair.root), root;
                float rim=Rim(i,n,v,hair.scalp.a,root);
                if(seen && abs(dot(n,v))<.30) { there=rim; hair.root=root; }
                clip(there-.5);
            }
            return hair;
        }

        half4 Depth(Fit i) : SV_Target
        {
            Trim(i);
            return i.positionCS.z;
        }
        // The sun has no outline of him to look at.
        half4 Cast(Fit i) : SV_Target
        {
            Trim(i,false);
            return i.positionCS.z;
        }
        ENDHLSL

        Pass
        {
            Name "Man"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Dress
            #pragma fragment Shade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../../Shaders/Snow.hlsl"

            static const float3x3 Askew=float3x3(.36,.48,-.80,-.80,.60,0,.48,.64,.60);

            // Value noise with its gradient in yzw, as on the suit.
            float4 Lumps(float3 q)
            {
                float3 x=mul(Askew,q);
                float3 i=floor(x), w=x-i;
                float3 u=w*w*w*(w*(w*6-15)+10), du=30*w*w*(w*(w-2)+1);
                float a=Hash(i), b=Hash(i+float3(1,0,0)), c=Hash(i+float3(0,1,0)), d=Hash(i+float3(1,1,0));
                float e=Hash(i+float3(0,0,1)), f=Hash(i+float3(1,0,1)), g=Hash(i+float3(0,1,1)), h=Hash(i+1);
                float k1=b-a,k2=c-a,k3=e-a,k4=a-b-c+d,k5=a-c-e+g,k6=a-b-e+f,k7=-a+b+c-d+e-f-g+h;
                float3 slope=du*float3(k1+k4*u.y+k6*u.z+k7*u.y*u.z,k2+k5*u.z+k4*u.x+k7*u.z*u.x,k3+k6*u.x+k5*u.y+k7*u.x*u.y);
                return float4(a+k1*u.x+k2*u.y+k3*u.z+k4*u.x*u.y+k5*u.y*u.z+k6*u.z*u.x+k7*u.x*u.y*u.z,mul(slope,Askew));
            }

            // The folds of the suit's own cloth, see SuitSurface.
            float4 Roll(float3 p,float3 scale,float height)
            {
                float4 n=Lumps(p*scale), m=Lumps(p*scale*1.9+31);
                n=n*.72+float4(m.x*.28,m.yzw*.53);
                float2 wave=float2(sin(9.4*n.x),cos(9.4*n.x));
                return float4(height*4.7*wave.x*n.yzw*scale,.5-.5*wave.y);
            }

            // A slope found on the man as he was made, on the man as he moves.
            float3 Carry(float3 slope,float3 restN,float3 n)
            {
                slope-=restN*dot(slope,restN);
                float3 axis=cross(restN,n);
                float3 moved=slope+cross(axis,slope)+cross(axis,cross(axis,slope))/max(.05,1+dot(restN,n));
                return moved-n*dot(moved,n);
            }

            struct Look { float3 slope; half3 albedo; half smooth, open, thin, gloss; };

            void Cloth(Fit i,float3 r,float3 restN,float footprint,inout Look f)
            {
                bool wool=_Layer>1.5;
                float side=abs(r.x);
                // It gathers where he bends and lies flat on the shoulders.
                float waist=exp(-pow((r.y-1.02)/.10,2)), pit=exp(-pow((r.y-1.33)/.08,2))*smoothstep(.12,.19,side);
                float groin=exp(-pow((r.y-.93)/.06,2)), ankle=exp(-pow((r.y-.10)/.05,2));
                float flat_=smoothstep(1.36,1.44,r.y);
                float slack=wool?.5*ankle+.15:lerp(.38,.10,flat_)+1.75*waist+.8*pit+.6*groin;
                float4 broad=Lumps(r*float3(7,9,7)+2.3), fine=Lumps(r*31+7);
                float3 q3=r+.016*broad.yzw*.14+.004*fine.yzw;
                // Soft rolls only. A crease in every valley would close into cells, like dry mud.
                float4 rolls=Roll(q3,float3(4,17,4),.0030*slack), small=Roll(q3.zyx+5.3,float3(9,30,9),.0010*slack*min(slack,1.2));
                // Drawn from the armpits towards the middle of the chest.
                float reach=smoothstep(.02,.13,side)*(1-smoothstep(.20,.26,side))*exp(-pow((r.y-1.30)/.12,2))*(1-flat_)*(wool?0:1);
                float4 drawn=Roll(float3(side*.55+r.y*.85,side*.5-r.y*.3,r.z)+3.7,float3(17,4,5),.0062*reach);
                drawn.xyz=float3((drawn.x*.55+drawn.y*.5)*sign(r.x),drawn.x*.85-drawn.y*.3,drawn.z);
                // Rings round the sleeve, deepest on its inside: along the upper arm from the
                // shoulder joint of man.py, and across it towards the ribs.
                float2 arm=float2(side-.191,r.y-1.424);
                float along=dot(arm,float2(.662,-.750)), inner=dot(arm,float2(-.750,-.662));
                float cuff=smoothstep(.03,.10,along)*smoothstep(.085,.060,inner)*lerp(.35,1,smoothstep(-.03,.05,inner))*(wool?0:1);
                float4 ring=Roll(float3(along,inner,r.z)+float3(1.9+sign(r.x),6.1,2.7),float3(20,5,5),.0042*cuff);
                ring.xyz=float3((ring.x*.662-ring.y*.750)*sign(r.x),-ring.x*.750-ring.y*.662,ring.z);
                f.slope+=rolls.xyz+small.zyx+drawn.xyz+ring.xyz;
                f.open*=lerp(1,smoothstep(-.3,.9,rolls.w),.30*saturate(slack))*lerp(1,smoothstep(-.3,.9,drawn.w),.30*reach)*lerp(1,smoothstep(-.3,.9,ring.w),.30*cuff);
                // Knit: rows of small loops, coarser on the socks.
                float pitch=wool?.0021:.00105;
                float around=atan2(r.x-(wool||r.y<.93?sign(r.x)*(wool?.19:.125):0),r.z+.02)*(wool||r.y<.93?.055:.15);
                float2 q=float2(around,r.y)/pitch;
                float span=max(footprint/pitch,max(abs(ddx(q.x)),abs(ddy(q.x))));
                float show=saturate(1.25-span*2.6);
                float2 cell=float2(frac(q.x)-.5,frac(q.y+.5*step(.5,frac(q.x*.5)))-.5);
                float loop_=1-saturate(length(cell*float2(1.6,1.05))*1.7);
                f.albedo*=lerp(1,.80+.42*loop_,show*.45);
                f.slope+=show*.22*float3(cell.x*sign(r.z+.02),cell.y,0)*(1-loop_);
                f.albedo*=.90+.20*Lumps(r*21).x*Lumps(r*4.1).x+.06*(fine.x-.5);
                // Four loops make a raised column. Each row dips between columns.
                if(!wool)
                {
                    float2 knit=q*.25+.32*float2(fine.x,broad.x);
                    float column=6.283185*knit.x;
                    float row=6.283185*knit.y+1.1*cos(column);
                    // Filter in pattern space too, where the cloth wraps tightly.
                    float width=max(span*.25,max(abs(ddx(row)),abs(ddy(row)))/6.283185);
                    float weave=1-smoothstep(.22,.42,width);
                    f.albedo*=1+weave*(.065*cos(column)+.055*cos(row));
                    float3 across=float3(restN.z,0,-restN.x);
                    f.slope-=weave*(across*sin(column)*(.115-.09*sin(row))+float3(0,.08*sin(row),0));
                }
                // The rib of every edge, and the row of stitches that holds it.
                float hem=smoothstep(.02,.30,i.place.z);
                float rib=sin(around/pitch*2.2);
                f.albedo*=1-.10*hem*(1-.4*rib*show);
                // Flat seams down the sides and over the shoulders.
                if(!wool)
                {
                    float seam=abs(r.z+.024+.004*sin(r.y*9));
                    float run=smoothstep(.10,.13,side)*smoothstep(footprint+.0022,.0010,seam);
                    f.albedo*=1-.26*run;
                }
                f.smooth+=.05*(broad.x-.5);
            }

            half4 Shade(Fit i,bool front : SV_IsFrontFace) : SV_Target
            {
                Hair hair=Trim(i);
                Wear worn=Worn();
                float3 v=GetWorldSpaceNormalizeViewDir(i.p);
                float3 n=normalize(i.n), restN=normalize(i.restN.xyz), r=i.rest.xyz;
                if(!front && _Layer<2.5) { n=-n; restN=-restN; }
                float footprint=max(length(ddx(r)),length(ddy(r)));
                Look f=(Look)0;
                f.albedo=_BaseColor.rgb;
                f.smooth=_Smoothness;
                f.open=i.place.w;
                f.gloss=1;
                float3 bend=n;
                if(worn.dipped>.01)
                    worn.wet=max(worn.wet,smoothstep(worn.dipped+.05,worn.dipped-.07,r.y+.06*(Lumps(r*30).x-.5))*smoothstep(0,.16,worn.dipped));

                [branch] if(_Layer<.5)
                {
                    f.albedo=SAMPLE_TEXTURE2D(_Skin,sampler_Skin,i.place.xy).rgb;
                    // Fade each pitch from four pixels across to two. Use the narrowest axis for lines.
                    float4 show=1-smoothstep(.25,.5,footprint*float4(150,330,560,1050));
                    float4 soft=Lumps(r*150+3), groups=Lumps(r*330+17);
                    float4 lines=Lumps(r*float3(420,560,420)+11), pores=Lumps(r*1050);
                    float face=smoothstep(1.56,1.60,r.y);
                    float3 e=r-float3(0,1.658,.129);
                    // Groups of pores catch the light across the cheeks, nose and forehead.
                    float mask=face*smoothstep(-.072,-.042,e.y)*smoothstep(-.075,-.025,e.z)*(1-smoothstep(.052,.080,abs(e.x)));
                    float grain=show.y*lerp(.15,1,mask);
                    float uneven=grain*(groups.x-.5);
                    float pit=show.w*smoothstep(.62,.95,pores.x);
                    f.slope+=show.x*soft.yzw*150*.000035+grain*groups.yzw*.060;
                    f.slope+=show.z*lines.yzw*480*.000016+show.w*pores.yzw*1050*(.0000145+.000010*face);
                    f.albedo*=1+.065*uneven-.10*pit;
                    // A little grease over the brow and the nose, dry on the arms.
                    float oily=face*saturate(exp(-dot(e.xy*float2(24,16),e.xy*float2(24,16)))+.8*smoothstep(.018,.05,e.y)*smoothstep(.06,.02,abs(e.x)))*smoothstep(-.05,0,e.z);
                    float lips=exp(-pow((e.y+.071)/.010,2)-pow(e.x/.025,2))*step(-.03,e.z);
                    f.smooth=.385+.11*oily+.13*lips+.10*show.x*(soft.x-.5)+.12*uneven-.05*pit;
                    f.thin=.55+.45*smoothstep(.070,.082,abs(r.x))*step(1.58,r.y);
                    f.gloss=.72;
                }
                else if(_Layer<2.5) Cloth(i,r,restN,footprint,f);
                else if(_Layer<3.5)
                {
                    // The white of an eye is neither white nor even, and the lid shades it.
                    float2 q=(i.place.xy-.5)*2;
                    // Where he looks wanders by a hair, as it does in anyone alive.
                    float t=_Time.y*.9, k=floor(t), s=smoothstep(.0,.07,t-k);
                    float2 now=float2(Hash(float3(k,1,2)),Hash(float3(k,3,4))), was=float2(Hash(float3(k-1,1,2)),Hash(float3(k-1,3,4)));
                    q-=(lerp(was,now,s)-.5)*float2(.050,.026);
                    // The iris lies behind the cornea: look into it, not at it.
                    float3 px=ddx(i.p), py=ddy(i.p);
                    float2 ux=ddx(i.place.xy), uy=ddy(i.place.xy);
                    float3 a=cross(py,n), b=cross(n,px);
                    float3 T=a*ux.x+b*uy.x, B=a*ux.y+b*uy.y;
                    float inv=rsqrt(max(1.e-20,max(dot(T,T),dot(B,B))));
                    float2 slant=float2(dot(v,T),dot(v,B))*inv/max(.35,dot(v,n));
                    const float iris=.415;
                    float inside=smoothstep(iris+.03,iris-.06,length(q));
                    float2 deep=q-slant*.085*inside;
                    float d=length(deep), a1=atan2(deep.y,deep.x);
                    float edge=fwidth(d)+.012;
                    float lamp=dot(GroundLight(),.333);
                    float pupil=lerp(.185,.125,smoothstep(.02,.6,lamp));
                    float fibre=Lumps(float3(a1*13,d*5,1)).x*.6+Lumps(float3(a1*34,d*9,4)).x*.4;
                    half3 brown=lerp(_BaseColor.rgb*.75,_BaseColor.rgb*2.3+half3(.02,.015,.0),fibre*smoothstep(iris,pupil+.03,d));
                    brown=lerp(brown,_BaseColor.rgb*.30,smoothstep(iris-.085,iris,d));
                    brown*=lerp(1,.05,1-smoothstep(pupil-.02,pupil+.02,d));
                    float vein=smoothstep(.60,.80,Lumps(float3(q*9,2)+Lumps(float3(q*4,6)).x*3).x)*smoothstep(.5,.95,length(q));
                    half3 white=lerp(half3(.60,.565,.53),half3(.56,.36,.31),saturate(.30*vein+.55*smoothstep(.72,1.02,abs(q.x))));
                    f.albedo=lerp(brown,white,smoothstep(iris-edge,iris+edge,d));
                    f.open=lerp(.30,1,smoothstep(.62,.10,q.y))*lerp(.55,1,smoothstep(1.02,.55,abs(q.x)))*lerp(.6,1,smoothstep(-.72,-.35,q.y));
                    f.smooth=.93;
                    f.albedo*=f.open;
                    f.gloss=1;
                }
                else if(_Layer<4.5)
                {
                    float t=i.place.z, root=hair.root;
                    float tone=Lumps(r*float3(60,60,60)).x;
                    f.albedo*=lerp(.75,1.6,root)*(.8+.4*tone);
                    // Between the hairs it is dark, and grey comes at the temples first.
                    f.open*=t>.001?lerp(.42,1,t):.8;
                    float grey=step(.985-.02*smoothstep(.05,.075,abs(r.x)),root)*smoothstep(1.74,1.68,r.y);
                    f.albedo=lerp(f.albedo,half3(.32,.30,.28),.45*grey);
                    // Sparse shafts cover only part of a pixel at the hairline.
                    // Keep the distant single-layer cap opaque.
                    if(t>.001)
                    {
                        float cover=smoothstep(0,.76,hair.scalp.a);
                        f.albedo=lerp(hair.scalp.rgb,f.albedo,cover);
                        f.open=lerp(1,f.open,cover);
                    }
                    f.slope+=(Lumps(r*400).yzw)*.018;
                    f.smooth=.16;
                    f.gloss=.35;
                }
                else { f.smooth=.2; f.gloss=.2; }

                f.albedo*=lerp(1,_Layer<.5 || _Layer==3?.92:_Layer>3.5?.7:.55,worn.wet);
                f.smooth=lerp(f.smooth,_Layer<.5?.63:_Layer>3.5?.60:.33,worn.wet*(_Layer==3?0:1));
                float3 tilt=Carry(f.slope,restN,n);
                float rise=dot(n,_SnowUp.xyz);
                n=normalize(n-tilt);
                [branch] if(worn.snow>.004 && _Layer!=3)
                {
                    float held=smoothstep(.34,.62,1.4*worn.snow*smoothstep(.25,.80,rise)+.55*(Lumps(r*44).x-.5)+.35*(Lumps(r*150).x-.5))*saturate(14*worn.snow);
                    // It melts on skin.
                    held*=_Layer<.5?.12:1;
                    f.albedo=lerp(f.albedo,SnowTint,held);
                    f.smooth=lerp(f.smooth,.22,held);
                }

                InputData input=(InputData)0;
                input.positionWS=i.p;
                input.normalWS=n;
                input.viewDirectionWS=v;
                input.shadowCoord=TransformWorldToShadowCoord(i.p,false);
                input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                input.preExposureMultiplier=GetPreExposureMultiplier();
                SurfaceData s=(SurfaceData)0;
                s.alpha=1;
                s.albedo=f.albedo;
                s.smoothness=saturate(f.smooth);
                s.occlusion=f.open;
                s.metallic=0;

                GIParams gi=(GIParams)0;
                gi.positionWS=i.p;
                gi.normalWS=n;
                gi.viewDirWS=v;
                gi.positionSS=i.positionCS.xy;
                InitializeBakedGI(gi,input.bakedGI,input.shadowMask);
                // Light that went into the skin comes out red a few millimetres on, so
                // the edge of a shadow on him is warm and never hard.
                half3 bleed=0;
                if(_Layer<.5)
                {
                    input.bakedGI*=lerp(1,half3(1.05,.985,.965),.6);
                    s.occlusion=lerp(f.open,1,.12);
                    Light sun=GetMainLight(input.shadowCoord,i.p,input.shadowMask);
                    float l=dot(bend,sun.direction), hard=saturate(dot(n,sun.direction));
                    float3 wrap=saturate((l+float3(.24,.11,.08))/(1+float3(.24,.11,.08)));
                    float lit=lerp(sun.shadowAttenuation,1,.10)*sun.distanceAttenuation;
                    bleed=max(0,wrap-hard)*half3(.62,.50,.46)*lit;
                    // Through an ear against the sun.
                    bleed+=half3(.55,.14,.06)*(pow(saturate(-dot(v,sun.direction)),3)*(f.thin-.55)*1.6*lit);
                    bleed*=f.albedo*sun.color*f.open;
                }
                half3 color=UniversalFragmentPBR(input,s,false,true,false,false,true,false,true).rgb+bleed;
                if(_Layer>3.5 && _Layer<4.5)
                {
                    // Hair shines in a band across itself.
                    Light sun=GetMainLight(input.shadowCoord,i.p,input.shadowMask);
                    float3 strand=normalize(i.lean+.25*(Lumps(r*900).yzw)), h=normalize(sun.direction+v);
                    float along=dot(strand,h), band=pow(saturate(1-along*along),42);
                    color+=sun.color*(sun.shadowAttenuation*band*.030*f.open*saturate(dot(i.n,sun.direction)+.25));
                }
                if(_Layer>.5 && _Layer<2.5)
                {
                    color+=f.albedo*input.bakedGI*(.65*pow(1-saturate(dot(n,v)),3.2)*f.open);
                    if(!front) color*=.75;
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
            #pragma fragment Cast
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            Fit Shadow(Skin v)
            {
                Fit o=Dress(v);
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
            #pragma vertex Dress
            #pragma fragment Depth
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Dress
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Fit i,bool front : SV_IsFrontFace) : SV_Target
            {
                Trim(i);
                float3 n=normalize(i.n);
                return half4(PackNormalWSToTexture(front?n:-n),0);
            }
            ENDHLSL
        }
    }
}
