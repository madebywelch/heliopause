Shader "Heliopause/Pressure glass"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };
            float _Flight, _Mist;
            float4 _Gust, _Fracture;
            Varyings Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(n);
                return o;
            }

            float2 Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx+q.yz)*q.zy);
            }
            // xy surface gradient, z coverage. Droplets run in little bursts down slanted tracks.
            float3 Beads(float2 uv, float density, float speed)
            {
                float2 p = uv * density;
                float r = Hash(float2(floor(p.x),density)).x;
                float t = _Time.y * speed * (.25 + r);
                p.y += t + r * 12 + .09*sin(t * 5);
                float2 h = Hash(floor(p));
                float2 v = frac(p) - .5 - (h-.5)*.54;
                v.y *= .70;
                v /= .035 + .12 * h.y * h.y;
                float k = dot(v,v);
                return float3(v,1) * (1 - smoothstep(.62,1,k)) * smoothstep(.22,.49,h.x);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float side = step(.5,abs(i.normal.x));
                float2 uv = float2(lerp(i.world.x,i.world.z,side),i.world.y);
                float across = lerp(_Gust.x,_Gust.z,side);
                // The lateral component of wind shears the running film. Pinned beads stay fixed.
                float2 stream = uv + float2(uv.y*across*.021,0);
                float3 n = Beads(uv,26,0) + Beads(uv,65,.15) + Beads(stream,15,1.6+_Gust.w*.12);
                n *= 1 - _Flight;
                float2 screen = GetNormalizedScreenSpaceUV(i.pos);
                float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                float f = pow(1-saturate(abs(dot(ray,i.normal))), 4);
                half3 sky = SampleSceneColor(saturate(screen + n.xy*.015));
                half3 shine = pow(saturate(dot(n.xy,float2(-.45,.90))), 5) * half3(.6,.75,.9);
                half3 glass = lerp(half3(.09,.15,.22),sky*.84+shine,saturate(n.z));
                half3 mist = lerp(half3(.32,.43,.56),half3(.65,.74,.82),saturate(ray.y+.43));
                float2 hit = lerp(float2(clamp(_Fracture.x,-1,1),max(1.25,_Fracture.y)),_Fracture.zy,side);
                float2 d = float2(lerp(i.world.x,i.world.z,side),i.world.y)-hit;
                float rad=length(d);
                float a=atan2(d.y,d.x)+.08*sin(rad*74)+.025*sin(rad*187);
                float fracture = (1-smoothstep(.014,.044,abs(sin(a*6.5))))*(1-smoothstep(.025,.75*_Fracture.w+.03,rad));
                fracture *= step(.09,_Fracture.w)*(1-abs(side-step(_Fracture.z,1)));
                glass+=.7*fracture;
                return half4(lerp(glass,mist,_Mist),lerp(saturate(.046+.44*f+n.z*.84+fracture),1,_Mist));
            }
            ENDHLSL
        }
    }
}
