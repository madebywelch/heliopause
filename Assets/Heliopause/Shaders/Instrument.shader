Shader "Heliopause/Instrument"
{
    Properties { _MainTex("Font",2D)="white"{} _HullImage("Hull",2D)="black"{} }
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
            sampler2D _MainTex, _HullImage;
            float4 _MainTex_TexelSize;
            float _HideInstrumentText;
            struct Display { float4 position : SV_POSITION; float2 uv:TEXCOORD0; float4 glyph:TEXCOORD1; float4 color:COLOR; };
            Display Vert(float3 p:POSITION, float4 uv:TEXCOORD0, float4 color:COLOR)
            {
                Display o;
                o.position=TransformObjectToHClip(p);
                o.uv=uv.xy;
                float2 inset=abs(_MainTex_TexelSize.xy)*.5;
                o.glyph=float4(min(uv.xy,uv.zw)+inset,max(uv.xy,uv.zw)-inset);
                o.color=color;
                if(uv.x>=0 && _HideInstrumentText>0) o.color.a=0;
                return o;
            }
            half Ink(float2 uv,float4 glyph)
            {
                return tex2D(_MainTex,clamp(uv,glyph.xy,glyph.zw)).a;
            }
            half4 Frag(Display i):SV_Target
            {
                if(i.uv.x<-1.5) return tex2D(_HullImage,i.uv+float2(3,0));
                half4 c=i.color;
                // Filter the unmipped dynamic font atlas over the projected pixel.
                float2 h=ddx(i.uv)*.25, v=ddy(i.uv)*.25;
                if(i.uv.x>=0)
                    c.a*=.25*(Ink(i.uv-h-v,i.glyph)+Ink(i.uv+h-v,i.glyph)+
                              Ink(i.uv-h+v,i.glyph)+Ink(i.uv+h+v,i.glyph));
                return c;
            }
            ENDHLSL
        }
    }
}
