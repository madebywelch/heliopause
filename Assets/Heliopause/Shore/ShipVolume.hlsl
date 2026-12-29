#ifndef HELIOPAUSE_SHIP_VOLUME
#define HELIOPAUSE_SHIP_VOLUME

float _KestrelWeather; // 0 surveyor, 1 cutter, 3 planned hull
#define HAULER (_KestrelWeather>2.5)
float4 _PressureScale;
TEXTURE2D(_PressureShell); SAMPLER(sampler_PressureShell);

float KestrelDistance(float3 p)
{
    float outside = HAULER ? max(abs(p.x)-2.8,abs(p.z-4)-13.1)
        : max(abs(p.x)-6.1,abs(p.z)-13.65);
    // This box only rejects distant samples. Reporting its distance as
    // clearance draws a rectangular shadow, wake and foam around the ship.
    if (outside>1.0) return 8;
    float2 section = SAMPLE_TEXTURE2D_LOD(_PressureShell,sampler_PressureShell,
        p.xz*_PressureScale.xy+.5,0).rg;
    if (HAULER) return max(section.x-p.y,p.y-section.y);
    if (p.x>2.54 && p.x<4.345 && abs(p.z+4.10)<1.2)
        section.x = -1.22;
    float clearance = max(section.x-p.y,p.y-section.y);
    // The cut through the starboard chine ends at the sliding leaves.
    // Keep the recessed landing open to rain from the side.
    float portal = max(2.67-p.x,max(abs(p.z+4.10)-.956,abs(p.y-1.02)-1.02));
    return max(clearance,-portal);
}

// Ship-space signed distance. A rounded pressure barrel narrows to meet the
// canopy and stern. Clipping fragments here leaves the water in its own plane
// even when the deck rolls through vertical or the bow buries into a swell.
float HullDistance(float3 p)
{
    if (_KestrelWeather>.5) return KestrelDistance(p);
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
