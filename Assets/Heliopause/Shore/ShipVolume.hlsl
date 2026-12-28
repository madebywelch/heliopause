#ifndef HELIOPAUSE_SHIP_VOLUME
#define HELIOPAUSE_SHIP_VOLUME

float _KestrelWeather; // 0 surveyor, 1 cutter, 2 freighter, 3 hauler
// The freighter alone has a cargo hood and a visor, and only the hauler has
// neither a boarding recess nor a rounded bow.
#define FREIGHTER (_KestrelWeather>1.5 && _KestrelWeather<2.5)
#define HAULER (_KestrelWeather>2.5)
float4 _PressureScale;
float4 _CargoDeck, _CargoHood;
TEXTURE2D(_PressureShell); SAMPLER(sampler_PressureShell);

float3 CargoFrame(float3 p,float2 axis,float height)
{
    float2 q=float2(_CargoHood.w-p.z,p.y-height);
    return float3(dot(q,axis),dot(q,float2(-axis.y,axis.x)),p.x);
}

float FixedShellDistance(float3 p)
{
    float outside = HAULER ? max(abs(p.x)-2.8,abs(p.z-4)-13.1) : FREIGHTER
        ? max(abs(p.x)-7.3,abs(p.z+1)-16.7)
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

float KestrelDistance(float3 p)
{
    float shell=FixedShellDistance(p);
    if(FREIGHTER && _CargoDeck.z>0 && p.z< -17.3 && p.z> -25.1 && abs(p.x)<2.1)
    {
        // Exclude only the physical leaves. The gap between the rotating
        // hood and the load slide remains open to rain and spray.
        float3 hood=CargoFrame(p,_CargoHood.xy,2.65);
        float cap=max(abs(hood.z)-1.925,max(abs(hood.x+.432)-.429,abs(hood.y+.103)-.103));
        float3 deck=CargoFrame(p,_CargoDeck.xy,_CargoHood.z);
        // Each extension is 41 mm below the previous tread. The pressure
        // plate forms the back of the first slide when the gate is sealed.
        float stroke=max(.001,.25*(_CargoDeck.z-1.76));
        float first=clamp(ceil((deck.x-1.76)/stroke),0,4);
        float last=clamp(floor((deck.x-.064)/stroke),0,4);
        float depth=deck.x<1.76 ? .269 : .038+.041*last;
        float tread=max(max(-deck.x,deck.x-_CargoDeck.z),
            max(abs(deck.z)-(1.918-.0325*first),max(deck.y+.041*first,-deck.y-depth)));
        shell=min(shell,min(cap,tread));
    }
    return shell;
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
