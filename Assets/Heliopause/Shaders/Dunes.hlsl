#ifndef HELIOPAUSE_DUNES
#define HELIOPAUSE_DUNES
// The sand seas of Ochre. This mirrors Runtime/Dunes.cs line for line, so the
// drawn ground and the ground underfoot are one surface. Adapted in part from
// PlanetDunes.cpp of OpenCitizen (https://github.com/adamkutak/openCitizen), MIT
// License, Copyright (c) 2026 OpenCitizen Contributors. See NOTICE.md.

TEXTURE2D_ARRAY(_DuneSand); // Ridges, barchans. Red is a fraction of the top.
float4 _DuneShape;          // Tops of both fields, then their means, in metres
float4 _DuneWind;           // East and north toward which the wind blows
float4 _DuneOrigin;         // Lattice cell and fraction under the ship
int _DuneSeed;
float _DuneKeen;            // Metres taken off the least width of a brink

// Rows of the lattice, and its span from the radius of Ochre.
static const float DuneRows = 3614, DuneSpan = 2607.85223, DuneEdge = 2.6, BedDepth = 15;

struct DunePoint
{
    int2 cell;
    float2 uv;
};

DunePoint DuneShift(DunePoint p, float2 metres)
{
    p.uv += metres/DuneSpan;
    return p;
}

DunePoint DuneAt(float2 arc)
{
    float2 at = _DuneOrigin.zw+arc/DuneSpan, whole = floor(at);
    DunePoint p;
    p.cell = (int2)_DuneOrigin.xy+(int2)whole;
    p.uv = at-whole;
    return p;
}

DunePoint DuneSphere(float3 p)
{
    p = p/_WorldShape[1].x+float3(0,1,0);
    float2 at = float2(asin(clamp(p.x,-1,1)),atan2(p.z,p.y))*(DuneRows/6.28318531), whole = floor(at);
    DunePoint o;
    o.cell = (int2)whole;
    o.uv = at-whole;
    return o;
}

float DuneHash(uint h)
{
    h = (h ^ (h >> 16))*0x7feb352du;
    h = (h ^ (h >> 15))*0x846ca68bu;
    return (h ^ (h >> 16))*(1.0/4294967296.0);
}

// A step past the last row comes round to the first.
int DuneTurn(int row, int scale)
{
    int around = 3614*scale;
    return row>=around/2 ? row-around : row<-around/2 ? row+around : row;
}

uint DuneCell(int2 c, int scale)
{
    c.y = DuneTurn(c.y,scale);
    return (uint)c.x*1597334677u+(uint)(c.y & (4096*scale-1))*3812015801u;
}

float DuneNoise(DunePoint p, int scale, uint salt)
{
    float2 a = p.uv*scale, f = floor(a), t = a-f;
    t = t*t*(3-2*t);
    int2 c = p.cell*scale+(int2)f;
    uint h = (uint)_DuneSeed+salt*2798796415u;
#if defined(HORIZON_COMPACT_DUNES)
    // Only rows wrap. The next column always adds the same unsigned stride,
    // even across zero. HashCell applies DuneHash to four corners at once.
    uint2 left = h+uint2(DuneCell(c,scale),DuneCell(c+int2(0,1),scale));
    float4 corners = HashCell(uint4(left,left+1597334677u));
    float2 rows = lerp(corners.xy,corners.zw,t.x);
    return lerp(rows.x,rows.y,t.y);
#else
    return lerp(lerp(DuneHash(h+DuneCell(c,scale)),DuneHash(h+DuneCell(c+int2(1,0),scale)),t.x),
        lerp(DuneHash(h+DuneCell(c+int2(0,1),scale)),DuneHash(h+DuneCell(c+int2(1,1),scale)),t.x),t.y);
#endif
}

float SandLevel(int kind, int k, float2 p)
{
    int mask = (1024 >> k)-1;
    p /= 2 << k;
    int2 c = (int2)floor(p);
    float2 a = p-c-.5;
    float2 w0 = .5*(.5-a)*(.5-a), w1 = .75-a*a, w2 = .5*(.5+a)*(.5+a);
    float3 wx = float3(w0.x,w1.x,w2.x), wy = float3(w0.y,w1.y,w2.y);
    float sum = 0;
    [unroll] for (int j=0; j<3; ++j)
    {
        int y = (c.y+j-1) & mask;
        sum += wy[j]*(wx.x*LOAD_TEXTURE2D_ARRAY_LOD(_DuneSand,int2((c.x-1) & mask,y),kind,k).r
            + wx.y*LOAD_TEXTURE2D_ARRAY_LOD(_DuneSand,int2(c.x & mask,y),kind,k).r
            + wx.z*LOAD_TEXTURE2D_ARRAY_LOD(_DuneSand,int2((c.x+1) & mask,y),kind,k).r);
    }
    return sum*_DuneShape[kind];
}

float SandHeight(int kind, float2 p, float footprint)
{
    float level = log2(max(footprint,2)*.5);
    int k = (int)level;
    if (k>=7) return _DuneShape[kind+2];
    float low = SandLevel(kind,k,p);
    [branch] if (level>k) low += (SandLevel(kind,k+1,p)-low)*(level-k);
    return low;
}

float Union(float a, float b, float blend)
{
    float h = max(0,blend-abs(a-b));
    return max(a,b)+h*h/(4*blend+1e-6);
}

// Distance from the middle of the fin in this cell, in cells.
float DuneFin(DunePoint p, int scale, uint salt, float stray, out uint id)
{
    float2 a = p.uv*scale, f = floor(a);
    id = (uint)_DuneSeed+salt*2798796415u+DuneCell(p.cell*scale+(int2)f,scale);
    a -= f+.5+stray*(float2(DuneHash(id),DuneHash(id+1))-.5);
    float s,c;
    sincos(3.1416*DuneHash(id+5),s,c);
    return length(float2(c*a.x+s*a.y,1.6*(c*a.y-s*a.x)));
}

int2 DuneNeighbour(int k)
{
#if defined(HORIZON_COMPACT_DUNES)
    return int2((uint)k%3u,(uint)k/3u)-1;
#else
    return int2(k%3-1,k/3-1);
#endif
}

float BlownSand(DunePoint p, float supply, float footprint)
{
    float2 at = p.uv+.17*(float2(DuneNoise(p,4,11),DuneNoise(p,4,13))-.5)
        +.065*(float2(DuneNoise(p,16,12),DuneNoise(p,16,14))-.5);
    int2 c = (int2)floor(at);
    float3 near[9];
    float nearest = 9;
    int k;
#if defined(HORIZON_COMPACT_DUNES)
    // Horizon inlines this search for both relief samples and distant discs.
    [loop]
#else
    [unroll]
#endif
    for (k=0; k<9; ++k)
    {
        int2 d = c+DuneNeighbour(k);
        uint id = (uint)_DuneSeed+DuneCell(p.cell+d,1);
        near[k].xy = d+.25+.5*float2(DuneHash(id),DuneHash(id+1));
        near[k].z = length(at-near[k].xy);
        nearest = min(nearest,near[k].z);
    }
    footprint = max(footprint,DuneEdge-_DuneKeen);
    float sea = smoothstep(.40,.60,supply);
    float alone = (1-smoothstep(.46,.60,supply))*smoothstep(.17,.30,supply);
    float height = 0;
    [loop] for (k=0; k<9; ++k)
    {
        float share = 1-(near[k].z-nearest)/.075;
        if (share<=0) continue;
        int2 lot = p.cell+c+DuneNeighbour(k);
        uint id = (uint)_DuneSeed+DuneCell(lot,1);
        share = min(1,1.35*share*share*(3-2*share));
        float s,t;
        sincos(.10*(DuneHash(id+2)-.5),s,t);
        float2 down = float2(t*_DuneWind.x-s*_DuneWind.y,s*_DuneWind.x+t*_DuneWind.y);
        float2 off = (p.uv-near[k].xy)*DuneSpan;
        float2 q = float2(dot(off,down),(off.y*down.x-off.x*down.y)*(DuneHash(id+3)<.5 ? -1 : 1));
        lot.y = DuneTurn(lot.y,1) & 4095;
        float bulk = 1+1.5*smoothstep(.62,.80,DuneHash((uint)_DuneSeed+7u+DuneCell(lot >> 1,1)));
        float size = (.72+.36*DuneHash(id+4))*bulk;
        q = (q+1600*float2(DuneHash(id+5),DuneHash(id+6)))/size;
        float piece = 0;
        [branch] if (sea>0)
        {
            float sunk = 17*(1-sea);
            float above = SandHeight(0,q,footprint/size)-sunk;
            piece = .5*(above+sqrt(above*above+9))-.5*(sqrt(sunk*sunk+9)-sunk);
            piece *= smoothstep(0,.3,sea);
        }
        [branch] if (alone>0) piece = max(piece,alone*SandHeight(1,q,footprint/size));
        piece *= share*size;
        height = Union(height,piece,min(1.5,2*min(height,piece)));
    }
    return height;
}

float DuneShare(float3 district, DunePoint p)
{
    float east = abs(p.cell.x+p.uv.x)*(6.28318531/DuneRows);
    return smoothstep(0,.045,district.z-max(.125,max(abs(district.x),abs(district.y))))*(1-smoothstep(.95,1.1,east));
}

float DuneMass(DunePoint p)
{
    return .58*DuneNoise(p,2,1)+.30*DuneNoise(p,4,2);
}

struct DuneMassif
{
    float mass, bar, inside, hill, dip;
    DunePoint bent;
};

DuneMassif Massif(DunePoint p, float outcrop, float footprint)
{
    DuneMassif o = (DuneMassif)0;
    o.bar = lerp(.76,.585,smoothstep(.28,.72,outcrop));
    o.bent = DuneShift(p,(float2(DuneNoise(p,4,45),DuneNoise(p,4,46))-.5)*520);
    o.mass = DuneMass(o.bent)+.12*(DuneNoise(p,8,3)-.5)-o.bar;
    float fine = 1-smoothstep(12,60,footprint);
    o.inside = o.mass+fine*(.055*(DuneNoise(p,32,4)-.5)+.032*(DuneNoise(p,64,5)-.5));
    [branch] if (o.inside>-.07)
    {
        float tall = 64+120*DuneNoise(p,1,6);
        o.hill = tall*(.36*smoothstep(0,.050,o.inside)+.30*smoothstep(.058,.102,o.inside)
            +.34*smoothstep(.110,.158,o.inside))+fine*9*smoothstep(.03,.06,o.inside)*(DuneNoise(p,16,9)-.5);
        o.dip = 18*(DuneNoise(p,2,7)-.5);
    }
    return o;
}

float ShelfEnd(int bed)
{
    uint id = (uint)_DuneSeed+(uint)bed*2798796415u;
    return (uint)(bed+300)%3==(uint)_DuneSeed%3 ? 0 : .20+.25*DuneHash(id);
}

float DuneKnobs(DunePoint p, float inside, float footprint)
{
    float height = 0, broad = smoothstep(.075,.125,inside)*(1-smoothstep(24,90,footprint));
    [branch] if (broad>0)
        height = broad*(16+44*DuneNoise(p,4,40))*smoothstep(.48,.60,.68*DuneNoise(p,16,41)+.32*DuneNoise(p,32,42));
    float thin = smoothstep(.045,.065,inside)*(1-smoothstep(5,16,footprint));
    [branch] if (thin>0)
    {
        uint id;
        float r = DuneFin(p,32,43,.4,id)/(.13+.07*DuneHash(id+2))+.7*(DuneNoise(p,128,44)-.5);
        if (DuneHash(id+4)>.90 && r<1) height += thin*(18+34*DuneHash(id+3))*(1-smoothstep(.30,1,r));
    }
    return height;
}

// Height above the datum. Cover is 1 on sand and 0 on bare rock.
float DuneHeight(DunePoint p, float level, float supply, float outcrop, float footprint, out float cover)
{
    DuneMassif stone = Massif(p,outcrop,footprint);
    float inside = stone.inside, rock = stone.hill;
    float beds = smoothstep(0,.012,inside)*(1-smoothstep(1.5,7,footprint));
    [branch] if (beds>0)
    {
        float bed = (stone.hill+stone.dip)/BedDepth, low = floor(bed);
        float ledge = ShelfEnd((int)low);
        if (ledge>0) rock += .6*beds*(smoothstep(ledge,.97,bed-low)-(bed-low))*BedDepth;
    }
    [branch] if (inside>.045) rock += DuneKnobs(p,inside,footprint);
    float talus = 20*smoothstep(-.055,.012,inside);
    rock = max(rock,talus*(1-.75*smoothstep(.015,.06,inside)))-2.5*(1-smoothstep(-.07,-.03,inside));

    float shelter = 1-smoothstep(-.085,0,stone.mass);
    float drift = .45+1.1*DuneNoise(p,16,8);
    float ahead = DuneMass(DuneShift(stone.bent,_DuneWind.xy*130))-stone.bar;
    float behind = DuneMass(DuneShift(stone.bent,_DuneWind.xy*-140))-stone.bar;
    float bank = drift*(30*smoothstep(-.11,.02,ahead)+12*smoothstep(-.06,.03,behind));
    bank *= 1-smoothstep(0,.06,inside);
    float dry = smoothstep(2.5,15,level);
    float dune = 0;
    [branch] if (shelter>0) dune = shelter*BlownSand(p,supply,footprint);
    float sand = dry*Union(bank,dune,min(4,2*min(bank,dune)));
    cover = smoothstep(-.7,.9,sand-rock);
    return level+Union(rock,sand,1.6);
}

float Headroom(float h)
{
    return h<=106 ? h : 106+44*(h-106)/max(44,h-62);
}

float DuneCeiling(float h)
{
    return h<=190 ? h : 190+50*(h-190)/max(50,h-140);
}

// Broad is the continent, bay and chain that carry the floor of the sand sea.
float Dunes(DunePoint p, float3 r, float3 s, float3 broad, float relief, float footprint, out float cover)
{
    float supply = Field(r*.00017+float3(5,41,13)), outcrop = Field(s*.00021+float3(33,8,27));
    float level = (.62*broad.x+9+22*broad.y+16*broad.z)*relief;
    return DuneCeiling(DuneHeight(p,level,supply,outcrop,footprint,cover));
}
#endif
