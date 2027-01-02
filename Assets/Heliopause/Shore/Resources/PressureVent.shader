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
            float _VentFrost;
            // Share of the height of the box that the straight part of a long tear takes.
            float _VentLong;
            float2 FromTear(float2 p) { return float2(p.x,sign(p.y)*max(0,abs(p.y)-_VentLong)/(1-_VentLong)); }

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

                // Frost grows on the metal round the outlet while air freezes there.
                float3 rim = eye+dir*surface;
                float2 beside = FromTear(rim.xy);
                float deposit = 0, plugged = 0;
                float3 inside = .012;
                if (_VentFrost > 0 && _Vent.z > 0 && abs(rim.z) < .14 && dot(beside,beside)<.62)
                {
                    float4 grit = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,rim*1.64,0);
                    float away = length(beside + .12*(grit.rg-.5))-_Vent.z;
                    deposit = .32 * _VentFrost * saturate(4*_Vent.x) * smoothstep(-.03,.03,away) * saturate(1-away*5.5) * (.36+.56*grit.a);
                }
                // Transparent glass. Intersect the pane once, on the near
                // mouth only, and keep the fine ice just outside the tear.
                if (_Vent.z < 0 && _VentFrost > 0 && eye.z > 0 && dir.z < -.001)
                {
                    float pane = -eye.z*inv.z;
                    float3 edge = eye+dir*pane;
                    if (pane < exitDist && all(abs(edge.xy)<1))
                    {
                        float4 ice = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,edge*7,0);
                        float band = length(FromTear(edge.xy))+_Vent.z;
                        deposit = .65*_VentFrost*saturate(4*_Vent.x)*smoothstep(0,.02,band)
                            * (1-smoothstep(.02,.04+.12*ice.r,band))*(.35+.65*ice.a);
                    }
                }
                // Buried, a hole in the metal is stopped with the soil outside.
                float plug = (-.03-eye.z)*inv.z;
                float2 across = eye.xy+dir.xy*plug;
                if (_Vent.z > 0 && _VentEarth.a > 0 && plug > 0 && plug < surface && dot(FromTear(across),FromTear(across)) < _Vent.z*_Vent.z)
                {
                    float4 grain = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(across,.3)*5.7,0);
                    inside = _VentEarth.rgb*(.35+.55*grain.r+.40*grain.b);
                    plugged = 1;
                }
                float3 color = float3(.57,.71,.80);
                // Foam that is pushed into the hole hides it and its frost.
                float alpha = max(deposit,plugged)*(1-_Vent.w);
                float3 result = lerp(color,inside,plugged)*alpha;
                if (_Vent.x > .001)
                {
                    float stepSize = (exitDist-entry)/7;
                    float density = 0;
                    [unroll] for (int j=0;j<7;j++)
                    {
                        float3 p = eye+dir*(entry+(j+.5)*stepSize);
                        float3 uvw = p*float3(.16,.16,.43)-float3(0,0,_Time.y*_Vent.y*.74);
                        float4 eddy = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,uvw,0);
                        float2 offset = FromTear(p.xy)+.55*(eddy.rg-.5)*saturate(p.z);
                        float radius = .115+.84*saturate(p.z);
                        float cloud = saturate(1-dot(offset,offset)/(radius*radius));
                        density += cloud*(.19+1.27*eddy.a)*smoothstep(0,.045,p.z)*(1-smoothstep(.23,1,p.z));
                    }
                    // Along the jet from behind its outlet one looks out through the hole.
                    float clear = _Vent.z > 0 && eye.z < 0 ? .12 : 1;
                    float mist = 1-exp2(-density*stepSize*5.2*_Vent.x*clear);
                    result = lerp(result,color,mist);
                    alpha = lerp(alpha,1,mist);
                }
                return half4(result/max(.001,alpha),alpha);
            }
            ENDHLSL
        }
    }
}
