Shader "Heliopause/Hull surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Figured veneer",2D)="white" {}
        [NoScaleOffset] _MakeMap("Roughness, height and bare metal of a painted hull",2D)="grey" {}
        [MainColor] _BaseColor("Finish",Color)=(1,1,1,1)
        _Tint("Raised fibre",Color)=(1,1,1,1)
        [HDR] _EmissionColor("Heat",Color)=(0,0,0,0)
        _Metallic("Metallic",Range(0,1))=0
        _Smoothness("Smoothness",Range(0,1))=.5
        _ClearCoatMask("Coat",Range(0,1))=0
        _ClearCoatSmoothness("Coat smoothness",Range(0,1))=.88
        _Grain("Relief slice",Float)=0
        _Pitch("Relief repeats per metre",Float)=2.2
        _Relief("Relief slope",Float)=.05
        _Turn("Grain runs vertically",Float)=0
        _Veneer("Mapped figure, 2 for a hull with a picture round it",Float)=0
        _DrawerLight("Drawer strip in deck space",Vector)=(0,0,0,0)
        _CarvingZ("Ceramic relief plane in deck space",Float)=0
        _Wear("Bare edges",Range(0,1))=0
        _Soil("Soiling",Range(0,1))=0
        _Plating("Exterior plating",Range(0,1))=0
        _Field("Weather exposure",Range(0,1))=0
        _Deck("Foot traffic",Range(0,1))=0
        _Oil("Oil and heat, negative for one side of the bulkhead",Range(-1,1))=0
        _Shelter("Closed room, negative for loose cargo",Range(-1,1))=0
        [HideInInspector] _SkinSnow("Snow on moving parts",Integer)=0
        _Shift("Pattern offset",Vector)=(0,0,0,0)
        _Engines("Starboard engine pair",Vector)=(3.66,1.45,-13.47,0)
        _Handled("Wear map in the mesh",Range(0,1))=0
        _Eroded("Paint lost to acid and heat",Range(0,1))=0
        _Scour("Old surface of the ground, up and height",Vector)=(0,0,0,0)
        _ScourDust("Ground on the skin",Vector)=(0,0,0,0)
        [HideInInspector] _DisplayPair("Display centres",Vector)=(0,0,0,0)
        [HideInInspector] _DisplayGlass("Display up and half size",Vector)=(0,0,0,0)
        _Cull("Cull",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="ComplexLit" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // One layout for every pass keeps the SRP batcher and resident drawer.
        CBUFFER_START(UnityPerMaterial)
        float4 _DisplayPair, _DisplayGlass;
        float4 _BaseMap_ST, _DrawerLight;
        half4 _BaseColor, _Tint, _EmissionColor;
        float4 _Shift, _Engines, _Scour, _ScourDust;
        half _Metallic, _Smoothness, _ClearCoatMask, _ClearCoatSmoothness;
        half _Grain, _Pitch, _Relief, _Turn, _Veneer;
        half _Wear, _Soil, _Plating, _Field, _Deck, _Shelter, _Eroded, _Oil, _Handled;
        uint _SkinSnow;
        float _CarvingZ;
        CBUFFER_END

        // Floors split along Y below the origin. Walls and sliding leaves split along Z.
        float HomeSide(float3 local,float middle)
        {
            return (middle<0 ? local.y : local.z)-middle;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #pragma multi_compile_local _ _CRUMPLED
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            // The layers of a ship's part only choose the shadow maps it is drawn
            // in. Every light of the default layer shines on it.
            #if !defined(UNITY_INSTANCING_ENABLED)
            #define GetMeshRenderingLayer() 1u
            #endif
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #if defined(UNITY_INSTANCING_ENABLED)
            // Homes draw all copies of a part at once, in every finish it has.
            // The mesh numbers the finish and HomeParts writes the table.
            float4 _HomeFinish[80], _HomePaint[4];
            float _HomeEvening; // From 0 to 1, how much brighter low sun makes a lit room look from outside.
            static float4 homeColor, homeTint, homeGrain, homeDirt;
            static float3 homeGlow;
            #define _BaseColor homeColor
            #define _Metallic homeColor.a
            #define _Tint homeTint
            #define _Smoothness homeTint.a
            #define _Grain homeGrain.x
            #define _Pitch homeGrain.y
            #define _Relief homeGrain.z
            #define _Wear homeGrain.w
            #define _Soil homeDirt.x
            #define _Deck homeDirt.y
            #endif
            #include "../../Shaders/HullSurface.hlsl"
            #include "../../Shaders/Snow.hlsl"
            #include "../WetHull.hlsl"
            #include "../../Shaders/RainShelter.hlsl"

            float _RainAmount;

            // Round caps on Swift's enamel. Project in rest metres so a drop
            // stays on its plate as the ship moves or the door slides.
            void PaintDrops(float3 p,float3 n,float3 world,float pixel,inout SurfaceData s)
            {
                float3 up=TransformObjectToWorldNormal(n);
                float rain=smoothstep(0,.65,_RainAmount)*smoothstep(-.18,.24,up.y);
                // Sample just clear of the plate to avoid shadowing itself.
                if(rain<=0 || Sheltered(world+.03*up)) return;

                float3 axis=abs(n);
                float3 u=axis.z>max(axis.x,axis.y) ? float3(1,0,0) : float3(0,0,1);
                float3 v=axis.y>max(axis.x,axis.z) ? float3(1,0,0) : float3(0,1,0);
                float2 q=float2(dot(p,u),dot(p,v))*40;
                float2 cell=floor(q);
                float size=Scatter(cell+17);
                float radius=.085+.17*size*size;
                float2 jitter=float2(Scatter(cell),Scatter(cell+53))-.5;
                float2 offset=(frac(q)-.5-jitter*(.96-2*radius))/radius;
                float r=length(offset);
                float footprint=pixel*40/radius;
                float cover=rain*(1-smoothstep(.55,1.4,footprint))*
                    (1-smoothstep(1-.5*footprint,1+.5*footprint,r));
                if(cover<=0) return;

                float3 slope=u*offset.x+v*offset.y;
                slope-=n*dot(n,slope);
                float3 cap=normalize(n*sqrt(max(.08,1-dot(slope,slope)))+slope);
                s.normalTS=normalize(lerp(s.normalTS,cap,cover));
                s.smoothness=lerp(s.smoothness,.96,cover);
                s.albedo*=1-cover*(.12+.43*smoothstep(.52,1,r));
                // A small reflection of the bright sky even under cloud.
                float3 reflection=reflect(-GetWorldSpaceNormalizeViewDir(world),TransformObjectToWorldNormal(cap));
                float glint=smoothstep(.84,.995,reflection.y);
                s.emission+=cover*glint*max(0,EvaluateAmbientProbe(float3(0,1,0)));
            }

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                #ifdef _CRUMPLED
                half4 wear : TEXCOORD1;
                float3 rest : TEXCOORD2;
                half4 way : TEXCOORD3;
                half4 dust : TEXCOORD4;
                #endif
                half4 used : TEXCOORD5; // rubbed, heated, stained, sheltered. Only where _Handled says so.
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float2 uv : TEXCOORD3;
                #ifdef _CRUMPLED
                half4 wear : TEXCOORD4;
                half4 way : TEXCOORD5;
                half4 dust : TEXCOORD6;
                #endif
                half4 used : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            #if defined(UNITY_INSTANCING_ENABLED)
            // Shift gives each copy its own dirt in x and z, and in w and y the light that the lamps of the
            // room in front of and behind it leave on every wall. Room holds the shelter in front of and behind it, the
            // panel's middle, and which light a lamp gives plus ten for each colour of the cassettes.
            UNITY_INSTANCING_BUFFER_START(Home)
            UNITY_DEFINE_INSTANCED_PROP(float4,_HomeShift)
            UNITY_DEFINE_INSTANCED_PROP(float4,_HomeDaylight)
            UNITY_DEFINE_INSTANCED_PROP(float4,_HomeRoom)
            UNITY_INSTANCING_BUFFER_END(Home)
            #endif

            // Cases and the trike travel. Shade them only inside the hold,
            // which stays fixed because the world moves around the ship.
            half Room(float3 world,float3 local)
            {
                #if defined(UNITY_INSTANCING_ENABLED)
                float4 home=UNITY_ACCESS_INSTANCED_PROP(Home,_HomeRoom);
                if(home.w>0) return lerp(home.y,home.x,smoothstep(-.02,.02,HomeSide(local,home.z)));
                #endif
                if(_Shelter>=0) return _Shelter;
                float3 inside=saturate((float3(2.3,1.5,4.2)-abs(world-float3(0,1.33,-13.4)))*5);
                return -_Shelter*min(inside.x,min(inside.y,inside.z));
            }

            Varyings Vert(Attributes v)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.world=TransformObjectToWorld(v.position);
                o.clip=TransformWorldToHClip(o.world);
                o.local=v.position;
                o.normal=v.normal;
                o.uv=v.uv;
                o.used=_Handled>0 ? v.used : half4(0,0,0,0);
                #ifdef _CRUMPLED
                // Joints, scratches and grain stay on the metal as it folds.
                o.local=v.rest;
                o.wear=v.wear;
                o.way=half4(v.way.xyz*2-1,v.way.w);
                o.dust=v.dust;
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 screen=GetNormalizedScreenSpaceUV(i.clip);
                half open=1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                open=SampleAmbientOcclusion(screen);
                #endif
                float3 normal=normalize(i.normal);
                #if defined(UNITY_INSTANCING_ENABLED)
                int row=4*(int)(i.uv.y+.5);
                // The header is one solid laminate block. Give its inward
                // face the same lining as the adjacent upright fabric.
                if((row==8*4 || row==18*4) && i.uv.x>0 && i.local.z>0) row=9*4;
                homeColor=_HomeFinish[row];
                homeTint=_HomeFinish[row+1];
                homeGrain=_HomeFinish[row+2];
                homeDirt=_HomeFinish[row+3];
                // Socket hardware uses a private finish row and keeps the
                // casting number in UV.x. It has no shelter panel occlusion.
                bool hardware=homeDirt.w<0;
                // Negative UV.x marks the swept portion of the shelter floor.
                if(!hardware) homeDirt.x*=saturate(1+i.uv.x);
                homeDirt.w*=i.uv.x; // Exterior laminate on an upright shelter panel.
                // One is lamplight and two is off. The small lights of a battery are
                // teal, amber and red from three to five, six is a dark one and seven a red-hot rod.
                float coat=UNITY_ACCESS_INSTANCED_PROP(Home,_HomeRoom).w, lamp=fmod(coat,10);
                if(row==8 && coat>9.5) homeColor.rgb=homeTint.rgb=_HomePaint[(int)(coat*.1+.01)].rgb;
                homeGlow=homeDirt.z*(lamp<1.5?half3(1,.62,.30):lamp<2.5?0:lamp>6.5?half3(1.3,.36,.08):.34*(lamp<3.5?half3(.10,.85,.52):lamp<4.5?half3(1,.36,.05):lamp<5.5?half3(1,.08,.03):0));
                // Only the inward strip above the shelter door. The porch faces -Z.
                if(row==10*4 && i.uv.x>0 && i.local.z>0) homeGlow*=.2;
                if(lamp>2.5) homeColor.rgb*=.05;
                if(!hardware) i.uv=0;
                #endif
                float3 rest=i.local+_Shift.xyz;
                #if defined(UNITY_INSTANCING_ENABLED)
                float4 home=UNITY_ACCESS_INSTANCED_PROP(Home,_HomeShift);
                rest.xz+=home.xz;
                #endif
                float wetness=0;
                // Instanced home parts have no impact scours, plating or thruster deposits.
                // Isolate their room occlusion from the ship finish in Vulkan variants.
                #if defined(UNITY_INSTANCING_ENABLED)
                SurfaceData s=Finish(rest,normal,i.uv,open,(Wear)0,i.used,true);
                half room=Room(i.world,i.local);
                bool behind=dot(TransformObjectToWorldNormal(normal),GetWorldSpaceNormalizeViewDir(i.world))<-.12;
                // A closed room has no sky to mirror either.
                float4 opening=UNITY_ACCESS_INSTANCED_PROP(Home,_HomeDaylight);
                float3 gap=i.world-opening.xyz;
                float4 sides=UNITY_ACCESS_INSTANCED_PROP(Home,_HomeRoom);
                float ahead=HomeSide(i.local,sides.z);
                half aperture=ahead>0 ? opening.w : -opening.w;
                // The curtain is only 7 mm from the middle of the wall.
                // Use the receiving side for both sky and occlusion, fading
                // back to the normal seam blend as the panes go dark.
                half skyShare=saturate(aperture/.45);
                room=lerp(room,ahead>0 ? sides.x : sides.y,skyShare);
                half daylight=max(0,aperture)*saturate(room/.75)/(1+.18*dot(gap,gap));
                if(!hardware) s.occlusion*=1-.8*room*(1-daylight);
                s.emission=homeGlow;
                #else
                // The underside stays dry even when we flip its normal for lighting.
                half room=Room(i.world,i.local);
                bool behind=dot(TransformObjectToWorldNormal(normal),GetWorldSpaceNormalizeViewDir(i.world))<-.12;
                bool sheltered=behind || room>.05;
                #ifdef _CRUMPLED
                if(behind) normal=-normal;
                if(sheltered) { i.wear.yzw=0; i.way.w=0; }
                Wear wear;
                wear.crush=i.wear.x; wear.scrape=i.wear.y; wear.eaten=i.wear.z; wear.soil=i.wear.w;
                wear.way=i.way.xyz; wear.burnt=i.way.w;
                wear.dust=i.dust.rgb; wear.torn=sheltered ? 0 : i.dust.a;
                #else
                Wear wear=(Wear)0;
                #endif
                SurfaceData s=Finish(rest,normal,i.uv,open,wear,i.used,sheltered);
                if(_DisplayPair.x!=_DisplayPair.y)
                {
                    // Distance to the nearer pane in its own plane. The inner bevel faces
                    // the glass, the outer shoulder and the back of the casting stay dark.
                    float2 dx=abs(i.local.x-_DisplayPair.xy);
                    float2 yz=i.local.yz-_DisplayPair.zw;
                    float2 up=_DisplayGlass.xy;
                    float2 edge=float2(min(dx.x,dx.y),abs(dot(yz,up)))-_DisplayGlass.zw;
                    float depth=dot(yz,float2(up.y,-up.x));
                    half spill=(1-smoothstep(.007,.011,max(edge.x,edge.y)))*smoothstep(-.002,.001,depth)
                              *(1-smoothstep(.004,.008,depth));
                    s.emission+=spill*half3(.045,.135,.16)*(.14+s.albedo);
                }
                #ifdef _CRUMPLED
                if(behind)
                {
                    // Anticorrosive primer, as on the frames.
                    s.albedo=half3(.10,.118,.056)*(.75+.5*dot(s.albedo,.333));
                    s.metallic=s.clearCoatMask=0;
                    s.smoothness=.3;
                }
                #endif
                float pixel=max(.00001,max(length(ddx(rest)),length(ddy(rest))));
                [branch] if(_Veneer>1.5 && _RainAmount>0 && !sheltered && pixel<.009)
                    PaintDrops(rest,normal,i.world,pixel,s);
                // WetHull takes screen derivatives, before any per-pixel selection.
                [branch] if(_Field>0)
                {
                    SurfaceData wet=s;
                    wetness=WetHull(i.world,wet);
                    if(!sheltered) s=wet;
                }

                #endif
                InputData d=(InputData)0;
                d.positionWS=i.world;
                float3 sunSample=i.world;
                #if defined(UNITY_INSTANCING_ENABLED)
                // A panel is thinner than a soft shadow is wide. Light each skin
                // from a little in front of it, so no lamp shows on the far side.
                if(sides.x!=sides.y)
                {
                    float3 axis=TransformObjectToWorldDir(sides.z<0 ? float3(0,1,0) : float3(0,0,1));
                    d.positionWS+=axis*(ahead<0 ? -.10 : .03);
                    // The wall core at 32 mm clears the shadow box by only 6 mm.
                    // Sample past the soft shadow on the room side when the sun
                    // is behind the wall, or the rolled edges catch it through steel.
                    float3 inward=ahead<0 ? -axis : axis;
                    if(sides.z==0 && room>.2 && dot(inward,_MainLightPosition.xyz)<0)
                        sunSample+=inward*.10;
                }
                // The floor and ceiling run right into the wall shadow boxes.
                // Keep the sun lookup 14 cm inside the 3 m bay at those edges.
                // Do the same at the ends of walls where two panels meet.
                if(room>.2 && sides.z<0)
                {
                    float3 sampleLocal=i.local;
                    sampleLocal.xz=clamp(sampleLocal.xz,-1.36,1.36);
                    sunSample=TransformObjectToWorld(sampleLocal);
                }
                else if(room>.2 && sides.z==0 && sides.x!=sides.y)
                    sunSample+=TransformObjectToWorldDir(float3(1,0,0))*(clamp(i.local.x,-1.36,1.36)-i.local.x);
                else if(sides.z==1 && room>.2)
                {
                    // Corner posts straddle both walls. Pick the quadrant facing the room.
                    float2 quadrant=sign(TransformWorldToObject(GetCameraPositionWS()).xz);
                    sunSample=TransformObjectToWorld(float3(.14*quadrant.x,i.local.y,.14*quadrant.y));
                }
                // Too dull for the screen-space reflections, which the depth
                // pass below also keeps out of the rooms of a home.
                if(sides.w>0 && room>.2) s.smoothness=min(s.smoothness,.34);
                #endif
                d.positionCS=i.clip;
                d.normalWS=TransformObjectToWorldNormal(s.normalTS);
                SnowOnHull(_SkinSnow!=0 ? _SkinSnow : unity_RendererUserValue,i.world,i.local,TransformObjectToWorldNormal(normal),behind || room>.05,wetness,s,d.normalWS);
                d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world);
                d.shadowCoord=TransformWorldToShadowCoord(sunSample,false);
                d.normalizedScreenSpaceUV=screen;
                d.preExposureMultiplier=GetPreExposureMultiplier();
                d.shadowMask=1;
                #if defined(UNITY_INSTANCING_ENABLED)
                half3 skyLight=0;
                if(daylight>0) skyLight=max(0,EvaluateAmbientProbe(TransformObjectToWorldDir(float3(0,1,0))));
                #endif
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                d.bakedGI=SampleScreenSpaceGI(i.clip.xy,GetInvPreExposureMultiplier());
                #else
                // The probe volume in the scene was baked for another hull.
                // Rooms take a share of the open sky instead.
                d.bakedGI=max(0,EvaluateAmbientProbe(d.normalWS))*(1-room);
                #if defined(UNITY_INSTANCING_ENABLED)
                // The remaining ambient and the light through the panes
                // sample the same sky on the floor, walls and ceiling.
                if(daylight>0) d.bakedGI=lerp(d.bakedGI,skyLight*(1-room),skyShare);
                d.bakedGI+=lerp(half3(1.03,.70,.42),half3(1.15,.63,.29),_HomeEvening)*lerp(home.y,home.w,smoothstep(-.02,.02,ahead))*(1+.7*_HomeEvening);
                #endif
                #endif
                #if defined(UNITY_INSTANCING_ENABLED)
                // The sky above the opening lights even a wall facing the horizon.
                d.bakedGI+=daylight*skyLight;
                #endif
                half4 color=UniversalFragmentPBR(d,s,false,true,false,_ClearCoatMask>0,true,false,true);
                color.rgb=ClampExposed(d.preExposureMultiplier*BlendDistanceFog(color.rgb,i.clip));
                return half4(color.rgb,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world=TransformObjectToWorld(v.position);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight=normalize(_LightPosition-world);
                #else
                float3 toLight=_LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(
                    ApplyShadowBias(world,TransformObjectToWorldNormal(v.normal),toLight)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return TransformObjectToHClip(v.position);
            }

            half Frag(float4 clip : SV_POSITION) : SV_Target { return clip.z; }
            ENDHLSL
        }

        // The geometric normal keeps occlusion steady. Smoothness goes to
        // alpha for the screen-space reflections, as in URP Lit.
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_local _ _CRUMPLED
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #if defined(UNITY_INSTANCING_ENABLED)
            UNITY_INSTANCING_BUFFER_START(Home)
            UNITY_DEFINE_INSTANCED_PROP(float4,_HomeRoom)
            UNITY_INSTANCING_BUFFER_END(Home)
            #endif

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                #ifdef _CRUMPLED
                half4 wear : TEXCOORD1;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 clip : SV_POSITION;
                half3 normal : TEXCOORD0;
                #ifdef _CRUMPLED
                half dull : TEXCOORD1;
                float3 world : TEXCOORD2;
                #endif
                #if defined(UNITY_INSTANCING_ENABLED)
                float3 local : TEXCOORD3;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.clip=TransformObjectToHClip(v.position);
                o.normal=TransformObjectToWorldNormal(v.normal);
                #if defined(UNITY_INSTANCING_ENABLED)
                o.local=v.position;
                #endif
                #ifdef _CRUMPLED
                o.dull=max(max(v.wear.x,v.wear.y),max(v.wear.z,v.wear.w));
                o.world=TransformObjectToWorld(v.position);
                #endif
                return o;
            }

            void Frag(Varyings i,out half4 normal : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                ,out uint layers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #ifdef _CRUMPLED
                if(dot(normalize(i.normal),GetWorldSpaceNormalizeViewDir(i.world))<-.15) i.normal=-i.normal;
                #endif
                normal=half4(PackNormalWSToTexture(normalize(i.normal)),0);
                #if defined(_WRITE_SMOOTHNESS)
                normal.a=lerp(_Smoothness,_ClearCoatSmoothness,_ClearCoatMask);
                #ifdef _CRUMPLED
                normal.a*=1-saturate(1.6*i.dull); // creased metal mirrors nothing
                #endif
                // One mesh of a home holds rubber, paint and brushed metal, and
                // this one number stands for all of them. Without it no wall or
                // lid in a room shows smears that slide along with the head.
                #if defined(UNITY_INSTANCING_ENABLED)
                float4 home=UNITY_ACCESS_INSTANCED_PROP(Home,_HomeRoom);
                if(home.w>0 && (HomeSide(i.local,home.z)>0 ? home.x : home.y)>.2) normal.a=0;
                #endif
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                layers=EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
