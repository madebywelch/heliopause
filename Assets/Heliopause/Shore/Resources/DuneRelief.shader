Shader "Heliopause/Dune relief"
{
    // Paints the maps held by DuneRelief.cs. Each target is one square of arc
    // metres around the observer, a texel for every _DuneWindow.z metres.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #pragma fragment Frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../ShoreReflection.hlsl"
        #include "../SeaState.hlsl"
        #include "../../Shaders/CloudShadow.hlsl"
        #include "../Regional.hlsl"
        float4 _DuneWindow; // Centre, metres per texel, level
        float _DuneProbe;   // Width of the point asked for, in metres
        float4 _DuneBeam;   // Toward the sun in east, up and north

        float4 Vert(uint id : SV_VertexID) : SV_POSITION
        {
            return float4(float2(id==1 ? 3 : -1,id==2 ? 3 : -1),.5,1);
        }

        float2 Arc(float2 texel) { return _DuneWindow.xy+(texel-512)*_DuneWindow.z; }

        // Height in the finest map that holds this point.
        float Height(float2 arc)
        {
            for (int k=(int)_DuneWindow.w; k<3; ++k)
            {
                float2 uv = (arc-_DuneMaps[k].xy)*_DuneMaps[k].z;
                if (k==2 || _DuneMaps[k].z>0 && max(abs(uv.x),abs(uv.y))<.495)
                    return SAMPLE_TEXTURE2D_ARRAY_LOD(_DuneHeights,sampler_DuneHeights,uv+.5,_DuneMaps[k].w,0).r;
            }
            return 0;
        }
        ENDHLSL

        Pass
        {
            Name "Heights"
            HLSLPROGRAM
            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                float2 arc = Arc(pixel.xy);
                float z = arc.y*rsqrt(1+_DuneWind.z*_DuneWind.z);
                float3 p = _SphereOrigin.xyz+PlanetVector(float3(arc.x,-(arc.x*arc.x+z*z)/3400000,z));
                float3 q = Domain(p,1), district;
                float share, cover;
                float h = Ground(q,Continent(q),1,_DuneProbe,DuneAt(arc),district,share,cover);
                // Share counts in steps of two and cover fills the remainder.
                return float4(h,2*floor(share*255)+cover,0,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Slopes"
            HLSLPROGRAM
            float2 At(int2 c) { return LOAD_TEXTURE2D_ARRAY_LOD(_DuneHeights,clamp(c,0,1023),(int)_DuneMaps[(int)_DuneWindow.w].w,0).rg; }

            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                int2 c = (int2)pixel.xy;
                int2 lo = max(c-1,0), hi = min(c+1,1023);
                float2 slope = float2(At(int2(hi.x,c.y)).r-At(int2(lo.x,c.y)).r,
                                      At(int2(c.x,hi.y)).r-At(int2(c.x,lo.y)).r)/((hi-lo)*_DuneWindow.z);
                float packed = At(c).g, share = floor(packed*.5);
                return float4(slope,packed-2*share,share/255);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Light"
            HLSLPROGRAM
            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                // Half the resolution of the heights. Penumbrae are wider than that.
                float2 arc = Arc(2*pixel.xy);
                float h = Height(arc), texel = _DuneWindow.z;
                // The disc of the sun softens an edge in proportion to its
                // distance. Steps lengthen with the penumbra.
                float level = length(_DuneBeam.xz), rise = _DuneBeam.y/max(1e-4,level);
                float2 toward = _DuneBeam.xz/max(1e-4,level);
                float block = -1;
                // A different first step for each texel turns the bands between
                // steps into grain, which the filter then takes away.
                float s = texel*(1.3+.5*frac(52.9829*frac(dot(pixel.xy,float2(.06711,.00584)))));
                [loop] for (int i=0; i<38; ++i)
                {
                    block = max(block,(Height(arc+toward*s)-h-.05*texel)/s-rise);
                    s *= 1.19;
                    if (s*rise>130) break;
                }
                float sun = 1-smoothstep(-.008,.016,block);

                // Each texel turns its own fan of rays. ReadDunes averages four
                // neighbours, so no single bearing leaves an outline.
                float open = 0, turn = frac(52.9829*frac(dot(pixel.yx,float2(.06711,.00584))));
                [loop] for (int a=0; a<8; ++a)
                {
                    float2 way;
                    sincos((a+turn)*.785398,way.x,way.y);
                    float edge = 0;
                    [loop] for (int k=0; k<5; ++k)
                    {
                        float reach = texel*1.6*exp2(1.25*(k+.5*turn));
                        edge = max(edge,(Height(arc+way*reach)-h)/reach);
                    }
                    open += 1/(1+edge*edge);
                }
                return float4(sun,open/8,0,1);
            }
            ENDHLSL
        }
    }
}
