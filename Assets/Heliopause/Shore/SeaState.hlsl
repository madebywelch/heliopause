#ifndef HELIOPAUSE_SEA_STATE_INCLUDED
#define HELIOPAUSE_SEA_STATE_INCLUDED
// Packed locally by SeaState.Sample so the phase stays precise across a planet.
float4 _Swell[10], _WaveOffset;
float4 _FloorOrigin, _SurfDomain; // draft, shoaling frequency, cell spacing, breaking depth
float _SeaGravity;
float4 _Surf; // waves come in so far, waves per root metre of slope, height offshore, run-up
TEXTURE2D(_FloorAtlas); // ground and standing water, metres above the sea datum
TEXTURE2D(_CoastAtlas); // metres to the waterline, share of open water

// Follow the lowland willow belt (CanopyHabitat) and blend into the sea
// over the same last metre and a half as the river current.
float LowlandRiver(float stage, float world)
{
    return world == 0 ? smoothstep(0,1.5,stage)*(1-smoothstep(36,49,stage)) : 0;
}

// IslandStream stores a 7 x 7 ring of 33 x 33 height samples. Interpolate
// on the same diagonal as the collision mesh. Bilinear filtering rounds off
// the ridges and can move a shoreline several metres across a shallow bank.
float3 SeaBed(float2 p, out float standing)
{
    standing = 0;
    if (_FloorOrigin.z < .5) return float3(-100,0,0);
    float2 cell = (_FloorOrigin.xy+p)/(32*_SurfDomain.z);
    if (any(abs(floor(cell)) > 3)) return float3(-100,0,0);
    float2 slot = frac((_FloorOrigin.zw-1+floor(cell))/7)*7;
    float2 grid = frac(cell)*32;
    int2 texel = int2(round(slot))*33+int2(floor(grid));
    float2 t = frac(grid);
    bool upper = t.x+t.y >= 1;
    float2 apex = LOAD_TEXTURE2D(_FloorAtlas,texel+(upper ? int2(1,1) : int2(0,0))).rg;
    float2 right = LOAD_TEXTURE2D(_FloorAtlas,texel+int2(1,0)).rg;
    float2 top = LOAD_TEXTURE2D(_FloorAtlas,texel+int2(0,1)).rg;
    float2 slope = upper ? apex.r-float2(top.r,right.r) : float2(right.r,top.r)-apex.r;
    float2 waterSlope = upper ? apex.g-float2(top.g,right.g) : float2(right.g,top.g)-apex.g;
    standing = apex.g + dot(waterSlope,upper ? t-1 : t);
    return float3(apex.r + dot(slope,upper ? t-1 : t),slope/_SurfDomain.z);
}
float3 SeaBed(float2 p)
{
    float standing;
    return SeaBed(p,standing);
}

// Metres to the nearest waterline, positive over water, and how much of a
// full ocean the wind has to work on. Open sea wherever no coast is loaded.
float2 Coast(float2 p)
{
    if (_FloorOrigin.z < .5) return float2(48,1);
    float2 cell = (_FloorOrigin.xy+p)/(32*_SurfDomain.z);
    if (any(abs(floor(cell)) > 3)) return float2(48,1);
    float2 slot = frac((_FloorOrigin.zw-1+floor(cell))/7)*7;
    float2 grid = frac(cell)*32, t = frac(grid);
    int2 texel = int2(round(slot))*33+int2(floor(grid));
    // The texture unit blends in 256 steps, which are 16 mm wide here. The
    // slope of a wave taken over a hand's width turned them into tiles.
    return lerp(lerp(LOAD_TEXTURE2D(_CoastAtlas,texel).rg,LOAD_TEXTURE2D(_CoastAtlas,texel+int2(1,0)).rg,t.x),
        lerp(LOAD_TEXTURE2D(_CoastAtlas,texel+int2(0,1)).rg,LOAD_TEXTURE2D(_CoastAtlas,texel+int2(1,1)).rg,t.x),t.y);
}

// Out to sea, as steep as the distance grows. Even across the lattice.
float2 Seaward(float2 p)
{
    const float e = 4;
    return float2(Coast(p+float2(e,0)).x-Coast(p-float2(e,0)).x,Coast(p+float2(0,e)).x-Coast(p-float2(0,e)).x)/(2*e);
}

// One value for each corner of a square grid that closes over the 4 km
// address, drawn again for every wave. SeaState.Tide is the same function.
float Tide(float2 p, uint cells, uint wave)
{
    p = (p+8000)*(cells/4000.0);
    float2 f = floor(p), w = p-f;
    uint2 a = (uint2)f%cells, b = (a+1)%cells;
    uint4 h = uint4(a.x,b.x,a.x,b.x)*1597334677u+uint4(a.y,a.y,b.y,b.y)*3812015801u+wave*2798796415u;
    h = (h ^ (h >> 16))*0x7feb352du;
    h = (h ^ (h >> 15))*0x846ca68bu;
    float4 v = (h ^ (h >> 16))*(1.0/4294967296.0);
    w = w*w*(3-2*w);
    float2 row = lerp(v.xz,v.yw,w.x);
    return lerp(row.x,row.y,w.y);
}

// Swell that has felt the bottom. It turns to face the beach, stands up,
// breaks where it is taller than the water can carry, runs in as a bore and
// ends as a sheet that climbs the sand and slides back.
struct Surge
{
    float height;   // over the still level
    float since;    // share of a period since the last front passed
    float breaking; // how far that front had broken here
    float next;     // how far the coming one has
    float climb;    // the sheet's level at the waterline
    float wave;     // serial number of the last front at the waterline
    float last;     // and of the one that last passed here
    float beat;     // share of a period since it reached the waterline
    float reach;    // run-up of an ordinary wave
    float swash;    // rise that the sheet has carried its water up the sand
    float crest;    // the same for the one that ran out farthest up here
    float left;     // the serial number of that one
    float sway;     // metres that the passing wave has carried it inshore
    float level;    // of the water over the sea datum, even where it lies below the bed
    float front;    // metres from the waterline to the nearest front
};

float WaveSize(float2 q, float wave)
{
    return .45+.75*Tide(q,100,(uint)wave&1023u);
}

Surge ShoreWave(float2 p, float depth, float2 coast)
{
    Surge o = (Surge)0;
    float gain = saturate(3*coast.y);
    o.reach = _Surf.w*gain;
    if (coast.x > 44 || depth > 9 || depth < -3) { o.reach = 0; return o; }
    float2 q = p+_WaveOffset.zw;
    // Sections of a crest arrive early or late, so it never lands all at once.
    float arrival = _Surf.x+.9*Tide(q,50,1024)+.3*Tide(q,125,1025);
    o.wave = floor(arrival);
    o.beat = arrival-o.wave;
    o.left = o.wave;
    float phase = arrival+_Surf.y*(sqrt(.07*max(0,coast.x)+.15)-.38730);
    float wave = floor(phase);
    o.since = phase-wave;
    o.last = wave;
    float2 size = float2(WaveSize(q,wave),WaveSize(q,wave+1));
    float swell = _Surf.z*gain*clamp(pow(max(depth,.05)/3,-.25),.8,1.5);
    float limit = .72*max(depth,.001);
    float inshore = (1-smoothstep(26,44,coast.x))*(1-smoothstep(5.5,9,depth));
    float steep = smoothstep(.35,1.1,swell/limit);
    float front = lerp(.5,.09,steep);
    float rise = saturate((o.since-1+front)/front), fall = saturate(1-o.since/(1-front));
    rise *= rise*(3-2*rise);
    float back = lerp(.5-.5*cos(3.14159265*fall),fall*fall,steep);
    float body = swell*limit*rsqrt(swell*swell+limit*limit)*inshore;
    o.height = body*lerp(size.x,size.y,rise)*(max(rise,back)-.36);
    float2 broken = smoothstep(.75,1.2,swell*size/limit)*inshore*smoothstep(.02,.12,swell);
    // Over a flat shelf the depth limit alone puts every crest in full
    // foam. Taper the white water over the shoaling distance of each
    // wave, using the same minimum beach slope as the wash in SurfFoam.
    float2 reach = max(.01,swell*size)/.045;
    broken *= 1-smoothstep(.25,1.30,max(0,coast.x)/reach);
    o.breaking = broken.x;
    o.next = broken.y;
    float landed = o.wave==wave ? size.x : WaveSize(q,o.wave);
    // One place in thousands stands exactly on a beat, and pow has no zero there.
    o.crest = 1.25*o.reach*landed;
    o.swash = o.crest*sin(3.14159265*pow(max(o.beat,1e-5),.6));
    o.climb = o.swash-.25*o.reach;
    o.climb = max(-.25*o.reach,o.climb-.07*max(0,-coast.x-3));
    float shallow = 1-smoothstep(0,.2+4*o.reach,depth);
    o.height += o.climb*shallow;
    o.swash *= shallow;
    // The water below a crest runs with it and flows back in the trough.
    float run = sqrt(.07*max(0,coast.x)+.15);
    o.sway = min(1.2,9.5*body*size.x*rsqrt(max(.05,depth))*(fall-fall*fall*fall)/_Surf.y);
    o.front = coast.x-(o.since-step(.5,o.since))*run/(.035*_Surf.y);
    return o;
}

// Returns the water relative to the sea datum and the slope of the open sea in
// x and z. The slope leaves out the shore wave, which is steeper than any grid.
float3 SeaSurface(float2 p, out float depth, out Surge surge)
{
    float3 exposure = float3(1,0,0);
    float standing;
    float3 floor = SeaBed(p,standing);
    float2 coast = Coast(p);
    depth = standing-_SurfDomain.x-floor.x;
    if (standing > 0)
    {
        surge = (Surge)0;
        surge.level = standing;
        return float3(standing,0,0);
    }
    surge = ShoreWave(p,depth,coast);
    float shore = surge.height;
    surge.level = standing+shore;
    if (depth <= 0) return float3(standing+shore,0,0);
    if (depth < _SurfDomain.w)
    {
        float weight, slope;
        sincos(depth*_SurfDomain.y,weight,slope);
        exposure.yz = -floor.yz*(_SurfDomain.y*slope);
        exposure.x = weight;
    }
    float3 wave = 0;
    // Long waves need a long run of open water. A pond only raises ripples.
    float fetch = coast.y;
    [loop] for (int i = 0; i < 10; ++i)
    {
        float4 w = _Swell[i];
        float s, c;
        sincos(dot(w.xy,p) + w.z,s,c);
        wave += w.w * sqrt(saturate(fetch)) * float3(s+.24*(s*s-.5),w.xy*c*(1+.48*s));
        fetch *= 1.414214;
    }
    surge.level += wave.x*exposure.x;
    float height = max(-depth,surge.level-standing);
    return float3(standing+height, wave.yz*exposure.x+wave.x*exposure.yz);
}
float3 SeaSurface(float2 p, out float depth)
{
    Surge surge;
    return SeaSurface(p,depth,surge);
}
float3 SeaSurface(float2 p)
{
    float depth;
    return SeaSurface(p,depth);
}

// The level by itself, which runs on below the bed once a wave has left it.
float SeaLevel(float2 p)
{
    float depth;
    Surge surge;
    SeaSurface(p,depth,surge);
    return surge.level;
}

// Metres of moving water over the ground, in the sea or in a sheet that runs
// up dry sand. Negative by the height of the ground over the last sheet.
float SeaThickness(float2 p)
{
    float depth, standing;
    Surge surge;
    SeaSurface(p,depth,surge);
    SeaBed(p,standing);
    return depth+surge.level-standing;
}

// Speed of the water along east and north, and its height over the still
// level, some time ago. In water this shallow the whole column runs with
// the wave: forward below a crest and back below a trough.
float3 ShoreCurrent(float2 p, float depth, float2 coast, float2 inshore, float ago)
{
    // A front that stands here now stood this much farther out.
    float pace = sqrt(_SeaGravity*(.07*max(0,coast.x)+.15));
    Surge s = ShoreWave(p,depth,coast-float2(pace*ago,0));
    float crest = s.height-s.climb*(1-smoothstep(0,.2+4*s.reach,depth));
    float2 run = inshore*crest;
    float height = s.height, fetch = coast.y;
    float exposure = sin(clamp(depth,0,_SurfDomain.w)*_SurfDomain.y);
    [loop] for (int i=0; i<10; ++i)
    {
        float4 w = _Swell[i];
        float k = max(.001,length(w.xy));
        float rise = w.w*sqrt(saturate(fetch))*exposure*sin(dot(w.xy,p)+w.z+sqrt(_SeaGravity*k)*ago);
        run += w.xy/k*rise;
        height += rise;
        fetch *= 1.414214;
    }
    return float3(run*sqrt(_SeaGravity/max(.12,depth)),height);
}
#endif
