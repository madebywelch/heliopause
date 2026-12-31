Shader "Heliopause/Airless Ground"
{
    // The streamed tiles and the approach grid on a body without air. It
    // takes the place of Wet Basalt on both and shares their geometry.
    Properties
    {
        [HideInInspector] _RockSource ("Source blend", Float) = 1
        [HideInInspector] _RockDest ("Destination blend", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define AIRLESS_GROUND
        #include "../../Shaders/AerialPerspective.hlsl"
        #include "../SeaState.hlsl"
        #include "../../Shaders/CloudShadow.hlsl"
        #include "../Regional.hlsl"
        #include "../ShipVolume.hlsl"
        #include "../ContactSurface.hlsl"

        // Tiles are flat. Bend them away with the grid beyond them, so the
        // near horizon of a small body does not step at the seam.
        float3 Settle(inout float3 position, inout float3 normal, float4 weather, float4 ground, float4 broken)
        {
            float lag = Dug(ground) ? 0 : GroundLag(broken.w);
            position.y += broken.z*lag;
            normal -= float3(broken.x,0,broken.y)*(lag*normal.y);
            float3 world = ContactSurface(position,weather,ground);
            float2 away = TransformWorldToObjectDir(world,false).xz-_GroundObserver.xz;
            return world-TransformObjectToWorldDir(float3(0,1,0))*(dot(away,away)/(2*_SphereOrigin.w));
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_RockSource] [_RockDest]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Impressions.hlsl"
            #include "../Soil.hlsl"

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 site : TEXCOORD1;   // Tangent metres and height
                float4 normal : TEXCOORD2; // Mesh normal, one on a rock
                float grid : TEXCOORD3;
                float4 ground : TEXCOORD4; // Broad slope to the east and north, sunlit, young
                float2 mare : TEXCOORD5;   // And the tone of the broad craters
            };

            // What the scene's one directional light stands for at this hour.
            float3 KeyLight() { return _PlanetTint.w>0 ? _PlanetLight.xyz : _SunObserver.xyz; }

            // Vertices lie closer together near the eye.
            float Split(float2 xz) { return max(230,2.2*length(xz-_GroundObserver.xz)); }

            void Broadly(inout Vertex o, float2 xz, float spacing)
            {
                Regolith g = Impacts(ArcPoint(xz),spacing,true,KeyLight(),Broad,Split(xz),0);
                o.ground = float4(dot(g.slope,_SphereEast.xyz),dot(g.slope,_SphereNorth.xyz),g.sunlit,g.bright);
                o.mare = float2(g.mare,g.tone);
            }

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR,
                        float2 spacing : TEXCOORD0, float4 cover : TEXCOORD1, float4 ground : TEXCOORD2, float4 broken : TEXCOORD3)
            {
                Vertex o;
                o.grid = 0;
                if (spacing.x>=4 && !Dug(ground))
                {
                    float2 offset = RegionalOffset(position.xz,spacing);
                    float2 xz = offset+_GroundObserver.xz;
                    float extent = max(abs(offset.x),abs(offset.y));
                    float h;
                    if (_FloorOrigin.z>.5 && extent<min(373,_GroundCoverage-5)) h = SeaBed(xz).x;
                    else h = RegionalElevation(xz,max(0,(extent-320)/78))+FindExcavation(xz).delta;
                    float under = 4*(1-RegionalBlend(ContactRange(offset,h)));
                    o.pos = TransformObjectToWorld(float3(offset.x,h-dot(offset,offset)/(2*_SphereOrigin.w)-under,offset.y));
                    o.positionCS = TransformWorldToHClip(o.pos);
                    o.site = float3(xz,h);
                    o.normal = float4(0,1,0,0);
                    o.grid = 1;
                    Broadly(o,xz,max(4,.5*spacing.x));
                    return o;
                }
                o.pos = Settle(position.xyz,normal,weather,ground,broken);
                o.positionCS = TransformWorldToHClip(o.pos);
                o.site = float3(TransformWorldToObjectDir(o.pos,false).xz,position.y);
                // Boulder meshes carry no habitat channel. The walls of a hole are cut rock
                // too, and dust hides that on whatever lies flat.
                o.normal = float4(normal,dot(cover.xyz,1)>.01 && !Dug(ground) ? 0 : 1);
                Broadly(o,o.site.xy,4);
                return o;
            }

            // Pits from a stride down to a hand across, too small for the
            // mesh and too close for planet coordinates. Cells wrap with the
            // four kilometre origin.
            void Pits(inout float2 slope, inout float sun, inout float tone, float2 xz, float cell, float3 l, float pixel)
            {
                float seen = 1-smoothstep(.07,.24,pixel/cell);
                if (seen<=0) return;
                float period = 4000/cell;
                float2 q = xz/cell, corner = floor(q-.5);
                [loop] for (int k=0; k<4; ++k)
                {
                    float2 at = corner+float2(k&1,k>>1);
                    float4 h = Scatter(at-floor(at/period)*period+cell*13.7);
                    if (h.z>.55) continue;
                    float2 d = q-at-.5-.6*(h.xy-.5);
                    float r = .07+.24*h.w*h.w, a = length(d)/r, fresh = frac(h.z*31.7);
                    if (a>=1.9) continue;
                    float depth = .30*(.2+.8*fresh*fresh);
                    float bend = a<1 ? 2.3*depth*a*smoothstep(1.06,.86,a) : 0;
                    float bank = a>.86 ? -.55*depth*smoothstep(.86,1.05,a)*smoothstep(1.9,1.05,a) : 0;
                    slope += seen*d/max(1e-4,length(d))*(bend+bank);
                    if (a<1)
                    {
                        float along = dot(d,normalize(l.xz+1e-5))/r;
                        float reach = sqrt(max(0,along*along+1-a*a))-along;
                        float wall = depth*(1.15-a*a)/max(.08,reach);
                        sun *= 1-seen*(1-smoothstep(wall-.05,wall+.05,l.y/max(.01,length(l.xz))))*smoothstep(1,.9,a);
                    }
                    tone += seen*(fresh>.8 ? .14 : 0)*smoothstep(1.7,.7,a);
                }
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float dist = distance(_WorldSpaceCameraPos,i.pos);
                float3 view = (_WorldSpaceCameraPos-i.pos)/max(.001,dist);
                float3 v = TransformWorldToObjectDir(view), l = TransformWorldToObjectDir(_MainLightPosition.xyz);
                float2 xz = i.site.xy;
                float coverage = 1;
                if (i.grid>.5)
                {
                    float range = length(xz-_GroundObserver.xz);
                    float level = _TerrainFocus.z-_GroundRise;
                    coverage = RegionalBlend(ContactRange(xz-_GroundObserver.xz,i.site.z))*(1-smoothstep(4450,5950,range))
                        *(1-smoothstep(3050,5560,level))*(1-smoothstep(5950,6990,dist));
                    clip(coverage-.002);
                }
                else { ClipContact(xz,i.site.z,dist,1); ClipHull(i.pos); }

                // A boot leaves its exact shape in grains that nothing rounds.
                Impression tread = (Impression)0;
                tread.sky = tread.sun = 1;
                bool rock = i.normal.w>.5;
                float3 facet = normalize(i.normal.xyz);
                [branch] if (i.grid<.5 && !rock)
                {
                    tread = FindImpression(xz,facet,v,l,dist);
                    xz += tread.slide;
                }

                float sight = 1/max(1,.5*_ScaledScreenParams.y*abs(UNITY_MATRIX_P._m11));
                float pixel = dist*sight*rsqrt(max(.05,saturate(dot(facet,v))));
                float3 p = ArcPoint(xz);
                Regolith g = Impacts(p,pixel,true,KeyLight(),Fine,Split(xz),i.mare.x);
                g.slope += i.ground.x*_SphereEast.xyz+i.ground.y*_SphereNorth.xyz;
                g.sunlit *= i.ground.z;
                g.bright += i.ground.w;
                g.tone += i.mare.y;
                float3 n = normalize(float3(-dot(g.slope,_SphereEast.xyz),1,-dot(g.slope,_SphereNorth.xyz)*_TerrainFocus.w));
                float3 albedo = RegolithAlbedo(p,g,pixel);
                float sun = g.sunlit;
                Excavation scar = FindExcavation(xz);
                if (scar.exposure>0)
                {
                    // The mesh holds the bowl of a crash. Read its facets.
                    n = normalize(lerp(n,i.grid>.5 ? n : facet,saturate(scar.exposure*3)));
                    albedo = lerp(albedo,float3(.27,.26,.245)*(.8+.4*Field(float3(xz*2.3,3))),.75*scar.exposure);
                    // Cracks that open round a hull on its way out show the dark below.
                    albedo *= 1-.9*scar.split;
                    sun *= 1-.7*scar.split;
                }

                // Wrapped with the origin, so the grain stays put on the ground.
                float2 grain = xz+_WaveOffset.zw;
                float close = 1-smoothstep(60,150,dist);
                // Pits crowd the ground at every size the eye can part. These
                // carry on where the craters of the height field end.
                float2 pocked = 0;
                float mark = 0, shade = 1;
                [branch] if (!rock)
                {
                    Pits(pocked,shade,mark,grain,40,l,pixel);
                    Pits(pocked,shade,mark,grain,16,l,pixel);
                    Pits(pocked,shade,mark,grain,5,l,pixel);
                    float calm = 1-.9*tread.packing;
                    n = normalize(n-calm*float3(pocked.x,0,pocked.y));
                    sun *= lerp(1,shade,calm);
                    albedo *= 1+calm*mark;
                }
                [branch] if (close>0 && !rock)
                {
                    float2 slope = 0;
                    float tone = 0, small = 1;
                    Pits(slope,small,tone,grain,1.25,l,pixel);
                    Pits(slope,small,tone,grain,.32,l,pixel);
                    float loose = saturate(1-1.5*length(g.slope));
                    Litter litter = FindLitter(grain,0,0,.05+.66*saturate(g.bright+.7*(1-loose)),l,dist,tread.packing,0,0);
                    float calm = close*(1-.9*tread.packing);
                    // Powder finer than sand, in soft swells and close grain.
                    float4 swell = FieldSlope(float3(grain/.85,2)), fines = FieldSlope(float3(grain/.052,7)), dusting = FieldSlope(float3(grain/.017,11));
                    float2 powder = .028*swell.yz*(1-smoothstep(.12,.5,pixel))+.15*fines.yz*(1-smoothstep(.008,.03,pixel))
                        +.16*dusting.yz*(1-smoothstep(.003,.010,pixel));
                    slope = slope*calm+powder*(1-.7*tread.packing)*(1-litter.stone)+litter.slope*lerp(.20,.8,litter.stone)+tread.slope;
                    n = normalize(n-float3(slope.x,0,slope.y));
                    sun *= lerp(1,small,calm)*lerp(1,litter.shade,.7)*tread.sun;
                    albedo *= (1+calm*tone)*lerp(1+calm*(.16*(fines.x-.5)+.30*(dusting.x-.5)*(1-smoothstep(.003,.012,pixel))),litter.tone,.70*litter.stone)*(1-.16*tread.packing);
                    albedo = lerp(albedo,albedo*1.5,.6*litter.stone);
                }
                if (rock)
                {
                    // Broken faces are fresher than the dust, which settles
                    // on whatever lies flat.
                    float3 at = float3(grain.x,i.site.z,grain.y);
                    float4 vein = FieldSlope(at*1.7), chip = FieldSlope(at*7.9);
                    float near = 1-smoothstep(8,60,dist);
                    // Cleaved faces rather than the smooth normals of the mesh.
                    float3 cleft = normalize(TransformWorldToObjectDir(cross(ddy(i.pos),ddx(i.pos))));
                    cleft = dot(cleft,facet)<0 ? -cleft : cleft;
                    n = normalize(lerp(facet,cleft,.72)-near*(.14*vein.yzw+.12*chip.yzw));
                    float dust = smoothstep(.62,.93,n.y+.25*(vein.x-.5));
                    albedo = lerp(float3(.205,.200,.192)*(.62+.45*vein.x+.35*chip.x*near),albedo,.85*dust);
                    sun = 1;
                }

                float3 worldNormal = TransformObjectToWorldDir(n);
                Light star = GetMainLight(TransformWorldToShadowCoord(i.pos),i.pos,half4(1,1,1,1));
                float direct = RegolithPhase(saturate(dot(n,l)),max(.05,dot(n,v)),dot(v,l))*sun*star.shadowAttenuation;
                // The mean surface decides when the star has set, as it does
                // for the globe seen from orbit.
                direct *= smoothstep(-.004,.012,l.y);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS),false);
                float3 planet = float3(dot(_PlanetLight.xyz,_SphereEast.xyz),
                    dot(_PlanetLight.xyz,cross(_SphereNorth.xyz,_SphereEast.xyz)),dot(_PlanetLight.xyz,_SphereNorth.xyz));
                // Sunlit slopes nearby are the only other source.
                float bounce = .045*_LocalSun.y*_LocalSun.z*saturate(l.y+.1)*(1.35-n.y);
                // After sunset the planet casts the main light and its shadows.
                float3 fill = (1-_PlanetTint.w)*_PlanetLight.w*saturate(dot(n,planet))*_PlanetTint.rgb*step(0,planet.y+.08)
                    +bounce*float3(1,.95,.87)+NightFloor();
                float3 color = albedo*(star.color*direct*ao.directAmbientOcclusion
                    +fill*ao.indirectAmbientOcclusion*tread.sky);

                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.pos;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,i.pos,half4(1,1,1,1));
                        color += albedo*lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation*saturate(dot(worldNormal,lamp.direction)));
                    LIGHT_LOOP_END
                #endif
                return half4(i.grid>.5 ? color : DigLight(color,i.pos,dist),coverage);
            }
            ENDHLSL
        }

        // The shadow falls from the ground as it is seen, on its way as well. The stock
        // pass drew it where it will come to rest, and the two surfaces shaded each other
        // in stairs for as long as a hull was being pulled out.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            float4 Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR, float4 ground : TEXCOORD2, float4 broken : TEXCOORD3) : SV_POSITION
            {
                float3 p = Settle(position.xyz,normal,weather,ground,broken);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 way = normalize(_LightPosition-p);
                #else
                float3 way = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,TransformObjectToWorldNormal(normal),way)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float height : TEXCOORD2;
            };

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR, float4 ground : TEXCOORD2, float4 broken : TEXCOORD3)
            {
                Vertex o;
                o.pos = Settle(position.xyz,normal,weather,ground,broken);
                o.positionCS = TransformWorldToHClip(o.pos);
                o.normal = normal;
                o.height = position.y;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipContact(TransformWorldToObjectDir(i.pos,false).xz,i.height,distance(_WorldSpaceCameraPos,i.pos),1);
                ClipHull(i.pos);
                return half4(PackNormalWSToTexture(TransformObjectToWorldNormal(normalize(i.normal))),0);
            }
            ENDHLSL
        }
    }
}
