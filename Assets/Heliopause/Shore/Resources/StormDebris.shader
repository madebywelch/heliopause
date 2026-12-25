Shader "Heliopause/Ochre entrainment"
{
    SubShader
    {
        Tags { "Queue"="Transparent-81" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../ShipVolume.hlsl"
            float4 _Column, _ColumnFlow;
            float _ColumnRate;
            struct SamplePoint
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float alpha : TEXCOORD1;
            };
            float2 Rotate(float2 v,float a)
            {
                float s,c;
                sincos(a,s,c);
                return float2(v.x*c-v.y*s,v.x*s+v.y*c);
            }
            SamplePoint Vert(float3 p:POSITION,float2 seed:TEXCOORD0)
            {
                float spin=_ColumnFlow.z;
                float frequency=.061+.084*seed.y;
                float age=frac(seed.x+_AirMass.z*frequency);
                float rise=age*(2-age)*(1.31-.77*seed.y);
                float launch=.81+2.22*seed.y;
                float r=launch-.40*rise+.14*sin(spin+seed.y*15);
                float turn=spin+seed.x*6.283+_ColumnFlow.w*(7.2*seed.y-.7*rise);
                // Shed angular speed outside the peak wind belt.
                turn+=_ColumnRate*(age/frequency)*(rcp(max(1,launch*(launch-.40*rise)))-1);
                float2 radial=Rotate(float2(r,0),turn);
                p.xy=Rotate(p.xy,spin*5+seed.y);
                p.yz=Rotate(p.yz,spin*3+seed.x*4);
                float3 local=p+float3(radial.x,rise,radial.y)*_Column.x;
                local/=float3(_Column.x,_Column.y,_Column.x);
                SamplePoint o;
                o.world=TransformObjectToWorld(local);
                o.clip=TransformWorldToHClip(o.world);
                float range=distance(_WorldSpaceCameraPos,o.world);
                o.alpha=smoothstep(0,.08,age)*(1-smoothstep(.67,1,age))*_Column.z*
                    (1-smoothstep(410,790,range));
                return o;
            }
            half4 Frag(SamplePoint i) : SV_Target
            {
                clip(HullDistance(i.world)-.08);
                float3 n=normalize(cross(ddy(i.world),ddx(i.world)));
                float s=abs(dot(n,_MainLightPosition.xyz));
                float3 color=lerp(float3(.13,.068,.027),float3(.43,.54,.57),_Column.w);
                return half4(color*(GroundLight()*.48+_MainLightColor.rgb*s),i.alpha);
            }
            ENDHLSL
        }
    }
}
