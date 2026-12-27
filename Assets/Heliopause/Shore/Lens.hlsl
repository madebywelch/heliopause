#ifndef HELIOPAUSE_LENS
#define HELIOPAUSE_LENS
#include "SeaState.hlsl"

float4 _DiveOptics; // entrained air, unused, exterior observer, someone in the water
TEXTURE2D(_SeaWake); SAMPLER(sampler_SeaWake); // height, speed, foam and rest level of the hull's own waves
float4 _SeaGrid; // inverse width, metres per cell, UV step, deck height above sea datum

// The point where a sight line leaves the lens.
float3 LensPoint(float3 ray)
{
    return _WorldSpaceCameraPos+ray*(_ProjectionParams.y/max(.05,-TransformWorldToViewDir(ray).z));
}

// Metres of air under a point of the lens, negative in the water. Its place is
// in tangent metres and its height over the sea datum.
float LensClearance(float3 lens)
{
    float column;
    float level = SeaSurface(lens.xz,column).x;
    return lens.y-level-SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_SeaWake,lens.xz*_SeaGrid.x+.5,0).x*saturate(column*.65);
}

// A lens can be half under. The grid is too coarse to agree with the exact
// surface to the centimetre there, and Submersion.shader paints the water
// from below by itself. Leave it every sight line that starts under water.
void ClipAtLens(float3 position, float2 gradient)
{
    [branch] if (_DiveOptics.w > 0)
    {
        float3 ray = normalize(position-_WorldSpaceCameraPos);
        float clear = LensClearance(TransformWorldToObject(LensPoint(ray)));
        clip(clear);
        // From just above, a stray facet of the near grid shows its back. Seen
        // from higher up that is the far side of a crest, and without it the
        // sea has a black hole there.
        float3 back = TransformWorldToObjectDir(ray);
        if (clear < .2 && distance(position,_WorldSpaceCameraPos) < 6) clip(-dot(back,float3(-gradient.x,1,-gradient.y)));
    }
}
#endif
