Shader "Heliopause/Maker"
{
    // Everything in a printer or a furnace that is hot, grows or bends. One
    // material each, and a number instead of a variant tells what it is:
    // 0 a thing that grows, 1 a hose, 2 hot lining, 3 melt, 4 the stream, 5 its glass plate,
    // 6 iron melting in the pot.
    //
    // Colour holds the finish of the real part and in alpha how much of it is
    // metal. The coordinate holds the height at which a spot is made from 0 to
    // 1, its smoothness, and for linings the height of the lip.
    Properties
    {
        _Kind("Kind",Float)=0
        _Cut("Made so far",Float)=1
        _High("Height in metres",Float)=1
        _Heat("Heat of the edge",Float)=0
        _Warm("Heat of the whole thing",Float)=0
        _Nozzle("Tip of the head, and how hot",Vector)=(0,0,0,0)
        _A("Hose from",Vector)=(0,0,0,0)
        _B("Leaves towards",Vector)=(0,0,0,0)
        _C("Arrives from",Vector)=(0,0,0,0)
        _D("Hose to",Vector)=(0,0,0,0)
        _Shelter("Closed room",Range(0,1))=.6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        // The inside of a wall that is cut open stands for the fresh layer.
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Nozzle, _A, _B, _C, _D;
        float _Kind, _Cut, _High, _Heat, _Warm, _Shelter;
        CBUFFER_END

        struct Attributes
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            half4 paint : COLOR;
            float4 made : TEXCOORD0;
        };

        struct Varyings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 local : TEXCOORD1;
            float3 normal : TEXCOORD2;
            half4 paint : TEXCOORD3;
            float4 made : TEXCOORD4;
        };

        float Hash(float3 p)
        {
            p=frac(p*.1031);
            p+=dot(p,p.zyx+31.32);
            return frac((p.x+p.y)*p.z);
        }
        float Noise(float3 x)
        {
            float3 i=floor(x), w=x-i;
            w=w*w*(3-2*w);
            float4 a=float4(Hash(i),Hash(i+float3(1,0,0)),Hash(i+float3(0,1,0)),Hash(i+float3(1,1,0)));
            i.z+=1;
            float4 b=float4(Hash(i),Hash(i+float3(1,0,0)),Hash(i+float3(0,1,0)),Hash(i+float3(1,1,0)));
            a=lerp(a,b,w.z);
            a.xy=lerp(a.xz,a.yw,w.x);
            return lerp(a.x,a.y,w.y);
        }

        Varyings Vert(Attributes v)
        {
            Varyings o;
            float3 p=v.position, n=v.normal;
            if(_Kind==1)
            {
                // The mesh is a straight hose. Its height runs from end to end.
                float t=v.made.x, s=1-t;
                float3 at=s*s*s*_A.xyz+3*s*s*t*_B.xyz+3*s*t*t*_C.xyz+t*t*t*_D.xyz;
                float3 along=normalize(s*s*(_B.xyz-_A.xyz)+2*s*t*(_C.xyz-_B.xyz)+t*t*(_D.xyz-_C.xyz)+1e-5);
                float3 side=normalize(cross(along,float3(.13,.2,1)));
                float3 up=cross(side,along);
                p=at+side*v.position.x+up*v.position.z;
                n=side*v.normal.x+up*v.normal.z+along*v.normal.y;
            }
            else if(_Kind==4)
            {
                // Falling metal necks and swells on its way down.
                float fall=(1-v.made.x)*_High;
                float beads=Noise(float3(3,fall*26-_Time.y*13,1))+.5*Noise(float3(9,fall*70-_Time.y*31,5));
                float thin=(.62+.5*beads)*lerp(1,.62,saturate(fall*2.2))*_Heat;
                p.xz*=thin;
                p.xz+=.0035*fall*float2(Noise(float3(_Time.y*3,fall*9,2))-.5,Noise(float3(_Time.y*3,fall*9,7))-.5);
            }
            o.world=TransformObjectToWorld(p);
            o.clip=TransformWorldToHClip(o.world);
            o.local=p;
            o.normal=TransformObjectToWorldNormal(n);
            o.paint=v.paint;
            o.made=v.made;
            return o;
        }

        // Metres below the edge that is being made.
        float Under(Varyings i)
        {
            if(_Kind!=0 && _Kind!=4) return 1;
            // The stream starts at the lip and reaches down as far as it has fallen.
            float d=_Kind==4 ? (i.made.x-_Cut)*_High : (_Cut-i.made.x)*_High;
            clip(_Cut>=1 && _Kind==0 ? 1 : d);
            return _Cut>=1 && _Kind==0 ? 1 : d;
        }
        ENDHLSL

        Pass
        {
            Name "Maker"
            Tags { "LightMode"="UniversalForwardOnly" }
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
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #define GetMeshRenderingLayer() 1u
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            // From black through dull red and orange to nearly white.
            half3 Glow(float heat)
            {
                heat=saturate(heat);
                half3 c=lerp(half3(1,.045,.004),half3(1,.24,.022),smoothstep(.18,.52,heat));
                c=lerp(c,half3(1,.45,.10),smoothstep(.5,.8,heat));
                c=lerp(c,half3(1,.72,.38),smoothstep(.8,1,heat));
                float h=heat*heat;
                return c*(1.1*h+3.4*h*h*h);
            }

            // Distances in millimetres to the lines of the sign.
            float Stroke(float2 p,float2 a,float2 b)
            {
                float2 q=p-a, d=b-a;
                return length(q-d*saturate(dot(q,d)/dot(d,d)));
            }
            float Furnace(float2 p)
            {
                // A flame over a mould.
                float2 q=float2(abs(p.x),p.y);
                float d=abs(length(p-float2(0,1))-8.5);
                d=p.y>5 ? min(Stroke(q,float2(7.5,5),float2(3.4,12)),Stroke(q,float2(3.4,12),float2(0,18.5))) : d;
                d=min(d,Stroke(q,float2(16,-8.5),float2(13,-15.5)));
                return min(d,Stroke(q,float2(13,-15.5),float2(0,-15.5)));
            }

            half4 Frag(Varyings i,bool front : SV_IsFrontFace) : SV_Target
            {
                float d=Under(i);
                float2 screen=GetNormalizedScreenSpaceUV(i.clip);
                float3 view=GetWorldSpaceNormalizeViewDir(i.world);
                float3 n=normalize(i.normal);
                half3 albedo=i.paint.rgb;
                half metal=i.paint.a, gloss=i.made.y;
                float heat=0;
                half3 glow=0;

                if(_Kind==0)
                {
                    // How long ago a spot was made shows in its colour.
                    float raw=exp(-d/.045)*step(d,.9);
                    heat=max(_Warm*.9,_Heat*(.86*exp(-d/.0045)+.52*exp(-d/.024))*step(d,.9));
                    float3 tip=i.local-_Nozzle.xyz;
                    heat+=_Nozzle.w*exp(-dot(tip,tip)/(.020*.020))*(1-heat);
                    if(front)
                    {
                        // Layers show while the thing is fresh, and the head irons them out.
                        float lines=i.local.y/.0016, seen=saturate(1.6-fwidth(lines)*1.6)*raw*step(abs(n.y),.92);
                        n=normalize(n+float3(0,.34*sin(lines*6.2832)*seen,0));
                        half3 oxide=lerp(half3(.15,.125,.11),albedo,.35);
                        albedo=lerp(albedo,oxide,.8*raw);
                        metal=lerp(metal,.6,.7*raw);
                        gloss=lerp(gloss,.30,.8*raw);
                    }
                    else
                    {
                        // Seen into the open top: lay the picture on the plane
                        // of the cut, so a hollow shell looks solid.
                        float3 eye=TransformWorldToObject(_WorldSpaceCameraPos), ray=i.local-eye;
                        float level=_Cut*_High, reach=ray.y<-1e-4 ? saturate((level-eye.y)/ray.y) : 1;
                        float3 q=eye+ray*reach;
                        float layer=floor(level/.0032);
                        float across=dot(q.xz,fmod(layer,2)<.5 ? float2(.7071,.7071) : float2(.7071,-.7071))/.0034;
                        float fade=saturate(1.7-fwidth(across)*1.4);
                        float track=lerp(.5,abs(frac(across)*2-1),fade);
                        float3 away=q-_Nozzle.xyz;
                        float close=exp(-dot(away.xz,away.xz)/(.034*.034));
                        // It has cooled for one round of the head. The newest tracks are the hottest.
                        heat=_Heat*(.50+.14*track+.10*Noise(float3(q.xz*90,layer)))+_Nozzle.w*close*.5;
                        heat=max(heat,_Warm*(.96+.06*Noise(float3(q.xz*110,2))));
                        albedo=lerp(half3(.10,.09,.085),half3(.24,.21,.19),track);
                        metal=.7;
                        gloss=.35;
                        n=TransformObjectToWorldNormal(float3(0,1,0));
                    }
                    glow=Glow(heat);
                    // Hot metal in the open wears a dark scale until it is cold.
                    albedo*=lerp(1,.30,saturate(_Warm*4));
                    metal*=1-.6*saturate(_Warm*4);
                }
                else if(_Kind==6)
                {
                    // Scale clings to the shrinking iron. Heat opens gaps along its ragged edges.
                    float3 p=i.local*32;
                    float skin=.68*Noise(p)+.22*Noise(p*3.7)+.10*Noise(p*11);
                    float edge=.36+.19*_Warm;
                    float soft=max(.025,.5*fwidth(skin));
                    float crust=smoothstep(edge-soft,edge+soft,skin);
                    float hot=saturate(_Warm*3);
                    albedo=lerp(albedo,half3(.016,.010,.009),hot);
                    metal*=1-hot;
                    gloss=lerp(gloss,.18,hot);
                    glow=Glow(_Warm*lerp(.96,.14,crust));
                    if(!front) n=-n;
                }
                else if(_Kind==2)
                {
                    // Bricks hold the heat unevenly. It swells and sinks slowly.
                    float slow=Noise(i.local*7+float3(0,_Time.y*.35,0)), fine=Noise(i.local*46);
                    float lick=Noise(float3(i.local.xz*9,i.local.y*5-_Time.y*1.4));
                    // The wash of light recedes with the pool as the pot empties.
                    float wash=1-smoothstep(_High,i.made.z,i.local.y);
                    heat=_Warm*(.82+.14*slow+.10*lick+.06*fine);
                    glow=Glow(heat)*wash;
                    // Keep the unshadowed bay light from washing out the gradient.
                    albedo*=lerp(1,.025+.05*wash,saturate(_Warm*3));
                    if(!front) n=-n;
                }
                else if(_Kind==3)
                {
                    // Islands of dull slag drift on bright metal.
                    float2 q=i.local.xz*13;
                    float t=_Time.y*.11;
                    float skin=Noise(float3(q+float2(t,.6*t)*3+1.6*Noise(float3(q*.7,t)),t*2))*.65+.35*Noise(float3(q*3.1-t*4,t*3));
                    heat=_Warm*lerp(.76,.53,smoothstep(.42,.64,skin));
                    glow=Glow(heat);
                    albedo=half3(.09,.08,.075);
                    metal=.4;
                    gloss=.55;
                }
                else if(_Kind==4)
                {
                    heat=.94-.18*(1-i.made.x);
                    glow=Glow(heat)*(.75+.25*saturate(dot(n,view)));
                    albedo=.1;
                    gloss=.8;
                }
                else if(_Kind==5)
                {
                    // Dark glass like every touch plate on board. The bar under the
                    // sign is as long as the work that is done.
                    float2 mm=i.made.xy;
                    float px=max(1e-4,max(length(ddx(mm)),length(ddy(mm))));
                    albedo=half3(.052,.056,.060);
                    metal=.85;
                    gloss=.46;
                    if(i.made.z>.5)
                    {
                        albedo=half3(.0045,.0055,.0065);
                        metal=0;
                        gloss=.93;
                        float2 q=mm-float2(0,4);
                        float trace=Furnace(q);
                        float soft=max(.16,px*.75), ink=smoothstep(soft,-soft,trace-.68), halo=exp(-max(0,trace-.68)*.85)*(1-ink);
                        half3 shade=lerp(lerp(half3(.48,.65,.69),half3(.91,.95,.95),_Heat),half3(1,.59,.19),_Warm);
                        float2 bar=abs(mm-float2(0,-25))-float2(19,.8);
                        float under=smoothstep(max(.2,px*.75),0,max(bar.x,bar.y));
                        half3 tint=lerp(half3(.22,.90,.94),half3(1,.59,.19),_Warm);
                        glow=shade*lerp(.17,.92,max(_Heat,_Warm))*(ink+.055*halo)+tint*under*max(_Heat,_Warm)*(mm.x+19<38*_Cut ? .85 : .10);
                    }
                }
                else if(!front) n=-n;

                SurfaceData s=(SurfaceData)0;
                s.albedo=albedo;
                s.metallic=metal;
                s.smoothness=GeometricNormalFiltering(gloss,n,.12,.20);
                s.occlusion=1;
                s.emission=glow;
                s.alpha=1;

                InputData l=(InputData)0;
                l.positionWS=i.world;
                l.positionCS=i.clip;
                l.normalWS=n;
                l.viewDirectionWS=view;
                l.shadowCoord=TransformWorldToShadowCoord(i.world,false);
                l.normalizedScreenSpaceUV=screen;
                l.preExposureMultiplier=GetPreExposureMultiplier();
                l.shadowMask=1;
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                l.bakedGI=SampleScreenSpaceGI(i.clip.xy,GetInvPreExposureMultiplier());
                #else
                l.bakedGI=max(0,EvaluateAmbientProbe(n))*(1-_Shelter);
                #endif
                half4 color=UniversalFragmentPBR(l,s);
                color.rgb=ClampExposed(l.preExposureMultiplier*BlendDistanceFog(color.rgb,i.clip));
                return half4(color.rgb,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half Frag(Varyings i) : SV_Target { Under(i); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            void Frag(Varyings i,bool front : SV_IsFrontFace,out half4 normal : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                ,out uint layers : SV_Target1
            #endif
            )
            {
                Under(i);
                float3 n=normalize(i.normal);
                if(!front) n=_Kind==0 ? TransformObjectToWorldNormal(float3(0,1,0)) : -n;
                normal=half4(PackNormalWSToTexture(n),0);
                #ifdef _WRITE_RENDERING_LAYERS
                layers=EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
