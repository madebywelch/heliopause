Shader "Heliopause/Suit"
{
    Properties
    {
        _BaseColor("Colour",Color)=(1,1,1,1)
        _Smoothness("Smoothness",Range(0,1))=.2
        _Metallic("Metallic",Range(0,1))=0
        // 0 woven cloth, 1 rubber, 2 enamel, 3 bare metal, 4 webbing, 5 turned alloy, 6 lamp
        _Kind("Kind",Float)=0
        _CrewColor("Crew colour of the panels, alpha switches them on",Color)=(0,0,0,0)
        [NoScaleOffset] _CrowdSkin("Skin",2D)="white" {}
        [NoScaleOffset] _CrowdLashes("Lashes",2D)="black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ _CROWD _CROWD_LOOSE _CROWD_FAR _CROWD_HAND
        #ifdef _CROWD_HAND
            #define _CROWD 1
            StructuredBuffer<float4> _HandRows;
            int _HandStride, _HandStart;
            float3x4 HandMatrix(uint row)
            {
                return float3x4(_HandRows[row],_HandRows[row+1],_HandRows[row+2]);
            }
        #endif
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/Crowd.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4x4 _Rest; // object space to the wearer's rest pose, in metres
            float4 _ChestEye; // first-person eye in world space, collar setback in metres
            half4 _BaseColor, _CrewColor;
            half4 _CrowdHair;
            half _Smoothness, _Metallic, _Kind;
        CBUFFER_END

        // Gloves share crowd paint, but their vertex tags carry joint weights, not face UVs.
        #if !defined(_CROWD_HAND) && (defined(_CROWD) || defined(_CROWD_LOOSE))
            #define CROWD_FACE 1
            TEXTURE2D(_CrowdSkin); SAMPLER(sampler_CrowdSkin);
            TEXTURE2D(_CrowdLashes); SAMPLER(sampler_CrowdLashes);
        #endif

        // One mesh carries every finish in a crowd. Look the values up by
        // paint, and shade them with the code of the single suit below.
        #if CROWD
            static half4 crowdColor;
            static half crowdSmooth, crowdMetal, crowdKind;
            static uint crowdWorn;
            float _CrowdSnow; // The same on everybody outside.
            #define _BaseColor crowdColor
            #define _Smoothness crowdSmooth
            #define _Metallic crowdMetal
            #define _Kind crowdKind
            #define TURN(v) Turn(turn,v)
        #else
            #define TURN(v) mul((float3x3)UNITY_MATRIX_M,v)
        #endif

        // Where a cabin suit wears the colour of its pilot: the chest, the
        // shoulders down to the arm band, and both sides of the hood. Cut out of
        // the cloth in the rest pose, so it needs no mesh and no draw of its own.
        half CrewPanel(float3 p)
        {
            float side=abs(p.x);
            float2 q=abs(p.xy-float2(0,1.195))-float2(.110,.090);
            float chest=p.z>0?length(max(q,0))-.030:1;
            // Metres down the upper arm from its joint.
            float arm=dot(float3(side,p.yz)-float3(.224,1.343,-.008),float3(.2260,-.9588,.1712));
            float shoulder=max(.205-side,arm-.100);
            float ear=side>.08?length(p.yz-float2(1.560,-.045))-.036:1;
            float d=min(chest,min(shoulder,ear)), soft=max(.0008,.5*fwidth(d));
            return smoothstep(soft,-soft,d);
        }

        // Every part of the suit shares one rest pose, so a pattern crosses the
        // seams between sleeve, cuff and glove without texture coordinates.
        // The moulded grip glove has its own origin and leaves the value at 0.
        struct Wear { float swell, wet, dipped, snow; bool suit, chest; };
        Wear Worn()
        {
            #if CROWD
                uint v=crowdWorn;
            #else
                uint v=unity_RendererUserValue;
            #endif
            Wear w;
            w.swell=(v&255)/127.5;
            w.wet=((v>>8)&255)/255.0;
            #if CROWD
                w.dipped=0; // Lamps are switched with these bits there.
                w.snow=((v>>24)&1)*_CrowdSnow;
            #else
                // Metres up the wearer that have been under water and are not yet dry.
                w.dipped=((v>>26)&31)/15.5;
                w.snow=((v>>16)&255)/255.0;
            #endif
            w.suit=(v>>31)&1;
            w.chest=(v>>25)&1;
            return w;
        }

        struct Cloth
        {
            float4 p : POSITION;
            float3 n : NORMAL;
            #if CROWD
                float4 tag : TEXCOORD0; // bone, paint
                uint id : SV_InstanceID;
                #ifdef _CROWD_HAND
                    float3 openPalm : TEXCOORD1;
                    float3 openNormal : TEXCOORD2;
                #endif
            #else
                float4 laid : TEXCOORD0; // a glove, laid open: metres, and 2. 3 is cloth with folds of its own
                float3 laidN : TEXCOORD1;
            #endif
        };
        struct Fit
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float3 rest : TEXCOORD2;
            float3 restN : TEXCOORD3;
            #if CROWD
                nointerpolation float4 turn : TEXCOORD4;
                nointerpolation uint2 who : TEXCOORD5;
                nointerpolation half4 tab : TEXCOORD6;
                #if CROWD_FACE
                    float2 uv : TEXCOORD7;
                #endif
            #else
                nointerpolation half bent : TEXCOORD4;
            #endif
        };

        #if CROWD
        void Wearing(Fit i)
        {
            float4 paint=_CrowdPaint[i.who.y], gloss=_CrowdGloss[i.who.y];
            crowdWorn=i.who.x;
            crowdKind=paint.w;
            crowdColor=half4(gloss.w>.5 && gloss.w<1.5?i.tab.rgb:paint.rgb,1);
            // The cloth of the hood has its own mark and takes the colour as well.
            if(gloss.w>1.5 || gloss.w>-1.5 && gloss.w<-.5 && paint.w<.5) crowdColor.rgb=lerp(crowdColor.rgb,i.tab.rgb,CrewPanel(i.rest));
            crowdSmooth=gloss.x;
            crowdMetal=gloss.y;
            #if CROWD_FACE
                // Cut the lashes in colour, depth, normals and shadow alike.
                if(gloss.z==-6) clip(SAMPLE_TEXTURE2D_BIAS(_CrowdLashes,sampler_CrowdLashes,i.uv,-.7).r-.44);
            #endif
            #ifndef _CROWD
                Fray(i.positionCS.xy,i.tab.a);
            #endif
        }
        #endif

        Fit Dressed(Cloth v,bool shadow)
        {
            Fit o;
            #ifdef _CROWD_HAND
                // Six rows for a rigid grip and its inverse transpose, or
                // three per joint for a glove closing on a ladder.
                uint row=(uint)_HandStart+v.id*(uint)_HandStride;
                float3x4 pose,normalPose;
                if(_HandStride==6)
                {
                    pose=HandMatrix(row);
                    normalPose=HandMatrix(row+3);
                }
                else
                {
                    pose=lerp(HandMatrix(row+3*(uint)v.tag.y),HandMatrix(row+3*(uint)v.tag.x),v.tag.z);
                    normalPose=pose;
                }
                o.p=mul(pose,float4(v.p.xyz,1));
                o.n=normalize(mul((float3x3)normalPose,v.n));
                o.rest=v.openPalm;
                o.restN=v.openNormal;
                o.turn=float4(0,0,0,1);
                o.who=uint2(0,(uint)v.tag.w);
                o.tab=1;
            #else
            float3 p=v.p.xyz;
            #if CROWD
                Stand at=Pose(v.tag,v.id);
                float4 turn=at.turn;
                crowdWorn=at.worn;
                // A hood that is down lies in its collar. One that is shut hides the face.
                float part=_CrowdGloss[at.paint].w;
                uint up=(at.worn>>16)&255;
                if(part<-1.5?up==0:part<-.5 && up==255) at.size=0;
                o.turn=turn;
                o.who=uint2(at.worn,at.paint);
                o.tab=at.tab;
                #if CROWD_FACE
                    o.uv=v.tag.zw;
                #endif
            #endif
            Wear worn=Worn();
            o.rest=worn.suit?mul(_Rest,float4(p,1)).xyz:p;
            o.restN=normalize(worn.suit?mul((float3x3)_Rest,v.n):v.n);
            #if CROWD
                o.p=at.shift+TURN(p)*at.size;
                o.n=TURN(v.n);
            #else
                o.p=TransformObjectToWorld(p);
                o.n=TransformObjectToWorldNormal(v.n);
                o.bent=v.laid.w>2.5?2:v.laid.w>1.5?1:0;
                if(o.bent==1) { o.rest=v.laid.xyz; o.restN=v.laidN; }
            #endif
            // The ribs lift the front and sides between the belt and the neck
            // ring. Straps and plates ride on the same smooth displacement.
            float lift=smoothstep(.98,1.14,o.rest.y)*(1-smoothstep(1.29,1.37,o.rest.y))*worn.swell;
            if(lift>0)
            {
                float3 shift=o.rest*float3(.020,0,o.rest.z>0?.062:.012);
                shift.y=.0045;
                shift*=lift;
                float3x3 rest=(float3x3)_Rest;
                float3 os=mul(shift,rest)/max(1.e-8,dot(rest[0],rest[0]));
                o.p+=TURN(os);
            }
            // The exported collar and the tops of the straps are pressed flat, in
            // their own order, under the gaiter of the neck ring.
            float proud=o.rest.y-1.372;
            if(worn.chest && proud>0)
            {
                float press=.9*proud*(1-smoothstep(1,1.25,length((o.rest.xz+float2(0,.004))/float2(.166,.162))));
                float3x3 rest=(float3x3)_Rest;
                o.p-=TURN(rest[1]*(press/max(1.e-8,dot(rest[1],rest[1]))));
            }
            #if !CROWD
                // Keep the full jacket in reflections and shadows. Only the wearer
                // needs to see over the rim. Ease into the regular fit at the belt.
                float3 eye=GetCameraPositionWS()-_ChestEye.xyz;
                if(!shadow && _ChestEye.w>0 && dot(eye,eye)<.000025)
                    o.p-=UNITY_MATRIX_V[1].xyz*(_ChestEye.w*smoothstep(.88,1.30,o.rest.y));
            #endif
            #endif
            o.positionCS=TransformWorldToHClip(o.p);
            return o;
        }

        Fit Dress(Cloth v) { return Dressed(v,false); }

        half4 Depth(Fit i) : SV_Target
        {
            #if CROWD
                Wearing(i);
            #endif
            return i.positionCS.z;
        }
        ENDHLSL

        Pass
        {
            Name "Suit"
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

            float Hash(float3 p)
            {
                p=frac(p*.1031);
                p+=dot(p,p.zyx+31.32);
                return frac((p.x+p.y)*p.z);
            }

            // Turn the lattice away from the body axes, or folds step like bricks.
            static const float3x3 Askew=float3x3(.36,.48,-.80,-.80,.60,0,.48,.64,.60);

            // Value noise with its analytic gradient in yzw.
            float4 Lumps(float3 q)
            {
                float3 x=mul(Askew,q);
                #ifdef _CROWD_FAR
                    return float4(.5,0,0,0);
                #endif
                float3 i=floor(x), w=x-i;
                float3 u=w*w*w*(w*(w*6-15)+10), du=30*w*w*(w*(w-2)+1);
                float a=Hash(i), b=Hash(i+float3(1,0,0)), c=Hash(i+float3(0,1,0)), d=Hash(i+float3(1,1,0));
                float e=Hash(i+float3(0,0,1)), f=Hash(i+float3(1,0,1)), g=Hash(i+float3(0,1,1)), h=Hash(i+1);
                float k1=b-a,k2=c-a,k3=e-a,k4=a-b-c+d,k5=a-c-e+g,k6=a-b-e+f,k7=-a+b+c-d+e-f-g+h;
                float3 slope=du*float3(k1+k4*u.y+k6*u.z+k7*u.y*u.z,k2+k5*u.z+k4*u.x+k7*u.z*u.x,k3+k6*u.x+k5*u.y+k7*u.x*u.y);
                return float4(a+k1*u.x+k2*u.y+k3*u.z+k4*u.x*u.y+k5*u.y*u.z+k6*u.z*u.x+k7*u.x*u.y*u.z,mul(slope,Askew));
            }

            // A sharp crease between two soft rolls of cloth. xyz is the slope,
            // w the height above the bottom of the fold from 0 to 1.
            float4 Fold(float3 p,float3 scale,float height)
            {
                #ifdef _CROWD_FAR
                    return float4(0,0,0,.62);
                #endif
                float4 n=Lumps(p*scale), m=Lumps(p*scale*2.3+17);
                n=float4(n.x*.74+m.x*.26,n.yzw*.74+m.yzw*.60);
                float t=2*n.x-1, r=saturate(abs(t)*1.35);
                return float4(height*2*(1-r)*sign(t)*2.7*n.yzw*scale,1-(1-r)*(1-r));
            }

            // Loose cloth hangs in rounded rolls that run on and fade out. A
            // crease in every valley would close into cells, like dry mud.
            float4 Roll(float3 p,float3 scale,float height)
            {
                float4 n=Lumps(p*scale), m=Lumps(p*scale*1.9+31);
                n=n*.72+float4(m.x*.28,m.yzw*.53);
                float2 wave=float2(sin(9.4*n.x),cos(9.4*n.x));
                return float4(height*4.7*wave.x*n.yzw*scale,.5-.5*wave.y);
            }

            // The modelled folds are 9 mm quads with hard edges, which shade as
            // steps. Give cloth the normal of the limb underneath instead.
            float3 Limb(float3 p,float3 n)
            {
                static const float4 a[5]={float4(.224,1.343,-.008,.08),float4(.290,1.063,.042,.075),
                    float4(.114,.875,0,.11),float4(.139,.486,.031,.09),float4(0,1.30,0,.19)};
                static const float3 b[5]={float3(.290,1.063,.042),float3(.272,.893,.256),
                    float3(.139,.486,.031),float3(.156,.171,.012),float3(0,.92,0)};
                float side=p.x<0?-1:1;
                float3 q=float3(abs(p.x),p.yz), best=n;
                float nearest=10;
                [unroll] for(int k=0;k<5;k++)
                {
                    float3 axis=b[k]-a[k].xyz, d=q-a[k].xyz;
                    d-=axis*saturate(dot(d,axis)/dot(axis,axis));
                    if(k==4) d.z*=1.45;
                    float r=length(d)/a[k].w;
                    if(r<nearest) { nearest=r; best=k==4?d*float3(1,1,1.45):d; }
                }
                best=normalize(best)*float3(side,1,1);
                return normalize(lerp(n,best,.62*smoothstep(.25,.75,dot(n,best))));
            }

            // Set by Spacewalk while its pilot floats: what a sunlit suit gives back to itself.
            float4 _SuitBounce;

            struct Finish { float3 slope; half3 albedo; half smoothness, metallic, cavity; };

            // Two sets of yarn crossing in the plane that best faces the surface.
            // Heavier yarns every few centimetres stop a tear from running.
            void Weave(float2 q,float pitch,float strength,inout float2 slope,inout float gap,inout float rib)
            {
                float2 u=q/pitch;
                float2 cell=floor(u), f=u-cell-.5;
                float over=fmod(abs(cell.x+cell.y),2)<.5;
                float2 across=over?f:f.yx;
                float2 bump=float2(-across.x*2.2,-.9*sin(3.14159*across.y));
                slope+=strength*(over?bump:bump.yx);
                gap+=strength*(4*across.x*across.x);
                float2 bar=abs(frac(u/11)-.5)*11;
                rib+=strength*saturate(1-min(bar.x,bar.y));
            }

            // Two lengths of taut webbing wrap over the field pack. The padding
            // rises out of the pinch on either side of each bound edge.
            void PackStraps(float3 p,float footprint,float grain,inout Finish f)
            {
                float across=abs(p.x)-.101;
                float d=abs(across)-.019;
                float aa=max(.0006,.5*footprint);
                float tape=1-smoothstep(-aa,aa,d);
                float lip=1-smoothstep(0,.003+aa,abs(d+.001));
                float pinch=1-smoothstep(0,.014+aa,abs(d-.004));
                float rise=smoothstep(0,.009,d)*(1-smoothstep(.009,.027,d));
                f.slope*=1-.82*tape;
                f.slope.x+=sign(p.x)*sign(across)*(.46*rise-.58*lip);
                f.cavity*=1-.62*pinch;
                f.albedo*=1-.38*pinch;

                // Pale selvage and short pairs of orange bar tacks at the ends.
                float selvage=1-smoothstep(.0007,.0015+aa,abs(d+.003));
                float endDistance=abs(abs(p.y-1.212)-.089);
                float tack=(1-smoothstep(.001,.002+aa,abs(endDistance-.0035)))
                    *(1-smoothstep(.011,.014+aa,abs(across)));
                float detail=1-smoothstep(.003,.009,footprint);
                half3 yarn=f.albedo*(.31+.23*grain+detail*.90*selvage);
                yarn=lerp(yarn,half3(.43,.135,.034),detail*tack);
                f.albedo=lerp(f.albedo,yarn,tape);
                f.smoothness+=.09*tape;
            }

            #if CROWD_FACE
            // Man.shader at crowd scale. The negative gloss slot is -1-layer.
            Finish FaceFinish(float2 uv,float layer)
            {
                Finish f=(Finish)0;
                f.cavity=1;
                f.smoothness=_Smoothness;
                f.albedo=_BaseColor.rgb;
                if(layer==3)
                {
                    float2 q=2*uv-1;
                    float d=length(q), edge=fwidth(d)+.012;
                    half3 iris=f.albedo*lerp(.05,1,smoothstep(.12,.18,d));
                    f.albedo=lerp(iris,half3(.60,.565,.53),smoothstep(.415-edge,.415+edge,d));
                    f.albedo*=lerp(.30,1,smoothstep(.62,.10,q.y))*lerp(.55,1,smoothstep(1.02,.55,abs(q.x)));
                }
                else if(layer==0 || layer==4)
                {
                    half4 skin=SAMPLE_TEXTURE2D(_CrowdSkin,sampler_CrowdSkin,uv);
                    // The single cap omits whole triangles along its edge. Carry
                    // the same roots across the exposed scalp using ManSkin alpha.
                    half cover=smoothstep(0,.76,skin.a);
                    f.albedo=lerp(skin.rgb,_CrowdHair.rgb,cover);
                    f.smoothness=lerp(.40,.16,cover);
                }
                return f;
            }
            #endif

            Finish Material(float3 p,float3 n,float footprint,Wear worn,float bend)
            {
                Finish f;
                f.slope=0;
                f.albedo=_BaseColor.rgb;
                #if !CROWD
                    if(_CrewColor.a>0) f.albedo=lerp(f.albedo,_CrewColor.rgb,CrewPanel(p));
                #endif
                f.smoothness=_Smoothness;
                f.metallic=_Metallic;
                f.cavity=1;
                float4 broad=Lumps(p*float3(6,5,6)+3.1);
                float4 patch=Lumps(p*31+7);
                float4 speck=Lumps(p*190);
                float close=saturate(1.6-footprint*1100);
                float side=abs(p.x);
                bool cloth=_Kind<.5 || _Kind>3.5 && _Kind<4.5;
                [branch] if(cloth)
                {
                    // Cloth gathers at the elbows, knees, waist and groin and
                    // stays taut over the shoulders, shins and pack.
                    float elbow=exp(-pow((p.y-1.06)/.085,2))*step(.2,side);
                    float wrist=exp(-pow((p.y-.93)/.05,2))*step(.2,side);
                    float knee=exp(-pow((p.y-.50)/.09,2));
                    float hip=exp(-pow((p.y-.90)/.075,2))*step(side,.25);
                    float ankle=exp(-pow((p.y-.215)/.05,2));
                    float armpit=exp(-pow((p.y-1.29)/.07,2))*smoothstep(.10,.17,side)*step(side,.26);
                    float slack=worn.suit?saturate(.30+elbow+wrist+knee+hip+ankle+armpit):.35;
                    float web=_Kind>3.5?.25:1;
                    float3 q=p+.016*broad.yzw+.004*patch.yzw;
                    float4 rolls=Roll(q,float3(5,15,5),.0036*slack*web);
                    float4 creases=Fold(q.zxy+5.3,float3(17,24,38),.0019*slack*slack*web);
                    float4 pucker=Fold(p.yzx+9.1,float3(75,70,80),.00032*web);
                    f.slope+=rolls.xyz+creases.yzx+pucker.zxy;
                    f.cavity=lerp(1,smoothstep(-.2,.9,rolls.w),.42*slack)*lerp(1,smoothstep(-.1,.8,creases.w),.26*slack*slack)*lerp(1,pucker.w,.10);

                    float3 a=abs(n);
                    float axis=max(a.x,max(a.y,a.z));
                    float next=a.x+a.y+a.z-axis-min(a.x,min(a.y,a.z));
                    float2 plane=axis==a.x?p.zy:axis==a.y?p.xz:p.xy;
                    float pitch=_Kind>3.5?.0032:.0021;
                    float clean=smoothstep(.02,.16,axis-next)*saturate(1.35-footprint/pitch*1.8);
                    float2 yarn=0;
                    float gap=0, rib=0;
                    [branch] if(clean>0) Weave(plane,pitch,clean,yarn,gap,rib);
                    // Between clear yarns and a flat tone the ripstop still shows.
                    float far=saturate(1.3-footprint/.012)*(1-clean);
                    float2 bar=abs(frac(plane/(pitch*11))-.5)*11;
                    rib=max(rib,far*.5*saturate(1.4-min(bar.x,bar.y)));
                    if(_Kind>3.5) rib=0;
                    yarn*=.34;
                    f.slope+=axis==a.x?float3(0,yarn.y,yarn.x):axis==a.y?float3(yarn.x,0,yarn.y):float3(yarn,0);
                    f.albedo*=(1-.24*gap)*(1+.13*rib);
                    // Sun and washing bleach the high folds first.
                    f.albedo*=lerp(.94,1.05,rolls.w)*(.88+.24*broad.x);
                    f.albedo=lerp(f.albedo,dot(f.albedo,.333)*half3(1.08,1.02,.92),.22*patch.x);
                    f.smoothness+=.07*(patch.x-.5)-.05*gap;
                    // Only the padded back uses this thread behind the chest.
                    if(worn.chest && _Kind>3.5 && p.z<-.10)
                        PackStraps(p,footprint,speck.x,f);
                }
                else if(_Kind<1.5)
                {
                    f.slope+=(patch.yzw*31*.00018+speck.yzw*190*.000030*close);
                    float scuff=smoothstep(.56,.78,.65*patch.x+.35*speck.x);
                    f.albedo=lerp(f.albedo*(.84+.32*patch.x),f.albedo*1.9+.012,.45*scuff);
                    f.smoothness+=.20*(broad.x-.5)-.14*scuff+.08*(speck.x-.5);
                }
                else
                {
                    float bare=_Kind>2.5;
                    // Bevels lose their coat first, then random knocks do.
                    float edge=smoothstep(70,260,bend);
                    float knock=smoothstep(.76,.82,patch.x*.50+speck.x*.42+.18*edge);
                    float worn01=saturate(edge*smoothstep(.36,.60,patch.x*.7+speck.x*.3)+knock*.8);
                    float3 hair=Lumps(p*float3(900,70,520)+broad.x*4).xyz;
                    float scratch=smoothstep(.77,.90,hair.x)*close*smoothstep(.40,.65,broad.x);
                    f.slope+=broad.yzw*6*.0005+patch.yzw*31*.000045+speck.yzw*190*.0000085*close;
                    if(bare)
                    {
                        f.albedo*=lerp(.62,1.12,saturate(.5+.9*(patch.x-.5)+.5*edge));
                        f.smoothness+=.22*(patch.x-.5)+.12*(speck.x-.5)+.10*edge-.10*scratch;
                        [branch] if(_Kind>4.5 && _Kind<5.5)
                        {
                            // The tool left fine rings about the neck. Handling
                            // has burnished them away along the bevels.
                            float2 around=normalize(p.xz-float2(0,.014)+1.e-5);
                            float3 lay=float3(p.y*2100,dot(p.xz,around)*2100,0);
                            float groove=Lumps(lay+float3(0,0,atan2(around.x,around.y)*9)).x-.5;
                            float coarse=Lumps(lay*.16+float3(0,0,atan2(around.x,around.y)*3)).x-.5;
                            groove=(groove*close+.6*coarse)*(1-.8*edge);
                            f.slope+=groove*.16*(n.y*float3(around.x,0,around.y)-dot(n.xz,around)*float3(0,1,0));
                            f.albedo*=1+.22*groove+.30*edge;
                            f.smoothness+=.20*groove+.10*edge;
                        }
                    }
                    else
                    {
                        f.albedo*=.88+.20*broad.x;
                        f.albedo=lerp(f.albedo,half3(.17,.165,.155),worn01*.85);
                        f.albedo*=1-.22*scratch;
                        f.metallic=lerp(f.metallic,.75,worn01*.8);
                        f.smoothness+=.14*(broad.x-.5)+.12*(patch.x-.5)-.22*worn01-.15*scratch;
                    }
                }

                // Dust works up from the boots, settles on the shoulders and
                // packs into anything that faces the ground it was shed from.
                // Cloth wicks past the line it was dipped to, and dries from
                // its high threads down into the creases.
                if (worn.suit && worn.dipped>.01)
                {
                    float edge=worn.dipped+.09*(broad.x-.5)+.05*(patch.x-.5)+.05*(1-f.cavity);
                    worn.wet=max(worn.wet,smoothstep(edge+.05,edge-.07,p.y)*smoothstep(.0,.16,worn.dipped));
                }
                float dusty=Aerosol(_WorldVariant);
                half3 soil=lerp(half3(.155,.128,.092),half3(.36,.205,.105),dusty);
                float low=worn.suit?smoothstep(.72,.04,p.y+.22*(broad.x-.5)):.10;
                float settle=.16*saturate(n.y)*smoothstep(.35,.7,broad.x);
                float grime=saturate(.86*low*smoothstep(.20,.75,.5*patch.x+.5*speck.x+.30*low)+settle+
                    .30*(1-f.cavity)+.20*smoothstep(.55,.85,broad.x*.6+patch.x*.4));
                grime*=1-.6*worn.wet;
                f.albedo=lerp(f.albedo,soil*(.75+.5*speck.x),grime*(cloth?.62:.52));
                f.smoothness*=1-.62*grime;
                f.metallic*=1-.75*grime;

                float soak=worn.wet*(cloth?1:.35);
                f.albedo*=1-.42*soak;
                f.smoothness=saturate(lerp(f.smoothness,cloth?.52:.86,worn.wet*.8));
                return f;
            }

            #ifdef _CROWD_FAR
            // One picture of the sky and the land serves every small dome.
            TEXTURECUBE(_DomeSky);
            SAMPLER(sampler_DomeSky);
            half3 Dome(Fit i,float3 v)
            {
                // The glass is an ellipsoid whatever shape the triangles have.
                float3 n=normalize(Turn(i.turn,(i.rest-float3(0,1.538,.012))/float3(.0243,.0470,.0258)));
                float nv=saturate(dot(n,v)), graze=smoothstep(.42,.05,nv);
                float3 r=reflect(-v,n), L=_MainLightPosition.xyz;
                half3 scene=SAMPLE_TEXTURECUBE_BIAS(_DomeSky,sampler_DomeSky,r,0).rgb;
                half3 coat=lerp(half3(.415,.382,.340),half3(.95,.95,.94),graze*graze);
                half3 ambient=SampleSH(n);
                half level=dot(scene,half3(.3,.6,.1))/max(.01,dot(ambient,half3(.3,.6,.1)));
                half3 color=scene*coat*lerp(.62,1,smoothstep(0,.9,level))+.12*scene;
                float3 sun=_MainLightColor.rgb*MainLightRealtimeShadow(TransformWorldToShadowCoord(i.p));
                float off=length(r-L), px=fwidth(off);
                color+=sun*(1-smoothstep(.30,.85,_LocalSun.w))*
                    (24*smoothstep(.019+px,.012-px*.5,off)*saturate(.019/max(px,.004))+.07*exp(-off*off/.0011));
                half3 soil=lerp(half3(.20,.17,.125),half3(.38,.22,.115),Aerosol(_WorldVariant));
                color=lerp(color,soil*(ambient+sun*saturate(dot(n,L))*.8),.12*smoothstep(1.555,1.450,i.rest.y));
                return color*lerp(.28,1,smoothstep(1.4375,1.4455,i.rest.y));
            }
            #endif

            half4 Shade(Fit i) : SV_Target
            {
                #if CROWD
                    Wearing(i);
                    float4 turn=i.turn;
                #endif
                Wear worn=Worn();
                #if !CROWD
                    worn.suit=worn.suit && i.bent!=1;
                #endif
                float3 v=GetWorldSpaceNormalizeViewDir(i.p);
                #ifdef _CROWD_FAR
                    if(_Kind>6.5) return half4(BlendDistanceFog(Dome(i,v),i.positionCS),1);
                #endif
                float3 n=normalize(i.n), restN=normalize(i.restN);
                float3 dx=ddx(i.rest), dy=ddy(i.rest);
                float footprint=max(length(dx),length(dy));
                // Convex bevels turn the normal quickly over a short distance.
                float3 nx=ddx(restN), ny=ddy(restN);
                float bend=(dot(nx,dx)+dot(ny,dy))/max(1.e-9,dot(dx,dx)+dot(dy,dy));
                Finish f;
                #if CROWD_FACE
                    float layer=-1-_CrowdGloss[i.who.y].z;
                    [branch] if(layer>=0) f=FaceFinish(i.uv,layer);
                    else
                #endif
                    f=Material(i.rest,restN,footprint,worn,bend);
                float3x3 rest=(float3x3)_Rest;
                float3 slope=f.slope;
                bool faceted=worn.suit && (_Kind<.5 || _Kind>3.5 && _Kind<4.5);
                #if CROWD
                    faceted=faceted && !((i.who.x>>28)&1);
                #else
                    faceted=faceted && i.bent<1.5;
                #endif
                #if CROWD_FACE
                    faceted=faceted && layer<0;
                #endif
                if(faceted) slope+=restN-Limb(i.rest,restN);
                slope-=restN*dot(slope,restN);
                float3 os=worn.suit?mul(slope,rest)/sqrt(max(1.e-8,dot(rest[0],rest[0]))):slope;
                float3 tilt=TURN(os);
                #if !CROWD || defined(_CROWD_HAND)
                    // Each finger has turned its own way since it lay flat.
                    #if !CROWD
                    if(i.bent==1)
                    #endif
                    {
                        float3 axis=cross(restN,n);
                        tilt=slope+cross(axis,slope)+cross(axis,cross(axis,slope))/max(.05,1+dot(restN,n));
                    }
                #endif
                tilt*=length(slope)/max(1.e-6,length(tilt));
                float rise=dot(n,_SnowUp.xyz);
                n=normalize(n-tilt);
                [branch] if(worn.snow>.004)
                {
                    // Flakes lodge on the shoulders, the pack and the neck ring.
                    float held=smoothstep(.30,.58,1.6*worn.snow*smoothstep(.22,.80,rise)+.55*(Lumps(i.rest*44).x-.5)+.35*(Lumps(i.rest*150).x-.5))
                        *saturate(14*worn.snow);
                    f.albedo=lerp(f.albedo,SnowTint,held);
                    f.smoothness=lerp(f.smoothness,.22,held);
                    f.metallic*=1-held;
                    f.cavity=lerp(f.cavity,1,.7*held);
                    n=normalize(lerp(n,normalize(i.n),.6*held));
                }

                InputData input=(InputData)0;
                input.positionWS=i.p;
                input.normalWS=n;
                input.viewDirectionWS=v;
                input.shadowCoord=TransformWorldToShadowCoord(i.p,false);
                input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                input.preExposureMultiplier=GetPreExposureMultiplier();
                SurfaceData s=(SurfaceData)0;
                // The neck ring lamps come up as the daylight goes.
                if(_Kind>5.5) s.emission=half3(5.2,4.7,3.9)*(1-smoothstep(.10,.55,dot(GroundLight(),.333)));
                s.alpha=1;
                s.albedo=f.albedo;
                s.metallic=f.metallic;
                s.smoothness=saturate(f.smoothness);
                s.occlusion=f.cavity;
                // The hem of the gaiter shades the cloth it is sewn to.
                if(worn.chest)
                {
                    float open=smoothstep(.92,1.24,length((i.rest.xz+float2(0,.029))/float2(.170,.139)));
                    s.occlusion*=lerp(1,lerp(.30,1,open),smoothstep(1.285,1.325,i.rest.y));
                }

                #ifdef _CROWD_FAR
                    // Lenses of a vehicle, lit by its own switches.
                    float lens=_CrowdGloss[i.who.y].z;
                    if(lens>.5 && (i.who.x>>(lens>1.5?27:26)&1)) s.emission=lens>1.5?half3(2.1,.04,.01):half3(3.4,4,4.2);
                #endif

                GIParams gi=(GIParams)0;
                gi.positionWS=i.p;
                gi.normalWS=n;
                gi.viewDirWS=v;
                gi.positionSS=i.positionCS.xy;
                InitializeBakedGI(gi,input.bakedGI,input.shadowMask);
                // It comes from the chest and helmet behind the hands, so most of it from the eye.
                input.bakedGI+=_SuitBounce.rgb*(.25+.75*saturate(dot(n,v)));
                half3 color=UniversalFragmentPBR(input,s,false,true,false,false,true,false,true).rgb;
                // Loose fibres catch the light along the outline of the cloth.
                if(_Kind<.5) color+=f.albedo*input.bakedGI*(.55*pow(1-saturate(dot(n,v)),3.5)*f.cavity);
                return half4(BlendDistanceFog(color,i.positionCS),1);
            }
            ENDHLSL
        }

        // A plan of the wearer's own shoulders, as the dome above them would see
        // it. HelmetMirror draws it in the frame of the neck ring.
        Pass
        {
            Name "Relief"
            Tags { "LightMode"="HelmetRelief" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Plan
            #pragma fragment Survey
            float4x4 _DomeWearer; // world to the rest pose of the ring
            Fit Plan(Cloth v)
            {
                Fit o=Dressed(v,true);
                o.rest=mul(_DomeWearer,float4(o.p,1)).xyz;
                o.restN=mul((float3x3)_DomeWearer,o.n);
                float up=saturate((o.rest.y-.6)/1.2);
                #if !UNITY_REVERSED_Z
                    up=1-up;
                #endif
                o.positionCS=float4(o.rest.xz/.45,up,1);
                #if UNITY_UV_STARTS_AT_TOP
                    o.positionCS.y=-o.positionCS.y;
                #endif
                return o;
            }
            void Survey(Fit i,out half4 cloth : SV_Target0,out float4 shape : SV_Target1)
            {
                cloth=half4(_BaseColor.rgb*(1-.6*_Metallic),1);
                shape=float4(normalize(i.restN),i.rest.y);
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
            Fit Shadow(Cloth v)
            {
                Fit o=Dressed(v,true);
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
            half4 Normals(Fit i) : SV_Target
            {
                #if CROWD
                    Wearing(i);
                #endif
                return half4(PackNormalWSToTexture(normalize(i.n)),0);
            }
            ENDHLSL
        }
    }
}
