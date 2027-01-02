// The ground of Basalt.shader in three forms. The plain one draws everything. With
// GROUND_PAINT it stops before any light and hands over the look for GroundKeep.cs.
// With GROUND_KEPT it lights that look again. A beach is kept dry, and the short
// form lays the water of this moment over it. MARK leaves a pixel to the plain one,
// which _GroundRest draws there and nowhere else. Whatever is new in the light of
// this file and missing under GROUND_KEPT needs a MARK.
            // The plain pass carries ExteriorAir twice, for dunes and rock.
            // Keep the sample loops compact in both forward variants on Metal and Vulkan.
            #if (defined(SHADER_API_METAL) || defined(SHADER_API_VULKAN)) && !defined(GROUND_PAINT)
            #define AIR_SAMPLE_LOOP [loop]
            #endif
            // Keep one copy of the root searches in each Vulkan forward program.
            #if defined(SHADER_API_VULKAN) && !defined(GROUND_PAINT)
            #define ROOT_SAMPLE_LOOP [loop]
            #endif
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "ShoreReflection.hlsl"

            #include "Strand.hlsl"

            #include "../Shaders/CloudShadow.hlsl"
            #include "../Shaders/SurfaceBRDF.hlsl"
            #include "Regional.hlsl"
            #include "ShipVolume.hlsl"
            #include "ContactSurface.hlsl"
            #include "SandPass.hlsl"
            #include "Lens.hlsl"
            #include "Strata.hlsl"
            #include "Outcrop.hlsl"
            // Same repeat, anisotropy and filtering as _BaseMap. Share its sampler to stay within 16.
            float _RiverTreeOn;
            TEXTURE2D(_Height);
            #ifdef GROUND_KEPT
            // It has samplers to spare, and Metal refuses one whose texture is not read.
            SAMPLER(sampler_Height);
            #endif

            TEXTURE2D(_FlowerSites);
            float4 _FlowerWindow, _FlowerRing;
            float2 _SedgeRange;

            float FlowerCover(float2 xz, float dist, float2 dx, float2 dy)
            {
                float2 cell = (xz+_FlowerWindow.xy)*_FlowerWindow.z;
                float span = _FlowerWindow.w;
                if (any(cell<0) || any(cell>=span)) return 0;
                float2 slot = floor(cell)+_FlowerRing.xy;
                slot -= step(span,slot)*span;
                float4 root = LOAD_TEXTURE2D(_FlowerSites,int2(slot));
                if (root.a==0) return 0;
                float horizon = lerp(_FlowerRing.z,_FlowerRing.w,root.b);
                float fade = smoothstep(.75*horizon,horizon,dist)*(1-smoothstep(_FlowerRing.w,_FlowerRing.w+6,dist));
                float2 delta = (frac(cell)-root.xy)/_FlowerWindow.z;
                // A parabolic disc integrates to half its area. Spread a
                // subpixel head over the footprint without adding light.
                float r2 = .0016+.25*(dot(dx,dx)+dot(dy,dy));
                return fade*root.a*(.0072/PI)*saturate(1-dot(delta,delta)/r2)/r2;
            }

            struct Vertex
            {
                SAME_PLACE float4 positionCS : SV_POSITION;
                float4 pos : TEXCOORD0; // World position and downward mesh bias
                float3 normal : TEXCOORD1;
                float4 weather : TEXCOORD2;
                half4 cover : TEXCOORD3;
                half4 cuttings : TEXCOORD7;
                float2 cutColumn : TEXCOORD8;
                float4 ground : TEXCOORD4;
                nointerpolation float4 ore : TEXCOORD5;   // Grade, ore and the folded normal of its bands
                nointerpolation uint near : TEXCOORD6;    // Bodies of ore that can reach this ground
            };

            // The water on a beach. The plain form and the kept one share it.
            // Drops land in spots, which run together where more follow.
            float Spots(Strand tide, float2 xz, float footprint)
            {
                [branch] if (tide.wet<=.01) return 0;
                return smoothstep(-.10,.14,1.15*tide.wet-.06-.55*Grain(xz,2689,.21,footprint).g-.45*Grain(xz.yx,7331,.6,footprint).g);
            }

            float Glaze(Strand tide, float puddle, float soil, float spots, float up)
            {
                return max(max(tide.sheen,puddle),max(.34*tide.damp*soil,.55*spots*tide.wet))*smoothstep(.55,.90,up);
            }

            float Soaked(Strand tide, float mottle, float puddle, float spots)
            {
                return max(max(tide.damp*(.72+.28*mottle),max(tide.sheen,puddle)),max(.9*spots,smoothstep(0,.01,tide.thickness)));
            }

            float WetGloss(float gloss, Strand tide, float blanket, float glaze)
            {
                gloss = lerp(gloss,.30,.7*tide.damp*(1-blanket*.4));
                return max(gloss,.80*glaze+.15*tide.film)*(1-tide.sunk);
            }

            // How much a tidal marsh shines. Water stands in the hollows of the mud and
            // drains from its crowns, from a slope and with height above the sea.
            // Rise and relief are in metres, up is that of the mesh.
            float MudShine(float rise, float relief, float up)
            {
                float dry = saturate(rise/1.2);
                return (1-smoothstep(-.09,.07,relief+lerp(-.02,.12,dry)))
                    *(1-smoothstep(.5,1.5,rise))*smoothstep(.94,.99,up);
            }

            float2 Ripple(float2 wave, float3 local, float3 p, float dist, float wake, float across)
            {
                float2 splash = 0;
                [branch] if (_RainAmount>0 && dist<13)
                    splash = Rings(local.xz*4,_Gust.xz) + Rings(local.zx*5 + 12.3,_Gust.xz);
                return wave*lerp(.065,.18,WindStrength()) + splash * .95 * _RainAmount * (1 - smoothstep(3,13,dist))
                    + wake*(wave*.66 + float2(across*.13,sin(8*p.z + _Time.y*29)*.12));
            }

            float3 Sheet(float3 n, float2 water, Strand tide, float2 xz, float sheet, float footprint)
            {
                float2 ruffle = (Grain(xz+.05*_AirMass.z*float2(.7,.4),7331,.23,footprint).ra-.5)+(Grain(xz.yx,1607,.62,footprint).ra-.5);
                return normalize(lerp(n,float3(.6*water.x-tide.slope.x+.16*ruffle.x,1,.6*water.y-tide.slope.y+.16*ruffle.y),sheet));
            }

            #ifdef GROUND_KEPT
            // block.r of the full shader, for the kept beach.
            float Mottle(float3 local, float footprint)
            {
                float lod = log2(max(1e-6,footprint*48*5/4000));
                float3 uv = float3(3*local.x-4*local.z,4*local.x+3*local.z,local.y*16)/4000;
                float4 mineral = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,uv,max(0,lod));
                float4 band = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,uv.zxy*5+.052*mineral.arg,max(0,lod+2.32));
                return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                    float3(uv.xy*4000,local.y*8)*.0065+.124*band.arr,max(0,lod+4.70)).r;
            }
            #endif

            // Two sets of steep joints. The horizontal frequencies complete whole
            // turns across the 4 km origin wrap. Prefer the set cutting across
            // the face so a nearly parallel joint cannot blacken a whole slab.
            float ShoreSlabs(float3 local, float3 face, float4 split, float2 grit,
                             float footprint, float exposure, inout float3 perturb)
            {
                float2 across = float2(dot(local.xz,float2(.8,.6)),dot(local.xz,float2(-.6,.8)));
                float2 plane = across + local.y*float2(-.32,.23);
                float2 runs = plane*float2(1.75,1.5);
                // Broad kinks follow the mineral grain, chips break the edges.
                runs += .48*(split.ra-.5)+.024*grit;
                float2 gap = abs(frac(runs+.5)-.5)/float2(1.75,1.5);
                float2 alignment = abs(float2(dot(face.xz,float2(.8,.6)),dot(face.xz,float2(-.6,.8))));
                float2 strength = 1-smoothstep(.58,.86,alignment);
                float2 width = .010+.023*split.ag;
                float2 core = strength*(1-smoothstep(.003,width+footprint,gap))*width/(width+footprint);
                float2 lip = strength*(1-smoothstep(.0,width*2.6+footprint,gap));
                float cut = max(core.x,core.y), hollow = max(lip.x,lip.y);

                // Mikkelsen's surface gradient turns the two sides of the recess
                // towards opposite light directions. Only the cavity loses light.
                float depth = .024*cut+.036*hollow;
                float3 dx = ddx(local), dy = ddy(local);
                float3 r1 = cross(dy,face), r2 = cross(face,dx);
                float det = dot(dx,r1);
                perturb += exposure*sign(det)*(ddx(depth)*r1+ddy(depth)*r2)/max(abs(det),1e-9);
                return 1-exposure*(.68*cut+.24*hollow);
            }

            // Every grain is a small mirror, laid down at its own angle.
            void SandMirrors(inout OreSkin crystal, float lamina, float pool, float4 speck, float near, float3 n)
            {
                crystal.shine = max(crystal.shine,.42*lamina*(1-pool)*lerp(.30,step(.80,speck.y),near));
                crystal.metal = lerp(crystal.metal,float3(.62,.56,.78),lamina);
                crystal.resolved = near;
                crystal.facet = normalize(n+1.3*near*(speck.wzx-.5));
            }

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR,
                        float4 ore : TEXCOORD0, float4 cover : TEXCOORD1, float4 ground : TEXCOORD2, float4 broken : TEXCOORD3)
            {
                Vertex o;
                // Separate the heap colour before interpolation at the edge of a fill.
                bool poured = Dug(ground) && ground.w>0;
                o.cuttings = poured ? cover : 0;
                o.cover = poured ? half4(0,0,0,1) : cover;
                o.ground = ground;
                o.cutColumn = broken.xy;
                // Dug ground has no ore channel and would get another one in its place.
                o.ore = Dug(ground) || ore.x < -1 ? 0 : ore;
                o.near = 0;
                float lag = Dug(ground) ? 0 : GroundLag(broken.w);
                position.y += broken.z*lag + RockLift(ore);
                o.pos = ContactVertex(position.xyz,weather,ground);
                float3 world = o.pos.xyz;
                o.positionCS = TransformWorldToHClip(world);
                o.normal = normal-float3(broken.x,0,broken.y)*(lag*normal.y);
                if (weather.b>.5 && o.ore.y<.5 && (Dug(ground) || dot(cover.xyz,1)>0))
                    o.near = OresNear(float3(TransformWorldToObjectDir(world,false).xz,TransformWorldToObject(world).y).xzy,
                        Dug(ground) ? 0 : length(normal.xz)/max(.2,normal.y));
                o.weather = weather;
                return o;
            }

            #include "GroundKept.hlsl"
            // Only the discard differs for marked ground. Share the full shader
            // across both draws so each lighting setup compiles it just once.
            float _GroundRest;
            #ifdef GROUND_PAINT
            #define MARK { Kept mark = (Kept)0; mark.far = -GroundDistance(distance(_WorldSpaceCameraPos,i.pos.xyz),0); return mark; }
            #define LEAVE(x) MARK
            Kept Frag(Vertex i)
            #else
            #define LEAVE(x) return x
            half4 Frag(Vertex i) : SV_Target
            #endif
            {
                #ifdef GROUND_KEPT
                Kept kept = KeptAt(i.positionCS.xy);
                if (kept.far<=0) discard;
                #elif !defined(GROUND_PAINT)
                [branch] if (_GroundRest>0)
                {
                    if (_KeptFar.Load(int3(i.positionCS.xy,0))>0) discard;
                }
                #endif
                float3 p = i.pos.xyz;
                float3 n = normalize(i.normal);
                float3 view = GetWorldSpaceNormalizeViewDir(p);
                float3 v = TransformWorldToObjectDir(view);
                float dist = distance(_WorldSpaceCameraPos, p);
                float2 broken = Broken(i.ground,i.weather);
                // Cut faces carry their own soil and rock. No grass grows there.
                float3 local = TransformWorldToObject(p);
                float2 seaUV = TransformWorldToObjectDir(p,false).xz;
                float2 fixedXZ = seaUV+_WaveOffset.zw;
                float cutShare = CutRim(i.ground,float3(fixedXZ.x,local.y,fixedXZ.y));
                float3 face = TransformWorldToObjectDir(normalize(cross(ddy(p),ddx(p))));
                // Blend the maps by the round normal. By the flat faces of a cut
                // they would change at every edge of the mesh.
                float3 w = n*n;
                if (cutShare>0) CutFacet(n,face,i.ground,i.cover,cutShare,dist);
                float3 cutFace = n;
                w *= w;
                w /= dot(w, float3(1,1,1));

                float island = step(.5,i.weather.b);
                float cliff = 1-smoothstep(.52,.87,n.y);
                // The floating origin moves. Neighbouring cells sample one continuous
                // texture domain, independent of their pooled object transforms.
                if (island>.5)
                {
                    ClipContact(seaUV,local.y+CutDepth(i.ground),dist,broken.y);
                    ClipHull(p);
                    local.xz = fixedXZ;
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
                bool lump = broken.y>1.5;
                if (lump)
                {
                    float3 side = cross(ddy(local),ddx(local));
                    local.xz -= sign(side.xz*dot(side,v))*local.y;
                }
                // Boots displace loose ground. Shade the point where the view
                // ray meets the displaced soil instead of the flat triangle.
                // Shallow water bends the sight of its own bed.
                float footprint = dist*1.25/max(1,_ScreenParams.y);
                float3 sunward = TransformWorldToObjectDir(_MainLightPosition.xyz);
                // Grass already encodes the slope and wind exposure at its
                // roots. Preserve that cover as the surface turns over a lip.
                float ground = saturate(32*dot(i.cover.xyz,float3(1,1,1)));
                Strand tide = (Strand)0;
                tide.thickness = tide.rise = -1;
                // The floor of a hole dug inland is dry, however low, and no wave
                // reaches the wall that a tool has cut or a hull has torn open.
                // A river carries its shore up the valley with it. Count from its
                // own level, or its sand stops dead where the land passes 1.8 m.
                float stage = 0;
                [branch] if (_BiomeLand>.5 && _WorldVariant==0 && local.y>=1.8 && dist<340)
                {
                    SeaBed(seaUV,stage);
                    stage = max(0,stage-_SurfDomain.x);
                }
                bool strand = local.y-stage<1.8 && dist<340 && cutShare<=0 && (broken.y<1.15 || broken.y>1.5) &&
                    !(broken.y>.5 && local.y<-_SurfDomain.x);
                bool rock = i.weather.a<.9;
                #ifdef GROUND_PAINT
                // A cut keeps its material like the surface above it. The tube
                // needs the current view through the roof for its reflections.
                if (lump || (cutShare>0 && _TubeOpening.w>0) || i.ore.y>3.5) MARK
                [branch] if (strand)
                {
                    // Foam and silt gather on rocks.
                    if (rock || ground<1) MARK
                    float2 coast;
                    float swash;
                    tide = StrandBed(seaUV,local.y,smoothstep(.72,.92,n.y),footprint,coast,swash);
                    // The plain shader is brief where the sea paints its own bed.
                    if (dist<105 && tide.rise<-.6-tide.reach) MARK
                    // Kept as if it had never been wet.
                    tide.thickness = -1;
                }
                #else
                // Does this sight line come down through the surface? The waves
                // decide that for someone standing in them.
                float above = TransformWorldToObject(_WorldSpaceCameraPos).y+_SurfDomain.x;
                [branch] if (strand && _DiveOptics.w>0)
                {
                    float3 lens = LensPoint(-view), place = TransformWorldToObjectDir(lens,false);
                    above = LensClearance(float3(place.x,TransformWorldToObject(lens).y+_SurfDomain.x,place.z));
                }
                [branch] if (strand)
                {
                    Stir stir = FindStir(seaUV);
                    float4 wash = SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_LinearClamp,seaUV*_SeaGrid.x+.5,0);
                    stir.foam = max(stir.foam,wash.z*(1-.77*saturate(-2.3*wash.w)));
                    tide = FindStrand(seaUV,local.y,smoothstep(.72,.92,n.y),footprint,stir);
                    // The sea paints its own bed where it is deeper than a hand.
                    // Leave this one for eyes under water, and keep its tone for the
                    // reflection probe and for the gaps between two crests.
                    float2 entry = seaUV+v.xz*(tide.thickness/max(.05,v.y));
                    if (island>.5 && ground>0 && above>0 && tide.thickness>.4 && dist<110 &&
                        tide.thickness+local.y-SeaBed(entry).x>.4)
                    {
                        float3 day = GroundLight()*float3(.36,.46,.60)+_MainLightColor.rgb*(CloudBeam(p)*saturate(sunward.y));
                        LEAVE(half4(BeachSand[(int)_WorldVariant]*.42*day*exp(-SeaExtinction(0)*tide.thickness*(1+BentPath(v.y))),1));
                    }
                    float2 bent = tide.slope*(-.25*clamp(tide.thickness,0,1));
                    local.xz += bent;
                    seaUV += bent;
                    #ifdef GROUND_KEPT
                    [branch] if (any(bent!=0)) kept = KeptBent(kept,p,TransformObjectToWorldDir(float3(bent.x,0,bent.y),false));
                    #endif
                }
                #endif
                float seep = 0;
                #ifdef GROUND_KEPT
                float shelter = 1, sunk = tide.sunk, glaze = 0, meadow = kept.light.a, distantSand = 0, regionalSand = 0;
                float snow = kept.snow.r, lying = kept.snow.g;
                Impression tread = (Impression)0;
                Litter litter = (Litter)0;
                Vein vein = (Vein)0;
                OreSkin crystal = (OreSkin)0;
                Lather foam = (Lather)0;
                DuneSample dune = (DuneSample)0;
                float4 scar = 0;
                float3 sandColor = 0, lamps = 0, albedo = kept.colour.rgb*kept.colour.rgb;
                float gloss = kept.colour.a;
                n = UnpackNormalOctQuadEncode(kept.normal);
                float shade = 2*kept.wear.r, blanket = kept.wear.g, pool = kept.wear.b, cavities = kept.wear.a;
                tread.sun = kept.light.r;
                tread.sky = kept.light.b;
                litter.shade = kept.light.g;
                float veins = 0, seam = 0;
                float2 face0 = local.zy*float2(.086,.029), face1 = float2(local.z*.018,(local.y+local.z*.075)*.18);
                float4 slant0 = float4(ddx(face0),ddy(face0)), slant1 = float4(ddx(face1),ddy(face1));
                [branch] if (cliff>0 && n.x>0)
                {
                    veins = SAMPLE_TEXTURE2D_GRAD(_Height,sampler_Height,face0,slant0.xy,slant0.zw).r;
                    seam = smoothstep(.16,.81,veins*.72+.46*SAMPLE_TEXTURE2D_GRAD(_Height,sampler_Height,face1,slant1.xy,slant1.zw).r);
                }
                float across, wake = WakePressure(p,across), open = OpenSky(i.ground);
                float blend = island > .5 ? smoothstep(9,297,dist) : smoothstep(175,518,dist);
                float2 rippleX = ddx(local.xz)*.43, rippleY = ddy(local.xz)*.43;
                [branch] if (strand)
                {
                    // Marsh mud was kept dark already. Whatever else stands on a beach is marked.
                    float steeped = _BiomeLand>.5 ? .8*saturate(pool/.72) : 0;
                    pool *= 1-sunk;
                    float spots = Spots(tide,local.xz,footprint);
                    glaze = Glaze(tide,0,blanket,spots,n.y);
                    float sheet = max(tide.film,.88*glaze);
                    [branch] if (sheet>0)
                    {
                        float2 wave = SAMPLE_TEXTURE2D_GRAD(_Micro,sampler_Micro,local.xz*.43-_WindDrift.xz*.012,rippleX,rippleY).rg-.5;
                        n = Sheet(n,Ripple(wave,local,p,dist,wake,across),tide,local.xz,sheet,footprint);
                    }
                    float mottle = 0;
                    [branch] if (tide.damp>0) mottle = Mottle(local,footprint);
                    float porous = lerp(.36,.56,blanket);
                    albedo *= (1-porous*max(steeped,Soaked(tide,mottle,0,spots)))/(1-porous*steeped);
                    gloss = WetGloss(gloss,tide,blanket,glaze);
                    foam = Foam(tide.foam,local.xz,sunward,footprint);
                    pool = max(pool,glaze);
                }
                // Black sand keeps its colour. Its mirrors turn with the eye and the sun.
                [branch] if (kept.snow.b>0)
                {
                    float distant = Highland(_WorldVariant) ? blend : 0;
                    distantSand = kept.snow.a*distant;
                    vein.marked = kept.snow.b*(1-distant);
                    SandMirrors(crystal,kept.snow.b,pool,Scatter(floor(local.xz*420)),1-smoothstep(3,9,dist),n);
                }
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV,false);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p,false),p,half4(1,1,1,1),true,false);
                sun.shadowAttenuation *= CloudBeam(p);
                float grove = 1;
                [branch] if (Highland(_WorldVariant) && ground>0 && island>.5)
                    grove = WillowShade(seaUV,local.y,normalize(float3(i.normal.x,max(.2,i.normal.y),i.normal.z)),sunward,GetMainLightShadowFade(p),dist);
                sun.shadowAttenuation *= grove;
                if (Highland(_WorldVariant))
                    sun.color *= HighlandSunGain(_LocalSun.x,Aerosol(_WorldVariant),local.y);
                Upland upland = (Upland)0;
                [branch] if (Highland(_WorldVariant) && blend>0)
                    upland = ReadUpland(seaUV,float3(0,1,0),dist/max(1,_ScaledScreenParams.y));
                #else
                Impression tread = (Impression)0;
                tread.sky = tread.sun = 1;
                if (dot(i.cover.xyz,1)>.03 && n.y>.6)
                {
                    tread = FindImpression(seaUV,n,v,sunward,dist);
                    local.xz += tread.slide;
                    seaUV += tread.slide;
                }
                #ifdef GROUND_PAINT
                // Water fills the prints in a beach.
                if (strand && (tread.height!=0 || tread.packing!=0 || any(tread.slide!=0))) MARK
                // Oil runs into prints by their depth, which is not kept.
                if (_OilSeep.w>0 && (tread.height!=0 || tread.packing!=0 || any(tread.slide!=0)) &&
                    dot(seaUV-_OilSeep.xy,seaUV-_OilSeep.xy)<=81) MARK
                #endif
                // Water lies level over a print. A sheet that covers it fills it,
                // and sand still full of the last one lets it seep back in.
                float puddle = 0, shelter = 1;
                if (tread.height!=0)
                {
                    float table = tide.thickness>0 ? 0 : lerp(-.05,-.006,smoothstep(.10,.75,tide.sheen));
                    puddle = smoothstep(0,.005,table-tread.height)*(1-tide.sunk)*step(.01,tide.sheen);
                    // The rim it pushed up parts the thin end of a sheet.
                    tide.film = smoothstep(0,.006,tide.thickness-tread.height)*(1-tide.sunk);
                    tide.thickness -= tide.film*min(0,tread.height);
                }
                float spots = Spots(tide,local.xz,footprint);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV,false);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p,false),p,half4(1,1,1,1),true,false);
                float cloudBeam = CloudBeam(p);
                sun.shadowAttenuation *= cloudBeam;
                float grove = 1;
                [branch] if (Highland(_WorldVariant) && ground>0 && island>.5)
                    grove = WillowShade(seaUV,local.y,normalize(float3(i.normal.x,max(.2,i.normal.y),i.normal.z)),sunward,GetMainLightShadowFade(p),dist);
                sun.shadowAttenuation *= grove;
                if (Highland(_WorldVariant))
                    sun.color *= HighlandSunGain(_LocalSun.x,Aerosol(_WorldVariant),local.y);
                float3 sandColor = 0;
                float2 arcX = ddx(seaUV), arcY = ddy(seaUV);
                DuneSample dune = ReadDunes(seaUV,arcX,arcY);
                // Rock stacks stand in broken ground as they are, and a sod keeps its turf.
                bool known = island>.5 && broken.y>.5;
                // Damp sand stands in the walls of a pit in a dune, however deep it is.
                bool pit = dune.share>0 && cutShare>0;
                float4 scar = ExcavatedStone(float3(seaUV.x,local.y,seaUV.y),dist/max(1,_ScaledScreenParams.y),
                    pit ? 0 : known ? broken.x : -1,lump || pit,pit ? 1 : dune.share*dune.cover);
                if (island>.5) scar.a *= (pit ? cutShare : known ? 1 : ground)*step(-.5,broken.x);
                #ifdef GROUND_PAINT
                // A full cut replaces the scar in both the regional blend and snow drift.
                if (island>.5 && (dune.share>0 || (scar.a>0 && cutShare<1))) MARK
                #endif
                [branch] if (island>.5 && dune.share>0)
                {
                    // The finer grid of DuneSkin.shader takes over near the eye.
                    if (_DuneSkin.w>0 && !lump && !Dug(i.ground) && all(abs(seaUV-tread.slide-_DuneSkin.xy)<_DuneSkin.z)) discard;
                    SandScene scene = (SandScene)0;
                    scene.normal = n;
                    // A loose rock has no soil weights.
                    scene.block = step(dot(i.cover.xyz,1),.02)*smoothstep(.50,.64,i.weather.r);
                    scene.form = max(max(scene.block,scar.a),cutShare);
                    scene.view = v;
                    scene.sun = sunward;
                    scene.dist = dist;
                    scene.height = local.y;
                    scene.shadow = sun.shadowAttenuation;
                    scene.ao = ao.indirectAmbientOcclusion;
                    scene.scar = scar;
                    scene.tread = tread;
                    sandColor = DuneSurface(dune,seaUV,arcX,arcY,scene,p,i.normal,screenUV,OpenSky(i.ground));
                    if (dune.share>=1) LEAVE(half4(DigLight(sandColor,p,dist),1));
                }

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
                float cavities = SAMPLE_TEXTURE2D(_Height,sampler_BaseMap,local.xz * .62).r;
                float strata = SAMPLE_TEXTURE2D(_Height,sampler_BaseMap,local.xz * .078 + local.y * .14).r;
                strata = lerp(strata,rockTone,.35+.55*distant);
                cavities = lerp(cavities,.52+.51*(gritBand.r-.5),.78*distant);
                // Habitat supplies the same grass, exposed rock, fissure and soil
                // weights that govern planting. Break up boundaries with the local
                // grain. Rock stacks have no TEXCOORD1 (zero XYZ, platform-specific W).
                float fissures = smoothstep(.22,.70,i.cover.z);
                float pocket = .34*(split.g-.5) + .25*(cavities-.5) + .21*(gritBand.r-.5);
                // Waves heap sand around the foot of a rock and it never ends
                // in the straight edges of its mesh. Below the water silt and
                // weed settle on whatever faces up.
                float heaped = 0, silt = 0;
                [branch] if (strand && rock)
                {
                    float4 knot = Grain(local.xz,811,.41,footprint);
                    float bed = SeaBed(seaUV).x, over = bed>-90 ? local.y-bed : 1;
                    heaped = .85*(1-smoothstep(0,.05+.20*knot.g,over));
                    shelter = lerp(.74,1,smoothstep(0,.30,over));
                    silt = smoothstep(.02,.40,tide.thickness)*(.25+.75*smoothstep(.15,.85,n.y))*(.45+.55*knot.r);
                    n = normalize(lerp(n,float3(0,1,0),.75*heaped));
                    // Foam gathers against it where the water moves.
                    float collar = tide.thickness/(.03+.10*knot.a);
                    float gathered = _WorldVariant == 0 ? .92 : .58;
                    tide.foam.lace = max(tide.foam.lace,gathered*exp(-collar*collar)*saturate(5*tide.reach)*(1-heaped));
                }
                // The 1.61 m gravel map carries both the stone faces and the
                // hollows between them. Measure how far a face stands above
                // its surrounding 10 cm of soil before laying turf across it.
                float bank = Highland(_WorldVariant) ? ground*island*smoothstep(.78,.96,n.y)
                    *(1-smoothstep(14,44,dist))*(1-saturate(tread.packing+scar.a+cutShare)) : 0;
                float proud = 0;
                float2 facets = 0;
                [branch] if (bank>0)
                {
                    float2 uv = local.xz*.62;
                    float bed = SAMPLE_TEXTURE2D_LOD(_Height,sampler_BaseMap,uv,6).r;
                    float faceHeight = cavities;
                    // Across 8 mm, not a screen quad: compression blocks in the
                    // height map would otherwise catch the sun at boot height.
                    float resolve = 1-smoothstep(.004,.012,max(length(arcX),length(arcY)));
                    [branch] if (resolve>0)
                    {
                        float2 stepUV = float2(.004*.62,0);
                        float east = SAMPLE_TEXTURE2D_LOD(_Height,sampler_BaseMap,uv+stepUV,1).r;
                        float west = SAMPLE_TEXTURE2D_LOD(_Height,sampler_BaseMap,uv-stepUV,1).r;
                        float north = SAMPLE_TEXTURE2D_LOD(_Height,sampler_BaseMap,uv+stepUV.yx,1).r;
                        float south = SAMPLE_TEXTURE2D_LOD(_Height,sampler_BaseMap,uv-stepUV.yx,1).r;
                        faceHeight = lerp(cavities,.25*(east+west+north+south),resolve);
                        facets = normalize(float3(west-east,south-north,.008/.062)).xy*resolve;
                    }
                    proud = faceHeight-bed;
                }
                // The four-metre habitat grid shows through the bright sedges.
                // Let the rotated mineral grains break up their margins, keeping
                // bare ground bare and dense turf intact.
                float grass = i.cover.x;
                if (Highland(_WorldVariant))
                    grass += min(grass,1-grass)*(3.2*(gritBand.r-.5)+1.8*(block.r-.5));
                float turf = smoothstep(.078,.48,grass*(1+.52*pocket+bank*(1.7*(split.g-.5)-2.8*proud)));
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
                // Waves throw up sand and shingle, and nothing grows in their reach.
                float shelf = tide.rise-1.1*tide.reach+.20*(gritBand.r-.5)+.16*(split.g-.5);
                float beach = strand ? ground*(1-smoothstep(.10,.75,shelf)) : 0;
                // The upper beach dries between storms. Stop at a steep bank
                // or a marsh, even on a terrace only centimetres above water.
                float strandSand = 0;
                [branch] if (_BeachLand > .5 && _WorldVariant == 0 && strand && ground > 0)
                {
                    strandSand = ground * smoothstep(.94,.99,i.normal.y)
                        * (1-smoothstep(10,17,tide.shoreDistance))
                        * (1-smoothstep(.2,.55,i.cover.x))
                        * (1-smoothstep(.94,1.62,tide.rise+.32*(gritBand.r-.5)))
                        * smoothstep(-.34,.04,tide.rise);
                    beach = max(beach,strandSand);
                }
                // Fade river sand across the low bar before the water atlas
                // ends under dry ground. Leave the steep cut face exposed.
                float river = _BiomeLand>.5 && _WorldVariant==0 && strand ? smoothstep(.2,.7,local.y+_SurfDomain.x+tide.fine.x-tide.rise) : 0;
                [branch] if (river>0)
                {
                    float wash = tide.shoreDistance + 4*(split.g-.5) + 2*(gritBand.r-.5);
                    float deposit = (1-smoothstep(3,11,wash))*smoothstep(.89,.99,i.normal.y)
                        * (1-smoothstep(.55,1.36,tide.rise));
                    strandSand *= lerp(1,deposit,river);
                    beach *= lerp(1,deposit,river*smoothstep(-.18,.18,tide.rise));
                }
                beach = max(beach,heaped);
                // Only marsh carries its sward down into the water.
                beach *= 1-.85*smoothstep(.10,.35,i.cover.x)*(1-smoothstep(0,.25,tide.rise));
                Upland upland = (Upland)0;
                [branch] if (Highland(_WorldVariant))
                    upland = ReadUpland(seaUV,float3(0,1,0),dist/max(1,_ScaledScreenParams.y));
                float4 region = 0;
                float3 bands = 0;
                float3 sorted = 0; // Pavement, dry and damp fines of the sun flats
                float shoulder = 0, bankEarth = 0;
                if (ground>0 && island>.5)
                {
                    float3 regionPoint = Domain(ArcPoint(seaUV),_WorldVariant);
                    float3 climate = Climate(regionPoint,_WorldVariant);
                    float rise = local.y;
                    [branch] if (Highland(_WorldVariant)) rise = LifeHeight(upland.rise);
                    region = BiomeWeights(regionPoint,rise,0,climate);
                    bands = ThermalBands(regionPoint,local.y,_WorldVariant,climate);
                    [branch] if (Highland(_WorldVariant) && _SunFloor>.5 && bands.y*region.x>0)
                    {
                        Slope lie = SlopeOf(upland,normalize(i.normal));
                        lie.height = local.y;
                        sorted = SunFloor(lie,region,bands.y,Field(regionPoint*.019))*ground;
                        gravel = max(.85*scar.a,lerp(gravel,.95,sorted.x)*(1-.85*(sorted.y+sorted.z)));
                    }
                    // Leave the damp floor and the crown under fines. Follow the
                    // flanks of shallow cuts, broken by the local mineral grain.
                    [branch] if (_BiomeLand>.5 && Highland(_WorldVariant))
                    {
                        float mild = region.y*saturate(1-bands.x-bands.y);
                        float grade = length(upland.slope);
                        float flank = smoothstep(.012,.055,grade)*(1-smoothstep(.18,.39,grade));
                        float bottom = smoothstep(.25,2.5,rise)*(1-smoothstep(9,19,rise));
                        float cut = smoothstep(-.8,-.32,upland.cut)*(1-smoothstep(-.06,.28,upland.cut));
                        float patches = smoothstep(.38,.63,gritBand.r+.38*(block.r-.5)+.21*(split.g-.5));
                        float intact = 1-saturate(beach+scar.a+cutShare+tread.packing+saturate(Raised(i.ground)));
                        shoulder = mild*flank*bottom*cut*patches*smoothstep(1.8,3,local.y)*intact;

                        // A bank loses turf on its face. Carry dark soil and loose
                        // gravel onto the concave foot, leaving the crown green.
                        float lip = clamp(2.4*upland.hollow,-.12,.12);
                        float worn = smoothstep(.055,.23,grade+lip+.09*(patches-.5));
                        bankEarth = intact*worn*(1-smoothstep(.32,.58,grade))
                            *(.68+.32*patches)*(1-shoulder);
                        float bareBank = shoulder+bankEarth;
                        gravel = lerp(gravel,1,bareBank);
                        turf *= 1-.94*bareBank;
                    }
                }
                turf *= 1-beach;
                soil = max(soil,beach);
                Beach shore = (Beach)0;
                [branch] if (beach>0) shore = BeachAt(local.xz,footprint);
                gravel = lerp(gravel,shore.gravel,beach);
                float coarse = smoothstep(.35,.62,gritBand.r+.24*(split.r-.5));
                bank *= 1-beach;
                // Grass covers the fines first. In coarse patches keep the
                // high faces between the blades, using the same height samples
                // as bare gravel without running another stone search.
                float turfBank = bank*turf*coarse;
                bank *= 1-turf;
                [branch] if (bank>0)
                {
                    // Gravel runs about 2.7 m along the mineral bands and 0.9 m
                    // across. The tallest faces emerge first at the muddy edges.
                    float run = Crumb(axis.xy*float2(.075,.23)+.65*(block.ra-.5)).x;
                    bank *= smoothstep(.32,.66,run+.45*proud);
                }
                bank += turfBank;
                float exposed = bank*smoothstep(.012,.19,proud+.12*(gravel-.5)+.20*(split.a-.5));
                // Where wind keeps cold rock bare its rubble lies open. The snow
                // is laid over it below, so a drift in the lee stays whole.
                float shatter = 0;
                [branch] if (_BiomeLand>.5 && _WorldVariant==0 && bands.x>0 && dist<26)
                    shatter = bands.x*(1-beach)*(1-saturate(scar.a+cutShare))*smoothstep(.18,.62,
                        i.cover.y+.45*WindScour(normalize(i.normal),seaUV,dist/max(1,_ScaledScreenParams.y))+.30*(gritBand.r-.5));
                float4 cliffStone = 0;
                float scree = 0;
                [branch] if (_BiomeLand>.5 && Highland(_WorldVariant) && island>.5 && ground>0
                    && !lump && i.normal.y<.98 && dist<297)
                {
                    Slope lie = SlopeOf(upland,normalize(i.normal));
                    lie.height = local.y;
                    float intact = ground*(1-saturate(beach+scar.a+cutShare+abs(tread.packing)));
                    cliffStone = CliffStone(Domain(ArcPoint(seaUV),0),lie,footprint);
                    cliffStone.a *= intact;
                    scree = CliffToe(lie)*cliffStone.a;
                }
                // A mixed apron still has whole, close-set stones. On the dry
                // silt only the coarser streaks carry them. Leave channels bare.
                float pavement = smoothstep(.035,.32,sorted.x+.45*coarse*sorted.y);
                // Whatever trod here drove the loose pieces under.
                if (ground>0 && (cutShare<=0 || n.y>.8))
                    litter = FindLitter(local.xz,turf,soil,gravel,sunward,dist,saturate(max(tread.packing,-22*tread.height)),beach,max(shatter,scree),
                        pavement*(1-beach)*(1-turf)*(1-scar.a));
                // A scoured meadow can be wet enough for sedges yet have
                // almost no soil. Keep larger chips between the loose groups
                // as the fine litter filters away. Eight tenths divides 4 km.
                [branch] if (_BiomeLand>.5 && Highland(_WorldVariant) && island>.5 && ground>0 && dist<185)
                {
                    float gravelBed = smoothstep(.40,.74,i.cover.y)*smoothstep(.88,.98,i.normal.y)
                        *(1-saturate(turf+beach+scar.a+cutShare+tread.packing+shatter+bands.x+bands.y));
                    Stones(litter,local.xz,.8,gravelBed*(.18+.62*coarse),sunward.xz/max(.18,sunward.y),
                        max(footprint,.256*smoothstep(120,185,dist)),.45);
                }
                // Freshly split faces are dark slate, not yet stained by the soil.
                litter.tone *= lerp(1,float3(.58,.64,.72),shatter*litter.stone);

                // Keep the mineral coordinates fixed. Scaling a position by
                // the changing slope stretches its grain across every ledge.
                float3 q = local * lerp(float3(.52,.37,.52),float3(.34,.27,.34),island);
                q += .145*(gritBand.ara-.5);
                // Soil and turf replace the rock colour, but cuts and ore still
                // read its brightness. Keep gradients continuous across their edges.
                float3 qx = ddx(q), qy = ddy(q);
                float3 albedo = 0;
                float lipDust = Dug(i.ground) && _WorldVariant==0 ? saturate((1-i.weather.b)*(255.0/112)) : 0;
                [branch] if ((soil<1 && turf<1) || lipDust>0 || cutShare>0 || i.ore.y>3.5 || i.near!=0)
                {
                    albedo = SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,q.zy,qx.zy,qy.zy).rgb * w.x
                           + SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,q.xz,qx.xz,qy.xz).rgb * w.y
                           + SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,q.xy,qx.xy,qy.xy).rgb * w.z;
                }
                float texel = dot(albedo,float3(.30,.59,.11));
                float2 dx = SAMPLE_TEXTURE2D(_Micro, sampler_Micro, q.zy).rg * 2 - 1;
                float2 dy = SAMPLE_TEXTURE2D(_Micro, sampler_Micro, q.xz).rg * 2 - 1;
                float2 dz = SAMPLE_TEXTURE2D(_Micro, sampler_Micro, q.xy).rg * 2 - 1;
                float3 perturb = float3(0, dx.y, dx.x) * w.x + float3(dy.x,0,dy.y) * w.y + float3(dz.x,dz.y,0) * w.z;

                // Deep soils drain while exposed depressions retain standing water.
                float catchment = (Dug(i.ground) ? .20+.38*saturate(.6-local.y) : i.weather.g) + (.46-cavities)*.32 + (.46-strata)*.45;
                float sunk = tide.sunk;
                float basin = smoothstep(.42,.58,catchment + (gritBand.a-.5)*.31);
                float pool = (1-sunk)*(1-beach)*basin
                           * smoothstep(.86,.99,n.y) * lerp(.34,1,_RainAmount) * (1-.83*blanket);
                // Rain gathers in the bottom of a deep print.
                pool = max(pool,smoothstep(.013,.026,-tread.height)*smoothstep(.2,.8,_RainAmount)*.85);
                pool = max(pool,puddle);
                float2 wave = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*.43 - _WindDrift.xz*.012).rg - .5;
                float across;
                float wake = WakePressure(p,across);
                #ifdef GROUND_PAINT
                // Rings of rain and the wash of a jet are new in every frame.
                if (pool>.02 && (strand || wake>0 || _RainAmount>0 && dist<13)) MARK
                #endif
                float2 water = Ripple(wave,local,p,dist,wake,across);
                float2 grit = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,local.xz*2.7+local.y*float2(.61,-1.37)).rg-.5;
                perturb.xz += grit*.35*w.y;
                perturb.xz += (split.ar-.5)*(.16+.32*joint);
                // Loose grains replace the hard facets of the rock normal. The
                // cellular walls align the fine relief with the fissure shadows.
                perturb *= 1-.64*blanket;
                perturb.xz += grit*(.35*soil+.47*turf) + (block.ra-.5)*joint*fissures*.48;
                perturb *= (1-.45*tread.packing)*(1-.82*beach);
                // Stones poking through the fines shed the loose grains.
                float chip = (1-litter.stone)*(.30*bank+.70*exposed);
                perturb.xz = lerp(perturb.xz,facets,chip);
                perturb.xz -= (tread.slope+litter.slope*w.y*(1-.80*chip))/(.80-.48*distant);
                perturb.xz -= tide.fine.yz;
                [branch] if (strandSand > 0)
                {
                    // Ripples run across the wash. Warp and break the crests with
                    // the grain already sampled and fade before they alias.
                    float ribs = strandSand*(1-smoothstep(.018,.072,footprint))
                        * (1-litter.stone)*(1-tread.packing)*smoothstep(.38,.66,block.g);
                    float phase = 22*tide.shoreDistance + 46*tide.fine.x + 5*block.r + 1.4*split.g;
                    float wave = sin(phase) + .32*sin(2*phase+.6);
                    perturb.xz += .135*ribs*wave*n.xz/max(.05,length(n.xz));
                    // Pale gold on Vesper's upper beach, fading to tan in the wash.
                    shore.sand *= lerp(1,float3(3.60,3.30,2.48)*(1+.055*ribs*wave),strandSand);
                }
                float slabTone = 1;
                [branch] if (_WorldVariant==0 && rock && island>.5 && !lump && i.ore.y<.5 && cutShare<=0 && dist<32)
                {
                    float exposure = (1-smoothstep(2,5,local.y))*smoothstep(-.2,.12,local.y)
                                   * (1-smoothstep(12,32,dist))*(1-beach)*(1-pool);
                    slabTone = ShoreSlabs(local,face,split,grit,footprint,exposure,perturb);
                }
                n = normalize(lerp(n + perturb*(.80-.48*distant),float3(water.x,1,water.y),pool));
                // A sheet of water fills the grain it runs over. It creeps over
                // the ribs of the sand, which break the sun in it to pieces.
                float glaze = Glaze(tide,puddle,soil,spots,n.y);
                float sheet = max(tide.film,.88*glaze);
                [branch] if (sheet>0) n = Sheet(n,water,tide,local.xz,sheet,footprint);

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
                float veins = SAMPLE_TEXTURE2D(_Height,sampler_BaseMap,local.zy*float2(.086,.029)).r;
                float bedding = SAMPLE_TEXTURE2D(_Height,sampler_BaseMap,float2(local.z*.018,(local.y+local.z*.075)*.18)).r;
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
                if (_WorldVariant==2) organic = lerp(float3(.036,.068,.017),float3(.115,.085,.022),blade);
                // Rust follows porous strata. Damp seams with trapped fines
                // darken into the ledge beneath the grass and fungal colonies.
                float pores = saturate(.42*cavities+.39*strata+.19*split.g);
                float oxidation = smoothstep(.31,.69,.39*block.g+.36*mineral.a+.25*strataMask);
                float3 iron = lerp(float3(.54,.66,.77),float3(1.12,.79,.53),oxidation);
                albedo *= lerp(1,iron,cliff*(1-.62*Biome(_WorldVariant)));
                float fault = fissures*saturate(joint+.41*fine);
                float sediment = ground*smoothstep(.06,.38,i.cover.w)*fissures*cliff;
                float stain = sediment*smoothstep(.16,.54,joint+.43*fine+.26*split.g);
                albedo *= lerp(1,float3(.44,.58,.38),stain*_WorldLiving[(int)_WorldVariant]);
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

                float woods = 0, meadow = 0;
                if (ground>0 && island>.5)
                {
                    float3 hold = PlantHold(bands.z,ArcPoint(seaUV)/_SphereOrigin.w+float3(0,1,0),_WorldVariant,0);
                    woods = region.z*i.cover.x;
                    float wash = smoothstep(.1,1.3,local.y)*smoothstep(.61,.96,i.normal.y);
                    float3 tint = BiomeTint(region,_WorldVariant,bands.xy,hold)*(.52+.87*lightGrain);
                    // The regional tint averages leaves and soil. Up close the
                    // leaves are plants, so show the darker bed between them.
                    float bare = 1-smoothstep(18,110,dist);
                    float bedTone = dot(tint,float3(.30,.59,.11));
                    float3 bedHue = lerp(float3(1.30,.95,.60),float3(1.42,.89,.50),Biome(_WorldVariant));
                    tint = lerp(tint,lerp(tint,bedTone*bedHue,(.78-.24*turf)*lerp(.45,1,_WorldLiving[(int)_WorldVariant]))*lerp(.80,.56,_WorldLiving[(int)_WorldVariant]),bare*(1-.8*bands.x));
                    albedo = lerp(albedo,tint*earth,wash*(.48+.35*blanket)*(1-.62*turned));
                    // Between the blades, keep the grain and damp patches of the
                    // bed as its rusty brown gives way to distant green pasture.
                    if (_WorldVariant==0)
                    {
                        float pasture = smoothstep(.05,.55,region.y)*hold.z*bare*blanket
                            *(1-saturate(bands.x+bands.y+beach+cutShare+scar.a+exposed+litter.stone));
                        float3 redEarth = dot(albedo,float3(.30,.59,.11))*float3(1.95,.72,.36);
                        albedo = lerp(albedo,redEarth,pasture);
                    }
                    [branch] if (_BiomeLand>.5 && _WorldVariant==0)
                    {
                        // Only the sea is known to stand anywhere. Mud out of its reach stays dull.
                        [branch] if (strand && region.w>0)
                        {
                            float relief = tide.fine.x+.55*(strata-.46)+.25*(cavities-.46);
                            seep = region.w*soil*(1-.6*turf)*(1-strandSand)*MudShine(tide.rise,relief,i.normal.y);
                            gloss = max(gloss,.72*seep);
                        }
                    }
                    else gloss = lerp(gloss,.52,wash*region.w*soil*.72);
                    [branch] if (any(sorted>0))
                    {
                        // Bedrock still shows through thin silt. Rain darkens it.
                        float3 laid = sorted*(1-beach)*(1-.75*turf)*(1-.62*turned);
                        laid.y *= lerp(.35,1,soil);
                        float3 fines = (SunFines*laid.y+SunDamp*laid.z)*shade*(.80+.24*lightGrain+.16*pores)*(1-.45*_RainAmount)*(1-.66*pool);
                        albedo = albedo*(1-laid.x-laid.y-laid.z)+SunPavement*earth*(.70+.60*lightGrain)*laid.x+fines;
                        gloss *= 1-.7*laid.y*(1-_RainAmount)*(1-pool);
                    }
                    // Below freezing and beyond the last turf. Leave the
                    // shore, disturbed soil and exposed stone to their own layers.
                    [branch] if (_WorldVariant==0 && hold.z==0 && bands.z<35.0/80 && dist<170 && !lump)
                    {
                        float frozen = soil*(1-saturate(turf+beach+scar.a+cutShare+turned+pool))
                            *(1-smoothstep(85,170,dist));
                        albedo *= lerp(1,SortedFrost(axis.xy,i.normal.xz,gritBand,block,footprint),frozen);
                    }
                    // Replace the blades as they thin on this plant setting.
                    // Keep the ground between clumps visible at every range.
                    [branch] if (Highland(_WorldVariant))
                    {
                        float fade = _BiomeLand>.5 ? smoothstep(130,215,dist) : smoothstep(74,165,dist);
                        meadow = smoothstep(.55*_SedgeRange.x,max(1,.94*_SedgeRange.y),dist)*(1-fade);
                        float sedgeCover = turf, gravelShade = 0;
                        if (_BiomeLand>.5)
                        {
                            // Wild sedge runners reach gravel well below the closed
                            // turf threshold. Keep the small clumps as blades recede.
                            float intact = (1-saturate(beach+scar.a+cutShare+shoulder+bankEarth))
                                *smoothstep(.88,.98,i.normal.y);
                            float clumps = smoothstep(.44,.66,.52*block.r+.30*split.a+.18*gritBand.r);
                            sedgeCover = max(turf,.82*intact*clumps*smoothstep(.012,.14,i.cover.x));
                            // Keep the coarser streaks after individual chips vanish.
                            float plain = intact*meadow*(1-saturate(turf+turned+pool));
                            albedo *= 1+plain*(.27-.70*coarse);
                            // Rough gravel screens the reflected sky at grazing
                            // angles too. Cache that share with the sedge cover.
                            gravelShade = plain*smoothstep(.40,.74,i.cover.y)*(.42+.52*coarse)
                                *(1-saturate(bands.x+bands.y))*(1-_RainAmount);
                        }
                        meadow *= sedgeCover*hold.z*(1-saturate(turned+pool))*(1-smoothstep(.42,.60,bands.x));
                        [branch] if (meadow>0)
                        {
                            // Same two spherical fields as FloraField.GrassPocket.
                            // Average each band as a grazing pixel spans its cells.
                            float3 rootPoint = ArcPoint(seaUV);
                            float span = max(length(arcX),length(arcY));
                            float clump = lerp(Field(RotateBand(rootPoint)*.27),.5,smoothstep(2,6,span));
                            float tiller = lerp(Field(rootPoint*.93),.5,smoothstep(.6,1.8,span));
                            float stand = smoothstep(.31,.65,.54*clump+.46*tiller+.18*(i.cover.x-.8));
                            float head = smoothstep(.28,.74,.54*split.a+.34*block.r+.12*gritBand.a);
                            float3 sedge = lerp(float3(.033,.057,.018),float3(.164,.219,.056),head);
                            sedge *= (.68+.60*pores)*(1-.26*_RainAmount);
                            albedo = lerp(albedo,lerp(.74*albedo,sedge,stand),meadow);
                        }
                        gloss = lerp(gloss,.12,meadow);
                        meadow = max(meadow,gravelShade);
                        [branch] if (_FlowerWindow.w>0 && _WorldVariant==0 && dist>.75*_FlowerRing.z && dist<_FlowerRing.w+6)
                        {
                            float petals = FlowerCover(seaUV,dist,arcX,arcY);
                            // Linear equivalent of 90% sRGB, 60% from rose to cream.
                            albedo = lerp(albedo,float3(.56655,.28728,.19180),petals*(1-saturate(turned+pool)));
                        }
                    }
                }
                // A dry hollow still has less litter than its rim. Use the
                // same basin as standing water, before rain and turf scale it.
                [branch] if (_WorldVariant==0 && island>.5 && ground>0 && !lump && !Dug(i.ground)
                    && _CanopySpan>0 && dist<32 && i.normal.y>.76)
                {
                    CanopySites roots = NearbyRoots(seaUV+_CanopyPatch.xy,1);
                    float4 radius2 = roots.dx*roots.dx+roots.dz*roots.dz;
                    float4 under = step(2,roots.sites)*(1-smoothstep(.045,.36,radius2));
                    float drift = saturate(dot(under,float4(1,1,1,1))*(.75+.55*block.g));
                    drift *= smoothstep(.76,.94,i.normal.y)*(1-smoothstep(15,32,dist))
                        *(1-saturate(beach+sunk+glaze+turned+scar.a+cutShare+exposed+litter.stone))
                        *(1-max(pool,basin*.91));
                    [branch] if (drift>.002)
                    {
                        float3 bed = float3(.155,.052,.014)*(.48+.94*pores);
                        float2 tilt = 0;
                        float detail = 1-smoothstep(.009,.026,footprint);
                        [branch] if (detail>0)
                        {
                            float3 leaves = bed;
                            float blur = max(.003,footprint*3);
                            CopperLeaf(leaves,tilt,local.xz*4,float2(1,0),blur);
                            CopperLeaf(leaves,tilt,float2(3*local.x+4*local.z,3*local.z-4*local.x)+.37,float2(.6,.8),blur);
                            CopperLeaf(leaves,tilt,local.xz*6+.71,float2(1,0),blur);
                            bed = lerp(bed,leaves,detail);
                            n = normalize(n+float3(tilt.x,0,tilt.y)*drift*detail);
                        }
                        albedo = lerp(albedo,bed*shade*(.72+.56*cavities)*(1-.36*_RainAmount),drift);
                        gloss = lerp(gloss,.21+.32*_RainAmount,drift);
                    }
                }
                float3 bankLoam = float3(.081,.043,.022)*(.55+.9*strata)*(.55+.9*cavities);
                albedo = lerp(albedo,bankLoam*shade*(1-.42*_RainAmount),bankEarth*(1-pool));
                // The same shingle as Highland bars remains as individual chips recede.
                float3 shingle = lerp(float3(.118,.112,.098),float3(.235,.212,.168),gritBand.r);
                albedo = lerp(albedo,shingle*shade*(1-.33*_RainAmount),.7*shoulder*(1-pool));
                // Keep mineral faces distinct from the dark, wet loam.
                float hard = max(exposed,max(bank,shatter)*litter.stone)*(1-pool);
                float3 basalt = lerp(float3(.092,.099,.104),float3(.235,.198,.154),oxidation);
                albedo = lerp(albedo*(1-.38*bank*smoothstep(.015,.14,-proud)),basalt*shade*(.70+.57*cavities),hard);
                gloss = lerp(gloss,.26,hard);
                [branch] if (cliffStone.a>0)
                {
                    // Keep the triplanar grain. At arm's length use the same worn
                    // edges and broken joints as the rock exposed by digging.
                    float3 mineralFace = cliffStone.rgb*shade*(.70+.57*cavities);
                    float pixel = footprint/max(.20,abs(dot(cutFace,v)));
                    [branch] if (pixel<.085)
                    {
                        const float3x3 dip = float3x3(.71,-.09,.69, .125,.98,-.075, -.66,.16,.73);
                        float3 along = mul(dip,local)+.10*(block.gbr-.5)+.03*(gritBand.rgb-.5);
                        CutBeds beds = FindCutBeds(along,split.g,pixel);
                        float3 lean = mul(beds.lean+.30*RockFacets(along,.27,pixel),dip);
                        n = normalize(n+cliffStone.a*(lean-n*dot(n,lean)));
                        mineralFace *= beds.tone*(1-.72*beds.crack);
                    }
                    albedo = lerp(albedo,mineralFace,cliffStone.a*(1-pool));
                    gloss = lerp(gloss,.16,cliffStone.a*(1-pool));
                }
                albedo *= slabTone;
                albedo = lerp(albedo,BeachSand[(int)_WorldVariant]*float3(1.05,1.25,.85)*(.6+.8*rockTone),.85*silt);
                albedo = lerp(albedo,shore.sand,beach*(1-.55*turned));
                float crust = beach*tide.crust*smoothstep(.30,.62,.55*shore.gravel+.45*gritBand.r+.35*(.4-split.b));
                albedo = lerp(albedo,_WorldVariant>2.5 ? float3(.56,.65,.72) : float3(.74,.71,.66),.8*crust);
                albedo *= 1+1.7*saturate(-tread.packing);
                // What a hull turned over lies on top of all that, with stones of its own.
                float rubble = (.73+.55*cavities)*(1-.36*joint-.28*fine);
                float3 heap = scar.rgb*rubble;
                heap = lerp(heap,dot(heap,float3(.30,.59,.11))*float3(1.02,1,.95),.72*litter.stone)*litter.tone;
                albedo = lerp(albedo,dot(albedo,float3(.30,.59,.11))*float3(1.02,1,.95),.72*litter.stone)*litter.tone;
                float still = litter.stone*(1-pool);
                gloss = lerp(gloss,.30,still);
                float3 stroke = float3(seaUV.x,local.y,seaUV.y);
                float open = OpenSky(i.ground);
                // Scatter the top layer across the lip without raising the ground
                // or exposing ore beneath it. Keep the same grain as the cut face.
                float looseShare = max(cutShare, smoothstep(.08,.94,lipDust+.65*(pores-.5)*lipDust)*.88);
                [branch] if (looseShare>0)
                {
                    // The maps of the open ground lie flat and run down a wall
                    // in streaks. Its relief comes from the cut alone.
                    n = normalize(lerp(n,cutFace,cutShare*(1-smoothstep(.60,.85,cutFace.y))));
                    CutGround cut = FindCut(stroke,local,i.ground,n,texel,dist,i.cuttings,i.cutColumn);
                    n = normalize(n+cut.bump*looseShare);
                    albedo = lerp(albedo,cut.albedo*litter.tone,looseShare);
                    gloss = lerp(gloss,cut.gloss,looseShare);
                }
                // The bodies under the ground, and the blocks that they left standing. A
                // tool, a hull and a poured heap all open or cover the same ones.
                float dug = max(lump ? 0 : scar.a,cutShare), raised = Raised(i.ground);
                OreSkin crystal = (OreSkin)0;
                Vein vein = (Vein)0;
                if (i.ore.y>3.5)
                {
                    float3 axis = float3(i.ore.z,1-abs(i.ore.z)-abs(i.ore.w),i.ore.w);
                    if (axis.y<0) axis.xz = (1-abs(axis.zx))*(axis.xz<0 ? -1 : 1);
                    vein.axis = normalize(axis);
                    vein.ore = i.ore.y;
                    vein.grade = i.ore.x;
                    vein.bare = vein.marked = 1;
                    vein.fresh = lump ? 1 : 0;
                    vein.broad = Masses(local.yzx,3.125,footprint);
                }
                else [branch] if ((ground>0 || cutShare>0) && !lump && i.near!=0)
                {
                    // Nothing washes down the walls of a cut.
                    vein = Prospect(albedo,gloss,n,normalize(lerp(i.normal,float3(0,1,0),cutShare)),lerp(.66,1.24,cavities)*lerp(.84,1.16,lightGrain),
                        stroke,local,sunward.xz/max(.18,sunward.y),dist,dug,raised,i.near);
                    // In a wall the soil hides every body but the weathered ground of
                    // bauxite and nickel. Mirrors Lode.At.
                    if (cutShare>0 && vein.ore!=8 && vein.ore!=12)
                        vein.bare *= lerp(1,smoothstep(-.06,.05,i.ground.x-i.ground.y),cutShare);
                    // Rust and clay go down with the body, so the turned soil has their colour.
                    heap = lerp(heap,albedo,.6*vein.marked);
                    scar.rgb = lerp(scar.rgb,albedo,.6*vein.marked);
                }
                float spread = scar.a*(1-cutShare);
                albedo = lerp(albedo,heap,spread);
                gloss = lerp(gloss,lerp(.13+.35*_RainAmount,.30,still),spread);
                seep *= (1-hard)*(1-still)*(1-spread);
                #ifdef GROUND_PAINT
                // Exposed ore glints. A stain alone is baked into the material
                // until the regional blend needs its weight from 9 m onward.
                if (vein.bare>0 || (vein.marked>0 && dist>=8 && cutShare<1)) MARK
                #endif
                [branch] if (vein.bare>.01)
                {
                    OreLook look = Look(vein.ore);
                    look.hollow = look.body ? saturate((.98-i.weather.r)/.32) : 0;
                    crystal = OreFace(look,local,vein.axis,n,vein.broad,vein.grade,(1-.25*saturate(n.y)*step(ground,0)*(1-cutShare))*(1-.8*vein.fresh),
                        clamp(texel*6,.35,1.8),footprint);
                    if (i.ore.y == 4)
                    {
                        // Shards maps one quartz side to alpha 0..0.75. Keep
                        // the grain under the milky band and fray its edges.
                        float across = i.weather.a-.375+.045*(vein.broad.r-.5)+.025*(i.weather.r-.8);
                        float milk = 1-smoothstep(.065,.205,abs(across));
                        crystal.albedo = lerp(crystal.albedo, .72*crystal.albedo+float3(.56,.59,.62), milk);
                    }
                    // Dust and rust dull the open ground. Blocks and fresh holes keep their colours.
                    albedo = lerp(albedo,crystal.albedo*(.55+.62*i.weather.r)*(.72+.42*cavities),vein.bare*(1-.35*step(.001,ground)*(1-vein.fresh)));
                    gloss = lerp(gloss,crystal.gloss,vein.bare);
                    n = normalize(n+.8*vein.bare*crystal.bump);
                    crystal.shine *= vein.bare;
                    vein.marked = max(vein.marked,vein.bare);
                }
                float blend = island > .5 ? smoothstep(9,297,dist) : smoothstep(175,518,dist);
                float strandline = local.y-raised, distantSand = 0;
                // Carry the undisturbed band into the regional palette before the
                // overlap ends. Both meshes have averaged their storm layers by 100 m.
                float sandBlend = island>.5 && ground>.5 && dug==0 && raised==0 && vein.marked==0 && BroadSand() ? smoothstep(100,297,dist) : 0;
                // The depth offset separates the meshes. Storm layers follow the unbiased parent bed.
                strandline += i.pos.w*sandBlend;
                float grains = ground>0 && !lump ? BlackSand(Domain(ArcPoint(seaUV),_WorldVariant),strandline) : 0;
                grains *= 1-strandSand;
                float regionalSand = grains*MeanSandCover*sandBlend;
                grains *= lerp(smoothstep(.86,.97,i.normal.y)*(1-.15*turf),1,dug);
                // Waves only sorted the top of a beach. A bank is that sand mixed with the rest.
                grains *= smoothstep(1.2+2*grains,.8+2*grains,-raised)*(1-.6*smoothstep(.05,.30,raised));
                #ifdef GROUND_PAINT
                if (regionalSand>0) MARK
                float darkSand = 0;
                #endif
                [branch] if (grains>0)
                {
                    // Boots turn the dark layer up from under the pale one.
                    float lamina = grains*saturate(SandLaminae(float3(local.x,0,local.z),local.y,footprint)+.6*turned);
                    #ifdef GROUND_PAINT
                    darkSand = lamina;
                    #endif
                    float4 speck = Scatter(floor(local.xz*420));
                    float near = 1-smoothstep(3,9,dist);
                    float3 black = lerp(float3(.026,.024,.032),float3(.075,.062,.105),step(.86,speck.x)*near);
                    albedo = lerp(albedo,black*(.7+.6*lightGrain),lamina*.96);
                    // As Vesper's beach gives way to its regional colour, carry the
                    // deposit across without repeating the 20 m storm tile.
                    float distant = Highland(_WorldVariant) ? blend : 0;
                    distantSand = grains*distant;
                    vein.marked = max(vein.marked,lamina*(1-max(sandBlend,distant)));
                    vein.bare = max(vein.bare,lamina);
                    gloss = lerp(gloss,.08,lamina*(1-pool));
                    seep *= 1-lamina;
                    SandMirrors(crystal,lamina,pool,speck,near,n);
                }

                // Water in the pores darkens sand by half and rock by less.
                float soaked = max(Soaked(tide,block.r,puddle,spots),.8*seep);
                float porous = lerp(.36,.56,soil)*(1-.8*silt);
                albedo *= 1-porous*soaked;
                albedo = lerp(albedo,albedo*float3(.70,.86,.62),(1-ground)*soaked*smoothstep(.42,.70,mineral.g)*.8*_WorldLiving[(int)_WorldVariant]);
                gloss = WetGloss(gloss,tide,blanket,glaze);
                // Bubbles ride on the water and not down in the print below it.
                Lather foam = Foam(tide.foam,local.xz-tread.slide*tide.film,sunward,footprint);
                float3 lamps = 0;
                // Read the bank across two 4 m cells, underneath the grain.
                // Keep water, disturbed ground and steep rock on their own normals.
                float bankLight = 0;
                [branch] if (_BiomeLand>.5 && Highland(_WorldVariant) && island>.5 && ground>0 && !lump)
                    bankLight = ground*(1-saturate(dug+saturate(raised)+beach+pool+glaze+sunk+vein.marked))
                        *(1-smoothstep(.12,.32,length(upland.slope)));
                float snow = 0, lying = 0;
                [branch] if (SnowAbout(seaUV))
                {
                    // Every spot has its own snow, wherever the observer stands. South
                    // slopes and rock are bare first, hollows and woods last.
                    SnowMap fell = SnowAt(seaUV,local.y,normalize(i.normal));
                    lying = SnowDepth(fell,SnowWarmer(Domain(ArcPoint(seaUV),_WorldVariant),local.y,normalize(i.normal),
                        ground>0 ? i.cover.y : 1,woods,footprint,SnowSun(_WorldVariant)));
                    // The first flakes melt on stone, which keeps the warmth of the day.
                    lying = max(0,lying-.16*i.cover.y*saturate(1-lying));
                    // Thaw and rain leave the ground dark and full of water.
                    float soak = fell.wet*open*smoothstep(.55,.90,n.y)*(1-cutShare);
                    albedo *= 1-.8*porous*soak*(1-soaked);
                    gloss = max(gloss,.42*soak*(1-.6*turf)*smoothstep(.30,.62,.6*fell.wet+.4*split.g));
                    // Prints press it down and show the ground through a thin
                    // cover. The ship keeps off whatever fell while it stood here.
                    // Freshly torn ground has swallowed the old snow. New snow
                    // settles on its shelves and slides off its steep walls.
                    float depth = lying
                        *lerp(1,SnowSky(p,true),_Snow.z)
                        *lerp(1,.11*smoothstep(.60,.94,normalize(i.normal).y),max(scar.a,cutShare));
                    float3 dx = ddx(local), dy = ddy(local);
                    float pixel = max(length(dx),length(dy));
                    SnowSkin skin = SnowLies(depth,local,normalize(i.normal),float3(0,1,0),
                        float3(_AirMass.x,0,_AirMass.y)/max(.1,length(_AirMass.xy)),pixel);
                    skin.cover *= (1-saturate(2.5*wake))*open
                        *(1-.7*tread.packing*(1-saturate(depth)))*smoothstep(.15,.7,local.y+_SurfDomain.x);
                    float crust = saturate(.55*mineral.a+.45*gritBand.g);
                    [branch] if (Highland(_WorldVariant) && skin.cover>0)
                    {
                        float width = dist/max(1,_ScaledScreenParams.y);
                        float ribs;
                        WindCrust(seaUV,width,length(normalize(i.normal).xz),ribs);
                        float scour = WindScour(normalize(i.normal),seaUV,width)*ground*(1-cutShare);
                        // Below the rock scour threshold a windward lip loses
                        // some of its white cover. Leave the lee filled in.
                        float windward = dot(upland.slope,_CloudTrade.xz);
                        float swept = smoothstep(.018,.085,windward+.024*(ribs-.5));
                        scour = max(scour,.46*bankLight*swept*(1-smoothstep(0,.025,upland.hollow)));
                        albedo = lerp(albedo,basalt*shade*(.70+.57*cavities)*lerp(1,litter.tone,shatter*litter.stone),scour*skin.cover);
                        skin.cover *= 1-scour;
                        crust = lerp(crust,ribs,smoothstep(2,30,dist));
                    }
                    float3 bed = SnowRelief(dx,dy,normalize(i.normal),skin.height,pixel);
                    [branch] if (_WorldVariant==2)
                    {
                        // Take the slope before masking it so a print or a patch
                        // of bare ground cannot turn into a steep rim.
                        float crest;
                        float ripple = LumenRipple(local.xz,crest);
                        float exposed = smoothstep(.18,.65,depth)*smoothstep(.78,.96,normalize(i.normal).y)
                            *(1-saturate(woods+tread.packing))*(1-smoothstep(.06,.24,pixel));
                        float3 ribbed = SnowRelief(dx,dy,bed,ripple,0);
                        bed = lerp(bed,ribbed,exposed);
                        crust = lerp(crust,crest,.48*exposed);
                    }
                    bed.xz -= tread.slope+.10*(float2(split.a,gritBand.r)-.5)*(1-smoothstep(4,30,dist))
                        +.34*(float2(mineral.r,gritBand.a)-.5)*(1-smoothstep(40,160,dist));
                    snow = skin.cover;
                    #ifdef GROUND_PAINT
                    // Waves eat into it.
                    if (strand && snow>0) MARK
                    #endif
                    n = normalize(lerp(n,bed,snow));
                    // Old crust shows between the drifts as a duller, bluer white.
                    albedo = lerp(albedo,GroundSnowTint*lerp(float3(.80,.85,.91),1.06,crust)*lerp(1,float3(.80,.87,.95),.7*tread.packing),snow);
                    gloss *= 1-snow;
                    pool *= 1-snow;
                    seep *= 1-snow;
                    shade = lerp(shade,1,.7*snow);
                    litter.shade = lerp(litter.shade,1,snow);
                }

                // As on the distant hills, strengthen the tilt in sunlight and
                // take skylight out of hollows. Cache both after snow settles.
                [branch] if (bankLight>0)
                {
                    float gain = 3*rsqrt(1+225*dot(upland.slope,upland.slope));
                    n.xz -= upland.slope*(gain*bankLight);
                    n = normalize(n);
                    tread.sky *= 1-.48*bankLight*smoothstep(.002,.035,upland.hollow);
                }
                [branch] if (_PaneBedCount>0 && _WorldVariant==1 && island>.5 && !lump)
                    albedo = PanewortPaint(albedo,seaUV,arcX,arcY,1);
                #endif
                #ifdef GROUND_PAINT
                Kept kept;
                kept.colour = half4(sqrt(saturate(albedo)),gloss);
                kept.normal = PackNormalOctQuadEncode(n);
                kept.wear = half4(.5*shade,blanket,max(max(pool,glaze),.72*seep),cavities);
                kept.light = half4(tread.sun*litter.shade,litter.shade,tread.sky*shelter,meadow);
                // Melt and prints refresh with the tile. Glints and wind use the current eye and weather.
                kept.snow = half4(snow,saturate(lying),darkSand,grains);
                kept.far = GroundDistance(dist,0);
                return kept;
                #else
                float oil = 0;
                if (_OilSeep.w>0 && island>.5 && !lump && (ground>0 || Dug(i.ground)))
                    oil = SeepFilm(seaUV,i.normal.y,tread.height,tread.packing,albedo,gloss,n);
                meadow *= 1-oil;
                float wetRock = 0, hall = 0, pooled = 0;
                #ifndef GROUND_KEPT
                // Cuts in the tube are marked.
                float3 vault = stroke-_TubeOpening.xyz;
                [branch] if (_TubeOpening.w>0 && cutShare>0 && i.ground.w<1)
                {
                    float radius = length(vault.xz);
                    hall = 1-smoothstep(8,12,radius);
                    float2 way = _TubeMouth.xz;
                    float along = saturate(dot(vault.xz,way)/max(1,dot(way,way)));
                    float passage = 1-smoothstep(6,9,length(vault.xz-along*way));
                    float aboveSill = vault.y-_TubeMouth.y;
                    wetRock = max(hall,passage)*cutShare*(1-snow)*(1-i.ground.w)
                            * smoothstep(-.6,0,aboveSill)*(1-smoothstep(-.4,.6,vault.y));
                    // Successive flow levels leave a rolled lip on steep faces.
                    float wall = wetRock*(1-smoothstep(.38,.85,abs(n.y)));
                    float phase = 16*aboveSill+5*strata+3*block.r+.85*cavities;
                    float lip = sin(phase)+.32*sin(2*phase+strata);
                    n = normalize(n+float3(0,.095*wall*lip,0));
                    albedo *= lerp(1,float3(.47,.51,.54),wetRock)*(1+.105*wall*lip);
                    gloss = lerp(gloss,.58+.35*cavities,wetRock);
                    // From the passage the reflected opening falls short of the hall.
                    float water = smoothstep(.78,.96,normalize(i.normal).y)*smoothstep(3,4.4,-vault.y);
                    hall = lerp(hall,1-smoothstep(14,17,radius),water);
                    // In a pool hall the flat mirror belongs to the water.
                    pooled = water*hall*wetRock*(_TubeMouth.w>0 ? smoothstep(4,7,radius) : 1);
                    n = normalize(lerp(n,float3(0,1,0),.985*pooled));
                }
                #endif
                // Ferns past their last mesh, so the ground between the trees is not bare from the air.
                float3 fern = 0;
                float fernCover = 0;
                [branch] if (_BrushPatch.w>0 && ground>0 && island>.5 && !lump)
                {
                    float wet = max(max(upland.flow,saturate(-upland.cut)),smoothstep(.002,.035,upland.hollow));
                    // Match Habitat.Elevation for the upper fade. Shore clearance and the eye ray use sea altitude.
                    float elevation = Highland(_WorldVariant) ? LifeHeight(upland.rise) : local.y;
                    float2 brush = Brush(seaUV,local.y,elevation,normalize(float3(i.normal.x,max(.2,i.normal.y),i.normal.z)),
                        sunward,i.cover,wet,dist,fern);
                    float clear = (1-saturate(cutShare+scar.a))*(1-.85*snow)*(1-pool);
                    fernCover = brush.x*clear;
                    float beside = lerp(1,brush.y,clear);
                    grove *= beside;
                    sun.shadowAttenuation *= beside;
                    albedo = lerp(albedo,fern,fernCover);
                    gloss = lerp(gloss,.12,fernCover);
                }
                float3 reflection = reflect(-v,n);
                float sky = smoothstep(-.10,.13,reflection.y);
                float film = (1-snow)*saturate(max(gloss,_RainAmount*(.57-.30*blanket)));
                float f0 = lerp(lerp(.041,.021,film),.047,oil);
                float fresnel = F_Schlick(f0,saturate(dot(n,v)))*(1-sunk);
                // Upright sedges and rough gravel hide the sky reflected by the flat bed.
                fresnel *= 1-.78*meadow*(1-max(glaze,snow));
                float3 worldNormal = TransformObjectToWorldNormal(n);
                float3 daylight = GroundLight();
                float3 skyColor = lerp(daylight*float3(.017,.026,.043), StormReflection(reflection,1-gloss), sky);
                // Sheltering under the fuselage removes most of the reflected skylight.
                float covered = (1-smoothstep(1.4,2.8,abs(p.x))) * (1-smoothstep(5,7,abs(p.z))) * smoothstep(-5,-1,p.y);
                // Light scatters off suspended salt spray at grazing angles.
                float sheen = smoothstep(.05,.20,reflection.y) * (1-smoothstep(.35,.80,reflection.y));
                skyColor += daylight*float3(.18,.24,.31)*sheen*(.32+.76*cavities);
                float under = strand && above>0 ? max(0,tide.thickness) : 0;
                float3 diffuseSky = albedo*daylight*float3(.36,.46,.62);
                float exposure = (.38 + shade*.62) * (1-.88*covered)*shelter;
                float3 color = (skyColor*fresnel*(1-hall*wetRock)*(.48+.44*gloss)*(1-.65*blanket*(1-max(max(pool,glaze),.72*seep))) + diffuseSky)*exposure;
                // Keep dark soil above the toe of the film curve in clear daytime
                // shade. Ease off where reflected sky already lights the surface.
                // Cave tiles include intact hillside. Fade the fill at the cut itself.
                if (_WorldVariant==0 && cutShare<1 && under<=0)
                {
                    float clearDay = smoothstep(.04,.36,_LocalSun.x)*_LocalSun.z*(1-_LocalSun.w);
                    float shadow = (1-sun.shadowAttenuation)*ground;
                    // A stack has no soil cover. Its far face can see the sky even
                    // when the shadow map sees no blocker between it and the sun.
                    if (rock && ground==0 && !Dug(i.ground))
                    {
                        float facing = saturate(dot(worldNormal,sun.direction));
                        shadow = (1-sun.shadowAttenuation*facing)*(.5+.5*n.y);
                    }
                    shadow *= 1-covered;
                    float indirect = dot(color,float3(.2126,.7152,.0722))/.035;
                    // Limit the gain on very dark materials even in full shadow.
                    float fillGain = min(1.6,2.9/(1+indirect*indirect));
                    // Keep the low sun fill, but let the rocks cast deep shade at noon.
                    fillGain *= 1-.82*smoothstep(.32,.72,_LocalSun.x);
                    color += diffuseSky*(exposure*clearDay*shadow*fillGain*(1-cutShare));
                }
                color += wake*float3(.065,.14,.31)*(.34+.66*pool)*(cavities+.23);
                color *= open;
                // In a shallow cut, daylight still reaches the underside of the lip
                // via the opposite bank. Only the diffuse rock picks up that light.
                float bankBounce = cutShare*(1-open)*(1-smoothstep(2,5,CutDepth(i.ground)));
                color += albedo*daylight*float3(.075,.078,.084)*bankBounce;
                #ifndef GROUND_KEPT
                [branch] if (hall*wetRock>0)
                {
                    // Only the reflected ray can tell whether a patch mirrors the opening.
                    float aperture = ThroughRoof(vault,reflection);
                    float bounce = saturate(-vault.y/max(1,dot(vault,vault)))*_TubeOpening.w;
                    // Give daylight through the shaft more contrast against the suit lamp.
                    // Keep the night sky and the wet walls at their usual radiance.
                    float shaftGain = 1+11*pooled*smoothstep(0,.25,_LocalSun.x);
                    color += hall*wetRock*(skyColor*fresnel*aperture*shaftGain
                        + albedo*daylight*float3(.14,.19,.26)*bounce*(1-open));
                }
                #endif
                float smoothness = lerp(.18,.70,film);
                DielectricSurface surface = Dielectric(worldNormal,view,smoothness,f0*(1-sunk));
                color *= ao.indirectAmbientOcclusion*tread.sky;
                float beam = sun.shadowAttenuation;
                
                #ifdef GROUND_KEPT
                sun.shadowAttenuation *= tread.sun;
                #else
                sun.shadowAttenuation *= tread.sun*litter.shade;
                #endif
                if (under>0) sun.shadowAttenuation *= Caustic(local.xz,under,sunward,footprint);
                color *= .5+.5*litter.shade;
                color += SurfaceLight(sun,surface,worldNormal,view,albedo,0)*ao.directAmbientOcclusion;
                // Before local lamps, snow glints and ore highlights.
                color = MoonlitGround(color,dist);
                [branch] if (snow>.3)
                    color += sun.color*(sun.shadowAttenuation*9*snow*SnowGlint(local.xz,n,sunward,v,dist*1.25/max(1,_ScreenParams.y),dist));
                float3 facet = 0;
                crystal.shine *= 1-snow;
                if (crystal.shine>.002)
                {
                    facet = TransformObjectToWorldNormal(crystal.facet);
                    float3 oreSky = .30*skyColor + daylight*crystal.skySpread*smoothstep(.12,.76,_CloudLayer.z);
                    color += OreGlint(crystal,sun,worldNormal,facet,view)+oreSky*crystal.metal*(crystal.shine*open)*ao.indirectAmbientOcclusion;
                }

                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = p;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    // Wet rock already darkens the albedo. The reflection mask
                    // also covers stone crowns and cannot measure water depth.
                    float3 lampReturn = 0;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,p,half4(1,1,1,1),true);
                        // At arm's length a point lamp can overwhelm even dark ore.
                        // Soften incident light before the BRDF so facets keep their contrast.
                        float peak = max(lamp.color.r,max(lamp.color.g,lamp.color.b))*lamp.distanceAttenuation;
                        lamp.distanceAttenuation /= 1 + cutShare*max(0,peak-1)*.5;
                        lampReturn += SurfaceLight(lamp,surface,worldNormal,view,albedo,0)*ao.directAmbientOcclusion;
                        lamps += lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation*(.25+.75*saturate(dot(worldNormal,lamp.direction))));
                        if (crystal.shine>.002) lampReturn += OreGlint(crystal,lamp,worldNormal,facet,view);
                    LIGHT_LOOP_END
                    // Below the lip the walking beam, its bounce and the hand lamp
                    // can all hit one patch. Roll off their sum, keeping the hue.
                    float incident = max(lamps.r,max(lamps.g,lamps.b));
                    float excess = max(0,incident-1.4);
                    lampReturn *= 1-cutShare*excess*excess/(max(.001,incident)*(.45+excess));
                    // A mirror grain can still send a sharp flash back at the eye.
                    float highlight = max(lampReturn.r,max(lampReturn.g,lampReturn.b));
                    float over = max(0,highlight-.6);
                    color += lampReturn*(1-cutShare*over*over/(max(.001,highlight)*(.35+over)));
                #endif

                // Wind-driven spray collects at the foot of the escarpments.
                float streak = pow(saturate(veins + .28*seam),4);
                color += daylight * cliff * streak * float3(.036,.049,.066) * saturate(n.x);
                // Erosion faces and the ground beneath share one air column.
                // Normal-dependent fog made dark ridges look suspended in haze.
                color = lerp(color,FoamLight(daylight,_MainLightColor.rgb*beam*saturate(.25+.75*sunward.y),foam)+LampFoam(lamps,foam),foam.cover);
                float drift = SnowDrift(seaUV,lying,dist,v.y,dist*1.25/max(1,_ScreenParams.y));
                // The threads lie flat on the land. Down a steep wall they would run as
                // long flickering streaks, and in a hole the wind does not reach them.
                drift *= smoothstep(.80,.96,normalize(i.normal).y)*(1-max(scar.a,cutShare));
                color = lerp(color,GroundSnowTint*(daylight*.52+.45*sun.color*sun.shadowAttenuation*saturate(sunward.y+.15)),.45*drift);
                #ifndef GROUND_KEPT
                [branch] if (_TubeOpening.w>0 && sunward.y>.04 && cutShare>0 && length(vault.xz)<18)
                    color += .009*sun.color*cloudBeam*TubeLight(vault,v,dist,sunward);
                #endif
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,dist*.71,unity_FogColor.rgb);
                float seaFog = dist*_MarineFog.w;
                float fog = 1-exp(-min(36,seaFog*seaFog*lerp(.5041,1,blend)));
                float dry = 0;
                float3 horizon = 0;
                if (blend > 0)
                {
                    float3 slope = float3(i.normal.x,abs(i.normal.y),i.normal.z);
                    float footprint = dist/max(1,_ScaledScreenParams.y);
                    // The albedo blend leaves 1-mark of the regional colour.
                    // Divide out that weight so the two sand layers crossfade once.
                    float mark = .85*vein.marked;
                    float3 regional;
                    float3 cutRock = albedo;
                    float regionalFog = 1-exp(-min(36,seaFog*seaFog));
                    slope = ground>.5 ? slope : float3(1,0,0);
                    [branch] if (Highland(_WorldVariant))
                    {
                        float eye = max(.03,_SeaDistance+AirTangent(_WorldSpaceCameraPos).y);
                        regionalFog = HighlandFog(eye,local.y,seaFog,dry);
                        upland.height = local.y;
                        // A distant cut exposes the same hillside under the lip.
                        // Sample its colour with the original slope, keeping the
                        // broken face for light and the cut grain for loose stones.
                        // The close pass still dominates at flight height. Fade
                        // its pale stone and sky reflection together at the lip.
                        // A mineral stain can cover a hillside without exposing ore.
                        float rim = (1-smoothstep(1,4,abs(i.ground.x)))
                            *(1-i.ground.w)*(1-vein.bare)*step(0,i.ground.y);
                        blend = max(blend,rim*cutShare*smoothstep(24,85,dist));
                        fog = lerp(1-exp(-min(36,seaFog*seaFog*.5041)),regionalFog,blend);
                        slope = lerp(slope,normalize(float3(-upland.slope.x,1,-upland.slope.y)),rim*cutShare);
                        regional = UplandRock(ArcPoint(seaUV),footprint,seaUV,slope,upland,false,distantSand,float4(fern,fernCover));
                        float grain = .65+.55*saturate(dot(albedo,float3(2,3,1)));
                        cutRock = lerp(albedo,regional*grain,rim);
                    }
                    else regional = PlainRock(local.y,footprint,seaUV,slope,false,regionalSand/max(.15,1-mark));
                    if (island<.5 && ground<.5) regional*=.54;
                    regional = lerp(regional,albedo,mark);
                    float facing = dot(TransformObjectToWorldNormal(normalize(i.normal)),_MainLightPosition.xyz);
                    regional = lerp(lerp(regional,lerp(scar.rgb,albedo,vein.bare),scar.a),cutRock,cutShare);
                    if (!Highland(_WorldVariant)) regional = lerp(regional,fern,fernCover);
                    // The last contact triangles share the light from the
                    // hill map with the range mesh that continues them.
                    regional = Highland(_WorldVariant) ? HighlandLight(regional,facing,CloudBeam(p)*grove,upland)
                        : RegionalLighting(regional,facing,p);
                    regional = MoonlitGround(regional,dist)*lerp(1,open,cutShare);
                    horizon = HazeRadiance(PlanetVector(-v));
                    regional = lerp(regional,horizon,regionalFog);
                    lit = lerp(lit,regional,blend);
                }
                [branch] if (under>0)
                {
                    // Daylight on its way down and back up. The sea's own pass
                    // removes the share that all colours lose alike.
                    float3 loss = SeaExtinction(foam.cover);
                    float path = under*BentPath(v.y);
                    lit *= exp(-loss*under-(loss-min(loss.r,min(loss.g,loss.b)))*path);
                }
                lit = ExteriorAir(lit,p,dist,fog,blend);
                [branch] if (dist>400 && dry>0)
                    lit = HighlandDryAir(lit,horizon,dist,dry,_RiverTreeOn);
                return half4(DigLight(lerp(lit,sandColor,island*dune.share),p,dist),1);
                #endif
            }
