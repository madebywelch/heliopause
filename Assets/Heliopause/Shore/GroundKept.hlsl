#ifndef HELIOPAUSE_GROUND_KEPT
#define HELIOPAUSE_GROUND_KEPT
// What GroundKeep.cs keeps of the ground from frame to frame, at the size of the picture.
struct Kept
{
    half4 colour : SV_Target0;  // Root of the colour, gloss
    float2 normal : SV_Target1; // Octahedral, in the frame of the land
    half4 wear : SV_Target2;    // Half the shade, blanket, standing water, cavities
    half4 light : SV_Target3;   // Sun, loose stones, sky, sheen of the meadow
    float far : SV_Target4;     // Metres from the eye, 0 for no ground, below 0 where the plain shader draws
    half4 snow : SV_Target5;    // Cover, the share available to blow away, black sand that shows and all of it
};
// The two low mantissa bits of the R16 float count up to three reuses.
// Distance error stays below 0.4%, inside the 2% reprojection tolerance.
float GroundDistance(float metres, uint age)
{
    return f16tof32((f32tof16(metres) & ~3u) | age);
}
Texture2D<half4> _KeptColour, _KeptWear, _KeptLight;
Texture2D<float2> _KeptNormal;
Texture2D<float> _KeptFar;
Texture2D<half4> _KeptSnow;
Kept KeptAt(float2 pixel)
{
    int3 at = int3(pixel,0);
    Kept o;
    o.colour = _KeptColour.Load(at);
    o.normal = _KeptNormal.Load(at);
    o.wear = _KeptWear.Load(at);
    o.light = _KeptLight.Load(at);
    o.far = _KeptFar.Load(at);
    o.snow = _KeptSnow.Load(at);
    return o;
}

// Water bends the sight of its bed, by some centimetres that change all the time.
// Take the look from where the bed is seen instead. Beside a blade of grass, a rock
// or ground that was not kept, the spot straight ahead stands in.
Kept KeptBent(Kept here, float3 p, float3 bent)
{
    float4 clip = TransformWorldToHClip(p+bent);
    float2 uv = clip.xy/clip.w*float2(.5,-.5)+.5;
    if (clip.w<=0 || any(uv<=0 || uv>=1)) return here;
    float4 far = _KeptFar.GatherRed(sampler_LinearClamp,uv);
    float there = distance(p+bent,_WorldSpaceCameraPos);
    if (any(far<=0 || abs(far-there)>.05+.05*there)) return here;
    Kept o;
    o.colour = _KeptColour.SampleLevel(sampler_LinearClamp,uv,0);
    o.normal = _KeptNormal.SampleLevel(sampler_LinearClamp,uv,0);
    o.wear = _KeptWear.SampleLevel(sampler_LinearClamp,uv,0);
    o.light = _KeptLight.SampleLevel(sampler_LinearClamp,uv,0);
    o.snow = _KeptSnow.SampleLevel(sampler_LinearClamp,uv,0);
    o.far = here.far;
    return o;
}
#endif
