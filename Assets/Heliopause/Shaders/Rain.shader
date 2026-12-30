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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shore/ShipVolume.hlsl"
            #include "../Shore/WaterContact.hlsl"
            #include "HomeCover.hlsl"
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
                if (_Runoff > 1.5)
                {
                    // Each impression starts at the measured impact point.
                    // A ripple runs to the edge, then the film slowly dries.
                    float2 q = i.uv*2-1;
                    float radius = length(q*float2(.93,1.21))+.069*sin(13*q.x+4*q.y)*sin(11*q.y)+.075*sin(6*q.x-7*q.y);
                    float age = 1-i.alpha;
                    float rim = (1-smoothstep(.015,.14,abs(radius-age*27)))*(1-smoothstep(.01,.04,age));
                    float wet = 1-smoothstep(.49,.91,radius);
                    float glint = (1-smoothstep(.01,.12,abs(radius-.64)))*pow(saturate(q.x-.41*q.y),2);
                    return half4(half3(.01,.014,.018)+tint*half3(.51,.66,.82)*(.68*rim+.19*glint),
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
                    // Thin specular rim over the darker core of a moving bead.
                    float rim = smoothstep(.04,.38,f.y)*(1-smoothstep(.38,.84,f.y));
                    float glint = pow(saturate(1-i.uv.x),5);
                    float intensity = .11+rim*.65+glint*.45;
                    float alpha = smoothstep(.01,.31,f.y)*smoothstep(0,.18,f.x)*(1-i.uv.x)*i.alpha*(1-smoothstep(5,21,range));
                    return half4(tint*half3(.62,.81,1)*intensity,alpha*.65);
                }
                clip(min(HullDistance(p)-.02,HomeRain(p)));
                clip(-Sheltered(p));
                if (TubeShelter(p,_FlightRotation) || UnderPanel(p)) discard;
                // Subpixel streaks alias to rows of dots. Reduce their contrast
                // and let distance haze carry the far rain instead.
                float2 width = fwidth(i.uv);
                float coverage = 1-smoothstep(.72,1.6,max(width.x,width.y));
                // The head catches more light than the blurred, thinning tail.
                float head = .42+.58*smoothstep(.05,.81,i.uv.x);
                float streak = smoothstep(.0,.24,f.x)*f.y*f.y*head;
                float fade = 1-smoothstep(6,19,range);
                return half4(tint*half3(.59,.70,.82),.27*streak*coverage*fade*i.alpha);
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
