#ifndef HELIOPAUSE_GROUND_RINGS
#define HELIOPAUSE_GROUND_RINGS
float4 _TerrainFocus;
float _GroundCoverage;
float4 _RegionalBands; // Band edges as a multiple of their spacing, less an offset
float _GroundRise; // Contact height above that of the planets, for the altitude fades

// Only suppress the approach grid inside a fully resident circle of cells.
// The ring can still be filling after a jump or abrupt change of course.
float ContactRange(float2 offset, float height, float observerHeight)
{
    // Match the reach of rooted foliage. Retain the 4 m physical surface
    // under the last trees, then hand it over before the collider ring sleeps.
    // The flight transition is tied to sea level. Applying it on the ground
    // clips high terraces even when the camera is standing on the collider.
    float level = _TerrainFocus.z-_GroundRise-_UplandGround.x;
    float flight = (level-12)*smoothstep(180,580,level);
    float vertical = max(abs(height-_TerrainFocus.z-observerHeight),flight);
    return length(float3(offset,.59*vertical));
}

static const float RingReach = 128; // cells from the eye to the rim of a ring

// A vertex is a whole number of steps from the eye. It stands on its
// ring's own lattice, slides onto the next one near the rim, and so
// meets the coarser ring there without a crack.
float3 RingPoint(float2 index, int level, float2 observer, out float slide, float reach)
{
    float s = 4*float(1u<<uint(level));
    float2 focus = _UplandPhase[level].xy*s+observer;
    float2 at = index*s-(focus-floor(focus/s)*s);
    float2 odd = abs(fmod(round((at+focus)/s),2));
    slide = level<8 ? smoothstep(.76*reach*s,.96*reach*s,max(abs(at.x),abs(at.y))) : 0;
    at -= odd*s*slide;
    float2 arc = at+observer;
    float h = UplandStand(arc,level);
    if (slide>0) h = lerp(h,UplandStand(arc,level+1),slide);
    return float3(arc,h);
}

float3 RingPoint(float2 index, int level, float2 observer)
{
    float slide;
    return RingPoint(index,level,observer,slide,RingReach);
}

// On a narrow ridge the fixed diagonal can connect the low corners of
// every other quad, leaving a row of isolated tips. Average the four quad
// centres around the vertex (a 1:2:1 tent in both axes). Apply only
// the change in the intact terrain so that a finer excavation keeps its depth.
float RidgeOffset(float2 arc)
{
    float3 uv = UplandUV(arc,0);
    float3 d = float3(.5/UPLAND_SIZE,.5/UPLAND_SIZE,0);
    float3 e = d*float3(1,-1,0);
    return .25*(UplandTap(uv+d)+UplandTap(uv-d)+UplandTap(uv+e)+UplandTap(uv-e))-UplandTap(uv);
}

// x rounds distant tips, y blends onto larger parent triangles. Vesper's
// first ring still has four metre cells at the handoff. Keep the exact
// contact vertices there and within walking reach.
float2 ContactWeights(bool highland, float range, float edge)
{
    if (highland) return float2(smoothstep(16,48,range)*(1-smoothstep(edge-80,edge-12,range)),0);
    float start = max(min(32,.75*edge),edge-146);
    float morph = range>start && range<edge && edge>54 ? smoothstep(start,max(start+8,edge-39),range) : 0;
    return float2(0,morph);
}
#endif
