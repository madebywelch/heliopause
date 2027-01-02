Shader "Heliopause/Highland"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #pragma vertex Vert
        #pragma fragment Frag
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../SeaState.hlsl"
        #include "../../Shaders/AerialPerspective.hlsl"
        #include "../../Shaders/CloudShadow.hlsl"
        #include "../Regional.hlsl"

        float _RiverTreeOn;

        float RiverColumn(float2 arc, int level)
        {
            [loop] while (level<UPLAND_LEVELS-1 && UplandEdge(arc,level)<4*float(1u<<uint(level))) level++;
            float3 uv = UplandUV(arc,level);
            return (255*SAMPLE_TEXTURE2D_ARRAY_LOD(_UplandCover,sampler_LinearRepeat,uv.xy,uv.z,0).a-32)*.125;
        }

        struct Varyings
        {
            float4 pos : SV_POSITION;
            float3 world : TEXCOORD0;
            float column : TEXCOORD2;
            float3 arc : TEXCOORD1; // metres east and north of the ship, height
        };

        #include "../GroundRings.hlsl"

        Varyings Vert(float3 k : POSITION)
        {
            Varyings o;
            int level = int(k.y+.5);
            float slide;
            float3 vertex = RingPoint(k.xz,level,_GroundObserver.xz,slide,_UplandPhase[level].z);
            float2 arc = vertex.xy, at = arc-_GroundObserver.xz;
            float h = vertex.z;
            float extent = max(abs(at.x),abs(at.y));
            // Beyond Breakers the wet triangles themselves form the strip.
            // Share the contact diagonal and then the exact parent slide of
            // the bed. No extra mesh or overlapping sheets at junctions.
            o.column = -4;
            if (_FloorOrigin.z>.5 && extent<min(373,_GroundCoverage-5))
            {
                float stage;
                h = SeaBed(arc,stage).x;
                if (_RiverTreeOn>.5 && stage>0) o.column = stage-_SurfDomain.x-h;
            }
            else
            {
                float dig = extent<4000 ? FindExcavation(arc).delta : 0;
                if (_RiverTreeOn>.5 && extent<3800)
                {
                    o.column = RiverColumn(arc,level);
                    if (slide>0) o.column = lerp(o.column,RiverColumn(arc,level+1),slide);
                    if (o.column>-4) o.column -= dig;
                }
                h += dig;
            }
            o.column = lerp(o.column,-4,smoothstep(2200,3800,extent));
            h += max(0,o.column);
            o.arc = float3(arc,h);
            // Hold the ranges just beneath the ground that carries the player.
            // A four metre drop hides shallow water behind the contact
            // bed as Breakers fades. Keep its backing just below the sheet
            // through the last wet triangles, including the buried margin.
            float under = 4*(1-RegionalBlend(ContactRange(at,h)));
            if (_RiverTreeOn>.5 && o.column>-4) under = min(under,.05);
            h -= under;
            float2 turn = arc/_SphereOrigin.w, half2 = sin(turn*.5);
            float lat = _UplandGround.w*cos(turn.x)-_UplandGround.z*sin(turn.x), fall = 2*half2.y*half2.y;
            // Contact scenery counts a degree of longitude in full. Far
            // ground must meet the sphere that the sky draws.
            float north = lerp(1,lat,smoothstep(380,3200,length(at)))*sin(turn.y);
            float3 p = float3(sin(turn.x)+lat*_UplandGround.z*fall,-2*half2.x*half2.x-lat*_UplandGround.w*fall,north);
            p = p*(_SphereOrigin.w+h)+float3(0,h,0);
            o.world = TransformObjectToWorld(p);
            o.pos = TransformWorldToHClip(o.world);
            // The lens stops at seven kilometres. Past most of that keep the
            // depth just inside it, in order of distance.
            float edge = UNITY_NEAR_CLIP_VALUE*.2*_ProjectionParams.y/(1-_ProjectionParams.y/_ProjectionParams.z);
            o.pos.z = max(o.pos.z,edge);
            return o;
        }

        // How much of the pixel is ground of ours: not yet the sea, not the
        // contact mesh, not past the rim. Shores and the rim blend with the sky.
        float Coverage(Varyings i, float3 ray, float dist, float eye, float height)
        {
            float2 at = i.arc.xy-_GroundObserver.xz;
            // The sea has no depth out here. What lies past the horizon is
            // hidden by the water in front of it.
            float b = ray.y*(_SphereOrigin.w+eye), root = b*b-eye*(2*_SphereOrigin.w+eye);
            float sea = root>0 && b<0 ? eye*(2*_SphereOrigin.w+eye)/(sqrt(root)-b) : 1e9;
            return saturate(1.5-(dist-sea)/max(4,.004*dist))
                *saturate(.5+(height+_SurfDomain.x)/max(.05,fwidth(height)))
                *RegionalBlend(ContactRange(at,i.arc.z))
                *(1-smoothstep(.80,.98,length(at)/(RingReach*1024)))
                *(1-smoothstep(36000,58000,_TerrainFocus.z-_UplandGround.x));
        }

        float Footprint(float dist) { return dist*1.15/max(1,_ScreenParams.y); }

        // The map holds the shore more finely than the mesh does. Under the
        // player the two are the same ground.
        float Shoreline(Varyings i, float map)
        {
            float2 at = abs(i.arc.xy-_GroundObserver.xz);
            return lerp(i.arc.z,map,smoothstep(420,900,max(at.x,at.y))*(1-saturate(i.column*8)));
        }
        ENDHLSL

        // Depth first, drawn by ReliefView between the opaque scene and the sky.
        // The ranges then hide the sky and one another before anything costly
        // is shaded.
        Pass
        {
            Name "Mask"
            Tags { "LightMode"="RangeDepth" }
            ColorMask 0
            HLSLPROGRAM
            void Frag(Varyings i)
            {
                float3 sight = i.world-_WorldSpaceCameraPos;
                float dist = length(sight);
                float eye = max(.03,_SeaDistance+AirTangent(_WorldSpaceCameraPos).y);
                clip(Coverage(i,AirTangent(sight)/dist,dist,eye,Shoreline(i,UplandHeight(i.arc.xy,Footprint(dist))))-.999);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ground"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            // The mask laid down this very surface. Let rounding favour the colour.
            Offset -1,-1
            HLSLPROGRAM
            #pragma multi_compile_fragment _ _CLOUD_MARCH
            TEXTURE2D(_CloudMarch);
            TEXTURE2D(_CloudPassed); float4 _CloudPassed_TexelSize;

            float _PlainMountain;

            // Successive basalt flows form hard lips above softer, recessed beds.
            // Warp their height slowly so a bed can be followed across a spur.
            void MountainBeds(float3 q, Upland u, float footprint, float green, float3 grit, float joint,
                float split, float spur, float2 crags, float amount, inout float3 rock, inout float2 relief)
            {
                float warp = Field(q*.004)-.5;
                float level = u.height+38*warp+7*joint+2*split;
                float bed = Field(float3(q.xz*.009,level*.064));
                float fine = 1-smoothstep(1.6,6,footprint);
                float chips = 0;
                [branch] if (fine>0) chips = fine*(Field(RotateBand(q)*.14)-.5);
                float hard = smoothstep(.40,.61,bed+.27*split+.19*chips);
                float hollow = smoothstep(.02,.55,-u.cut-.38*spur-.48*joint-.22*split);
                float grade = length(u.slope);
                float wall = smoothstep(.35,.81,grade+.27*joint+.24*hard-.12*hollow);
                // Loose stone collects below cliffs at the angle of repose.
                float fan = smoothstep(.26,.55,grade)*(1-smoothstep(.63,.88,grade))
                    *smoothstep(.12,.58,hollow+.65*split+.32*chips);
                float3 basalt = lerp(float3(.041,.039,.038),float3(.164,.139,.113),hard);
                basalt *= 1+.52*joint+.46*split+.51*chips;
                // Reuse the mineral bands sampled by OpenSlope. Replacing its
                // colour with smooth fields alone erases fractures at river level.
                float3 face = lerp(rock,basalt*grit,.88*wall);
                face = lerp(face,float3(.166,.157,.137)*grit*(1+.86*chips+.36*split),.79*fan);
                // Broken green shelves climb higher in shelter. Use this site's
                // living cover and climate, even when the rock beneath is bare.
                float plants = green*(1-smoothstep(320,1050,u.rise+180*joint-130*hollow))
                    *(1-smoothstep(.40,.94,grade+.22*hard+.21*split-.16*hollow))
                    *(1-.8*fan);
                face = lerp(face,float3(.054,.096,.029)*lerp(1,grit,.55)*(1+.76*chips+.48*split),plants);
                rock = lerp(rock,face*(1-.48*hollow),amount);
                // Tilt hard courses into scarps and flatten the benches between.
                // The existing sun and sky light both through the survey shadow.
                relief += amount*(wall*(hard-.5)*.88*u.slope+(.23+.40*fan+.29*wall)*crags);
            }

            // The march passed through the ranges, which it cannot see. On Vesper it
            // meets single heaps that stand before a slope or behind it. How much of
            // the light from the ground their nearer part takes away.
            float CloudBefore(float2 uv, float dist, float gathered)
            {
                // One pixel in sixteen was marched, and no frame before smooths this.
                float2 wide = _CloudPassed_TexelSize.xy;
                float4 left = .25*(SAMPLE_TEXTURE2D_LOD(_CloudPassed,sampler_LinearClamp,uv+wide,0)
                                  +SAMPLE_TEXTURE2D_LOD(_CloudPassed,sampler_LinearClamp,uv-wide,0)
                                  +SAMPLE_TEXTURE2D_LOD(_CloudPassed,sampler_LinearClamp,uv+float2(wide.x,-wide.y),0)
                                  +SAMPLE_TEXTURE2D_LOD(_CloudPassed,sampler_LinearClamp,uv+float2(-wide.x,wide.y),0));
                float at = log2(max(dist,1)/2000)/log2(3.0);
                float open = at<0 ? lerp(1,left.x,saturate(1+at)) : at<1 ? lerp(left.x,left.y,at) : at<2 ? lerp(left.y,left.z,at-1) : lerp(left.z,left.w,saturate(at-2));
                // Where nothing stands behind the ground, the gathered image says the same
                // and is smooth. These few samples would lay a weave over the slope.
                float all = (1-open)/max(.004,1-left.w);
                return saturate(lerp(1-open,1-gathered,smoothstep(.80,.97,all)));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 sight = i.world-_WorldSpaceCameraPos;
                float dist = length(sight);
                float3 ray = AirTangent(sight)/dist;
                float2 arc = i.arc.xy;
                float footprint = Footprint(dist), eye = max(.03,_SeaDistance+AirTangent(_WorldSpaceCameraPos).y);
                float3 p = ArcPoint(arc);
                Upland u = ReadUpland(arc,normalize(p+float3(0,_SphereOrigin.w,0)),footprint);
                float surveyed = u.height;
                u.height = Shoreline(i,u.height);
                float coverage = Coverage(i,ray,dist,eye,u.height);
                clip(coverage-.004);

                // Scree changes reflected light. It cannot turn neighbouring
                // samples of the same grassy hillside into alternate bare rock.
                float2 crags = Crags(arc,u.height,u.slope,footprint);
                float3 up = normalize(float3(-u.slope.x,1,-u.slope.y));
                float green; float3 grit;
                float3 rock = UplandSurface(green,grit,p,footprint,arc,up,u,true);
                float2 relief = u.slope*(1+.6*smoothstep(3,20,footprint))+.16*crags;
                // The survey's cut is positive on ribs and negative in gullies.
                // Expose pale broken rock on steep shoulders between the contact
                // mesh and the planet. Leave valley soil and snow alone.
                float face = smoothstep(400,750,dist)*(1-smoothstep(10,30,footprint))
                    *smoothstep(35,150,u.rise)*(1-smoothstep(.67,.90,up.y))*(1-smoothstep(.15,.42,rock.g));
                // Gentler green hills only get the light of their spurs and gullies.
                // Highland.hlsl lays the bare ribs and wet floors on them.
                float hill = smoothstep(350,650,dist)*(1-smoothstep(10,30,footprint))
                    *smoothstep(15,50,u.rise)*(1-smoothstep(.965,.992,up.y))*(1-smoothstep(.20,.42,rock.g));
                // Preview cliffs already carry their own exposed mineral and wet joints.
                if (_SunFloor>.5) { face = 0; hill = 0; }
                // Use the four metre survey before ReadUpland starts to
                // blend in the coarser map, and before the shore meets the mesh.
                float near = smoothstep(328,640,UplandEdge(arc,0))*(1-smoothstep(2,5,footprint));
                // A shallow shoulder can rise just a metre in ten. Use the
                // same survey as the steeper spurs while it is in range.
                float shoulder = near*smoothstep(310,590,dist)*smoothstep(12,38,u.rise)
                    *smoothstep(.045,.115,length(u.slope))*(1-smoothstep(.21,.34,length(u.slope)))
                    *(1-smoothstep(.20,.42,rock.g));
                [branch] if (max(face,max(hill,shoulder))>0)
                {
                    float3 q = HighlandStonePoint(Domain(p,_WorldVariant),u.height);
                    float joint = Field(RotateBand(q)*.014)-.5;
                    float split = (Field(q*.041)-.5)*(1-smoothstep(4,12,footprint));
                    float spur = 0;
                    [branch] if (near>0)
                    {
                        const float radius = 32, d = radius/(4*UPLAND_SIZE);
                        float3 uv = UplandUV(arc,0);
                        float2 plus = float2(UplandTap(uv+float3(d,0,0)),UplandTap(uv+float3(0,d,0)));
                        float2 minus = float2(UplandTap(uv-float3(d,0,0)),UplandTap(uv-float3(0,d,0)));
                        // Pick out the sides of a spur across the fall of the hill.
                        float2 fall = (plus-minus)/(2*radius);
                        float2 across = float2(fall.y,-fall.x)*rsqrt(dot(fall,fall)+.04);
                        relief += near*(max(face,hill)*1.6*across*dot(across,u.slope)+face*.27*crags);
                        // Half a metre above the neighbouring ground matters
                        // here. Light the two flanks separately, even in woods.
                        float2 side = float2(fall.y,-fall.x)*rsqrt(dot(fall,fall)+.0025);
                        relief += shoulder*3.5*side*dot(side,u.slope);
                        float mean = .25*(plus.x+plus.y+minus.x+minus.y);
                        float convex = clamp((surveyed-mean)*1.65,-1,1);
                        rock *= 1+shoulder*(.50*convex+.36*joint+.19*split);
                        spur = near*clamp((surveyed-mean)/7,-1,1);
                        // On a steep hill the four-way mean mostly describes
                        // the skyline. Measure across the fall instead, so a
                        // gully can stay dark all the way up to the crest.
                        float fold = near*smoothstep(.24,.36,length(u.slope))
                            *(1-smoothstep(.48,.70,length(u.slope)))
                            *smoothstep(350,465,dist)*smoothstep(15,40,u.rise)
                            *(1-smoothstep(.20,.42,rock.g));
                        [branch] if (fold>0)
                        {
                            float2 flank = float2(fall.y,-fall.x)*rsqrt(dot(fall,fall)+.0025);
                            float3 offset = float3(flank*d,0);
                            float crossMean = .5*(UplandTap(uv+offset)+UplandTap(uv-offset));
                            float crown = clamp((surveyed-crossMean)*1.35+5*u.cut,-1,1);
                            // Light both the ground and the crowns above it.
                            relief += fold*4*flank*dot(flank,u.slope);
                            rock *= 1+fold*(.62*crown+.32*joint+.18*split);
                        }
                    }
                    float rib = smoothstep(-.12,.33,u.cut+.58*joint+.28*split+spur*.28);
                    rock *= 1-.39*face*smoothstep(.04,.52,-u.cut);
                    rock = lerp(rock,float3(.178,.169,.151)*(.94+.55*joint+.43*split),.65*face*rib);
                    // Rain leaves broken ledges exposed but stains the channels.
                    float ledge = smoothstep(-.08,.18,split+.45*joint+.38*spur);
                    rock *= 1+face*(.42*spur+.61*near*(ledge-.5));
                    float mountain = hill*smoothstep(38,112,u.rise)*smoothstep(.21,.44,length(u.slope))
                        *(1-smoothstep(4,11,footprint))*(1-smoothstep(.16,.35,rock.g));
                    [branch] if (mountain>0 && _PlainMountain<.5)
                        MountainBeds(q,u,footprint,green,grit,joint,split,spur,crags,mountain,rock,relief);
                }
                float3 normal = TransformObjectToWorldDir(normalize(float3(-relief.x,1,-relief.y)));
                float4 scar = ExcavatedStone(float3(arc.x,u.height,arc.y),footprint,-1,false,0);
                float beam = CloudBeam(i.world)*WillowShade(arc,u.height,up,TransformWorldToObjectDir(_MainLightPosition.xyz),GetMainLightShadowFade(i.world),dist);
                rock = HighlandLight(lerp(rock,scar.rgb,scar.a),dot(normal,_MainLightPosition.xyz),beam,u);
                float dry;
                float fog = HighlandFog(eye,u.height,dist*_MarineFog.w,dry);
                float3 horizon = HazeRadiance(PlanetVector(ray));
                float bank = max(.06,fwidth(i.column));
                [branch] if (i.column>-bank && _RiverTreeOn>.5)
                {
                    // Carry Breakers' rough Fresnel and reflected sky past
                    // contact range. The haze along the sightline comes later.
                    float3 reflected = reflect(ray,float3(0,1,0));
                    float incidence = saturate(reflected.y);
                    float roughness = .62;
                    float reflection = .021+.979*pow(1-incidence,5)*(1-.57*roughness);
                    float3 skyLight = MarineSky(reflected,roughness);
                    skyLight = lerp(GroundLight()*float3(.021,.051,.082),skyLight,smoothstep(-.18,.25,incidence));
                    float3 deep = lerp(float3(.034,.135,.128),float3(.010,.061,.074),smoothstep(0,3,i.column));
                    float3 water = HighlandLight(deep,_LocalSun.x,beam,u);
                    water = lerp(water,skyLight,reflection);
                    rock = lerp(rock,water,smoothstep(-bank,bank,i.column));
                }
                rock = ExteriorAir(lerp(rock,horizon,fog),i.world,dist,fog,1);

                if (_RiverTreeOn>.5)
                {
                    // Replace the grey dry-air term only. Integrate to this
                    // ridge using the mean density of the 9.6 km column.
                    // Blue scatters out sooner and the same share of the
                    // sun-facing sky scatters in. Rain and mist stay separate.
                    float column = dry*max(0,dist-400);
                    float3 depth = column*float3(.000018,.000033,.000056);
                    rock = lerp(rock,horizon,1-exp(-depth));
                }
                else
                {
                    // Short paths scatter mostly blue skylight. Multiple scattering
                    // in deep air tends back to the weather's own horizon colour.
                    float air = 1-exp(-dry*max(0,dist-400)/58000);
                    float daylight = smoothstep(-.08,.22,_LocalSun.x)*(1-saturate(_CloudLayer.z));
                    float3 sky = horizon*lerp(1,float3(.10,.38,1),daylight*(1-air));
                    rock = lerp(rock,sky,air);
                }
                #if _CLOUD_MARCH
                    // The sky marched this ray through the whole deck. Take the
                    // part of it that lies on this side of the ground.
                    float2 span = float2(min(eye,u.height),max(eye,u.height));
                    float part = saturate((min(span.y,_CloudLayer.y)-max(span.x,_CloudLayer.x))/max(1,_CloudLayer.y-_CloudLayer.x));
                    // Match the horizon at the actual render resolution.
                    float2 uv = i.pos.xy/_ScaledScreenParams.xy;
                    bool heaps = _WorldVariant==0;
                    float4 cloud = SAMPLE_TEXTURE2D_LOD(_CloudMarch,sampler_LinearClamp,uv,0);
                    [branch] if (heaps) part = CloudBefore(uv,dist,cloud.a);
                    [branch] if (part>0)
                    {
                        // Undo the march cutoff before shortening the path. A stored
                        // zero would otherwise hide even the nearest slope in full.
                        float trans = (cloud.a+CloudCutoff)/(1+CloudCutoff);
                        // Over the horizon the image holds the haze before far clouds as clear
                        // sky, so its own share would leave a line along the ranges there.
                        float clear = heaps ? 1-part : CloudTransmission(pow(trans,part));
                        rock = rock*clear+cloud.rgb*min((1-clear)/max(1e-3,1-cloud.a),1.6);
                    }
                #endif
                return half4(rock,coverage);
            }
            ENDHLSL
        }
    }
}
