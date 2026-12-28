Shader "Heliopause/Sight liquid"
{
    // What rushes through the Turnstone's thick glass: long streaks along the pipe with small bubbles between
    // them. One material fills the riser beside the drill and the bridge over the tanks, so the first litre
    // passes one and then the other. Positions are ship metres.
    Properties
    {
        [MainColor] _BaseColor("Liquid",Color)=(.18,.73,.65,1)
        _Front("How far it has come",Range(0,1))=1
        _Run("Metres that have passed",Float)=0
        _Strip("Lamp behind the glass",Range(0,1))=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        float _Front, _Run, _Strip;
        CBUFFER_END

        struct Liquid { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 rest : TEXCOORD2; };

        Liquid Vert(float3 p : POSITION, float3 n : NORMAL)
        {
            Liquid o;
            o.world=TransformObjectToWorld(p);
            o.clip=TransformWorldToHClip(o.world);
            o.normal=TransformObjectToWorldNormal(n);
            o.rest=p;
            return o;
        }

        // Metres from the foot of the riser: 1.1 up the riser, 1.6 out of sight, then aft along the bridge.
        float Along(float3 p) { return p.z>0 ? p.y-.58 : 2.7-1.16-p.z; }

        void Reach(float3 p)
        {
            // The front is a tongue that splashes ahead at the wall.
            float ahead=.05*sin(p.x*70+p.z*31)+.03*sin(p.y*90-p.x*47);
            clip(_Front*7.95+ahead*(1-step(1,_Front))-Along(p));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float Noise(float2 p,float round)
            {
                float2 i=floor(p), f=p-i;
                f=f*f*(3-2*f);
                // The pattern closes where it meets itself behind the pipe.
                float a=i.x-round*floor(i.x/round), b=a+1-round*step(round,a+1);
                return lerp(lerp(Hash(float2(a,i.y)),Hash(float2(b,i.y)),f.x),lerp(Hash(float2(a,i.y+1)),Hash(float2(b,i.y+1)),f.x),f.y);
            }

            half4 Frag(Liquid i) : SV_Target
            {
                Reach(i.rest);
                float3 n=normalize(i.normal);
                float s=Along(i.rest);
                float2 across=i.rest.z>0 ? i.rest.xz-float2(1.045,2.03) : i.rest.xy-float2(.09,4.54);
                float turn=(atan2(across.y,across.x)/6.2831853+.5);
                // Streaks run faster in the middle of the flow than at the wall, so two layers slide apart.
                float at=s-_Run, slow=s-.55*_Run;
                float pixel=max(fwidth(s),1e-4);
                // Long and thin, or it reads as blobs. Each layer fades out before it is finer than a pixel.
                float fine=saturate(1.5-pixel*70), finer=saturate(1.5-pixel*150);
                float streak=.42*Noise(float2(turn*16,at*1.1),16)+.34*lerp(.5,Noise(float2(turn*38,at*2.7+7),38),fine)+.24*lerp(.5,Noise(float2(turn*84,at*6.1+3),84),finer);
                float froth=finer*smoothstep(.80,.93,Noise(float2(turn*96,slow*58),96))*smoothstep(.45,.70,Noise(float2(turn*12,slow*3+5),12));
                float foam=saturate(.8*smoothstep(.44,.66,streak)+.7*froth);
                float3 body=_BaseColor.rgb;
                float3 albedo=lerp(body*.8,lerp(body,1,.55),foam);

                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                float3 v=GetWorldSpaceNormalizeViewDir(i.world);
                // Light goes through a bright liquid and comes out on the other side. Oil keeps it.
                float clear=saturate(dot(body,.6));
                float lit=saturate(dot(n,sun.direction)*.75+.25*clear);
                float3 light=sun.color*sun.shadowAttenuation*lit+max(0,EvaluateAmbientProbe(n))*.8;
                // The strip stands behind the pipe. A bright liquid glows with it from side to side, oil only at its edges.
                float edge=pow(1-saturate(dot(n,v)),2);
                float3 lamp=float3(1,.86,.66)*_Strip*(1.6*clear+(.4+1.2*edge)*(.25+clear));
                float3 color=albedo*(light+lamp);
                float3 h=normalize(v+sun.direction);
                color+=sun.color*sun.shadowAttenuation*pow(saturate(dot(n,h)),120)*.5;
                color*=GetPreExposureMultiplier();
                return half4(BlendDistanceFog(color,i.clip).rgb,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half Frag(Liquid i) : SV_Target { Reach(i.rest); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Frag(Liquid i) : SV_Target { Reach(i.rest); return half4(PackNormalWSToTexture(normalize(i.normal)),0); }
            ENDHLSL
        }
    }
}
