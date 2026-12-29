Shader "Heliopause/FloraPanewort"
{
    Properties
    {
        // Set by PanewortPlant.Edge for the part that is blended over the ground.
        [HideInInspector] _Edge ("Edge",Float)=0
        [HideInInspector] _Behind ("Behind",Float)=0
        [HideInInspector] _Solid ("Solid",Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            // Metal knows a sampler only beside its own texture, which nothing reads here.
            #define sampler_WeatherVolume sampler_LinearRepeat
            #include "../../Shaders/Snow.hlsl"
            #include "../../Shaders/Geology.hlsl"
            #include "../../Shaders/SurfaceBRDF.hlsl"

            TEXTURE2D(_Quartz); SAMPLER(sampler_Quartz);
            TEXTURE2D(_Ice); SAMPLER(sampler_Ice);
            float2 _PupilFrost;
            float _Opening, _Edge;

            struct Input
            {
                float3 p:POSITION;
                float3 n:NORMAL;
                float4 data:TEXCOORD0;
                half4 tint:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 clipPos:SV_POSITION;
                float3 p:TEXCOORD0;
                float3 n:TEXCOORD1;
                float4 data:TEXCOORD2;
                float3 east:TEXCOORD3;
                float3 north:TEXCOORD4;
                half4 tint:COLOR;
                float2 snow:TEXCOORD5;
            };

            // The share of the ground here that snow hides, and its brightness. Beds
            // stand in the sand sea only, so match SnowOnDune. Snow outlasts the frost.
            float3 SnowHere(float3 p)
            {
                float2 xz=AirTangent(p).xz;
                [branch] if(!SnowAbout(xz)) return 0;
                float3 at=ArcPoint(xz),q=Domain(at,_WorldVariant);
                float warm=SnowWarmer(q,dot(_SnowPlane,float4(p,1)),float3(0,1,0),0,0,0,SnowSun(_WorldVariant));
                float depth=SnowDepth(ReadSnow(at/_SphereOrigin.w+float3(0,1,0),_WorldVariant),warm);
                float tone=Field(RotateBand(q)*.00027);
                // Metres of loose snow, as in SnowField.Powder.
                return float3(.93*SnowHeld(depth,1,lerp(tone,Field(q*.13),.4)),.80+.34*tone,.2*depth);
            }

            Output Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                if(v.data.w>1.5 && v.data.w<2.5) v.p.y=lerp(-.004,v.p.y,_Opening);
                // Snow is painted on the dunes. Lower the plant by its depth at
                // the root, shared by the skirt, glass, shards and shadow.
                float3 snow=SnowHere(TransformObjectToWorld(float3(0,0,0)));
                o.snow=snow.xy;
                float3 up=TransformObjectToWorldDir(float3(0,1,0));
                // The blended hem has a depth bias, so close it with the dome.
                // Only the taller flower stands above it.
                float top=v.data.w>1.5 && v.data.w<2.5 ? .073 : .015;
                v.p*=1-smoothstep(top-.009,top,snow.z);
                o.p=TransformObjectToWorld(v.p)-up*snow.z;
                o.clipPos=TransformWorldToHClip(o.p);
                if(_Edge>0)
                {
                    // Win over the last millimetres of uneven ground.
                    float3 eye=GetCameraPositionWS()-o.p;
                    float range=length(eye);
                    float4 closer=TransformWorldToHClip(o.p+eye*min(.5,(.006+.002*range)/range));
                    o.clipPos.z=closer.z/closer.w*o.clipPos.w;
                }
                o.n=TransformObjectToWorldNormal(v.n);
                o.east=TransformObjectToWorldDir(float3(1,0,0));
                o.north=TransformObjectToWorldDir(float3(0,0,1));
                o.data=v.data;
                o.tint=v.tint;
                return o;
            }

            float Speck(float2 p)
            {
                float3 v=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
                v+=dot(v,v.yzx+33.33);
                return frac((v.x+v.y)*v.z);
            }
            float Lumps(float2 p)
            {
                float2 a=floor(p),t=p-a;
                t=t*t*(3-2*t);
                return lerp(lerp(Speck(a),Speck(a+float2(1,0)),t.x),
                            lerp(Speck(a+float2(0,1)),Speck(a+1),t.x),t.y);
            }

            // The ice that Tools/Frost grew for the visor, wound once around the
            // pane. It sets out from the resin and thins toward the middle. The
            // logarithm keeps its feathers in shape. Every size of plant cuts
            // its own piece from the strip.
            float4 Feathers(float2 p,float radius)
            {
                const float turn=200; // texels in one radian
                float rho=max(.02,length(p)/radius);
                float2 at=float2(atan2(p.y,p.x)*turn,-log(rho)*turn);
                at.x+=4096*frac(.618*round((radius-.02)/.0025));
                float texels=max(length(ddx(p)),length(ddy(p)))*turn/(rho*radius);
                float lod=log2(max(1,texels));
                float2 size=float2(4096,512);
                float4 ice=SAMPLE_TEXTURE2D_LOD(_Ice,sampler_Ice,at/size,lod);
                // Older ice lies across the line where the strip ends.
                float4 next=SAMPLE_TEXTURE2D_LOD(_Ice,sampler_Ice,(at+float2(TWO_PI*turn,0))/size,lod);
                return lerp(next,ice,smoothstep(-PI,-PI+.45,atan2(p.y,p.x)));
            }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment DepthNormal
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 DepthNormal(Output i):SV_Target
            {
                return half4(PackNormalWSToTexture(normalize(i.n)),0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One [_Behind]
            ZWrite [_Solid]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            half4 Frag(Output i):SV_Target
            {
                float3 view=GetWorldSpaceNormalizeViewDir(i.p);
                float3 n=normalize(i.n);
                float2 p=i.data.xy;
                float radius=i.data.z;
                float4 grain=SAMPLE_TEXTURE2D(_Quartz,sampler_Quartz,p/.064);
                float frost=_PupilFrost.y;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1),true,false);
                float3 dye=i.tint.rgb;
                float gloss=.38, cover=1, shade=0;
                float buried=0, retro=0;
                if(i.data.w<.5)
                {
                    // From the rim 0, at the end of the skirt 1. The shade goes on to 1.4.
                    float out01=1.4*i.tint.a;
                    float wax=smoothstep(radius+.006,radius+.008,length(p));
                    gloss=lerp(.73,.38,wax);
                    float2 at=p+radius*900+7;
                    float mottle=.6*Lumps(at*170)+.4*Lumps(at*430);
                    dye*=lerp(1,.78+.44*mottle,wax);
                    // Sand, or the snow that lies on it, gathers in the channels
                    // first and covers the whole edge.
                    float bed=out01+.22*saturate(4.7*(.37-i.tint.g))*wax+.34*(mottle-.5)*saturate(6*(out01-.08));
                    float drift=smoothstep(.22,.72,bed)*wax;
                    dye=lerp(dye,lerp(float3(.35,.21,.11),SnowTint*i.snow.y,i.snow.x),lerp(.85,1,i.snow.x)*drift);
                    buried=i.snow.x*drift*(1-frost);
                    if(_Edge>0)
                    {
                        // At .5 the solid part begins, so there it covers fully.
                        float hold=saturate(5*(out01-.5));
                        cover=(1-smoothstep(.5,.95,lerp(out01,bed,hold)))*(1-smoothstep(.8,1,out01));
                        cover=lerp(1,cover,saturate(12*(out01-.5)));
                        shade=.30*(1-smoothstep(.72,1.4,out01))*(1-.6*max(frost,i.snow.x));
                    }
                    // The same crust as on the ground, whiter on the keels.
                    float crust=saturate(2.6*i.tint.g);
                    dye=lerp(dye,SnowTint*lerp(float3(.80,.85,.91),1.06,crust),frost*lerp(.8,1,wax));
                    gloss=lerp(gloss,.18,frost);
                }
                else if(i.data.w<1.5)
                {
                    float2 tilt=(grain.rg-.5)*.43;
                    n=normalize(n+i.east*tilt.x+i.north*tilt.y);
                    float2 eye=float2(dot(view,i.east),dot(view,i.north));
                    // Intersect the refracted ray with the iris 8 mm below.
                    float2 q=(p-.008*eye*rsqrt(1.46*1.46-dot(eye,eye)))/radius;
                    float2 axis=SafeNormalize(float3(dot(sun.direction,i.east),dot(sun.direction,i.north),0)).xy;
                    float2 pupil=float2(dot(q,axis),dot(q,float2(-axis.y,axis.x)));
                    float size=length(pupil/lerp(float2(.11,.8),float2(.60,.60),_PupilFrost.x));
                    float edge=max(.025,fwidth(size));
                    float a=atan2(q.y,q.x);
                    float rays=.72+.18*sin(79*a+3*sin(17*a))+.1*sin(131*a);
                    float3 iris=lerp(float3(.62,.29,.041),float3(.13,.34,.09),_PupilFrost.x)*rays;
                    float3 core=lerp(float3(.004,.003,.001),float3(.006,.088,.033),_PupilFrost.x);
                    float ring=smoothstep(1-edge,1+edge,size);
                    dye=lerp(core,iris,ring);
                    retro=(1-ring)*(.64+.36*grain.b)*(1-.92*frost);
                    dye*=1-.84*smoothstep(.79,1.02,length(q));
                    dye=lerp(dye,float3(.33,.39,.12),.17*grain.a*lerp(.4,1,smoothstep(.9,1.1,size)))*(.70+.30*grain.b);
                    dye+=float3(.19,.31,.33)*(.09+Pow4(1-saturate(dot(n,view))));
                    gloss=.9;
                    [branch] if(frost>0)
                    {
                        float4 ice=Feathers(p,radius);
                        float ridge=saturate(ice.g*2.1);
                        // Fine rime lies between the feathers and leaves the eye dim.
                        float film=lerp(.38,.72,saturate(1.6*(1-ice.r)));
                        dye=lerp(dye,SnowTint*lerp(.72,1.25,ridge),frost*lerp(film,1,ridge));
                        float2 lean=2*ice.ba-1, inward=-SafeNormalize(float3(p,0)).xy;
                        lean=lean.x*float2(inward.y,-inward.x)+lean.y*inward;
                        n=normalize(lerp(n,normalize(i.n),.8*frost)+frost*.7*(i.east*lean.x+i.north*lean.y));
                        gloss=lerp(.9,.30,frost);
                    }
                }
                else if(i.data.w>3.5)
                {
                    float split=abs(sin(3*atan2(p.y,p.x)+.35*sin(14*length(p))))*length(p);
                    dye=lerp(float3(.62,.62,.48),float3(.042,.027,.014),smoothstep(.02,.07,split));
                }
                DielectricSurface surface=Dielectric(n,view,gloss,.035);
                // Snow around the plant takes the blue of the sky, so its frost does too.
                float3 sky=GroundLight()*lerp(.55,float3(.36,.46,.62),frost);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clipPos),false);
                float3 color=dye*sky*ao.indirectAmbientOcclusion+SurfaceLight(sun,surface,n,view,dye,0);
                color=lerp(color,SnowTint*i.snow.y*TerrainLight(dot(n,sun.direction),sun.shadowAttenuation),buried);
                if(i.data.w>.5 && i.data.w<1.5)
                {
                    // Broaden the reflected sun as individual quartz grains become subpixel.
                    float3 h=SafeNormalize(view+sun.direction);
                    float alignment=saturate(dot(n,h));
                    float flash=pow(alignment,180)*(1-frost)*sun.shadowAttenuation;
                    color+=sun.color*flash*.85;
                }
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clipPos);
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color+=SurfaceLight(lamp,surface,n,view,dye,0);
                        // URP stores inverse cone width in z only for spotlights.
                        #if USE_CLUSTER_LIGHT_LOOP
                            uint index=lightIndex;
                        #else
                            uint index=GetPerObjectLightIndex(lightIndex);
                        #endif
                        if(retro>0 && _AdditionalLightsAttenuation[index].z>0)
                        {
                            float back=pow(saturate(dot(view,lamp.direction)),40);
                            float beam=lamp.color.g*lamp.distanceAttenuation*lamp.shadowAttenuation;
                            color+=float3(.21,3.6,.48)*retro*beam*back;
                        }
                    LIGHT_LOOP_END
                #endif
                // Where the skirt ends only its shade is left on the ground.
                return half4(color*cover,1-(1-cover)*(1-shade));
            }
            ENDHLSL
        }

        Pass
        {
            // Drawn with FloraGeometry.PanewortShade only.
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Cast
            #pragma fragment Nothing
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            float4 Cast(Input v):SV_POSITION
            {
                float3 p=Vert(v).p;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 way=normalize(_LightPosition-p);
                #else
                    float3 way=_LightDirection;
                #endif
                // Toward the light only. A push along the normal would eat the stalk.
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,way,way)));
            }
            half4 Nothing():SV_Target { return 0; }
            ENDHLSL
        }
    }
}
