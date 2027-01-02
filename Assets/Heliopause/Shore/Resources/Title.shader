Shader "Heliopause/Title"
{
    // The picture behind the menu: the chosen ship at her berth in the dunes, drawn
    // by the game beforehand. The depth of every pixel lets the camera move and
    // the wind carry sand along the ground. It reads only its own names, so the
    // landing site can get ready behind it.
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "Title"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_TitlePlate); TEXTURE2D(_TitleDepth); TEXTURE2D(_TitleBefore); TEXTURE2D(_TitleBeforeDepth);
            TEXTURE2D(_TitleLanding);
            float4 _TitleLandingFit; // centred crop, zero while the menu is up
            float4 _TitleFit;       // scale and offset from the screen to the picture
            float4 _TitleLens;      // half width and height of the picture at one metre, nearest depth, iris
            float4 _TitleMove;      // way of the camera in metres, one over the metres to its pivot
            float4 _TitleGround;    // height of the eye, sine and cosine of its fall, metres to the ship
            float4 _TitleWind;      // metres it has blown, its strength, share of the new ship
            float _TitleFlip;       // -1 where the target keeps its rows bottom up

            struct Varyings { float4 at : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                float2 p=float2((id<<1) & 2,id & 2);
                o.at=float4(p*2-1,UNITY_NEAR_CLIP_VALUE,1);
                o.at.y*=_TitleFlip;
                o.uv=p;
                return o;
            }

            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }

            float Noise(float2 p)
            {
                float2 i=floor(p), f=p-i;
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            // Where the ray of this pixel meets the picture once the camera has moved.
            // Along it one over the depth falls evenly, so the first crossing from
            // the near end is the surface in front.
            float3 Meet(TEXTURE2D(depth),float2 ray)
            {
                float2 from=ray-_TitleMove.xy*_TitleMove.w, way=_TitleMove.xy-_TitleMove.z*from;
                float last=1, now=1;
                float2 half2=2*_TitleLens.xy;
                #define DEPTH(i) SAMPLE_TEXTURE2D_LOD(depth,sampler_LinearClamp,(from+way*(i)*_TitleLens.z)/half2+.5,0).r
                [loop] for(int k=11;k>=0;k--)
                {
                    now=k/11.0;
                    now*=now;
                    if(DEPTH(now)>=now) break;
                    last=now;
                }
                [unroll] for(int n=0;n<5;n++)
                {
                    float mid=.5*(now+last);
                    if(DEPTH(mid)>=mid) now=mid; else last=mid;
                }
                return float3((from+way*now*_TitleLens.z)/half2+.5,now);
            }

            // Sand that runs along the ground: long threads that wander across the
            // wind, in gusts. Metres to the right, up and ahead of the eye.
            float Drift(float3 p)
            {
                float2 g=float2(p.x,p.z);
                const float2 to=normalize(float2(-1,.34));
                float along=dot(g,to)-_TitleWind.x, aside=dot(g,float2(to.y,-to.x));
                aside+=1.3*Noise(float2(along*.06,aside*.11))+.45*Noise(float2(along*.21,aside*.35))+.14*Noise(float2(along*.9,aside*1.3));
                // Finer threads run together with the distance.
                float2 seen=saturate(float2(1.5-p.z*.018,1.6-p.z*.045));
                float threads=(.45*Noise(float2(along*.07,aside*.8))+.33*seen.x*Noise(float2(along*.15+7,aside*2.1))+.22*seen.y*Noise(float2(along*.34+3,aside*5.3)))
                    /(.45+.33*seen.x+.22*seen.y);
                float gust=Noise(float2((along+.45*_TitleWind.x)*.035,aside*.06+3));
                return smoothstep(.42,.92,threads)*smoothstep(.30,.85,gust);
            }

            float3 Develop(TEXTURE2D(plate),TEXTURE2D(depth),float2 ray)
            {
                float3 hit=Meet(depth,ray);
                float3 c=SAMPLE_TEXTURE2D_LOD(plate,sampler_LinearClamp,hit.xy,0).rgb;
                if(hit.z<.0008) return c;
                float z=_TitleLens.z>0 ? 1/(hit.z*_TitleLens.z) : 1e4;
                float2 tan2=(hit.xy-.5)*2*_TitleLens.xy;
                float3 p=float3(tan2.x,tan2.y*_TitleGround.z-_TitleGround.y,_TitleGround.z+tan2.y*_TitleGround.y)*z;
                p.y+=_TitleGround.x;
                // Not on the hull, which stands on level sand.
                float2 off=p.xz-float2(.206,.979)*_TitleGround.w;
                float hull=smoothstep(.5,.2,p.y-9*saturate(length(off)*.2-3.8));
                float sand=Drift(p)*hull*saturate(z*.12-.5)*saturate(1.35-z*.011);
                return c*(1+.55*_TitleWind.y*sand)+.012*_TitleWind.y*sand*float3(1,.72,.45);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                [branch] if(_TitleLandingFit.x>0)
                {
                    float2 photo=(i.uv-.5)*_TitleLandingFit.xy+.5;
                    float3 land=SAMPLE_TEXTURE2D_LOD(_TitleLanding,sampler_LinearClamp,photo,0).rgb;
                    // The list stays at the left regardless of the photo crop.
                    float shade=.92*(1-smoothstep(.25,.65,i.uv.x));
                    return float4(lerp(land,float3(.012,.025,.04),shade),1);
                }
                float2 uv=i.uv*_TitleFit.xy+_TitleFit.zw;
                float2 ray=(uv-.5)*2*_TitleLens.xy;
                float3 c=Develop(_TitlePlate,_TitleDepth,ray);
                if(_TitleWind.z<1) c=lerp(Develop(_TitleBefore,_TitleBeforeDepth,ray),c,_TitleWind.z);
                // The light falls off towards the menu, and a little into the corners.
                c*=lerp(.42,1,smoothstep(-.05,.46,i.uv.x));
                c*=lerp(.80,1,max(smoothstep(.16,.50,i.uv.y),smoothstep(.40,.62,i.uv.x)));
                c*=1-.16*smoothstep(.5,1.1,length((i.uv-.5)*float2(1.5,1.5)));
                c*=_TitleLens.w;
                // Noise of one step hides the steps an eight bit screen shows.
                float a=frac(52.9829189*frac(dot(i.at.xy,float2(.06711056,.00583715))));
                float b=frac(52.9829189*frac(dot(i.at.xy+31.7,float2(.00583715,.06711056))));
                return float4(SRGBToLinear(saturate(LinearToSRGB(saturate(c))+(a+b-1)/255)),1);
            }
            ENDHLSL
        }
    }
}
