Shader "Heliopause/Pressure glass"
{
    Properties
    {
        // Share of the sky that the coated glass mirrors to an eye outside.
        _Crown ("Sky in the glass",Range(0,1))=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local _ _HULL_CROWD
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "MarineSky.hlsl"
            #ifdef _HULL_CROWD
            #include "HullCrowd.hlsl"
            #endif
            #include "../Shore/Immersion.hlsl"
            #include "../Shore/ShipVolume.hlsl"
            TEXTURECUBE(_CabinRadiance); SAMPLER(sampler_CabinRadiance);
            float4 _CabinMin, _CabinMax, _CabinProbe;
            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 pane : TEXCOORD2; float2 crown : TEXCOORD3; };
            float _Flight, _Mist;
            TEXTURE2D(_PaneRain); SAMPLER(sampler_PaneRain);
            float4 _Faults[12];
            float _FaultCount, _Crown;
            float _PaneRadius; // Maximum optical radius in atlas tiles
            // Windshield and side coatings in Swift's deck coordinates, before the hull turns.
            float2 Crown(float3 p,float3 n)
            {
                if(p.z>2.72) return float2(smoothstep(.22,.62,normalize(n).y),0);
                if(abs(p.x)<1.45) return 0; // Roof hatch and the crown of the canopy.
                // Sill and head heights above the floor in swift/ship.py.
                float2 span = p.z>1 || p.x>0 ? float2(1.04,1.86) : // Helm and door
                              p.z>-1.5 ? float2(1.19,1.85) : float2(1.09,1.63); // Galley and bunk
                return float2(0,saturate((p.y-span.x)/(span.y-span.x)));
            }
            float4 _SnowCoat; // w: flakes melting on the pane
            #ifdef _HULL_CROWD
            Varyings Vert(float3 p : POSITION, float3 n : NORMAL, float4 tag : TEXCOORD0, uint id : SV_InstanceID)
            {
                HullStand at = HullPose(tag,id);
                Varyings o;
                o.pane = 0;
                o.crown = Crown(p,n);
                o.world = HullWorld(at,p);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = HullTurn(at.turn,n);
                return o;
            }
            #else
            Varyings Vert(float3 p : POSITION, float3 n : NORMAL, float3 pane : TEXCOORD0)
            {
                Varyings o;
                o.pane = pane;
                o.crown = Crown(p,n);
                o.world = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(n);
                return o;
            }
            #endif

            float2 Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx+q.yz)*q.zy);
            }
            // The contact atlas stores local centres, radius and direction of
            // travel. Distortion follows physical beads on the outer pane.
            float3 Beads(float3 world)
            {
                float u=_KestrelWeather>.5 ? 16+sign(world.x)*(abs(world.x)+.82*(13.5-world.z))
                    : world.z<2 ? world.z+11 : 4+world.x*(1+.3*abs(world.x));
                bool swift=_PaneRadius>.04;
                if(swift) u=10+sign(world.x)*(abs(world.x)+.82*(4.5-world.z));
                float2 p=(swift ? 16 : 10)*float2(u,world.y);
                float aa=max(.001,.46*length(fwidth(p)));
                float2 uv=(floor(p)+.5)/float2(320,swift ? 64 : 32);
                float4 bead=SAMPLE_TEXTURE2D_LOD(_PaneRain,sampler_PaneRain,uv,0);
                if(bead.z<.002 || _PaneRadius<=0) return 0;
                float2 d=frac(p)-.5-(bead.xy-.5)*2;
                float r=_PaneRadius*bead.z;
                float2 q=d;
                if(bead.w>.005)
                {
                    float a=((bead.w-.01)/.98-.5)*6.283185;
                    float2 axis=float2(cos(a),sin(a));
                    // On Swift keep the round head and stretch only its trailing half.
                    if(_PaneRadius>.04)
                        q+=axis*max(0,-dot(d,axis))/3;
                    else
                    {
                        float wake=saturate(-dot(d,axis)/(4*r));
                        q+=axis*(3.8*r*wake);
                        r*=1-.84*smoothstep(0,.9,wake);
                    }
                }
                float edge=1-smoothstep(r-aa,r+aa,length(q));
                float coverage=edge*saturate(r*r/(aa*aa));
                return float3(q/max(r,aa),1)*coverage;
            }
            bool EyeInside()
            {
                return _KestrelWeather>.5 ? HullDistance(_WorldSpaceCameraPos)<0 :
                    all(abs(_WorldSpaceCameraPos-float3(0,1.13,-1.1)) < float3(1.9,1.2,5.0));
            }
            // How much of the sky a reflected ray meets, none in space.
            float SkyShare(float3 reflected) { return smoothstep(-.22,.16,SeaAxis(reflected).y)*(1-_Flight); }
            half3 Reflection(float3 p, float3 reflected, float film, bool inside)
            {
                // The inner laminate faces the cabin. The outer face sees
                // the same banked sky and cloud column as the water below.
                half3 light=0;
                if(!inside)
                {
                    light=MarineSky(SeaAxis(reflected),.08+film*.17)*SkyShare(reflected);
                }
                else if(_CabinProbe.w>0)
                {
                    float3 lookup=BoxProjectedCubemapDirection(reflected,clamp(p,_CabinMin.xyz,_CabinMax.xyz),
                                                              _CabinProbe,_CabinMin,_CabinMax);
                    light=SAMPLE_TEXTURECUBE_LOD(_CabinRadiance,sampler_CabinRadiance,lookup,.65+film*1.5).rgb;
                }
                return light;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float side = step(.5,abs(i.normal.x));
                // WindowSide has inner and outer plies a centimetre apart.
                // Keep both reflections, but refract each real impact once.
                float outsideFilm = _KestrelWeather>.5 || i.world.z>=2 || i.normal.x>.5 ? 1 : 0;
                float3 n=Beads(i.world)*outsideFilm;
                float2 screen = GetNormalizedScreenSpaceUV(i.pos);
                float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                float3 normal=normalize(i.normal);
                float3 gradient=float3(n.x*(1-side),n.y,n.x*side);
                float3 reflected=reflect(ray,normalize(normal+gradient*.13));
                float f = pow(1-saturate(abs(dot(ray,normal))),5);
                bool inside=EyeInside();
                half3 specular=Reflection(i.world,reflected,saturate(n.z),inside);
                half3 sky = SampleSceneColor(saturate(screen + n.xy*.0065));
                // A small sky highlight stays inside the curved lens. Shift
                // it with the eye and tame it when the surroundings go dark.
                float2 lens = n.xy/max(.12,n.z);
                float2 spot = lens-float2(-.22,.58)+.15*float2(lerp(ray.x,ray.z,side),ray.y);
                float rim = smoothstep(.42,.92,dot(lens,lens));
                float light = saturate(.12+dot(max(sky,specular),half3(.6,1.7,.25)));
                // In cloud the refracted view is nearly uniform. Spread the
                // sky reflection across the crown and shade the opposite lip.
                float cloud = _KestrelWeather>.5 ? 0 : saturate(_CloudLayer.w);
                float glint = exp2(-lerp(31,5,cloud)*dot(spot,spot));
                half3 shine = half3(.72,.87,1)*light*(lerp(.64,1.45,cloud)*glint+.085*rim);
                float shade = .24*rim + cloud*.38*saturate(.5-lens.y);
                [branch] if(_PaneRadius>.04 && n.z>0)
                {
                    // A water lens inverts the bright sky into its lower lip.
                    // Keep the upper half dark against bright cloud.
                    float2 focus=lens-float2(-.18,-.61)+.15*float2(lerp(ray.x,ray.z,side),ray.y);
                    float lip=exp2(-10*dot(focus,focus));
                    float daylight=saturate(dot(max(_MarineFog.rgb,max(sky,specular)),float3(1.4,4,.6)));
                    shine=half3(.78,.89,1)*daylight*(1.18*lip+.23*rim+.18*glint);
                    shade=.45*saturate(.55+lens.y)+.15*rim;
                }
                half3 glass = lerp(half3(.09,.15,.22),sky*(.89-shade)+shine,saturate(n.z));
                half3 mist = lerp(half3(.32,.43,.56),half3(.65,.74,.82),saturate(ray.y+.43));
                // Irregular laminated crazing follows the actual perforations.
                // The mesh tags each triangle with its own projection and mark
                // offset so fractures stop at the frame, including curved cheeks.
                float fracture=0;
                [loop] for(int k=0;k<(int)_FaultCount;k++)
                {
                    float4 fault=_Faults[(int)round(i.pane.z)+k];
                    if(fault.w<=0) continue;
                    float2 d=i.pane.xy-fault.xy;
                    float r=length(d);
                    if(r>1.68) continue;
                    float damage=saturate(fault.w);
                    float2 q=d+float2(sin(d.y*43+d.x*13),sin(d.x*67-d.y*21))*.0028;
                    float angle=atan2(q.y,q.x);
                    float2 edges=float2(8,8);
                    float2 id=0;
                    float2 p=q*(11+3*damage)+k*13;
                    [unroll] for(int y=-1;y<=1;y++)
                    [unroll] for(int x=-1;x<=1;x++)
                    {
                        float2 cell=floor(p)+float2(x,y);
                        float2 jitter=Hash(cell);
                        float e=length(cell+jitter-p);
                        if(e<edges.x) { edges.y=edges.x; edges.x=e; id=jitter; }
                        else edges.y=min(edges.y,e);
                    }
                    float ring=1-smoothstep(.003,.037,edges.y-edges.x);
                    float reach=fault.z+.08+damage*.22;
                    float ice=ring*(1-smoothstep(reach*.74,reach+.19,r));
                    float traces=0;
                    [unroll] for(int j=0;j<13;j++)
                    {
                        float2 seed=Hash(float2(j,17.4+k));
                        float a=angle+6.283185*(j+seed.x)/13
                               +.11*sin(8*r+seed.y*17)+.018*sin(r*65+seed.x*6);
                        float edge=abs(sin(a))*max(.08,r);
                        float w=.001+seed.x*.0022;
                        float span=.23+damage*seed.y*1.2;
                        traces=max(traces,(1-smoothstep(0,w,edge))*step(0,cos(a))*(1-smoothstep(.4*span,span,r)));
                    }
                    float spall=(1-smoothstep(fault.z*.85,fault.z+.08,r))*(.22+id.y*.58);
                    float craze=max(ice*.88,traces)*saturate(5*damage);
                    float alpha=saturate(spall+craze);
                    float2 uvGlint=UnityStereoTransformScreenSpaceTex(saturate(screen+(id-.5)*.09));
                    uvGlint=ClampAndScaleUVForBilinear(uvGlint,_CameraOpaqueTexture_TexelSize.xy);
                    float3 glint=SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture,sampler_CameraOpaqueTexture,uvGlint,0).rgb;
                    glass=lerp(glass,glint*.83+half3(.12,.155,.18),alpha);
                    glass+=craze*(.23+.38*id.x);
                    fracture=max(fracture,alpha);
                }
                float2 contact = WaterContact(i.world);
                float depth = contact.x, bubbles = contact.y;
                float wet = smoothstep(-.035,.05,depth)*saturate(dot(_WaterPlane.xyz,_WaterPlane.xyz));
                float alpha=lerp(saturate(.018+n.z*.63+fracture),1,_Mist);
                // Schlick reflectance for laminated glass (n ~ 1.5).
                float mirror=.04+.96*f;
                // Only the outer face, and only where there is sky to show. The pilot's view stays as clear as before.
                if(!inside && dot(ray,normal)<0 && _Crown>0)
                {
                    float coating=smoothstep(.04,.94,i.crown.y);
                    mirror=max(mirror,_Crown*(i.crown.x+coating)*SkyShare(reflected));
                    specular*=lerp(half3(1,1,1),half3(.48,.72,1),coating);
                }
                // Swift's coated windscreen fades out the helm reflection through dusk.
                if(inside && _Crown>0 && i.world.z>2.72)
                    mirror*=smoothstep(-.10,0,_LocalSun.x);
                float fresnel=mirror*(1-wet)*(1-fracture);
                float transmitted=alpha*(1-fresnel);
                float opacity=transmitted+fresnel;
                half3 pane=(lerp(glass,mist,_Mist)*transmitted+specular*fresnel)/opacity;
                [branch] if(wet>0 && _DiveOptics.z<.5)
                {
                    float metres=LinearEyeDepth(SampleSceneDepth(screen),_ZBufferParams);
                    float reach=metres/max(.001,-TransformWorldToViewDir(ray).z)-distance(i.world,_WorldSpaceCameraPos);
                    half3 water=ImmersionLight(SampleSceneColor(screen),i.world,ray,max(0,reach),max(0,depth),bubbles);
                    water=lerp(water,specular,.032+.22*f);
                    water=lerp(water,glass,.58*fracture);
                    // Weigh each side by what it covers, or the clear pane's faint
                    // reflection turns into a bright line along the water.
                    float shown=lerp(opacity,1,wet);
                    return half4(lerp(pane*opacity,water,wet)/shown,shown);
                }
                return half4(pane,opacity);
            }
            ENDHLSL
        }
    }
}
