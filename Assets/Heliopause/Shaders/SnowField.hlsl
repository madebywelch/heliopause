#ifndef HELIOPAUSE_SNOW_FIELD
#define HELIOPAUSE_SNOW_FIELD
// The snow that lies on a world, each place with its own: SnowField.cs works out what
// has fallen and thawed there and writes it into maps that stand on the globe. Near
// the ship they are fine, and one map covers the whole world for the rest. Where the
// observer is only decides how finely they are read, never what they say.
#include "TerrainNoise.hlsl"
#define SNOW_RINGS 6
#define SNOW_SIDE 64
// Read with the sampler of the weather, which blends and repeats: the ground has none to spare.
TEXTURE2D_ARRAY(_SnowRings);
TEXTURE2D_ARRAY(_SnowGlobe);
float4 _SnowRing[SNOW_RINGS]; // middle in turns of longitude and latitude, half its width, way to the next moment
float _SnowArrival[SNOW_RINGS]; // share of the local map after a jump across the globe
float4 _SnowNear;             // world of the rings, the most that lies in the near ones, most water in them
float4 _SnowFar[WORLDS];      // whether the globe is known, way to the next moment

struct SnowMap
{
    float4 depth; // on ground 4 and 2 degrees colder than level open land at the sea, just as warm, 2 warmer
    float2 drift;
    float ground;
    float wet;    // water left in the ground by rain and thaw
};

// Metal's fast inverse trig can shift the finest snow map by a third of
// a cell. Fold into the first octant and rotate by pi/8 so |t| <= .415.
// The first omitted atan term is then below 2e-8 radians.
float SnowAngle(float y, float x)
{
    float a = abs(x), b = abs(y);
    float major = max(a,b), minor = min(a,b);
    if (major==0) return 0; // longitude on the polar axis
    const float slope = .41421356237; // tan(pi/8)
    float t = (minor-major*slope)/(major+minor*slope);
    float q = -t*t;
    float series = 1 + q*(1./3 + q*(1./5 + q*(1./7 + q*(1./9 + q*(1./11 + q*(1./13 + q/15))))));
    float turn = .0625 + t*series*(.5/PI);
    if (b>a) turn = .25-turn;
    if (x<0) turn = .5-turn;
    return y<0 ? -turn : turn;
}

float2 SnowTurn(float3 up)
{
    return float2(SnowAngle(up.z,up.y),SnowAngle(up.x,length(up.yz)));
}

float SnowRange(float2 turn, int k)
{
    float2 d = abs(turn-_SnowRing[k].xy);
    d.x = min(d.x,1-d.x);
    return max(d.x,d.y);
}

// Only the first two maps contribute to the dry shortcut. Beyond the full
// weight of the second map a different patch of ground may still be white.
bool SnowAbout(float2 xz)
{
    [branch] if (max(_SnowNear.y,_SnowNear.z)>.004 || _SnowNear.x!=_WorldVariant) return true;
    float3 up = ArcPoint(xz)/_SphereOrigin.w+float3(0,1,0);
    return SnowRange(SnowTurn(up),1)>=.72*_SnowRing[1].z;
}

SnowMap ReadSnow(float3 up, float world)
{
    SnowMap s = (SnowMap)0;
    float2 turn = SnowTurn(up);
    float left = 1;
    [branch] if (world==_SnowNear.x)
    {
        [loop] for (int k=0; k<SNOW_RINGS; ++k)
        {
            float m = SnowRange(turn,k);
            if (m>=_SnowRing[k].z) continue;
            float share = left*_SnowArrival[k]*(1-smoothstep(.72,1,m/_SnowRing[k].z)), way = _SnowRing[k].w;
            // A ring has 2^(15-k) cells once round the world and wraps in its picture.
            float2 uv = turn*(exp2(15-k)/SNOW_SIDE);
            s.depth += share*lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowRings,sampler_WeatherVolume,uv,k,0),
                                  SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowRings,sampler_WeatherVolume,uv,k+SNOW_RINGS,0),way);
            float4 weather = lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowRings,sampler_WeatherVolume,uv,k+2*SNOW_RINGS,0),
                                  SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowRings,sampler_WeatherVolume,uv,k+3*SNOW_RINGS,0),way);
            s.wet += share*weather.r;
            s.drift += share*((255*weather.gb-128)/127);
            s.ground += share*255*weather.a;
            left -= share;
            if (left<.004) break;
        }
    }
    s.ground /= max(.004,1-left);
    float4 far = _SnowFar[(int)world];
    [branch] if (left>=.004 && far.x>0)
    {
        float2 uv = float2(turn.x+.5,clamp(2*turn.y+.5,.5/128,1-.5/128));
        s.depth += left*far.x*lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowGlobe,sampler_WeatherVolume,uv,world,0),
                                   SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowGlobe,sampler_WeatherVolume,uv,world+4,0),far.y);
        float2 water = SAMPLE_TEXTURE2D_ARRAY_LOD(_SnowGlobe,sampler_WeatherVolume,uv,world+8,0).rg;
        s.wet += left*far.x*lerp(water.x,water.y,far.y);
    }
    s.depth *= 1.6; // SnowField.Deep
    return s;
}

// Match SnowField.Sample. The globe has no local wind history.
SnowMap SnowDrift(SnowMap s, float h, float3 normal)
{
    float strength = length(s.drift);
    float lee = clamp(6*dot(normal.xz,s.drift),-strength,strength);
    float crest = smoothstep(4,28,h-s.ground);
    float bias = lee-.85*crest*(strength-abs(lee));
    s.depth *= 1+.85*bias;
    return s;
}

float SnowDepth(SnowMap s, float warm)
{
    float x = clamp((warm+4)/2,0,3);
    float3 way = saturate(x-float3(0,1,2));
    return min(1.6,lerp(lerp(lerp(s.depth.x,s.depth.y,way.x),s.depth.z,way.y),s.depth.w,way.z));
}

// How many degrees warmer a spot is than level open ground at the sea there. Height
// cools it, a slope to the sun and dark rock warm it, woods keep it cool. The rest is
// what no map shows: hollows of cold air and warm knolls, which fray every edge.
// Match SnowField.Warmer. Normal is in east, up and north, q as in Domain.
float SnowWarmer(float3 q, float h, float3 normal, float rock, float shade, float footprint, float3 sun)
{
    float4 keep = 1-smoothstep(float4(110,32,9,2.2),float4(360,105,30,7),footprint);
    float odd = 0;
    [branch] if (keep.x>0) odd += 1.7*(Field(q*.0027)-.5)*keep.x;
    [branch] if (keep.y>0) odd += 1.5*(Field(RotateBand(q)*.0091)-.5)*keep.y;
    [branch] if (keep.z>0) odd += 1.3*(Field(q*.031)-.5)*keep.z;
    [branch] if (keep.w>0) odd += 1.1*(Field(RotateBand(q)*.12)-.5)*keep.w;
    float slope = clamp(dot(normal,sun)-sun.y,-.45,.45)*smoothstep(-.05,.25,sun.y);
    return odd+7*slope+1.3*rock-1.2*shade-.02*max(0,h);
}

float3 SnowSun(float world)
{
    float3 sun = SolarDirection(world);
    return float3(dot(sun,_SphereEast.xyz),dot(sun,cross(_SphereNorth.xyz,_SphereEast.xyz)),dot(sun,_SphereNorth.xyz));
}

// Share of the ground that snow hides, seen from where its grain is gone.
float SnowHeld(float depth, float rise, float tone)
{
    return smoothstep(.10,.75,depth*smoothstep(.45,.92,rise)*1.75+.5*(tone-.5))*saturate(depth*12);
}

#ifndef HELIOPAUSE_SNOW_TINT
#define HELIOPAUSE_SNOW_TINT
static const float3 SnowTint = float3(.65,.695,.74);
#endif
// Deep ground snow scatters more light than the thin coat on equipment.
// Leave headroom for crust variation even in the cached ground colour.
static const float3 GroundSnowTint = float3(.90,.92,.94);

float3 SnowReflectance(float tone)
{
    return GroundSnowTint*(.84+.22*tone);
}

// Old crust lets some soil colour through even where no grains are exposed.
static const float SnowOpacity = .93;
struct SnowLayer
{
    float wet, cover;
};

SnowLayer GroundSnow(SnowMap s, float warm, float rise, float tone)
{
    SnowLayer layer;
    layer.wet = s.wet;
    layer.cover = SnowHeld(SnowDepth(s,warm),rise,tone);
    return layer;
}

// Lays it over a colour of the land. Tone is any broad pattern of the country, 0 to 1:
// old crust, fresh powder and thin places are never one white.
float3 SnowOver(float3 ground, SnowLayer s, float rise, float tone)
{
    ground *= 1-.36*s.wet*smoothstep(.5,.9,rise);
    return lerp(ground,SnowReflectance(tone),SnowOpacity*s.cover);
}

float3 SnowOver(float3 ground, SnowMap s, float warm, float rise, float tone)
{
    return SnowOver(ground,GroundSnow(s,warm,rise,tone),rise,tone);
}
#endif
