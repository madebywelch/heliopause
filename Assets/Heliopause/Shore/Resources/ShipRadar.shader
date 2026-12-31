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
            float4 _Origin, _Limits;
            float _Caution;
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

            half4 Frag(float4 at : SV_POSITION) : SV_Target
            {
                float2 uv=at.xy/_ScaledScreenParams.xy;
                float pane=SAMPLE_TEXTURE2D_LOD(_Pane,sampler_LinearClamp,uv,0).r;
                float raw=LOAD_TEXTURE2D(_RadarDepth,int2(at.xy)).r;
                float3 world=ComputeWorldSpacePosition(uv,raw,UNITY_MATRIX_I_VP);
                float3 p=mul((float3x3)_Deck,world);
                float range=length(world-_WorldSpaceCameraPos);
                float3 dx=ddx(p), dy=ddy(p);
                float2 pixel=max(.0001,sqrt(dx.xz*dx.xz+dy.xz*dy.xz));
                float3 n=cross(dx,dy);
                float up=abs(n.y)*rsqrt(max(1e-20,dot(n,n)));
                float radius=length(p.xz);
                // A discontinuity at the window rim can be kilometres wide.
                // Never widen the pulse to match it.
                float front=(_Origin.w-radius)/clamp(fwidth(radius),.01,max(.1,.02*range));
                float tide=p.y+_Origin.y-_Limits.y;
                float coast=abs(tide)/max(.001,fwidth(p.y));
                float edge=fwidth(range);
                clip(min(pane-.8,2400-range));
                clip(front+1);

                // Only the footprint below the ship has a four-leg reading.
                bool feet=radius<8 && _Limits.z<80;
                bool wet=tide<0 || (feet && _Limits.w>0);
                bool caution=feet ? _Caution>0 : up<_Limits.x;
                float scale=max(.85,_ScaledScreenParams.y/1080);
                float weight=(caution && !wet?1.5:1)*scale;
                float lod=clamp(log2(max(1,range/42)),0,7);
                float pitch=2*exp2(floor(lod));
                float2 cell=p.xz+_Origin.xz;
                float stroke=lerp(Grid(cell,pixel,pitch,weight,wet),Grid(cell,pixel,pitch*2,weight,wet),
                    smoothstep(0,1,frac(lod)));
                float alpha=stroke*(wet?.65:caution?.72:.45);
                half3 ink=wet?_Water.rgb:caution?_Steep.rgb:_Dry.rgb;
                if(coast<1.3 && edge<.05*range)
                {
                    ink=_Water.rgb;
                    alpha=max(alpha,.85*saturate(1.3-coast));
                }
                // Depth breaks trace roofs, hulls and trunks even between grid lines.
                if(edge>max(.25,range*.035) && edge<range && !wet)
                {
                    ink=_Steep.rgb;
                    alpha=.72;
                }
                float wave=.85*saturate(1.4*scale-abs(front));
                if(wave>alpha) { ink=_Wave.rgb; alpha=wave; }
                return half4(ink,alpha*(1-smoothstep(1800,2400,range)));
            }
            ENDHLSL
        }
    }
}
