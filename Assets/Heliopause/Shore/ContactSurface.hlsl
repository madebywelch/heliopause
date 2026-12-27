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
// Never show their rectangular skirts through the far sea.
void ClipContact(float2 xz, float height, float dist)
{
    clip(min(height+lerp(1.75,.09,smoothstep(58,109,dist)),
        min(_GroundCoverage,363)-ContactRange(xz-_GroundObserver.xz,height)));
}
#endif
