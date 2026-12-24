Shader "Heliopause/Exhaust"
{
    Properties
    {
        [HideInInspector] _JetDrive ("Jet drive", Float) = 0
        [HideInInspector] _Control ("Attitude nozzle", Float) = 0
    }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _Exhaust; // propulsive load, density, field load, chamber power
            float4 _Gust;
            float _JetDrive, _Control;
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
                float3 view = normalize(i.pos - _WorldSpaceCameraPos);
                float3 dimensions = float3(2.6,2.6,10);
                float3 localRay = TransformWorldToObjectDir(view,false)*dimensions;
                float3 ray = normalize(localRay);
                float3 box = float3(1.30,1.30,5);
                float3 travel = (box - sign(ray)*i.jet) / max(abs(ray),.0001);
                float2 uv = GetNormalizedScreenSpaceUV(i.screen);
                float depth = LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
                float toSurface = (depth + TransformWorldToView(i.pos).z) * length(localRay)
                    / max(.10,-TransformWorldToViewDir(view).z);
                float path = min(toSurface,min(travel.x,min(travel.y,travel.z)));
                float trim = step(.001,_JetDrive);
                float power = lerp(_Exhaust.w,_JetDrive,trim);
                float density = _Exhaust.y;
                // A charged throat radiates locally at idle. Only a driven
                // nozzle or energized transfer field extends that luminous core.
                float reach = max(_Exhaust.x,_Exhaust.z);
                float jetLength = lerp(.17+.83*power+7.4*reach,.58+7.82*power,trim)
                                * (1-.20*density) * (1-.29*trim+.21*_Control);
                // Restrict all samples to the lit section, including for
                // head-on views where the full proxy spans nearly ten metres.
                float entry = 0;
                if (abs(ray.z)>.0001)
                {
                    float2 ends = (4.7-i.jet.z-float2(-.30,jetLength))/ray.z;
                    entry = max(0,min(ends.x,ends.y));
                    path = min(path,max(ends.x,ends.y));
                }
                clip(path-entry-.0001);
                float stepSize = (path-entry)/16;
                float seed = frac(52.982 * frac(dot(i.screen.xy,float2(.06711056,.00583715))));
                float3 color = 0;
                float haze = 0;
                // Separate the shock cells of adjacent nozzles on each bank.
                float3 center = TransformObjectToWorld(float3(0,0,0));
                float phase = frac(dot(center,float3(.357,.721,.131)))*6.283185;
                float time = _Time.y + phase;
                // Control volumes are elongated along Z. Crosswind bends the
                // plume in nozzle space independent of the viewing angle.
                float across = length(TransformObjectToWorldDir(float3(1,0,0),false));
                float2 wind = TransformWorldToObjectDir(_Gust.xyz,false).xy*across*density;

                // Integrate the luminous core and cooler expansion layer inside each bell's volume.
                [unroll(16)]
                for (int j=0;j<16;j++)
                {
                    float3 p = i.jet + (entry+(j+seed)*stepSize) * ray;
                    float d = 4.7-p.z;
                    float t = saturate((d+.30)/(jetLength+.30));
                    float edge = (1-smoothstep(.34,1,t)) * power;
                    float2 eddy = sin(float2(5.1,3.8)*d-float2(21,29)*time);
                    float2 axis = p.xy - (wind*.023 + density*(.14*eddy+float2(0,.10))) * t*t;
                    float jitter = sin(36*axis.x + 9*d - time*41)*sin(27*axis.y - time*35);
                    // Expansion cells weaken as turbulence mixes in cooler air.
                    float shocks = .48+.43*(1-t)*cos((d*7.3+.39*d*d)/(.6+power*.4)+.24*sin(time*19)+phase*.19);
                    float radius = .23 + .14*smoothstep(-.30,0,d) + t*(.34-.16*density)
                                 + (.15*jitter*t - .14*shocks)*density;
                    float r2 = dot(axis,axis) / max(.03,radius*radius);
                    float core = exp2(-3.2*r2);
                    float shell = exp2(-1.5*abs(r2-.84));
                    float3 hot = lerp(float3(.20,.46,1.22),float3(1.52,2.36,3.10),shocks*density);
                    hot += _Exhaust.z * float3(.20,.61,.79)*(1-.59*t);
                    hot = lerp(hot,float3(.36,.73,1.25),trim);
                    hot += _Control*float3(.41,.68,.86);
                    float3 flame = lerp(float3(.09,.2,.85),float3(1.4,.33,.055),density*smoothstep(.04,.77,t));
                    flame = lerp(flame,float3(.14,.42,1.1),trim);
                    color += edge*stepSize * (core*hot*(4-2.45*density*t) + shell*flame*(.46+.22*jitter));
                    haze += exp2(-.95*r2) * stepSize * edge * density;
                }
                float2 bend = sin(i.pos.yz*18 + i.pos.z*8 - time*33) * .006*saturate(haze);
                float weight = saturate(.42*haze)*(1-.8*trim);
                float3 refracted = SampleSceneColor(uv + bend);
                // Compress only very bright end-on paths, keeping the hot
                // centre blue-white while preserving the darker nozzle rims.
                color /= 1+.12*max(color.r,max(color.g,color.b));
                return half4(color*(1-.42*trim+.32*_Control) + refracted*weight,weight);
            }
            ENDHLSL
        }
    }
}
