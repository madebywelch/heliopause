Shader "Heliopause/Hull survey"
{
    SubShader
    {
        Tags { "Queue"="Transparent+40" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct SamplePoint { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normal : TEXCOORD1; };
            float4 _Anchors[16];
            float _Stations, _Shell;
            float _DamageCount;

            SamplePoint Vertex(float3 positionOS:POSITION, float3 normal:NORMAL)
            {
                SamplePoint o;
                o.positionWS=TransformObjectToWorld(positionOS);
                o.normal=TransformObjectToWorldNormal(normal);
                o.positionCS=TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 Fragment(SamplePoint i) : SV_Target
            {
                float3 p=i.positionWS;
                float3 normal=SafeNormalize(i.normal);
                float3 view=SafeNormalize(GetCameraPositionWS()-p);
                float grazing=1-abs(dot(normal,view));
                float rim=grazing*grazing*grazing;
                // Take sections of the current skin, including its crushed regions.
                // Use the screen derivatives to keep distant contours readable.
                float station=p.z*max(_Stations,.5);
                float dx=max(.001,fwidth(station));
                float rib=1-smoothstep(.008,.008+dx,abs(frac(station+.5)-.5));
                rib*=1-smoothstep(.12,.5,dx);
                float keel=1-smoothstep(.012,.012+fwidth(p.x),abs(p.x));
                float cut=max(keel,rib)*_Shell;
                float surface=abs(dot(normal,float3(.36,.8,.48)));
                half3 tone=lerp(half3(.024,.13,.18),half3(.12,.46,.54),surface);
                tone=lerp(tone,half3(.44,1.10,1.24),saturate(rim+cut));
                half opacity=lerp(.067,.062,_Shell)+rim*.37+cut*.49;
                float damage=0, fault=0;
                [loop] for(int k=0;k<(int)_DamageCount;k++)
                {
                    float3 offset=p-_Anchors[k].xyz;
                    float radius=_Anchors[k].w;
                    float strength=saturate(1-dot(offset,offset)/(radius*radius));
                    damage=max(damage,strength);
                    // Negative radii are cosmetic dents and sealed cracks.
                    if(radius>0) fault=max(fault,strength);
                }
                half3 heat=lerp(half3(1.45,.49,.035),half3(1.96,.061,.012),smoothstep(.02,.48,fault));
                return half4(lerp(tone,heat,smoothstep(0,.74,damage)),max(opacity,.92*damage));
            }
            ENDHLSL
        }
    }
}
