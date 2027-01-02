Shader "Heliopause/LightShafts"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "../../Shaders/AerialPerspective.hlsl"

        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(uint id : SV_VertexID)
        {
            Varyings o;
            o.positionCS=GetFullScreenTriangleVertexPosition(id);
            o.uv=GetFullScreenTriangleTexCoord(id);
            return o;
        }

        float3 Sight(float2 uv)
        {
            return ComputeWorldSpacePosition(uv,UNITY_NEAR_CLIP_VALUE,UNITY_MATRIX_I_VP)-_WorldSpaceCameraPos;
        }
        ENDHLSL

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "../../Shaders/CloudShadow.hlsl"
            float4 _ShaftAir; // scattering per metre, reach
            // From DampAir.cs.
            TEXTURE2D(_DampMap); // crowns, water (negative for river), floor over the origin, damp air under the crowns
            float4 _DampAir;     // extinction per metre of both, metres of cabin air
            float4 _DampGrid;    // place of the scenery's origin in the map, map turns a metre
            float4 _DampLie;     // height of the origin, seconds

            // Extinction under crowns and over still water. The map ends out of sight.
            float2 Damp(float3 q,float t,out float wood)
            {
                float2 uv=_DampGrid.xy+q.xz*_DampGrid.zw;
                float4 s=SAMPLE_TEXTURE2D_LOD(_DampMap,sampler_WeatherVolume,uv,0);
                float h=max(0,q.y-s.z);
                wood=s.x;
                // River cores rise higher than spray and marsh mist.
                float waterHeight=s.y<0 ? 3.4 : 2.2;
                float2 air=s.wy*_DampAir.xy*exp(-h/float2(8,waterHeight))*(1-smoothstep(170,225,t))*step(_DampAir.z,t);
                [branch] if(air.y<0)
                {
                    if(air.y>-.0004) return float2(air.x,0);
                    // Eight cellular seeds per 64 metres. Stretch the cores
                    // upright and let finer detail rise through them. Both
                    // textures wrap with the 512 m ground map.
                    float3 column=float3(uv.x*8,h/240,uv.y*8);
                    float core=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,column,0).g;
                    float3 drift=float3(uv.x*16,(h-.24*_DampLie.y)/72,uv.y*16);
                    float curl=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,drift,log2(max(1,t/55))).r;
                    // Keep gaps between cores even when looking along the river.
                    air.y*=-3.5*smoothstep(.71,.89,core+.24*(curl-.5));
                }
                else if(air.y>.0004)
                {
                    // Wisps fixed to the ground, slowly turning over.
                    float3 p=_SphereOrigin.xyz+PlanetVector(q+float3(0,_DampLie.x+.12*_DampLie.y,0));
                    float billow=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/55,log2(max(1,t/60))).r;
                    air.y*=.25+1.5*smoothstep(.3,.75,billow);
                }
                return air;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float depth=LinearEyeDepth(SampleSceneDepth(i.uv),_ZBufferParams);
                float3 sight=Sight(i.uv);
                float slant=length(sight)/max(1e-5,-TransformWorldToViewDir(sight).z);
                float3 ray=normalize(sight);
                float reach=min(depth*slant,_ShaftAir.y);
                // The nearest cloud cells span 281 m, longer than even the
                // woodland march. Interpolate the ground shader's relative
                // sunlight across the visible stretch, up to the first surface.
                float nearSun=CloudBeam(_WorldSpaceCameraPos);
                float farSun=CloudBeam(_WorldSpaceCameraPos+ray*reach);
                // Spend half of the samples on the first quarter of the ray.
                // A 4x4 Bayer order gives every sliding composite window one
                // sample in each sixteenth of the stride. Gradient noise left
                // diagonal bands in sunlit mist even with a still camera.
                uint2 pixel=uint2(i.positionCS.xy);
                uint x=pixel.x^pixel.y, y=pixel.y;
                uint rank=((x&1)<<3)|((y&1)<<2)|(x&2)|((y&2)>>1);
                float jitter=(rank+.5)/16;
                float seen=0, beam=0, last=0, hidden=0, sky=0;
                float3 eye=AirTangent(_WorldSpaceCameraPos), way=AirTangent(ray);
                bool damp=_DampAir.x>0;
                int steps=damp ? 10 : 16;
                [loop]
                for(int k=0;k<steps;k++)
                {
                    float t=(k+1)/float(steps), end=t*t, stride=reach*(end-last);
                    float fraction=lerp(last,end,jitter);
                    float at=reach*fraction;
                    float3 p=_WorldSpaceCameraPos+ray*at;
                    last=end;
                    bool under=dot(_WaterPlane,float4(p,1))<0;
                    float density=under || at>100 ? 0 : _ShaftAir.x;
                    float lit=SampleMainLightRealtimeShadow(TransformWorldToShadowCoord(p,true),true);
                    [branch] if(damp && !under)
                    {
                        float wood;
                        float2 air=Damp(eye+way*at,at,wood);
                        // Past the last cascade the crowns still keep most of the sun out.
                        lit=lerp(lit,1-.8*wood,GetMainLightShadowFade(p));
                        float local=air.x+air.y;
                        // Under crowns less of the sky reaches the air.
                        sky+=exp(-hidden)*(.45*air.x+air.y)*stride;
                        hidden+=local*stride;
                        density+=local;
                    }
                    float scatter=exp(-seen)*density*stride;
                    seen+=density*stride;
                    beam+=scatter*lit*lerp(nearSun,farSun,fraction);
                }
                return float4(beam,depth,sky,1-exp(-hidden));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_ShaftMarch);
            float4 _ShaftMarch_TexelSize;

            // The jitter repeats every four pixels. Averaging that tile
            // removes it, and the depth weight keeps beams off nearer edges.
            half4 Frag(Varyings i) : SV_Target
            {
                float depth=LinearEyeDepth(SampleSceneDepth(i.uv),_ZBufferParams);
                int2 corner=int2(floor(i.uv*_ShaftMarch_TexelSize.zw-1.5)), last=int2(_ShaftMarch_TexelSize.zw)-1;
                float3 sum=0;
                float weight=1e-4;
                [unroll] for(int y=0;y<4;y++)
                [unroll] for(int x=0;x<4;x++)
                {
                    float4 tap=LOAD_TEXTURE2D(_ShaftMarch,clamp(corner+int2(x,y),0,last));
                    float w=rcp(.02+abs(tap.g-depth)/depth);
                    sum+=tap.rba*w;
                    weight+=w;
                }
                sum/=weight;
                float phase=SunPhase(dot(normalize(Sight(i.uv)),_MainLightPosition.xyz));
                // Drops in a wood have scattered the light more than once, which
                // widens the glow. The narrow peak would bleach the clouds behind.
                phase=lerp(phase,min(phase,3),saturate(8*sum.z));
                return half4(_MainLightColor.rgb*(.25*phase*sum.x)+_MarineFog.rgb*sum.y,sum.z);
            }
            ENDHLSL
        }
    }
}
