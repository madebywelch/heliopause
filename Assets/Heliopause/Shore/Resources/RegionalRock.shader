Shader "Heliopause/Regional rock"
{
    // The land beyond the physical tiles, on the concentric grid of RegionalTerrain.cs.
    // It takes no shadows, lamps or fog keywords, so it needs one variant where
    // Basalt.shader needs sixteen.
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../ShoreReflection.hlsl"
            #include "../SeaState.hlsl"
            #include "../../Shaders/CloudShadow.hlsl"
            #include "../Regional.hlsl"

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 ground : TEXCOORD1; // Offset from the ship, then height
            };

            Vertex Vert(float4 position : POSITION, float2 spacing : TEXCOORD0)
            {
                Vertex o;
                float2 offset = RegionalOffset(position.xz,spacing);
                float2 xz = offset+_GroundObserver.xz;
                float extent = max(abs(offset.x),abs(offset.y));
                // Use the same terrain data through the overlap. Beyond the
                // contact lattice take no more detail than the grid can hold.
                float h;
                if (_FloorOrigin.z>.5 && extent<min(373,_GroundCoverage-5))
                    h = SeaBed(xz).x;
                else h = ReliefHeight(xz,offset,(extent+_RegionalBands.y)/_RegionalBands.x)
                       + FindExcavation(xz).delta;
                // Hold the coarse grid just beneath the collidable coverage.
                float range = ContactRange(offset,h);
                float under = 4*(1-RegionalBlend(range));
                float y = h-dot(offset,offset)/3400000-under;
                o.pos = TransformObjectToWorld(float3(offset.x,y,offset.y));
                o.positionCS = TransformWorldToHClip(o.pos);
                o.ground = float3(xz,h);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                return RegionalColor(i.pos,i.ground.z,i.ground.xy);
            }
            ENDHLSL
        }
    }
}
