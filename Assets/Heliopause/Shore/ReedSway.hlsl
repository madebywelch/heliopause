#ifndef HELIOPAUSE_REED_SWAY_INCLUDED
#define HELIOPAUSE_REED_SWAY_INCLUDED
// How a stem of Pipereed leans in the wind and in moving water. Pipereed.shader bends the
// reed with it and FaunaRig.shader whatever clings to one. Needs MarineSky.hlsl.
#include "SeaState.hlsl"
float4 _FloraUp, _FloraEast, _FloraNorth, _FloraWind, _FloraDrift;
float4 _FloraLeeMap; // ring position of the ship, rings per metre
TEXTURE2D(_FloraLee);

static const float Gravity = 1.8; // of Vesper, as Orbit.GravityAt(0)

// Speed of the water along east and north, and its height over the still
// level, some time ago. In water this shallow the whole column runs with
// the wave: forward below a crest and back below a trough.
float3 Current(float2 p, float depth, float2 coast, float2 inshore, float ago)
{
    // A front that stands here now stood this much farther out.
    float pace = sqrt(Gravity*(.07*max(0,coast.x)+.15));
    Surge s = ShoreWave(p,depth,coast-float2(pace*ago,0));
    float crest = s.height-s.climb*(1-smoothstep(0,.2+4*s.reach,depth));
    float2 run = inshore*crest;
    float height = s.height, fetch = coast.y;
    float exposure = sin(clamp(depth,0,_SurfDomain.w)*_SurfDomain.y);
    [loop] for (int i=0; i<10; ++i)
    {
        float4 w = _Swell[i];
        float k = max(.001,length(w.xy));
        float rise = w.w*sqrt(saturate(fetch))*exposure*sin(dot(w.xy,p)+w.z+sqrt(Gravity*k)*ago);
        run += w.xy/k*rise;
        height += rise;
        fetch *= 1.414214;
    }
    return float3(run*sqrt(Gravity/max(.12,depth)),height);
}

// Two octaves of the weather's own pressure field, as in Flora.shader.
float2 Pressure(float2 uv)
{
    const float cells = 48;
    float2 grid = uv*cells;
    float2 eased = floor(grid)+smoothstep(0,1,frac(grid));
    return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        float3(eased+.5,.5)/cells,0).ra - .5;
}

// The air at the foot of a stem. Each stem of a clump feels a gust a little later.
float3 ReedAir(float2 at, float phase)
{
    float2 ground = at+float2(_FloraEast.w,_FloraNorth.w);
    float2 parcel = (ground-_FloraDrift.xy)/2048;
    float bank = Pressure(parcel).x;
    float2 gust = Pressure(2*parcel+float2(.33,.61));
    float open = 1;
    if (_FloraLeeMap.z>0)
        open -= .85*SAMPLE_TEXTURE2D_LOD(_FloraLee,sampler_LinearRepeat,_FloraLeeMap.xy+_FloraLeeMap.z*at,0).r;
    float3 wind = _FloraWind.xyz*(open*.064*(1+.62*bank+.9*lerp(gust.x,gust.y,.7*phase)));
    wind *= rsqrt(1+dot(wind,wind));
    return wind;
}

// Metres that passing water pushes a stem aside at this height.
float3 ReedWater(float2 at, float depth, float held, float phase)
{
    if (depth<=.02 || depth>=3) return 0;
    float2 away = Seaward(at);
    float2 inshore = -away*rsqrt(max(1e-6,dot(away,away)));
    float3 run = Current(at,depth,Coast(at),inshore,.15*phase);
    float under = min(held,depth);
    float2 push = run.xy*rsqrt(1+dot(run.xy,run.xy));
    return (_FloraEast.xyz*push.x+_FloraNorth.xyz*push.y)*(.55*under*under*held);
}

// Where a green stem carries a point that it holds this high over its foot.
float3 ReedCarries(float3 foot, float held, float phase)
{
    float2 at = float2(dot(foot,_FloraEast.xyz),dot(foot,_FloraNorth.xyz));
    float3 bend = ReedAir(at,phase)*(.17*held*held);
    float standing, bed = SeaBed(at,standing).x;
    bend += ReedWater(at,standing-_SurfDomain.x-bed,held,phase);
    return bend-_FloraUp.xyz*(.5*dot(bend,bend)/max(.2,held));
}
#endif
