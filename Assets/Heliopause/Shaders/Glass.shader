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
                // Stress from the nose propagates up to the lower edge of the windscreen.
                // Project each crack network onto its pane independently of the refraction normal.
                float pane=step(i.world.z,1);
                float2 hit=lerp(float2(clamp(_Fracture.x,-1.1,1.1),clamp(_Fracture.y,1.58,2.08)),
                                float2(clamp(_Fracture.z,-1.79,.11),clamp(_Fracture.y,1.13,1.78)),pane);
                float2 d=float2(lerp(i.world.x,i.world.z,pane),i.world.y)-hit;
                d.y*=lerp(1.38,1,pane);
                float rad=length(d);
                float strength=_Fracture.w*(1-abs(pane-step(_Fracture.z,1)));
                float fracture=0;
                if(strength>.08 && rad<1.35)
                {
                    float angle=atan2(d.y,d.x);
                    float a=angle + .024*sin(rad*36+angle*4) + .013*sin(rad*91-angle*7);
                    float spoke=(a+PI)*2.54648;
                    float id=floor(spoke+.5);
                    float2 flaw=Hash(float2(id,17));
                    float edgeDistance=abs(frac(spoke+.5)-.5)*max(.07,rad)*.38;
                    float span=(.36+.68*flaw.x)*min(1,strength+.3);
                    float width=.0016+.0026*flaw.y;
                    float split=(1-smoothstep(.0005,width,edgeDistance))*(1-smoothstep(span*.56,span,rad));
                    float r=rad*(1+.12*sin(angle*5)+.042*sin(angle*17));
                    float web=abs(frac(r*13+flaw.y*.7)-.5);
                    float ring=(1-smoothstep(.006,.039,web))*(1-smoothstep(.08,.42*strength+.09,r));
                    float edge=rad-(.096+.012*sin(9*a)+.007*cos(17*a))*strength;
                    if(strength>.62) clip(edge);
                    float rim=1-smoothstep(.001,.014,abs(edge));
                    fracture=saturate(max(split,.72*ring)+rim+.32*(1-smoothstep(.02,.17,rad)));
                    glass=lerp(glass,half3(.7,.85,.99),fracture);
                }
                return half4(lerp(glass,mist,_Mist),lerp(saturate(.046+.44*f+n.z*.84+fracture),1,_Mist));
            }
            ENDHLSL
        }
    }
}
