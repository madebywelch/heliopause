Shader "Heliopause/Wet Basalt"
{
    Properties
    {
        _Porch ("Stair lantern position", Vector) = (3.24,.32,-3.32,0)
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
        _Squall ("Reflected sky", 2D) = "gray" {}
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

            float4 _WaveOffset, _FlightPosition;
            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float _RainAmount;
            CBUFFER_START(UnityPerMaterial)
                float4 _Porch;
            CBUFFER_END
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
                o.positionCS = TransformObjectToHClip(position.xyz);
                o.pos = TransformObjectToWorld(position.xyz);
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
                float spec = pow(saturate(dot(n,h)), lerp(44.0,170.0,gloss));
                return light.color * light.distanceAttenuation * light.shadowAttenuation *
                    (albedo * saturate(dot(n,light.direction)) + (0.12 + 0.65*gloss) * spec);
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
                float island = step(.5,i.weather.b);
                float cliff = lerp(smoothstep(29,40,-local.x),1-smoothstep(.52,.87,n.y),island);
                // The floating origin moves. Neighbouring cells sample one continuous
                // texture domain, independent of their pooled object transforms.
                if (island>.5)
                {
                    // The deep portions of a streamed cell extend under the waves.
                    // Never show their rectangular skirts through the far sea.
                    clip(local.y + lerp(1.75,.09,smoothstep(58,109,dist)));
                    float range = lerp(218,366,smoothstep(11,104,_FlightPosition.y));
                    float dither = frac(52.982*frac(dot(floor(i.positionCS.xy),float2(.06711,.00584))));
                    clip(1-smoothstep(.72*range,range,dist)-dither-.00001);
                    local.xz = TransformWorldToObjectDir(p,false).xz + _WaveOffset.zw;
                }
                float3 q = local * lerp(lerp(.52,.13,cliff),.34,island);
                // Continuous mineral bands at metre to headland scale break up the
                // repeating fine grain. Integer periods match the 4 km origin wrap.
                float3 veinUV = float3(3*local.x-4*local.z,4*local.x+3*local.z,local.y*16)/4000;
                float4 mineral = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,veinUV);
                float4 gritBand = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    veinUV.zxy*5+.052*mineral.arg);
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
                // Red holds baked self-occlusion, green marks low points in the tidal shelf.
                float pool = smoothstep(.42,.58,i.weather.g + (.46-cavities)*.32 + (.46-strata)*.45);
                float2 wave = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*.43 - _WindDrift.xz*.012).rg - .5;
                float2 splash = Rings(local.xz*4) + Rings(local.zx*5 + 12.3);
                float2 water = wave*lerp(.065,.18,WindStrength()) + splash * .95 * _RainAmount * (1 - smoothstep(3,13,dist));
                float across;
                float wake = WakePressure(p,across);
                water += wake*(wave*.66 + float2(across*.13,sin(8*p.z + _Time.y*29)*.12));
                float2 grit = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*2.7).rg-.5;
                perturb.xz += grit*.35*w.y;
                n = normalize(lerp(n + perturb*(.74-.54*distant),float3(water.x,1,water.y),pool));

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
                float gloss = lerp(.18*max(n.y,0),1,pool);
                // Broad fractures remain visible beyond the reach of the close normal maps.
                float veins = SAMPLE_TEXTURE2D(_Height,sampler_Height,local.zy*float2(.086,.029)).r;
                float bedding = SAMPLE_TEXTURE2D(_Height,sampler_Height,float2(local.z*.018,(local.y+local.z*.075)*.18)).r;
                float seam = smoothstep(.16,.81,veins*.72 + bedding*.46);
                albedo *= lerp(1, .30 + 2.3*seam, cliff);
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

                // Extend the reflected lantern below the horizon at glancing angles.
                // A direct-light cutoff otherwise clips the streak at the light's range.
                reflection = TransformObjectToWorldDir(reflection);
                float3 lantern = _Porch.xyz - p;
                float2 aim = lantern.xz / max(length(lantern.xz),.01);
                float2 projected = reflection.xz / max(length(reflection.xz),.01);
                float spec = pow(saturate(dot(projected,aim)),320);
                float path = smoothstep(2.9,4.2,p.x) * (1-smoothstep(6,14,length(lantern)));
                float spread = saturate(1-abs(reflection.y-normalize(lantern).y)*2.1);
                color += float3(1.7,.61,.14)*path*spec*spread*(.34+.55*pool)*saturate(n.y);

                // Wind-driven spray collects at the foot of the escarpments.
                float streak = pow(saturate(veins + .28*seam),4);
                color += cliff * streak * float3(.036,.049,.066) * saturate(n.x);
                float ridge = cliff * smoothstep(.3,10,local.y + 3.5*seam);
                float haze = lerp(1,.35 + .25*(1-seam),ridge);
                return half4(BlendDistanceFogColorFromEyeDepth(color,dist*haze,unity_FogColor.rgb),1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
