Shader "Heliopause/Entry sheath"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-35" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float _Flux, _Advection;
            float3 _InverseRadii;
            struct Vertex
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 flow : TEXCOORD2;
            };

            Vertex Vert(float3 p : POSITION, float2 uv : TEXCOORD0)
            {
                Vertex o;
                float theta=saturate(p.z)*1.5707963;
                float tail=max(0,p.z-1);
                float2 spoke=p.xy;
                float2 lateral=spoke*sin(theta);
                float t=_Advection;
                float4 eddy=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                    float3(lateral*.29,p.z*.25-t*.18+uv.x*.12),0);
                float distance=tail*(9+10*_Flux);
                float radius=lerp(.961,1.011,uv.x)+tail*(.26+1.13*eddy.g)+(.025+tail*.25)*(eddy.b-.22);
                float3 shape=float3(lateral,cos(theta));
                // The outboard engine housings give the stern a broad,
                // squared section. Transition from a round bow to a fourth-
                // power superellipsoid there, including along the wake.
                float3 n=TransformObjectToWorldDir(shape,false)*_InverseRadii;
                float3 downstream=TransformObjectToWorldDir(float3(0,0,-1));
                float rear=smoothstep(0,.50,-n.z-distance*downstream.z*_InverseRadii.z);
                float3 n2=n*n;
                radius*=lerp(1,1.23*rsqrt(sqrt(dot(n2,n2))),rear);
                float3 displaced=shape*radius;
                displaced.xy+=(eddy.ga-.46)*tail*(.13+.32*tail);
                displaced.z-=distance/length(TransformObjectToWorldDir(float3(0,0,1),false));
                o.world=TransformObjectToWorld(displaced);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=normalize(lerp(n,n*n2,rear)*_InverseRadii);
                o.flow=float4(spoke*smoothstep(0,.40,p.z),p.z,uv.x);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 view=normalize(_WorldSpaceCameraPos-i.world);
                float incidence=abs(dot(normalize(i.normal),view));
                float edge=pow(1-saturate(incidence),3);
                float arc=i.flow.z;
                float tail=saturate(arc-1);
                float layer=i.flow.w;
                float t=_Advection;
                float2 across=i.flow.xy;
                // Long streamlines leave the shock and shear into separate
                // filaments. Sample the seamless volume in flow coordinates.
                float phase=arc*.49-t*(.49+.09*layer);
                float4 eddy=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,float3(across*.39,phase));
                float3 cells=float3(across*.71,phase*1.48+.15*layer);
                float4 knots=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,cells+.07*eddy.bga);
                float2 curl=across+.12*(eddy.ga-.45)*(.32+tail)+.056*(knots.gb-.37);
                float4 threads=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,float3(curl*1.37,phase*.73+layer));
                float4 fine=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,float3(curl*4.23,phase*1.68));
                float streak=saturate(.38*eddy.g+.49*threads.r+.38*fine.b+.23*knots.g-.14);
                float density=smoothstep(.22,.81,streak);
                float decay=1-smoothstep(.28+streak*.52,1,tail);
                float hot=pow(1-saturate(arc*.92),2);
                float core=lerp(.15+.75*density,.01+density*density,layer);
                core=lerp(core,core*pow(density,2)*1.7,smoothstep(.56,1.42,arc));
                float strength=_Flux*core*(1-.77*layer)*decay;
                float3 tint=lerp(float3(1,.036,.006),float3(1.3,.26,.037),saturate(streak*.76+hot-.6*tail));
                tint+=float3(.7,.96,.61)*hot*_Flux;
                float grazing=.105+1.53*edge*(1-.72*smoothstep(.62,1.44,arc))+.31*hot;
                // The transparent gas radiates most intensely along grazing
                // lines of sight. Looking into the flow retains a sightline.
                if (dot(view,i.normal)<0)
                {
                    grazing*=.23+.60*smoothstep(.1,.65,arc);
                    tint+=float3(.04,.07,.19)*(1-density);
                }
                return half4(tint*strength*grazing,0);
            }
            ENDHLSL
        }
    }
}
