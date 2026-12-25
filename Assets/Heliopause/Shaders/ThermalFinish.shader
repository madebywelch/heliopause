Shader "Heliopause/Thermal finish"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-55" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off Offset -0.25, -1
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);
            float3 _Positive, _Negative, _PlateOrigin, _PlateScale;
            float4 _Ram;
            float2 _Sweep;
            float4x4 _SkinToShip;
            struct Vertex
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            Vertex Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Vertex o;
                // Evaluate exposure in the stowed pose so the patterns move
                // with the hatch and ramp when they deploy after landing.
                o.world=mul(_SkinToShip,float4(p,1)).xyz;
                o.pos=TransformObjectToHClip(p);
                o.normal=mul((float3x3)_SkinToShip,n);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 n=normalize(i.normal);
                float3 p=i.world-_PlateOrigin;
                float3 radius=p*_PlateScale;
                float3 contact=n*.49+radius*.51;
                // The boundary layer wraps around the shoulders. Preserve a
                // lighter band of streaking beyond the stagnation face.
                float3 exposure=max(contact+.33,0)*_Positive+max(.33-contact,0)*_Negative;
                float dose=dot(exposure,float3(.78,.78,.78));
                // Gas sweeping the keel, roof and bow rolls over the
                // chines and across both side plates before it separates.
                float side=smoothstep(.26,.54,abs(radius.x))*(.40+.60*abs(n.x));
                dose=max(dose,.72*_Sweep.x*side);
                float windward=max(saturate(dot(contact,_Ram.xyz)),.46*side*_Sweep.y);
                // Overlapping heat cycles tint the windward ceramic, preserving
                // streak direction in the protection layer after the air cools.
                float3 sweepAxis=exposure+side*float3(0,_Positive.yz+_Negative.yz);
                float3 axis=normalize(sweepAxis+float3(.0001,0,0)) * (step(_Negative,_Positive)*2-1);
                float3 stream=p-axis*dot(p,axis)*.92;
                float mottling=SAMPLE_TEXTURE3D(_CloudTexture,sampler_CloudTexture,stream*.29+p*.07).a;
                float4 grain=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,stream*.64);
                float4 brush=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,stream*2.6+grain.b*.023);
                float brushing=.22*grain.r+.48*grain.g+.30*brush.a;
                float tint=smoothstep(.12,.88,dose*(.37+1.36*brushing+.94*(mottling-.5)));
                float3 bronze=lerp(float3(.052,.017,.004),float3(.003,.005,.013),smoothstep(.14,.81,tint));
                float heat=_Ram.w*_Ram.w*smoothstep(.05,1,windward)*(.44+brushing);
                half3 light=heat*float3(1.06,.057,.007)+heat*heat*float3(1.05,.43,.08);
                return half4(bronze*tint+light,.86*tint);
            }
            ENDHLSL
        }
    }
}
