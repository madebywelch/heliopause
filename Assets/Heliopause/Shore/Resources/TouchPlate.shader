// One plate of dark glass in a thin metal frame, with up to four lit fields.
// The mesh is laid out in millimetres and every plate of every ship shares one
// material: what a field shows travels in the 32 bits of its renderer.
Shader "Heliopause/Touch plate"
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

        struct Cut { float3 p:POSITION; float3 n:NORMAL; float4 face:TEXCOORD0; };
        struct Pane
        {
            float4 positionCS:SV_POSITION;
            float3 p:TEXCOORD0;
            float3 n:TEXCOORD1;
            float3 along:TEXCOORD2;
            float3 up:TEXCOORD3;
            // Millimetres from the middle, 1 on glass, fields on this plate.
            float4 face:TEXCOORD4;
        };
        Pane Mount(Cut v)
        {
            Pane o;
            o.p=TransformObjectToWorld(v.p);
            o.n=TransformObjectToWorldNormal(v.n);
            o.along=TransformObjectToWorldDir(float3(1,0,0));
            o.up=TransformObjectToWorldDir(float3(0,1,0));
            o.positionCS=TransformWorldToHClip(o.p);
            o.face=v.face;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Plate"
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

            // The colours of the screens at the helm, see Avionics and ReactorPanel.
            static const half3 Ink=half3(.91,.95,.95), Quiet=half3(.48,.65,.69), Cyan=half3(.22,.90,.94), Amber=half3(1,.59,.19);

            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }

            // Prints of a glove's rubber tips and hairlines from years of wiping.
            // Neither has a colour, both only break the reflection.
            float Handled(float2 mm,float field,float seed,float px)
            {
                float worn=0;
                [unroll] for(int k=0;k<3;k++)
                {
                    float a=Hash(float2(seed+k*7.1,field+3)), b=Hash(float2(field+k*3.7,seed)), c=Hash(float2(seed*1.7+k,field*2.3));
                    float2 d=mm-float2((a-.5)*26,(b-.4)*22);
                    float turn=(c-.5)*1.7, s=sin(turn), t=cos(turn);
                    d=float2(d.x*t+d.y*s,d.y*t-d.x*s)/float2(1,1.35);
                    float r=length(d);
                    float body=smoothstep(8.5+2*a,3.5,r);
                    float ridges=.5+.5*sin(6.3*(r+.9*sin(d.x*.5+a*6)+.35*d.y)/1.15);
                    worn+=body*(.35+.4*b)*lerp(.55,ridges,saturate(1.4-px*2.2));
                }
                float wipe=0;
                [unroll] for(int j=0;j<6;j++)
                {
                    float a=Hash(float2(seed+j*13.7,1)), b=Hash(float2(seed,j*5.3)), c=Hash(float2(j*2.9,seed*.37));
                    float angle=(a-.5)*1.3+(j&1)*.35;
                    float2 way=float2(cos(angle),sin(angle)), at=float2((b-.5)*70,(c-.5)*70);
                    float across=dot(mm-at,float2(-way.y,way.x))+.0045*pow(dot(mm-at,way),2)*(a-.5);
                    float along=abs(dot(mm-at,way))-10-26*b;
                    wipe=max(wipe,saturate(1-abs(across)/max(.09,px*.7))*saturate(-along*.2)*saturate(.12/max(px,.05)));
                }
                return saturate(worn*.75+wipe);
            }

            half4 Shade(Pane i):SV_Target
            {
                float2 mm=i.face.xy;
                float px=max(1.e-4,max(length(ddx(mm)),length(ddy(mm))));
                float3 n=normalize(i.n), v=GetWorldSpaceNormalizeViewDir(i.p);
                float glass=step(.5,i.face.z);
                float seed=frac(dot(GetObjectToWorldMatrix()._m03_m13_m23,float3(.371,.733,.517))*7.3)*91+3;

                uint bits=unity_RendererUserValue;
                float age=_TouchPress.w;
                float fade=1-smoothstep(.04,.36,age);
                half3 answer=lerp(Cyan,Ink,.5)*fade;
                half3 albedo=half3(.052,.056,.060), glow=0;
                half smoothness=.46, metallic=.85;
                [branch] if(glass<.5)
                {
                    // Satin anodised, bright where sleeves pass over its edge.
                    float edge=saturate(1-dot(n,normalize(cross(i.up,i.along)))*sign(dot(cross(i.up,i.along),n)));
                    albedo+=.10*smoothstep(.02,.35,edge);
                    smoothness+=.10*(Hash(floor(mm*3)+seed)-.5);

                    // Only the inward chamfer sees the pressed door glass (Sign.Door = 1).
                    if(age>=0 && age<.36 && i.face.w==1 && (bits&31u)==1u && ((bits>>20)&7u)!=0u)
                    {
                        // A neighbouring field can be close to the rim. The press
                        // belongs here only when centred on this plate.
                        float3 offset=_TouchPress.xyz-GetObjectToWorldMatrix()._m03_m13_m23;
                        float here=step(dot(offset,offset),.015*.015);
                        float r=length(_TouchPress.xyz-i.p)*1000;
                        float2 across=float2(dot(n,i.along),dot(n,i.up));
                        float inward=saturate(dot(across,-mm)/30);
                        glow+=answer*here*inward*.16*(1-smoothstep(36,65,r));
                    }
                }
                else
                {
                    float count=i.face.w;
                    float x=mm.x+36*count;
                    float field=clamp(floor(x/72),0,count-1);
                    float2 at=float2(x-72*field-36,mm.y);
                    uint k=(uint)field;
                    uint icon=(bits>>(5*k))&31, state=(bits>>(20+3*k))&7;

                    albedo=half3(.0045,.0055,.0065);
                    metallic=0;
                    float worn=Handled(at,field,seed,px);
                    smoothness=lerp(.955,.52,worn);
                    // From the side the grease scatters the light of the room.
                    albedo+=worn*(.012+.22*pow(1-saturate(dot(n,v)),2.2));
                    // A hairline in the glass tells the fields apart in the dark hand.
                    if(count>1.5)
                    {
                        float gap=abs(frac(x/72+.5)-.5)*72;
                        float seam=saturate(1.2-gap/max(.45,px*.7))*saturate(.5/px)*step(10,x)*step(x,72*count-10)*smoothstep(33,29,abs(mm.y));
                        albedo+=.045*seam;
                    }

                    float2 uv=(at-float2(0,4))/48+.5;
                    float ink=0, halo=0;
                    if(icon>0 && all(abs(uv-.5)<.5))
                    {
                        // Distance to the middle of the line, four millimetres either way.
                        float d=(.5-SAMPLE_TEXTURE2D_ARRAY(_Signs,sampler_Signs,uv,icon).r)*8;
                        float soft=max(.16,px*.75);
                        ink=smoothstep(soft,-soft,d);
                        halo=exp(-max(0,d)*.85);
                        halo*=smoothstep(.5,.40,max(abs(uv.x-.5),abs(uv.y-.5)));
                    }
                    // The bar under the symbol: whole, half, or a runner.
                    float2 q=abs(at-float2(0,-25))-float2(13,.8);
                    float bar=smoothstep(max(.2,px*.75),0,max(q.x,q.y));
                    float run=at.x-13*sin(_Time.y*2.6)*.72;
                    half3 shade=0, under=0;
                    float lit=0;
                    if(state==0) albedo+=.11*ink;
                    else if(state==1) { shade=Quiet; lit=.25; }
                    else if(state==2) { shade=Ink; lit=.42; under=Cyan*.55*step(at.x,0); }
                    else if(state==3) { shade=Ink; lit=.92; under=Cyan*.85; }
                    else if(state==4) { shade=Ink; lit=.62; under=Cyan*(.10+.85*smoothstep(4.6,3.2,abs(run))); }
                    else { shade=Amber; lit=.95; under=Amber*.8; }
                    glow=shade*lit*(ink+.055*halo*(1-ink))+under*bar;

                    // On a door the unused second symbol says that the far room needs a suit.
                    if(count==1 && ((bits>>5)&1)!=0)
                    {
                        float radius=length(at-float2(27,27));
                        float lens=1-smoothstep(6-px*.5,6+px*.5,radius);
                        glow+=half3(1,.022,.008)*(1.8*lens+.14*exp(-max(0,radius-6)*.42));
                    }

                    // The light answers under the finger and runs out in a third of a second.
                    if(state!=0 && age>=0)
                    {
                        float r=length(i.p-_TouchPress.xyz)*1000;
                        glow+=answer*(.19*exp(-r*r/(2*pow(7+34*age,2)))+.20*ink*step(r,46));
                    }
                }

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
                s.albedo=albedo;
                s.metallic=metallic;
                s.smoothness=saturate(smoothness);
                s.occlusion=1;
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
            half4 Depth(Pane i):SV_Target { return i.positionCS.z; }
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
            half4 Normals(Pane i):SV_Target { return half4(NormalizeNormalPerPixel(i.n),0); }
            ENDHLSL
        }
    }
}
