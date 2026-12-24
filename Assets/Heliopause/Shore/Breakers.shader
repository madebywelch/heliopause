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
        #include "ShipVolume.hlsl"
        #include "SeaState.hlsl"
        float4 _SeaGrid; // inverse width, metres per cell, UV step, deck height above sea datum

        // The pressure shell excludes water from the cabin. Chines and
        // nacelles also push water aside but leave their exterior gaps open.
        float WaterContact(float3 p, float hull)
        {
            float3 mirrored = float3(abs(p.x),p.yz);
            float3 aft = abs(mirrored-float3(2.54,1.20,-5.94))-float3(.82,.98,1.25);
            float3 bow = abs(mirrored-float3(2.44,.49,.63))-float3(.70,.43,2.85);
            bow.x += .20*max(0,p.z);
            return min(hull,min(length(max(aft,0))-.39,length(max(bow,0))-.22));
        }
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
            #include "../Shaders/AerialPerspective.hlsl"
            float _HorizonBand;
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
                o.crest = wave.x - _WaveScale.w;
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
                float shell = HullDistance(i.pos);
                clip(shell);
                float contactDistance = WaterContact(i.pos,shell);
                float3 bed = SeaBed(i.seaUV);
                float3 exposure;
                float mean = Tide(i.seaUV,exposure).x;
                float column = mean-_SurfDomain.x-bed.x;
                // The dense survey shelf has finer rock faces than the atlas.
                // Let their own depth resolve that final sub-cell contact.
                if (_Shoal.w <= 0 || length(_Shoal.xy+i.seaUV) > _Shoal.w) clip(column);
                float elevation = i.crest+_WaveScale.w-mean;
                float depth = column+elevation;
                float4 wake = SAMPLE_TEXTURE2D(_SeaWake,sampler_SeaWake,i.seaUV*_SeaGrid.x+.5);
                float jets = saturate(-wake.w*2.3);
                float churn = saturate(.24*abs(wake.y)+wake.z);
                float wind = WindStrength();
                // Periodic 3D cells deform with the wind. Frequencies are integral
                // over the 4 km floating origin wrap, including the rotated bands.
                float2 p = i.seaUV + _WaveOffset.zw;
                float2 q = p - _WindDrift.xz*.065;
                float3 uv = float3(q*.046,_Time.y*.037);
                float4 ribbons = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,uv);
                float2 eddy = (ribbons.ra-.5)*(.08+.18*churn);
                float2 crossSea = float2(3*q.x+4*q.y,4*q.x-3*q.y)*.043;
                float4 chop = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    float3(crossSea+eddy,_Time.y*.09));
                float4 ripple = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    float3((p-_WindDrift.xz*.029)*.83+chop.ra*.18,_Time.y*.17));
                float2 fine = (ribbons.ar-.5)*.22 + (chop.ra-.5)*.36 + (ripple.ar-.5)*.26;
                float2 slope = i.gradient+fine*(.57+.80*wind+churn);
                float3 n = normalize(float3(-slope.x,1,-slope.y));
                float3 v = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(i.pos));
                float3 r = reflect(-v,n);
                float3 sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
                float4 shadowCoord = TransformWorldToShadowCoord(i.pos,false);
                Light beam = GetMainLight(shadowCoord,i.pos,half4(1,1,1,1),true,false);
                float light = saturate(dot(n,sun))*beam.shadowAttenuation;
                float3 illumination = GroundLight()*(.64+.36*beam.shadowAttenuation);
                float fresnel = .023+.977*pow(1-saturate(dot(n,v)),5);
                float3 sky = lerp(illumination*float3(.021,.051,.082),StormReflection(r,.28+.28*wind),smoothstep(-.18,.25,r.y));
                float3 deep = lerp(float3(.005,.023,.036),float3(.004,.058,.042),_WorldVariant);
                float3 scatter = lerp(float3(.023,.126,.154),float3(.026,.176,.117),_WorldVariant);
                float rise = smoothstep(.05,1.85,i.crest*(1+.62*_WorldVariant)+.46*length(i.gradient));
                float rim = pow(saturate(dot(-v,sun)),3);
                float shallows = (1-smoothstep(.1,8,depth))*(1-smoothstep(130,260,dist));
                float3 transmission = deep*(.66+.8*light)+scatter*(rise*(.21+.72*rim+.22*light)+.62*shallows);
                // A thin column transmits more of the bed. Extinction
                // removes the warm end first over a longer path.
                float path = max(0,depth)*(1 + rcp(max(.33,abs(v.y))));
                float3 bedLight = lerp(float3(.052,.074,.085),float3(.39,.23,.11),_WorldVariant);
                float3 bottom = bedLight*(.63+.38*light)*(.26+.82*chop.g+.47*ribbons.g);
                float3 attenuation = exp2(-path*float3(.84,.51,.35));
                transmission = lerp(transmission,bottom,attenuation*shallows);
                float3 minerals = _SeaMinerals.w > 0 ? _SeaMinerals.rgb : float3(1,1,1);
                // Rough reflection of the nearest hull station. Its footprint
                // changes with the actual view and the local facet normal.
                float3 reflected = TransformObjectToWorldDir(r);
                float3 station = float3(0,1.2,clamp(i.pos.z,-5.7,4.8));
                float along = clamp(dot(station-i.pos,reflected),0,15);
                float3 hit = i.pos+reflected*along;
                float shade = (1-smoothstep(-.1,.84,WaterContact(hit,HullDistance(hit))))*smoothstep(0,.91,along);
                sky = lerp(sky,float3(.007,.012,.019),shade);
                float3 water = lerp(transmission*minerals*illumination,sky,fresnel);
                float sparkle = pow(saturate(dot(r,sun)),lerp(370,88,wind));
                water += _MainLightColor.rgb*sparkle*light*(.35+fresnel);
                float occlusion = (1-smoothstep(.03,2.3,contactDistance))*smoothstep(-4,0,i.pos.y);
                water *= 1-.57*occlusion;
                water += jets*float3(.017,.055,.18)*(.48+ripple.g);

                // The foam lace follows crests and persists in the wake. Its
                // high frequency break-up is independent of the geometric mesh.
                float steep = length(i.gradient);
                float contact = (1-smoothstep(.04,1.15,contactDistance))*(.48+.52*churn);
                float collapse = smoothstep(.60,1.14,rise*.55 + steep*.88 + ribbons.g*.33);
                // A steep bank breaks a wave farther offshore. The incoming
                // face raises a tongue of foam on the shallows.
                float bank = saturate(length(bed.yz));
                float breaker = smoothstep(-.095,.24,elevation/max(.26,column)+.25*steep);
                float runup = (.3+.97*bank)*(.29+.62*chop.g)+breaker*(.47+1.45*bank);
                float surf = (1-smoothstep(.02,runup,abs(depth)))*(.28+.57*chop.g+.29*breaker);
                float bore = smoothstep(.29,.88,breaker)*(.49+.47*wind+.34*bank);
                float cells = .54*chop.g+.62*ribbons.g+.23*ripple.r;
                surf = shallows*max(surf,bore*smoothstep(.31,.92,cells));
                // A fresh jet pushes bubbles outwards. Old trails lose air.
                float foam = max(max(wake.z*(1-.77*jets),contact),surf) + collapse*(.29+.51*wind);
                float4 bubbles = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    float3(crossSea*3+chop.rg*.15+eddy,_Time.y*.24));
                float flecks = .54*(chop.g-.52) + .48*(ripple.a-.5) + .32*(bubbles.r-.5);
                float lace = .34*chop.b + .38*ripple.b + .28*bubbles.b;
                float veil = smoothstep(.09,.65,foam*(1+flecks)-1.12*lace);
                float sheen = 1-smoothstep(.01,.21,bubbles.b);
                float3 white = float3(.44,.56,.65)*(.30+.41*light+.19*ripple.g+.37*sheen);
                white *= illumination+1.28*_SheetFlash;
                float spume = saturate(.34*collapse+.49*surf)*(1-smoothstep(.07,.27,lace));
                water = lerp(water,white,saturate(veil*.85+spume*.58));
                float3 submerged = illumination*float3(.006,.052,.081)*(.37+.85*saturate(-dot(n,v))+.4*chop.g);
                water = lerp(submerged,water,smoothstep(-.07,.04,v.y));
                float extinction = dist*_MarineFog.w;
                float haze = 1-exp(-min(36,extinction*extinction));
                haze *= 1-.89*smoothstep(32,278,_FlightPosition.y);
                return half4(ExteriorAir(lerp(water,_MarineFog.rgb,haze),i.pos,dist,haze),1-fade);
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
                float shell = WaterContact(ship,HullDistance(ship));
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
