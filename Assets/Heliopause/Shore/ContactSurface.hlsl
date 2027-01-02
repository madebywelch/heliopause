#ifndef HELIOPAUSE_CONTACT_SURFACE
#define HELIOPAUSE_CONTACT_SURFACE
#include "Digging.hlsl"

// TEXCOORD2 of dug ground: metres below the untouched surface, thickness of
// the loose layer, three plus the hidden share of the sky, and spoil. A mesh
// without that channel hands the shader another one in its place, whose
// values stay below two.
bool Dug(float4 ground)
{
    return ground.z>2.5;
}

float CutDepth(float4 ground)
{
    return Dug(ground) ? max(0,ground.x) : 0;
}

// What the tiles know about ground that a hull has moved: the share of bedrock,
// then one for a floor that is dry below the sea and two for a loose clod. Dug
// ground keeps both with its paint.
float2 Broken(float4 ground, float4 weather)
{
    return Dug(ground) ? float2(weather.g,step(.9,weather.a)) : ground.xy;
}

// Ground that a hull has just moved is seen on its way, over a moment. Its
// TEXCOORD3 holds the slope of the height that it has yet to lose, that height
// and when it was moved. A mesh without the channel hands over another one here
// as well, whose last value stays at one or below and is long past.
float4 _GroundClock;
float GroundLag(float since)
{
    return saturate(1-(_GroundClock.x-since)*_GroundClock.y);
}

// A negative grade below -1 marks falling basalt. Mirror RockFall
// across the colour, normal and shadow passes.
float RockLift(float4 ore)
{
    float t = max(0, _GroundClock.x + ore.x + 2);
    return ore.x < -1 && ore.y == 0 ? max(0, -ore.z + t * (ore.w - 4.9*t)) : 0;
}

#include "GroundRings.hlsl"

// A cave or excavation replaces whole squares, including uncut slopes.
// Its finer vertices follow the same diagonal as GroundField. Interpolate
// the displacement on that triangle so the border stays on the tile edge
// and the floor and roof move together.
float ContourRidgeOffset(float2 arc)
{
    float2 t = frac(_UplandPhase[0].xy+arc*.25);
    float2 origin = arc-4*t;
    bool upper = t.x+t.y>1;
    float apex = RidgeOffset(origin+(upper ? 4 : 0));
    float east = RidgeOffset(origin+float2(4,0));
    float north = RidgeOffset(origin+float2(0,4));
    return upper ? apex*(t.x+t.y-1)+north*(1-t.x)+east*(1-t.y)
        : apex*(1-t.x-t.y)+east*t.x+north*t.y;
}

// The colour, depth and normal passes must place every vertex and clip every
// pixel alike, or occlusion flickers wherever the two surfaces disagree.
// Colour is drawn only where it lies exactly on the depth laid before. DXC rounds
// each pass in its own way unless told not to, and the whole ground is gone. FXC
// does this by itself. Write SAME_PLACE before the position that Vert returns.
#if !defined(UNITY_COMPILER_DXC)
#define SAME_PLACE
#elif defined(SHADER_STAGE_VERTEX) && defined(SHADER_API_VULKAN)
#define SAME_PLACE [[vk::ext_decorate(18)]] precise // Invariant, which precise alone does not say there
#else
#define SAME_PLACE precise
#endif
float4 ContactVertex(float3 position, float4 weather, float4 ground)
{
    float3 world = TransformObjectToWorld(position);
    float bias = 0;
    // Blend the contact surface onto the next triangle size.
    // Keep ridges above sea level throughout the handover.
    if (weather.b>.5)
    {
        float3 delta = TransformWorldToObjectDir(world,false)-_GroundObserver.xyz;
        float range = ContactRange(delta.xz,position.y);
        float edge = min(_GroundCoverage,363);
        float2 weights = ContactWeights(Highland(_WorldVariant),range,edge);
        float2 xz = delta.xz+_GroundObserver.xz;
        if (weights.x>0 && UplandEdge(xz,0)>=(Dug(ground) ? 8 : 4))
        {
            position.y += weights.x*(Dug(ground) ? ContourRidgeOffset(xz) : RidgeOffset(xz));
            world = TransformObjectToWorld(position);
        }
        else if (weights.y>0)
        {
            float morph = weights.y;
            float parent = ParentBed(xz,8);
            float extent = max(abs(delta.x),abs(delta.z));
            if (extent>180) parent = lerp(parent,ParentBed(xz,16),smoothstep(180,254,extent));
            if (parent>-96)
            {
                // Dug ground keeps its depth below the surface that it belongs to.
                const float separation = .12;
                bias = separation*morph;
                position.y = lerp(position.y,parent-separation-(Dug(ground) ? ground.x : 0),morph);
                world = TransformObjectToWorld(position);
            }
        }
    }
    return float4(Dug(ground) ? world+DigStep(world) : world,bias);
}

float3 ContactSurface(float3 position, float4 weather, float4 ground)
{
    return ContactVertex(position,weather,ground).xyz;
}

// The deep portions of a streamed cell extend under the waves.
// Never show their rectangular skirts through the far sea. Close by the
// water is clear enough to show its bed as deep as IslandStream builds it,
// and someone in the water sees the bed as far down as it goes. The floor of
// a hole dug inland is dry and stays.
float _DiveFloor;
void ClipContact(float2 xz, float height, float dist, float dry)
{
    clip(min(32*dry+height+lerp(5.13+_DiveFloor,.09,smoothstep(66,118,dist)),
        min(_GroundCoverage,363)-ContactRange(xz-_GroundObserver.xz,height)));
}

float _HullBuried;
float _EyeAboard; // The pilot looks out of a room of this hull.
// The nearest wreck of another pilot: to its axes, then 0 for none, 1 for another
// class of ship and 2 for the class that ShipVolume knows, and the lowest and
// highest point of its hull over each half metre.
float4x4 _WreckNear;
float _WreckNearby;
TEXTURE2D(_WreckOutline);

// A wreck lies through the ground. Soil runs right up to its skin and stops
// there, pixel by pixel, so the cabin stays empty and no gap shows outside.
void ClipHull(float3 world)
{
    if (_HullBuried>.5 && dot(world,world)<400) clip(HullDistance(world)+(_EyeAboard>.5 ? -.15 : .05)); // The map of the hull is coarser than a wall is thick.
    [branch] if (_WreckNearby>0)
    {
        float3 p = mul(_WreckNear,float4(world,1)).xyz;
        float2 uv = p.xz/float2(16,40);
        float2 span = SAMPLE_TEXTURE2D_LOD(_WreckOutline,sampler_LinearClamp,uv+.5,0).rg;
        if (_WreckNearby>1.5) clip(dot(p,p)<400 ? HullDistance(p)+.05 : 1);
        else if (all(abs(uv)<.5)) clip(max(span.x-p.y,p.y-span.y)+.12);
    }
}
#endif
