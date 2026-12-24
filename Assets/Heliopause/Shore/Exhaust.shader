Shader "Heliopause/Exhaust"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-30" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off
            Cull Back
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            float4 _Exhaust, _Gust;
            struct Vertex
            {
                float4 screen : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 jet : TEXCOORD1;
            };
            Vertex Vert(float3 pos : POSITION)
            {
                Vertex o;
                o.pos = TransformObjectToWorld(pos);
                o.screen = TransformWorldToHClip(o.pos);
                o.jet = pos * float3(2.6,2.6,10);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 ray = normalize(i.pos - _WorldSpaceCameraPos);
                float3 box = float3(1.30,1.30,5);
                float3 travel = (box - sign(ray)*i.jet) / max(abs(ray),.0001);
                float stepSize = max(.001,min(travel.x,min(travel.y,travel.z))) / 16;
                float power = _Exhaust.x;
                float density = _Exhaust.y;
                float jetLength = lerp(.58,8.4,power) * (1-.20*density);
                float seed = frac(dot(i.screen.xy,float2(.75487,.56984)));
                float3 color = 0;
                float haze = 0;
                float time = _Time.y;
                float wind = _Gust.x * density;

                // Integrate the luminous core and cooler expansion layer inside each bell's volume.
                [unroll(16)]
                for (int j=0;j<16;j++)
                {
                    float3 p = i.jet + (j+seed) * ray * stepSize;
                    float d = 4.7-p.z;
                    float t = saturate((d+.30)/(jetLength+.30));
                    float edge = (1-smoothstep(.34,1,t)) * power;
                    float2 axis = p.xy - float2(wind*.022,.15) * t*t;
                    float jitter = sin(36*axis.x + 9*d - time*41)*sin(27*axis.y - time*35);
                    float shocks = .5+.5*cos(d*7.3 / (.6+power*.4) + .18*sin(time*19));
                    float radius = .23 + .14*smoothstep(-.30,0,d) + t*(.34-.23*density)
                                 + (.14*jitter*t - .12*shocks)*density;
                    float r2 = dot(axis,axis) / max(.03,radius*radius);
                    float core = exp2(-3.2*r2);
                    float shell = exp2(-1.5*abs(r2-.84));
                    float3 hot = lerp(float3(.13,.35,1.4),float3(1.52,2.36,3.10),shocks*density);
                    hot += _Exhaust.z * float3(2.9,.74,.12);
                    float3 flame = lerp(float3(.09,.2,.85),float3(1.4,.33,.055),density*smoothstep(.04,.77,t));
                    color += edge*stepSize * (core*hot*4 + shell*flame*(.46+.22*jitter));
                    haze += exp2(-.95*r2) * stepSize * edge * density;
                }
                float2 uv = GetNormalizedScreenSpaceUV(i.screen);
                float2 bend = sin(i.pos.yz*18 + i.pos.z*8 - time*33) * .006*saturate(haze);
                float weight = saturate(.42*haze);
                float3 refracted = SampleSceneColor(uv + bend);
                return half4(color + refracted*weight,weight);
            }
            ENDHLSL
        }
    }
}
