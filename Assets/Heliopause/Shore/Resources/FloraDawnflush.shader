Shader "Heliopause/FloraDawnflush"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" }
        Pass
        {
            // Stain the lit ground, retaining its grit, prints and shadows.
            Blend DstColor Zero
            ColorMask RGB
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Flush;
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 field : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };
            Varyings Vert(float3 p:POSITION,float3 field:TEXCOORD0)
            {
                Varyings o;
                o.positionWS=TransformObjectToWorld(p);
                o.positionCS=TransformWorldToHClip(o.positionWS);
                o.field=field;
                return o;
            }
            float Seed(float2 p)
            {
                float3 v=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
                v+=dot(v,v.yzx+33.33);
                return frac((v.x+v.y)*v.z);
            }
            float Grain(float2 p)
            {
                float2 a=floor(p),t=frac(p);
                t=t*t*(3-2*t);
                return lerp(lerp(Seed(a),Seed(a+float2(1,0)),t.x),
                            lerp(Seed(a+float2(0,1)),Seed(a+1),t.x),t.y);
            }
            half4 Frag(Varyings i):SV_Target
            {
                float2 p=i.field.xy;
                float fine=Grain(p*32);
                float mat=.52*Grain(p*2)+.32*Grain(p*8)+.16*fine;
                float stain=smoothstep(.82,1.10,i.field.z+.69*(mat-.5));
                float range=distance(i.positionWS,GetCameraPositionWS());
                float wet=_Flush*stain*(1-smoothstep(10,16,range));
                float3 wine=float3(1.14,.16,.44);
                float3 moss=float3(.41,.79,.38);
                return half4(lerp(1,lerp(wine,moss,smoothstep(.69,.84,mat))*(.86+.26*fine),wet),1);
            }
            ENDHLSL
        }
    }
}
