Shader "Hidden/Heliopause/Ground Keep"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZTest Always ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../GroundKept.hlsl"
            Texture2D<float> _KeepDepth;
            Texture2D<half4> _PastColour, _PastWear, _PastLight;
            Texture2D<float2> _PastNormal;
            Texture2D<float> _PastFar;
            Texture2D<half4> _PastSnow;
            float4x4 _KeepBefore;
            float4 _KeepEye;  // Last eye, 1 while the last picture can be used
            float4 _KeepTurn; // Width, height, phases, phase
            float2 _KeepPast; // Size of the last picture

            // Five-tap cubic reconstruction (Microsoft GDK TemporalAntiAliasing).
            // Pair the middle weights in hardware and omit the four corner taps.
            #define CUBIC(tex) (tex.SampleLevel(sampler_LinearClamp,mid,0)*centre \
                + tex.SampleLevel(sampler_LinearClamp,float2(lo.x,mid.y),0)*left.x \
                + tex.SampleLevel(sampler_LinearClamp,float2(hi.x,mid.y),0)*right.x \
                + tex.SampleLevel(sampler_LinearClamp,float2(mid.x,lo.y),0)*left.y \
                + tex.SampleLevel(sampler_LinearClamp,float2(mid.x,hi.y),0)*right.y)

            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }

            bool CanBlend(float2 uv, uint age)
            {
                float4 taps = _PastFar.GatherRed(sampler_LinearClamp,uv);
                return all(taps>0) && all((f32tof16(taps) & 3u)<=age);
            }

            Kept Frag(float4 at : SV_POSITION, out float depth : SV_Depth)
            {
                Kept o = (Kept)0;
                float raw = _KeepDepth.Load(int3(at.xy,0));
                #if UNITY_REVERSED_Z
                depth = raw*(1-3e-4);
                #else
                depth = raw+(1-raw)*3e-4;
                #endif
                float3 p = ComputeWorldSpacePosition(at.xy/_KeepTurn.xy,raw,UNITY_MATRIX_I_VP);
                float4 clipped = mul(_KeepBefore,float4(p,1));
                float2 uv = clipped.xy/clipped.w*float2(.5,-.5)+.5, pixel = uv*_KeepPast;
                uint2 tile = uint2(at.xy)>>3;
                bool due = (tile.x+3*tile.y+(tile.x>>2)*5)%(uint)_KeepTurn.z==(uint)_KeepTurn.w;
                if (_KeepEye.w==0 || due || clipped.w<=0 || any(pixel<0 || pixel>=_KeepPast)) return o;
                float was = _PastFar.Load(int3(pixel,0)), far = distance(p,_KeepEye.xyz);
                uint age = f32tof16(was) & 3u;
                if (age==3 || was==0 || abs(abs(was)-far)>.01+.02*far+.0006*far*far) return o;
                // Nearer than any ground, so the ground is not worked out here again.
                depth = UNITY_NEAR_CLIP_VALUE;
                o.far = sign(was)*GroundDistance(distance(p,_WorldSpaceCameraPos),age+1);
                if (was<0) return o;
                // Beside a blade of grass nothing was kept. Blending with it draws a dark rim.
                // No contributor may be older than the age we carry forward.
                if (!CanBlend(uv,age))
                {
                    int3 atPast = int3(pixel,0);
                    o.colour = _PastColour.Load(atPast);
                    o.normal = _PastNormal.Load(atPast);
                    o.wear = _PastWear.Load(atPast);
                    o.light = _PastLight.Load(atPast);
                    o.snow = _PastSnow.Load(atPast);
                    return o;
                }
                // Fall back to bilinear if only the outer cubic taps are unsafe.
                float2 stepUV = rcp(_KeepPast);
                if (CanBlend(uv-float2(stepUV.x,0),age) && CanBlend(uv+float2(stepUV.x,0),age) &&
                    CanBlend(uv-float2(0,stepUV.y),age) && CanBlend(uv+float2(0,stepUV.y),age))
                {
                    const float slope = .75; // Compensate for repeated filtering between tile refreshes.
                    float2 f = frac(pixel-.5), g = 1-f;
                    float2 a = -slope*f*g*g, d = -slope*g*f*f;
                    float2 c = f*(slope+f*((3-2*slope)+(slope-2)*f));
                    float2 pair = 1-a-d;
                    float2 origin = floor(pixel-.5)+.5;
                    float2 mid = (origin+c/pair)*stepUV;
                    float2 lo = (origin-1)*stepUV, hi = (origin+2)*stepUV;
                    float scale = rcp(1-(a.x+d.x)*(a.y+d.y));
                    float2 left = a*pair.yx*scale, right = d*pair.yx*scale;
                    float centre = pair.x*pair.y*scale;
                    o.colour = CUBIC(_PastColour);
                    o.normal = CUBIC(_PastNormal);
                    o.wear = CUBIC(_PastWear);
                    o.light = CUBIC(_PastLight);
                    o.snow = CUBIC(_PastSnow);
                    return o;
                }
                o.colour = _PastColour.SampleLevel(sampler_LinearClamp,uv,0);
                o.normal = _PastNormal.SampleLevel(sampler_LinearClamp,uv,0);
                o.wear = _PastWear.SampleLevel(sampler_LinearClamp,uv,0);
                o.light = _PastLight.SampleLevel(sampler_LinearClamp,uv,0);
                o.snow = _PastSnow.SampleLevel(sampler_LinearClamp,uv,0);
                return o;
            }
            ENDHLSL
        }
    }
}
