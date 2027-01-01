Shader "Heliopause/Ore shard"
{
    Properties { _Ore ("Ore", Float) = 6 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/TerrainNoise.hlsl"
            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float _WorldVariant;
            CBUFFER_START(UnityPerMaterial)
            float _Ore;
            CBUFFER_END
            #include "../Lodes.hlsl"

            struct Vertex { float4 clip : SV_POSITION; float3 stone : TEXCOORD0; float3 world : TEXCOORD1; float3 normal : TEXCOORD2; };
            struct Input
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Vertex Vert(Input input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 position=input.position;
                float3 normal=input.normal;
                Vertex o;
                o.world=TransformObjectToWorld(position.xyz);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(normal);
                o.stone=position.xyz;
                return o;
            }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Depth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Depth(Vertex i) : SV_Target
            {
                return half4(PackNormalWSToTexture(normalize(i.normal)),0);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Vertex i) : SV_Target
            {
                OreLook ore=Look(_Ore);
                float3 p=i.stone;
                float grit=Field(p*43), dust=Field(p*7);
                float bed=dot(p,float3(.32,1,.19))*ore.build.z+1.65*dust+.5*grit;
                float stripe=smoothstep(-.25,.32,sin(bed));
                float3 rock=lerp(ore.pale.rgb,ore.dark.rgb,stripe*ore.dark.a);
                float fleck=smoothstep(.93-ore.metal.a,.99-ore.metal.a,grit);
                rock=lerp(rock,ore.metal.rgb,fleck);
                rock=lerp(rock,ore.stain.rgb,ore.stain.a*smoothstep(.42,.81,dust));
                rock*=.57+.86*grit;
                Light sun=GetMainLight();
                float3 n=normalize(i.normal);
                float3 view=GetWorldSpaceNormalizeViewDir(i.world);
                float shine=pow(saturate(dot(n,normalize(view+sun.direction))),26);
                float3 lit=rock*(SampleSH(n)+sun.color*saturate(dot(n,sun.direction))*.32);
                // Cold light from the arc catches fresh edges even in the pit.
                lit+=rock*float3(.24,.36,.44)*(.6+.4*n.y);
                lit+=sun.color*shine*(.018+fleck*.56)*ore.pale.a;
                return half4(lit,1);
            }
            ENDHLSL
        }
    }
}
