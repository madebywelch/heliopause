Shader "Heliopause/Breakers"
{
    Properties
    {
        [HideInInspector] _HorizonBand ("Outer water", Float) = 0
        [HideInInspector] _MainTex ("Previous displacement", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "ShoreReflection.hlsl"
        #include "HullWater.hlsl"
        #include "SeaState.hlsl"
        float4 _SeaGrid; // inverse width, metres per cell, UV step, deck height above sea datum
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../Shaders/CloudShadow.hlsl"
            #include "../Shaders/TerrainNoise.hlsl"
            TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);
            #include "SeaOptics.hlsl"
            float _HorizonBand, _MarineVisible;
            float4 _DiveOptics;
            TEXTURE2D(_MarineLayer); SAMPLER(sampler_MarineLayer);
            float4 _FlightPosition, _SeaMinerals, _GroundObserver;
            TEXTURE2D(_SeaWake); SAMPLER(sampler_SeaWake);

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float2 gradient : TEXCOORD1;
                float crest : TEXCOORD2;
                float2 seaUV : TEXCOORD3;
            };

            float Height(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_SeaWake,uv,0).x;
            }

            float SeaRange()
            {
                return lerp(265,163,smoothstep(30,161,_FlightPosition.y+_GroundObserver.y));
            }

            Vertex Vert(float4 position : POSITION)
            {
                Vertex o;
                float3 p = position.xyz;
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
                if (visible) wave = SeaSurface(p.xz,column);
                float2 uv = p.xz*_SeaGrid.x+.5;
                if (visible && all(abs(uv-.5)<.5))
                {
                    float2 stepUV = float2(_SeaGrid.z,0);
                    float wash = saturate(column*.65);
                    wave.x += Height(uv)*wash;
                    wave.yz += float2(Height(uv+stepUV)-Height(uv-stepUV),
                                      Height(uv+stepUV.yx)-Height(uv-stepUV.yx))
                                      * (.5*wash/max(.01,_SeaGrid.y));
                }
                p.y += wave.x;
                o.pos = TransformObjectToWorld(p);
                o.gradient = wave.yz;
                o.crest = wave.x;
                o.positionCS = TransformWorldToHClip(o.pos);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float dist = distance(_WorldSpaceCameraPos,i.pos);
                float range = SeaRange();
                // The outer band draws after the spherical sea in the skybox.
                // Keep the close water opaque for cockpit glass and reflections.
                float fade = smoothstep(.48*range,range,dist);
                clip(.5-abs(_HorizonBand-step(.48*range,dist)));
                clip(.99999-fade);
                float contactDistance = WaterHullDistance(i.pos);
                clip(contactDistance);
                float3 bed = SeaBed(i.seaUV);
                float column = -_SurfDomain.x-bed.x;
                clip(column);
                float elevation = i.crest;
                float depth = column+elevation;
                float4 wake = SAMPLE_TEXTURE2D(_SeaWake,sampler_SeaWake,i.seaUV*_SeaGrid.x+.5);
                float jets = saturate(-wake.w*2.3);
                float churn = saturate(.24*abs(wake.y)+wake.z);
                float pixel = max(length(ddx(i.seaUV)),length(ddy(i.seaUV)));
                float3 wave = float3(elevation,i.gradient);
                // Close to the hull preserve the simulation, including its wake.
                // Farther out replace the coarse grid's interpolated slopes.
                float analytic = smoothstep(26,64,dist)*smoothstep(.4,3,column);
                [branch] if (analytic>0)
                {
                    float3 position = _SphereOrigin.xyz + PlanetVector(float3(i.seaUV.x,0,i.seaUV.y));
                    float3 packets = SeaPackets(i.seaUV,pixel,column,dist,position);
                    wave = lerp(wave,packets,analytic);
                }
                SeaSkin skin = WaterFacet(i.seaUV,wave,pixel,churn);
                float3 v = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(i.pos));
                float3 r = reflect(-v,skin.n);
                float3 sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
                float4 shadowCoord = TransformWorldToShadowCoord(i.pos,false);
                Light beam = GetMainLight(shadowCoord,i.pos,half4(1,1,1,1),true,false);
                beam.shadowAttenuation *= CloudBeam(i.pos);
                float3 illumination = GroundLight()*(.64+.36*beam.shadowAttenuation);
                float3 sky = WaterSky(skin,r,illumination);
                float3 minerals = _SeaMinerals.w > 0 ? _SeaMinerals.rgb : float3(1,1,1);
                // Rough reflection of the nearest hull station. Its footprint
                // changes with the actual view and the local facet normal.
                float3 reflected = TransformObjectToWorldDir(r);
                float3 station = float3(0,1.2,clamp(i.pos.z,-5.7,4.8));
                float along = clamp(dot(station-i.pos,reflected),0,15);
                float3 hit = i.pos+reflected*along;
                float shade = (1-smoothstep(-.1,.84,WaterHullDistance(hit)))*smoothstep(0,.91,along);
                sky = lerp(sky,float3(.007,.012,.019),shade);
                // Incoming crests break on the shoal. Turbulence adds new air
                // where the hull and thrusters actually displaced water.
                float bank = saturate(length(bed.yz));
                float breaker = smoothstep(.055,.33,elevation/max(.26,column)+.18*length(i.gradient));
                float runup = (.18+.39*bank)+breaker*(.42+.85*bank);
                float surf = (1-smoothstep(.015,runup,abs(depth)))*(.28+.35*breaker+.27*skin.cells);
                surf = max(surf,breaker*(1-smoothstep(.3,3.5,depth))*(.42+.42*bank));
                float contact = (1-smoothstep(.015,.42,contactDistance))*(.16+.52*churn);
                // Avoid dragging nearby surfaces across the waterline on a
                // steep facet. Keep reflection and depth at the actual hit.
                float refraction = smoothstep(.012,.28,contactDistance);
                float foam = max(max(wake.z*(1-.77*jets),contact),surf);
                float3 incident = _MainLightColor.rgb*beam.shadowAttenuation;
                float3 water = WaterRadiance(skin,v,sun,incident,illumination,minerals,sky,depth,foam);
                // The camera sees submerged bodies through the actual facets.
                // Keep the reflection at grazing angles and lose transmission
                // as the optical path length or entrained air increases.
                [branch] if (_MarineVisible>.5 && dist<100 && v.y>0)
                {
                    float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                    float3 tilt=TransformWorldToViewDir(TransformObjectToWorldDir(float3(skin.n.x,0,skin.n.z)));
                    float2 bend=tilt.xy*float2(.016,-.016)*saturate(12/max(1,dist))*refraction;
                    float4 body=SAMPLE_TEXTURE2D(_MarineLayer,sampler_MarineLayer,uv+bend);
                    if(body.a>dist)
                    {
                        float path=body.a-dist;
                        float entry=saturate(dot(v,skin.n));
                        float clarity=(1-pow(1-entry,4))*(1-saturate(foam*1.26+jets*.82));
                        float3 through=exp(-float3(.20,.096,.068)*path)*clarity;
                        water=lerp(water,body.rgb,through);
                    }
                }
                // Chase view draws the near sea after opaque geometry. A
                // facet can reveal a submerged wing, never objects in front.
                [branch] if(_DiveOptics.y>.5 && _HorizonBand<.5 && v.y>0 && dist<95)
                {
                    float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                    float3 tilt=TransformWorldToViewDir(TransformObjectToWorldDir(float3(skin.n.x,0,skin.n.z)));
                    float2 bend=tilt.xy*float2(.011,-.011)*saturate(25/max(1,dist))*refraction;
                    float2 sampleUV=saturate(uv+bend);
                    float behind=LinearEyeDepth(SampleSceneDepth(sampleUV),_ZBufferParams);
                    float path=dist*(behind/max(.01,-TransformWorldToView(i.pos).z)-1);
                    if(path>0 && path<34)
                    {
                        float3 bodyPoint=i.pos-GetWorldSpaceNormalizeViewDir(i.pos)*path;
                        float shape=1-smoothstep(.9,2.1,WaterHullDistance(bodyPoint));
                        float entry=saturate(dot(skin.n,v));
                        float visibility=(1-pow(1-entry,4))*(1-saturate(foam*1.23+jets));
                        float3 clarity=exp(-float3(.26,.135,.09)*path)*visibility*shape;
                        water=lerp(water,SampleSceneColor(sampleUV),clarity);
                    }
                }
                float occlusion = (1-smoothstep(.015,1.1,contactDistance))*smoothstep(-4,0,i.pos.y);
                water *= 1-.40*occlusion;
                water += jets*float3(.017,.055,.18)*(.48+skin.cells);
                float3 submerged = illumination*float3(.006,.052,.081)*
                    (.37+.85*saturate(-dot(skin.n,v))+.4*skin.cells);
                water = lerp(submerged,water,smoothstep(-.07,.04,v.y));
                float extinction = dist*_MarineFog.w;
                float haze = 1-exp(-min(36,extinction*extinction));
                return half4(ExteriorAir(lerp(water,HazeRadiance(PlanetVector(-v)),haze),i.pos,dist,haze,1),1-fade);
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
                float column;
                float3 surface = SeaSurface(tangent,column);
                if (column <= 0) return 0;
                float3 ship = mul(_SeaToShip,float4(tangent.x,surface.x,tangent.y,1)).xyz;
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
