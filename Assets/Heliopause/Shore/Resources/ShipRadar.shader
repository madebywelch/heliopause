Shader "Heliopause/Terrain radar"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D_FLOAT(_RadarDepth);
            TEXTURE2D(_Pane);
            float4x4 _Deck;
            float4 _Origin, _Limits, _Track; // track direction, distance along it, ribbons enabled
            float4 _Ring, _LastRing; // centre, seconds since the pulse met the ground, seconds to the rim
            float4 _Sweep;           // reach of both, draws its own front, share without a pulse
            float _Caution, _Below;  // _Below: height of the ground under the ship
            half4 _Dry, _Steep, _Wave, _Water;

            float4 Vert(uint id : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(id);
            }

            // Measure each axis separately in pixels (Ben Golus, The Best Darn Grid
            // Shader). Fade out the compressed axis as the view becomes edge-on.
            float Grid(float2 p,float2 pixel,float pitch,float weight,bool wet)
            {
                float2 d=abs(frac(p/pitch+.5)-.5);
                float2 ink=saturate(.5+.5*weight-d*pitch/pixel);
                ink*=1-smoothstep(.08,.19,pixel/pitch);
                if(wet) ink*=1-smoothstep(.32,.42,d.yx);
                return max(ink.x,ink.y);
            }

            float Ribbon(float along,float pixel,float pitch,float weight)
            {
                float d=abs(frac(along/pitch+.5)-.5)*pitch/pixel;
                return saturate(.5+.5*weight-d)*(1-smoothstep(.09,.17,pixel/pitch));
            }

            // Match GroundGrid.Shown.
            float Swept(float2 p,float4 ring,float reach)
            {
                float away=length(p-ring.xy)/reach;
                float since=ring.z-ring.w*sqrt(min(1,away));
                return ring.w<=0 || away>1 ? 0 : smoothstep(0,.35,since)*(1-smoothstep(15,18,since))*(1-smoothstep(.93,1,away));
            }

            float Depth(int2 at) { return LOAD_TEXTURE2D(_RadarDepth,at).r; }
            float4 Around(int2 at,int k)
            {
                return float4(Depth(at-int2(k,0)),Depth(at+int2(k,0)),Depth(at-int2(0,k)),Depth(at+int2(0,k)));
            }
            float Bend(float4 by,float raw) { return max(abs(by.x+by.y-2*raw),abs(by.z+by.w-2*raw))/max(raw,1e-9); }
            float3 Seen(float2 at,float raw)
            {
                return ComputeWorldSpacePosition(at/_ScaledScreenParams.xy,raw,UNITY_MATRIX_I_VP);
            }

            half4 Frag(float4 at : SV_POSITION) : SV_Target
            {
                float2 uv=at.xy/_ScaledScreenParams.xy;
                int2 here=int2(at.xy);
                float pane=SAMPLE_TEXTURE2D_LOD(_Pane,sampler_LinearClamp,uv,0).r;
                float raw=Depth(here);
                float3 world=ComputeWorldSpacePosition(uv,raw,UNITY_MATRIX_I_VP);
                float3 p=mul((float3x3)_Deck,world);
                float range=length(world-_WorldSpaceCameraPos);
                float3 dx=ddx(p), dy=ddy(p);
                float scale=max(.85,_ScaledScreenParams.y/1080);
                float away=length(p.xz-_Ring.xy);
                float edge=_Sweep.x*pow(saturate(_Ring.z/max(.01,_Ring.w)),2);
                // A discontinuity at the window rim can be kilometres wide.
                // Never widen the pulse to match it.
                float front=(edge-away)/clamp(fwidth(away),.01,max(.1,.02*range));
                UNITY_BRANCH if(pane<.8 || range>2400) return 0;
                float wave=_Ring.z>0 && _Ring.z<_Ring.w ? .7*_Sweep.z*saturate(1.3*scale-abs(front)) : 0;
                float radius=length(p.xz);
                float shown=max(_Sweep.w*(1-smoothstep(800,1100,radius)),
                    max(Swept(p.xz,_Ring,_Sweep.x),Swept(p.xz,_LastRing,_Sweep.y)));
                UNITY_BRANCH if(max(shown,wave)<.004) return 0;

                // Reversed depth is linear on the screen across a plane. Leaves, trunks and
                // roof edges bend it, by about their height over the ground behind them.
                // Share the four outline samples with the slope and ground tests.
                int k=max(1,(int)round(scale));
                float4 by=Around(here,k);
                float bend=Bend(by,raw);
                float drop=max(.05*range,mul((float3x3)_Deck,_WorldSpaceCameraPos).y-p.y);
                float3 n=mul((float3x3)_Deck,cross(Seen(at.xy+float2(k,0),by.y)-Seen(at.xy-float2(k,0),by.x),
                    Seen(at.xy+float2(0,k),by.w)-Seen(at.xy-float2(0,k),by.z)));
                float up=abs(n.y)*rsqrt(max(1e-20,dot(n,n)));
                float ground=(1-smoothstep(.25,.7,bend*drop))*smoothstep(.12,.25,up);
                // The bow and the legs are not land.
                bool own=radius<9;
                if(own && p.y>_Below+1) ground=0;

                float tide=p.y+_Origin.y-_Limits.y;
                float coast=abs(tide)/max(.001,abs(dx.y)+abs(dy.y));
                // Only the footprint below the ship has a four-leg reading.
                bool feet=radius<8 && _Limits.z<80;
                bool wet=tide<0 || (feet && _Limits.w>0);
                // Blades of grass and leaves lean every way. A steep slope is smooth.
                bool caution=feet ? _Caution>0 : up<_Limits.x && bend*drop<.12;
                float lod=clamp(log2(max(1,range/56)),0,7);
                float pitch=4*exp2(floor(lod));
                float blend=smoothstep(0,1,frac(lod));
                float stroke;
                if(_Track.w>0)
                {
                    float along=dot(p.xz,_Track.xy)+_Track.z;
                    float pixel=max(.0001,length(float2(dot(dx.xz,_Track.xy),dot(dy.xz,_Track.xy))));
                    float width=4*scale;
                    stroke=lerp(Ribbon(along,pixel,pitch,width),Ribbon(along,pixel,pitch*2,width),blend);
                }
                else
                {
                    float2 pixel=max(.0001,sqrt(dx.xz*dx.xz+dy.xz*dy.xz));
                    float weight=(caution && !wet?1.2:.8)*scale;
                    float2 cell=p.xz+_Origin.xz;
                    stroke=lerp(Grid(cell,pixel,pitch,weight,wet),Grid(cell,pixel,pitch*2,weight,wet),blend);
                }
                float alpha=stroke*ground*(wet?.45:caution?.5:.4);
                half3 ink=wet?_Water.rgb:caution?_Steep.rgb:_Dry.rgb;
                if(_Track.w>0 && !wet && !caution)
                {
                    ink=_Wave.rgb;
                    alpha=stroke*ground*.8;
                }
                if(coast<1.3 && ground>.5)
                {
                    ink=_Water.rgb;
                    alpha=max(alpha,.6*saturate(1.3-coast));
                }
                // Only the outline of what stands high enough near the ship to hit it.
                float behind=raw/max(1e-9,min(min(by.x,by.y),min(by.z,by.w)))-1;
                if(!own && range<35 && p.y>_Below+1.5 && behind*range>2)
                {
                    ink=_Steep.rgb;
                    alpha=.5;
                }
                alpha*=shown;
                if(wave>alpha) { ink=_Wave.rgb; alpha=wave; }
                return half4(ink,alpha*(1-smoothstep(1800,2400,range)));
            }
            ENDHLSL
        }
    }
}
