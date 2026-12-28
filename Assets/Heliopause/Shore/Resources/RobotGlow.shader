Shader "Heliopause/Robot glow"
{
    // The light of a robot's torch. A quad that turns to the eye for the arc,
    // and a strip along the bead that cools behind it, hot at the torch.
    Properties
    {
        _Flat("Strip on the ground",Float)=0
        _Heat("Front, share of the length a second, seconds since, length",Vector)=(0,1,0,1)
        _Arc("Size, brightness",Vector)=(.1,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off Cull Off Offset -1,-1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Heat, _Arc;
            float _Flat;
            CBUFFER_END

            struct Vertex { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };

            Vertex Vert(float3 position : POSITION,float2 uv : TEXCOORD0)
            {
                Vertex o;
                o.uv=uv;
                if(_Flat>.5) o.clip=TransformObjectToHClip(position);
                else
                {
                    float3 centre=TransformWorldToView(TransformObjectToWorld(float3(0,0,0)));
                    // A little nearer, so the plate does not cut the disc in half.
                    centre*=1-min(.5,.06/max(.1,length(centre)));
                    o.clip=TransformWViewToHClip(centre+float3((uv*2-1)*_Arc.x,0));
                }
                return o;
            }

            // Black body of a cooling bead: white, yellow, orange, then dull red.
            half3 Glow(float heat)
            {
                return half3(1,.36,.07)*pow(saturate(heat),1.7)*5+half3(1,.72,.38)*pow(saturate(heat*1.12-.35),2)*13+pow(saturate(heat*1.25-.72),2)*50;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                if(_Flat>.5)
                {
                    // Ends are round, the plate beside the bead takes some of its heat.
                    float along=i.uv.y*_Heat.w, across=(i.uv.x*2-1)*.045;
                    float beyond=max(0,max(.003-along,along-_Heat.w+.003));
                    float d=length(float2(across,beyond));
                    float age=max(0,1-i.uv.y)*_Heat.x/max(1e-3,_Heat.y)+_Heat.z;
                    float heat=exp(-age/3.2);
                    float ripple=.86+.14*sin(along*840);
                    float3 c=Glow(heat*smoothstep(.0095,.006,d)*ripple);
                    c+=half3(1,.26,.04)*2.2*pow(heat,1.5)*exp(-d*d/(.015*.015));
                    return half4(c*smoothstep(.045,.03,d),0);
                }
                float r=length(i.uv*2-1);
                clip(1-r);
                float core=exp(-r*r*240), halo=exp(-r*9)*.05+exp(-r*r*34)*.10;
                float edge=1-r;
                return half4((half3(1,1,1)*core*60+half3(.50,.70,1)*halo*22)*_Arc.y*edge,0);
            }
            ENDHLSL
        }
    }
}
