Shader "Heliopause/Wet Basalt"
{
    Properties
    {
        [HideInInspector] _RockSource ("Source blend", Float) = 1
        [HideInInspector] _RockDest ("Destination blend", Float) = 0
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
            Blend [_RockSource] [_RockDest]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "ShoreReflection.hlsl"

            #include "SeaState.hlsl"

            #include "../Shaders/CloudShadow.hlsl"
            #include "../Shaders/SurfaceBRDF.hlsl"
            #include "Regional.hlsl"
            #include "ShipVolume.hlsl"
            #include "ContactSurface.hlsl"
            #include "SandPass.hlsl"
            TEXTURE2D(_Height); SAMPLER(sampler_Height);

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 weather : TEXCOORD2;
                half4 cover : TEXCOORD3;
                half2 broken : TEXCOORD4;
            };

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR,
                        float2 spacing : TEXCOORD0, float4 cover : TEXCOORD1, float2 broken : TEXCOORD2)
            {
                Vertex o;
                o.cover = cover;
                o.broken = broken;
                if (spacing.x >= 4)
                {
                    float2 offset = RegionalOffset(position.xz,spacing);
                    float2 xz = offset+_GroundObserver.xz;
                    float extent = max(abs(offset.x),abs(offset.y));
                    // Use the same terrain data through the overlap. Filter
                    // finer noise continuously beyond the contact lattice.
                    float h;
                    if (_FloorOrigin.z>.5 && extent<min(373,_GroundCoverage-5))
                        h = SeaBed(xz).x;
                    else h = RegionalElevation(xz,max(0,(extent-320)/78))
                           + FindExcavation(xz).delta;
                    // Hold the coarse grid just beneath the collidable coverage.
                    float range = ContactRange(offset,h);
                    float under = 4*(1-RegionalBlend(range));
                    float y = h-dot(offset,offset)/3400000-under;
                    o.pos = TransformObjectToWorld(float3(offset.x,y,offset.y));
                    o.positionCS = TransformWorldToHClip(o.pos);
                    o.normal = float3(xz,h);
                    o.weather = 0;
                    return o;
                }
                float3 world = ContactSurface(position.xyz,weather);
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

            half4 Frag(Vertex i) : SV_Target
            {
                if (i.weather.a < .5)
                    return RegionalColor(i.pos,i.normal.z,i.normal.xy);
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
                    ClipContact(seaUV,local.y,dist,i.broken.y);
                    ClipHull(p);
                    local.xz = seaUV + _WaveOffset.zw;
                }
                else
                {
                    float mean = -_SurfDomain.x;
                    clip(local.y-mean+lerp(1.65,0,smoothstep(58,109,dist)));
                    clip(580-dist);
                    ClipHull(p);
                }
                // The maps lie flat on the ground and would run down the sides of a
                // clod. Lean them towards each of its faces instead.
                bool lump = i.broken.y>1.5;
                if (lump)
                {
                    float3 side = cross(ddy(local),ddx(local));
                    local.xz -= sign(side.xz*dot(side,v))*local.y;
                }
                // Boots displace loose ground. Shade the point where the view
                // ray meets the displaced soil instead of the flat triangle.
                Impression tread = (Impression)0;
                tread.sky = tread.sun = 1;
                float3 sunward = TransformWorldToObjectDir(_MainLightPosition.xyz);
                if (dot(i.cover.xyz,1)>.03)
                {
                    tread = FindImpression(seaUV,n,v,sunward,dist);
                    local.xz += tread.slide;
                    seaUV += tread.slide;
                }
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV,false);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p,false),p,half4(1,1,1,1),true,false);
                sun.shadowAttenuation *= CloudBeam(p);
                float3 sandColor = 0;
                float2 arcX = ddx(seaUV), arcY = ddy(seaUV);
                DuneSample dune = ReadDunes(seaUV,arcX,arcY);
                // Grass already encodes the slope and wind exposure at its
                // roots. Preserve that cover as the surface turns over a lip.
                float ground = saturate(32*dot(i.cover.xyz,float3(1,1,1)));
                // Rock stacks stand in broken ground as they are, and a sod keeps its turf.
                bool known = island>.5 && i.broken.y>.5;
                float4 scar = ExcavatedStone(float3(seaUV.x,local.y,seaUV.y),dist/max(1,_ScreenParams.y),
                    known ? i.broken.x : -1,lump,dune.share*dune.cover);
                if (island>.5) scar.a *= (known ? 1 : ground)*step(-.5,i.broken.x);
                [branch] if (island>.5 && dune.share>0)
                {
                    // The finer grid of DuneSkin.shader takes over near the eye.
                    if (_DuneSkin.w>0 && !lump && all(abs(seaUV-tread.slide-_DuneSkin.xy)<_DuneSkin.z)) discard;
                    SandScene scene = (SandScene)0;
                    scene.normal = n;
                    // A loose rock has no soil weights.
                    scene.block = step(dot(i.cover.xyz,1),.02)*smoothstep(.50,.64,i.weather.r);
                    scene.form = max(scene.block,scar.a);
                    scene.view = v;
                    scene.sun = sunward;
                    scene.dist = dist;
                    scene.height = local.y;
                    scene.shadow = sun.shadowAttenuation;
                    scene.ao = ao.indirectAmbientOcclusion;
                    scene.scar = scar;
                    scene.tread = tread;
                    sandColor = DuneSurface(dune,seaUV,arcX,arcY,scene,p,i.normal,screenUV);
                    if (dune.share>=1) return half4(sandColor,1);
                }

                // Keep the mineral coordinates fixed. Scaling a position by
                // the changing slope stretches its grain across every ledge.
                float3 q = local * lerp(float3(.52,.37,.52),float3(.34,.27,.34),island);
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
                    axis*.0065 + .124*gritBand.arr);
                float4 split = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    axis.zxy*.027 + .081*block.aar);
                float width = fwidth(block.b);
                float joint = 1-smoothstep(.014,.072+width,block.b);
                float fine = 1-smoothstep(.012,.075+fwidth(split.b),split.b);
                joint *= (1-saturate(width*4))*(.29+.71*split.r);
                fine *= 1-smoothstep(9,42,dist);
                float distant = smoothstep(21,96,dist);
                float rockTone = .42*mineral.r+.31*gritBand.a+.27*gritBand.r;
                q += .145*(gritBand.ara-.5);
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
                cavities = lerp(cavities,.52+.51*(gritBand.r-.5),.78*distant);
                // Habitat supplies the same grass, exposed rock, fissure and soil
                // weights that govern planting. Break up boundaries with the local
                // grain. Rock stacks have no TEXCOORD1 (zero XYZ, platform-specific W).
                float fissures = smoothstep(.22,.70,i.cover.z);
                float pocket = .34*(split.g-.5) + .25*(cavities-.5) + .21*(gritBand.r-.5);
                float turf = smoothstep(.078,.48,i.cover.x*(1+.52*pocket));
                float soil = ground*smoothstep(.36,.65,n.y)
                           * smoothstep(.11,.69,i.cover.w-.32*i.cover.y+.67*pocket);
                // A boot crushes the turf and bares the packed soil below it.
                turf *= 1-.82*tread.packing;
                soil = max(soil,ground*tread.packing);
                // Ground that a hull or a blade has turned over is bare and rough.
                turf *= 1-scar.a;
                soil = max(soil,ground*scar.a);
                float blanket = lerp(soil,1,turf);
                // Slopes and thin soil shed fines and leave the gravel behind.
                float gravel = saturate(.75*i.cover.y+.55*smoothstep(.42,.70,gritBand.r+.28*(split.r-.5))-.15);
                gravel = max(gravel,.85*scar.a);
                Litter litter = (Litter)0;
                litter.tone = litter.shade = 1;
                // Whatever trod here drove the loose pieces under.
                if (ground>0)
                    litter = FindLitter(local.xz,turf,soil,gravel,sunward,dist,saturate(max(tread.packing,-22*tread.height)));

                // Deep soils drain while exposed depressions retain standing water.
                float catchment = i.weather.g + (.46-cavities)*.32 + (.46-strata)*.45;
                float pool = smoothstep(.42,.58,catchment + (gritBand.a-.5)*.31)
                           * smoothstep(.86,.99,n.y) * lerp(.34,1,_RainAmount) * (1-.83*blanket);
                // Rain gathers in the bottom of a deep print.
                pool = max(pool,smoothstep(.013,.026,-tread.height)*smoothstep(.2,.8,_RainAmount)*.85);
                float2 wave = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*.43 - _WindDrift.xz*.012).rg - .5;
                float2 splash = Rings(local.xz*4) + Rings(local.zx*5 + 12.3);
                float2 water = wave*lerp(.065,.18,WindStrength()) + splash * .95 * _RainAmount * (1 - smoothstep(3,13,dist));
                float across;
                float wake = WakePressure(p,across);
                water += wake*(wave*.66 + float2(across*.13,sin(8*p.z + _Time.y*29)*.12));
                float2 grit = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*2.7+local.y*float2(.61,-1.37)).rg-.5;
                perturb.xz += grit*.35*w.y;
                perturb.xz += (split.ar-.5)*(.16+.32*joint);
                // Loose grains replace the hard facets of the rock normal. The
                // cellular walls align the fine relief with the fissure shadows.
                perturb *= 1-.64*blanket;
                perturb.xz += grit*(.35*soil+.47*turf) + (block.ra-.5)*joint*fissures*.48;
                perturb *= 1-.45*tread.packing;
                perturb.xz -= (tread.slope+litter.slope*w.y)/(.80-.48*distant);
                n = normalize(lerp(n + perturb*(.80-.48*distant),float3(water.x,1,water.y),pool));

                float shade = i.weather.r * lerp(.5,1.2,strata);
                albedo = dot(albedo,float3(.30,.59,.11)) * float3(.51,.58,.66)
                       * shade * lerp(.50,1.34,cavities) * lerp(1,.23,pool);
                if (Biome(_WorldVariant)>.5)
                {
                    float chalk = smoothstep(.39,.86,n.y)*smoothstep(.25,.67,rockTone);
                    chalk *= .61+.39*mineral.a;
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
                float cuts = tilt+.19*veins+.26*gritBand.r+.13*block.r;
                float bed = (1-smoothstep(.014,.099,abs(frac(cuts)-.5))) * (1-saturate(fwidth(cuts)*3));
                float strataMask = smoothstep(.20,.81,.56*block.r+.31*split.a+.13*bedding);
                albedo *= lerp(1,.55+1.43*seam,cliff);
                albedo *= (.71+.58*strataMask)*(1-.26*joint-.23*fine)*(1-bed*(.23+.26*cliff));
                // Iron-rich loam and sun-bleached reeds on Ochre, peat and
                // blue-green sedges on Vesper. Use the existing filtered samples
                // so narrow blades and dark pores recede with their normal maps.
                float lightGrain = saturate(.45*strata + .36*mineral.a + .19*split.r);
                float3 loam = lerp(float3(.108,.071,.043),float3(.263,.097,.042),Biome(_WorldVariant));
                float3 roots = lerp(float3(.033,.084,.059),float3(.19,.043,.022),Biome(_WorldVariant));
                float3 tips = lerp(float3(.193,.245,.092),float3(.53,.28,.073),Biome(_WorldVariant));
                float blade = smoothstep(.26,.74,lightGrain+.54*grit.y+.22*split.g-.11);
                float3 organic = lerp(roots,tips,blade);
                // Rust follows porous strata. Damp seams with trapped fines
                // darken into the ledge beneath the grass and fungal colonies.
                float pores = saturate(.42*cavities+.39*strata+.19*split.g);
                float oxidation = smoothstep(.31,.69,.39*block.g+.36*mineral.a+.25*strataMask);
                float3 iron = lerp(float3(.54,.66,.77),float3(1.12,.79,.53),oxidation);
                albedo *= lerp(1,iron,cliff*(1-.62*Biome(_WorldVariant)));
                float fault = fissures*saturate(joint+.41*fine);
                float sediment = ground*smoothstep(.06,.38,i.cover.w)*fissures*cliff;
                float stain = sediment*smoothstep(.16,.54,joint+.43*fine+.26*split.g);
                albedo *= lerp(1,float3(.44,.58,.38),stain*(1-Biome(_WorldVariant)));
                float earth = (.45+1.22*pores)*shade*(1-.33*_RainAmount)*(1-.66*pool);
                albedo = lerp(lerp(albedo,loam*earth,soil),organic*earth,turf);
                // Turned soil is damp and dark. Packing closes its pores.
                // Sand and snow stay as pale as they were.
                float turned = saturate(tread.packing+18*abs(tread.height)*smoothstep(0,.45,tread.packing));
                albedo *= 1-.40*turned;
                albedo *= 1-fault*(.28+.24*_RainAmount)*(1-.84*blanket);
                gloss *= 1-.64*blanket*(1-pool);

                if (_WorldVariant>2.5)
                {
                    float frost = smoothstep(.21,.72,.58*pores+.25*block.g+.26*strataMask);
                    float deposit = smoothstep(.42,.91,i.normal.y)*(.29+.70*frost)*(1-.76*pool);
                    albedo = FrostedStone(albedo,deposit);
                    gloss *= 1-.58*deposit;
                }

                if (ground>0 && island>.5)
                {
                    float3 regionPoint = Domain(RegionalPoint(seaUV),_WorldVariant);
                    float4 region = BiomeWeights(regionPoint,local.y,0);
                    float2 bands = ThermalBands(regionPoint,local.y,_WorldVariant);
                    float wash = smoothstep(.1,1.3,local.y)*smoothstep(.61,.96,i.normal.y);
                    float3 tint = BiomeTint(region,_WorldVariant,bands)*(.52+.87*lightGrain);
                    // The regional tint averages leaves and soil. Up close the
                    // leaves are plants, so show the darker bed between them.
                    float bare = 1-smoothstep(18,110,dist);
                    float bedTone = dot(tint,float3(.30,.59,.11));
                    float3 bedHue = lerp(float3(1.30,.95,.60),float3(1.42,.89,.50),Biome(_WorldVariant));
                    tint = lerp(tint,lerp(tint,bedTone*bedHue,.78-.24*turf)*.56,bare*(1-.8*bands.x));
                    albedo = lerp(albedo,tint*earth,wash*(.48+.35*blanket)*(1-.62*turned));
                    gloss = lerp(gloss,.52,wash*region.w*soil*.72);
                }
                float rubble = (.73+.55*cavities)*(1-.36*joint-.28*fine);
                albedo = lerp(albedo,scar.rgb*rubble,scar.a);
                gloss = lerp(gloss,.13+.35*_RainAmount,scar.a);
                albedo = lerp(albedo,dot(albedo,float3(.30,.59,.11))*float3(1.02,1,.95),.72*litter.stone)*litter.tone;
                gloss = lerp(gloss,.30,litter.stone*(1-pool));

                // Match the moving sea height on the rock itself. A dark wet
                // band above it is broken by a narrow rim of aerated seawater.
                float foam = 0;
                if (abs(local.y)<3.8 && dist<134)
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
                float film = saturate(max(gloss,_RainAmount*(.57-.30*blanket)));
                float f0 = lerp(.041,.021,film);
                float fresnel = F_Schlick(f0,saturate(dot(n,v)));
                float3 daylight = GroundLight();
                float3 skyColor = lerp(daylight*float3(.017,.026,.043), StormReflection(reflection,1-gloss), sky);
                // Sheltering under the fuselage removes most of the reflected skylight.
                float covered = (1-smoothstep(1.4,2.8,abs(p.x))) * (1-smoothstep(5,7,abs(p.z))) * smoothstep(-5,-1,p.y);
                // Light scatters off suspended salt spray at grazing angles.
                float sheen = smoothstep(.05,.20,reflection.y) * (1-smoothstep(.35,.80,reflection.y));
                skyColor += daylight*float3(.18,.24,.31)*sheen*(.32+.76*cavities);
                float3 color = (skyColor*fresnel*(.48+.44*gloss)*(1-.65*blanket*(1-pool)) + albedo*daylight*float3(.36,.46,.62))
                             * (.38 + shade*.62) * (1-.88*covered);
                color += wake*float3(.065,.14,.31)*(.34+.66*pool)*(cavities+.23);
                float3 worldNormal = TransformObjectToWorldNormal(n);
                float smoothness = lerp(.18,.66,film);
                DielectricSurface surface = Dielectric(worldNormal,view,smoothness,f0);
                color *= ao.indirectAmbientOcclusion*tread.sky;
                sun.shadowAttenuation *= tread.sun*litter.shade;
                color *= .5+.5*litter.shade;
                color += SurfaceLight(sun,surface,worldNormal,view,albedo,0)*ao.directAmbientOcclusion;

                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = p;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,p,half4(1,1,1,1),true);
                        color += SurfaceLight(lamp,surface,worldNormal,view,albedo,0)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif

                // Wind-driven spray collects at the foot of the escarpments.
                float streak = pow(saturate(veins + .28*seam),4);
                color += daylight * cliff * streak * float3(.036,.049,.066) * saturate(n.x);
                // Erosion faces and the ground beneath share one air column.
                // Normal-dependent fog made dark ridges look suspended in haze.
                color = lerp(color, daylight*float3(.37,.46,.52)*(.64+.46*block.r),foam*.83);
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,dist*.71,unity_FogColor.rgb);
                float blend = island > .5 ? smoothstep(9,297,dist) : smoothstep(175,518,dist);
                if (blend > 0)
                {
                    float3 slope = float3(i.normal.x,abs(i.normal.y),i.normal.z);
                    float3 regional = RegionalRock(RegionalPoint(seaUV),local.y,dist/max(1,_ScreenParams.y),seaUV,
                        ground>.5 ? slope : float3(1,0,0));
                    if (island<.5 && ground<.5) regional*=.54;
                    float extinction = dist*_MarineFog.w;
                    float facing = dot(TransformObjectToWorldNormal(normalize(i.normal)),_MainLightPosition.xyz);
                    regional = RegionalLighting(lerp(regional,scar.rgb,scar.a),facing,p);
                    regional = lerp(regional,HazeRadiance(PlanetVector(-v)),1-exp(-min(36,extinction*extinction)));
                    lit = lerp(lit,regional,blend);
                }
                float seaFog = dist*_MarineFog.w;
                float fog = 1-exp(-min(36,seaFog*seaFog*lerp(.5041,1,blend)));
                lit = ExteriorAir(lit,p,dist,fog,blend);
                return half4(lerp(lit,sandColor,island*dune.share),1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "../Shaders/CloudShadow.hlsl"
            #include "SeaState.hlsl"
            #include "Regional.hlsl"
            #include "ShipVolume.hlsl"
            #include "ContactSurface.hlsl"

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 island : TEXCOORD2; // streamed ground, dry below the sea
            };

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR, float2 broken : TEXCOORD2)
            {
                Vertex o;
                o.pos = ContactSurface(position.xyz,weather);
                o.positionCS = TransformWorldToHClip(o.pos);
                o.normal = normal;
                o.island = float2(weather.b,broken.y);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipHull(i.pos);
                float2 xz = TransformWorldToObjectDir(i.pos,false).xz, dx = ddx(xz), dy = ddy(xz);
                [branch] if (i.island.x>.5)
                {
                    ClipContact(xz,TransformWorldToObject(i.pos).y,distance(_WorldSpaceCameraPos,i.pos),i.island.y);
                    // DuneSkin.shader draws this ground on its finer grid.
                    if (_DuneSkin.w>0 && i.island.y<1.5 && all(abs(xz-_DuneSkin.xy)<_DuneSkin.z) && ReadDunes(xz,dx,dy).share>0) discard;
                }
                return half4(PackNormalWSToTexture(TransformObjectToWorldNormal(normalize(i.normal))),0);
            }
            ENDHLSL
        }
    }
}
