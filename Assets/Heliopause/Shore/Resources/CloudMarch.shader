Shader "Heliopause/CloudMarch"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "../../Shaders/Observer.hlsl"
        #include "../../Shaders/TerrainNoise.hlsl"
        #include "../../Shaders/CloudBanks.hlsl"

        float4 _CloudPattern; // pixel of each block marched now, frame, angle of a gathered pixel
        struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(uint id : SV_VertexID)
        {
            Varyings o;
            o.pos = GetFullScreenTriangleVertexPosition(id);
            o.uv = GetFullScreenTriangleTexCoord(id);
            return o;
        }

        // Take the far plane. Beside a camera some way from the origin the near
        // one is rounded by a tenth of a pixel, and the gathered image drifts.
        float3 Sight(float2 uv)
        {
            return ComputeWorldSpacePosition(uv,UNITY_RAW_FAR_CLIP_VALUE,UNITY_MATRIX_I_VP)-_WorldSpaceCameraPos;
        }
        ENDHLSL

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma fragment Frag

            TEXTURE2D(_CloudGrain); // tileable blue noise, 64 texels wide
            float _CloudPace; // longer steps for the lower cloud settings
            struct Marched { float4 cloud : SV_Target0; float distance : SV_Target1; };

            Marched Frag(Varyings i)
            {
                Marched o;
                o.cloud = float4(0,0,0,1);
                o.distance = -1;
                // Each pixel stands for a block of four by four on the screen.
                // Skip it where ground or hull covers all that filters from it.
                // The image may be smaller than the window. RenderScale sees to that
                // when the GPU falls behind, and _ScreenParams keeps the window.
                float2 texel = rcp(_ScaledScreenParams.xy);
                bool open = false;
                [unroll] for (int y=-1;y<=1;y++)
                [unroll] for (int x=-1;x<=1;x++)
                    open = open || SampleSceneDepth(i.uv+texel*4*float2(x,y))==UNITY_RAW_FAR_CLIP_VALUE;
                if (!open) return o;
                float2 uv = (floor(i.pos.xy)*2+_CloudPattern.xy+.5)*2*texel;
                Observer eye = Observe(Sight(uv));
                // Where the sightline misses all weather nothing is near. Taken for
                // close by, a fall from orbit drew the clouds of the planet into space.
                o.distance = 1e7;
                if (eye.detail<=0) return o;
                float offset = frac(LOAD_TEXTURE2D(_CloudGrain,uint2(i.pos.xy)&63).a+_CloudPattern.z*.6180340);
                // From orbit the strides are broad already. Longer ones would leave speckles.
                float pace = lerp(max(1,_CloudPace),1,smoothstep(14000,60000,eye.height));
                o.cloud = CloudRay(eye.origin,eye.direction,eye.rayY,eye.height,eye.ground,eye.world,
                    offset,_CloudPattern.w,76,pace,o.distance);
                if (o.distance<=0) o.distance = 1e7;
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Gather"
            HLSLPROGRAM
            #pragma fragment Frag
            TEXTURE2D(_CloudFresh); TEXTURE2D(_CloudDistance); TEXTURE2D(_CloudPast);
            TEXTURE2D(_CloudMemory); // frames each pixel has gathered, 64 at most
            float4 _CloudFresh_TexelSize, _CloudPast_TexelSize;
            float4x4 _CloudTurn; // planet directions onto the last image
            float4 _CloudMoved;  // metres travelled since against the air, nought after a cut

            // Brightness and two axes of colour. Clouds vary mostly in the first.
            // Compressed, so one bright sample beside the sun cannot leave a dot.
            float4 Split(float4 c)
            {
                c.rgb /= 1+max(c.r,max(c.g,c.b));
                return float4(dot(c.rgb,float3(.25,.5,.25)),.5*(c.r-c.b),dot(c.rgb,float3(-.25,.5,-.25)),c.a);
            }
            float4 Join(float4 c)
            {
                float3 light = saturate(float3(c.x+c.y-c.z,c.x+c.z,c.x-c.y-c.z));
                return float4(light/max(.02,1-max(light.r,max(light.g,light.b))),saturate(c.a));
            }

            // Five filtered taps of a Catmull-Rom kernel. Plain filtering would
            // soften the clouds a little more in every frame of a turn.
            float4 Recall(float2 uv)
            {
                // The image's own size. Twice the marched one is a pixel too many when
                // the window halves to an odd number, and that error would be sharpened
                // again in every frame until it covered a still sky in ripples.
                float2 size = _CloudPast_TexelSize.zw, p = uv*size, c = floor(p-.5)+.5, f = p-c;
                float2 w0 = f*(-.5+f*(1-.5*f)), w1 = 1+f*f*(-2.5+1.5*f), w3 = f*f*(-.5+.5*f), w2 = 1-w0-w1-w3;
                float2 w = w1+w2, a = (c-1)/size, b = (c+w2/w)/size, d = (c+2)/size;
                float4 sum = SAMPLE_TEXTURE2D_LOD(_CloudPast,sampler_LinearClamp,b,0)*w.x*w.y;
                sum += SAMPLE_TEXTURE2D_LOD(_CloudPast,sampler_LinearClamp,float2(b.x,a.y),0)*w.x*w0.y;
                sum += SAMPLE_TEXTURE2D_LOD(_CloudPast,sampler_LinearClamp,float2(b.x,d.y),0)*w.x*w3.y;
                sum += SAMPLE_TEXTURE2D_LOD(_CloudPast,sampler_LinearClamp,float2(a.x,b.y),0)*w0.x*w.y;
                sum += SAMPLE_TEXTURE2D_LOD(_CloudPast,sampler_LinearClamp,float2(d.x,b.y),0)*w3.x*w.y;
                float4 cloud = sum/(w.x*w.y+w.x*(w0.y+w3.y)+w.y*(w0.x+w3.x));
                return float4(max(0,cloud.rgb),saturate(cloud.a));
            }

            struct Gathered { float4 cloud : SV_Target0; float age : SV_Target1; };

            Gathered Frag(Varyings i)
            {
                Gathered o;
                int2 pixel = int2(i.pos.xy), last = int2(_CloudFresh_TexelSize.zw)-1;
                // Where this pixel lies between the samples of this frame.
                float2 at = (float2(pixel)-_CloudPattern.xy)*.5;
                int2 corner = int2(floor(at));
                float2 share = at-float2(corner);
                float4 near = 0, mean = 0, square = 0;
                float weight = 0, count = 0, far = 0, solid = 1e9;
                [unroll] for (int y=-1;y<=2;y++)
                [unroll] for (int x=-1;x<=2;x++)
                {
                    int2 tap = clamp(corner+int2(x,y),0,last);
                    float distance = LOAD_TEXTURE2D(_CloudDistance,tap).r;
                    if (distance<0) continue;
                    float4 cloud = Split(LOAD_TEXTURE2D(_CloudFresh,tap));
                    float2 d = abs(float2(x,y)-share);
                    float2 tent = saturate(1-d), wide = saturate(1-d*.5);
                    float w = tent.x*tent.y+1e-4, v = wide.x*wide.y+1e-4;
                    near += w*cloud; weight += w;
                    mean += v*cloud; square += v*cloud*cloud; count += v;
                    far += v*distance;
                    if (cloud.a<.6) solid = min(solid,distance);
                }
                bool known = _CloudMoved.w>0;
                // Behind the hull nothing is known. Keep what was there.
                if (count<=0)
                {
                    o.cloud = known ? SAMPLE_TEXTURE2D_LOD(_CloudPast,sampler_LinearClamp,i.uv,0) : float4(0,0,0,1);
                    o.age = 0;
                    return o;
                }
                near /= weight; mean /= count; square /= count;

                // Follow the nearest cloud around the pixel back to the last
                // image, as seen from where the eye stood then. Its edge moves
                // with it and not with the sky behind.
                float3 v = PlanetVector(normalize(AirTangent(Sight(i.uv))));
                float4 clip = mul(_CloudTurn,float4(v*max(200,min(solid,far/count))+_CloudMoved.xyz,0));
                clip.xy = clip.xy/clip.w*.5+.5;
                #if UNITY_UV_STARTS_AT_TOP
                clip.y = 1-clip.y;
                #endif
                // A pixel new on the screen starts from the smooth mean of its
                // neighbours and sharpens as its own samples come in.
                if (!known || clip.w<=0 || any(clip.xy!=saturate(clip.xy)))
                {
                    o.cloud = Join(mean);
                    o.age = 1.0/64;
                    return o;
                }
                float age = SAMPLE_TEXTURE2D_LOD(_CloudMemory,sampler_LinearClamp,clip.xy,0).r*64;
                float4 past = Split(Recall(clip.xy));
                // Hold a moving past to what this frame sees around the pixel.
                // A still one may keep more detail than so few samples show.
                float speed = length((clip.xy-i.uv)*_CloudPast_TexelSize.zw);
                float4 spread = sqrt(max(0,square-mean*mean))*lerp(3.2,1.5,saturate(speed))+float4(.015,.006,.006,.015);
                float4 stray = abs(past-mean)/spread;
                past = lerp(mean,past,rcp(max(1,max(max(stray.x,stray.y),max(stray.z,stray.w)))));
                // Trust the one pixel in four that was marched just now.
                int2 block = pixel/2;
                bool now = all(pixel-block*2==int2(_CloudPattern.xy)) && LOAD_TEXTURE2D(_CloudDistance,min(block,last)).r>=0;
                float4 fresh = now ? Split(LOAD_TEXTURE2D(_CloudFresh,min(block,last))) : near;
                // In fast flight a single sample is as good as a guess. Show the
                // blend of its neighbours rather than a lattice of dots.
                fresh = lerp(fresh,near,saturate(speed*.8));
                fresh = lerp(mean,fresh,saturate(age/6));
                float gain = now ? max(lerp(.06,.13,saturate(speed)),rcp(1+.25*age)) : max(.04*min(speed,4),rcp(1+age)-.2);
                o.cloud = Join(lerp(past,fresh,saturate(gain)));
                o.age = min(64,age+1)/64;
                return o;
            }
            ENDHLSL
        }
    }
}
