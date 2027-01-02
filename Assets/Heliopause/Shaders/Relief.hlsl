#ifndef HELIOPAUSE_RELIEF
#define HELIOPAUSE_RELIEF
// Vesper's landform: a baked river tree, valleys that rise from its channels,
// gullies that run down their sides and rough ground on the crests. Relief.cs
// holds the same text in C#, and RunChecks compares the two point by point.
// Ideas: stream power relief (Whipple and Tucker), terrain from a river tree
// (Genevaux 2013), slope damped noise (Quilez), slope steered gullies (clayjohn,
// Fewes, R. S. Johansen).
//
// Positions are a whole 1024 m cell and a remainder, because a float at planet
// radius is only good to 0.125 m. Every wavelength is 1024 m times a power of
// two, so lattice cells are exact on every device.
struct ReliefNode { float x, y, z, height; uint width, pack, next; };
StructuredBuffer<ReliefNode> _ReliefNodes;
StructuredBuffer<uint> _ReliefApron;
StructuredBuffer<float2> _ReliefColumns;

#define RELIEF_N 512
#define RELIEF_G 6
#define RELIEF_M 524
// A runtime revision branch produces non-finite valley heights on Metal.
#if defined(RELIEF_SPURS) || defined(RELIEF_BEDS)
static const int ReliefRevision = 2;
#else
static const int ReliefRevision = 1;
#endif
float4 _Turn; // sine and cosine of the map turn, faces a side
float ReliefRadius, ReliefCell; // of the baked planet, in metres
// Sea level stands this far above the datum of the bake. It floods the valleys.
static const float Drowned = 100;
static const float Draft = .13; // OpenOcean.Draft
static const float ValleyWidth = .30, ValleyCrest = .75, ValleyRise = .70, LeastRise = 60;
static const float RiverWidth = 3.2, Meander = .16;
static const float HillHeight = 340;

struct Place { int3 cell; float3 f; };
struct Terrain { float height, floor, flow, cut, standing; };
struct River { float level, keep, sum, edge, depth, floodplain, cutBank; int cascade; };
#ifdef RIVER_FALLS
struct RiverFalls { float4 centre, upstream; };
StructuredBuffer<RiverFalls> _RiverFalls;
#endif

float Ease(float a, float b, float x) { x = saturate((x-a)/(b-a)); return x*x*(3-2*x); }
float Keep(float px, float wave) { return 1-Ease(.22,.55,px/wave); }
uint Mix32(uint h) { h = (h^(h>>16))*0x7feb352du; h = (h^(h>>15))*0x846ca68bu; return h^(h>>16); }
float Unit(uint h) { return float(Mix32(h)>>8)*(1.0/16777216.0); }
uint Key(int3 c, uint salt) { return uint(c.x)*1597334677u+uint(c.y)*3812015801u+uint(c.z)*2798796415u+salt*0x9e3779b9u; }

Place Move(Place p, float3 d)
{
    p.f += d;
    float3 k = floor(p.f*(1.0/1024));
    p.cell += int3(k);
    p.f -= k*1024;
    return p;
}

// Lattice of wavelength 1024 m / 2^level. The salt also shifts the lattice,
// so octaves do not share their zero crossings.
void Lattice(Place p, int level, uint salt, out int3 c, out float3 f)
{
    if (level<0)
    {
        int s = -level;
        c = p.cell>>s;
        f = (float3(p.cell-c*(1<<s))+p.f*(1.0/1024))/float(1<<s);
    }
    else
    {
        int s = 1<<level;
        float3 q = p.f*(float(s)*(1.0/1024)), k = floor(q);
        c = p.cell*s+int3(k);
        f = q-k;
    }
    f += float3(float((salt*37u)&63u),float((salt*23u)&63u),float((salt*47u)&63u))*(1.0/64);
    float3 w = floor(f);
    c += int3(w);
    f -= w;
}

// One of twelve edge vectors (four repeat), as in Perlin's improved noise.
float3 Edge(uint k)
{
    float a = (k&1u)!=0u ? -1 : 1, b = (k&2u)!=0u ? -1 : 1;
    float3 e = k<12u ? float3(0,a,b) : float3(0,-1,a);
    if (k<8u) e = float3(a,0,b);
    if (k<4u || (k>>1)==6u) e = float3(a,k<4u?b:1,0);
    return e;
}

// Gradient noise, about -1 to 1. xyz is the slope per wavelength, w the value.
float4 Swell(Place p, int level, uint salt)
{
    int3 c; float3 f;
    Lattice(p,level,salt,c,f);
    float3 u = f*f*f*(f*(f*6-15)+10), du = 30*f*f*(f*(f-2)+1);
    uint k = Key(c,salt);
    float4 r = 0;
    for (uint i=0u; i<8u; i++)
    {
        uint x=i&1u, y=(i>>1)&1u, z=i>>2;
        float3 e = Edge(Mix32(k+x*1597334677u+y*3812015801u+z*2798796415u)>>28);
        float v = dot(e,f-float3(float(x),float(y),float(z)));
        float a = x!=0u?u.x:1-u.x, b = y!=0u?u.y:1-u.y, d = z!=0u?u.z:1-u.z;
        float da = x!=0u?du.x:-du.x, db = y!=0u?du.y:-du.y, dd = z!=0u?du.z:-du.z;
        r += float4(e*(a*b*d)+v*float3(da*b*d,a*db*d,a*b*dd),v*a*b*d);
    }
    return r;
}

// Three independent values from one lattice visit. Only for displacement.
float3 Drift(Place p, int level, uint salt)
{
    int3 c; float3 f;
    Lattice(p,level,salt,c,f);
    float3 u = f*f*f*(f*(f*6-15)+10), r = 0;
    uint k = Key(c,salt);
    for (uint i=0u; i<8u; i++)
    {
        uint x=i&1u, y=(i>>1)&1u, z=i>>2;
        uint h = Mix32(k+x*1597334677u+y*3812015801u+z*2798796415u);
        float3 d = f-float3(float(x),float(y),float(z));
        float w = (x!=0u?u.x:1-u.x)*(y!=0u?u.y:1-u.y)*(z!=0u?u.z:1-u.z);
        r += w*float3(dot(Edge(h>>28),d),dot(Edge((h>>24)&15u),d),dot(Edge((h>>20)&15u),d));
    }
    return r;
}

// Equal-angle cube map, face order +x -x +y -y +z -z.
int CubeFace(float3 n)
{
    float3 a = abs(n);
    return a.x>=a.y && a.x>=a.z ? (n.x>0?0:1) : a.y>=a.z ? (n.y>0?2:3) : (n.z>0?4:5);
}
float3 CubeUV(int face, float3 n) // u, v, and the length of the face axis
{
    float3 q = face<2 ? float3(n.y,n.z,abs(n.x)) : face<4 ? float3(n.x,n.z,abs(n.y)) : float3(n.x,n.y,abs(n.z));
    return float3(atan(q.x/q.z)*1.27323954,atan(q.y/q.z)*1.27323954,q.z);
}
uint NodeAt(int face, int i, int j) { return _ReliefApron[(face*RELIEF_M+j+RELIEF_G)*RELIEF_M+i+RELIEF_G]; }

struct Chart { float height, local, moist; float3 slope; };

// Column on a face: the nearest cell centre, and how far past it in cells. An
// arc tangent alone would be off by 0.1 m on the ground. The table holds the
// tangent of each centre as 11 exact bits and a rest, so the products are exact.
float Column(float guess, int ca, float fa, int cm, float fm, out int near)
{
    near = clamp(int(floor(guess+.5)),-RELIEF_G,RELIEF_N+RELIEF_G-1);
    float2 t = _ReliefColumns[near+RELIEF_G];
    float a = float(ca)*1024+fa, m = float(cm)*1024+fm;
    precise float whole = float(ca)-t.x*float(cm), part = fa-t.x*fm;
    precise float rest = whole*1024+part-t.y*m;
    return atan(rest/(m+(t.x+t.y)*a))*(RELIEF_N*.636619772);
}

// Cubic B spline of the baked map, blended across cube edges so height and
// slope are continuous everywhere. local is the 3 x 3 relief in metres.
Chart ReadChart(Place p)
{
    float3 n = normalize(float3(p.cell)*1024+p.f);
    Chart o = (Chart)0;
    float band = 6.0/RELIEF_N, sum = 0;
    float3 a = abs(n);
    float peak = max(a.x,max(a.y,a.z));
    for (int axis=0; axis<3; axis++)
    {
        float m = axis==0?a.x:axis==1?a.y:a.z, along = axis==0?n.x:axis==1?n.y:n.z;
        if (m<peak*.97) continue;
        int face = axis*2+(along>0?0:1);
        float3 q = CubeUV(face,n);
        if (max(abs(q.x),abs(q.y))>=1+band) continue;
        float w = Ease(0,1,(1+band-abs(q.x))/(2*band))*Ease(0,1,(1+band-abs(q.y))/(2*band));
        int side = along>0?1:-1, i, j;
        int cm = side*(axis==0?p.cell.x:axis==1?p.cell.y:p.cell.z);
        float fm = float(side)*(axis==0?p.f.x:axis==1?p.f.y:p.f.z);
        float s = Column((q.x+1)*.5*RELIEF_N-.5,axis==0?p.cell.y:p.cell.x,axis==0?p.f.y:p.f.x,cm,fm,i);
        float t = Column((q.y+1)*.5*RELIEF_N-.5,axis==2?p.cell.y:p.cell.z,axis==2?p.f.y:p.f.z,cm,fm,j);
        if (s<0) { s+=1; i--; }
        if (t<0) { t+=1; j--; }
        float s1 = 1-s, t1 = 1-t;
        float4 wx = float4(s1*s1*s1,3*s*s*s-6*s*s+4,-3*s*s*s+3*s*s+3*s+1,s*s*s)/6;
        float4 wy = float4(t1*t1*t1,3*t*t*t-6*t*t+4,-3*t*t*t+3*t*t+3*t+1,t*t*t)/6;
        float4 dx = float4(-s1*s1,3*s*s-4*s,-3*s*s+2*s+1,s*s)*.5;
        float4 dy = float4(-t1*t1,3*t*t-4*t,-3*t*t+2*t+1,t*t)*.5;
        float h=0, l=0, e=0, hu=0, hv=0;
        for (int b=0; b<4; b++) for (int c=0; c<4; c++)
        {
            ReliefNode k = _ReliefNodes[NodeAt(face,i-1+c,j-1+b)];
            float v = wx[c]*wy[b];
            h += v*k.height; hu += dx[c]*wy[b]*k.height; hv += wx[c]*dy[b]*k.height;
            l += v*float(k.pack&65535u)*.125; e += v*float(k.next>>24)*(1.0/255);
        }
        float A = axis==0?n.y:n.x, B = axis==2?n.y:n.z, k = RELIEF_N*.636619772/ReliefRadius;
        float ga = hu*k*m/(m*m+A*A), gb = hv*k*m/(m*m+B*B);
        float gm = -(hu*k*A/(m*m+A*A)+hv*k*B/(m*m+B*B))*(along>0?1:-1);
        o.slope += w*(axis==0?float3(gm,ga,gb):axis==1?float3(ga,gm,gb):float3(ga,gb,gm));
        o.height += w*h; o.local += w*l; o.moist += w*e; sum += w;
    }
    o.height /= sum; o.local /= sum; o.moist /= sum;
    o.slope /= sum;
    o.slope -= n*dot(o.slope,n);
    return o;
}

// Rivers. The ground is the soft minimum, over nearby channels, of the bed
// plus a valley side that rises with distance from it.
// The bend moves the sample toward the straight reach, so the river
// bulges the other way. Spread gravel on the inside and cut a short,
// high bank on the outside. Keep a low shelf beyond both banks.
void RiverMargin(float3 e, float3 wander, float d, float W, float level, float z, float px,
    inout float rim, inout float inlet, inout float clear)
{
    float edge = d - W;
    clear = min(clear, Ease(0, 5, edge));
    float span = 24 + min(96, level);
    if (edge >= span * 2) return;
    float outside = Ease(-180, 180, -dot(e, wander) / d);
    float strength = Ease(2, 14, W) * Keep(px, span);
    float shelf = Ease(0, lerp(22, 6, outside), edge) * (.35 + 1.9 * outside);
    rim = max(rim, strength * shelf * Ease(span * 2, span, edge));
    // Widen only the submerged part of a valley, tapering to zero
    // at its tidal head. The channel itself keeps its baked depth.
    float tide = Ease(Drowned, Drowned - 9, z) * Ease(Drowned - 36, Drowned - 12, z);
    inlet = max(inlet, tide * strength * Ease(span * 2, 0, edge));
}

#if defined(RELIEF_BEDS)
#include "TerrainNoise.hlsl"
#include "Country.hlsl"
float4 _BedDomain;
float _BedMean;

float4 Country(Place p, float ground, float valley)
{
    float3 v = float3(p.cell) * 1024 + p.f;
    float sn = _Turn.x, cs = _Turn.y;
    float3 site = float3(v.x, v.y * cs + v.z * sn - ReliefRadius, v.z * cs - v.y * sn);
    float3 q = site * _BedDomain.w + _BedDomain.xyz;
    float3 climate = RegionalClimate(q, _BedDomain);
    float rise = ground <= 10 ? ground : ground - valley;
    if (rise > 10) rise = 10 + (rise - 10) / 16;
    float3 zone = CountryBands(q, ground, climate, _BedMean, site.x / ReliefRadius, .50);
    float4 mix = CountryWeights(q, rise, 0, climate, true) * (1 - zone.x - zone.y);
    // Resistance, joint relief at 64 m, hummocks at 16 m, hollow depth.
    return mix.x * float4(1.18, 1.30, .23, 1.20)  // heath
         + mix.y * float4(.46, .48, .08, .85)    // meadow
         + mix.z * float4(.80, .95, .48, 1.55)   // woodland
         + mix.w * float4(.18, .34, .34, 2.65)   // marsh
         + zone.x * float4(1.04, .72, .65, 1.90)
         + zone.y * float4(1.22, .38, .04, .42);
}

float Beds(Place p, float h, float grade, float hard, float moist, float rill, inout Terrain s, float px)
{
    float keep = Keep(px, 96) * Ease(Drowned - 6, Drowned + 8, h);
    if (keep <= 0) return h;
    float4 bed = Country(p, h - Drowned, max(0, s.floor - Drowned));
    float fold = Swell(p, 2, 193u).w;
    float joint = Swell(p, 4, 194u).w * Keep(px, 48);
    float grain = Swell(p, 6, 195u).w * Keep(px, 16);
    // Half a kilometre of cut and stepped ground, then a stretch left
    // smooth enough to land, build and drive on.
    float worn = Ease(-.30, .10, Swell(p, 1, 199u).w), fine = Keep(px, 48);

    // Rain runs off in gullies some 95 m apart: a floor one can walk up,
    // steep sides and a low rim. Gullies() has already found where they run.
    float run = rill + .45 * joint + .3 * fold;
    float side = Ease(.12, .72, run);
    float gully = worn * fine * Ease(.03, .11, grade) * (1 - .6 * Ease(.7, 1.2, grade))
        * (.55 + .4 * bed.y) * lerp(.65, 1, moist) * (1 - saturate(2 * s.flow));
    h += keep * gully * (.9 * Ease(-.45, .05, run) * (1 - side) - 5.2 * side);

    // Old flood levels: a bank wherever the fold passes one of three marks,
    // with level ground above and below it.
    float mark = fold + .32 * joint;
    float bench = Ease(-.25, -.18, mark) + Ease(-.035, .035, mark) + Ease(.18, .25, mark) - 1.5;
    h += keep * fine * lerp(.55, 1, worn) * min(1, 1.2 * bed.w) * 3.4 * bench
        * (1 - .7 * Ease(.3, .7, grade)) * (1 - saturate(2 * s.flow));

    // Concentrate part of each folded 64 m rise into one face. Both
    // ramps end flat, so the residual and its slope match across beds
    // even when the next layer has a different centre and thickness.
    float strata = h + 18 * fold + 2 * joint;
    float band = floor(strata / 64);
    uint key = ((uint)(int)band) << 3;
    float level = strata - 64 * band;
    float centre = lerp(28, 36, Unit(key ^ 195u));
    // Five or more 4 m cells across the face on a uniform slope.
    // Broaden on the 8 and 16 m rings, then fade under-resolved beds.
    float span = max(lerp(10, 15, Unit(key ^ 196u)), 1.25 * px);
    float width = clamp(grade * span, 4, 24);
    float face = Ease(centre - width, centre + width, level);
    float talus = Ease(max(0, centre - width - 16), centre, level);
    float profile = lerp(face, talus, .16) - level / 64;

    // Hard country retains caps between rain cuts. Let the cuts
    // deepen through the shelves and give the river its whole floor.
    float mountain = Ease(.08, .31, grade) * (1 - saturate(2 * s.flow));
    float rock = lerp(.58, .94, hard) * saturate(.48 + .52 * bed.x);
    float cap = 64 * rock * profile;
    float incision = side * saturate(gully);
    float ledge = mountain * Keep(px * grade, 48)
        * (cap - incision * (12 + .8 * max(0, cap)));
    float slope = Ease(.025, .16, grade);
    float damp = (1 - slope) * (1 - saturate(2 * s.flow)) * Ease(.15, .75, moist);
    float hollow = damp * Ease(-.04, -.42, fold + .45 * joint);
    // Cut ground is damp and dark, and shrubs take shelter in it.
    s.cut = min(s.cut, -keep * max(.8 * side * min(1, gully), .6 * hollow));
    return h + keep * (ledge + bed.y * (.35 + hard) * joint + bed.z * grain - bed.w * hollow);
}

#endif

// Half the open water of a small channel, as Join and the pockets leave it.
float OpenWidth(float W) { return clamp(W * saturate((W - 8) * (1.0 / 22)), 12.0, 60.0); }

// A small river turns to either side about once in ten widths and swings two
// widths across (Leopold and Wolman, River Channel Patterns), so its bends grow
// with it from a to b, its open halves at both ends. Metres off the straight
// reach toward cross(up, flow), the slope of that line, and how hard it turns.
// Nothing at the baked junctions or on large rivers.
float Swing(uint t, float u, float span, float a, float b, float W, out float slope, out float turn)
{
    float wide = lerp(a, b, u);
    float grow = max(0, b / a - 1) + .01, start = 6.28318531 * Unit(t ^ 14326u);
    float x = 6.28318531 * span * log(1 + grow * u) / (20 * a * grow);
    float phase = x + start + .9 * sin(.31 * x + 2 * start);
    float ease = Ease(50, 34, W) * Ease(0, 12 * wide, min(u, 1 - u) * span);
    float size = 2.1 * wide * ease * (.8 + .2 * sin(.43 * x - start));
    turn = ease * sin(phase);
    slope = size * 6.28318531 / (20 * wide) * (1 + .279 * cos(.31 * x + 2 * start)) * cos(phase);
    return size * sin(phase);
}

// The smallest baked headwater (W = 14.7 m) carries about 9 m of
// open water across the 4 m ground lattice. Full width at 30 m.
void Join(inout River r, float d, float W, float t, float z, float px, float cutBank)
{
    float w = W * t, edge = d - w + 60 * (1 - saturate(4 * t));
    if (t <= 0 || edge >= 480) return;
    // The warp can squeeze over two channel metres into one on the ground.
    // Fade the floodplain separately, leaving the water blend unchanged.
    r.floodplain = max(r.floodplain, t * Ease(480, 160, edge) * Ease(0, 10, z - Drowned));
    if (edge >= 240) return;
    float k = exp(edge * (-1.0 / 16));
    r.cutBank += k * cutBank;
    r.level += k * z;
    r.keep += k * Keep(px, 4 * W);
    r.sum += k;
    if (d < w) r.depth = max(r.depth, t * (.06 * w + .8) * (1 - d * d / (w * w)));
}

// Nothing in the bed rises above it, and nothing beside it lies lower than the
// water for the first 32 m. The water ends 24 m past the edge, under the bank,
// so no triangle of 4 m hangs from the river down to dry land, even where the
// bend stretches the ground. Below the sea the banks sink away and the mouth
// stays open.
float Carve(River r, float h, float land, float coast)
{
    float z = r.level / r.sum, e = r.edge, over = max(0, e - 32), under = max(0, Drowned - z);
    float bank = e < 0 ? .5 * e : .6 * Ease(0, 6, e) - over * (.1 + .002 * over);
    // Where the valley falls away below a raised channel, carry the bank
    // into the low side and return to the natural slope at the Join limit.
    if (e > 32) bank = max(bank, lerp(h - z, .6, Ease(240, 32, e) * Ease(0, 10, z - Drowned)));
    float roof = e < 0 ? -r.depth : e * (.3 + .02 * e) + under * Ease(0, 10, e);
    // A low point bar opposite a steep cut bank. Use the same
    // confluence weights as the water and rejoin the terrace inland.
    if (e > 0 && e < 32)
    {
        float side = r.cutBank / r.sum;
        float bar = Ease(0, -.8, side) * Ease(24, 10, e);
        float cut = Ease(0, .85, side) * Ease(32, 12, e);
        bank = lerp(bank, .55 * Ease(0, 12, e), bar) + 2 * cut * Ease(0, 5, e);
        roof = lerp(roof, .085 * e, bar) + 2 * cut * Ease(0, 5, e);
    }
    // The chart can already be offshore while the river is above sea level.
    // Keep the full bank through the last water triangle, then blend back.
    land = lerp(coast, land, Ease(32, 240, e));
    return lerp(h, min(max(h, z + bank - 1.5 * under), z + roof), land * r.keep / r.sum);
}

void Valleys(Place p, float3 n, float px, float land, inout Chart o, inout Terrain s, inout River river, out float bank, out float hold, out float away)
{
    float3 wander = (Drift(p,-3,20u)+.5*Drift(p,-2,21u))*(1.0/1.75);
    if (px<900) wander += Drift(p,-1,22u)*(.25/1.75)*Keep(px,2048);
    wander *= ReliefCell*2.2*Meander;
    #if defined(RELIEF_BEDS)
        if (px<282) wander += Drift(p,1,23u)*(132*Keep(px,512));
    #endif
    wander -= n*dot(wander,n);
    p = Move(p,wander);
    float3 whole = float3(p.cell)*1024, m = normalize(whole+p.f);
    int face = CubeFace(m);
    float3 q = CubeUV(face,m);
    int ci = min(int((q.x+1)*.5*RELIEF_N),RELIEF_N-1), cj = min(int((q.y+1)*.5*RELIEF_N),RELIEF_N-1);
    float ta = tan(q.x*.785398163), tb = tan(q.y*.785398163), tc = 1+ta*ta+tb*tb;
    float cell = ReliefCell*min((1+ta*ta)*sqrt(1+tb*tb),(1+tb*tb)*sqrt(1+ta*ta))/tc;
    float amp = o.local, soft = 5+.085*amp, side = ValleyWidth*ReliefCell, damp = pow(max(o.moist,1e-3),.42);
    // The interfluve bounds every ridge and is all there is away from rivers.
    float low = max(o.height,0)+(LeastRise+(1.15+.75*ValleyCrest)*ValleyRise*amp)*Ease(-20,240,o.height)+2;
    float sum = 1, bed = max(o.height,0), bottom = bed, flow = 0, wetted = 0;
    away = 4;
    float rim = 0, inlet = 0, clear = 1, channelBed = 1e9;
    float3 slope = o.slope;
    for (int b=-2; b<=2; b++) for (int a=-2; a<=2; a++)
    {
        uint t = NodeAt(face,ci+a,cj+b);
        ReliefNode A = _ReliefNodes[t];
        uint down = A.next&0xffffffu;
        if (down==t) continue;
        ReliefNode B = _ReliefNodes[down];
        // Node positions are multiples of 0.125 m, so both differences are exact.
        float3 pa = float3(A.x,A.y,A.z), ab = float3(B.x,B.y,B.z)-pa, ap = (whole-pa)+p.f;
        float l2 = dot(ab,ab)+1, u = saturate(dot(ap,ab)/l2);
        float3 e = ap-ab*u;
        e -= n*dot(e,n);
        float d = sqrt(dot(e,e))+.01;
        // The window can miss a channel only beyond 1.19 cells, so its influence
        // must be gone by then.
        float reach = 1-Ease(.95,1.19,d/cell);
        if (reach<=0) continue;
        float ha = max(A.height,0), hb = max(B.height,0), v = u*u*(3-2*u), z = lerp(ha,hb,v);
        float rise = LeastRise+ValleyRise*lerp(float(A.pack>>16),float(B.pack>>16),v)*.125;
        float size = lerp(float(A.width&65535u),float(B.width&65535u),u)*(1.0/32);
        float plain = lerp(float(A.width>>16),float(B.width>>16),u*(1.6-.6*u))*(1.0/128);
        float W = RiverWidth*size, level = 1.1*W+22*plain*saturate(90/(rise+25));
        #if defined(RELIEF_BEDS)
            // Move the channel and both banks onto the bends, and return to the
            // baked valley before its sides. Square to a slanted reach the water
            // would be too narrow, so count distance across the flow.
            float cutBank = 0, turn = 0;
            float open0 = OpenWidth(RiverWidth * float(A.width & 65535u) * (1.0 / 32));
            float open1 = OpenWidth(RiverWidth * float(B.width & 65535u) * (1.0 / 32));
            float wide = lerp(open0, open1, u), full = 3.5 * wide + 24, none = full + 8 * wide;
            if (W < 50 && px < 282 && d < none)
            {
                float lengthAB = sqrt(l2), lean;
                float shift = Swing(t, u, lengthAB, open0, open1, W, lean, turn);
                float near = Ease(none, full, d) * Keep(px, 20 * wide);
                float3 across = cross(n, ab) / lengthAB;
                e -= across * (near * shift);
                e *= 1 / sqrt(1 + near * lean * lean);
                d = sqrt(dot(e, e)) + .01;
                turn *= near;
                cutBank = turn * dot(e, across) / d;
            }
            // Cut bays and leave gravel points in channel coordinates.
            // Scale to the wet width at headwaters and keep the centre fixed.
            float fraction = saturate((W - 8) / 22);
            float wetWidth = W * fraction;
            if (wetWidth > 0 && d < W + 96 && px < 72)
            {
                float margin = 22 * Swell(p, 3, 196u).w * Keep(px, 128)
                    + 6 * Swell(p, 5, 197u).w * Keep(px, 32);
                float small = Ease(50, 34, W), inside = min(d, wetWidth);
                margin = max(small, Ease(24, 40, z - Drowned)) * clamp(margin, -20.0, 20.0) * saturate(inside / lerp(56, 32, small));
                // Wide pools in the bends, narrow water on the way between them.
                margin += small * inside * (.2 - .5 * turn * turn) * Keep(px, 128);
                d += margin * Ease(96, 32, d - W);
            }
            RiverMargin(e, wander, d, W, level, z, px, rim, inlet, clear);
            Join(river, d, W, fraction, z, px, cutBank);
            #ifdef RIVER_FALLS
                if (px < 48 && d < 240 && (t & 31u) == (((t >> 5) * 2654435769u) >> 27))
                    river.cascade = int(t >> 5) + 1;
            #endif
        #endif
        float r = max(0,d-level)/side, rq = sqrt(r*r+.012), x = max(0,rq-.10954451), dx = r/rq;
        away = min(away,r);
        float root = sqrt(sqrt(x)), fall = exp(-x*root);
        float sharp = ValleyCrest*saturate(rise/420), tilt = 2.4375*ValleyWidth, steep = rise*tilt/side;
        tilt /= sqrt(1+1.1*steep*steep);
        float y = lerp(1-fall+.16*x,tilt*x,sharp), dy = lerp(1.25*root*fall+.16,tilt,sharp)*dx/side;
        float ch = saturate(1-d/W), deep = z-(.06*W+.8)*ch*(2-ch), over = max(0,d/cell-.95)*1.45;
        #if defined(RELIEF_BEDS)
            if (ch > 0) channelBed = min(channelBed, deep + 4 * (1 - ch) * (1 - ch) / ch);
        #endif
        float top = ReliefRevision == 2 ? deep+rise*y+14000*over*over*over-soft*log(reach) : z+rise*y-(.06*W+.8)*ch*(2-ch)+14000*over*over*over-soft*log(reach);
        float3 g = e*(rise*dy/d)+ab*((hb-ha)/l2*6*u*(1-u));
        float wet = saturate((size*damp-2.94)/.93)*Ease(3.6,1.15,d/W);
        float run = Ease(1,0,d/(46*size+1))*saturate(log2(size+1)*(1/5.9));
        float k;
        if (top<low) { k = exp((top-low)/soft); sum=sum*k+1; slope=slope*k+g; bed=bed*k+z; bottom=bottom*k+deep; flow=flow*k+run; wetted=wetted*k+wet; low=top; }
        else { k = exp((low-top)/soft); sum+=k; slope+=g*k; bed+=z*k; bottom+=deep*k; flow+=run*k; wetted+=wet*k; }
    }
    low -= soft*log(sum);
    #if defined(RELIEF_BEDS)
        // The soft minimum can sink below every bed where valleys overlap.
        // Restore their weighted floor before adding hills and gullies.
        low += river.floodplain * max(0, bottom / sum - low);
    #endif
    o.height = lerp(o.height,low,land);
    o.slope = lerp(o.slope,slope/sum,land);
    s.floor = lerp(s.floor,bed/sum,land);
    s.flow = saturate(flow)*land;
    // Later detail must not bury a channel, so return its own bank level
    // and how firmly it holds here.
    // Where channels of one level meet, the soft minimum sinks far below all their
    // beds, and the water would have to climb out of that pool.
    bank = ReliefRevision == 2 ? max(low,bottom/sum) : low;
    // No hill or gully may close even a brook that is too small to draw.
    hold = ReliefRevision == 2 ? max(saturate(wetted),1-Ease(0,.06,away))*land : saturate(wetted)*land;
    #if defined(RELIEF_BEDS)
        bank = min(bank, channelBed) + clear * rim * (1 - inlet);
        // Carry the drowned floor out beneath the valley sides.
        float flood = clear * inlet * land;
        bank = lerp(bank, min(bank, Drowned - 3), flood);
        hold = max(hold, flood);
    #endif
}

// Waves across the direction s, interpolated from a phase per lattice corner:
// cosine and sine of the phase here. Where the corners disagree by more than firm
// the wave fades out, or its lines would tear.
float2 Comb(Place p, int level, uint salt, float3 s, float firm)
{
    int3 c; float3 f;
    Lattice(p,level,salt,c,f);
    float3 u = f*f*(3-2*f);
    uint key = Key(c,salt);
    float cs=0, sn=0;
    for (uint i=0u; i<8u; i++)
    {
        uint x=i&1u, y=(i>>1)&1u, z=i>>2;
        float w = (x!=0u?u.x:1-u.x)*(y!=0u?u.y:1-u.y)*(z!=0u?u.z:1-u.z);
        float a = dot(f-float3(float(x),float(y),float(z)),s)*(1.35*6.28318531)
            +6.28318531*Unit(key+x*1597334677u+y*3812015801u+z*2798796415u);
        cs += w*cos(a); sn += w*sin(a);
    }
    float m = 1/max(sqrt(cs*cs+sn*sn)+1e-3,firm);
    return float2(cs*m,sn*m);
}

// Waves that run down the slope, each octave steered by the ones before it. A
// hill turns within a few hundred metres. Longer waves than that would fold
// over its crest, so it steers only the short ones.
void Gullies(Place p, float3 n, float px, float relief, float3 hill, inout float h, inout float3 g, inout float cut, inout float rill)
{
    float s0 = length(g), gate = Ease(.012,.36,s0)*(1-.25*Ease(.8,1.6,s0)), amp = 1;
    for (int o=0; o<7; o++)
    {
        float S = 2048.0/float(1<<o), wave = S*(1/1.35), keep = Keep(px,wave);
        if (keep<=0) break;
        if (o==2)
        {
            g += hill;
            s0 = length(g);
            gate = Ease(.012,.36,s0)*(1-.25*Ease(.8,1.6,s0));
        }
        float sl = length(g);
        if (sl<1e-4) continue;
        float3 s = cross(n,g)/sl;
        float2 comb = Comb(p,o-1,uint(40+o),s,.35);
        float cs = comb.x, sn = comb.y;
        if (o==4) rill = cs;
        float a = amp*wave*.105*gate*Ease(.03,.38,sl)*keep*saturate(.35+relief);
        amp *= .74;
        float v = .65*cs+.35*(1-2*sqrt(max(0,.5*(1-cs))));
        h += a*v;
        g -= s*(sn*a*(6.28318531/wave)*.8);
        cut += v*a/(wave*.115+1e-3)*.5;
    }
}

// One set of ridges, sharp along the noise's own zero line and level at the
// foot. It has two profiles, a narrow one that is the floor of its side valleys
// and a broad one that is the crest of its spurs. Both meet on the main crest, so
// the skyline stays as sharp as the rock, and both fall all the way, so every side
// valley drains. Noise does not turn round at its zero line, so the spurs
// cross the crest without a fold and lift it where two of them meet.
float Ridge(Place q, float3 up, int level, uint salt, float wide, float grain, float px, out float3 d)
{
    float4 n = Swell(q,level,salt);
    float size = 1024.0*float(1<<-level);
    grain = min(.08,4*grain); // past thirty kilometres the teeth are smaller than a pixel
    float v = sqrt(n.w*n.w+.0012+grain*grain)-.0346410, broad = sqrt(n.w*n.w+.016), skirt = wide*2.5;
    float t = saturate(1-v/wide), k = saturate(1-v/skirt);
    d = n.xyz*(-2*t*n.w/(broad*wide));
    if (ReliefRevision != 2) return t * t;
    if (k<=0) return 0;
    float low = t*t, high = k*k, spur = 0, keep = Keep(px,size*.37);
    float3 s = cross(up,n.xyz);
    float l = length(s);
    if (keep>0 && l>1e-4)
    {
        s /= l;
        keep *= Ease(.15,.6,l); // no direction to run in
        float2 c = Comb(q,level+1,salt+9u,s,.7);
        float notch = sqrt(max(0,.5*(1-c.x))+.0025)-.05;
        spur = (1-notch)*keep;
        float3 dk = n.xyz*(-2*k*n.w/(broad*skirt));
        d = lerp(d,dk,spur)-s*((high-low)*keep*c.y*(.25/(notch+.05))*(1.35*6.28318531*2));
    }
    return lerp(low,high,spur);
}

// The baked tree has one valley in six kilometres. Between its rivers stand
// steep hills with level ground at their feet, and where the sea has come in
// they are islands. Returns metres and the slope that small gullies follow.
float Hills(Place q, float3 n, float px, float relief, float open, float hard, out float3 g)
{
    // Peaks and saddles along the ridge, and vales that hold no hill at all.
    float4 swell = Swell(q,-2,62u);
    float country = Swell(q,-5,63u).w, up = saturate((swell.w+.30+.5*country)/.62), peak = up*up*(3-2*up);
    float3 da, db;
    g = 0;
    float tall = HillHeight*(1+.6*country)*(1-.8*relief)*open*Keep(px,4096);
    if (ReliefRevision == 2)
    {
        tall *= lerp(.8,1.2,hard);
        if (tall*peak<=0) return 0;
    }
    float a = Ridge(q,n,-2,60u,.24,px/4096,px,da), b = Ridge(q,n,-1,61u,.30,px/2048,px,db)*Keep(px,2048);
    float y = a+.8*b*(.35+.65*a);
    g = ((da*(1+.52*b)*(1.0/4096)+db*(.8*(.35+.65*a)/2048))*peak+swell.xyz*(y*6*up*(1-up)/(.62*4096)))*tall;
    // A longer divide crosses the local spurs. A second factor of peak
    // keeps its foothills low at the edges of the highlands. Carry both
    // slopes into the cuts, including the change in uplift along the range.
    #if defined(RELIEF_BEDS)
        float3 spineSlope;
        float spine = Ridge(q, n, -3, 64u, .22, px / 8192, px, spineSlope);
        float scale = 3.6 * tall * peak;
        g += scale * (spineSlope * (peak / 8192)
            + swell.xyz * (spine * 12 * up * (1 - up) / (.62 * 4096)));
        return tall * peak * y + scale * peak * spine;
    #else
    return tall*peak*y;
    #endif
}

#if defined(RELIEF_BEDS)
static float Divide(Place q, float height, float hard, float flow, float px, inout float3 hill)
{
    // Fractures crossing a divide wear down to saddles. Hard rock
    // retains wider shoulders on either side. Carry both slopes
    // into Gullies so the cuts follow the new faces.
    float keep = Keep(px, 192) * (1 - saturate(2 * flow));
    if (height <= 45 || keep <= 0) return height;
    float t = saturate((height - 45) / 200);
    float weight = keep * t * t * (3 - 2 * t);
    float4 joint = Swell(q, 1, 182u);
    float width = lerp(.42, .26, hard);
    float u = saturate(abs(joint.w) / width);
    float rise = lerp(140, 240, hard);
    float lift = rise * u * u * (3 - 2 * u) - 40;
    hill *= 1 + keep * lift * 6 * t * (1 - t) / 200;
    hill += joint.xyz * (weight * rise * 6 * u * (1 - u) * sign(joint.w) / (512 * width));
    return height + weight * lift;
}
#endif

// Bend the baked map, so coasts gain structure below its texels.
float3 Coastline(Place p, float px)
{
    float3 bend = 0;
    for (int i=0; i<4; i++)
    {
        float keep = Keep(px,16384.0/float(1<<i));
        if (keep<=0) break;
        bend += Drift(p,i-4,uint(30+i))*(keep*(i==0?3600:i==1?1950:i==2?1000:500));
    }
    return bend;
}

// Heights are metres above the sea, and so is the floor of the valley that
// drains this place. px is the width of ground one sample stands for.
Terrain Survey(Place p, float3 n, float px)
{
    Terrain s = (Terrain)0;
    float3 bend = Coastline(p,px);
    Chart o = ReadChart(Move(p,bend));
    float Hs = o.height, amp = o.local, land = Ease(-60,15,Hs)*(1-Ease(1150,2300,px)), bank = 0, hold = 0, away = 4;
    s.floor = max(Hs,0);
    River river = (River)0;
    river.edge = 1e6;
    if (land>0) Valleys(Move(p,bend),n,px,land,o,s,river,bank,hold,away);
    float h = o.height, relief = saturate(amp/900), sea = Ease(20,-80,Hs);
    float3 g = o.slope;
    Place q = Move(p,(Drift(p,-2,80u)+.5*Drift(p,-1,81u))*(2.0/3*720));
    float3 hill = 0;
    float rill = -1;
    // Hills keep their distance from a river and its flood plain.
    float hard = ReliefRevision == 2 ? Ease(-.34,.34,Swell(p,-3,179u).w) : .5;
    float knoll = sea<1 && px<2250 ? Hills(q,n,px,relief,(1-sea)*lerp(1,Ease(.04,.5,away),land),hard,hill) : 0;
    #if defined(RELIEF_BEDS)
        knoll = Divide(q, knoll, hard, s.flow, px, hill);
    #endif
    h += knoll;
    if (sea<1 && px<840)
    {
        float hh = h, cut = 0, k = (1-sea)*(1-.8*saturate(1.3*s.flow));
        float3 gg = g;
        Gullies(p,n,px,saturate(relief+knoll/180),hill,hh,gg,cut,rill);
        h = lerp(h,hh,k); g = lerp(g,gg,k); s.cut = cut*k;
    }
    else g += hill;
    float s1 = min(1,dot(g,g));
    relief = saturate(relief+knoll/450);
    // Rough on crests, smooth where sediment gathers.
    if (px<1140)
    {
        float a = .8*.87*(14+185*relief)*(1-.75*sea), sum = 0, crest = saturate(.25+(h-Hs+.2*amp)/(amp*.8+60));
        float ridged = .62*relief+.2;
        float3 d = 0;
        for (int i=0; i<9; i++)
        {
            float keep = Keep(px,2048.0/float(1<<i));
            if (keep<=0) break;
            float4 c = Swell(q,i-1,uint(100+i));
            float v = sqrt(c.w*c.w+.006);
            d += .62*c.xyz*lerp(1,-2.2*c.w/v,ridged);
            sum += a*keep*lerp(1,crest,i<3?.5:.9)/(1+dot(d,d)+.9*s1)*lerp(c.w,.65-2.2*v,ridged);
            a *= .5;
        }
        h += sum*(1-.85*saturate(1.4*s.flow));
    }
    if (px<3000)
        h += 95*.7*(1-relief)*(1-sea)*(1-s.flow)*Ease(0,160,Hs)*Keep(px,8192)
            *max(-.2,Swell(p,-3,140u).w);
    #if defined(RELIEF_BEDS)
        h = Beds(p, h, sqrt(s1), hard, o.moist, rill, s, px);
    #endif
    h = lerp(h,bank,hold);
    #if defined(RELIEF_BEDS)
        if (river.sum>0)
        {
            // The same exponential weights give a smooth minimum of bank
            // distances. Equal arms round the point by 16 ln(2) metres.
            // Widen in pockets along the bank without pinching the baked bed.
            river.edge = -16 * log(river.sum);
            if (river.edge < 64 && river.edge > -48)
            {
                float pocket = Ease(-.32, .42, Swell(p, 2, 203u).w);
                river.edge -= 16 * pocket * Keep(px, 256) * Ease(64, 32, river.edge) * Ease(-48, -20, river.edge);
            }
            river.depth = max(river.depth, min(2, -.12 * river.edge));
            float coast = Ease(0,.5,land);
            h = Carve(river,h,land,coast);
            if (river.edge<24) s.standing = coast * max(0,river.level/river.sum-Drowned+Draft);
        }
    #endif
    #ifdef RIVER_FALLS
    if (river.cascade != 0)
    {
        RiverFalls site = _RiverFalls[river.cascade-1];
        // Pack the existing grade into three drops. Sink the coarse
        // triangles under the projecting stone and scour the landing.
        float3 delta = (float3(p.cell)*1024 - site.centre.xyz) + p.f;
        float scale = site.centre.w;
        if (scale > 0 && dot(delta,delta) < 25600)
        {
            float3 vertical = normalize(site.centre.xyz);
            float3 north = normalize(float3(0,-vertical.z,vertical.y));
            delta += north * (dot(delta,north) * (1/length(vertical.yz)-1));
            float x = abs(dot(delta,cross(vertical,site.upstream.xyz)))/scale;
            float z = dot(delta,site.upstream.xyz)/scale;
            float blend = Ease(42,18,x)*Ease(76,20,abs(z))*Ease(48,12,px);
            float pool = site.upstream.w + Drowned;
            float stage = pool + 7*scale*Ease(-3,4,z);
            float bowl = Ease(15,5,x)*Ease(14,3,abs(z+12));
            float throat = 4 + 7*Ease(1,-10,z) + 4*Ease(3,20,z);
            float bankRise = Ease(throat-2,throat+4,x);
            float depth = 1 + 2.6f*bowl + 2*Ease(6,1,abs(z));
            float bed = stage + scale*lerp(-depth,3 + .6f*sin(x+z),bankRise);
            h = lerp(h,bed,blend);
            s.standing = lerp(s.standing,stage-Drowned+Draft,blend);
        }
    }
    #endif
    s.height = h-Drowned;
    s.floor = max(0,s.floor-Drowned);
    return s;
}
// Terraces (Tools/Relief/terraces.py)
// Perpendicular and along-stream distances in metres. A resistant
// layer makes a narrow bank above the gravel shelf on the inside bend.
float Reach(float h, float across, float stage, float depth, float shelf, float strength)
{
    float d = abs(across);
    float gravel = Ease(2, 6, d);
    float bank = Ease(6, 19, d) + 2.7 * Ease(11, 16, d) * shelf;
    float bed = stage - depth + (depth + .25) * gravel + bank;
    return lerp(h, bed, strength * Ease(44, 15, d));
}

float Bench(float x, float z)
{
    // A gently dipping lava sheet. Two scales of jointing break
    // the rim, without a second noise lattice per terrain sample.
    return sin(.039 * x + .022 * z) + .48 * sin(.084 * z - .057 * x);
}

float Bay(float x, float z, float h, float rock)
{
    // The saddle runs northeast to submerged ground at (+1100,+400).
    float axis = -100 + 510 * Ease(538, 1140, x);
    float width = 95 + 33 * Ease(500, 900, x) + 8 * rock;
    float dy = abs(z - axis);
    float shore = max(410 - x + .004 * dy * dy + 3 * rock, dy - width);
    float beach = max(-8, .078 * shore);
    h = lerp(h, min(h, beach), Ease(58, 18, shore) * Ease(1270, 1100, x));
    // Two remnants at the ends of the beach.
    float cap = min(length(float2(x - 400, z - 24)), length(float2(x - 445, z + 222)));
    return h + (8 + rock) * Ease(44, 21, cap + 4 * rock);
}

// The bed and the standing water atlas use the same two long profiles.
float2 Headwater(float x)
{
    float u = clamp(x, -350.0, 94.0);
    float stage = 20 + (94 - u) / 94 + max(0, -u) * .01079
        + max(0, -140 - u) * .07381 + max(0, -245 - u) * .13333;
    float axis = 160 - .5 * u + max(0, -140 - u) / 6 + max(0, -245 - u) * .286
        + 4 * sin(.055 * u) * Ease(18, 48, abs(u));
    return float2(stage, axis);
}

float2 Outlet(float x)
{
    float v = clamp(x, 117.0, 410.0) - 117;
    float way = 45 - .548 * v - .041 * max(0, v - 73) + .21 * max(0, v - 168)
        + 4 * sin(.085 * v) * Ease(0, 30, v);
    float level = 12.5 - .048 * v - .0046 * max(0, v - 73)
        + .0126 * max(0, v - 168) + .02 * max(0, v - 243);
    return float2(level, way);
}

float Tributary(float x, float z, float h, float rock)
{
    float2 headwaterProfile = Headwater(x);
    float stage = headwaterProfile.x, axis = headwaterProfile.y;
    float across = (z - axis) * .89;
    float reach = Ease(-384, -350, x) * Ease(132, 94, x);
    float ford = Ease(29, 9, abs(x));
    // Lift the backing ridge before cutting the bed. At the ford
    // the gravel ramps climb 45 cm over ten metres.
    float ridge = stage + 4 + 2 * rock + 3 * Ease(10, 47, across);
    h = lerp(h, max(h, ridge), reach * Ease(92, 23, abs(across)));
    h = Reach(h, across, stage, .62, saturate(.5 + .45 * rock), reach);
    h = lerp(h, stage - .2 + .06 * max(0, abs(across) - 3), ford * Ease(36, 20, abs(across)));

    // The break turns across the flow. Keep both shoulders high
    // while the channel turns south and drops onto the plunge floor.
    float lip = 106 + .13 * (x - 94) + 2 * rock;
    float wall = Ease(lip - 4, lip + 3, z);
    float span = Ease(72, 40, abs(x - 97)) * Ease(58, 31, abs(z - lip));
    float toe = 13.6 + .55 * rock;
    float face = toe + wall * (10 + 1.2 * rock);
    h = lerp(h, face, span * Ease(132, 116, z));
    // Keep the upstream bed open through the western shoulder.
    float notch = Ease(11, 2, abs(across)) * Ease(43, 60, x) * Ease(101, 94, x);
    h = min(h, lerp(h, stage - .62, notch));
    float drop = Ease(102, 110, z);
    float run = Ease(65, 83, z) * Ease(128, 112, z);
    float chute = x - 94 + 1.6 * sin(.12 * (z - 110));
    h = lerp(h, 11.9 + 7.6 * drop, run * Ease(10, 2, abs(chute)));

    // Scour below the fall. Lower the western approach into the
    // hollow so the upper bank does not hide the pool from the ramp.
    float basin = length(float2((x - 89) / 28, (z - 54) / 32));
    float bowl = 9.5 + 3 * Ease(.06, 1, basin) + 1.55 * max(0, basin - 1);
    h = lerp(h, bowl, Ease(1.83, 1.05, basin) * Ease(98, 80, z));

    // The outlet steepens over ribs then fans out at the tidal end.
    float2 outletProfile = Outlet(x);
    float level = outletProfile.x, way = outletProfile.y;
    float wet = Ease(105, 117, x) * Ease(436, 410, x);
    return Reach(h, (z - way) * .87, level, .76, saturate(.5 - .45 * rock), wet);
}

float Clearing(float h, float x, float z, float datum)
{
    float edge = max(abs(x) - 14, abs(z) - 30);
    return lerp(h, datum - .012 * x + .008 * z, Ease(28, 0, edge));
}

float Terraces(float east, float north, float px, float original, float flow)
{
    float x = east + 49972, z = north - 37708;
    float extent = max(abs(x), abs(z));
    if (extent >= 5000 || px >= 256) return original;

    // First 10 km square. Differential erosion along dipping beds
    // leaves ledges and hollows above the active floodplain.
    float rock = Bench(x, z);
    float layer = (original + 1.7 * rock + .014 * x) / 7;
    float t = layer - floor(layer);
    float cut = 5.8 * (Ease(.32, .68, t) - t);
    float weight = Ease(5000, 4500, extent) * Ease(18, 39, original) * (1 - saturate(2 * flow));
    weight *= Ease(66, 115, length(float2(x + 9, z - 374)));
    weight *= Ease(90, 170, length(float2(x + 1561, z - 2146)));
    float h = original + weight * Keep(px, 52) * (cut + 1.5 * rock);
    if (x > 330 && x < 1270) h = Bay(x, z, h, rock);
    if (extent < 600)
    {
        h = Tributary(x, z, h, rock);
        h = Clearing(h, x + 52, z, 17);
        h = Clearing(h, x + 104, z + 16, 18);
        h = Clearing(h, x + 48, z + 96, 19);
        h = Clearing(h, x, z + 104, 19);
        // Keep the surveyed home turf and the iron walk intact.
        h = lerp(h, original, Ease(39, 17, abs(x)) * Ease(58, 31, abs(z)));
        h = lerp(h, original, Ease(25, 11, length(float2(x - 23, z - 55))));
        float plot = max(abs(x - 24) - 8, abs(z + 10) - 9);
        h = lerp(h, 16.3 - .015 * (x - 24), Ease(9, 0, plot));
    }
    return lerp(original, h, Ease(256, 48, px));
}
// End terraces
#endif
