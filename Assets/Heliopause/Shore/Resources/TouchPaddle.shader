// A ridged metal paddle in a shallow recess, see TouchPaddle.cs. The hull behind it has
// no hole. What lies in the wall is drawn where the eye would see it, with its depth drawn
// together to a hair before the wall, and cut off where the eye looks past the opening.
Shader "Heliopause/Touch paddle"
{
    Properties
    {
        [NoScaleOffset] _Signs("Symbols",2DArray)="" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Signs_TexelSize;
        CBUFFER_END
        // Where the last finger landed, in the world, and for how long ago.
        float4 _TouchPress;
        float _TouchLight;

        // Millimetres in the frame of the paddle, the wall at 0 and the eye at -z. As in CastPaddle.
        static const float Lip=-2.2, Floor=10.5, Travel=24, Squeeze=.08;
        static const float2 Opening=float2(26.5,42), Body=float2(22.5,28);

        struct Cut { float3 p:POSITION; float3 n:NORMAL; float2 kind:TEXCOORD0; };
        struct Part
        {
            float4 positionCS:SV_POSITION;
            float3 p:TEXCOORD0;
            float3 n:TEXCOORD1;
            // Where it stands, and where it was cast: the sign moves with the paddle.
            float3 at:TEXCOORD2;
            float3 cast:TEXCOORD3;
            nointerpolation float3 eye:TEXCOORD4;
            // 0 rim, 1 recess, 2 paddle.
            nointerpolation float kind:TEXCOORD5;
        };

        float Shift() { return (((unity_RendererUserValue>>9)&255)/255.0-.5)*Travel; }

        float Rounded(float2 p,float2 half_,float r)
        {
            float2 q=abs(p)-half_+r;
            return length(max(q,0))+min(max(q.x,q.y),0)-r;
        }

        Part Mount(Cut v)
        {
            Part o;
            o.cast=v.p*1000;
            o.at=o.cast;
            if(v.kind.x>1.5) o.at.y+=Shift();
            o.kind=v.kind.x;
            o.eye=TransformWorldToObject(GetCameraPositionWS())*1000;
            o.n=TransformObjectToWorldNormal(v.n);
            o.positionCS=TransformObjectToHClip(o.at*.001);
            if(o.at.z>Lip && o.eye.z<Lip-1)
            {
                // The same pixel further along the ray, so that only the depth changes.
                float along=(Lip+Squeeze*(o.at.z-Lip)-o.eye.z)/(o.at.z-o.eye.z);
                float4 front=TransformObjectToHClip(lerp(o.eye,o.at,along)*.001);
                o.positionCS.z=front.z/along;
            }
            // Light and shadow are those of the opening. Inside the wall there is none.
            o.p=TransformObjectToWorld(float3(o.at.xy,min(o.at.z,Lip))*.001);
            return o;
        }

        void Inside(Part i)
        {
            if(i.at.z<=Lip+.01) return;
            float2 through=lerp(i.eye.xy,i.at.xy,(Lip-i.eye.z)/(i.at.z-i.eye.z));
            clip(.8-Rounded(through,Opening,11));
        }
        ENDHLSL

        Pass
        {
            Name "Paddle"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Mount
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

            TEXTURE2D_ARRAY(_Signs);
            SAMPLER(sampler_Signs);

            // Porcelain, Sounding and Cabin of CabinLight, linear.
            static const half3 Porcelain=half3(.913,.896,.831), Sounding=half3(.246,.708,.716), Amber=half3(1,.552,.205);

            half4 Shade(Part i):SV_Target
            {
                Inside(i);
                uint bits=unity_RendererUserValue;
                uint icon=bits&31, state=(bits>>5)&7;
                float3 n=normalize(i.n), v=GetWorldSpaceNormalizeViewDir(i.p);
                float px=max(1.e-4,max(length(ddx(i.cast.xy)),length(ddy(i.cast.xy))));
                float deep=saturate((i.at.z-Lip)/(Floor-Lip));
                float lit=0, strip=0;
                half3 tone=Sounding;
                if(state==1) { lit=.20; tone=Porcelain; }
                else if(state==2) { lit=.55; strip=.6; }
                else if(state==3) { lit=1; strip=1; }
                else if(state==4) { lit=.7; strip=.15+.85*smoothstep(9,2,abs(i.at.x-11*sin(_Time.y*2.6))); }
                else if(state==5) { lit=1.1; strip=1; tone=Amber; }

                half3 albedo, glow=0;
                half metallic, smoothness, open=1;
                if(i.kind<.5)
                {
                    // Dark anodised rim.
                    albedo=half3(.060,.061,.062); metallic=.7; smoothness=.50;
                }
                else if(i.kind<1.5)
                {
                    albedo=half3(.030,.029,.027); metallic=0; smoothness=.32;
                    open=lerp(1,.30,deep);
                    // The paddle stands close over the floor.
                    float beside=Rounded(i.at.xy-float2(0,Shift()),Body,7);
                    open*=lerp(1,1-.65*exp(-max(0,beside)*.28),deep);
                    // The edge it bares when it is up.
                    float edge=Rounded(i.at.xy-float2(0,-33),float2(14,1.9),1.9);
                    float ink=smoothstep(.35+px,-.35,edge)*step(Floor-.5,i.at.z);
                    albedo=lerp(albedo,half3(.20,.22,.22),ink);
                    glow=tone*strip*(1.5*ink+.12*(1-ink)*exp(-length(float2(max(0,edge),i.at.z-Floor))*.20));
                }
                else
                {
                    // Brushed across, with a softer light where the cap curves away.
                    float grain=frac(sin(floor(i.cast.y*5)*12.9898)*43758.5453)-.5;
                    albedo=half3(.40,.375,.335)*(1+.10*grain*saturate(.4/px));
                    metallic=.72; smoothness=.56+.07*grain*saturate(.4/px);
                    open=lerp(1,.35,deep);
                    // Between the ridges it is darker.
                    if(i.cast.z>-4.6 && abs(i.cast.x)<15.5)
                    {
                        float to=min(abs(i.cast.y+11.5),min(abs(i.cast.y+16.1),abs(i.cast.y+20.7)));
                        open*=1-.45*smoothstep(2.6,1.3,to);
                    }
                    float ink=0, halo=0;
                    float2 at=i.cast.xy-float2(0,8);
                    float2 uv=at/38.4+.5;
                    if(icon>0 && i.cast.z<-4.3 && all(abs(uv-.5)<.5) && i.cast.y>-9)
                    {
                        // Distance to the edge of the line in millimetres.
                        float d=(.5-SAMPLE_TEXTURE2D_ARRAY(_Signs,sampler_Signs,uv,icon).r)*6.4;
                        float soft=max(.14,px*.75);
                        ink=smoothstep(soft,-soft,d);
                        halo=exp(-max(0,d)*1.1)*smoothstep(.5,.40,max(abs(uv.x-.5),abs(uv.y-.5)));
                    }
                    // Inlaid and pale, so that a lamp finds it without power.
                    albedo=lerp(albedo,half3(.62,.60,.55),ink);
                    metallic=lerp(metallic,0,ink);
                    glow=tone*lit*(ink+.05*halo*(1-ink));
                    // The lower end catches the light it bares.
                    if(i.cast.z>-4.3 && i.cast.y<-20) glow+=tone*strip*.22*smoothstep(-20,-28,i.cast.y)*saturate(Shift()/8);

                    // On a door, a red lamp says that the far room needs a suit.
                    if(((bits>>8)&1)!=0 && i.cast.z<-4)
                    {
                        float r=length(i.cast.xy-float2(15.5,21.5));
                        float lens=1-smoothstep(3-px*.5,3+px*.5,r);
                        albedo=lerp(albedo,half3(.10,.004,.002),lens);
                        metallic*=1-lens;
                        glow+=half3(1,.022,.008)*(1.9*lens+.14*exp(-max(0,r-3)*.6));
                    }

                    // The light answers under the finger and runs out in a third of a second.
                    float age=_TouchPress.w;
                    if(state!=0 && age>=0)
                    {
                        float r=length(i.p-_TouchPress.xyz)*1000;
                        glow+=Sounding*(1-smoothstep(.04,.36,age))*.5*ink*step(r,34);
                    }
                }
                glow*=_TouchLight;

                InputData light=(InputData)0;
                light.positionWS=i.p;
                light.positionCS=i.positionCS;
                light.normalWS=n;
                light.viewDirectionWS=v;
                light.shadowCoord=TransformWorldToShadowCoord(i.p,false);
                light.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                light.preExposureMultiplier=GetPreExposureMultiplier();
                GIParams gi=(GIParams)0;
                gi.positionWS=i.p;
                gi.normalWS=n;
                gi.viewDirWS=v;
                gi.positionSS=i.positionCS.xy;
                InitializeBakedGI(gi,light.bakedGI,light.shadowMask);
                SurfaceData s=(SurfaceData)0;
                s.albedo=albedo*lerp(.45,1,open);
                s.metallic=metallic;
                s.smoothness=saturate(smoothness);
                s.occlusion=open;
                s.emission=glow;
                s.alpha=1;
                half4 c=UniversalFragmentPBR(light,s);
                return half4(BlendDistanceFog(c.rgb,i.positionCS),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Depth"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex Mount
            #pragma fragment Depth
            half4 Depth(Part i):SV_Target { Inside(i); return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "Normals"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Mount
            #pragma fragment Normals
            half4 Normals(Part i):SV_Target { Inside(i); return half4(NormalizeNormalPerPixel(i.n),0); }
            ENDHLSL
        }
    }
}
