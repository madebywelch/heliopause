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

        struct Varyings
        {
            float4 pos : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 arc : TEXCOORD1; // metres east and north of the ship, height
        };

        static const float Reach = 128; // cells from the eye to the rim of a ring

        // A vertex is a whole number of steps from the eye. It stands on its
        // ring's own lattice, slides onto the next one near the rim, and so
        // meets the coarser ring there without a crack.
        Varyings Vert(float3 k : POSITION)
        {
            Varyings o;
            int level = int(k.y+.5);
            float s = 4*float(1u<<uint(level));
            float2 focus = _UplandPhase[level].xy*s+_GroundObserver.xz;
            float2 at = k.xz*s-(focus-floor(focus/s)*s);
            float2 odd = abs(fmod(round((at+focus)/s),2));
            float slide = level<8 ? smoothstep(.76*Reach*s,.96*Reach*s,max(abs(at.x),abs(at.y))) : 0;
            at -= odd*s*slide;
            float2 arc = at+_GroundObserver.xz;
            float h = UplandStand(arc,level);
            if (slide>0) h = lerp(h,UplandStand(arc,level+1),slide);
            float extent = max(abs(at.x),abs(at.y));
            if (_FloorOrigin.z>.5 && extent<min(373,_GroundCoverage-5)) h = SeaBed(arc).x;
            else if (extent<4000) h += FindExcavation(arc).delta;
            o.arc = float3(arc,h);
            // Hold the ranges just beneath the ground that carries the player.
            h -= 4*(1-RegionalBlend(ContactRange(at,h)));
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
                *(1-smoothstep(.80,.98,length(at)/(Reach*1024)))
                *(1-smoothstep(36000,58000,_TerrainFocus.z-_UplandGround.x));
        }

        float Footprint(float dist) { return dist*1.15/max(1,_ScreenParams.y); }

        // The map holds the shore more finely than the mesh does. Under the
        // player the two are the same ground.
        float Shoreline(Varyings i, float map)
        {
            float2 at = abs(i.arc.xy-_GroundObserver.xz);
            return lerp(i.arc.z,map,smoothstep(420,900,max(at.x,at.y)));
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
                float eye = max(.03,_WaterPlane.w+AirTangent(_WorldSpaceCameraPos).y);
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

            half4 Frag(Varyings i) : SV_Target
            {
                float3 sight = i.world-_WorldSpaceCameraPos;
                float dist = length(sight);
                float3 ray = AirTangent(sight)/dist;
                float2 arc = i.arc.xy;
                float footprint = Footprint(dist), eye = max(.03,_WaterPlane.w+AirTangent(_WorldSpaceCameraPos).y);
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
                float3 rock = UplandRock(p,footprint,arc,up,u,true);
                float2 relief = u.slope*(1+.6*smoothstep(3,20,footprint))+.16*crags;
                // The survey's cut is positive on ribs and negative in gullies.
                // Expose pale broken rock on steep shoulders between the contact
                // mesh and the planet. Leave valley soil and snow alone.
                float face = smoothstep(400,750,dist)*(1-smoothstep(10,30,footprint))
                    *smoothstep(35,150,u.rise)*(1-smoothstep(.67,.90,up.y))*(1-smoothstep(.15,.42,rock.g));
                [branch] if (face>0)
                {
                    float3 q = Domain(p,_WorldVariant);
                    float joint = Field(RotateBand(q)*.014)-.5;
                    float split = (Field(q*.041)-.5)*(1-smoothstep(4,12,footprint));
                    // Use the four metre survey before ReadUpland starts to
                    // blend in the coarser map, and before the shore meets the mesh.
                    float near = smoothstep(328,640,UplandEdge(arc,0))*(1-smoothstep(2,5,footprint));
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
                        relief += face*near*(1.6*across*dot(across,u.slope)+.27*crags);
                        float mean = .25*(plus.x+plus.y+minus.x+minus.y);
                        spur = near*clamp((surveyed-mean)/7,-1,1);
                    }
                    float rib = smoothstep(-.12,.33,u.cut+.58*joint+.28*split+spur*.28);
                    rock *= 1-.39*face*smoothstep(.04,.52,-u.cut);
                    rock = lerp(rock,float3(.178,.169,.151)*(.94+.55*joint+.43*split),.65*face*rib);
                    // Rain leaves broken ledges exposed but stains the channels.
                    float ledge = smoothstep(-.08,.18,split+.45*joint+.38*spur);
                    rock *= 1+face*(.42*spur+.61*near*(ledge-.5));
                }
                float3 normal = TransformObjectToWorldDir(normalize(float3(-relief.x,1,-relief.y)));
                float4 scar = ExcavatedStone(float3(arc.x,u.height,arc.y),footprint,-1,false,0);
                rock = HighlandLight(lerp(rock,scar.rgb,scar.a),dot(normal,_MainLightPosition.xyz),CloudBeam(i.world),u);
                // Integrate both layers to the actual ridge height. The dry air
                // follows Squall.DensityFor on Vesper, even above a valley
                // when almost no air remains at the ship.
                float2 layer = float2(160,9600);
                float2 low = min(eye,max(0,u.height))/layer;
                float2 rise = max(.001,abs(eye-max(0,u.height))/layer);
                float2 mean = exp(-low)*(1-exp(-rise))/rise;
                float extinction = dist*_MarineFog.w;
                // The square that suits a bank of fog would wipe out a range at ten
                // kilometres. Let it grow evenly from there.
                float fog = 1-exp(-min(36,extinction*extinction/(1+.6*extinction))*mean.x);
                float3 horizon = HazeRadiance(PlanetVector(ray));
                rock = ExteriorAir(lerp(rock,horizon,fog),i.world,dist,fog,1);

                // Short paths scatter mostly blue skylight. Multiple scattering
                // in deep air tends back to the weather's own horizon colour.
                float air = 1-exp(-mean.y*max(0,dist-400)/58000);
                float daylight = smoothstep(-.08,.22,_LocalSun.x)*(1-saturate(_CloudLayer.z));
                float3 sky = horizon*lerp(1,float3(.10,.38,1),daylight*(1-air));
                rock = lerp(rock,sky,air);
                #if _CLOUD_MARCH
                    // The sky marched this ray through the whole deck. Take the
                    // part of it that lies on this side of the ground.
                    float2 span = float2(min(eye,u.height),max(eye,u.height));
                    float part = saturate((min(span.y,_CloudLayer.y)-max(span.x,_CloudLayer.x))/max(1,_CloudLayer.y-_CloudLayer.x));
                    [branch] if (part>0)
                    {
                        // Match the horizon at the actual render resolution.
                        float2 uv = i.pos.xy/_ScaledScreenParams.xy;
                        float4 cloud = SAMPLE_TEXTURE2D_LOD(_CloudMarch,sampler_LinearClamp,uv,0);
                        float clear = pow(saturate(cloud.a),part);
                        rock = rock*clear+cloud.rgb*((1-clear)/max(1e-3,1-cloud.a));
                    }
                #endif
                return half4(rock,coverage);
            }
            ENDHLSL
        }
    }
}
