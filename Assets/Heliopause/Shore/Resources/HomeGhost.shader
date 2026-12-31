Shader "Heliopause/Home preview"
{
    // The real part before it is there. Pale and matte where it fits, amber
    // and hatched where it does not.
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        UNITY_INSTANCING_BUFFER_START(Ghost)
        UNITY_DEFINE_INSTANCED_PROP(float4,_HomeRoom)
        UNITY_INSTANCING_BUFFER_END(Ghost)
        struct Attributes { float3 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0, normal : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
        Varyings Vert(Attributes v)
        {
            Varyings o=(Varyings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            o.world=TransformObjectToWorld(v.position);
            o.clip=TransformWorldToHClip(o.world);
            o.normal=TransformObjectToWorldNormal(v.normal);
            return o;
        }
        // y says how far a part that does not fit has given way to the eye beside it.
        // Its foot stays on the floor, to show what is refused.
        void GiveWay(Varyings i)
        {
            float gone=UNITY_ACCESS_INSTANCED_PROP(Ghost,_HomeRoom).y;
            float height=dot(i.world-_WorldSpaceCameraPos,normalize(TransformObjectToWorldDir(float3(0,1,0))));
            if(gone>0 && height>-1.3) clip(frac(52.9829189*frac(dot(floor(i.clip.xy),float2(.06711056,.00583715))))-gone);
        }
        ENDHLSL
        // Depth first, so the far side of the part does not show through.
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                GiveWay(i);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                GiveWay(i);
                float refused=UNITY_ACCESS_INSTANCED_PROP(Ghost,_HomeRoom).x;
                float3 n=normalize(i.normal);
                Light sun=GetMainLight();
                // Lit like chalk by the light that is there, and a little by
                // itself, so it can be read at night without glaring.
                half3 light=.30*sun.color*(.35+.65*saturate(dot(n,sun.direction)))+max(0,EvaluateAmbientProbe(n));
                half floorLight=.016;
                half3 tint=lerp(half3(.86,.85,.80),half3(1,.48,.10),refused);
                float hatch=smoothstep(.42,.58,abs(frac((i.clip.x+i.clip.y)/22)-.5)*2);
                half3 color=tint*(light*.85+floorLight*(1+refused));
                float edge=pow(1-saturate(dot(n,normalize(_WorldSpaceCameraPos-i.world))),3);
                float alpha=lerp(.78+.2*edge,.30+.45*hatch+.2*edge,refused);
                return half4(color,alpha);
            }
            ENDHLSL
        }
        // A line of two pixels round the part, so that it stands out from cloud
        // and shade alike. The far side of the hull, a little larger.
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Front ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Edge
            #pragma fragment Frag
            #pragma multi_compile_instancing
            Varyings Edge(Attributes v)
            {
                Varyings o=Vert(v);
                float2 way=TransformWorldToHClipDir(o.normal).xy*_ScreenParams.xy;
                o.clip.xy+=way/max(length(way),1e-4)*4/_ScreenParams.xy*o.clip.w;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                GiveWay(i);
                return half4(lerp(half3(.30,.95,.72),half3(1,.42,.06),UNITY_ACCESS_INSTANCED_PROP(Ghost,_HomeRoom).x),1);
            }
            ENDHLSL
        }
    }
}
