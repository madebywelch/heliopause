Shader "Heliopause/Pressure vent"
{
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        // The exit face covers the volume even when the eye is inside it.
        // Stop integration at opaque scene depth so bulkheads occlude the jet.
        Cull Front
        ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float4 _Vent, _VentEarth;

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            Vertex Vert(float4 position : POSITION)
            {
                Vertex o;
                o.world = TransformObjectToWorld(position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 path = i.world - _WorldSpaceCameraPos;
                float3 ray = normalize(path);
                float3 eye = TransformWorldToObject(_WorldSpaceCameraPos);
                float3 dir = mul((float3x3)unity_WorldToObject,ray);
                float3 inv = rcp(dir + 1e-7);
                float3 nearPlane = min((float3(-1,-1,-.24)-eye)*inv,(1-eye)*inv);
                float entry = max(0,max(nearPlane.x,max(nearPlane.y,nearPlane.z)));
                float depth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)),_ZBufferParams);
                float surface = depth/max(.001,-TransformWorldToViewDir(ray,false).z);
                float exitDist = min(length(path),surface);
                clip(exitDist-entry);

                // Keep the fissure visible for repairs after
                // pressure equalizes. Only shade the liner near the outlet.
                float3 rim = eye+dir*surface;
                float deposit = 0, fissure = 0;
                float3 inside = .012;
                if (_Vent.z > 0 && abs(rim.z) < .14 && dot(rim.xy,rim.xy)<.62)
                {
                    float4 grit = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,rim*1.64,0);
                    float2 offset = rim.xy + .12*(grit.rg-.5);
                    float edge = length(offset*float2(1.5,1));
                    deposit = saturate(4*_Vent.x) * saturate(1-edge*1.58) * (.36+.56*grit.a);
                    fissure = saturate(1-length(offset*float2(17,2.7)));
                    // The lining is opaque. Only the opening inside its frosted rim
                    // shows what is pressed against the torn plate outside.
                    if (_VentEarth.a > 0 && fissure > 0)
                    {
                        float4 grain = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,rim*5.7,0);
                        float3 soil = _VentEarth.rgb*(.35+.55*grain.r+.40*grit.b);
                        inside = lerp(inside,soil,_VentEarth.a*smoothstep(.08,.36,fissure));
                        fissure = lerp(fissure,smoothstep(.02,.24,fissure),_VentEarth.a);
                    }
                }
                float3 color = float3(.57,.71,.80);
                // Foam that is pushed into the hole hides it and its frost.
                float alpha = max(deposit,fissure)*(1-_Vent.w);
                float3 result = lerp(color,inside,saturate(2*fissure))*alpha;
                if (_Vent.x > .001)
                {
                    float stepSize = (exitDist-entry)/7;
                    float density = 0;
                    [unroll] for (int j=0;j<7;j++)
                    {
                        float3 p = eye+dir*(entry+(j+.5)*stepSize);
                        float3 uvw = p*float3(.16,.16,.43)-float3(0,0,_Time.y*_Vent.y*.74);
                        float4 eddy = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,uvw,0);
                        float2 offset = p.xy+.55*(eddy.rg-.5)*saturate(p.z);
                        float radius = .115+.84*saturate(p.z);
                        float cloud = saturate(1-dot(offset,offset)/(radius*radius));
                        density += cloud*(.19+1.27*eddy.a)*smoothstep(0,.045,p.z)*(1-smoothstep(.23,1,p.z));
                    }
                    float mist = 1-exp2(-density*stepSize*5.2*_Vent.x);
                    result = lerp(result,color,mist);
                    alpha = lerp(alpha,1,mist);
                }
                return half4(result/max(.001,alpha),alpha);
            }
            ENDHLSL
        }
    }
}
