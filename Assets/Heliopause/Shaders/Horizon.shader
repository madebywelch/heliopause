Shader "Heliopause/Horizon"
{
    Properties
    {
        _Surface ("Coast", 2D) = "black" {}
        _Space ("Orbit", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            sampler2D _Surface, _Space;
            float4 _OceanTilt;
            float _Flight, _Bearing, _SheetFlash;
            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float3 v : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v);
                o.dir = v;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(input.dir);
                float2 tilt = radians(_OceanTilt.xy);
                ray.xy = mul(float2x2(cos(tilt.y),-sin(tilt.y),sin(tilt.y),cos(tilt.y)),ray.xy);
                ray.yz = mul(float2x2(cos(tilt.x),-sin(tilt.x),sin(tilt.x),cos(tilt.x)),ray.yz);
                float angle = atan2(-ray.z, ray.x) / TWO_PI;
                float elevation = asin(ray.y) / PI;
                float wrap = smoothstep(.425,.50,abs(frac(angle+.551)-.5));
                float2 ground = float2(frac(angle+.551), min(.998, .398+elevation*1.66));
                float2 orbit = float2(frac(angle+.60+_Bearing), clamp(.457+elevation*1.82+ray.z*.085,.001,.998));
                half3 storm = tex2D(_Surface,ground).rgb;
                // A distant bank of cloud replaces the coastal peaks offshore.
                float2 offshore = float2(ground.x,.54+max(0,ground.y-.40)*.72);
                storm=lerp(storm,tex2D(_Surface,offshore).rgb,_OceanTilt.z*(1-smoothstep(.46,.60,ground.y)));
                half3 space = tex2D(_Space,orbit).rgb;
                storm = lerp(storm,tex2D(_Surface,float2(.001,ground.y)).rgb,wrap);
                storm *= 1.18 + _SheetFlash * 3;
                storm += _SheetFlash * half3(.11,.16,.23);
                return half4(lerp(storm,space*1.45,_Flight),1);
            }
            ENDHLSL
        }
    }
}
