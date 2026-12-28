Shader "Heliopause/Ochre storm column"
{
    SubShader
    {
        Tags { "Queue"="Transparent-80" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Front
        ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../ShipVolume.hlsl"
            TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);
            float4 _Column;     // wind radius, height to cloud base, strength, spray fraction
            float4 _ColumnFlow; // upper shear in radii, signed phase, spin

            struct SamplePoint
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
            };
            SamplePoint Vert(float4 p : POSITION)
            {
                SamplePoint o;
                o.world=TransformObjectToWorld(p.xyz);
                o.clip=TransformWorldToHClip(o.world);
                return o;
            }

            float2 Spin(float2 p,float angle)
            {
                float s,c;
                sincos(angle,s,c);
                return float2(p.x*c-p.y*s,p.x*s+p.y*c);
            }

            // The shaded surface is accumulated through the rotating volume,
            // including rays from inside it. Distances along the ray use units
            // of peak wind radius so a large vortex has the same optical depth.
            half4 Frag(SamplePoint i) : SV_Target
            {
                float3 path=i.world-_WorldSpaceCameraPos;
                float3 ray=normalize(path);
                float depth=LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)),_ZBufferParams);
                float surface=depth/max(.001,-TransformWorldToViewDir(ray,false).z);
                float ratio=_Column.y/_Column.x;
                float3 eye=TransformWorldToObject(_WorldSpaceCameraPos);
                float3 dir=mul((float3x3)unity_WorldToObject,ray)*_Column.x;
                float3 inv=rcp(dir+1e-7);
                float3 front=min((float3(-6,-.15,-6)-eye)*inv,(float3(6,1.45,6)-eye)*inv);
                float start=max(0,max(front.x,max(front.y,front.z)));
                float end=min(length(path),surface)/_Column.x;
                // A transparent canopy admits light but excludes outside dust.
                // Begin outside the pressure envelope for an interior observer.
                if(start<.2 && HullDistance(_WorldSpaceCameraPos)<.01)
                {
                    float3 low=HAULER?float3(-2.8,-.4,-8.8):FREIGHTER?float3(-7.25,-1.33,-17.6):
                        _KestrelWeather>.5?float3(-5.96,-1.33,-12.71):float3(-2.02,-.48,-7.82);
                    float3 high=HAULER?float3(2.8,4.2,17):FREIGHTER?float3(7.25,4.85,15.56):
                        _KestrelWeather>.5?float3(5.96,3.86,13.52):float3(2.02,2.72,7.10);
                    float3 edge=lerp(low,high,step(0,ray));
                    float3 leave=(edge-_WorldSpaceCameraPos)/(ray+1e-7);
                    start=max(start,min(leave.x,min(leave.y,leave.z))/_Column.x);
                }
                clip(end-start-.0001);

                // Bound the march by a cylinder sized for the whole visible
                // height interval. Most sky pixels need no texture samples.
                float2 heights=eye.y+dir.y*float2(start,end);
                float low=min(heights.x,heights.y),high=max(heights.x,heights.y);
                float bound=max(2.45+3.55*smoothstep(.41,.98,high),
                                5.35-2.9*smoothstep(.05,.23,low));
                float a=max(.000001,dot(dir.xz,dir.xz));
                float b=dot(eye.xz,dir.xz);
                float det=b*b-a*(dot(eye.xz,eye.xz)-bound*bound);
                clip(det);
                float root=sqrt(max(0,det));
                start=max(start,(-b-root)/a);
                end=min(end,(-b+root)/a);
                clip(end-start-.0001);

                float radius=_Column.x;
                float wet=_Column.w;
                float phase=_ColumnFlow.z;
                float spin=_ColumnFlow.w;
                float t=_AirMass.z;
                float3 sun=normalize(mul((float3x3)unity_WorldToObject,_MainLightPosition.xyz)*float3(1,ratio,1)+1e-6);
                float3 direct=_MainLightColor.rgb;
                float3 ambient=GroundLight();
                float3 water=float3(.38,.48,.53);
                float3 sediment=lerp(float3(.50,.239,.10),water,wet);
                float3 cloud=float3(.225,.252,.296);
                float gleam=pow(saturate(dot(ray,_MainLightPosition.xyz)),6);
                float3 haze=_MarineFog.rgb;
                float coarse=smoothstep(350,5000,start*radius);
                float3 light=0;
                float transmission=1;
                int taps=clamp((int)ceil((end-start)*2.75),10,23);
                float ds=(end-start)/taps;
                float grain=frac(52.982*frac(dot(i.clip.xy,float2(.06711,.00584))));
                float offset=start+(grain*.32+.34)*ds;
                [loop] for(int j=0;j<taps;j++)
                {
                    float along=offset+j*ds;
                    float3 p=eye+dir*along;
                    float h=saturate(p.y);
                    float rise=p.y*ratio;
                    float flare=smoothstep(.48,1.16,p.y);
                    float basal=1-smoothstep(.10,1.75,rise);
                    float2 axis=_ColumnFlow.xy*(h*h)+h*float2(
                        .32*sin(7*h-.31*t),.25*cos(10*h+.21*t));
                    float2 radial=p.xz-axis;
                    float r=length(radial);
                    float width=.66+.37*h+2.55*flare*flare;
                    float limit=width+.93+1.21*flare+3.15*basal;
                    if(r>limit) continue;

                    // Twist the density field back against the signed airflow.
                    // Independent scales of lifted condensate erode the sides
                    // and give the wall cloud a slower rolling motion.
                    float2 q=Spin(radial,-phase+spin*(.86*rise-.69*r));
                    float3 uv=float3(q.x,.79*rise-.168*t,q.y);
                    float4 roll=SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,uv*.43,0);
                    float2 shear=Spin(radial,spin*(1.16*rise-.24*t)+1.42*roll.a);
                    float3 curls=float3(shear,.94*rise-.187*t)+.19*(roll.arg-.5);
                    float4 filaments=SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,curls,coarse);
                    float billows=1.42*(roll.r-.5)+.68*(roll.a-.5)+.50*(filaments.r-.5);
                    float erosion=(filaments.g-.44)*.46-.34*filaments.b;
                    float wrack=r-billows*(1.04+flare)-erosion;
                    float body=1-smoothstep(.58*width,1.28*width,wrack);
                    float wall=(1-smoothstep(.18,.57,abs(wrack-width)))*(.33+filaments.g);
                    float skirt=basal*(1-smoothstep(.85,4.72,wrack+.58*rise))*
                                smoothstep(.19,.71,roll.r+.44*erosion+.41*billows);
                    float lifted=1-smoothstep(.045,.47,h+.11*billows);
                    // Let the widening, optically thick shoulder disappear
                    // into the dark underside of the parent cloud bank.
                    float overlap=smoothstep(.72,1.42,p.y+.087*billows);
                    float cap=(1-overlap)*(1-overlap)*(1-overlap);
                    float floorFade=smoothstep(-.13,-.005,p.y);
                    float folds=saturate(.56+1.47*billows+1.14*erosion);
                    float density=(body*.65+wall*.59+skirt*.97)*cap*floorFade*(.48+folds);
                    // Keep the coarse march rejection outside the visible skirt.
                    // Wind-blown dust must fade before the taper cuts off.
                    density*=1-smoothstep(limit-.83,limit,r);
                    if(density<.002) continue;

                    float extinction=1-exp2(-density*ds*_Column.z*1.48);
                    float2 normal=normalize(radial+.54*(roll.ag-.5)+1e-5);
                    float incidence=saturate(.52+.49*dot(normal,sun.xz)+.13*sun.y);
                    float scattering=.38+1.08*folds;
                    float3 tint=lerp(cloud,sediment,saturate(lifted*.86+.44*skirt));
                    float3 lighting=ambient*(.23+.29*incidence)+direct*(.08+.52*incidence*incidence+.26*gleam);
                    float3 color=tint*lighting*scattering;
                    float fog=1-exp2(-along*radius*.00028);
                    color=lerp(color,haze,.81*fog);
                    color=lerp(color,.26*haze,saturate(1.87*overlap));
                    color+=_SheetFlash*float3(.24,.31,.42);
                    light+=transmission*extinction*color;
                    transmission*=1-extinction;
                    if(transmission<.033) break;
                }
                return half4(light,1-transmission);
            }
            ENDHLSL
        }
    }
}
