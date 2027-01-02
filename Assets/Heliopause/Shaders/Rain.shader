Shader "Heliopause/Rain"
{
    Properties { [HideInInspector] _Runoff("Surface water",Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Shore/Lamps.hlsl"
            #include "../Shore/ShipVolume.hlsl"
            #include "../Shore/WaterContact.hlsl"
            #include "HomeCover.hlsl"
            float4 _LocalSun;
            float _Runoff, _OchreAcid;
            #include "RainShelter.hlsl"
            float3 _BayMin, _BayMax;
            // Solar panels: from the world to a face half a unit wide each way, with its depth in metres.
            float4x4 _RainPanels[8];
            int _RainPanelCount;
            bool UnderPanel(float3 p)
            {
                [loop] for (int i = 0; i < _RainPanelCount; i++)
                {
                    float3 q = mul(_RainPanels[i],float4(p,1)).xyz, back = -mul((float3x3)_RainPanels[i],_RainDown);
                    float way = abs(back.z) < 1e-4 ? -1 : -q.z/back.z;
                    if (way > 0 && way < 9 && all(abs(q.xy+back.xy*way) < .5)) return true;
                }
                return false;
            }
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; half alpha : COLOR; float2 clearance : TEXCOORD2; };
            Varyings Vert(float3 p:POSITION,float2 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(p);
                o.world = TransformObjectToWorld(p);
                o.uv = uv;
                o.alpha = tint.a;
                o.clearance = _Runoff > 1.5 ? 1 : -float2(WaterContact(o.world).x, WaterContact(_WorldSpaceCameraPos).x);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.world;
                clip(i.clearance);
                half3 tint=lerp(half3(1,1,1),half3(1.28,1.10,.57),saturate(_OchreAcid));
                // Weather sets the sky probe and already attenuates the main light
                // for the local cloud column. Sample shadows at the drop, not the
                // opaque surface behind it. Bound the response even in a flash.
                half3 sky = tint*max(0,SampleSH(_WaterPlane.xyz));
                Light sun = GetMainLight(TransformWorldToShadowCoord(p,false),p,half4(1,1,1,1),true,false);
                half3 beam = tint*min(1,sun.color*sun.distanceAttenuation)*sun.shadowAttenuation;
                float3 ray = SafeNormalize(p-_WorldSpaceCameraPos);
                // A broad forward lobe for unresolved refracting drops.
                float alignment = saturate(dot(ray,sun.direction));
                float scatter = .16+.63*pow(alignment,8);
                if (_Runoff > 1.5)
                {
                    // Each impression starts at the measured impact point.
                    // A ripple runs to the edge, then the film slowly dries.
                    float2 q = i.uv*2-1;
                    float radius = length(q*float2(.93,1.21))+.069*sin(13*q.x+4*q.y)*sin(11*q.y)+.075*sin(6*q.x-7*q.y);
                    float age = 1-i.alpha;
                    float rim = (1-smoothstep(.015,.14,abs(radius-age*27)))*(1-smoothstep(.01,.04,age));
                    float wet = 1-smoothstep(.49,.91,radius);
                    // The deck film mirrors the light, broadened by the moving wave.
                    float reflection = saturate(dot(reflect(ray,float3(0,1,0)),sun.direction));
                    float glint = pow(reflection,16)*(1-smoothstep(.01,.12,abs(radius-.64)));
                    return half4(sky*(.025+.18*rim)+beam*(scatter*rim+.42*glint),
                        (.42*wet+.21*rim)*i.alpha);
                }
                float2 f = 1-abs(i.uv*2-1);
                float range = distance(p,_WorldSpaceCameraPos);
                if (_Runoff > .5)
                {
                    // The trailing end of a stretched bead can reach past
                    // its collision point. Trim it to the engineering liner.
                    float3 clear = max(_BayMin-p,p-_BayMax);
                    clip(max(clear.x,max(clear.y,clear.z)));
                    // Under two pixels wide, a bead shows its mean brightness.
                    // Its rim would come and go along a long drip.
                    f.y = lerp(f.y,.2,smoothstep(.45,.9,fwidth(i.uv.y)));
                    // Only direct light can pick out the sides of the bead.
                    float rim = smoothstep(.04,.38,f.y)*(1-smoothstep(.38,.84,f.y));
                    float alpha = smoothstep(.01,.31,f.y)*smoothstep(0,.18,f.x)*(1-i.uv.x)*i.alpha*(1-smoothstep(5,21,range));
                    return half4(sky*.30+beam*scatter*(.38+.62*rim),alpha*.65);
                }
                clip(min(HullDistance(p)-.02,HomeRain(p)));
                clip(-Sheltered(p));
                if (TubeShelter(p,_FlightRotation) || UnderPanel(p)) discard;
                // At night only a short part of the falling drop's path glints.
                // Keep it at the head so it still ends at the point of impact.
                float night = 1-smoothstep(-.12,.02,_LocalSun.x);
                float along = 1-(1-i.uv.x)*lerp(1,3.5,night);
                f.x = 1-abs(along*2-1);
                // Subpixel streaks alias to rows of dots. Reduce their contrast
                // and let distance haze carry the far rain instead.
                float2 width = fwidth(float2(along,i.uv.y));
                float coverage = 1-smoothstep(.72,1.6,max(width.x,width.y));
                // The head catches more light than the blurred, thinning tail.
                float head = .42+.58*smoothstep(.05,.81,along);
                // Keep fine glints visible when the pixel misses the centre line.
                float streak = smoothstep(.0,.24,f.x)*lerp(f.y*f.y,f.y,night)*head;
                float fade = 1-smoothstep(6,19,range);
                float3 light = sky*.86+beam*scatter;
                if (night > 0)
                {
                    clip(along);
                    float3 view = -ray;
                    float3 lamps = FindLamps(p,GetNormalizedScreenSpaceUV(i.position),view,view,1).matt;
                    // Pick up weaker parts of the beam with the same peak near a lamp.
                    light += tint*night*2.4*lamps/(.25+lamps);
                }
                return half4(light,.27*streak*coverage*fade*i.alpha);
            }
            ENDHLSL
        }
        // The ship seen from upwind. RainShelter draws this pass by itself.
        Pass
        {
            Name "Shelter"
            Tags { "LightMode"="RainShelter" }
            Blend One One BlendOp Min
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4x4 _ShelterView;
            struct Varyings { float4 position : SV_POSITION; float along : TEXCOORD0; };
            Varyings Vert(float3 p:POSITION)
            {
                Varyings o;
                float3 q = mul(_ShelterView,float4(TransformObjectToWorld(p),1)).xyz;
                o.position = float4(q.xy*2-1,.5,1);
                #if UNITY_UV_STARTS_AT_TOP
                o.position.y = -o.position.y;
                #endif
                o.along = q.z;
                return o;
            }
            float Frag(Varyings i) : SV_Target { return i.along; }
            ENDHLSL
        }
    }
}
