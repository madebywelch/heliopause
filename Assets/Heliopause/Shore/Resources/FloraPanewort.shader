Shader "Heliopause/FloraPanewort"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/SurfaceBRDF.hlsl"

            TEXTURE2D(_Quartz); SAMPLER(sampler_Quartz);
            float2 _PupilFrost;
            float _Opening;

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
                float height:TEXCOORD5;
                half4 tint:COLOR;
            };
            Output Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                if(v.data.w>1.5 && v.data.w<2.5) v.p.y=lerp(-.004,v.p.y,_Opening);
                o.p=TransformObjectToWorld(v.p);
                o.clipPos=TransformWorldToHClip(o.p);
                o.n=TransformObjectToWorldNormal(v.n);
                o.east=TransformObjectToWorldDir(float3(1,0,0));
                o.north=TransformObjectToWorldDir(float3(0,0,1));
                o.height=v.p.y;
                o.data=v.data;
                o.tint=v.tint;
                return o;
            }

            float Sand(Output i)
            {
                // The camera primes depth. Cut identical gaps in both passes.
                float dust=InterleavedGradientNoise(floor(i.data.xy*1500),0);
                clip(smoothstep(0,.003,i.height)-dust);
                return dust;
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
                if(i.data.w<.5) Sand(i);
                return half4(PackNormalWSToTexture(normalize(i.n)),0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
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
                float gloss=.38;
                if(i.data.w<.5)
                {
                    float dust=Sand(i);
                    float wax=smoothstep(radius+.006,radius+.008,length(p));
                    gloss=lerp(.73,.38,wax);
                    dye=lerp(dye,float3(.51,.31,.15),.65*smoothstep(1.6,2.6,length(p)/radius));
                    dye=lerp(dye,float3(.83,.87,.88),frost*.9)*(.78+.32*dust);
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
                    dye=lerp(core,iris,smoothstep(1-edge,1+edge,size));
                    dye*=1-.84*smoothstep(.79,1.02,length(q));
                    dye=lerp(dye,float3(.33,.39,.12),.17*grain.a)*(.64+.36*grain.b);
                    dye+=float3(.19,.31,.33)*(.09+Pow4(1-saturate(dot(n,view))));
                    float2 uv=p/radius;
                    float angle=atan2(uv.y,uv.x);
                    float spokes=pow(saturate(.5+.5*cos(6*angle)),12);
                    float crystal=saturate(spokes+pow(saturate(cos(12*angle+27*length(uv))),6)*.6);
                    dye=lerp(dye,float3(.71,.86,.94)*(.43+.65*crystal),frost);
                    gloss=lerp(.9,.23,frost);
                }
                else if(i.data.w>3.5)
                {
                    float split=abs(sin(3*atan2(p.y,p.x)+.35*sin(14*length(p))))*length(p);
                    dye=lerp(float3(.62,.62,.48),float3(.042,.027,.014),smoothstep(.02,.07,split));
                }
                else if(i.data.w>2.5)
                {
                    dye=lerp(float3(.065,.094,.04),float3(.37,.24,.12),smoothstep(.31,.47,length(p)));
                    dye=lerp(dye,float3(.76,.82,.84),frost);
                }
                DielectricSurface surface=Dielectric(n,view,gloss,.035);
                float3 color=dye*GroundLight()*.55+SurfaceLight(sun,surface,n,view,dye,0);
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
                    LIGHT_LOOP_END
                #endif
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
