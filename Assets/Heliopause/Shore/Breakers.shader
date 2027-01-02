Shader "Heliopause/Breakers"
{
    Properties
    {
        [HideInInspector] _RiverSurface ("Contact water", Float) = 0
        [HideInInspector] _HorizonBand ("Outer water", Float) = 0
        [HideInInspector] _SeaCompare ("Sea coverage test", Float) = 8
        [HideInInspector] _SeaWriteMask ("Sea coverage bit", Float) = 1
        [HideInInspector] _MainTex ("Previous displacement", 2D) = "black" {}
    }
    SubShader
    {
        // After all that can stand in the water, and still within the opaque
        // capture that the cockpit glass looks through.
        Tags { "Queue"="AlphaTest+40" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "ShoreReflection.hlsl"
        #include "HullWater.hlsl"
        #include "SeaState.hlsl"
        #include "Lens.hlsl"
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            // Only surviving sea samples mark bit 0. At a submerged outlet
            // the river fills uncovered samples even when swell and channel
            // project differently, without tinting the same rock twice.
            Stencil
            {
                Ref 1
                ReadMask 1
                WriteMask [_SeaWriteMask]
                Comp [_SeaCompare]
                Pass Replace
            }
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _DECK_WATER
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../Shaders/CloudShadow.hlsl"
            #include "../Shaders/TerrainNoise.hlsl"
            TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);
            #include "SeaOptics.hlsl"
            #include "PackIce.hlsl"
            #include "Ripples.hlsl"
            #include "Lamps.hlsl"
            float _HideRiverGlints;
            float _RiverTreeOn, _RiverSurface, _RiverActive, _HorizonBand, _MarineVisible, _RainAmount;
            #include "DeckSheet.hlsl"
            TEXTURE2D(_MarineLayer); SAMPLER(sampler_MarineLayer);
            float4 _FlightPosition, _SeaMinerals, _GroundObserver;
            float4 _PlungeFrame; // local origin, upstream direction divided by falls scale

            #include "GroundRings.hlsl"

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float2 gradient : TEXCOORD1;
                float2 crest : TEXCOORD2; // height, and the shore wave's part of it
                float2 seaUV : TEXCOORD3;
            };

            float Height(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_LinearClamp,uv,0).x;
            }

            float SeaRange()
            {
                return lerp(265,163,smoothstep(30,161,_FlightPosition.y+_GroundObserver.y));
            }

            Vertex Vert(float4 position : POSITION, float2 slope : TEXCOORD0)
            {
                Vertex o;
                #ifdef _DECK_WATER
                o.pos = DeckSurface(position.xz,o.gradient);
                float3 place = TransformWorldToObject(o.pos);
                o.seaUV = place.xz;
                o.crest = float2(place.y,0);
                o.positionCS = TransformWorldToHClip(o.pos);
                return o;
                #endif
                float3 p = position.xyz;
                if (_RiverSurface>.5)
                {
                    p.xz -= _FloorOrigin.xy;
                    o.seaUV = p.xz;
                    o.crest = float2(p.y,0);
                    // The last submerged row belongs to the sea. Settle
                    // downhill ripples as the two datums converge.
                    float inland = _RiverTreeOn>.5 ? smoothstep(0,.35,p.y) : 1;
                    o.gradient = slope*inland;
                    // ContactVertex rounds distant ridges. A narrow channel
                    // rises with its banks there. Preserve the water column
                    // by moving the drawn sheet with the bed, never the datum.
                    float bed = SeaBed(p.xz).x;
                    float rangeToBed = ContactRange(p.xz-_GroundObserver.xz,bed,_GroundObserver.y);
                    float rounding = ContactWeights(Highland(_WorldVariant),rangeToBed,min(_GroundCoverage,363)).x;
                    // At the mouth the sea grid stays on the wave datum.
                    rounding *= inland;
                    if (rounding>0 && UplandEdge(p.xz,0)>=4)
                        p.y += rounding*RidgeOffset(p.xz);
                    o.pos = TransformObjectToWorld(p);
                    o.positionCS = TransformWorldToHClip(o.pos);
                    return o;
                }
                p.xz += _GroundObserver.xz;
                o.seaUV = p.xz;
                // Both bands share one grid. Keep a triangle of overlap for
                // the same displaced seam and skip the spectrum elsewhere.
                float dist = distance(_WorldSpaceCameraPos,TransformObjectToWorld(p));
                float range = SeaRange();
                bool visible = _HorizonBand > .5
                    ? dist > .48*range-24 && dist < range+24
                    : dist < .48*range+24;
                float column = 0;
                float3 wave = 0;
                Surge surge = (Surge)0;
                if (visible) wave = SeaSurface(p.xz,column,surge);
                // The mesh may not dip below the bed. The water that the pixels
                // measure may, for they know the hollows.
                float dropped = surge.level-wave.x;
                float2 uv = p.xz*_SeaGrid.x+.5;
                if (visible && all(abs(uv-.5)<.5))
                {
                    float2 stepUV = float2(_SeaGrid.z,0);
                    float wash = saturate(column*.65);
                    if(_PackFrame.w>0) wash *= smoothstep(.5,.65,PackOpening(p.xz));
                    wave.x += Height(uv)*wash;
                    wave.yz += float2(Height(uv+stepUV)-Height(uv-stepUV),
                                      Height(uv+stepUV.yx)-Height(uv-stepUV.yx))
                                      * (.5*wash/max(.01,_SeaGrid.y));
                }
                p.y += wave.x;
                o.pos = TransformObjectToWorld(p);
                o.gradient = wave.yz;
                o.crest = float2(wave.x+dropped,surge.height);
                o.positionCS = TransformWorldToHClip(o.pos);
                return o;
            }

            // Pancakes of ice that the swell has ground round against each other, with
            // raised rims and dark water between them.
            float _SeaIce;
            float Floes(float2 p, float pixel, float share, out float raised)
            {
                raised = .5;
                float2 g = p/2.6, cell = floor(g);
                g += .16*sin(cell.yx*2.1+p.yx*.55);
                cell = floor(g);
                float first = 9, second = 9, tone = 0;
                [unroll] for (int k=0; k<9; ++k)
                {
                    float2 at = cell+float2(k%3-1,k/3-1);
                    uint2 id = (uint2)(int2)at;
                    float4 seed = HashCell(id.x*1597334677u+id.y*2798796415u+uint4(3u,59u,67u,113u));
                    float d = length(at+.5+.62*(seed.xy-.5)-g)-.20*seed.z;
                    if (d<first) { second = first; first = d; tone = seed.w; }
                    else second = min(second,d);
                }
                float gap = second-first, soft = clamp(pixel/2.6,.02,.6);
                float open = lerp(.62,.07,share);
                float floe = smoothstep(open-soft,open+soft,gap);
                raised = .30+.45*tone+.5*(1-smoothstep(open,open+.13,gap))*(1-smoothstep(.1,.5,pixel));
                return lerp(floe,.86*share,smoothstep(.5,2.2,pixel))*saturate(share*3);
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float dist = distance(_WorldSpaceCameraPos,i.pos);
                float range = SeaRange();
                // The outer band draws after the spherical sea in the skybox.
                // Keep the close water opaque for cockpit glass and reflections.
                float oceanFade = smoothstep(.48*range,range,dist);
                float fade = oceanFade;
                bool river = _RiverSurface>.5;
                if (river)
                {
                    // Fade before the last complete row of contact tiles.
                    float2 gap = abs(i.seaUV-_GroundObserver.xz);
                    fade = max(smoothstep(310,380,max(gap.x,gap.y)),smoothstep(430,620,dist));
                    if (_RiverTreeOn>.5)
                    {
                        float end = clamp(_GroundCoverage,1,363);
                        float reach = ContactRange(i.seaUV-_GroundObserver.xz,SeaBed(i.seaUV).x,_GroundObserver.y);
                        fade = smoothstep(max(end*.75,end-46),end,reach);
                    }
                }
                else clip(.5-abs(_HorizonBand-step(.48*range,dist)));
                clip(.99999-fade);
                ClipAtLens(i.pos,i.gradient);
                #ifdef _DECK_WATER
                float3 swell = SeaSurface(i.seaUV);
                float4 sheet = DeckSheet(i.pos,swell.x+SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_LinearClamp,i.seaUV*_SeaGrid.x+.5,0).x-i.crest.x);
                i.gradient = lerp(i.gradient,swell.yz,sheet.w);
                float cover = sheet.x, veil = 1, contactDistance = lerp(.5,WaterHullDistance(i.pos),sheet.w);
                #else
                float contactDistance, cover = SeaCover(i.pos,contactDistance), veil = 1;
                #endif
                // The sky is drawn later. With no metal close behind it a soft edge would
                // keep a hole of the clear colour, so there it is sharp and hides all.
                [branch] if (cover*veil<1)
                {
                    float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                    float metal = LinearEyeDepth(LoadSceneDepth(uint2(screen*_CameraDepthTexture_TexelSize.zw)),_ZBufferParams);
                    if (dist*(metal/max(.01,-TransformWorldToView(i.pos).z)-1)>1) { cover = step(.5,cover); veil = 1; }
                }
                cover *= veil;
                clip(cover-.004);
                float standing;
                float3 bed = SeaBed(i.seaUV,standing);
                #ifndef _DECK_WATER
                if (_RiverActive>.5)
                {
                    // A swell projects past or short of the flat river edge.
                    // Keep sea triangles under the lip where the bed is already
                    // flooded, so a grazing ray cannot slip between the grids.
                    float overlap = _RiverTreeOn>.5 ? .02*smoothstep(0,.35,-_SurfDomain.x-bed.x) : 0;
                    clip(river ? standing-.001 : .001+overlap-standing);
                }
                #endif
                float2 coast = Coast(i.seaUV);
                float column = standing-_SurfDomain.x-bed.x;
                // Beyond the displaced grid the sky already draws the sea.
                // Meet its coverage before the last river triangle, but only
                // where the bed is submerged even without the river.
                if (river && _RiverTreeOn>.5)
                {
                    float outlet = (1-smoothstep(.001,.45,standing))*smoothstep(0,.35,column-standing);
                    fade = max(fade,oceanFade*outlet);
                    clip(.99999-fade);
                }
                float pixel = max(length(ddx(i.seaUV)),length(ddy(i.seaUV)));
                // The grid is too coarse for the front of a breaker. Take the
                // shore wave from the exact place, as the ground does.
                Surge surge = ShoreWave(i.seaUV,column,coast);
                float2 lift = 0;
                [branch] if (coast.x<44 && dist<90 && column<9)
                {
                    float e = max(.12,.8*pixel);
                    float2 x = i.seaUV+float2(e,0), z = i.seaUV+float2(0,e);
                    lift = float2(ShoreWave(x,standing-_SurfDomain.x-SeaBed(x).x,Coast(x)).height,
                                  ShoreWave(z,standing-_SurfDomain.x-SeaBed(z).x,Coast(z)).height)-surge.height;
                    lift /= e;
                }
                // The clip chooses the mesh, not the water's appearance.
                // Match Shoreline.Survey across the last 1.5 m of fall.
                // Leave the current at its contact height even under foam.
                float seaShare = river ? (_RiverTreeOn>.5 ? 1-smoothstep(0,1.5,standing) : 0) : 1;
                if (river) surge.height = 0;
                lift *= seaShare;
                Stir wade = FindStir(i.seaUV);
                float elevation = i.crest.x-i.crest.y+surge.height+wade.height-standing;
                float fine = dist<120 ? FineBed(i.seaUV+_WaveOffset.zw,dist*1.25/max(1,_ScreenParams.y)).x : 0;
                float depth = column+elevation-fine;
                clip(depth-.004);
                float4 wake = SAMPLE_TEXTURE2D(_SeaWake,sampler_LinearClamp,i.seaUV*_SeaGrid.x+.5);
                #ifdef _DECK_WATER
                wake = lerp(float4(0,0,sheet.y,0),wake,sheet.w);
                #endif
                float jets = saturate(-wake.w*2.3);
                float churn = saturate(.24*abs(wake.y)+wake.z);
                float3 v = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(i.pos));
                // WaterSlope spans two four-metre cells. A sample above the
                // sill can tilt the reflection several triangles into the
                // level pool. Use Relief's flat stage below z = -3, fading
                // back to the river before the carved reach ends at 18 by 20.
                if (river && any(_PlungeFrame.zw != 0))
                {
                    float2 delta = i.seaUV-_PlungeFrame.xy;
                    float x = dot(delta,float2(_PlungeFrame.w,-_PlungeFrame.z));
                    float z = dot(delta,_PlungeFrame.zw);
                    float pool = (1-smoothstep(12,18,abs(x)))*smoothstep(-20,-14,z)
                               * (1-smoothstep(-5,-3,z));
                    i.gradient *= 1-pool;
                    // A tilted bank triangle also changes ddx/ddy of seaUV
                    // abruptly. Project the neighbouring view rays onto a
                    // horizontal plane at this hit for the ripple filter.
                    float3 dx = ddx(v), dy = ddy(v);
                    float2 raySlope = v.xz * (v.y < 0 ? -1 : 1) / max(.001,abs(v.y));
                    float flatPixel = dist*max(length(dx.xz-raySlope*dx.y),length(dy.xz-raySlope*dy.y));
                    pixel = lerp(pixel,flatPixel,pool);
                }
                float3 wave = float3(elevation,i.gradient+lift);
                // Close to the hull preserve the simulation, including its wake.
                // Farther out replace the coarse grid's interpolated slopes.
                float analytic = smoothstep(26,64,dist)*smoothstep(.4,3,column)*seaShare;
                [branch] if (analytic>0)
                {
                    float3 packets = SeaPackets(i.seaUV,pixel,column,dist,ArcPoint(i.seaUV))*sqrt(saturate(2*coast.y));
                    packets.yz += lift;
                    wave = lerp(wave,packets,analytic);
                }
                // Advect two overlapping lengths of broken water downhill.
                // Restart each when invisible so a bend cannot stretch forever.
                float bubbles = 0;
                [branch] if (river)
                {
                    float grade = length(i.gradient);
                    float2 down = -i.gradient/max(.001,grade);
                    float fall = smoothstep(.12,.57,grade);
                    float run = smoothstep(.002,.03,grade);
                    float2 q = i.seaUV+_WaveOffset.zw;
                    float2 age = frac(_Time.y*.8+float2(0,.5))-.5;
                    float2 travel = down*run*(1.35+5*fall);
                    float4 a = Grain(q-age.x*travel,543,.29,pixel);
                    float4 b = Grain(q-age.y*travel,543,.29,pixel);
                    float4 grain = lerp(a,b,abs(2*age.x));
                    wave.yz += run*.24*(grain.ra-.5);
                    // Long strands pass over the lip and break up at the foot.
                    float travelY = standing*.19+_Time.y*1.15;
                    float alongX = Grain(float2(q.y,travelY)+.14*grain.ra,1281,.45,pixel).g;
                    float alongZ = Grain(float2(q.x,travelY)+.14*grain.ra,1281,.45,pixel).g;
                    float veil = lerp(alongX,alongZ,down.y*down.y);
                    bubbles = saturate(fall*(.52+.44*veil+.26*(grain.b-.5))+
                        run*.44*smoothstep(.57,.84,grain.g)*(1-smoothstep(.2,.85,depth)));
                }
                wave.yz += wade.slope;
                SeaSkin skin = WaterFacet(i.seaUV,wave,pixel,churn,coast.y);
                if (_RainAmount>0 && dist<16)
                {
                    float2 q = i.seaUV+_WaveOffset.zw;
                    float2 splash = (Rings(q*4,_SeaWind.xz)+Rings(q.yx*5+12.3,_SeaWind.xz))*_RainAmount*(1-smoothstep(4,16,dist));
                    skin.n = normalize(skin.n+float3(splash.x,0,splash.y)*1.1);
                }
                // A facet that faces away is hidden by its own crest.
                skin.n = normalize(skin.n+v*max(0,.08-dot(skin.n,v)));
                float3 r = reflect(-v,skin.n);
                float3 sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
                #ifdef _DECK_WATER
                // A crest this high over the open sea would break. This water lies on a deck.
                skin.breaking *= sheet.w;
                #endif
                float4 shadowCoord = TransformWorldToShadowCoord(i.pos,false);
                Light beam = GetMainLight(shadowCoord,i.pos,half4(1,1,1,1),true,false);
                beam.shadowAttenuation *= CloudBeam(i.pos);
                float3 illumination = GroundLight()*(.64+.36*beam.shadowAttenuation);
                float3 sky = WaterSky(skin,r,illumination,1-smoothstep(10,45,dist));
                float3 minerals = _SeaMinerals.w > 0 ? _SeaMinerals.rgb : float3(1,1,1);
                // Rough reflection of the nearest hull station. Its footprint
                // changes with the actual view and the local facet normal.
                float3 reflected = TransformObjectToWorldDir(r);
                float3 station = float3(0,1.2,clamp(i.pos.z,-5.7,4.8));
                float along = clamp(dot(station-i.pos,reflected),0,15);
                float3 hit = i.pos+reflected*along;
                float shade = (1-smoothstep(-.1,.84,WaterHullDistance(hit)))*smoothstep(0,.91,along);
                sky = lerp(sky,float3(.007,.012,.019),shade);
                float contact = (1-smoothstep(.015,.42,contactDistance))*(.16+.52*churn);
                float3 incident = _MainLightColor.rgb*beam.shadowAttenuation;
                // The sight bends down as it enters and meets the bed much
                // sooner than a straight line would. Step after it.
                float3 below = refract(-v,skin.n,.75);
                below.y = min(-.4,below.y);
                float2 bent = below.xz/-below.y, foot = i.seaUV;
                float sunk = depth;
                [branch] if (depth<9)
                    for (int k=0; k<2; ++k)
                    {
                        foot = i.seaUV+bent*sunk;
                        sunk = clamp(standing-_SurfDomain.x-SeaBed(foot).x+elevation,.5*depth,3*depth);
                    }
                // Boots, wheels, stems and rocks stand between it and the bed.
                // Nothing moves their picture, so follow the straight line.
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                float raw = SampleSceneDepth(screen);
                float path = dist*(LinearEyeDepth(raw,_ZBufferParams)/max(.01,-TransformWorldToView(i.pos).z)-1);
                float3 behind = TransformWorldToObject(i.pos)-v*path;
                bool ground = raw!=UNITY_RAW_FAR_CLIP_VALUE;
                // Its foot fades into the bed, which refraction has lifted by a
                // share of the depth. In the shallows that is next to nothing.
                float lifted = clamp(.5*depth,.12,1);
                float solid = ground && path<30 ? smoothstep(.05*lifted,.24*lifted,behind.y-_SurfDomain.x-SeaBed(behind.xz).x-.01*dist) : 0;
                // At a river lip the straight ray can clear the bank and hit
                // ground far below the refracted bed. Even a rock there must
                // not show through the sand in front of it.
                float hitDepth = path*saturate(v.y);
                if (river) solid *= 1-smoothstep(.05,.25,hitDepth-sunk);
                float footprint = dist*1.25/max(1,_ScreenParams.y);
                float2 place = i.seaUV+_WaveOffset.zw;
                Suds suds = SurfFoam(surge,i.seaUV,depth,-column);
                suds.roller *= seaShare;
                suds.lace *= seaShare;
                // Water leaves a rim on anything that breaks its surface, wider
                // and torn where more foam drifts against it.
                float rim = solid*(1-smoothstep(.01,.05+.22*Grain(place+suds.laceAt,1327,.4,footprint).g,path))*smoothstep(.10,.40,depth)*saturate(surge.reach*5)*seaShare;
                #ifdef _DECK_WATER
                rim = 0;
                #endif
                suds.rim = .8*wade.foam;
                suds.rimAt = 0;
                suds.lace += .40*rim*(1-suds.lace);
                Lather froth = Foam(suds,place,sun,footprint);
                Lather foam = Over(froth,Whitecap(skin,max(wake.z*(1-.77*jets),contact)));
                if (river)
                {
                    Lather air = { bubbles, .35+.62*bubbles, 1 };
                    foam = Over(air,foam);
                }
                float3 loss = SeaExtinction(max(froth.cover,.4*churn));
                if (river)
                {
                    // Absorb blue along both legs of the light path. The bed
                    // stays clear at the edge and the reflected sky is separate.
                    float lowland = LowlandRiver(standing,_WorldVariant);
                    loss *= lerp(float3(1,1,1),float3(1,.84,2.6),lowland);
                    minerals *= lerp(float3(1,1,1),float3(1,1.55,.32),lowland);
                }
                float3 clear = exp(-loss*max(0,lerp(sunk/-below.y,hitDepth*BentPath(v.y),solid)));
                Lamplight lamps = (Lamplight)0;
                [branch] if (dist<110)
                    lamps = FindLamps(i.pos,screen,TransformObjectToWorldDir(skin.n),GetWorldSpaceNormalizeViewDir(i.pos),lerp(420,60,skin.roughness));
                WaterLook look = WaterRadiance(skin,v,sun,incident,illumination,minerals,sky,clear,foam,lamps.matt/(1+.05*max(lamps.matt.r,lamps.matt.g)));
                // Small wind ripples resolve the sun into individual flashes.
                // Keep the broader reflection for the sky and distant water.
                [branch] if (river && pixel<.18 && sun.y>0 && _HideRiverGlints<.5)
                {
                    float breeze = smoothstep(0,3,_SeaWind.w);
                    float resolved = 1-smoothstep(.045,.18,pixel);
                    float2 tilt = skin.ripple*(.48+.52*breeze);
                    float3 facet = normalize(skin.n-float3(tilt.x,0,tilt.y));
                    float facing = saturate(dot(facet,v));
                    float alignment = saturate(dot(reflect(-v,facet),sun));
                    // Widen the highlight as a pixel spans more of a ripple.
                    float width = .00038+.22*pixel*pixel;
                    float flash = width/(width+1-alignment);
                    float strength = smoothstep(.001,.04,standing)*resolved*(.2+.8*breeze);
                    strength *= smoothstep(0,.12,facing)*saturate(dot(facet,sun))*(1-foam.cover);
                    look.light += incident*(strength*flash*flash*(.008/width));
                }
                look.light += lamps.glint*(1-foam.cover);
                float3 water = look.light;
                // In a hand's depth the ground's own picture has hardly moved.
                float bedDepth = river && ground ? max(depth,hitDepth) : depth;
                float bare = ground ? lerp(1-smoothstep(.05,.26,bedDepth),1,solid) : 0;
                float best = max(look.through.r,max(look.through.g,look.through.b));
                [branch] if (bare<1 && best>.012)
                {
                    float3 reaching = incident;
                    #ifndef _DECK_WATER
                    // What grows or stands under water shades the bed, not the surface.
                    float close = (1-smoothstep(24,36,dist))*(1-smoothstep(2,3,sunk));
                    [branch] if (close>0)
                    {
                        float3 sand = TransformObjectToWorld(float3(foot.x,SeaBed(foot).x+_SurfDomain.x+.02,foot.y));
                        float shaded = GetMainLight(TransformWorldToShadowCoord(sand,false),sand,half4(1,1,1,1),true,false).shadowAttenuation*CloudBeam(sand);
                        reaching = _MainLightColor.rgb*lerp(beam.shadowAttenuation,shaded,close);
                    }
                    #endif
                    water += (1-bare)*look.through*SeaFloor(foot+_WaveOffset.zw,sunk,sun,reaching,illumination,lamps.matt/(1+.12*max(lamps.matt.r,lamps.matt.g)),loss,footprint);
                }
                // The ground has already lost what one colour loses more than another.
                float glass = bare*best;
                // The camera sees submerged bodies through the actual facets.
                // Keep the reflection at grazing angles and lose transmission
                // as the optical path length or entrained air increases.
                [branch] if (_MarineVisible>.5 && dist<100 && v.y>0)
                {
                    // Avoid dragging nearby surfaces across the waterline on a
                    // steep facet. Keep reflection and depth at the actual hit.
                    float3 tilt=TransformWorldToViewDir(TransformObjectToWorldDir(float3(skin.n.x,0,skin.n.z)));
                    float2 bend=tilt.xy*float2(.016,-.016)*saturate(12/max(1,dist))*smoothstep(.012,.28,contactDistance);
                    float4 body=SAMPLE_TEXTURE2D(_MarineLayer,sampler_MarineLayer,screen+bend);
                    if(body.a>dist)
                    {
                        float swum=body.a-dist;
                        float entry=saturate(dot(v,skin.n));
                        float clarity=(1-pow(1-entry,4))*(1-saturate(foam.cover*1.26+jets*.82));
                        float3 through=exp(-float3(.20,.096,.068)*swum)*clarity;
                        water=lerp(water,body.rgb,through);
                        glass*=1-max(through.r,max(through.g,through.b));
                    }
                }
                float3 submerged = illumination*float3(.006,.052,.081)*
                    (.37+.85*saturate(-dot(skin.n,v))+.4*skin.cells);
                // A thin wash aboard a vessel is separate from the pack.
                #ifdef _DECK_WATER
                bool onDeck=_PackFrame.w>0;
                #else
                bool onDeck=false;
                #endif
                [branch] if (_SeaIce>.004 && !onDeck)
                {
                    float2 at=place;
                    float3 tint=IceTint;
                    float sealedIce=1, broken=0, raised;
                    if(_PackFrame.w>0)
                    {
                        float2 fold=Grain(place.yx,13,.15,footprint).ra;
                        float4 snow=Grain(place*float2(1,1.66)+fold*3,41,.48,footprint);
                        float4 frost=Grain(place+.26*snow.ra,487,.41,footprint);
                        float4 flakes=Grain(place.yx,4019,.72,footprint);
                        at+=.86*(snow.ra-.5)+.32*(frost.ra-.5)+.065*(flakes.ra-.5);
                        // Shallow cracks in the pack have a thin blue skin.
                        // Broken rims expose much darker water and loose chips.
                        float gap=PackOpening(i.seaUV);
                        broken=1-smoothstep(.03,.34,abs(gap-.39));
                        sealedIce=1-smoothstep(.44,.56,gap+.10*broken*(flakes.b-.25));
                        float drifts=smoothstep(.25,.69,.7*snow.r+.3*frost.r+.16*(flakes.a-.5));
                        tint*=lerp(float3(.48,.67,.80),float3(1.12,1.15,1.18),drifts);
                        tint*=.91+.16*flakes.r;
                        tint+=broken*IceTint*(.22+.54*frost.b+.33*flakes.a);
                        submerged=lerp(submerged,.21*illumination*tint,sealedIce);
                    }
                    float floe = Floes(at,footprint,_SeaIce,raised);
                    float3 level = normalize(float3(-.35*wave.y,1,-.35*wave.z));
                    float3 lit = GroundLight()*.60+.47*incident*saturate(dot(level,sun));
                    if(_PackFrame.w>0)
                    {
                        tint*=lerp(float3(.58,.77,.85),1,floe);
                        lit=lit*(.6+.4*beam.shadowAttenuation)+.48*lamps.matt;
                        raised+=.24*broken;
                        floe=sealedIce;
                    }
                    else floe*=smoothstep(.03,.25,depth)*(1-.85*churn);
                    water = lerp(water,tint*(.80+.42*raised)*lit,floe);
                    glass *= 1-floe;
                }
                float occlusion = (1-smoothstep(.015,1.1,contactDistance))*smoothstep(-4,0,i.pos.y);
                water *= 1-.40*occlusion;
                water += jets*float3(.017,.055,.18)*(.48+skin.cells);
                // A crest that stands above the eye still shows its outer face.
                float seen = smoothstep(-.07,.04,max(v.y,dot(skin.n,v)));
                water = lerp(submerged,water,seen);
                // Fade to the ground or the outer sea only where already drawn.
                // Before the sky pass, empty pixels need the full SeaFloor above
                // or our depth write traps the camera clear colour at the shore.
                float edge = ground || _HorizonBand>.5 ? smoothstep(.02,.08,depth) : 1;
                float opacity = (1-glass*seen)*edge;
                water *= edge/max(.001,opacity);
                float extinction = dist*_MarineFog.w;
                float haze = 1-exp(-min(36,extinction*extinction));
                opacity *= (1-fade)*cover;
                return half4(ExteriorAir(lerp(water,HazeRadiance(PlanetVector(-v)),haze),i.pos,dist,haze,1)*opacity,opacity);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Displacement"
            Tags { "LightMode"="SeaSimulation" }
            ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex StepVert
            #pragma fragment StepFrag
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float4 _SeaStep, _SeaVelocity;
            float4x4 _SeaToShip;

            float4 StepVert(float4 position : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(position.xyz);
            }

            // Height, vertical speed, aeration and equilibrium displacement.
            float4 History(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv,0);
            }
            float Residual(float2 uv)
            {
                float4 s = History(uv);
                return s.x-s.w;
            }

            float4 StepFrag(float4 pixel : SV_POSITION) : SV_Target
            {
                float2 uv = pixel.xy*_SeaGrid.z;
                float2 tangent = (uv-.5)/_SeaGrid.x;
                // A hull or a jet over the beach works the sheets that run up it.
                if (SeaThickness(tangent) <= 0) return 0;
                float3 ship = mul(_SeaToShip,float4(tangent.x,SeaSurface(tangent).x,tangent.y,1)).xyz;
                float across;
                float jet = WakePressure(ship,across);
                float shell = WaterHullDistance(ship);
                float immersion = 1-smoothstep(-.15,1.05,shell);
                float impact = saturate((length(_SeaVelocity.xz)*.52+abs(_SeaVelocity.y))/9);
                float displacement = immersion*(.13+.48*impact)-.78*jet;

                // Reproject the previous state into the new tangent origin.
                // A damped wave transports changes in pressure away from their
                // source. The absorbing edge keeps waves from reflecting back.
                float2 old = uv+_SeaStep.xy;
                float dt = _SeaStep.z;
                float4 last = History(old);
                float2 dx = float2(_SeaGrid.z,0);
                float error = last.x-last.w;
                float laplace = (Residual(old+dx)+Residual(old-dx)+Residual(old+dx.yx)
                    +Residual(old-dx.yx)-4*error)/(_SeaGrid.y*_SeaGrid.y);
                float speed = (last.y + dt*(16*laplace-6*error))*exp(-2.25*dt);
                float height = clamp(last.x+dt*speed,-1.25,.95);
                float agitation = max(0,abs(speed)-.14);
                float energy = jet*5.6 + .72*agitation + immersion*(.55+impact*5);
                float foam = saturate(last.z+dt*((1-last.z)*energy-.58*last.z));
                float edge = 1-smoothstep(.39,.49,max(abs(uv.x-.5),abs(uv.y-.5)));
                return float4(height,clamp(speed,-9,9),foam,displacement)*edge;
            }
            ENDHLSL
        }
    }
}
