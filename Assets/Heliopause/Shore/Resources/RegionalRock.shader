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
                // Its steps stop growing at 128 m, and so does the smoothing.
                float h, dug = FindExcavation(xz).delta;
                bool bed = _FloorOrigin.z>.5 && extent<min(373,_GroundCoverage-5);
                h = bed ? SeaBed(xz).x : ReliefHeight(xz,offset,min(64,(extent+_RegionalBands.y)/_RegionalBands.x))+dug;
                // Hold the coarse grid just beneath the collidable coverage.
                float range = ContactRange(offset,h);
                // That bed ends at the level of the sea. Under a deeper pit the grid
                // would lie on its floor as a patch of meadow.
                if (bed) h += min(0,dug)*(1-RegionalBlend(range));
                float under = 4*(1-RegionalBlend(range));
                float y = h-dot(offset,offset)/(2*_SphereOrigin.w)-under;
                o.pos = TransformObjectToWorld(float3(offset.x,y,offset.y));
                o.positionCS = TransformWorldToHClip(o.pos);
                // The lens stops at seven kilometres. Keep the depth of farther
                // land just inside it, by the same rule as Highland.shader.
                float edge = UNITY_NEAR_CLIP_VALUE*.2*_ProjectionParams.y/(1-_ProjectionParams.y/_ProjectionParams.z);
                o.positionCS.z = max(o.positionCS.z,edge);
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
