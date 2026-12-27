Shader "Heliopause/Ground relief"
{
    // Surveys the maps held by GroundRelief.cs. The scissor limits a pass to the
    // ground that has just come into reach.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #pragma fragment Frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/AerialPerspective.hlsl"
        #include "../../Shaders/TerrainNoise.hlsl"
        #include "../../Shaders/Geology.hlsl"
        TEXTURE2D_ARRAY(_ReliefHeights);
        float4 _ReliefWindow; // Metres from the ship to the south-west texel, its place in the map
        float2 _ReliefLevel;  // Metres per texel, layer

        float4 Vert(uint id : SV_VertexID) : SV_POSITION
        {
            return float4(float2(id==1 ? 3 : -1,id==2 ? 3 : -1),.5,1);
        }
        ENDHLSL

        Pass
        {
            Name "Heights"
            HLSLPROGRAM
            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                int2 at = ((int2)pixel.xy-(int2)_ReliefWindow.zw) & 1023;
                float2 arc = _ReliefWindow.xy+at*_ReliefLevel.x;
                float3 q = Domain(ArcPoint(arc),_WorldVariant), district;
                float share, cover;
                // A coarse map leaves out what falls between its texels.
                return Ground(q,Continent(q),_WorldVariant,_ReliefLevel.x>4 ? _ReliefLevel.x : 0,
                    DuneAt(arc),district,share,cover);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Slopes"
            HLSLPROGRAM
            float At(int2 c) { return LOAD_TEXTURE2D_ARRAY_LOD(_ReliefHeights,c & 1023,(int)_ReliefLevel.y,0).r; }

            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                // The same neighbours that give a contact tile its normals.
                int2 c = (int2)pixel.xy;
                return float4(At(c+int2(1,0))-At(c-int2(1,0)),At(c+int2(0,1))-At(c-int2(0,1)),0,0)/(2*_ReliefLevel.x);
            }
            ENDHLSL
        }
    }
}
