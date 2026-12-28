// Water thrown about by boots and wheels, the steam off hot motors and the
// bubbles below. One particle material, lit by the sky and the sun. Drops and
// mist scatter light forward, so they burn against a low sun and go grey in
// front of it.
Shader "Heliopause/Splash"
{
    Properties
    {
        [HideInInspector] _Src ("", Float) = 5
        [HideInInspector] _Dst ("", Float) = 10
        [HideInInspector] _Write ("", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../WaterContact.hlsl"
        struct Grain { float4 position : POSITION; float2 uv : TEXCOORD0; float4 tint : COLOR; };
        struct Fleck
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 p : TEXCOORD1;
            nointerpolation float4 tint : TEXCOORD2; // kind, seed, unused, opacity. The kind survives a change of colour space.
            nointerpolation float sun : TEXCOORD3;
            float under : TEXCOORD4; // metres of water over a bubble
            float3 lamps : TEXCOORD5;
        };
        // Water mirrors on the inside of a bubble's rim, brighter towards the
        // wall and gone in the middle. Returns how much of the scene it hides.
        float Hollow(Fleck i, out float3 n, out float glint)
        {
            float r = length(i.uv);
            // It ends at the surface, wherever a wave has put it.
            clip(min(1-r,i.under));
            n = float3(i.uv,sqrt(1-r*r));
            float2 spot = i.uv-float2(-.34,.46), low = i.uv-float2(.40,-.50);
            glint = exp2(-60*dot(spot,spot))+.3*exp2(-38*dot(low,low));
            float soft = max(.06,2*fwidth(r));
            return saturate(.05+.62*smoothstep(.52,.95,r)*r*r+.85*glint)*(1-smoothstep(1-soft,1,r));
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_Src] [_Dst]
            ZWrite [_Write]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_local _ _BUBBLE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../ShoreReflection.hlsl"
            #include "../Lamps.hlsl"

            Fleck Vert(Grain v)
            {
                Fleck o = (Fleck)0;
                o.p = TransformObjectToWorld(v.position.xyz);
                o.positionCS = TransformWorldToHClip(o.p);
                o.uv = v.uv*2-1;
                o.tint = v.tint;
                #if defined(_BUBBLE)
                    o.under = WaterContact(o.p).x-.01;
                #endif
                o.sun = MainLightRealtimeShadow(TransformWorldToShadowCoord(o.p));
                float3 view = GetWorldSpaceNormalizeViewDir(o.p);
                o.lamps = FindLamps(o.p,float2(o.positionCS.x,o.positionCS.y*_ProjectionParams.x)/o.positionCS.w*.5+.5,view,view,1).matt;
                return o;
            }

            half4 Frag(Fleck i) : SV_Target
            {
                clip(WaterHullDistance(i.p)); // no drops in a room
                float3 ray = -GetWorldSpaceNormalizeViewDir(i.p);
                float facing = saturate(dot(ray,_MainLightPosition.xyz));
                float3 sky = GroundLight(), sun = _MainLightColor.rgb*i.sun;
                #if defined(_BUBBLE)
                    float3 n;
                    float glint, veil = Hollow(i,n,glint);
                    clip(veil-.10);
                    // Its upper rim holds the bright surface, the lower one the deep.
                    float up = saturate(.5+.5*n.y);
                    return half4(sky*float3(.36,.62,.67)*(.16+1.05*up*up+1.1*glint)+sun*(.03+.25*glint)+.30*i.lamps,veil);
                #endif
                float r2 = dot(i.uv,i.uv);
                float cover = saturate(1-r2);
                float kind = i.tint.r, seed = i.tint.g*37;
                float behind = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)),_ZBufferParams);
                float gap = behind+TransformWorldToView(i.p).z;
                float3 color;
                float alpha;
                if (kind < .2)
                {
                    // A drop shows the sky upside down, with the sun in its foot.
                    float up = i.uv.y;
                    float2 spot = i.uv-float2(.2,-.45);
                    color = sky*float3(.40,.49,.54)*(.75-.45*up)+sun*(.06+1.3*pow(facing,5)+.9*exp2(-9*dot(spot,spot)));
                    alpha = smoothstep(0,.45,cover)*(.40+.45*r2+.5*exp2(-9*dot(spot,spot)));
                }
                else
                {
                    float3 q = float3(i.uv*(kind<.9?.17:.09)+seed,seed*.37+_Time.y*.05);
                    float4 body = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q);
                    float4 lace = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*3.1+.2*body.arg);
                    if (kind < .9)
                    {
                        // A sheet stretches until it is all holes and threads.
                        float web = .55*body.g+.45*lace.g;
                        alpha = smoothstep(.46,.74,web+.55*cover-.26)*smoothstep(0,.4,cover);
                        color = sky*float3(.30,.40,.46)*(.35+1.2*web)+sun*(.10+1.1*pow(facing,4))*(.25+1.1*lace.r);
                    }
                    else
                    {
                        alpha = cover*cover*saturate(.25+1.5*(body.g-.2)+.5*(lace.r-.5));
                        color = sky*float3(.46,.53,.58)+sun*(.10+.85*pow(facing,4)+.25*facing);
                    }
                    alpha *= saturate(gap*(kind<.9?14:4));
                }
                return half4(color+i.lamps*(kind<.2?.55:.40),saturate(alpha*i.tint.a));
            }
            ENDHLSL
        }

        // Only bubbles are solid enough to stand in front of the water behind.
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            Fleck Vert(Grain v)
            {
                Fleck o = (Fleck)0;
                o.p = TransformObjectToWorld(v.position.xyz);
                o.positionCS = TransformWorldToHClip(o.p);
                o.uv = v.uv*2-1;
                o.under = WaterContact(o.p).x-.01;
                return o;
            }
            half4 Frag(Fleck i) : SV_Target
            {
                clip(WaterHullDistance(i.p)); // no drops in a room
                float3 n;
                float glint;
                clip(Hollow(i,n,glint)-.35);
                return half4(PackNormalWSToTexture(GetWorldSpaceNormalizeViewDir(i.p)),0);
            }
            ENDHLSL
        }
    }
}
