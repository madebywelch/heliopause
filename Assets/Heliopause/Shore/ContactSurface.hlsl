#ifndef HELIOPAUSE_CONTACT_SURFACE
#define HELIOPAUSE_CONTACT_SURFACE

// The colour, depth and normal passes must place every vertex and clip every
// pixel alike, or occlusion flickers wherever the two surfaces disagree.
float3 ContactSurface(float3 position, float4 weather)
{
    float3 world = TransformObjectToWorld(position);
    // Blend the contact surface onto the next triangle size.
    // Keep ridges above sea level throughout the handover.
    if (weather.b>.5)
    {
        float3 delta = TransformWorldToObjectDir(world,false)-_GroundObserver.xyz;
        float range = ContactRange(delta.xz,position.y);
        float edge = min(_GroundCoverage,363);
        float start = max(ContactCore(edge),edge-146);
        if (range>start && range<edge && edge>54)
        {
            float2 xz = delta.xz+_GroundObserver.xz;
            float morph = smoothstep(start,max(start+8,edge-39),range);
            float parent = ParentBed(xz,8);
            float extent = max(abs(delta.x),abs(delta.z));
            if (extent>180) parent = lerp(parent,ParentBed(xz,16),smoothstep(180,254,extent));
            if (parent>-96)
            {
                position.y = lerp(position.y,parent-.12,morph);
                world = TransformObjectToWorld(position);
            }
        }
    }
    return world;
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
    if (_HullBuried>.5 && dot(world,world)<400) clip(HullDistance(world)+.05);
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
