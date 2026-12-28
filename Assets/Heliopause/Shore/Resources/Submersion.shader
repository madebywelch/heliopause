Shader "Heliopause/Submersion"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "../Immersion.hlsl"
            #include "../Strand.hlsl"
            #include "../PackIce.hlsl"

            float4 _DiveLamp; // where the nearest sunken headlamp is, and its power
            float4 _DiveBeam; // where it points, and the cosine of its half angle

            // Crests focus daylight into a moving net on whatever lies below.
            // The volume's cell walls are such a net already. Two layers that
            // slide apart open and close its meshes.
            float Net(float2 p,float depth)
            {
                float t=_AirMass.z*.10;
                float4 warp=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(p*.11+.09*t,.3*t),0)-.5;
                p+=.8*warp.ra;
                float a=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(p*.37+float2(.31,.17)*t,.6*t),0).b;
                float b=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(p.yx*.43-float2(.21,.33)*t,.4-.5*t),0).b;
                float soft=lerp(.10,.34,saturate(depth/8));
                float line1=smoothstep(soft,0,a), line2=smoothstep(soft,0,b);
                return (.30*(line1*line1+line2*line2)+1.6*line1*line2)*exp(-.18*depth);
            }

            // The surface from beneath. Straight up the whole sky is squeezed
            // into a bright window. Beyond it the water mirrors its own depth.
            // Returns the distance along the sight line, or a long way.
            float Ceiling(float3 from,float3 ray,float over,out float3 light)
            {
                light=0;
                if(ray.y<.012) return 1000;
                float t=over/ray.y, column;
                float3 p=from+ray*t, wave=0;
                [unroll] for(int i=0; i<3; ++i)
                {
                    wave=SeaSurface(p.xz,column);
                    t+=clamp((wave.x-_SeaGrid.w-p.y)/max(.2,ray.y),-3,3)*.8;
                    t=max(t,.01);
                    p=from+ray*t;
                }
                if(column<=0 || t>90) return 1000;
                if(_PackFrame.w>0)
                {
                    float under=max(.01,t-_PackFrame.w/ray.y);
                    float2 at=from.xz+ray.xz*under;
                    float gap=PackOpening(at);
                    if(gap<.5)
                    {
                        float4 frost=Grain(at+_WaveOffset.zw,357,.51,.001*under);
                        light=GroundLight()*IceTint*(.11+.19*frost.g+.44*gap);
                        return under;
                    }
                }
                float2 uv=p.xz+_WaveOffset.zw-.03*_WindDrift.xz;
                float ease=exp(-t*.07);
                float4 chop=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(uv*.13,_AirMass.z*.03),0)-.5;
                float4 fine=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(uv.yx*.61,_AirMass.z*.05),0)-.5;
                float2 slope=wave.yz+(.42*chop.ra+.30*fine.ar)*ease;
                float3 n=normalize(float3(-slope.x,1,-slope.y));
                float c=saturate(dot(n,ray)), s2=1.7689*(1-c*c);
                float3 out1=normalize(1.33*ray+(sqrt(max(0,1-s2))-1.33*c)*n);
                float open=1-smoothstep(.86,1.02,s2);
                float3 q=-_FlightRotation.xyz;
                float3 shipward=out1+2*cross(q,cross(q,out1)+_FlightRotation.w*out1);
                float3 sky=SAMPLE_TEXTURECUBE_LOD(_GlossyEnvironmentCubeMap,sampler_GlossyEnvironmentCubeMap,shipward,1.5).rgb;
                sky+=_MainLightColor.rgb*4*pow(saturate(dot(shipward,_MainLightPosition.xyz)),260);
                float3 mirror=GroundLight()*float3(.009,.050,.072)*(.75+.8*saturate(.5+chop.r+fine.a));
                // Beyond the window the surface is a mirror, and in the shallows
                // it shows the sunlit bed, bent and broken by every ripple.
                // Only its broad swells, for the fine ones would boil into specks.
                float3 down=reflect(ray,normalize(float3(-.4*slope.x,1,-.4*slope.y)));
                float back=column/max(.06,-down.y);
                [branch] if(open<1 && down.y<0 && back<16)
                {
                    float2 hit=p.xz+down.xz*back;
                    float day=smoothstep(-.14,.25,_LocalSun.x)*saturate(_LocalSun.z*_LocalSun.y)*(1-.72*_LocalSun.w);
                    float3 bed=BeachSand[(int)_WorldVariant]*.8*(GroundLight()*float3(.36,.46,.60)+_MainLightColor.rgb*saturate(SeaAxis(_MainLightPosition.xyz).y))
                        *exp(-column*float3(.13,.034,.022))*(.86+day*lerp(.55,2.4*Net(hit+_WaveOffset.zw,column),1-smoothstep(.02,.10,.0036*(t+back)/max(.06,-down.y))));
                    mirror=lerp(mirror,bed,.9*exp(-back*float3(.154,.063,.039))*(1-smoothstep(9,16,back)));
                }
                light=lerp(mirror,sky*float3(.80,.95,1),open);
                return t;
            }

            // Light a lamp loses to the water comes back as a visible beam.
            float3 Beam(float3 eye,float3 ray,float range,float jitter,float3 extinction)
            {
                float3 sum=0;
                float reach=min(range,14), stride=reach/16;
                for (int k=0; k<16; ++k)
                {
                    float t=(k+jitter)*stride;
                    float3 d=eye+ray*t-_DiveLamp.xyz;
                    float r2=dot(d,d)+.05, r=sqrt(r2);
                    float cone=smoothstep(_DiveBeam.w,lerp(_DiveBeam.w,1,.55),dot(d,_DiveBeam.xyz)/r);
                    sum+=cone/r2*exp(-(r+t)*extinction);
                }
                return sum*stride*_DiveLamp.w*float3(.0050,.0072,.0078);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.texcoord;
                half4 color=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                float3 eye=_WorldSpaceCameraPos;
                float3 nearPoint=ComputeWorldSpacePosition(uv,UNITY_NEAR_CLIP_VALUE,UNITY_MATRIX_I_VP);
                bool swimming=_DiveOptics.w>0;
                float2 wet=WaterContact(nearPoint);
                if(wet.x<-.032) return color;
                float3 ray=normalize(nearPoint-eye);
                float range=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)/max(.001,-TransformWorldToViewDir(ray).z);
                [branch] if(swimming)
                {
                    // The near plane is a thumbnail of the dome in front of it, so
                    // the edge is judged in pixels and the meniscus in its scale.
                    float edge=max(1e-5,fwidth(wet.x));
                    if(wet.x<=-edge) return color;
                    float3 look=SeaAxis(ray), from=SeaAxis(nearPoint), roof;
                    float up=Ceiling(from,look,max(0,wet.x),roof);
                    bool ceiling=up<range;
                    float below=max(0,wet.x-range*look.y);
                    float3 spot=from+look*range;
                    if(ceiling) { range=up; color.rgb=roof; }
                    else
                    {
                        float day=smoothstep(-.14,.25,_LocalSun.x)*saturate(_LocalSun.z*_LocalSun.y)*(1-.72*_LocalSun.w);
                        // Daylight has crossed the water above before it lights
                        // the bed. A lamp nearby brings its own.
                        float3 fade=exp(-below*float3(.13,.034,.022));
                        float3 lampward=spot-SeaAxis(_DiveLamp.xyz);
                        float lit=_DiveLamp.w>0?saturate(2.5/(1+.35*dot(lampward,lampward))):0;
                        float net=range<26?Net(spot.xz+_WaveOffset.zw,below)*smoothstep(0,.3,below)*(1-smoothstep(16,26,range)):0;
                        if(_PackFrame.w>0) net*=smoothstep(.4,.6,PackOpening(spot.xz));
                        color.rgb*=1.9*max(fade,lit)*(.86+day*2.4*net);
                    }
                    float3 sea=ImmersionLight(color.rgb,eye,ray,range,max(0,wet.x),wet.y);
                    if(_DiveLamp.w>0)
                    {
                        float jitter=frac(52.9829189*frac(dot(i.positionCS.xy,float2(.06711056,.00583715))));
                        sea+=Beam(eye,ray,range,jitter,float3(.154,.063,.039));
                    }
                    // The surface climbs the glass and carries a line of sky.
                    float lip=exp(-Sq(wet.x*900));
                    sea=lerp(sea,sea*.5+.16*GroundLight(),.55*lip);
                    return half4(lerp(color.rgb,sea,smoothstep(-edge,edge,wet.x)),color.a);
                }
                float3 sea=ImmersionLight(color.rgb,eye,ray,range,max(0,wet.x),wet.y);
                return half4(lerp(color.rgb,sea,smoothstep(-.032,.046,wet.x)),color.a);
            }
            ENDHLSL
        }
    }
}
