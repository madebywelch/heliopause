#ifndef HELIOPAUSE_SHIP_VOLUME
#define HELIOPAUSE_SHIP_VOLUME

// Ship-space signed distance. A rounded pressure barrel narrows to meet the
// canopy and stern. Clipping fragments here leaves the water in its own plane
// even when the deck rolls through vertical or the bow buries into a swell.
float HullDistance(float3 p)
{
    float bow = saturate((p.z - 3.95) * .32);
    float stern = saturate((-p.z - 5.75) * .53);
    float width = 1.984 - bow*bow*(.84 + .73*pow(bow,8)) - .78*stern;
    float keel = -.46 + .97*bow + .56*stern;
    float roof = 2.69 - 1.82*smoothstep(0,.99,bow) - .44*stern;
    float radius = lerp(.54,.13,max(bow,stern));
    float2 d = abs(float2(p.x,p.y-.5*(keel+roof))) - float2(width,.5*(roof-keel)) + radius;
    float hull = length(max(d,0)) + min(0,max(d.x,d.y)) - radius;
    return max(hull, max(p.z-7.08,-7.8-p.z));
}
#endif
