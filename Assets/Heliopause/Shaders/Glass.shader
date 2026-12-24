Shader "Heliopause/Pressure glass"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "MarineSky.hlsl"
            #include "../Shore/WaterContact.hlsl"
            TEXTURECUBE(_CabinRadiance); SAMPLER(sampler_CabinRadiance);
            float4 _CabinMin, _CabinMax, _CabinProbe;
            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 pane : TEXCOORD2; };
            float _Flight, _Mist;
            float4 _Gust, _Faults[12];
            float _FaultCount, _RainAmount;
            Varyings Vert(float3 p : POSITION, float3 n : NORMAL, float3 pane : TEXCOORD0)
            {
                Varyings o;
                o.pane = pane;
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
            half3 Reflection(float3 p, float3 reflected, float film)
            {
                // The inner laminate faces the cabin. The outer face sees
                // the same banked sky and cloud column as the water below.
                if(all(abs(_WorldSpaceCameraPos-float3(0,1.13,-1.1)) < float3(1.9,1.2,5.0)))
                {
                    if(_CabinProbe.w<=0) return 0;
                    float3 lookup=BoxProjectedCubemapDirection(reflected,clamp(p,_CabinMin.xyz,_CabinMax.xyz),
                                                              _CabinProbe,_CabinMin,_CabinMax);
                    return SAMPLE_TEXTURECUBE_LOD(_CabinRadiance,sampler_CabinRadiance,lookup,.65+film*1.5).rgb;
                }
                float3 q = _FlightRotation.xyz;
                float3 r = reflected+2*cross(q,cross(q,reflected)+_FlightRotation.w*reflected);
                half3 sky=MarineSky(r,.08+film*.17)*smoothstep(-.22,.16,r.y);
                return sky*(1-_Flight);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float side = step(.5,abs(i.normal.x));
                float2 uv = float2(lerp(i.world.x,i.world.z,side),i.world.y);
                float across = lerp(_Gust.x,_Gust.z,side);
                // The lateral component of wind shears the running film. Pinned beads stay fixed.
                float2 stream = uv + float2(uv.y*across*.021,0);
                float3 n = Beads(uv,26,0) + Beads(uv,65,.15) + Beads(stream,15,1.6+_Gust.w*.12);
                n *= _RainAmount;
                float2 screen = GetNormalizedScreenSpaceUV(i.pos);
                float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                float3 normal=normalize(i.normal);
                float3 gradient=float3(n.x*(1-side),n.y,n.x*side);
                float3 reflected=reflect(ray,normalize(normal+gradient*.13));
                float f = pow(1-saturate(abs(dot(ray,normal))),5);
                half3 specular=Reflection(i.world,reflected,saturate(n.z));
                half3 sky = SampleSceneColor(saturate(screen + n.xy*.015));
                half3 shine = pow(saturate(dot(n.xy,float2(-.45,.90))), 5) * half3(.6,.75,.9);
                half3 glass = lerp(half3(.09,.15,.22),sky*.84+shine,saturate(n.z));
                half3 mist = lerp(half3(.32,.43,.56),half3(.65,.74,.82),saturate(ray.y+.43));
                // Irregular laminated crazing follows the actual perforations.
                // The mesh tags each triangle with its own projection and mark
                // offset so fractures stop at the frame, including curved cheeks.
                float fracture=0;
                [loop] for(int k=0;k<(int)_FaultCount;k++)
                {
                    float4 fault=_Faults[(int)round(i.pane.z)+k];
                    if(fault.w<=0) continue;
                    float2 d=i.pane.xy-fault.xy;
                    float r=length(d);
                    if(r>1.68) continue;
                    float damage=saturate(fault.w);
                    float2 q=d+float2(sin(d.y*43+d.x*13),sin(d.x*67-d.y*21))*.0028;
                    float angle=atan2(q.y,q.x);
                    float2 edges=float2(8,8);
                    float2 id=0;
                    float2 p=q*(11+3*damage)+k*13;
                    [unroll] for(int y=-1;y<=1;y++)
                    [unroll] for(int x=-1;x<=1;x++)
                    {
                        float2 cell=floor(p)+float2(x,y);
                        float2 jitter=Hash(cell);
                        float e=length(cell+jitter-p);
                        if(e<edges.x) { edges.y=edges.x; edges.x=e; id=jitter; }
                        else edges.y=min(edges.y,e);
                    }
                    float ring=1-smoothstep(.003,.037,edges.y-edges.x);
                    float reach=fault.z+.08+damage*.22;
                    float ice=ring*(1-smoothstep(reach*.74,reach+.19,r));
                    float traces=0;
                    [unroll] for(int j=0;j<13;j++)
                    {
                        float2 seed=Hash(float2(j,17.4+k));
                        float a=angle+6.283185*(j+seed.x)/13
                               +.11*sin(8*r+seed.y*17)+.018*sin(r*65+seed.x*6);
                        float edge=abs(sin(a))*max(.08,r);
                        float w=.001+seed.x*.0022;
                        float span=.23+damage*seed.y*1.2;
                        traces=max(traces,(1-smoothstep(0,w,edge))*step(0,cos(a))*(1-smoothstep(.4*span,span,r)));
                    }
                    float spall=(1-smoothstep(fault.z*.85,fault.z+.08,r))*(.22+id.y*.58);
                    float craze=max(ice*.88,traces)*saturate(5*damage);
                    float alpha=saturate(spall+craze);
                    float2 uvGlint=UnityStereoTransformScreenSpaceTex(saturate(screen+(id-.5)*.09));
                    uvGlint=ClampAndScaleUVForBilinear(uvGlint,_CameraOpaqueTexture_TexelSize.xy);
                    float3 glint=SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture,sampler_CameraOpaqueTexture,uvGlint,0).rgb;
                    glass=lerp(glass,glint*.83+half3(.12,.155,.18),alpha);
                    glass+=craze*(.23+.38*id.x);
                    fracture=max(fracture,alpha);
                }
                float2 contact = WaterContact(i.world);
                float depth = contact.x, bubbles = contact.y;
                float wet = smoothstep(-.035,.05,depth)*saturate(dot(_WaterPlane.xyz,_WaterPlane.xyz));
                float3 water=sky*float3(.19,.46,.58)+float3(.006,.042,.06);
                water*=exp(-max(0,depth)*.27);
                water+=float3(.18,.24,.29)*bubbles*exp(-abs(depth)*5);
                float alpha=lerp(saturate(.018+n.z*.84+fracture),1,_Mist);
                // Schlick reflectance for laminated glass (n ~ 1.5).
                float fresnel=(.04+.96*f)*(1-wet)*(1-fracture);
                float transmitted=alpha*(1-fresnel);
                float opacity=transmitted+fresnel;
                half3 pane=(lerp(glass,mist,_Mist)*transmitted+specular*fresnel)/opacity;
                return half4(lerp(pane,water,wet),max(opacity,wet*.85));
            }
            ENDHLSL
        }
    }
}
