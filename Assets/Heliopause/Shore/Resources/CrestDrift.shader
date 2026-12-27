Shader "Heliopause/Crest drift"
{
    // Sheets of saltating sand that leave a dune at its brink and sink in the
    // lee. CrestDrift.cs supplies one point of crest for each instance.
    SubShader
    {
        Tags { "Queue"="Transparent-26" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"

            StructuredBuffer<float4> _CrestSheets; // Point on the brink, seed
            float4x4 _CrestFrame;
            float4 _CrestWind;                     // Metres a second east and north, strength

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float4 uv : TEXCOORD1; // Along, up, seed, metres to the eye
            };

            Vertex Vert(uint id : SV_VertexID, uint sheet : SV_InstanceID)
            {
                float4 at = _CrestSheets[sheet];
                uint corner = id%6;
                float2 uv = float2(corner==1 || corner==2 || corner==4,corner==2 || corner>=4);
                uv.x = (uv.x+id/6)/8;
                float3 eye = mul(transpose((float3x3)_CrestFrame),_WorldSpaceCameraPos-_CrestFrame._m03_m13_m23);
                float3 way = normalize(float3(_CrestWind.x,0,_CrestWind.y));
                float reach = (17+22*at.w)*(.6+.4*_CrestWind.z), run = uv.x*reach;
                // Grains leave the brink level and fall as they slow.
                float3 p = at.xyz+way*(run-2-5*frac(at.w*17.1))+float3(0,.10+.05*run-.0052*run*run,0);
                // Turn the sheet about the wind until it faces the eye.
                float3 side = cross(way,eye-p);
                side *= rsqrt(max(1e-4,dot(side,side)));
                side *= side.y<0 ? -1 : 1;
                float height = (1.1+.15*run)*(.6+.9*frac(at.w*7.3));
                // Seen from above it lies along the crest and must cover it.
                height = lerp(height,9,smoothstep(.45,.95,1-abs(side.y))*step(p.y,eye.y));
                p += side*height*(uv.y-.28);
                Vertex o;
                o.p = mul(_CrestFrame,float4(p,1)).xyz;
                o.clip = TransformWorldToHClip(o.p);
                o.uv = float4(uv,at.w,distance(o.p,_WorldSpaceCameraPos));
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float speed = length(_CrestWind.xy);
                // Grains draw the air out into threads eight times as long as wide.
                float2 q = float2(i.uv.x*1.5-frac(_Time.y*speed*.011)*3,i.uv.y*.8);
                float4 sheet = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,float3(q.x/3,q.y,i.uv.z*5.1));
                float4 grit = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    float3(q.x+.10*sheet.r,q.y*2.9,i.uv.z*3.3+_Time.y*.05));
                float across = 1-abs(2*i.uv.y-1);
                float body = smoothstep(0,.34,i.uv.x)*pow(saturate(1-i.uv.x),1.35)*across*across*(3-2*across);
                // Gusts travel along the ridge and let it rest between them.
                float gust = smoothstep(.30,.66,SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                    float3(i.uv.z,_Time.y*.031,.4),0).g+.28*_CrestWind.z-.12);
                float density = body*gust*saturate(.15+1.9*(sheet.g-.34)+.9*(grit.a-.45));
                float fade = smoothstep(7,18,i.uv.w)*(1-smoothstep(230,355,i.uv.w));
                float opacity = .50*fade*(1-exp2(-3.4*density*_CrestWind.z));
                clip(opacity-.002);
                float cosine = saturate(dot(normalize(i.p-_WorldSpaceCameraPos),_MainLightPosition.xyz));
                float phase = .36+.3*pow(cosine,3)+.5*pow(cosine,14);
                float3 color = float3(.72,.45,.21)*(_MainLightColor.rgb*phase*1.15+GroundLight()*float3(.40,.34,.26));
                float haze = i.uv.w*_MarineFog.w;
                color = lerp(color,_MarineFog.rgb,1-exp(-min(36,haze*haze)));
                return half4(color*opacity,opacity);
            }
            ENDHLSL
        }
    }
}
