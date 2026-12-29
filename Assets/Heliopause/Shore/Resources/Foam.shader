Shader "Heliopause/Foam"
{
    // Sealing foam from the can, and the weld that is left when it has dried.
    // Fresh it is wet and lets light through. Then it grows a skin, yellows,
    // cracks along its cells and falls off cell by cell.
    Properties
    {
        _Pigment("Foam dye",Vector)=(0,0,0,0)
        _Age("Dried",Range(0,1))=0
        _Wet("Fresh",Range(0,1))=1
        _Cold("Frozen in vacuum",Range(0,1))=0
        _Metal("Plate with a weld",Range(0,1))=0
        _Room("Closed room",Range(0,1))=1
        _Wobble("Adrift",Range(0,1))=0
        _Seed("Pattern offset",Float)=0
        _Yield("Gives way to a suit",Range(0,1))=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Pigment;
        float _Age, _Wet, _Cold, _Metal, _Room, _Wobble, _Seed, _Yield;
        CBUFFER_END
        // Boots, shins and trunk of the pilot, as boxes with round edges. See FoamYard.Tread.
        float4x4 _FoamInto[5];
        float4 _FoamSpan[5];
        int _FoamBodies;

        // Foam is never seen inside a boot, not even in the frame it steps in.
        void Yield(float3 world)
        {
            if(_Yield<.5) return;
            for(int i=0;i<_FoamBodies;i++)
            {
                float3 b=abs(mul(_FoamInto[i],float4(world,1)).xyz)-_FoamSpan[i].xyz+_FoamSpan[i].w;
                clip(length(max(b,0))+min(max(b.x,max(b.y,b.z)),0)-_FoamSpan[i].w);
            }
        }

        float3 Scatter(float3 c)
        {
            uint3 q=uint3(int3(c)+int3(20000,20000,20000))*uint3(1597334673u,3812015801u,2798796415u);
            uint n=(q.x^q.y^q.z);
            return float3(n*uint3(1597334673u,3812015801u,2798796415u))*(1.0/4294967295.0);
        }

        // Nearest cell and how far its wall is. Way points from its middle.
        void Cells(float3 p,out float near,out float wall,out float3 way,out float3 id)
        {
            float3 base=floor(p);
            float second=9;
            near=9; way=0; id=0;
            [unroll] for(int x=-1;x<=1;x++)
            [unroll] for(int y=-1;y<=1;y++)
            [unroll] for(int z=-1;z<=1;z++)
            {
                float3 c=base+float3(x,y,z), s=Scatter(c), v=p-(c+s);
                float d=dot(v,v);
                if(d<near) { second=near; near=d; way=v; id=c; }
                else if(d<second) second=d;
            }
            near=sqrt(near);
            wall=sqrt(second)-near;
        }

        float3 Shiver(float3 p)
        {
            float t=_Time.y;
            return p*(1+_Wobble*.16*float3(sin(t*5.1+p.y*31+_Seed),sin(t*4.3+p.z*27+_Seed*2),sin(t*6.2+p.x*24-_Seed)));
        }

        // Dry crumbs leave one by one until nothing is there.
        void Crumble(float3 rest,float3 world)
        {
            Yield(world);
            float gone=saturate((_Age-.66)/.34)*(1-_Metal);
            if(gone<=0) return;
            float near,wall; float3 way,id;
            Cells(rest*38+_Seed,near,wall,way,id);
            float hold=Scatter(id+91).x*.94+.05;
            clip(hold-gone-.12*saturate(near-.45));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #define FOG_EXP2 1 // As in HullSurface
            // Every light of a ship shines on it, whatever layer the part under it has.
            #define GetMeshRenderingLayer() 1u
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            struct Attributes { float3 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 dye : TEXCOORD1; };
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 rest : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half4 dye : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(Shiver(v.position));
                o.clip=TransformWorldToHClip(o.world);
                o.rest=v.position;
                o.normal=v.normal;
                o.uv=v.uv;
                // Streams can carry several colours. Clumps use one per renderer.
                o.dye=any(v.dye.rgb) ? v.dye : _Pigment;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                Crumble(i.rest,i.world);
                float3 p=i.rest+_Seed, n=normalize(i.normal), view=GetWorldSpaceNormalizeViewDir(i.world);
                // Through the gaps of a dry clump its far side shows from within.
                if(dot(TransformObjectToWorldNormal(n),view)<-.12) n=-n;
                float pixel=length(fwidth(i.rest));
                SurfaceData s=(SurfaceData)0;
                s.alpha=1;
                s.occlusion=1;
                float through=0;
                if(_Metal>.5)
                {
                    // Brushed plate. X is one on the bead, y runs along it.
                    float brush=Scatter(floor(float3(p.x*90,p.y*1400,p.z*1400))).x;
                    float stain=Scatter(floor(p*300)).y;
                    s.albedo=lerp(.44,.53,brush)*half3(1,.985,.95);
                    s.metallic=.55; // A closed room mirrors little
                    s.smoothness=.50+.12*brush;
                    float bead=saturate(i.uv.x);
                    float ripple=frac(i.uv.y);
                    // Straw, then violet and blue, where the weld ran hot.
                    float heat=saturate(i.uv.x);
                    half3 temper=lerp(half3(.62,.47,.24),half3(.25,.23,.40),smoothstep(.55,.88,heat));
                    s.albedo=lerp(s.albedo,temper,.8*smoothstep(.25,.75,heat)*(1-step(.99,bead)));
                    if(bead>.99)
                    {
                        s.albedo=lerp(half3(.33,.32,.31),half3(.50,.47,.42),ripple);
                        s.smoothness=.42+.2*ripple;
                        s.occlusion=.55+.45*smoothstep(0,.25,ripple);
                    }
                    s.albedo*=.93+.12*stain;
                }
                else
                {
                    float3 warp=p+.006*sin(p.yzx*61+p.zxy*37);
                    float n1,w1,n2,w2,n3,w3; float3 v1,v2,v3,id1,id2,id3;
                    Cells(warp*74,n1,w1,v1,id1);     // Bubbles as wide as a finger
                    Cells(warp*215,n2,w2,v2,id2);    // Froth
                    Cells(warp*27,n3,w3,v3,id3);     // Blisters, and later the plates between cracks
                    float fine=saturate(1.6-pixel*420), mid=saturate(1.6-pixel*150);
                    float3 r1=Scatter(id1+7), r3=Scatter(id3+3);
                    float dry=smoothstep(.04,.55,_Age), old=smoothstep(.45,1,_Age);
                    // Slick and swollen in some places, all froth in others.
                    float slick=smoothstep(.62,.30,sin(p.x*23+2*sin(p.z*19))*sin(p.y*21+2*sin(p.x*17))*.5+.5+.12*(r3.z-.5))*(1-dry);
                    // Some bubbles stand out and some have burst.
                    float bubble=r1.x>.30 ? 1 : -.75;
                    float dome=smoothstep(.62,.05,n1), blister=r3.y>.62 ? smoothstep(.52,.08,n3) : 0;
                    // Domes that sink back to level where they meet, or they look like scales.
                    float3 bump=v1*(1.5*bubble*mid*smoothstep(0,.30,w1)*(1-.8*slick))+v2*(1.1*fine*smoothstep(0,.32,w2)*(1-.55*slick))+v3*(1.7*(r3.y>.62)*smoothstep(0,.28,w3));
                    n=normalize(n+bump*lerp(.85,.55,dry)*(1-.3*_Cold));
                    float crease=(1-smoothstep(0,.22,w1))*(1-.85*slick), froth=(1-smoothstep(0,.3,w2))*(1-.5*slick);
                    // Off-white where it is thick and light, urine in the folds.
                    half3 wet=lerp(half3(.84,.79,.62),half3(.66,.49,.20),saturate(.34*crease+.3*froth*fine+.4*(r1.y>.8)*(1-slick)+.25*slick));
                    wet=lerp(wet,half3(.90,.87,.76),.8*blister);
                    float smear=sin(p.x*17+3*sin(p.y*11))*sin(p.y*13+2*sin(p.z*15))*.5+.5;
                    wet=lerp(wet,wet*half3(.90,.78,.52),.6*smear);
                    half3 crust=lerp(half3(.58,.37,.12),half3(.34,.19,.07),saturate(.6*smear+.5*crease));
                    crust=lerp(crust,half3(.46,.36,.22),.55*old*r1.z);
                    s.albedo=lerp(wet,crust,dry);
                    // Dye is deep in the folds. Air makes the domes paler, and all of it chalky when dry.
                    half tone=s.albedo.r;
                    half3 dyed=lerp(i.dye.rgb,1,lerp(.34*smoothstep(.60,.88,tone),.16,dry))*tone*lerp(1,1.45,dry);
                    s.albedo=lerp(s.albedo,dyed,i.dye.a);
                    // The gloss of cream would mirror the room, grey on a deep colour and like plastic.
                    s.smoothness=lerp(lerp(lerp(.62,.93,_Wet),lerp(.34,.46,_Wet),i.dye.a)-.15*froth*fine,.12,dry);
                    s.occlusion=1-.45*crease*mid-.2*froth*fine;
                    through=lerp(.52,.06,dry)*(1-.6*_Cold);
                    // It shrinks, and tears open between the blisters.
                    float gap=.02+.15*smoothstep(.22,.9,_Age);
                    float crack=smoothstep(gap,gap*.35,w3+.05*(n2-.5))*smoothstep(.16,.34,_Age);
                    float hair=smoothstep(.07,.02,w1)*smoothstep(.45,.75,_Age)*mid;
                    crack=max(crack,.7*hair);
                    s.albedo*=1-.86*crack;
                    s.occlusion*=1-.7*crack;
                    s.smoothness*=1-.8*crack;
                    if(_Cold>0)
                    {
                        float rime=saturate(.55+.6*n.y+.5*(r1.z-.5)+.4*froth);
                        half3 frost=lerp(half3(.80,.86,.90),.88*lerp(i.dye.rgb,1,.3),i.dye.a);
                        s.albedo=lerp(s.albedo,frost,_Cold*.8*rime);
                        s.smoothness=lerp(s.smoothness,.34,_Cold);
                    }
                    s.specular=0;
                }
                float3 normal=TransformObjectToWorldNormal(n);

                InputData d=(InputData)0;
                d.positionWS=i.world;
                d.positionCS=i.clip;
                d.viewDirectionWS=view;
                d.shadowCoord=TransformWorldToShadowCoord(i.world,false);
                d.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clip);
                d.preExposureMultiplier=GetPreExposureMultiplier();
                d.shadowMask=1;
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                half3 gather=SampleScreenSpaceGI(i.clip.xy,GetInvPreExposureMultiplier());
                #endif
                d.normalWS=normal;
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                d.bakedGI=gather;
                #else
                d.bakedGI=max(0,EvaluateAmbientProbe(normal))*(1-_Room);
                #endif
                half3 color=UniversalFragmentPBR(d,s,false,true,false,false,true,false,true).rgb;
                if(through>.01)
                {
                    // Light that went in at the far side comes out here, warmer unless it is dyed.
                    SurfaceData inner=s;
                    inner.albedo=s.albedo*lerp(half3(1.0,.86,.56),1,i.dye.a);
                    inner.smoothness=0;
                    inner.occlusion=1;
                    d.normalWS=normalize(-normal+.9*view);
                    #if !defined(_SCREEN_SPACE_IRRADIANCE)
                    d.bakedGI=max(0,EvaluateAmbientProbe(d.normalWS))*(1-_Room);
                    #endif
                    half3 glow=UniversalFragmentPBR(d,inner,false,true,false,false,true,false,true).rgb;
                    color=color*(1-.35*through)+glow*through;
                }
                color=ClampExposed(d.preExposureMultiplier*BlendDistanceFog(color,i.clip));
                return half4(color,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            struct Attributes { float3 position : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 clip : SV_POSITION; float3 rest : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 world=TransformObjectToWorld(Shiver(v.position));
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight=normalize(_LightPosition-world);
                #else
                float3 toLight=_LightDirection;
                #endif
                o.clip=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world,TransformObjectToWorldNormal(v.normal),toLight)));
                o.rest=v.position;
                o.world=world;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { Crumble(i.rest,i.world); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct Varyings { float4 clip : SV_POSITION; float3 rest : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings Vert(float3 position : POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(Shiver(position));
                o.clip=TransformWorldToHClip(o.world);
                o.rest=position;
                return o;
            }
            half Frag(Varyings i) : SV_Target { Crumble(i.rest,i.world); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float3 position : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 clip : SV_POSITION; float3 rest : TEXCOORD0; float3 normal : TEXCOORD1; float3 world : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(Shiver(v.position));
                o.clip=TransformWorldToHClip(o.world);
                o.rest=v.position;
                o.normal=TransformObjectToWorldNormal(v.normal);
                return o;
            }
            void Frag(Varyings i,out half4 normal : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                ,out uint layers : SV_Target1
            #endif
            )
            {
                Crumble(i.rest,i.world);
                // Nothing in alpha: it is too rough for reflections off the screen.
                normal=half4(PackNormalWSToTexture(normalize(i.normal)),0);
                #ifdef _WRITE_RENDERING_LAYERS
                layers=1u;
                #endif
            }
            ENDHLSL
        }
    }
}
