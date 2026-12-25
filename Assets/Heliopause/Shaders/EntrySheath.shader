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
            TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);
            float _Flux, _Advection;
            float4 _InverseRadii;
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
                // The original vessel has a rounded bow. Kestrel carries its
                // shoulders further forward, so both ends use a fourth-power
                // section with a little extra width over the aft drives.
                float3 n=TransformObjectToWorldDir(shape,false)*_InverseRadii.xyz;
                float3 downstream=TransformObjectToWorldDir(float3(0,0,-1));
                float rear=smoothstep(0,.50,-n.z-.46*distance*downstream.z*_InverseRadii.z);
                float3 n2=n*n;
                float shoulder=rsqrt(sqrt(max(dot(n2,n2),1e-6)));
                radius*=lerp(lerp(1,1.23*shoulder,rear),shoulder*(1+.10*rear),_InverseRadii.w);
                float3 displaced=shape*radius;
                displaced.xy+=(eddy.ga-.46)*tail*(.13+.32*tail);
                displaced.z-=distance/length(TransformObjectToWorldDir(float3(0,0,1),false));
                o.world=TransformObjectToWorld(displaced);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=normalize(lerp(n,n*n2,max(rear,_InverseRadii.w))*_InverseRadii.xyz);
                o.flow=float4(spoke*smoothstep(0,.58,p.z),p.z,uv.x);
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
                // Meridians on an ellipsoid diverge rapidly at the bow,
                // then run parallel downstream. Roll the incoming flow into
                // cross-stream eddies before breaking it into filaments.
                float3 flow=float3(i.flow.xy,arc+2.73*tail-t*(1.11+.27*layer));
                float4 rolls=SAMPLE_TEXTURE3D(_CloudTexture,sampler_CloudTexture,
                    flow*.55+float3(-.06*t,.19*layer,.12));
                float3 curl=float3(rolls.a,rolls.r,rolls.g)-.5;
                float3 q=flow+curl*float3(.37,.26,.24);
                float4 eddy=SAMPLE_TEXTURE3D(_CloudTexture,sampler_CloudTexture,q*1.1+.09*layer);
                float3 wisps=q+float3(eddy.a-.5,eddy.g-.5,eddy.r-.5)*.14;
                float4 cells=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,wisps*.72);
                float4 fine=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,wisps*1.88+.031*cells.gbr);
                float mass=.36*rolls.r+.25*eddy.a+.23*cells.g+.10*cells.r+.06*fine.r;
                float density=smoothstep(.39,.69,mass);
                float decay=1-smoothstep(.11+density*.48,.59+density*.41,tail);
                float core=pow(1-saturate(arc*.92),2);
                float sheet=lerp(.012+1.06*density*density,.023+.35*density,layer);
                float strike=lerp(.65,.085,layer)*(core+.03);
                float strength=_Flux*decay*(sheet+strike);
                float3 tint=lerp(float3(1,.019,.004),float3(1.42,.149,.019),density);
                tint+=float3(.82,.78,.43)*core*_Flux+float3(.53,.27,.081)*pow(density,4)*_Flux;
                // Close to stagnation the compressed gas brightens at a
                // grazing angle. Farther aft it separates into porous knots.
                // Feather both surfaces at tangency to avoid a rigid rim.
                float wake=smoothstep(.71,1.16,arc);
                float grazing=lerp(.19+.53*edge+.18*core,.22,wake);
                float rim=smoothstep(.04,.36,incidence);
                grazing*=lerp(.12+.88*rim,rim*smoothstep(.08,.54,density),wake);
                if (dot(view,i.normal)<0)
                {
                    grazing*=.47+.69*smoothstep(.1,.7,arc);
                    tint+=float3(.051,.023,.104)*(1-density);
                }
                return half4(tint*strength*grazing,0);
            }
            ENDHLSL
        }
    }
}
