Shader "Heliopause/Packed soil"
{
    // Flying clods, the soil that stands against a buried window and the earth that
    // a hull carries on its deck. The first texture channel holds the depth of each
    // corner below the surface, or how thick the earth lies.
    Properties
    {
        _Tint ("Soil, linear", Vector) = (.108,.071,.043,1)
        _Slip ("Way of the hull through the soil, in its own axes", Vector) = (0,0,0,0)
        _Pressed ("In the claw 3, in a doorway 2, against glass 1, on the hull -1, on one of another class -2", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../../Shaders/MarineSky.hlsl"
        #include "../ShipVolume.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Tint, _Slip;
        float _Pressed;
        CBUFFER_END
        float _EyeAboard;

        struct Corner { float4 p : POSITION; float3 n : NORMAL; float2 depth : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Vertex { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 n : TEXCOORD1; float3 local : TEXCOORD2; float depth : TEXCOORD3; };

        Vertex Vert(Corner i)
        {
            UNITY_SETUP_INSTANCE_ID(i);
            Vertex o;
            o.world = TransformObjectToWorld(i.p.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.n = TransformObjectToWorldNormal(i.n);
            o.local = _Pressed!=0 ? i.p.xyz+_Slip.xyz : i.p.xyz*.4+GetObjectToWorldMatrix()._m03_m13_m23*.07;
            o.depth = i.depth.x;
            return o;
        }

        float4 Grain(Vertex i)
        {
            float4 grit = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*.83);
            grit = .55*grit+.45*SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.zxy*3.7+.2*grit.arg);
            // The line against the pane is as ragged as the clods that made it.
            if (_Pressed>.5 && _Pressed<1.5) clip(i.depth+.34*(grit.g-.5)+.12*(grit.a-.5));
            // On the deck it ends at the plates, and thins out into crumbs.
            // From a room it ends further out, or it comes through a ceiling of thin sheet.
            if (_Pressed<-.5) clip(min(_Pressed<-1.5 ? 1 : HullDistance(i.local)-.15*_EyeAboard,i.depth+.32*(grit.g-.62)));
            return grit;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            half4 Frag(Vertex i, bool front : SV_IsFrontFace) : SV_Target
            {
                float4 grit = Grain(i);
                float3 n = normalize(front ? i.n : -i.n);
                n = normalize(n+.9*(grit.arg-.5));
                float3 soil = _Tint.rgb*(.45+1.25*grit.r)*(1-.45*smoothstep(.5,.25,grit.b));
                if (_Pressed<-.5)
                {
                    // A heap is seen from further off than a clod. Give it hollows.
                    float4 heap = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.yxz*.19);
                    n = normalize(n+1.5*(heap.gbr-.5));
                    soil *= .62+.76*heap.a;
                }
                if (_Pressed>1.5)
                {
                    // An arm's length away it is lumps in fine crumbs, with stones and
                    // darker hollows, and paler where it has dried near the surface.
                    float4 lumps = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.zxy*.31);
                    float4 crumbs = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.yzx*9.1+.13*grit.rgb);
                    float4 grains = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local.xzy*34+.3*crumbs.gbr);
                    n = normalize((front ? i.n : -i.n)+.75*(grit.arg-.5)+.55*(lumps.gbr-.5)+.8*(crumbs.rga-.5)+.6*(grains.gar-.5));
                    soil = _Tint.rgb*(.58+.55*lumps.r+.50*(grit.r-.5)+.65*(crumbs.g-.5)+.45*(grains.b-.5));
                    soil *= 1-.5*smoothstep(.52,.30,grit.b);
                    float stone = smoothstep(.66,.70,.6*crumbs.b+.4*grit.a);
                    soil = lerp(soil,dot(_Tint.rgb,.45).xxx+.05*crumbs.r,.55*stone);
                    soil *= lerp(1,1.18,exp2(-3*max(0,i.depth)));
                    // Packed snow has no stones and hardly a dark hollow. Light runs on inside it.
                    float snow = smoothstep(.45,.6,_Tint.b);
                    soil = lerp(soil,1.12*_Tint.rgb*(.86+.20*lumps.r+.42*(crumbs.g-.5)+.30*(grains.b-.5)+.24*(grit.b-.5)),snow);
                    // Clumps passing under the small inspection lamp in the claw.
                    if (_Pressed>2.5)
                    {
                        float clump = sin(i.local.z*314.159 + 3*crumbs.g + grains.r);
                        soil *= 1 + _Slip.w*(.65 + 1.15*clump);
                    }
                    n = normalize(lerp(n,front ? i.n : -i.n,.30*snow));
                }
                float3 light;
                if (_Pressed>1.5)
                {
                    // The lamps of the room do most of it. Daylight comes down a hand's breadth.
                    light = GroundLight()*.42*exp2(-3.5*max(0,i.depth))*saturate(.55+.45*n.y)+lerp(float3(.42,.34,.25),float3(.46,.46,.47),smoothstep(.45,.6,_Tint.b));
                }
                else if (_Pressed>.5)
                {
                    // Only the cabin lights reach the soil behind the glass,
                    // with a little of the sky just under the surface.
                    light = GroundLight()*.30*exp2(-7*max(0,i.depth))+float3(.68,.50,.33);
                }
                else
                {
                    Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                    light = GroundLight()*(.34+.12*n.y)+sun.color*(sun.shadowAttenuation*.55*saturate(dot(n,sun.direction)));
                }
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.world;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light lamp = GetAdditionalPerObjectLight(lightIndex,i.world);
                    // A clod that flies past a lamp would burn out.
                    light += lamp.color*(min(lamp.distanceAttenuation,_Pressed==0 ? .9 : 1e4)*(_Pressed>1.5 ? .5 : .32)*saturate(.25+.75*dot(n,lamp.direction)));
                LIGHT_LOOP_END
                #endif
                return half4(soil*light,1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Frag(Vertex i, bool front : SV_IsFrontFace) : SV_Target
            {
                Grain(i);
                return half4(PackNormalWSToTexture(normalize(front ? i.n : -i.n)),0);
            }
            ENDHLSL
        }
    }
}
