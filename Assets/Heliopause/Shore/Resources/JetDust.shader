Shader "Heliopause/Jet dust"
{
    Properties { _ThermalSmoke ("Thermal smoke", Float) = 0 _Powder ("Ground colour, blend", Vector) = (0,0,0,0) _Lamp ("Lamps beside it", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent-25" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../ShipVolume.hlsl"
            #include "../../Shaders/MarineSky.hlsl"

            float _ThermalSmoke;
            float4 _Powder, _Lamp;

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 load : TEXCOORD2;
            };

            Vertex Vert(float4 position : POSITION, float2 uv : TEXCOORD0, float4 tint : COLOR)
            {
                Vertex o;
                o.p=TransformObjectToWorld(position.xyz);
                o.clip=TransformWorldToHClip(o.p);
                o.uv=uv*2-1;
                o.load=tint;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float radius=dot(i.uv,i.uv);
                clip(1-radius);
                float2 screen=GetNormalizedScreenSpaceUV(i.clip);
                float depth=LinearEyeDepth(SampleSceneDepth(screen),_ZBufferParams);
                float fade=saturate((depth+TransformWorldToView(i.p).z)*2);
                if(_ThermalSmoke<.5) fade*=smoothstep(0,.34,HullDistance(i.p));
                float3 ray=i.p-_WorldSpaceCameraPos;
                fade*=smoothstep(.22,1.32,length(ray));
                clip(fade-.001);

                // Sample in the expanding parcel's frame. Eddies rotate with
                // the ground outflow and continue to break up after cutoff.
                float seed=i.load.r, age=i.load.g;
                float3 q=float3(i.uv*.16,age*.26)+float3(seed,seed*2.71,seed*5.54);
                float4 eddy=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q);
                float4 grit=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                    q*3.7+.19*eddy.arg+float3(0,age*.23,0));
                float cloud=saturate(.94-radius+.93*(eddy.g-.5)+.45*(grit.a-.5));
                float density=cloud*(1-radius)*(.55+.64*eddy.b+.31*grit.r);
                float opacity=fade*(1-exp2(-2.8*density*i.load.a));

                // Forward scattering lights the edges against the sun. The
                // hull's real shadow obscures the direct term beneath it.
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1),true,false);
                float cosine=saturate(dot(normalize(ray),sun.direction));
                float phase=.45+.68*pow(cosine,3)+2.35*pow(cosine,14);
                float3 scatter=sun.color*sun.shadowAttenuation*phase*(1-.39*density);
                float3 ambient=.31*GroundLight()+.12*_SheetFlash;
                float3 mineral=lerp(float3(.48,.42,.35),float3(.78,.53,.31),Aerosol(_WorldVariant));
                // A crash plume brings its own colour. Elsewhere blue is the share of powder snow.
                mineral=_Powder.a>0 ? lerp(mineral,_Powder.rgb,_Powder.a) : lerp(mineral,float3(.86,.90,.96),i.load.b);
                float3 color=mineral*(ambient+scatter+_Lamp.rgb)*(.83+.35*grit.a);
                if(_ThermalSmoke>.5)
                    color=float3(.36,.39,.42)*(.32+ambient+.5*scatter)*(.72+.42*grit.a);
                return half4(color,opacity);
            }
            ENDHLSL
        }
    }
}
