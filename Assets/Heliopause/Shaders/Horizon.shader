Shader "Heliopause/Horizon"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            // FXC takes minutes for each variant, its time grows with the square
            // of the size. DXC takes three seconds.
            #pragma use_dxc
            // Weather.MetalSky keeps camera color at slot zero for DXC on Metal.
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _CLOUD_MARCH
            #pragma multi_compile_fragment _ _AIRLESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Observer.hlsl"
            float _SkyCapture, _RimeLight;
            TEXTURE2D(_CloudMarch);

            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float3 v : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v);
                o.dir = v;
                return o;
            }

            #include "TerrainNoise.hlsl"
            #if defined(SHADER_API_METAL)
                #define HORIZON_COMPACT_DUNES
            #endif
            #include "Geology.hlsl"
            #include "CloudBanks.hlsl"
            #include "SnowField.hlsl"
            #include "../Shore/Highland.hlsl"
            #include "FarLand.hlsl"
            #include "Airless.hlsl"
            float4 _TerrainFocus;
            float _GroundRise;
            float4 _GroundObserver;
            float _GroundCoverage, _RiverTreeOn, _RiverActive;
            #include "../Shore/SeaOptics.hlsl"
            #include "../Shore/Relief.hlsl"

            // Share of the charted coast to show. The chart ends on whole cells, so
            // surf drawn up to its edge stops in a straight cut that jumps as the
            // cells follow the observer. Fade within the radius they surely cover.
            float Charted(float2 p)
            {
                return smoothstep(0,110,_GroundCoverage-length(p-_GroundObserver.xz));
            }

            // Work in the same tangent metres as the displaced patch. Derive
            // position from the local ray to retain precision on the far side
            // of the planet, where geocentric floats can be 25 cm apart.
            float3 TangentSea(float3 view, float distanceToSea, float pixel, float depth,
                              float3 minerals, float3 illumination, float shade, float3 position)
            {
                float3 up = cross(_SphereNorth.xyz,_SphereEast.xyz);
                float3 v = float3(dot(view,_SphereEast.xyz),dot(view,up),dot(view,_SphereNorth.xyz));
                float2 p = AirTangent(_WorldSpaceCameraPos).xz-v.xz*distanceToSea;
                float2 coast = Coast(p);
                float charted = Charted(p), fetch = lerp(1,coast.y,charted);
                float3 wave = SeaPackets(p,pixel,depth,distanceToSea,position)*sqrt(saturate(2*fetch));
                SeaSkin skin = WaterFacet(p,wave,pixel,0,fetch);
                float broad = smoothstep(360,2900,distanceToSea);
                float3 ambient = lerp(GroundLight(),illumination,broad);
                float3 sky = WaterSky(skin,reflect(-v,skin.n),ambient,0);
                float3 sun = float3(dot(_SunObserver.xyz,_SphereEast.xyz),dot(_SunObserver.xyz,up),
                                    dot(_SunObserver.xyz,_SphereNorth.xyz));
                float3 light = SolarTint(sun.y,Aerosol(_WorldVariant))*_LocalSun.y*_LocalSun.z
                             *(1-.68*lerp(_LocalSun.w,shade,broad))*lerp(.73,1.66,smoothstep(-.03,.36,sun.y));
                // Where the coast is charted, rows of breakers run up to it.
                float2 q = p+_WaveOffset.zw;
                Lather surf = { .13*(1-smoothstep(.03,.30,depth)), .8, 1 };
                [branch] if (coast.x<44 && charted>0)
                {
                    // Break on the same bed as the displaced water. The
                    // filtered relief used for colour can miss a bank.
                    float bedDepth = -SeaBed(p).x-_SurfDomain.x;
                    Lather rows = Foam(SurfFoam(ShoreWave(p,bedDepth,coast),p,1,-bedDepth),q,sun,pixel);
                    surf.cover = lerp(surf.cover,rows.cover,charted);
                    surf.pile = lerp(surf.pile,rows.pile,charted);
                    surf.lit = lerp(surf.lit,rows.lit,charted);
                }
                float column = max(0,depth+wave.x);
                float3 clear = exp(-SeaExtinction(surf.cover)*column*BentPath(v.y));
                WaterLook look = WaterRadiance(skin,v,sun,light,ambient,minerals,sky,clear,Over(surf,Whitecap(skin,0)),0);
                return look.light+look.through*SeaFloor(q,column,sun,light,ambient,0,SeaExtinction(0),pixel);
            }


            // The spot of the globe that fills this one's place in the frame of the
            // regional terrain. From orbit the whole sphere is in view as it is.
            float3 Arrival(float3 p, float height, float world)
            {
                float globe = smoothstep(6000,60000,height);
                if (globe>=1 || world!=_WorldVariant || _PlanetDeparture.w>0) return p;
                float3 d = p-_SphereOrigin.xyz;
                return lerp(ArcPoint(float2(dot(d,_SphereEast.xyz),dot(d,_SphereNorth.xyz))),p,globe);
            }
            #include "AirlessSky.hlsl"

            float MarineHaze(float reach)
            {
                float extinction = reach*_MarineFog.w;
                return 1-exp(-min(36,extinction*extinction));
            }

            // Afar is the shade of the clouds here as it is seen from high up.
            float3 SurfaceColor(float3 p, float3 normal, float3 view, float distanceToSea, float height, float world, float afar)
            {
                float3 q = Domain(Arrival(p,height,world),world);
                float mass = Continent(q);
                // Account for foreshortening along the limb. Keep the cap
                // small enough to retain elongated bays at an oblique angle.
                float incidence = saturate(dot(normal,view));
                float footprint = distanceToSea / max(1,_ScaledScreenParams.y) * rsqrt(max(.14,incidence));
                float3 east = ddx(p), north = ddy(p);
                float span = sqrt(max(dot(east,east),dot(north,north)));
                float2 spanX = float2(dot(east,_SphereEast.xyz),dot(east,_SphereNorth.xyz));
                float2 spanY = float2(dot(north,_SphereEast.xyz),dot(north,_SphereNorth.xyz));
                footprint = clamp(span,.74*footprint,2.5*footprint);
                // The regional mesh displaces vertices along the local normal.
                // A sea-level projection instead moves a 100 m ridge sideways
                // by 173 m at a 30 degree approach. Trace back up the sightline
                // to its broad relief, then resolve fine erosion at the new site.
                // Filter the first sample to keep scree from folding the image.
                bool highland = Highland(world);
                // FarGround samples the datum. Ease the ranges back onto it
                // before a single ridge can appear at both projected positions.
                float fade = highland ? max(_FarShare,smoothstep(40,80,footprint)) : smoothstep(23000,64000,distanceToSea);
                float reliefWeight = smoothstep(.08,.35,incidence)*smoothstep(280,1150,distanceToSea)*(1-fade);
                float3 district = 0;
                Upland upland = (Upland)0;
                float ground = 0;
                bool resolve = true;
                [branch] if (reliefWeight>0)
                {
                    ground = Land(normal,q,mass,world,max(48,footprint),district,upland)+.13;
                    // Beyond the prefilter width, submerged terrain has no
                    // parallax shift. Keep this exact sample and its district.
                    resolve = footprint<48 || ground>0;
                    float offset = max(0,ground)*reliefWeight/max(.23,incidence);
                    float3 shift = (view-normal*incidence)*offset;
                    p += shift;
                    q = Domain(Arrival(p,height,world),world);
                    if (highland) normal = normalize(p+float3(0,Radius,0));
                }
                [branch] if (resolve) ground = Land(normal,q,mass,world,footprint,district,upland)+.13;
                float3 basinPoint = RotateBand(q);
                float strata = Field(basinPoint*.00027);
                float detail = strata;
                [branch] if (distanceToSea>6000)
                    detail = lerp(strata,Field(RotateBand(basinPoint)*.000037+strata*.22),
                        smoothstep(6000,60000,distanceToSea));
                float surf = 1-smoothstep(0,7,abs(ground));
                float nearSea = 1-smoothstep(1700,10500,distanceToSea);
                float shallow = smoothstep(-26,1,ground)*(.19+.81*nearSea);
                float3 water = lerp(float3(.006,.020,.041),float3(.018,.077,.097),shallow);
                water = lerp(water,lerp(float3(.004,.055,.050),float3(.024,.199,.147),shallow),Biome(world));
                float3 minerals = _SeaMineral[(int)world].rgb;
                float shelfTone = .5;
                [branch] if (footprint<1400)
                    shelfTone = lerp(Field(RotateBand(basinPoint)*.00061+.33*strata),.5,smoothstep(350,1400,footprint));
                water *= (.75+.31*detail+.31*shelfTone)*minerals;
                // Once individual crests are unresolved only broad variations
                // in surface roughness and sediment colour remain visible.
                float plume = .5;
                [branch] if (footprint<345)
                    plume = lerp(Field(basinPoint*.0026+.69*shelfTone),.5,smoothstep(65,345,footprint));
                float silt = saturate(.44+plume-.47*shelfTone);
                water += shallow*nearSea*silt*lerp(float3(.004,.022,.027),float3(.016,.047,.024),Biome(world));
                float3 axis = SolarDirection(world);
                float elevation = dot(normal,axis);
                float illumination = Insolation(normal,world);
                float3 tint = SolarTint(elevation,Aerosol(world));
                float alignment = saturate(dot(reflect(-view,normal),axis));
                float width = .021+.037*shelfTone+.017*plume;
                float glint = width/(width+1-alignment);
                water += tint*glint*glint*(.009/width)*smoothstep(.008,.13,elevation)
                      * saturate(illumination);
                float skyReflection = pow(1-incidence,4)*nearSea;
                water = lerp(water,_MarineFog.rgb,.49*skyReflection);
                // Retain the same material, surface normal and irradiance as
                // the outer mesh. Only unresolved slopes use relief shading.
                float distant = smoothstep(5150,17200,distanceToSea);
                // Keep quad derivatives outside the coastline branch. Open
                // water never samples the stone, forest or thermal fields.
                float2 rise = float2(ddx(ground),ddy(ground));
                float3 dX = ddx(p)+normal*rise.x;
                float3 dY = ddy(p)+normal*rise.y;
                float3 raised = SafeNormalize(cross(dX,dY));
                raised = dot(raised,normal)<0 ? -raised : raised;
                float shoreWidth = lerp(.28,1.6,smoothstep(.9,12,footprint));
                // A pixel straddling a steep coastal ridge sees both land and
                // water. Integrate that coverage before the ridge disappears.
                shoreWidth = max(shoreWidth,min(28,.72*length(rise))*smoothstep(8,54,footprint));
                float land = smoothstep(-shoreWidth,shoreWidth,ground);
                // Four pixels cannot hold the lip of a terrace. Its light would
                // spark along the edge at every step, so take it from the survey.
                float known = (1-smoothstep(4500,5500,height))*(world==_WorldVariant && _PlanetDeparture.w<=0);
                [branch] if (highland) raised = HighlandNormal(normal,upland);
                else if (known*land>0 && distanceToSea<20000)
                {
                    float3 d = p-_SphereOrigin.xyz;
                    float2 xz = float2(dot(d,_SphereEast.xyz),dot(d,_SphereNorth.xyz));
                    float4 up = ReliefNormal(xz,xz,spanX,spanY);
                    raised = normalize(lerp(raised,PlanetVector(up.xyz),known*up.w));
                }
                float facing = dot(raised,axis);
                float3 rock = 0;
                [branch] if (land>0)
                {
                    float slope = saturate(dot(normal,raised));
                    [branch] if (highland) rock = HighlandDisc(normal,q,upland,footprint);
                    else
                    {
                        float ridge = .5;
                        [branch] if (distant<1) ridge=Field(q*.0151);
                        float outcrop = .52+.35*detail+.29*abs(ridge-.5)*lerp(1,nearSea,distant);
                        rock = RegionalPalette(q,TerrainPalette(mass,ground,detail,world),ground,world,district);
                        rock = Bedrock((Arrival(p,height,world)-_SphereOrigin.xyz)*_TerrainDomain[(int)world].w,rock,ground,footprint)*outcrop;
                        float rift = Field(RotateBand(basinPoint)*.00051+detail*.41);
                        float relief = strata;
                        [branch] if (distanceToSea<54000)
                            relief = lerp(Field(basinPoint*.00097),strata,smoothstep(6000,54000,distanceToSea));
                        relief -= .5;
                        float hills = clamp((facing-elevation)*(1.5+smoothstep(26,225,footprint)*5),-.37,.38);
                        rock *= lerp(1,(.88+.23*rift+.13*abs(rift*2-1))*(.94+relief*(.32+.56*nearSea)+hills),distant);
                        // An unresolved stand still colours the low, sheltered soil.
                        // Integrate the same crown density used at the mesh boundary.
                        float habitat = smoothstep(.40,.60,ground)*(1-smoothstep(44,49,ground))
                            *smoothstep(.92,.95,slope)*(1-smoothstep(11,120,footprint));
                        float wet = .45*WeatherDomain(world).w+.31*shelfTone+.24*plume-.28*abs(normal.x);
                        float grove = smoothstep(.29,.63,wet)*(1-smoothstep(.59,.83,rift));
                        float3 leaves = world>2.5 ? float3(.28,.36,.39) : lerp(float3(.053,.122,.084),float3(.43,.094,.032),Biome(world));
                        if (ground>.1 && footprint<450)
                        {
                            float3 climate = Climate(q,world);
                            float4 region = BiomeWeights(q,ground,footprint,climate,world);
                            float3 bands = ThermalBands(q,ground,world,climate), hold = PlantHold(bands.z,normal,world,0);
                            float coverage = smoothstep(.1,1.3,ground)*smoothstep(.61,.96,slope)*(1-smoothstep(160,450,footprint));
                            rock = lerp(rock,BiomeTint(region,world,bands.xy,hold)*(.58+.71*detail),.76*coverage);
                            rock = lerp(rock,leaves,.26*habitat*grove*ForestDensity(region,bands.xy,hold));
                        }
                        rock = lerp(rock,float3(.64,.75,.82),smoothstep(.72,.93,ClimateLatitude(normal,world)+relief*.11)*(1-Biome(world)));
                    }
                    float3 upright = normalize(float3(0,1e-4,0)+float3(dot(raised,_SphereEast.xyz),max(.2,dot(raised,normal)),dot(raised,_SphereNorth.xyz)));
                    bool here = world==_WorldVariant && distanceToSea<20000;
                    rock = SnowOver(rock,SnowDrift(ReadSnow(normal,world),ground,here ? upright : float3(0,1,0)),SnowWarmer(q,ground,here ? upright : float3(0,1,0),
                        1-smoothstep(.61,.96,slope),0,footprint,here ? SnowSun(world) : float3(0,1,0)),slope,strata);
                }
                float3 color = lerp(water,rock,land);
                color += float3(.014,.026,.034)*surf*(.32+.44*plume)*nearSea;
                // Shadows move across islands with the clouds that cast them.
                float shade = 0;
                if (_CloudLee.w>0 && elevation>-.02 && world==_CloudCentre.w)
                {
                    float high = smoothstep(2000,9000,distanceToSea);
                    shade = afar*high;
                    [branch] if (high<1) shade += CloudShade(CloudLight(p,max(0,ground)).r)*(1-high);
                }
                float direct = smoothstep(-.02,.13,elevation)*saturate(.32+1.20*elevation);
                float3 bounce = SkyIllumination(elevation)*(.36+.21*saturate(elevation));
                float3 incident = bounce+tint*direct*illumination*(.70-.55*shade);
                incident += float3(.013,.018,.032);
                float3 lighting = lerp(GroundLight(),incident,smoothstep(260,1350,distanceToSea));
                float3 local = TerrainLight(facing,(1-.68*shade)/(1-.68*_LocalSun.w));
                [branch] if (highland)
                {
                    float3 slopes = HighlandRadiance(upland,bounce,tint*illumination*(.70-.55*shade),elevation,facing,Aerosol(world));
                    color *= lerp(lighting,slopes,land);
                }
                else color *= lerp(lighting,local,land*(1-distant));
                // Weather keeps the spectrum available to 6.5 km. The
                // independent slant cutoff also covers grazing surface views.
                float weight = (1-smoothstep(2700,6400,height))*(1-smoothstep(4900,15700,distanceToSea));
                float3 ray = view*distanceToSea;
                float pixel = max(length(ddx(ray)),length(ddy(ray)));
                weight *= (1-smoothstep(5,16,pixel))*(1-land);
                [branch] if (weight>0 && _Swell[0].w>0 && world==_WorldVariant)
                    color = lerp(color,TangentSea(view,distanceToSea,pixel,-ground,minerals,incident,shade,Arrival(p,height,world)),weight);
                // Beyond the displaced sea, carry the mean colour of the wash
                // on the same survey as the beach. Depth divided by grade gives
                // metres offshore. Limit the reach across nearly level flats.
                [branch] if (highland && world==_WorldVariant && ground<0 && ground>-6 && distanceToSea<3200)
                {
                    float grade = clamp(length(upland.slope),.055,.30);
                    float offshore = -ground/grade;
                    float bank = smoothstep(115,240,distanceToSea)*(1-smoothstep(1400,3200,distanceToSea))
                               *(1-smoothstep(4,6,-ground))*(1-smoothstep(7,16,footprint));
                    float wash = Field(RotateBand(q)*.058);
                    float shelf = bank*(1-smoothstep(3,18+15*wash,offshore));
                    color = lerp(color,color*.68+lighting*float3(.085,.225,.205),shelf);
                    // Filter the broken rim over the height spanned by a pixel.
                    float blur = min(4,length(rise)/grade);
                    float rim = 1-smoothstep(.6,2.3+2*wash+blur,offshore);
                    float foam = rim*smoothstep(.29,.63,wash)*bank*3/(3+blur);
                    color = lerp(color,lighting*float3(.84,.91,.89),.9*foam);
                }
                [branch] if (_WorldClimate[(int)world].x-ThermalPolar*ClimateLatitude(normal,world)*ClimateLatitude(normal,world)<.75)
                {
                    float leads = lerp(smoothstep(.22,.36,Field(q*.0125)),.94,smoothstep(12,70,footprint));
                    float3 lit = lerp(lighting,TerrainLight(elevation,(1-.68*shade)/(1-.68*_LocalSun.w)),1-distant);
                    color = lerp(color,IceTint*(.88+.24*detail)*lit,SeaIce(world,ClimateLatitude(normal,world),LandWarmth(q,Climate(q,world),footprint))*leads*(1-land));
                }
                return color;
            }


            // The photosphere is resolved at its physical angular size.
            // Chord distance keeps the limb stable near the centre of the disc.
            float3 Starlight(float3 ray, float air, float dust)
            {
                float radius = _SunObserver.w;
                // Direct light already draws this highlight. A second copy in
                // the reflection cube would sparkle across every rough panel.
                if (_SkyCapture>.5 || radius<=0 || dot(ray,_SunObserver.xyz)<=0) return 0;
                float3 radial = cross(ray,_SunObserver.xyz);
                float r = length(radial)/radius;
                if (r>42) return 0;
                float edge = clamp(.67/(radius*max(1,_ScreenParams.y)),.00026,.66);
                float mask = 1-smoothstep(1-edge,1+edge,r);
                float mu = sqrt(saturate(1-r*r));
                float3 chromosphere = float3(1,.38,.105);
                float3 photosphere = lerp(float3(1,.70,.39),float3(1,.96,.88),mu);
                float resolved = smoothstep(.014,.132,radius);
                if (resolved>0 && r<1.33)
                {
                    float3 surface = (dot(ray,_SunObserver.xyz)*ray-_SunObserver.xyz)/radius-ray*mu;
                    float3 flow = RotateBand(surface)*.73+float3(.003,.002,-.004)*_Time.y;
                    float4 convection = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,flow,0);
                    float4 fine = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                        RotateBand(flow)*4.63+.032*convection.arg,0);
                    float gas = saturate(.56*convection.g+.28*fine.g+.16*fine.r);
                    float3 cells = lerp(float3(.49,.13,.035),float3(1.18,1.05,.77),smoothstep(.23,.74,gas));
                    photosphere *= lerp(float3(1,1,1),cells,resolved);
                    chromosphere *= lerp(1,.56+gas,resolved);
                }
                float limb = exp2(-abs(r-1)*14);
                float3 corona = chromosphere*(.47*limb+.35*exp2(-1.71*r));
                corona += float3(1,.80,.55)*(.57/(1+1.68*r*r)+.016*exp2(-.17*r));
                // The wider halo is scattered light. Rain and cloud water
                // extinguish the direct beam before the volumetric pass.
                float extinction = 1-air*.88*_LocalSun.w;
                float3 beam = lerp(float3(1,1,1),SolarTint(_LocalSun.x,dust),air);
                corona *= 1-.84*resolved*mask;
                float3 core = mask*photosphere*lerp(420+480*mu,3+2*mu,resolved);
                return (core+corona*(1+air*1.38))*beam*extinction;
            }

            float3 Stars(float3 direction)
            {
                float3 lattice = direction*389;
                float3 delta = frac(lattice)-.5;
                // Keep the bright points and give dimmer cells a narrower core.
                // Both follow the same sky direction through ascent.
                float rank = Field(floor(lattice));
                float falloff = exp2(-24*dot(delta,delta));
                float bright = .61*smoothstep(.994,.99999,rank);
                float faint = .085*smoothstep(.92,.994,rank)*falloff;
                float light = max(bright,faint)*falloff;
                float dust = .0011*exp2(-32*abs(dot(direction,float3(.478,.748,-.462))));
                return float3(.0003,.0006,.0013) + light + dust;
            }

            float3 Limb(float world)
            {
                return lerp(float3(.15,.42,.82),float3(.94,.48,.17),Aerosol(world));
            }

            // A grazing column through an exponential atmosphere. At the
            // tangent the two sides meet at unit optical weight. Above it
            // molecules persist beyond the much thinner warm aerosol layer.
            float3 OrbitalAir(float3 behind, float3 ray, float3 normal, float cosine,
                              float altitude, float world)
            {
                float dust = Aerosol(world);
                float3 axis = SolarDirection(world);
                float sunY = dot(normal,axis);
                float power = saturate(Insolation(normal,world));
                float sunward = saturate(dot(ray,axis));
                float forward = .045/(.045+1-sunward);
                float air = RemainingAir(altitude,dust);
                // Keep a blue column over Vesper's coast even looking well
                // below the limb. At the tangent both curves still meet at 1.
                float slant = rsqrt(1+(world==0 ? 14.0 : 175.0)*cosine*cosine);
                float low = exp2(-altitude/1720)*slant;
                float high = saturate(altitude/40000);
                float day = smoothstep(-.14,.12,sunY+.09*high);
                float dusk = exp2(-abs(sunY+.038+.09*high)*21);
                float3 blue = lerp(float3(.056,.238,.72),float3(.57,.223,.092),dust);
                float3 pearl = lerp(float3(.59,.86,.99),float3(.98,.69,.43),dust);
                float3 scatter = lerp(blue,pearl,low)*day*(.65+.27*slant);
                scatter += float3(1,.315,.084)*dusk*(.34+.51*low);
                scatter += SolarTint(sunY,dust)*day*(forward*forward)*(.17+.85*low);
                scatter *= .09+.91*power;
                return lerp(behind,scatter+float3(.001,.002,.005),air*slant);
            }

            // Intersect the actual sphere at the same tangent bearing as the
            // navigation reticle. Its angular radius is sin(radius)/unit distance.
            struct Disc { float3 n; float z, radial, edge, footprint; };

            bool Meet(float3 ray, float4 disc, float pixel, out Disc o)
            {
                o = (Disc)0;
                float cosine = dot(ray,disc.xyz);
                if (disc.w<=0 || cosine<=0) return false;
                o.radial = length(cross(ray,disc.xyz))/disc.w;
                o.edge = min(.35,pixel/disc.w);
                if (o.radial > 1.125+o.edge) return false;
                o.z = sqrt(saturate(1-o.radial*o.radial));
                // All worlds use Orbit.PlanetFrame. The same coastline stays
                // under the ship as its tangent frame changes at insertion.
                o.n = PlanetVector(normalize((cosine*ray-disc.xyz)/disc.w-ray*o.z));
                o.footprint = Radius/disc.w*pixel;
                return true;
            }

            float4 Planet(float3 lit, Disc disc, float3 direction, float world, float sharp)
            {
                float mask = 1-smoothstep(1-disc.edge,1+disc.edge,disc.radial);
                float altitude = max(0,disc.radial-1)*Radius;
                // When a pixel spans several scale heights, cover the surface
                // and its thin air together. Keep resolved orbital scattering.
                float thin = sharp*smoothstep(5500,22000,disc.footprint);
                float coverage = lerp(1,mask,thin);
                float3 atmosphere = OrbitalAir(lit*(mask/max(coverage,1e-6)),direction,disc.n,disc.z,altitude,world);
                atmosphere *= coverage;
                [branch] if (world==3 && _RimeLight>0)
                {
                    // Refracted light reaches the ice nearest the shadow edge first.
                    float3 axis = SolarDirection(world);
                    float edge = length(cross(_Transit[3].xyz-disc.n,axis))/_WorldShape[3].w;
                    float facing = saturate(dot(disc.n,axis));
                    float shadow = 1-saturate(Insolation(disc.n,world)/max(.001,_Sun[3].w));
                    float3 copper = lerp(float3(.56,.054,.018),float3(1,.245,.070),saturate(edge));
                    float reflected = .051*facing + 1.7*dot(atmosphere,float3(.21,.72,.07));
                    atmosphere = lerp(atmosphere,copper*reflected,_RimeLight*shadow*mask);
                }
                return float4(atmosphere,lerp(max(mask,exp2(-altitude/4700)),mask,thin));
            }

            float3 Atmosphere(float3 direction, float horizon, float world, float solarY, float vacuum)
            {
                float dust = Aerosol(world);
                float3 upper = lerp(float3(.023,.087,.23),float3(.156,.142,.104),dust);
                upper *= SkyIllumination(solarY);
                if (vacuum>0) upper = lerp(upper,Stars(direction),vacuum);
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),dust);
                haze = lerp(haze,Limb(world)*.78,vacuum)*SkyIllumination(solarY);
                float cosine = saturate(dot(direction,_SunObserver.xyz));
                float aureole = pow(cosine,40)*smoothstep(-.178,.05,solarY);
                return lerp(upper,haze,exp2(-horizon*lerp(4,58,vacuum))*(1-vacuum)) +
                    SolarTint(solarY,dust)*aureole*(1-vacuum)*.48;
            }

            // Bloom reads an undefined pixel as its brightest, and the sky cube
            // carries it to every hull panel. Keep a bad value where it began.
            half4 Settled(float3 light)
            {
                return half4(AnyIsNaN(light) || AnyIsInf(light) ? 0 : light,1);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Observer eye = Observe(input.dir);
                float3 ray = eye.ray, direction = eye.direction, origin = eye.origin;
                float rayY = eye.rayY, height = eye.height, world = eye.world, detail = eye.detail;

                // Distant discs are sorted by distance on the CPU. A single
                // loop keeps one copy of the far shaders on Metal. It takes the
                // world under the eye last, for all of it that is far away.
                float4 companion = 0;
                float4 satellite = 0;
                float4 discs = 0;
                float d = eye.ground;
                float4 cloud = float4(0,0,0,1);
                float pixel = 2/(abs(UNITY_MATRIX_P._m11)*_ScreenParams.y);
                // Farther out no slope is resolved and the mean of the ground takes
                // over, for every world and up to any distance.
                float3 outer = 0, under = origin+direction*max(0,d), upright = (under+float3(0,Radius,0))/Radius;
                float afar = d>0 ? max(_FarShare,smoothstep(80,130,d*pixel*rsqrt(max(.14,-dot(upright,direction))))) : 0, veil = 0;
                [branch] if (d>2000 && _FarShare<1 && _CloudLee.w>0 && world==_CloudCentre.w)
                    veil = GroundShade(under)*(1-_FarShare);
                static const float Plain = .00079; // of a view of 60 degrees on 1466 lines
                float own = Radius;
                [loop]
                for (int i=0; i<WORLDS; ++i)
                {
                    int id = (int)_DiscOrder[i];
                    bool home = i==WORLDS-1, ground = true, sky = true;
                    // A solid primary occludes every companion.
                    if (!home && detail>=1 && d>0) continue;
                    Radius = home && detail>=1 ? own : _WorldShape[id].x;
                    float3 n, p, top, above;
                    float see, scale;
                    Disc disc = (Disc)0;
                    if (home && detail>=1)
                    {
                        #if _AIRLESS
                            continue; // AirlessView draws it, down to the last crater.
                        #endif
                        id = (int)world;
                        // The clouds are met where most of them stand.
                        float t = _FarShare>0 ? Intersection(rayY,height,2400) : -1;
                        sky = t>0;
                        above = origin+direction*t;
                        top = normalize(above+float3(0,Radius,0));
                        above -= top*2400;
                        p = Arrival(under,height,world);
                        n = upright;
                        see = max(0,sky ? t : d)*pixel;
                        scale = max(0,sky ? t : d)*Plain;
                        ground = afar>0;
                    }
                    else
                    {
                        if (!Meet(ray,home ? _PlanetDeparture : _WorldDiscs[id],pixel,disc)) continue;
                        n = top = disc.n;
                        p = above = (n-float3(0,1,0))*Radius;
                        see = disc.footprint;
                        scale = Radius*(rcp((home ? _PlanetDeparture : _WorldDiscs[id]).w)-disc.z)*Plain;
                    }
                    // One pixel of coverage for a distant limb on a Vesper night.
                    float sharp = !home && world==0 ? smoothstep(.061,.31,-_LocalSun.x)*(1-smoothstep(10500,39000,height)) : 0;
                    disc.edge *= 1-.5*sharp;
                    float4 body;
                    [branch] if (_WorldShape[id].y<.5)
                    {
                        float cover = 1-smoothstep(1-disc.edge,1+disc.edge,disc.radial);
                        float3 bare = cover>0 ? AirlessGlobe(n,-direction,id,see,SolarDirection(id),Insolation(n,id)) : 0;
                        body = float4(bare*cover,cover);
                    }
                    else
                    {
                        float3 lit = 0;
                        float4 heaps = float4(0,0,0,1);
                        [branch] if (ground) lit = FarGround(p,n,-direction,id,see*rsqrt(max(.14,-dot(n,direction))),home ? veil : 0);
                        [branch] if (sky) heaps = FarClouds(top,above,direction,id,see,scale);
                        if (home) { outer = lit; if (disc.radial<1) cloud = heaps; }
                        if (home && detail>=1) continue;
                        body = Planet(lit*heaps.a+heaps.rgb,disc,direction,id,sharp);
                    }
                    #if !_AIRLESS
                        // Roll off bright reflections below the film bloom knee.
                        // Scale all channels together and keep partial coverage.
                        float peak = Max3(body.r,body.g,body.b);
                        float excess = max(0,peak-.6*body.a);
                        body.rgb *= 1-sharp*excess*excess/max(1e-8,peak*(excess+.25*body.a));
                        // By day the lit air lies in front of another world.
                        if (detail>=1) { satellite = body + satellite*(1-body.a); body = 0; }
                    #endif
                    discs = body + discs*(1-body.a);
                    if (!home) companion = discs;
                }
                Radius = own;
                float3 distant = 0;
                if (detail<1)
                {
                    distant = discs.rgb + (Stars(direction)+Starlight(direction,0,0))*(1-discs.a);
                    if (detail<=0) return Settled(distant);
                }
                #if _AIRLESS
                    float3 space = detail<1 ? distant :
                        discs.rgb+(Stars(direction)+Starlight(direction,0,0))*(1-discs.a);
                    return half4(lerp(distant,AirlessView(eye,space),detail),1);
                #endif

                // Scale limb scattering with projected radius. Using raw
                // elevation here floods a receding disc with horizon haze.
                float cosLimb = sqrt(height*(height+2*Radius))/(Radius+height);
                float range = 1+height/Radius;
                float horizon = (rayY+cosLimb)*max(1,cosLimb*range*range);
                float3 eyeNormal = normalize(origin+float3(0,Radius,0));
                float3 axis = SolarDirection(world);
                float solarY = dot(eyeNormal,axis);
                float orbital = smoothstep(10500,39000,height);
                float vacuum = max(_Flight,orbital);
                float3 surfaceNormal = eyeNormal;
                float3 color;
                if (d>0)
                {
                    surfaceNormal = upright;
                    // From orbit no part of the ground is near. Its slopes come from
                    // the pixels beside each, so all four of a block go one way.
                    color = outer;
                    [branch] if (afar-fwidth(afar)<1) color = lerp(SurfaceColor(under,surfaceNormal,-direction,d,height,world,veil),outer,afar);
                    // An invalid grazing sample would survive even a fully opaque
                    // cloud (NaN times zero) and Settled would black out the ray.
                    float3 mist = HazeRadiance(direction);
                    if (AnyIsNaN(color) || AnyIsInf(color)) color = mist;
                    color = lerp(color,mist,
                        1-(1-MarineHaze(d))*(1-AirHaze(d,dot(direction,surfaceNormal),height)));
                }
                else color = Atmosphere(direction,max(0,horizon),world,solarY,vacuum);

                float clear = smoothstep(360,2120,height);
                float marineWeight = (1-clear)*smoothstep(-.028,0,horizon);
                // From shore even the next few crests fall within the angular
                // width of the limb. Keep their distance haze above and bring
                // in the sky blend only as the sea approaches the tangent.
                float tangentDistance = cosLimb*(Radius+height);
                if (d>0) marineWeight *= smoothstep(0,max(.001,tangentDistance),d);
                float3 marine = HazeRadiance(direction);
                if (marineWeight>0 && horizon>0)
                    marine = lerp(marine,MarineSky(ray,0),smoothstep(0,.13,horizon));

                // Scatter at the distant limb first. Nearby clouds should pass
                // continuously across it, including while the camera is inside one.
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),Aerosol(world));
                // Evaluate the solar altitude at the far tangent point. This
                // gives the limb a twilight arc even if the ship is in darkness.
                float3 tangentNormal = normalize(eyeNormal-min(0,rayY)*direction*.9999);
                float terminator = dot(tangentNormal,axis);
                float twilight = exp2(-abs(terminator+.025)*19);
                float3 rim = Limb(world)*SkyIllumination(terminator);
                rim += float3(1,.23,.039)*twilight*(.33+.55*_Flight);
                haze = lerp(haze*SkyIllumination(terminator),rim*.78,_Flight);
                // At the tangent point the two weights sum to one. A second
                // independent lerp would expose the hard edge of the planet
                // through the mist halfway up to the cloud base.
                float rimWeight = clear*exp2(-abs(horizon)*(lerp(10,30,vacuum)+310*orbital));
                color = color*(1-marineWeight-rimWeight)+marine*marineWeight+haze*rimWeight;
                float3 star = 0;
                if (d<=0)
                {
                    float openSky = smoothstep(.02,.39,rayY)*(1-.70*_LocalSun.w);
                    float dark = smoothstep(.061,.31,-solarY);
                    float obscured = smoothstep(.09,.24,solarY)*(1-_LocalSun.z);
                    color *= 1-(1-vacuum)*.77*obscured;
                    color += Stars(direction)*openSky*dark*(1-vacuum)*.62;
                    star = Starlight(direction,1-vacuum,Aerosol(world));
                    float night = max(dark,obscured), visibility = lerp(openSky*(.31+.41*night),1,vacuum);
                    // By day the lit air stands before the whole disc. The world adds
                    // its light to that, and its dark side is as bright as the sky.
                    float hidden = lerp(openSky*.72*night,1,vacuum);
                    color = color*(1-companion.a*hidden)+companion.rgb*visibility;
                    star *= lerp(1-(1-vacuum)*companion.a,1-companion.a,visibility);
                    // Daylight lies in front of a world and adds to it, so its
                    // dark limb takes the colour of the sky. Air reddens it
                    // on the long path near the horizon.
                    float3 clearing = lerp(exp2(-float3(.016,.036,.082)/max(.035,rayY+.045))*(1-.6*smoothstep(.4,.85,_CloudLayer.z)),1,vacuum);
                    color = color*(1-satellite.a*max(vacuum,dark*.9))+satellite.rgb*clearing;
                    star *= 1-satellite.a;

                    // Vesper's airglow lies behind the clouds. The long path
                    // through haze at the very limb hides the bottom of the band.
                    if (world==0)
                    {
                        float band = smoothstep(0,.08,horizon)*(1-smoothstep(.08,.26,horizon));
                        float fair = 1-smoothstep(.12,.76,_CloudLayer.z);
                        color += float3(0,.068,.048)*band*dark*fair*(1-vacuum);
                    }
                }
                [branch] if (_FarShare<1)
                {
                    #if _CLOUD_MARCH
                        float4 near = SAMPLE_TEXTURE2D_LOD(_CloudMarch,sampler_LinearClamp,input.pos.xy/_ScaledScreenParams.xy,0);
                    #else
                        // A reflection only needs the masses and their light.
                        float far;
                        float4 near = CloudRay(origin,direction,rayY,height,d,world,.5,2/_ScreenParams.y,48,3,far);
                    #endif
                    cloud = lerp(near,cloud,_FarShare);
                }
                // The disc outshines the sky a thousandfold, so the few percent
                // that blend a cloud softly would still print a hard sun on it.
                color = color*cloud.a+cloud.rgb+star*pow(cloud.a,8);
                if (orbital>0 && rayY<0)
                {
                    float altitude = d>0 ? 0 : max(0,(Radius+height)*length(cross(eyeNormal,direction))-Radius);
                    float incidence = d>0 ? saturate(-dot(surfaceNormal,direction)) : 0;
                    float3 local = d>0 ? surfaceNormal : tangentNormal;
                    float3 scattered = OrbitalAir(color,direction,local,incidence,altitude,world);
                    color = lerp(color,scattered,orbital);
                }
                float depth = d>0 ? d : 1600;
                float extinction = depth*_MarineFog.w;
                float fog = (1-exp(-min(36,extinction*extinction)))*smoothstep(0,.13,-horizon);
                if (d>0) color = DesertDust(color,ray,height,d);
                // Fair skies and distant ground already hold their own haze.
                // Counting it again would wash the blue out of the zenith.
                float held = d>0 ? AirHaze(d,rayY,height) : .92*(1-vacuum);
                fog = max(fog,held*(1-smoothstep(.12,.76,_CloudLayer.z)));
                // Steady rain can hide a ridge even without a strong gust.
                // Carry its diffuse light across the sky behind it too, before
                // AirColumn adds the nearby moving sheets. Limit the shallow
                // path to the local shower and let it vanish at cloud base.
                if (world==0 && d<=0 && height<HeapFoot && _FrontRain.x>0)
                {
                    float rain = max(0,_FrontRain.x-.7*_SnowCoat.z);
                    float through = (HeapFoot-height)/max(.25,rayY);
                    float transmission = exp(-.0025*rain*smoothstep(.04,.30,rain)*through);
                    color = lerp(HazeRadiance(direction),color,transmission);
                }
                color = AirColumn(color,origin,direction,rayY,height,depth,fog);
                color = PanFog(color,ray,depth);
                float immersion = smoothstep(.02,.68,-eye.seaDepth);
                float3 brine = float3(.003,.039,.071)*(.28+.72*saturate(ray.y+.42));
                return Settled(lerp(distant,lerp(color,brine,immersion),detail));
            }
            ENDHLSL
        }
    }
}
