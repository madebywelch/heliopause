// The cloud forms in this file are adapted from OpenCitizen (Tools/sky/cloudform_density.hlsl and
// cloudform_weather.hlsl, https://github.com/adamkutak/openCitizen).
// Copyright (c) 2026 OpenCitizen Contributors. MIT License, full text in NOTICE.md.
#ifndef HELIOPAUSE_CLOUD_FIELD
#define HELIOPAUSE_CLOUD_FIELD
#include "CloudShadow.hlsl"
#include "CloudHeaps.hlsl"
// What stands in the air at one point. CloudMaps.compute samples the same
// fields as Squall into _CloudMap, so rain, gaps and storms are drawn where
// the forecast has them. Everything here only gives them a form.
TEXTURE2D_ARRAY(_CloudMap);  // moisture, storm, vigour, anvil or Vesper water, or negative clearance
TEXTURE3D(_CloudShape);      // heaped masses, lobes, slow noise, small lobes
TEXTURE3D(_CloudDetail);     // coarse and fine wisps, coarse and fine heads
float4 _CloudCentre;         // datum under the eye in the planet frame, world drawn or -1
float4 _CloudEast, _CloudNorth; // axes of the maps in the planet frame
float4 _CloudSpan;           // half width of each level in metres
float4 _CloudBolt[3];        // discharge in the planet frame, strength
float4 _CloudStorm[4];       // middle of each great storm in the planet frame, strength

static const float CloudThick = .034; // extinction per metre of a dense head

// Project onto the plane that touches the planet under the eye. The hemisphere
// fits, and its texels thin out towards the limb just as the view does.
float2 CloudPlane(float3 surface)
{
    float3 d = surface-_CloudCentre.xyz;
    return float2(dot(d,_CloudEast.xyz),dot(d,_CloudNorth.xyz));
}

// Keep Vesper clearance small beside water through mip generation, bilinear
// filtering and the blend between spans. Decode to metres only afterwards.
static const float VesperClearanceScale = 262144;

// Soft blurs the map by so many metres. Heads narrow as they rise.
float4 CloudMap(float3 surface, float see, float soft)
{
    float2 p = CloudPlane(surface), q = p-_CloudShift.xy;
    float reach = max(abs(p.x),abs(p.y)), away = max(abs(q.x),abs(q.y));
    // Four spans, each about six times the last. Stay inside the finest one that
    // covers the point, and pass to the next where single heaps go out of sight.
    // That distance moves with the eye and not with the maps, which follow in steps.
    float level = reach<_CloudSpan.x*.96 && see<170 ? 0 : reach<_CloudSpan.y*.96 && see<260 ? 1 : reach<_CloudSpan.z*.96 ? 2 : 3;
    float span = level<.5 ? _CloudSpan.x : level<1.5 ? _CloudSpan.y : level<2.5 ? _CloudSpan.z : _CloudSpan.w;
    float lod = clamp(log2(max(1,soft*256/span)),0,6);
    float4 map = SAMPLE_TEXTURE2D_ARRAY_LOD(_CloudMap,sampler_TrilinearClamp,p/(2*span)+.5,level,lod);
    float next = level>2.5 ? 0 : max(max(smoothstep(.64,.78,away/span),smoothstep(.85,.95,reach/span)),level<.5 ? smoothstep(85,170,see) : level<1.5 ? smoothstep(110,260,see) : 0);
    if (next>0)
    {
        float wide = level<.5 ? _CloudSpan.y : level<1.5 ? _CloudSpan.z : _CloudSpan.w;
        lod = clamp(log2(max(1,soft*256/wide)),0,6);
        map = lerp(map,SAMPLE_TEXTURE2D_ARRAY_LOD(_CloudMap,sampler_TrilinearClamp,p/(2*wide)+.5,level+1,lod),next);
    }
    if (_CloudCentre.w==0 && map.a<0) map.a *= VesperClearanceScale;
    return map;
}

// Tilt the tiles off every axis of the planet. A level slice along their own
// faces would repeat like wallpaper from orbit.
float3 CloudTilt(float3 p)
{
    return mul(float3x3(.49262,-.63650,.59346, .79261,.60971,-.00401, -.35928,.47236,.80486),p);
}

// Read a volume whose tile spans so many metres, no finer than can be seen.
float4 CloudShape(float3 p, float tile, float see)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudShape,sampler_TrilinearRepeat,CloudTilt(p/tile),clamp(log2(max(see,1)*128/tile),0,6));
}

float4 CloudDetail(float3 p, float tile, float see)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudDetail,sampler_TrilinearRepeat,CloudTilt(p/tile),clamp(log2(max(see,1)*64/tile),0,5));
}

// The same drawn out along the wind, for everything made of ice. Measure the
// flow with the wind of the planet. The one over the eye turns as it travels,
// and so far from the middle of the planet that moved the ice by kilometres.
float4 CloudFibre(float2 flow, float2 tile, float level, float see)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudShape,sampler_TrilinearRepeat,float3(flow/tile,level),clamp(log2(max(see,1)*128/tile.x),0,6));
}

// One place in the air, as every part of a cloud asks for it.
struct CloudPlace
{
    float3 surface, up, air; // datum below, zenith, the point as it drifts
    float y, see;            // height, finest size worth drawing
};

// Kilometres down the wind aloft and across it from the middle of each great
// storm. Those that are not there lie far away.
struct CloudStorms { float4 along, across, away; };

float4 StormForce() { return max(0,float4(_CloudStorm[0].w,_CloudStorm[1].w,_CloudStorm[2].w,_CloudStorm[3].w)); }
float Most(float4 v) { return max(max(v.x,v.y),max(v.z,v.w)); }
float Least(float4 v) { return min(min(v.x,v.y),min(v.z,v.w)); }

CloudStorms CloudStormsAt(float3 surface)
{
    float3 side = cross(cross(_CloudNorth.xyz,_CloudEast.xyz),_CloudLee.xyz);
    CloudStorms s;
    [unroll] for (int i=0;i<4;i++)
    {
        float3 d = surface-_CloudStorm[i].xyz;
        bool there = _CloudStorm[i].w>0;
        s.along[i] = there ? dot(d,_CloudLee.xyz)*.001 : 900;
        s.across[i] = there ? dot(d,side)*.001 : 900;
    }
    s.away = sqrt(s.along*s.along+s.across*s.across);
    return s;
}

// The one storm that a place belongs to, for its tower, its rain and its shelf: where
// it stands from the middle, and its strength. The place next to it may belong to
// another, half way between the two. Whatever reaches as far as that has to ask all
// of them, or it ends there in a dead straight cut that shows from high up.
float3 CloudStormAt(CloudStorms s, out float other)
{
    // One that has only begun to form takes little room from those that stand.
    float4 force = StormForce(), claim = s.away-12*force;
    float best = Least(claim);
    int i = claim.x==best ? 0 : claim.y==best ? 1 : claim.z==best ? 2 : 3;
    other = Least(s.away+900*float4(i==0,i==1,i==2,i==3));
    return float3(s.along[i],s.across[i],force[i]);
}

// The wind turns with height, so a storm leans and spreads off to one side.
static const float2 StormShear = float2(.76,.65);
static const float AnvilBase = 10900;

float StormClimb(float y) { return saturate((y-1100)/(AnvilBase-1100)); }

// Kilometres from the skin of a great storm, negative inside. One tower leads,
// broad at its foot and slimmer above, until its head spreads under the ice.
// Younger ones stand in a line on its flank, each lower than the last.
float StormTrunk(float2 at, float climb)
{
    float2 stand = at-StormShear*(10*climb*sqrt(climb));
    float trunk = length(stand)-lerp(9.2,6.6+.8*climb,smoothstep(.09,.37,climb))-5*smoothstep(.60,1,climb);
    float3 reach = float3(.74,.50,.30);
    float3 young = float3(length(stand-float2(-3.6,-8.4)),length(stand-float2(-6.2,-14)),length(stand-float2(-8.6,-19)))
                 - float3(3.7,2.9,2.1)*sqrt(saturate(1-climb/reach))+30*max(0,climb-reach);
    return min(trunk,min(young.x,min(young.y,young.z)));
}

// How far from the middle of its plate of ice, which trails off downwind, for
// all the great storms at once, and the densest ice over a place.
// Plates run into one another without a seam.
float4 StormPlates(CloudStorms s)
{
    float4 a = (s.along*StormShear.x+s.across*StormShear.y-22)/1.5, b = (s.across*StormShear.x-s.along*StormShear.y)/.95;
    return sqrt(a*a+b*b);
}

float StormIce(CloudStorms s, float2 rim, float ragged)
{
    float4 plate = StormForce()*smoothstep(rim.x,rim.y,StormPlates(s)+ragged);
    plate *= plate;
    return min(1,sqrt(sqrt(dot(plate,plate))));
}

float StormIce(float3 surface, float2 rim, float ragged) { return StormIce(CloudStormsAt(surface),rim,ragged); }

// What the map and the slow noise say about a point's column.
struct CloudColumn
{
    float cover, storm, rain, anvil;
    float moist;             // what fills the heads, rising well past full cover
    float dry, arid, trunk;  // metres to the next tall cloud, to any at all, and to a great storm
    float lid, scraps;       // heights no head around passes, tall or low
    float base, depth;       // condensation level and height of the heads
    float deep, sheet, full; // tower, layered deck, how closely it may fill
    float great, melt;       // inside a great storm, and where it feeds its ice
    float fray, tail;        // how ragged the rim of a low heap is, and Heap.tail
    float3 place;            // CloudStormAt
    CloudStorms storms;
    float4 broad, shape;     // swells of ten kilometres, heads of one to three
};

// Towers are built of heads as large as a fair weather cloud, and those of
// heads a third their size.
float4 CloudHeads(float3 air, float y, float deep, float see, float4 broad)
{
    // From far above no single heap can be told apart. Keep the larger pattern.
    deep = max(.86*smoothstep(.1,.6,deep),smoothstep(70,260,see));
    air -= _CloudLee.xyz*(y*.28);
    float4 shape = 0;
    if (deep>0)
    {
        shape = CloudShape(air,11800,see);
        // One tile after the other would show as a weave from above. Every few
        // kilometres another one of its own size and tilt takes over.
        float other = smoothstep(.40,.60,broad.a)*smoothstep(60,170,see);
        if (other>0) shape = lerp(shape,CloudShape(air.zxy+(broad.gbr-.5)*5200,16700,see),other);
        shape *= deep;
    }
    if (deep<1) shape += (1-deep)*CloudShape(air,4300,see);
    // From orbit heaps run together into fields that thicken and thin.
    return lerp(shape,broad,.85*smoothstep(110,300,see));
}

// Heights that no head in such weather passes, but for a great storm.
// Where the map is dry only scraps stand, to little more than a third of it.
float2 CloudLid(float base, float storm, float vigour, float humidity)
{
    float heap = 860+(710+970*humidity)*min(1,storm+.12);
    return base+130+float2(1.83*heap+9000*vigour,.66*heap);
}

// Metres of empty air along a sightline that climbs so steeply, told from the
// map alone, or nothing. What the noise may add to every outline is left out.
float CloudGap(CloudPlace p, float humidity, float rise)
{
    float down = max(0,-rise)+.06, climb = max(0,rise)+.06;
    float4 map = CloudMap(p.surface,p.see,0);
    float base = 2040-660*humidity+BankLift(_CloudCentre.w)-845*map.g;
    float2 lid = CloudLid(base,map.g,map.b,humidity);
    // The map knows how far off the next tall cloud is. Aloft the outline strays.
    float bank = p.y>lid.y || p.y<base-300 ? max(0,-map.a-700-1000*smoothstep(1200,3400,p.y)) : 0;
    if (p.y>lid.x && map.a<=0) bank = max(bank,min((p.y-lid.x)/down,2600));
    if (p.y<base-300 && map.r<.40) bank = max(bank,min((base-300-p.y)/climb,map.g<.17 ? 4000 : 900));
    if (bank<=0) return 0;
    CloudStorms storms = CloudStormsAt(p.surface);
    if (Least(storms.away)>200) return bank;
    float wide = Least(StormPlates(storms));
    if (wide>120) return bank;
    float gap = max(0,(wide-41)*930);
    if (p.y>AnvilBase+2700) gap = max(gap,(p.y-AnvilBase-2700)/down);
    if (p.y<AnvilBase-3100)
    {
        float other;
        float3 storm = CloudStormAt(storms,other);
        float trunk = (min(StormTrunk(storm.xy,StormClimb(p.y)),other-25)-3.4)*600;
        if (p.y<2700) trunk = min(trunk,(Least(storms.away)-15.5)*900);
        gap = max(gap,min(trunk,(AnvilBase-3100-p.y)/climb));
    }
    return min(bank,gap);
}

CloudColumn CloudColumnAt(CloudPlace p, float humidity)
{
    CloudColumn c;
    c.broad = CloudShape(p.air.yzx,41300,p.see*lerp(1,3.5,smoothstep(110,300,p.see)));
    float other;
    c.storms = CloudStormsAt(p.surface);
    c.place = CloudStormAt(c.storms,other);
    float fair = 2040-660*humidity+BankLift(_CloudCentre.w), fall = max(0,fair-1100-p.y);
    // Wind is faster aloft, so everything leans. Above the foot the outline
    // is stirred as well: no wall stands straight up, and heads roll out over
    // gaps. Rain left its cloud upwind and the base stays where the forecast
    // has it.
    float above = max(0,p.y-BankLift(_CloudCentre.w));
    float aloft = saturate(above/CloudRoof), loft = smoothstep(1200,3400,above);
    float3 stray = _CloudLee.xyz*(fall*.55-5200*aloft*sqrt(aloft))+(c.broad.gbr-.5)*(5200*loft)
                 + (CloudShape(p.air,7900,max(p.see,220)).gbr-.5)*(700+1500*smoothstep(fair,fair+1500,p.y));
    float4 map = CloudMap(p.surface+stray,p.see,700*smoothstep(fair-400,fair+2200,p.y));
    c.great = c.melt = c.fray = c.tail = 0;
    c.trunk = 1e5;
    // Air sinks round every storm, so what stands beside one stays low.
    float core = 0, calm = Most(StormForce()*smoothstep(62,34,c.storms.away));
    if (Least(c.storms.away)<70)
    {
        float4 warp = CloudShape(p.air-p.up*(p.y*.75),29000,p.see);
        float climb = StormClimb(p.y), ragged = (warp.r-.5)*6+(warp.g-.5)*4;
        // The young towers of a storm stand up to thirty kilometres from its middle,
        // past half the way to the next storm. Asking only the nearest one cut them
        // off there in a straight wall from foot to crown.
        float trunk = 1e5;
        [loop] for (int i=0;i<4;i++)
        {
            [branch] if (_CloudStorm[i].w<=0 || c.storms.away[i]>=70) continue;
            float skin = StormTrunk(float2(c.storms.along[i],c.storms.across[i]),climb)+ragged;
            trunk = min(trunk,skin);
            c.great = max(c.great,_CloudStorm[i].w*smoothstep(2.7,-2.7,skin));
        }
        c.trunk = (trunk-2.7)*600;
        // Near the ice it dissolves outwards into the plate that it feeds.
        c.melt = Most(StormForce()*smoothstep(70,50,c.storms.away))*max(smoothstep(.78,.95,climb),max(smoothstep(.55,.86,climb)*smoothstep(-5,4,trunk),
                               .75*smoothstep(.30,.47,climb)*smoothstep(-.4,1.9,trunk)));
        calm *= smoothstep(1,5,trunk);
        // Rain trails behind its cloud, frays the further it falls, and its
        // rim dries up on the way.
        float km = fall*.001;
        core = length(c.place.xy-float2(-1,1)+float2(.95,-.85)*km)+(warp.b-.5)*5+.7*km;
        if (km>0) core += smoothstep(0,.5,km)*((CloudShape(p.air+_CloudLee.xyz*fall,7300,p.see).r-.5)*5.5
                                              +(CloudShape(p.air+_CloudLee.xyz*fall,2300,p.see).g-.5)*2.6);
        core = c.place.z*smoothstep(8.8,3.4,core);
    }
    c.cover = lerp(smoothstep(.36,.66,map.r),.95,c.great);
    c.moist = lerp(saturate((map.r-.345)*2.9),1,c.great);
    c.storm = map.g;
    c.dry = max(0,-map.a);
    // Moisture rises no faster than this towards the next scrap.
    c.arid = c.great>0 ? 0 : 3000*max(0,.36-map.r);
    c.deep = max(map.b*(1-calm),c.great);
    // Between its shafts a storm only drizzles.
    c.rain = max(smoothstep(.45,.95,c.moist)*smoothstep(.20,.80,c.storm)*(1-.62*calm),core);
    if (_CloudCentre.w==0)
    {
        // The shower belongs to the low head directly overhead, not
        // the leaning upper deck or the centre of a regional storm.
        c.rain = p.y<HeapFoot+250 ? max(0,CloudMap(p.surface,p.see,0).a) : 0;
    }
    c.sheet = smoothstep(.55,.88,c.cover)*smoothstep(.16,.40,c.storm)*(1-c.deep)*.6;
    // A cloud is tallest over its middle, and every tower stops at its own height.
    float heave = saturate((c.broad.r-.22)*1.9);
    float heap = (860+(710+970*humidity)*c.storm)*(.10+1.15*c.moist)*(.72+.5*heave)*(1-.5*calm);
    float tower = 10900*lerp(.30+.62*heave,1.04+.20*(c.broad.g-.5),c.great);
    c.depth = lerp(heap,tower,smoothstep(.05,.80,c.deep));
    c.base = fair-845*c.storm+(c.broad.b-.5)*260;
    float2 lid = CloudLid(c.base,c.storm,map.b,humidity);
    c.lid = lid.x; c.scraps = lid.y;
    // Heads flatten against the warm air above instead of being cut off by it.
    float room = CloudRoof-600-c.base, rise = c.depth/room;
    c.depth = rise<.6 ? c.depth : room*(1-.4*exp(-(rise-.6)/.4));
    c.full = lerp(lerp(.82,.92,c.deep),.97,c.sheet);
    // Most of a sightline runs through empty air, which needs no heads.
    c.shape = 0;
    [branch] if (c.cover>=.01 && p.y>c.base && p.y<c.base+1.2*c.depth) c.shape = CloudHeads(p.air,p.y,c.deep,p.see,c.broad);
    c.anvil = _CloudCentre.w==0 ? 0 : max(0,map.a);
    [branch] if (Least(c.storms.away)<100) c.anvil = max(c.anvil,StormIce(c.storms,float2(35,9),(c.broad.r-.5)*17));
    return c;
}

// How far a point lies inside the great heads, negative outside. The noise
// always has its say, so a storm is made of heads and not of a slab.
float CloudMass(CloudColumn c, float4 shape, float y, out float hn)
{
    hn = (y-c.base)/c.depth;
    if (hn<=0 || hn>=1.2 || c.cover<.01) return -1;
    // Higher up only the big heads count: no crumbs float over the tops.
    float crown = smoothstep(.45,1,hn);
    float lumps = dot(shape.rga,lerp(float3(.56,.29,.15),float3(.74,.18,.08),crown));
    lumps = saturate((lumps-.20)/.58);
    lumps = lerp(lumps,.40+.60*lumps,c.sheet);
    // Where the forecast has rain the cloud above it may not open.
    float wet = smoothstep(.55,.72,c.cover)*smoothstep(.18,.40,c.storm)*(1-smoothstep(.35,.8,hn));
    lumps = lerp(lumps,.42+.58*lumps,wet);
    float heads = 1-.84*smoothstep(.15,1.10,hn)-.42*smoothstep(.95,1.17,hn);
    float towers = 1-lerp(.70,.46,c.great)*smoothstep(.04,1,hn)-1.1*smoothstep(1,1.14,hn);
    float deck = 1-smoothstep(.62,1.05,hn);
    float head = lerp(lerp(heads,towers,c.deep),deck,.7*c.sheet);
    float fill = saturate(min(c.moist*1.2,c.full)+(c.broad.g-.5)*.30*c.moist)*head;
    // Where a tower feeds its ice it melts away whole and leaves no crumbs.
    float mass = lumps-(1-fill)-.55*c.melt;
    // A lobe only stands where the broad mass below it does. Alone in the sky
    // the peaks of the finer noise looked like balloons.
    float parent = saturate((shape.r-.20)/.58)-(1-fill);
    // In dry air only the peak of a peak was left, a hard white ball by itself.
    mass -= .16*(1-smoothstep(.06,.34,c.moist))*(1-max(c.deep,c.great));
    return min(mass,lerp(parent*2.2+.16,1,max(c.deep,c.sheet)));
}

// From where each tower feeds its ice.
float4 CrownAway(CloudStorms s)
{
    float4 a = s.along-7.6, b = s.across-6.5;
    return sqrt(a*a+b*b);
}

// The heights that hold the ice of a storm, whatever the noise makes of it.
float2 AnvilSpan(CloudColumn c)
{
    float4 force = StormForce(), near = CrownAway(c.storms);
    return AnvilBase+float2(350-1900*c.anvil-1700*Most(force*smoothstep(18,4,near)),2000+700*Most(force*smoothstep(11,2,near)));
}

// The ice that spreads from the heads of a storm under the warm air above:
// smooth and thick over the towers, drawn into fibres at its rim, hung with
// soft pouches underneath.
float CloudAnvil(CloudColumn c, CloudPlace p, bool fine)
{
    float off = p.y-AnvilBase;
    float2 span = AnvilSpan(c);
    if (c.anvil<.01 || p.y<span.x || p.y>span.y) return 0;
    float3 side = cross(p.up,_CloudTrade.xyz);
    float2 bow = (c.broad.gb-.5)*float2(4200,16000);
    float2 flow = float2(dot(p.air,side),dot(p.air,_CloudTrade.xyz));
    float4 comb = CloudFibre(flow+bow,float2(15000,90000),.4,p.see);
    float4 pouch = CloudShape(p.air,13000,p.see);
    float fibre = comb.r;
    if (fine) fibre = .6*comb.r+.4*CloudFibre(flow+bow*.6,float2(5200,38000),.7,p.see).r;
    // Heads that still boil up under the ice lift it into domes a few kilometres
    // wide. The way of the light asks for them too, or no dome would shade the next.
    float4 heap = CloudShape(p.air,7100,p.see);
    float dome = .55*pouch.r+.45*heap.r-.47;
    // The rim is torn along the wind. Torn by the domes it fell apart into dots.
    float sheet = saturate(c.anvil*1.25-.12+((fibre-.52)*3.6+dome*.6)*lerp(1,.2,c.anvil));
    float4 force = StormForce(), near = CrownAway(c.storms)+(pouch.b-.5)*7;
    // The plate sinks on its way out. Where two meet each has its share in the height.
    float4 owned = force*smoothstep(38,14,StormPlates(c.storms));
    float sunk = dot(owned*force,smoothstep(10,50,near))/(dot(owned,1)+.05);
    float top = 620+(2300+500*c.rain)*dome*sheet+420*(fibre-.5)
              + (c.broad.r-.5)*2600*smoothstep(90,400,p.see)
              + 1150*Most(force*smoothstep(7.5,.5,near))-750*sunk;
    float foot = 350-(1300*c.anvil+500*(pouch.g-.5)*c.anvil)*sheet-1700*Most(force*smoothstep(15,4,near));
    if (fine) foot -= 520*c.anvil*(CloudShape(p.air,4100,p.see).g-.5);
    float within = saturate((top-off)/220)*saturate((off-foot)/lerp(900,300,c.anvil));
    return lerp(.0042,.0016,smoothstep(150,420,p.see))*sheet*sheet*sheet*within;
}

// The shelf a storm pushes along before its rain, lowest and foremost at its
// lip, stepped in tiers and ragged underneath. Its density and how much of the
// sky its front sees.
float2 CloudShelf(CloudColumn c, CloudPlace p)
{
    float up = p.y-c.base;
    float2 at = c.place.xy-float2(-1,1);
    if (c.place.z<=0 || abs(up)>1250 || dot(at,at)>290) return 0;
    float ahead = length(at)+(c.broad.b-.5)*2.4;
    float arm = c.place.z*smoothstep(-.30,.62,(at.x+(c.broad.g-.5)*9)/max(.5,ahead))*smoothstep(14.5,13,ahead)*smoothstep(3.2,7,ahead);
    if (arm<.01) return 0;
    float4 wide = CloudShape(p.air,17000,p.see), torn = CloudShape(p.air,5200,p.see), shred = CloudDetail(p.air,1500,p.see);
    float tier = up+(torn.b-.5)*230+(wide.r-.5)*1100;
    tier = tier/760+.35*sin(tier/390+7*wide.g);
    float ledge = smoothstep(.22,.50,.6*wide.b+.4*torn.a), rise = frac(tier);
    float tread = lerp(.5,abs(rise*2-1),ledge), lift = saturate((up+950)/1700), whole = smoothstep(0,.85,arm);
    float edge = ahead+2.6*(1-whole)+2.3*lift+lerp(.1,1.3,smoothstep(.35,.65,wide.a))*tread*tread
               + (wide.r-.5)*1.6+(torn.r-.5)*1.2+(shred.r-.5)*.6;
    float foot = -930*smoothstep(4.5,11,ahead)+1700*(1-whole)+(torn.g-.5)*760+(wide.g-.5)*500+(shred.g-.5)*240;
    float fill = smoothstep(12.6,12.1,edge)*smoothstep(foot,foot+190,up)*smoothstep(1100,500,up)*smoothstep(0,.12,arm);
    // Towards its ends it breaks up into rags.
    fill *= smoothstep(.10,.34,whole+(wide.a-.5)*.9+(torn.g-.5)*.6);
    float open = lerp(.20,1.25,smoothstep(9.6,12.4,edge))*(.80+.40*torn.g)
               * lerp(1,lerp(.62,1.18,smoothstep(.10,.85,rise)),ledge)*lerp(.7,1.15,lift);
    return float2(CloudThick*.6*fill,open);
}

// Ice far above the weather, combed out along the wind. It carries no rain
// and casts no shade, so the forecast does not mention it. The sheet is far
// thinner than a stride: meet it once and return its depth straight through.
static const float CirrusBase = 9300;
float CloudCirrus(float3 surface, float3 air, float see, float3 up)
{
    // The plate of a storm lies in the same air and hides it.
    float open = (1-.8*smoothstep(.3,.7,CloudMap(surface,see,0).g))*(1-StormIce(surface,float2(46,30),0));
    if (open<=0) return 0;
    float4 jet = CloudShape(air,173000,2700);
    float4 eddy = CloudShape(air,47000,see), puff = CloudShape(air,7000,see);
    float patch = saturate((.55*jet.r+.45*eddy.r-.45)*3.4);
    if (patch<=0) return 0;
    float3 side = cross(up,_CloudTrade.xyz);
    float2 flow = float2(dot(air,side),dot(air,_CloudTrade.xyz));
    // Bend the threads less than a third of the way in which the bend itself turns.
    // Bent by 19 km over a noise 58 km wide they folded over one another and ran
    // round its hills like the lines of a chart: rings, ripples and combs.
    flow += float2((jet.b-.5)*7000+(eddy.b-.5)*1100,(jet.b-.5)*4000);
    // Two winds aloft comb it, each in places of its own. Crossed in one place
    // they looked woven.
    float other = smoothstep(.44,.56,jet.a+.3*(eddy.a-.5)), strands = 0;
    [unroll] for (int i=0;i<2;i++)
    {
        float share = i==0 ? 1-other : other;
        if (share<=0) continue;
        float2 q = i==0 ? flow : float2(.878*flow.x-.479*flow.y,.878*flow.y+.479*flow.x);
        // A broken veil of tufts that frays into threads and dries up behind each.
        // The threads only shade it: left to stand alone, or run on without a
        // break, they looked like strokes of a brush, worst of all in a low sun.
        // Three to four times as long as wide and no more. Drawn out twenty times, a
        // tile 430 m wide came back every few degrees as the teeth of a comb.
        float4 comb = CloudFibre(q,float2(15000,46000),.31+.3*i,see);
        float trail = frac(q.y/17000+1.2*comb.b+eddy.b);
        float4 hair = CloudFibre(q,float2(5300,19000),.77-.3*i,see);
        float4 thread = CloudFibre(q+(hair.gb-.5)*float2(300,900),float2(2300,7900),.13+.4*i,1.2*see);
        float veil = smoothstep(.36,.80,.34*comb.r+.16*hair.r+.16*eddy.a+.34*puff.r);
        float fray = .55+.95*smoothstep(.20,.90,.45*hair.g+.30*thread.r+.25*thread.a);
        strands += share*veil*fray*(.6+.88*smoothstep(0,.4,trail)*(1-trail));
    }
    return .24*open*patch*strands;
}

// A local shower can stand out in broken sky. Leave continuous storm
// fronts to their wider curtains. Match Squall.FrontReading.
float LocalShower(float storm) { return 1-smoothstep(.72,.96,storm); }

// Rain hangs under the cloud in curtains: shafts a kilometre or two apart, each
// denser in its middle, with finer strands within.
float CloudRain(CloudColumn c, CloudPlace p)
{
    if (_CloudCentre.w==0) c.base = HeapFoot;
    float fall = max(0,c.base-p.y);
    if (c.rain<.02 || p.y>c.base+250) return 0;
    float3 post = p.air+_CloudLee.xyz*(fall*.55);
    // Drawn out along the fall: a strand is many times longer than wide.
    post -= p.up*(dot(post,p.up)*.86);
    float4 veil = CloudShape(post,9300,max(p.see,145)), shaft = CloudShape(post,17500,p.see);
    float4 strand = CloudDetail(post,2600,p.see);
    float curtain = .16+1.9*smoothstep(.36,.72,.7*shaft.r+.3*veil.r);
    float amount = c.rain*sqrt(c.rain);
    if (_CloudCentre.w==0)
    {
        // Let light rain show through at the edges. Keep the wet centre
        // continuous even in a trough of the broad curtain noise.
        float local = LocalShower(c.storm);
        float core = smoothstep(.14,.54,c.rain);
        amount *= lerp(1,.24+1.65*core,local);
        curtain = lerp(curtain,.92+.38*curtain,local*core);
    }
    return .00105*amount*curtain*(.45+1.1*strand.r*veil.g+.25*veil.b)*(1-.45*saturate(fall/1700))
         * smoothstep(c.base+250,c.base,p.y);
}

struct CloudPoint
{
    float extinction, sky, albedo;
    float relief; // light that finds its way between the small heads
    float clear;  // metres of empty air at least
};

// Metres at least to the cloud from a point outside. Its foot is level, but over
// a low scrap the wall of a tall head can stand close by.
float CloudAway(CloudColumn c, float mass, float hn, float y, float reach)
{
    // Far off a missed scrap is smaller than a pixel. Near by the search turns
    // back once it lands inside, so the metres may be generous.
    float slope = lerp(220,800,c.deep)+.02*reach;
    // The way to the next cover is bent as much as the outline is.
    float away = max(y-c.lid,max(y>c.scraps || hn<=0 ? .5*c.dry : 0,hn<=0 ? -hn*c.depth : hn>=1.2 ? min((hn-1.2)*c.depth,slope) : max(0,-mass-.12)*slope));
    return min(max(away,c.arid),max(slope,c.trunk));
}

// How deep the wind may tear the rim of a low heap so far inside its outline. Dry air
// eats the lee side first and leaves the middle whole: Heymsfield, Johnson and Dye 1978,
// Observations of moist adiabatic ascent in northeast Colorado cumulus congestus clouds.
float HeapFray(CloudColumn c, float mass)
{
    return c.fray*lerp(.45,1.05,smoothstep(-.35,.85,c.tail))*smoothstep(1,.15,mass);
}

// The same for the light, which reads no threads: what they take on the whole.
float HeapTorn(CloudColumn c, float mass) { return mass-.45*HeapFray(c,mass); }

// Long rolls across the trade wind. Carve upwards only, so the empty-air
// bounds still hold. Keep the lower rolls inside the 250 m overlap with rain.
// The eye and both lengths of the sun trace see the same hollows.
float CloudRolls(CloudColumn c, CloudPlace p)
{
    float rise = p.y-c.base;
    float heavy = smoothstep(.64,.92,c.cover)*smoothstep(.18,.55,max(c.storm,c.deep));
    if (_CloudCentre.w!=0 || heavy<=0 || rise>=610 || p.see>=462) return 1;
    float3 layer = p.air-p.up*p.y;
    float bend = CloudShape(layer,19500,max(180,p.see)).b-.5;
    float scale = c.base==HeapFoot ? 760 : 2100;
    float phase = (dot(layer,_CloudTrade.xyz)+1150*bend)*(6.2831853/scale);
    float hollow = .5+.5*cos(phase);
    float lift = min(.32*c.depth,scale*.29)*hollow*hollow;
    lift *= heavy*(1-smoothstep(.08,.22,p.see/scale));
    return smoothstep(lift-min(125,scale*.10),lift,rise);
}

// The skin of a cloud, for a point so far inside its outline and so high up in it.
CloudPoint CloudSkin(CloudColumn c, CloudPlace p, float mass, float hn, float clear)
{
    CloudPoint o;
    float4 shape = c.shape;
    float3 air = p.air;
    float see = p.see;
    // Draw the noise out along the wind behind the middle of a heap. Measured from
    // that middle, so the stretch stays as small as the heap. Nought elsewhere.
    air -= _CloudTrade.xyz*(.55*smoothstep(-.2,.6,c.tail)*c.tail*c.depth);
    o.extinction = 0; o.sky = o.albedo = o.relief = 1;
    o.clear = clear;
    float lod = clamp(log2(max(see,1)/92),0,6);
    float blur = .20*smoothstep(1,4,lod)+.22*smoothstep(110,300,see);
    if (hn>0 && hn<1.2 && mass>-blur-.12)
    {
        // Great heads push the outline in and out over the whole cloud. Then
        // the noise eats into the depth below it, so it carves the skin and
        // leaves the core: coarse curdled heads where the air rises, torn
        // wisps underneath and wherever the cloud is thin.
        float3 curl = float3(shape.b-.5,c.broad.a-.5,.5-shape.b)*lerp(150,300,c.deep);
        float4 bulk = CloudDetail(air+curl*.5,2990,see);
        float finer = clamp(log2(max(see,1)/20.3),0,5);
        float4 fine = CloudDetail(air+curl,1300,see);
        float crown = smoothstep(.45,1,hn);
        // Smooth here and knobbly there: heads all alike look like cotton balls.
        float knobs = lerp(1,lerp(.25,1.2,smoothstep(.36,.64,c.broad.a)),smoothstep(40,110,see));
        mass += (bulk.b-.33)*knobs*lerp(.85,.40,c.deep)*lerp(.35,1,saturate(hn*3))*lerp(1,.6,crown)
              * (1-.7*smoothstep(2,5,lod))*smoothstep(-.02,.16,mass);
        // The coarse threads tear gaps into the rim of a small heap, and a veil is
        // left in them. Without it each hung there as a closed ball of cotton.
        float whole = mass;
        mass -= HeapFray(c,mass)*smoothstep(.52,.82,.3*fine.r+.7*bulk.r);
        float profile = saturate((mass+.05+blur)*1.9/(1+6*blur));
        float wisp = lerp(fine.g,fine.r,profile);
        float root = sqrt(sqrt(profile));
        float heads = lerp(1-fine.b,1-fine.a,root)*.6;
        float heaping = saturate(hn*lerp(3.5,9,c.deep)-.15)*lerp(.2,1,smoothstep(.10,.55,c.moist))*(1-.45*c.sheet);
        float large = max(c.deep,smoothstep(1.5,4,finer));
        heads = lerp(heads,(lerp(1-bulk.b,1-bulk.a,root)*.8+.2*(1-fine.b))*.6,large);
        float eat = lerp(wisp*.62,heads,heaping);
        // Close by, the same heads and wisps again at the next finer sizes.
        float near = (1-smoothstep(9,60,see))*(1-.35*c.deep), rag = .5;
        if (near>0)
        {
            float4 fold = CloudDetail(air+curl,403,see), curd = CloudDetail(air+curl*.7,131,see);
            rag = .65*fold.r+.35*curd.r;
            eat = clamp(eat+(lerp(rag,1-.7*fold.b-.3*curd.b,heaping)-.67)*1.1*near*smoothstep(0,.35,profile),.02,.95);
        }
        eat = lerp(eat,.30,smoothstep(110,300,see));
        o.relief = lerp(1.18,.66,smoothstep(.05,.80,eat));
        float body = saturate((profile-eat)/max(.05,1-eat));
        body = lerp(sqrt(body),body*lerp(1,body,.5),c.fray);
        // The rim thins out into nothing: a veil of damp air round the solid
        // part, most of it underneath and torn by the noise. Whole, its outer
        // skin showed as a soap bubble round every small cloud.
        float haze = saturate((mass+.10)/.34)*smoothstep(.35,.70,rag+.5*(fine.r-.5))*(1-c.deep)*(1-smoothstep(60,200,see));
        body = max(body*lerp(1,smoothstep(0,.5,body),near*(1-c.deep)),haze*haze*(.11-.066*saturate(hn*2))*(.3+1.4*rag*rag));
        float film = saturate((whole+.12)/.40);
        body = max(body,c.fray*film*film*lerp(.06,.15,smoothstep(-.35,.85,c.tail))
                        *smoothstep(.58,.88,.55*fine.r+.45*bulk.r+.3*(rag-.5)));
        // Water condenses from nothing at the foot and thickens on the way up,
        // faster in some places than in others: pouches, shreds and hollows.
        float hang = (1-saturate((.6*shape.g+.4*shape.a-.25)*2))*lerp(95,260,c.deep)*(1+.75*c.great);
        float ragged = saturate(.55*bulk.r+.45*fine.g-.28)*1.5;
        body *= lerp(smoothstep(0,1,(hn*c.depth-hang)/(35+230*ragged)),1,smoothstep(3,5,finer));
        o.extinction = CloudThick*body*lerp(.55,1.15,saturate(hn*1.4))*lerp(1,.6,c.sheet)
                     * lerp(.2,1,smoothstep(.02,.40,max(c.moist,c.deep)))*exp(-8*c.melt);
        // Far off a sample holds many small clouds and the gaps between them.
        float share = saturate(body*lerp(lerp(.55,1.15,c.cover),.98*c.cover*c.cover*(2-c.cover),smoothstep(110,300,see)));
        o.extinction = lerp(o.extinction,-log(1-.992*share)/max(300,c.depth*.8),max(smoothstep(1.4,3.6,lod),smoothstep(110,300,see))*(1-.6*c.deep));
        o.extinction *= CloudRolls(c,p);
        // Open sky reaches the tops and the skin. The foot sees little of it.
        float inside = saturate(mass*3.2);
        float column = saturate(dot(shape.rga,float3(.64,.33,.18))-.12)*saturate(.35+.9*c.cover);
        float under = .36*lerp(1.65,.62,column)*(1-.30*c.deep)*(.62+.9*ragged);
        o.sky = lerp(under,1,smoothstep(0,.85,hn))*lerp(1,.62,inside);
        // The belly of a rain cloud is all pouches: pale where it is thin or
        // hangs into the light from the side, nearly black between them.
        float belly = smoothstep(.30,.70,.40*shape.r+.25*shape.g+.20*c.broad.r+.15*bulk.r);
        o.sky *= lerp(1,.35+1.6*(1-belly),saturate(c.deep+1.6*c.sheet)*smoothstep(.45,.04,hn));
        o.sky *= lerp(1,lerp(.52,.46,smoothstep(.02,.34,hn))+.54*smoothstep(.72,1,hn),c.deep);
        // Light that the drops pass on to one another keeps even the darkest belly
        // grey. Without it the foot of a tower was a black smear without a form.
        o.sky = max(o.sky,.17*(.6+.8*ragged));
        o.albedo = lerp(1,.965,saturate(c.rain*1.2)*(1-saturate(hn*1.6)));
    }
    return o;
}

// Extinction without the skin, for the long way of the light.
float CloudBulk(CloudColumn c, CloudPlace p)
{
    float hn, mass = CloudMass(c,c.shape,p.y,hn);
    float body = saturate((mass-.10)*3.4)*smoothstep(0,.05,hn);
    body *= CloudRolls(c,p)*CloudThick*.8*lerp(1,.6,c.sheet)*exp(-8*c.melt);
    // Few samples lie on the long way to a low sun. The foot of a great storm
    // and the air under its shield are closed to it.
    float gloom = max(smoothstep(.25,.8,c.great),c.place.z*smoothstep(15,11,length(c.place.xy)));
    body = max(body,.006*gloom*smoothstep(c.base+2800,c.base+1500,p.y));
    return body+CloudAnvil(c,p,false);
}

// With the shelf of a storm, which no heap has.
CloudPoint CloudWhole(CloudColumn c, CloudPlace p, float mass, float hn, float clear, bool heaped)
{
    CloudPoint o = CloudSkin(c,p,mass,hn,clear);
    [branch] if (!heaped)
    {
        float2 shelf = CloudShelf(c,p);
        if (shelf.x>o.extinction) { o.extinction = shelf.x; o.sky = shelf.y; o.albedo = .975; }
    }
    return o;
}

// So far from the eye, which a coarser search will do for.
CloudPoint CloudAt(CloudColumn c, CloudPlace p, float reach)
{
    float hn, mass = CloudMass(c,c.shape,p.y,hn);
    return CloudWhole(c,p,mass,hn,CloudAway(c,mass,hn,p.y,reach),false);
}

// The low heaps of Vesper.
bool Heaped() { return _CloudCentre.w==0 && _VesperBanks.x>0; }

float HeapsShare(CloudPlace p) { return HeapShare(p.surface+_Weather[0].xyz,p.surface,CloudMap(p.surface,p.see,0).g); }

// The lobes push the outline in and out, more over the crown than at the foot.
float HeapOutline(Heap h, float4 shape)
{
    float lumps = saturate((dot(shape.rga,float3(.40,.40,.20))-.20)/.58);
    float outline = h.mass+(lumps-.5)*HeapRough*lerp(.55,1,saturate(h.hn*2.5));
    // A lobe stands on the body below it. By themselves over the crown they were crumbs.
    return min(outline,h.mass*1.8+lerp(.30,.16,saturate(h.hn)));
}

// A heap as the column that the light and the skin ask for.
CloudColumn HeapColumn(CloudPlace p, float share, float level, out Heap h)
{
    CloudColumn c = (CloudColumn)0;
    h = HeapAt(p.surface+_Weather[0].xyz,p.up,p.y,share,level);
    c.cover = .62; c.moist = .75; c.full = .82; c.broad = .5;
    // Anchor rain at the foot, then lean the crown downwind. Match
    // FrontReading's depth, but let weak fringes fall away before the core.
    float rise = max(0,p.y-HeapFoot);
    // CloudRain ends 250 m above the foot. Only spread and lean above it.
    float shoulder = smoothstep(250,850,rise);
    float3 foot = p.surface-_CloudLee.xyz*(.24*rise*shoulder);
    float4 front = CloudMap(foot,p.see,0);
    float water = max(0,front.a);
    float local = LocalShower(front.g);
    // Let the four shoulders overlap as they spread out from the shaft.
    [branch] if (shoulder>0 && water<shoulder)
    {
        float3 east = _CloudEast.xyz*(320*shoulder);
        float3 north = _CloudNorth.xyz*(320*shoulder);
        float soft = 180*shoulder;
        float nearby = max(0,CloudMap(foot+east,p.see,soft).a)
                     + max(0,CloudMap(foot-east,p.see,soft).a)
                     + max(0,CloudMap(foot+north,p.see,soft).a)
                     + max(0,CloudMap(foot-north,p.see,soft).a);
        // Spread the shoulder without averaging the peak out of a lone cell.
        float spread = .25*nearby;
        water = lerp(water,lerp(spread,max(water,spread),local),.8*(shoulder-water));
    }
    float wet = sqrt(water), depth = 1100+1250*wet;
    float tower = local*smoothstep(.08,.48,water);
    depth = lerp(depth,2350,tower);
    float hn = (p.y-HeapFoot)/depth;
    // Thin fringes curve under the belly. Keep the wet core over the rain.
    float tuck = 1-smoothstep(0,.36,hn);
    float head = .52*smoothstep(0,.56,wet)+.34*wet-.18-.72*hn*hn
               - .24*tuck*tuck*(1-wet);
    // Keep the sides full up to the shoulder, then round off below HeapLid.
    head += tower*hn*hn*(.80-.98*hn*hn);
    [branch] if ((h.mass>-.5 || (water>0 && head>-.5)) && rise>0)
        c.shape = CloudShape(p.air-_CloudLee.xyz*(p.y*.12),3100,p.see);
    // Break up the shoulders in three dimensions before merging with fair heaps.
    head += (c.shape.b-.5)*.55*smoothstep(.12,.65,hn)*(1-smoothstep(.75,1,hn));
    if (water>0 && head>h.mass)
    {
        h.mass = head; h.depth = depth; h.hn = hn;
        c.rain = water; c.deep = smoothstep(.25,1,wet);
        c.cover += .35*c.deep;
    }
    c.base = HeapFoot; c.depth = h.depth;
    // Towers keep firmer edges. From high up the noise is too coarse for threads.
    c.tail = h.tail;
    c.fray = lerp(1,.45,smoothstep(700,1700,h.depth))*(1-c.deep)*smoothstep(300,110,p.see);
    c.lid = HeapLid; c.trunk = 1e5;
    return c;
}

// Extinction of the heaps without their skin.
float HeapBulk(CloudPlace p, float share)
{
    Heap h;
    CloudColumn c = HeapColumn(p,share,1,h);
    if (h.mass<=-.5 || h.hn<=0) return 0;
    return CloudRolls(c,p)*CloudThick*.8*saturate((HeapTorn(c,HeapOutline(h,c.shape))-.06)*3.4)*smoothstep(0,.05,h.hn);
}

// Where on the tangent plane a cell stands. The inverse of LightCell.
float2 LightPlane(float2 uv)
{
    float2 q = uv*128-64.5, n = abs(q);
    float2 x = max(max(n,max(2*n-14,4*n-68)),max(8*n-224,16*n-640));
    return sign(q)*x*(_CloudLee.w/LightReach)-_CloudFade.xy;
}

// Optical depth from a point towards the sun and up to open sky.
float2 CloudLight(float3 surface, float y)
{
    // Beyond the last light cell, clamping repeats the same shadow all
    // the way to the horizon. Let the local shadow take over at the rim.
    float2 plane = CloudPlane(surface);
    float width = lerp(_CloudBefore.x,_CloudLee.w,_CloudBefore.y);
    return LightDepth(plane,y)*(1-smoothstep(.72*width,width,length(plane)));
}
#endif
