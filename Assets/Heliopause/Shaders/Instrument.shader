Shader "Heliopause/Instrument"
{
    Properties { _MainTex("Font",2D)="white"{} }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            sampler2D _MainTex;
            struct Display { float4 position : SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            Display Vert(float3 p:POSITION, float2 uv:TEXCOORD0, float4 color:COLOR)
            {
                Display o;
                o.position=TransformObjectToHClip(p);
                o.uv=uv;
                o.color=color;
                return o;
            }
            half4 Frag(Display i):SV_Target
            {
                half4 c=i.color;
                // Filter the unmipped dynamic font atlas over the projected pixel.
                float2 h=ddx(i.uv)*.25, v=ddy(i.uv)*.25;
                if(i.uv.x>=0)
                    c.a*=.25*(tex2D(_MainTex,i.uv-h-v).a+tex2D(_MainTex,i.uv+h-v).a+
                              tex2D(_MainTex,i.uv-h+v).a+tex2D(_MainTex,i.uv+h+v).a);
                return c;
            }
            ENDHLSL
        }
    }
}
