Shader "Heliopause/Crowd card"
{
    // Somebody a few pixels tall. Two triangles face the eye and the pixels
    // work out which limb they are looking at, from the same pose as ever.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #define _CROWD_FAR
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/Crowd.hlsl"
        struct Corner { float3 p : POSITION; uint id : SV_InstanceID; };
        struct Card
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float2 at : TEXCOORD1;
            nointerpolation float2 draw : TEXCOORD2;
            nointerpolation float4 frame : TEXCOORD3; // right xz, metres to a pixel
        };
        static const float2 Middle=float2(0,.93);

        Card Deal(Corner v)
        {
            Card o;
            o.draw=_CrowdDraws[_CrowdFirst+v.id];
            uint body=4*(uint)o.draw.x;
            float3 feet=_CrowdBodies[body].xyz, up=Turn(_CrowdBodies[body+1],float3(0,1,0));
            float3 middle=feet+up*Middle.y, view=middle-_WorldSpaceCameraPos;
            float3 right=normalize(cross(up,view));
            float3 across=normalize(cross(view,right));
            o.at=v.p.xy*float2(.62,1.0);
            o.p=middle+right*o.at.x+across*o.at.y;
            o.positionCS=TransformWorldToHClip(o.p);
            o.frame=float4(right,length(view)*2/(UNITY_MATRIX_P._m11*_ScreenParams.y));
            return o;
        }

        // Joint to joint in rest pose metres with a radius, bone and paint.
        static const int Limbs=11;
        static const float4 A[Limbs]={float4(0,1.27,-.03,.200),float4(0,1.02,-.02,.175),float4(0,1.56,.012,.158),
            float4(-.224,1.343,-.008,.085),float4(.224,1.343,-.008,.085),float4(-.290,1.063,.042,.075),float4(.290,1.063,.042,.075),
            float4(-.114,.875,0,.105),float4(.114,.875,0,.105),float4(-.139,.486,.031,.088),float4(.139,.486,.031,.088)};
        static const float4 B[Limbs]={float4(0,1.10,-.03,0),float4(0,.92,0,0),float4(0,1.60,.012,1),
            float4(-.290,1.063,.042,2),float4(.290,1.063,.042,3),float4(-.268,.84,.31,4),float4(.268,.84,.31,5),
            float4(-.139,.486,.031,8),float4(.139,.486,.031,9),float4(-.156,.10,.05,10),float4(.156,.10,.05,11)};

        float3 Joint(uint body,float3 rest,uint bone)
        {
            float4 state=_CrowdBodies[body+2], turn=_CrowdBodies[body+1];
            uint a=(uint)state.y+2*bone, b=(uint)state.z+2*bone;
            float4 was=_CrowdBones[a+1], now=_CrowdBones[b+1];
            float3 p=lerp(was.xyz+Turn(_CrowdBones[a],rest)*(1+was.w),now.xyz+Turn(_CrowdBones[b],rest)*(1+now.w),state.w);
            return _CrowdBodies[body].xyz+Turn(turn,p);
        }

        // The limb in front of this pixel and the way it faces there.
        int Find(Card i,out float3 normal,out float3 rest)
        {
            #if CROWD
                Fray(i.positionCS.xy,i.draw.y);
            #endif
            uint body=4*(uint)i.draw.x;
            float3 up=Turn(_CrowdBodies[body+1],float3(0,1,0));
            float3 middle=_CrowdBodies[body].xyz+up*Middle.y;
            float3 right=i.frame.xyz, view=normalize(middle-_WorldSpaceCameraPos), across=normalize(cross(view,right));
            int found=-1;
            float nearest=1e9;
            normal=-view;
            rest=0;
            [loop] for(int k=0;k<Limbs;k++)
            {
                float3 a=Joint(body,A[k].xyz,(uint)B[k].w)-middle, b=Joint(body,B[k].xyz,(uint)B[k].w)-middle;
                float2 p=float2(dot(a,right),dot(a,across)), q=float2(dot(b,right),dot(b,across))-p, d=i.at-p;
                float t=saturate(dot(d,q)/max(1e-6,dot(q,q)));
                d-=q*t;
                // Thin limbs keep at least half a pixel, or they would sparkle.
                float r=max(A[k].w,.5*i.frame.w), out2=dot(d,d);
                if(out2>r*r) continue;
                float bulge=sqrt(max(0,r*r-out2)), depth=dot(lerp(a,b,t),view)-bulge;
                if(depth>=nearest) continue;
                nearest=depth;
                found=k;
                normal=normalize(right*d.x+across*d.y-view*bulge);
                rest=lerp(A[k].xyz,B[k].xyz,t);
            }
            clip(found);
            return found;
        }
        ENDHLSL

        Pass
        {
            Name "Card"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Deal
            #pragma fragment Shade
            #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            TEXTURECUBE(_DomeSky);
            SAMPLER(sampler_DomeSky);
            half4 Shade(Card i) : SV_Target
            {
                float3 n, rest;
                int limb=Find(i,n,rest);
                float3 L=_MainLightPosition.xyz, v=GetWorldSpaceNormalizeViewDir(i.p);
                half3 light=SampleSH(n)*.8+_MainLightColor.rgb*saturate(dot(n,L));
                half3 color;
                if(limb==2)
                {
                    float3 r=reflect(-v,n);
                    color=SAMPLE_TEXTURECUBE_LOD(_DomeSky,sampler_DomeSky,r,4).rgb*.50+_MainLightColor.rgb*.30*pow(saturate(dot(r,L)),24);
                }
                else
                {
                    // Averages of the finished cloth, seams, rubber and dust.
                    half3 cloth=lerp(half3(.058,.052,.043),half3(.110,.097,.077),smoothstep(.2,1.3,rest.y));
                    half3 soil=lerp(half3(.155,.128,.092),half3(.36,.205,.105),Aerosol(_WorldVariant));
                    cloth=lerp(cloth,soil,.34*smoothstep(.72,.04,rest.y));
                    color=cloth*light;
                }
                return half4(BlendDistanceFog(color,i.positionCS),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Deal
            #pragma fragment Depth
            half4 Depth(Card i) : SV_Target { float3 n,rest; Find(i,n,rest); return i.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Deal
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Card i) : SV_Target { float3 n,rest; Find(i,n,rest); return half4(PackNormalWSToTexture(n),0); }
            ENDHLSL
        }
    }
}
