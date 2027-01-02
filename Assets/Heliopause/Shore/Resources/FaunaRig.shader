Shader "Heliopause/Fauna rig"
{
    // Skins a creature packed by Tools/Blender/fauna with the skeletons that
    // FaunaRig.cs writes each frame. One draw covers every animal at a level.
    Properties
    {
        [NoScaleOffset] _Hide ("Pigment, and hair to horn", 2D) = "white" {}
        [NoScaleOffset] _Form ("Normal, sky and thickness", 2D) = "bump" {}
        _Nacre ("Pearl plates, and how much they shimmer", Range(0,1)) = 0
        [ToggleUI] _Folds ("Skin that folds in on itself is dark", Float) = 0
        _Cover ("Scales over hair", Range(0,1)) = 0
        _Locks ("Short hair gathers in locks, seen up close", Range(0,1)) = 0
        _Lay ("Limb hair starts, ends (up)", Vector) = (.80,.66,0,0)
        _Ribs ("Ribs: ahead, spread, from, to (up)", Vector) = (.02,.34,.72,.86)
        _Muzzle ("Wet nose: from, to (ahead), dust reach (up)", Vector) = (1.33,1.40,.55,0)
        _Fawn ("Spots: from, to (up), end (ahead), strength", Vector) = (.78,.95,.72,1)
        _Silver ("Grey: face from, to (ahead), back from, to (up)", Vector) = (.95,1.40,1.0,1.34)
        _Web ("Light through skin, linear like the colours below", Vector) = (.56,.27,.16,1)
        _IrisA ("Iris", Vector) = (.17,.078,.020,1)
        _IrisB ("Iris, other seed", Vector) = (.13,.088,.034,1)
        _Pupil ("Half width, half height, corner", Vector) = (.40,.10,.13,0)
        _Root ("Long hair, root", Vector) = (.030,.023,.018,1)
        _Tip ("Long hair, tip", Vector) = (.36,.27,.165,1)
        _Band ("Long hair, bands", Vector) = (.11,.075,.045,1)
        [ToggleUI] _Fleece ("Long wool with sun-bleached tips", Float) = 0
        [ToggleUI] _AlarmBrush ("White alarm brush", Float) = 0
        _Hair ("Rise on alarm, sway, share of coat shading, hang", Vector) = (1.15,0,0,0)
        _Horn ("Horn, pale", Vector) = (.46,.38,.26,1)
        _Bark ("Horn, dark", Vector) = (.045,.036,.030,1)
        _Dye ("Coat, for an animal that differs by world", Vector) = (1,1,1,1)
        _Shoal ("Depth drawn nearer, per metre of distance", Float) = 0
        [Toggle(_REED)] _OnReed ("Sways with a stem of Pipereed", Float) = 0
        _Reed ("Joint whose rows hold that stem", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #ifdef _REED
            #include "../../Shaders/MarineSky.hlsl"
            #include "../ReedSway.hlsl"
        #endif
        UNITY_INSTANCING_BUFFER_START(Herd)
            UNITY_DEFINE_INSTANCED_PROP(float,_FaunaRow)
            UNITY_DEFINE_INSTANCED_PROP(float,_FaunaSky)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaCoat) // two seeds, breath, raised crest
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaLife) // young, old, flushed, dead
        UNITY_INSTANCING_BUFFER_END(Herd)
        StructuredBuffer<float4> _FaunaBones; // Three rows for each bone
        CBUFFER_START(UnityPerMaterial)
            float _Folds;
            float4 _Lay,_Ribs,_Muzzle,_Fawn,_Silver,_Web,_IrisA,_IrisB,_Pupil,_Root,_Tip,_Band,_Hair,_Horn,_Bark,_Dye;
            float _Cover,_Fleece,_Nacre,_Shoal,_OnReed,_Reed,_Locks,_AlarmBrush;
        CBUFFER_END

        struct Skin
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            float4 t : TANGENT;
            float2 uv : TEXCOORD0;
            float4 weight : TEXCOORD1;
            float4 bone : TEXCOORD2;
            float4 part : TEXCOORD3; // kind, then values for that kind
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Surface
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float4 t : TEXCOORD2;
            float3 local : TEXCOORD3; // the undeformed skin
            float3 rest : TEXCOORD4;
            float2 uv : TEXCOORD5;
            float4 part : TEXCOORD6;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Only the Ferndiver packs pale tail locks on this material. Leave
        // the close silhouette and the short dark hairs over the flag alone.
        float AlarmBrushWeight(float pale,float crest,float metres)
        {
            return pale*smoothstep(.55,1,crest)*smoothstep(12,25,metres);
        }

        Surface Pose(Skin v)
        {
            Surface o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            float4 coat=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaCoat);
            float3 p=v.p;
            // Quills stand up along their own way of rising. Lashes do not.
            bool quill=v.part.x>1.5 && v.part.x<2.5;
            if(quill)
            {
                // ReedhartRidge packs the full ring displacement in the tangent.
                float lift=v.t.w>1.5?1:v.part.y*sqrt(v.part.y)*v.part.w*_Hair.x*step(.02,v.part.w);
                p+=v.t.xyz*(lift*coat.w);
                // Lift the white tips out from under the dark guard hairs.
                if(_AlarmBrush>0 && v.part.w>.02)
                {
                    float d=distance(_WorldSpaceCameraPos,TransformObjectToWorld(v.p));
                    p+=v.t.xyz*(v.part.y*v.part.w*.65*AlarmBrushWeight(v.uv.x,coat.w,d));
                }
                // Hanks of long hair stir on their own.
                float beat=_Time.y*2.1+v.part.z*17+4*v.p.z;
                p+=float3(sin(beat),0,.7*sin(beat*.73+2))*(v.part.y*v.part.y*v.part.w*_Hair.y*(1-UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaLife).w));
            }
            // Ribs widen between the girdles as the lungs fill.
            float ribs=exp(-Sq((v.p.z-_Ribs.x)/_Ribs.y))*smoothstep(_Ribs.z,_Ribs.w,v.p.y)*step(v.part.x,.5);
            p+=v.n*(.0052*coat.z*ribs);
            uint row=(uint)UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaRow);
            float4x4 m=0;
            [unroll] for(int i=0;i<4;i++)
            {
                uint k=row+3*(uint)v.bone[i];
                m[0]+=v.weight[i]*_FaunaBones[k];
                m[1]+=v.weight[i]*_FaunaBones[k+1];
                m[2]+=v.weight[i]*_FaunaBones[k+2];
            }
            p=mul((float3x4)m,float4(p,1));
            if(quill && _Hair.w>0)
            {
                // Long hair was modelled hanging. Hang it again from wherever the
                // skin has turned to, and lay it on the ground when it gets there.
                float3 modelled=mul((float3x3)m,float3(0,-1,0));
                p+=(float3(0,-1,0)-modelled)*(v.part.y*v.part.y*v.part.w*_Hair.w);
                p.y=max(p.y,min(.006+.022*v.part.z,p.y+.3+.1*_Fleece));
            }
            o.p=TransformObjectToWorld(p);
            #ifdef _REED
                // Foot of the stem in the world and how firmly the body holds on, then its phase.
                float4 stem=_FaunaBones[row+3*(uint)_Reed];
                if(stem.w>0)
                    o.p+=stem.w*ReedCarries(stem.xyz,max(0,dot(o.p-stem.xyz,_FloraUp.xyz)),_FaunaBones[row+3*(uint)_Reed+1].x);
            #endif
            o.positionCS=TransformWorldToHClip(o.p);
            if(_Shoal>0)
            {
                // Breakers.shader takes whatever lies this close to the bed for the bed,
                // and paints over it. Move the depth alone towards the eye.
                float3 sight=_WorldSpaceCameraPos-o.p;
                float far=length(sight);
                float4 nearer=TransformWorldToHClip(o.p+sight/far*(_Shoal*max(0,far-.4)));
                o.positionCS.z=nearer.z/nearer.w*o.positionCS.w;
            }
            o.n=TransformObjectToWorldNormal(mul((float3x3)m,v.n));
            o.t=float4(TransformObjectToWorldDir(mul((float3x3)m,v.t.xyz)),v.t.w);
            o.local=v.p;
            o.rest=v.n;
            o.uv=v.uv;
            o.part=v.part;
            return o;
        }

        // A hank of hair is one ribbon. Split it into strands that part towards
        // the tip and end unevenly. Returns the tone of a strand and how close
        // the pixel is to the gap beside it.
        float2 Comb(Surface i)
        {
            if(i.part.x<1.5 || i.part.x>2.5 || _Hair.z<=0) return float2(.5,0);
            float s=(i.uv.y*.5+.5)*(_Fleece>0?5:11), gap=abs(frac(s)-.5)*2;
            float tone=frac(sin(floor(s)*12.9898+i.part.z*78.233)*43758.5453);
            // Too fine to see apart: leave the ribbon whole.
            float fine=saturate(fwidth(s)*1.6-.4);
            if(_Fleece>0)
            {
                // Fan apart farther down the lock. Fade the parting before
                // the strands fall below one pixel, leaving a tapered tip.
                float f=smoothstep(.08,.95,i.part.y);
                float edge=abs(i.uv.y)+.09*sin(7*i.part.y+13*i.part.z);
                clip(min(1.08-.32*f-edge,lerp(1.1,.54,f)-gap)+fine);
                return float2(lerp(tone,.5,fine),gap*(1-fine));
            }
            clip(min(lerp(.58,1,tone)-i.part.y,lerp(1.25,.42,i.part.y)-gap)+fine);
            return float2(tone,gap*(1-fine));
        }

        half4 Depth(Surface i) : SV_Target { Comb(i); return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Name "Hide"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma shader_feature_local_vertex _REED
            #pragma fragment Pigment
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../HideLight.hlsl"
            float _RainAmount;
            TEXTURE2D(_Hide); SAMPLER(sampler_Hide);
            TEXTURE2D(_Form); SAMPLER(sampler_Form);

            struct Coat
            {
                float3 albedo,wrap;
                float smoothness,f0,fur,shade,web;
            };

            // The iris lies a few millimetres behind the cornea. Refract the
            // view to find it, so it swims inside the globe as the camera moves.
            Coat Globe(float2 uv,float3 n,float3 v,float3 dx,float3 dy,float seed)
            {
                float2 ux=ddx(uv), uy=ddy(uv);
                float side=sign(ux.x*uy.y-uy.x*ux.y);
                float3 t=SafeNormalize(dx*uy.y-dy*ux.y)*side, b=SafeNormalize(dy*ux.x-dx*uy.x)*side;
                float3 inside=refract(-v,n,.75);
                float2 q=uv+float2(dot(inside,t),dot(inside,b))*(.27/max(.35,-dot(inside,n)));
                float r=length(q);
                // Grazers keep a level bar in focus along the horizon, hunters a slot.
                float pupil=length(max(abs(q)-_Pupil.xy,0))-_Pupil.z;
                float a=atan2(q.y,q.x), soft=fwidth(r)+.02;
                float fibre=.5+.25*sin(37*a+2.2*sin(11*a)+4*r)+.25*sin(61*a+3*sin(7*a)-6*r);
                float3 iris=lerp(_IrisA.rgb,_IrisB.rgb,seed)*(.45+.9*fibre*smoothstep(.2,.7,r));
                iris*=1-.85*smoothstep(.70,1,r);
                // A blue-green mirror behind the retina answers a light from the front.
                float3 depth=float3(.002,.0035,.004)+float3(.004,.030,.026)*pow(saturate(dot(n,v)),12);
                iris=lerp(depth,iris,smoothstep(-soft,soft+.03,pupil));
                Coat c=(Coat)0;
                c.albedo=lerp(iris,float3(.040,.024,.018),smoothstep(1-soft,1.04+soft,r));
                c.smoothness=.95;
                c.f0=.032;
                // Upper lid and lashes shade the top of the globe.
                c.shade=lerp(.45,1,smoothstep(.95,.10,uv.y))*lerp(1,.45,smoothstep(1.0,1.6,length(uv)));
                return c;
            }

            Coat Quill(float4 part,float pale,float2 strand,float seed,float height,float young)
            {
                Coat c=(Coat)0;
                // Dark at the root, banded, bleached at the point. Hanks that
                // grow where the coat is light are lighter all along.
                if(_Fleece>0)
                {
                    // Only the exposed ends bleach. Vary the length of the
                    // exposed part by strand so there is no line across a lock.
                    float sun=smoothstep(.49+.18*strand.x-.25*pale,1,part.y);
                    float ridge=smoothstep(.59,1.3,height+.13*pale);
                    float3 pigment=lerp(_Root.rgb,_Band.rgb,saturate(part.y+.63*pale+ridge));
                    pigment=lerp(pigment,_Tip.rgb,ridge*(.42+.38*pale+.2*young));
                    c.albedo=lerp(pigment,_Tip.rgb,sun*(.26+.36*pale+.18*part.z));
                    c.albedo*=1+.35*young;
                }
                else
                {
                    float band=smoothstep(-.25,.25,sin(part.y*13+part.z*4));
                    c.albedo=lerp(_Root.rgb,lerp(_Tip.rgb,_Band.rgb,band),smoothstep(.10,.30,part.y));
                    c.albedo=lerp(c.albedo,_Tip.rgb,.85*pale);
                }
                c.albedo=lerp(c.albedo,float3(.022,.017,.014),step(part.w,.02));
                c.albedo*=lerp(.75+.5*frac(part.z*7+seed),1,.7*_Hair.z)*_Dye.rgb;
                c.smoothness=.46;
                c.f0=.045;
                c.albedo*=lerp(1,.74+.52*strand.x,_Hair.z);
                c.fur=lerp(.35,1,_Hair.z);
                c.smoothness-=.16*_Hair.z;
                c.wrap=.22*_Hair.z;
                c.f0=lerp(c.f0,.022,_Hair.z);
                c.shade=lerp(lerp(.45,_Fleece>0?.82:.58,_Hair.z),1,part.y)*(1-.35*strand.y*strand.y);
                return c;
            }

            // Tusks, claws and antlers: along the horn, dark share, growth rings.
            Coat Horn(float4 part,float3 local)
            {
                Coat c=(Coat)0;
                float grain=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,local*float3(11,5,11)).g;
                float ring=part.w>0?.5+.5*sin(6.2832*part.w+5*grain):1;
                // Worn pale at the point, stained and rough near the skin.
                float dark=saturate(part.z+.35*(1-part.y)*(1-part.z)+.28*(grain-.5)-.30*part.z*smoothstep(.45,1,part.y)*step(part.z,.7));
                c.albedo=lerp(_Horn.rgb,_Bark.rgb,dark)*lerp(.72,1,ring)*(.82+.36*grain);
                c.smoothness=lerp(.42,.66,part.y)-.10*(1-ring);
                c.f0=.042;
                c.wrap=float3(.16,.12,.07)*(1-dark);
                c.shade=lerp(.60,1,smoothstep(0,.16,part.y));
                return c;
            }

            Coat Hide(Surface i,float4 seeds,float4 life,float3 rx,float3 ry,float d,inout float3 slope)
            {
                float4 pigment=SAMPLE_TEXTURE2D(_Hide,sampler_Hide,i.uv);
                float2 form=SAMPLE_TEXTURE2D(_Form,sampler_Form,i.uv).zw;
                float3 rest=SafeNormalize(i.rest), shift=float3(.09,.32,.13)*seeds.x;
                float3 q=float3(abs(i.local.x),i.local.yz);
                float4 mottle=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*float3(2.3,2.9,1.9)+shift);
                float wet=saturate(_RainAmount);
                // Alpha runs from hair through bare skin to horn.
                float horn=1-smoothstep(.55,.68,pigment.a), bare=1-smoothstep(.78,.96,pigment.a);
                Coat c=(Coat)0;
                c.web=smoothstep(.62,.30,form.y)*(1-horn);
                // Hair lies flat, back along the body and down each leg.
                float limb=smoothstep(_Lay.x,_Lay.y,q.y);
                float3 anchor=1.55*(i.local+.010*(mottle.gbg-.4))+shift;
                // The first two layers of relief are hair and scales.
                HideSample hair=SampleHide(anchor,rx*1.55,ry*1.55,rest,_Cover,limb);
                HideSample skin=SampleHide(anchor.yxz,rx.yxz*1.55,ry.yxz*1.55,rest.yxz,2,0);
                HideSample tuft=SampleHide(anchor*.21,rx*.33,ry*.33,rest,_Cover,limb);
                float height=lerp(hair.height,skin.height,bare), strand=lerp(hair.id,skin.id,bare)-.5;
                slope=lerp(.75*hair.slope+.16*tuft.slope,.8*skin.slope.yxz*(1-.6*c.web),bare)*(1-.85*horn);
                // A single hair is finer than a pixel from two metres on. Locks two
                // centimetres wide show well at three and faintly at ten.
                float2 tress=.5;
                if(_Locks>0 && d<20)
                {
                    HideSample locks=SampleHide(anchor*.05,rx*.0775,ry*.0775,rest,0,limb);
                    float seen=_Locks*(1-bare)*(1-smoothstep(12,20,d));
                    slope+=.7*seen*locks.slope;
                    tress=lerp(.5,float2(locks.height,locks.id),seen);
                }

                float3 albedo=pigment.rgb;
                albedo*=lerp(.84,1.16,seeds.x)*lerp(float3(.94,1,1.06),float3(1.07,1,.92),seeds.y);
                albedo*=.88+.26*mottle.g;
                albedo*=lerp(_Dye.rgb,1,bare);
                albedo*=1+(1-bare)*(.20*(tuft.height-.5)+.12*(tuft.id-.5));
                albedo*=1+.34*(tress.x-.5)+.26*(tress.y-.5);
                // Tips of the hair bleach, gaps and creases stay dark.
                albedo*=(1+strand*lerp(float3(.24,.26,.30),float3(.12,.12,.12),bare))*lerp(lerp(.72,.86,bare),1.12,height);
                // Blood near the surface carries heat out through bare skin.
                float muzzle=bare*smoothstep(_Muzzle.x,_Muzzle.y,i.local.z);
                albedo*=lerp(1,float3(1.5,.88,.80),life.z*bare*(1-muzzle)*(1-horn));
                if(life.x>0)
                {
                    // Pale nursery spots fade as the adult bars come in.
                    float2 cells=q.zy*float2(9,10)+.6*mottle.g+seeds.xy;
                    cells.x+=frac(.5*floor(cells.y))*.85;
                    float spot=length(frac(cells)-.5), soft=min(.13,fwidth(spot));
                    float back=smoothstep(_Fawn.x,_Fawn.y,q.y)*(1-smoothstep(_Fawn.z-.22,_Fawn.z,q.z))*(1-bare)*_Fawn.w;
                    float spots=(1-smoothstep(.13-soft,.22+soft,spot))*back*(1-smoothstep(10,37,d));
                    float grey=dot(albedo,float3(.3,.6,.1));
                    albedo=lerp(albedo,lerp(lerp(albedo,grey*float3(1.5,1.12,.78)+.02,.55*(1-bare)),float3(.50,.42,.30),.8*spots),life.x);
                }
                if(life.y>0)
                {
                    float face=smoothstep(_Silver.x,_Silver.y,q.z+.13*mottle.g), back=smoothstep(_Silver.z,_Silver.w,q.y+.12*mottle.g);
                    float silver=saturate(.12+.63*face+.4*back)*(1-bare)*(1-horn)*saturate(.75+1.6*strand);
                    albedo=lerp(albedo,dot(albedo,float3(.24,.66,.1))*1.3+.10,silver*life.y);
                }
                // Mud climbs the legs and dries on the belly.
                float dust=smoothstep(_Muzzle.z,.02,q.y+.28*mottle.g)*(1-.7*wet)*(.35+.4*mottle.g);
                albedo=lerp(albedo,TurfPigment(),.5*dust);

                float smooth=lerp(lerp(.24,.42,height),lerp(.36,.56,height),bare);
                smooth=lerp(smooth+.05*strand,.52,horn);
                smooth=lerp(smooth,.72,muzzle);
                smooth=lerp(smooth,.76,.65*wet);
                c.albedo=albedo*(1-.38*wet*(1-horn));
                // Detail finer than a pixel becomes roughness.
                float blur=saturate(max(length(rx),length(ry))*450-.3);
                c.smoothness=smooth-.10*blur*(1-horn);
                if(_Nacre>0)
                {
                    float facing=saturate(dot(normalize(i.n),GetWorldSpaceNormalizeViewDir(i.p)));
                    c.albedo*=1+.13*_Nacre*horn*cos(12*facing+float3(0,2,4));
                    c.smoothness=lerp(c.smoothness,.8,horn);
                }
                c.f0=lerp(.028,.040,horn);
                c.fur=(1-bare)*(1-horn)*(1-.7*wet)*(1-_Cover);
                c.smoothness+=.10*_Cover*(1-bare)*(1-horn);
                c.wrap=lerp(float3(.10,.085,.07),float3(.32,.13,.08),bare)*(1-horn);
                c.shade=form.x*lerp(.74,1,height)*min(1,.75+.5*tress.x);
                return c;
            }

            half4 Pigment(Surface i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 seeds=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaCoat), life=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaLife);
                float3 up=TransformObjectToWorldDir(float3(0,1,0));
                float3 form=SafeNormalize(i.n), n=form;
                float3 v=GetWorldSpaceNormalizeViewDir(i.p);
                float3 dx=ddx(i.p), dy=ddy(i.p), rx=ddx(i.local), ry=ddy(i.local);
                float d=distance(_WorldSpaceCameraPos,i.p);
                float3 slope=0;
                Coat c;
                if(i.part.x<.5)
                {
                    c=Hide(i,seeds,life,rx,ry,d,slope);
                    float3 bump;
                    bump.xy=SAMPLE_TEXTURE2D(_Form,sampler_Form,i.uv).xy*2-1;
                    bump.z=sqrt(saturate(1-dot(bump.xy,bump.xy)));
                    float3 t=SafeNormalize(i.t.xyz-n*dot(i.t.xyz,n)), b=cross(n,t)*sign(i.t.w);
                    n=SafeNormalize(t*bump.x+b*bump.y+n*bump.z);
                    form=n;
                    float3 tx=cross(dy,n), ty=cross(n,dx);
                    float denom=dot(tx,dx);
                    float2 rise=float2(dot(slope,rx),dot(slope,ry))*length(dx)/max(1e-6,length(rx));
                    n=SafeNormalize(n-(tx*rise.x+ty*rise.y)*sign(denom)/max(abs(denom),1.e-9));
                }
                else if(i.part.x<1.5) c=Globe(i.part.yz,n,v,dx,dy,seeds.y);
                else if(i.part.x<2.5) c=Quill(i.part,i.uv.x,Comb(i),seeds.x,i.local.y,life.x);
                else if(i.part.x>3.5) c=Horn(i.part,i.local);
                else
                {
                    c=(Coat)0;
                    c.albedo=float3(.27,.085,.08); c.wrap=float3(.35,.12,.08);
                    c.smoothness=.74; c.f0=.03; c.shade=.55;
                }
                float3 bounce=GroundBounce(up);
                float2 screenUV=GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(screenUV,false);
                HideSurface surface=PrepareHide(c.albedo,n,v,c.smoothness,c.f0,c.wrap,c.fur);
                float shade=c.shade*ao.indirectAmbientOcclusion;
                // A crease turned inside out would mirror the sky.
                if(_Folds>0) shade*=lerp(.12,1,smoothstep(-.30,.02,dot(SafeNormalize(i.n),v)));
                float3 color=c.albedo*HideAmbient(n,up,bounce)*lerp(shade,1,.25*shade*c.albedo);
                color+=c.albedo*c.fur*Pow4(1-surface.nv)*GroundLight()*.35*shade;
                float mirror=c.f0+(max(1-surface.roughness,c.f0)-c.f0)*Pow4(1-surface.nv)*(1-surface.nv);
                color+=HideMirror(reflect(-v,n),surface.roughness,bounce)*mirror*shade*lerp(1,.35,c.fur);
                // At range a few ribbons stand for the whole white underside.
                // Let scattered skylight fill their creases, still under canopy shade.
                if(_AlarmBrush>0 && i.part.w>.02 && i.part.x>1.5 && i.part.x<2.5)
                    color+=_Tip.rgb*GroundLight()*(.85*AlarmBrushWeight(i.uv.x,seeds.w,d));
                color*=saturate(UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaSky));
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                float open=lerp(1,ao.directAmbientOcclusion,.8)*lerp(.45,1,c.shade);
                color+=HideLight(sun,surface,n,v)*open;
                if(c.web>.05)
                {
                    // The lit face of the membrane shadows its own far side.
                    // Look for other occluders from just beyond the skin.
                    float through=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.p+sun.direction*.05));
                    float back=saturate(.25-.75*dot(form,sun.direction));
                    float veins=lerp(.6,1,SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*float3(7,7,7)).g);
                    color+=sun.color*through*c.web*back*veins*sqrt(c.albedo)*_Web.rgb
                        *(.55+1.1*Pow4(saturate(-dot(v,sun.direction))));
                }
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=screenUV;
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color+=HideLight(lamp,surface,n,v)*open;
                    LIGHT_LOOP_END
                #endif
                if(_MarineFog.w<=0) return half4(color,1);
                float3 lit=BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction=d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }

        Pass
        {
            // Bakes the tileable relief that every hide shares.
            Name "Relief"
            Tags { "LightMode"="HideRelief" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ReliefVert
            #pragma fragment ReliefFrag
            #include "../HideRelief.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Shadow
            #pragma shader_feature_local_vertex _REED
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            Surface Shadow(Skin v)
            {
                Surface o=Pose(v);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir=SafeNormalize(_LightPosition-o.p);
                #else
                    float3 lightDir=_LightDirection;
                #endif
                o.positionCS=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,o.n,lightDir)));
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
            #pragma target 4.5
            #pragma vertex Pose
            #pragma shader_feature_local_vertex _REED
            #pragma fragment Depth
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma shader_feature_local_vertex _REED
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Surface i) : SV_Target { Comb(i); return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}
