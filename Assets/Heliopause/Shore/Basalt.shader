Shader "Heliopause/Wet Basalt"
{
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
        _Height ("Fractures (linear)", 2D) = "gray" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "ShoreReflection.hlsl"

            #include "SeaState.hlsl"

            float4 _RockMinerals;
            float _RainAmount;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Micro); SAMPLER(sampler_Micro);
            TEXTURE2D(_Height); SAMPLER(sampler_Height);

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 weather : TEXCOORD2;
            };

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR)
            {
                Vertex o;
                float3 world = TransformObjectToWorld(position.xyz);
                // Taper the distant edge into the planetary relief. Screen-space
                // dithering here produces a crawling grid across the horizon.
                if (weather.b > .5)
                {
                    float range = length(TransformWorldToObjectDir(world, false).xz);
                    position.y = lerp(position.y,min(position.y,-2.5),smoothstep(274,371,range));
                    world = TransformObjectToWorld(position.xyz);
                }
                o.positionCS = TransformWorldToHClip(world);
                o.pos = world;
                o.normal = normal;
                o.weather = weather;
                return o;
            }

            // Rain rings in two staggered coordinate systems. Fade them before they alias.
            float2 Rings(float2 p)
            {
                float2 id = floor(p);
                float h = frac(52.982 * frac(dot(id, float2(.06711,.00584))));
                float2 v = frac(p) - .5 + .26 * (frac(h * float2(22.4,31.8)) - .5);

                float age = frac(_Time.y * 1.58 + h * 155.6);
                v -= _Gust.xz * (.003 * age);
                float d = length(v) - .34 * age;
                return v * sin(110*d) * exp2(-1300*d*d) * (1-age);
            }

            float3 ShadeLight(Light light, float3 n, float3 v, float3 albedo, float gloss)
            {
                float3 h = SafeNormalize(light.direction + v);
                // A wet top layer combines a tight highlight with the broader
                // scattering of the rock beneath it. Both follow actual lamps.
                float facing = saturate(dot(n,light.direction));
                float nh = saturate(dot(n,h));
                float edge = pow(1-saturate(dot(v,h)),5);
                float shine = pow(nh,lerp(44,200,gloss)) * (.10 + .68*gloss + .32*edge);
                float scatter = pow(nh,19)*(.05+.08*gloss);
                return light.color * light.distanceAttenuation * light.shadowAttenuation *
                    (albedo * facing + (shine + scatter) * saturate(6*facing));
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 p = i.pos;
                float3 n = normalize(i.normal);
                float3 view = GetWorldSpaceNormalizeViewDir(p);
                float3 v = TransformWorldToObjectDir(view);
                float dist = distance(_WorldSpaceCameraPos, p);
                float3 w = n*n;
                w *= w;
                w /= dot(w, float3(1,1,1));

                float3 local = TransformWorldToObject(p);
                float2 seaUV = TransformWorldToObjectDir(p,false).xz;
                float island = step(.5,i.weather.b);
                float cliff = 1-smoothstep(.52,.87,n.y);
                // The floating origin moves. Neighbouring cells sample one continuous
                // texture domain, independent of their pooled object transforms.
                if (island>.5)
                {
                    // The deep portions of a streamed cell extend under the waves.
                    // Never show their rectangular skirts through the far sea.
                    clip(local.y + lerp(1.75,.09,smoothstep(58,109,dist)));
                    local.xz = seaUV + _WaveOffset.zw;
                }
                float3 q = local * lerp(lerp(.52,.13,cliff),.34,island);
                // Continuous mineral bands at metre to headland scale break up the
                // repeating fine grain. Integer periods match the 4 km origin wrap.
                float3 veinUV = float3(3*local.x-4*local.z,4*local.x+3*local.z,local.y*16)/4000;
                float4 mineral = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,veinUV);
                float4 gritBand = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    veinUV.zxy*5+.052*mineral.arg);
                // A fractured crust lies across the flow beds. Use the cellular
                // boundary channel for irregular crack networks at two scales.
                float3 axis = float3(veinUV.xy*4000,local.y*8);
                float4 block = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    axis*.0065 + .047*gritBand.grr);
                float4 split = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    axis.zxy*.027 + .045*block.aar);
                float width = fwidth(block.b);
                float joint = 1-smoothstep(.014,.072+width,block.b);
                float fine = 1-smoothstep(.012,.075+fwidth(split.b),split.b);
                joint *= (1-saturate(width*4))*(.29+.71*split.r);
                fine *= 1-smoothstep(9,42,dist);
                float distant = smoothstep(21,96,dist);
                float rockTone = .43*mineral.r+.31*gritBand.a+.26*gritBand.g;
                q += (.12+.29*distant)*(gritBand.arg-.5);
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, q.zy).rgb * w.x
                              + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, q.xz).rgb * w.y
                              + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, q.xy).rgb * w.z;
                float2 dx = SAMPLE_TEXTURE2D(_Micro, sampler_Micro, q.zy).rg * 2 - 1;
                float2 dy = SAMPLE_TEXTURE2D(_Micro, sampler_Micro, q.xz).rg * 2 - 1;
                float2 dz = SAMPLE_TEXTURE2D(_Micro, sampler_Micro, q.xy).rg * 2 - 1;
                float3 perturb = float3(0, dx.y, dx.x) * w.x + float3(dy.x,0,dy.y) * w.y + float3(dz.x,dz.y,0) * w.z;
                float cavities = SAMPLE_TEXTURE2D(_Height,sampler_Height,local.xz * .62).r;
                float strata = SAMPLE_TEXTURE2D(_Height,sampler_Height,local.xz * .078 + local.y * .14).r;
                strata = lerp(strata,rockTone,.35+.55*distant);
                cavities = lerp(cavities,.52+.55*(gritBand.r-.5),.78*distant);
                // Vertex red marks shaded fissures. Only flat pockets retain rainwater.
                float catchment = i.weather.g + (.46-cavities)*.32 + (.46-strata)*.45;
                float pool = smoothstep(.42,.58,catchment + (gritBand.g-.5)*.31)
                           * smoothstep(.86,.99,n.y) * lerp(.34,1,_RainAmount);
                float2 wave = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*.43 - _WindDrift.xz*.012).rg - .5;
                float2 splash = Rings(local.xz*4) + Rings(local.zx*5 + 12.3);
                float2 water = wave*lerp(.065,.18,WindStrength()) + splash * .95 * _RainAmount * (1 - smoothstep(3,13,dist));
                float across;
                float wake = WakePressure(p,across);
                water += wake*(wave*.66 + float2(across*.13,sin(8*p.z + _Time.y*29)*.12));
                float2 grit = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*2.7).rg-.5;
                perturb.xz += grit*.35*w.y;
                perturb.xz += (split.ar-.5)*(.16+.32*joint);
                n = normalize(lerp(n + perturb*(.80-.48*distant),float3(water.x,1,water.y),pool));

                float shade = i.weather.r * lerp(.5,1.2,strata);
                albedo = dot(albedo,float3(.30,.59,.11)) * float3(.51,.58,.66)
                       * shade * lerp(.50,1.34,cavities) * lerp(1,.23,pool);
                if (_WorldVariant>.5)
                {
                    float chalk = smoothstep(.39,.86,n.y)*smoothstep(.25,.67,rockTone);
                    chalk *= .53+.47*mineral.g;
                    float3 stone = lerp(float3(.34,.107,.038),float3(.67,.52,.31),chalk);
                    float washLine = smoothstep(-.32,1.78,local.y);
                    albedo = lerp(albedo*float3(1.42,1.19,.75),stone*(.32+.67*cavities)*shade,washLine);
                }
                albedo *= .71+.65*rockTone;
                if (_RockMinerals.w > .5) albedo *= _RockMinerals.rgb;
                float gloss = lerp(.18*max(n.y,0),1,pool);
                // Broad fractures remain visible beyond the reach of the close normal maps.
                float veins = SAMPLE_TEXTURE2D(_Height,sampler_Height,local.zy*float2(.086,.029)).r;
                float bedding = SAMPLE_TEXTURE2D(_Height,sampler_Height,float2(local.z*.018,(local.y+local.z*.075)*.18)).r;
                float seam = smoothstep(.16,.81,veins*.72 + bedding*.46);
                float tilt = dot(local.xz,float2(.03225,-.021)) + local.y*.76;
                float cuts = tilt+.19*veins+.26*gritBand.r+.14*block.g;
                float bed = (1-smoothstep(.014,.099,abs(frac(cuts)-.5))) * (1-saturate(fwidth(cuts)*3));
                float strataMask = smoothstep(.29,.79,block.g+.17*bedding);
                albedo *= lerp(1,.55+1.43*seam,cliff);
                albedo *= (.52+.81*strataMask)*(1-.54*joint-.31*fine)*(1-bed*(.23+.26*cliff));
                // Match the moving sea height on the rock itself. A dark wet
                // band above it is broken by a narrow rim of aerated seawater.
                float foam = 0;
                if (abs(local.y-_WaveScale.w)<3.8 && dist<134)
                {
                    float dry = local.y + .13 - SeaSurface(seaUV).x;
                    float spray = 1-smoothstep(.09,.42+.17*split.r,dry);
                    albedo *= 1-.38*spray;
                    gloss = max(gloss,.64*spray);
                    foam = (1-smoothstep(.01,.05+.085*block.r,abs(dry))) *
                            smoothstep(.19,.63,split.r+.27*block.b)*(1-smoothstep(77,134,dist));
                }
                float3 reflection = reflect(-v,n);
                float sky = smoothstep(-.10,.13,reflection.y);
                float fresnel = .032 + .968 * pow(1-saturate(dot(n,v)),5);
                float3 skyColor = lerp(float3(.017,.026,.043), StormReflection(reflection,1-gloss), sky);
                // Sheltering under the fuselage removes most of the reflected skylight.
                float covered = (1-smoothstep(1.4,2.8,abs(p.x))) * (1-smoothstep(5,7,abs(p.z))) * smoothstep(-5,-1,p.y);
                // Light scatters off suspended salt spray at grazing angles.
                float sheen = smoothstep(.05,.20,reflection.y) * (1-smoothstep(.35,.80,reflection.y));
                skyColor += float3(.18,.24,.31)*sheen*(.32+.76*cavities);
                float3 color = (skyColor*fresnel*(.48+.44*gloss) + albedo*float3(.36,.46,.62))
                             * (.38 + shade*.62) * (1-.88*covered);
                color += wake*float3(.065,.14,.31)*(.34+.66*pool)*(cavities+.23);
                float3 worldNormal = TransformObjectToWorldNormal(n);
                float4 shadow = TransformWorldToShadowCoord(p, false);
                Light sun = GetMainLight(shadow, p, half4(1,1,1,1), true, false);
                color += ShadeLight(sun,worldNormal,view,albedo,gloss);

                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = p;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,p);
                        color += ShadeLight(lamp,worldNormal,view,albedo,gloss);
                    LIGHT_LOOP_END
                #endif

                // Wind-driven spray collects at the foot of the escarpments.
                float streak = pow(saturate(veins + .28*seam),4);
                color += cliff * streak * float3(.036,.049,.066) * saturate(n.x);
                // Erosion faces and the ground beneath share one air column.
                // Normal-dependent fog made dark ridges look suspended in haze.
                color = lerp(color, float3(.37,.46,.52)*(.64+.46*block.r),foam*.83);
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,dist*.71,unity_FogColor.rgb);
                float3 marine = lerp(float3(.084,.13,.198),float3(.201,.157,.106),Aerosol(_WorldVariant));
                return half4(lerp(lit,marine,smoothstep(235,367,length(seaUV))*.72*island),1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
