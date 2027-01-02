#ifndef HELIOPAUSE_STRAND
#define HELIOPAUSE_STRAND
// Where water meets land. The ground draws the last centimetres of water, for
// only it knows every hollow, and the sea draws the rest. Both read this file,
// so nothing changes where one hands over to the other.
#include "SeaState.hlsl"
#include "Soil.hlsl"
#include "Ripples.hlsl"

// Daylight lost in a metre. Water takes red, and what is in it the rest: clean
// on Vesper, iron and peat on Ochre, milk of salts on Lumen, melt on Rime.
static const float3 SeaLoss[4] = {
    float3(.52,.155,.120), float3(.40,.30,.52), float3(.50,.135,.185), float3(.60,.135,.075) };
// What the waves grind up and leave along the water.
static const float3 BeachSand[4] = {
    float3(.235,.200,.158), float3(.330,.190,.105), float3(.470,.430,.370), float3(.185,.200,.225) };

// Metres of water for each metre of depth along a sight that bends at the
// surface. Even a glance along the sea looks down at 48 degrees below it.
float BentPath(float rise)
{
    return rcp(sqrt(1-.5625*saturate(1-rise*rise)));
}

float3 SeaExtinction(float churn)
{
    return SeaLoss[(int)_WorldVariant]*(1+1.6*churn);
}

// Undulations too small for the terrain mesh, in metres with their slope. They
// give the waterline its bays and the sand its puddles.
float FineLevel(float2 p, float footprint)
{
    float lod = log2(max(1,footprint*48/6.13));
    float a = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(p*(652/4000.0),.31),lod).g;
    float b = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(p.yx*(2467/4000.0),.67),lod+1.92).g;
    return .115*(a-.50)+.030*(b-.50);
}

float3 FineBed(float2 p, float footprint)
{
    float e = max(.05,footprint), h = FineLevel(p,footprint);
    return float3(h,FineLevel(p+float2(e,0),footprint)-h,FineLevel(p+float2(0,e),footprint)-h)/float3(1,e,e);
}

float4 Grain(float2 p, float tiles, float slice, float footprint)
{
    return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(p*(tiles/4000),slice),log2(max(1,footprint*48*tiles/4000)));
}

// Foam as the eye meets it. Light and hollows make the difference between a
// pile of bubbles and white paint.
struct Lather
{
    float cover; // share of what lies below that it hides
    float pile;  // how thickly it lies
    float lit;   // sun on the side that faces us, one on the level
};

// How high bubbles stand. The sheet tears along its cells as it ages, first
// into a net with small holes in its strands and last into threads.
float Pile(float2 p, float amount, float pace, float3 sun, float footprint, out float rise)
{
    float t = pace*_AirMass.z;
    float4 broad = Grain(p,283,.83,footprint);
    p += .42*(broad.ra-.5);
    float a = Grain(p,997,.12+.012*t,footprint).b;
    float2 q = p.yx+.13*a;
    float b = Grain(q,3407,.44+.02*t,footprint).b;
    // Metres that it climbs in one, towards the sun. The middle size of cell
    // makes the relief that the eye can tell.
    rise = 0;
    [branch] if (footprint<.03)
    {
        float2 way = sun.xz*rsqrt(max(1e-4,dot(sun.xz,sun.xz)));
        float e = max(.028,2*footprint);
        rise = (b-Grain(q+way.yx*e,3407,.44+.02*t,footprint).b)*(.021/e);
    }
    float c = Grain(p+.05*b,9173,.71,footprint).b;
    return amount*(.42+.68*broad.g)-a*(1-.45*amount)-.52*b*saturate(4*a+.35*(1-amount))-.22*c+.06;
}

Lather Froth(float2 p, float amount, float pace, float3 sun, float footprint)
{
    Lather o = (Lather)0;
    o.lit = 1;
    if (amount<=.01) return o;
    float rise, pile = Pile(p,amount,pace,sun,footprint,rise);
    if (pile<-.10) return o;
    // Within arm's reach the edge frays into single bubbles, each a bright
    // wall around a clear dome.
    float near = 1-smoothstep(.0012,.0048,footprint), wall = .5;
    [branch] if (near>0)
    {
        float big = Grain(p,16661,.27,footprint).b, small = Grain(p.yx,37337,.58,footprint).b;
        wall = max(exp2(-big/.050),.8*exp2(-small/.045));
        pile += near*(.13*(wall-.45)-.05*big);
    }
    o.cover = smoothstep(-.03,.17-.06*near,pile)*(.62+.34*saturate(3*pile));
    o.pile = smoothstep(-.12,.80,pile)*lerp(1,.70+.60*wall,near);
    // It stands a few centimetres high, and a low sun rakes over that.
    float rake = min(3.2,length(sun.xz)/max(.12,sun.y));
    o.lit = lerp(1,clamp(1-rise*rake,.22,1.7),1-smoothstep(.012,.03,footprint));
    return o;
}

Lather Over(Lather a, Lather b)
{
    Lather o;
    o.cover = max(a.cover,b.cover);
    float share = saturate(.5+3*(b.cover-a.cover));
    o.pile = lerp(a.pile,b.pile,share);
    o.lit = lerp(a.lit,b.lit,share);
    return o;
}

// Foam floats on water that the waves carry to and fro. Each kind is drawn
// where its bubbles would lie if they had stayed: the lace follows the
// water, the roller rides with the front that throws it up, and the rim that
// a sheet drops at its highest point stays there.
struct Suds
{
    float lace, roller, rim;           // how much there is of each, whatever feet whip up with the last
    float2 laceAt, rollerAt, rimAt;    // metres from here to where it is drawn
};

float2 Fresh(float wave)
{
    // Every wave whips up a lather of its own.
    return float2(41,29)*frac(float2(.618034,.414214)*wave);
}

Lather Foam(Suds s, float2 p, float3 sun, float footprint)
{
    Lather o = Froth(p+s.laceAt,s.lace,1,sun,footprint);
    [branch] if (s.roller>.01) o = Over(o,Froth(p+s.rollerAt,s.roller,14,sun,footprint));
    // A dense breaker scatters more of the light falling on it. Keep
    // the holes between cells clear and leave the stranded rim alone.
    if (_WorldVariant == 0)
    {
        float dense = smoothstep(.32,.88,max(s.roller,s.lace))*o.cover;
        o.pile += dense*(1.25-o.pile);
    }
    [branch] if (s.rim>.01) o = Over(o,Froth(p+s.rimAt,s.rim,0,sun,footprint));
    return o;
}

// Crests gather daylight into a moving net on the bed. One is even light.
float Caustic(float2 p, float depth, float3 sun, float footprint)
{
    float t = _AirMass.z;
    p -= sun.xz*(.75*depth/max(.3,sun.y));
    p += .22*(Grain(p,811,.05*t,footprint).ra-.5);
    float a = Grain(p+float2(.09,.05)*t,1291,.07*t,footprint).b;
    float b = Grain(p.yx-float2(.05,.08)*t,1607,.4-.06*t,footprint).b;
    float soft = lerp(.040,.13,saturate(depth/3));
    float net = exp2(-a/soft)+exp2(-b/soft)+1.6*exp2(-(a+b)/(1.8*soft));
    return lerp(1,.80+.92*net,smoothstep(.02,.25,depth)*(1-smoothstep(1.6,6,depth))*(1-smoothstep(.03,.16,footprint)));
}

// Sample across the crest. A bank falling away on either side leaves
// less shallow water to support the breaker.
float CrestDrop(float2 p, float2 offset, float depth)
{
    float deep = -min(SeaBed(p+offset).x,SeaBed(p-offset).x)-_SurfDomain.x;
    return smoothstep(.08,.75,deep-depth)*smoothstep(.25,.95,deep);
}

// Foam is born where a wave falls over, rides in with the bore and is left
// behind as lace. P is in tangent metres, rise in metres above the still
// level, thickness of water.
Suds SurfFoam(Surge w, float2 p, float thickness, float rise)
{
    Suds o = (Suds)0;
    // Most of the sea has nothing to show.
    if (w.reach<=.01 || max(w.breaking,w.next)<.005 && thickness>.30 && abs(rise)>.30) return o;
    float2 away = Seaward(p), place = p+_WaveOffset.zw;
    away *= rsqrt(max(.04,dot(away,away)));
    // A flat beach carries the same rise much farther than a steep one.
    float slope = clamp((SeaBed(p-3*away).x-SeaBed(p+3*away).x)/6,.045,.30);
    // The floating lace survives a passing front. Keep its cells on the
    // moving water when the wave number changes beneath them.
    o.laceAt = away*(min(4,w.swash/slope)+w.sway);
    o.rollerAt = -away*w.front+Fresh(w.last+step(.5,w.since));
    o.rimAt = away*min(4,w.crest/slope)+Fresh(w.left);

    float jitter = .075*(Grain(place+o.rollerAt,1327,.5,.02).g-.5)+.05*(Grain(place+o.rollerAt,331,.2,.02).g-.5)
        +.016*(Grain(place+o.rollerAt,6007,.8,.004).g-.5);
    // Measure from the nearest front on both sides of the phase wrap.
    // Its texture switches halfway between fronts, out of sight.
    float age = w.since-step(.5,w.since);
    float since = w.since+jitter*(1-smoothstep(.2,.5,abs(age)));
    // A single pair of samples just moves a steep cut along the wave.
    // Spread the loss over several spans before the foam tears into cells.
    [branch] if (max(w.breaking,w.next)>.005 && rise<0)
    {
        float2 along = float2(-away.y,away.x);
        float loss = .40*CrestDrop(p,4*along,-rise)
                   + .35*CrestDrop(p,9*along,-rise)
                   + .25*CrestDrop(p,15*along,-rise);
        float support = 1-loss*smoothstep(0,.16,-rise);
        w.breaking *= support;
        w.next *= support;
    }
    float front = age+jitter;
    float roller = (age<0 ? w.next : w.breaking)*smoothstep(-.07,-.015,front)*(1-smoothstep(.01,.10,front));
    // Bring in the new trail under the roller. At the wrap its strength
    // and decay match the start of the next period, even on a ragged lip.
    float incoming = smoothstep(.90,1,w.since);
    float elapsed = lerp(max(0,since),max(0,since-1),incoming);
    float trail = lerp(w.breaking,w.next,incoming)*(.66*exp(-3.6*elapsed)+.12), born = smoothstep(.03,.11,w.reach);
    // The lip of the sheet carries a rim of bubbles up the sand and drops it
    // at the highest point.
    float size = saturate(w.reach*9-.25), running = 1-smoothstep(.26,.48,w.beat);
    float lip = (1-smoothstep(.008,.05,thickness))*running*smoothstep(.02,.10,w.beat);
    // Freezing spray thickens the edge of quiet water into slush.
    float slush = _WorldVariant>2.5 ? .55*(1-smoothstep(.02,.22,thickness))*smoothstep(.40,.72,Grain(place+o.laceAt,113,.61,.02).g) : 0;
    float sheet = .50*exp(-3*elapsed)*(1-smoothstep(.02,.3,abs(rise)));
    // On Vesper the broken crest and its trail lose their air as the
    // water spreads into a thin sheet. Keep a little lace at the lip.
    if (_WorldVariant == 0)
    {
        float body = smoothstep(.025,.18,thickness);
        roller *= lerp(.38,1.30,body);
        trail *= lerp(.38,1.45,body);
        sheet *= lerp(.65,1.25,body);
        lip *= .65;
    }
    o.roller = saturate(roller*born);
    o.lace = saturate(max(max(trail*born,max(.62*lip,sheet)*size),slush));
    return o;
}

// Sand with drifts of shingle, the same dry, wet or sunk. Tone falls where
// heavy dark grains settle.
struct Beach { float3 sand; float gravel; };

Beach BeachAt(float2 p, float footprint)
{
    float4 a = Grain(p,61,.27,footprint), b = Grain(p.yx,409,.53,footprint);
    float fine = Grain(p,7919,.37,footprint).r;
    float drift = .55*a.g+.45*b.g;
    Beach o;
    o.sand = BeachSand[(int)_WorldVariant]*(.60+.62*drift+.16*(fine-.5))*(1-.30*smoothstep(.60,.82,.5*b.g+.5*a.a));
    o.gravel = smoothstep(.52,.76,drift);
    return o;
}

// The bed as light reaches it and comes back through a column of water, for
// the sea to show where a straight line of sight would miss it.
float3 SeaFloor(float2 p, float depth, float3 sun, float3 incident, float3 ambient, float3 lamps, float3 loss, float footprint)
{
    Beach shore = BeachAt(p,footprint);
    Litter pieces = (Litter)0;
    pieces.tone = pieces.shade = 1;
    float2 shade = sun.xz/max(.18,sun.y);
    float grit = (.10+.55*shore.gravel)*(1-smoothstep(.3,.7,depth));
    [branch] if (footprint<.011 && grit>.01) Stones(pieces,p,.034,grit,shade,footprint);
    [branch] if (footprint<.054 && depth<3) Stones(pieces,p+3.7,.17,.05+.34*shore.gravel,shade,footprint);
    float3 n = normalize(float3(-pieces.slope.x,1.2,-pieces.slope.y));
    float3 albedo = lerp(shore.sand,dot(shore.sand,float3(.30,.59,.11))*float3(1.02,1,.95),.72*pieces.stone)*pieces.tone*.46;
    float light = saturate(dot(n,normalize(sun+float3(0,.4,0))))*Caustic(p,depth,sun,footprint)*pieces.shade;
    return albedo*(ambient*float3(.36,.46,.60)+incident*light+lamps*pieces.shade)*exp(-loss*max(0,depth));
}

float _BeachLand;
float _BiomeLand; // The biomes of Vesper shape their own ground, from land 4 on
struct Strand
{
    float shoreDistance; // Signed metres inland, from the wave survey
    float3 fine;     // relief below the mesh, and its slope
    float2 slope;    // of the water
    float thickness; // metres of water over the ground, negative when dry
    float rise;      // of the ground over the still level
    float film;      // share of the water that the ground draws
    float sunk;      // share that the sea draws
    float damp, sheen;
    float crust;     // what the last spray left as it dried or froze
    Suds foam;
    float reach;     // run-up of the waves here
    float wet;       // water that boots, wheels and hooves threw here
};

// What no single wave changes, for ground at height y over the sea datum.
// GROUND_PAINT keeps the beach by it, dry, and the water comes on top later.
Strand StrandBed(float2 p, float y, float relief, float footprint, out float2 coast, out float swash)
{
    Strand o = (Strand)0;
    float standing;
    float3 bed = SeaBed(p,standing);
    coast = Coast(p);
    o.shoreDistance = -coast.x;
    float still = standing-_SurfDomain.x, depth = still-bed.x;
    float seen = relief*(1-smoothstep(.10,.6,footprint));
    if (seen>0) o.fine = FineBed(p+_WaveOffset.zw,footprint)*seen;
    o.rise = y+o.fine.x-still;
    float gain = saturate(3*coast.y);
    o.reach = _Surf.w*gain;
    // Sea spray keeps a rock dark well above the beach's own line.
    swash = o.reach+.42*_Surf.z*gain*smoothstep(.2,2,depth);
    o.thickness = -o.rise;
    // Brine dries white on Lumen and freezes on Rime, just past the wash.
    o.crust = _WorldVariant<1.5 ? 0 : smoothstep(.7*swash,1.1*swash+.02,o.rise)*(1-smoothstep(1.3*swash+.06,1.8*swash+.24,o.rise));
    return o;
}

// The waves and the sheets that lately ran up the beach on top of that. Stir is
// what bodies do to them.
Strand FindStrand(float2 p, float y, float relief, float footprint, Stir stir)
{
    float2 coast;
    float swash;
    Strand o = StrandBed(p,y,relief,footprint,coast,swash);
    o.wet = stir.wet;
    // Nothing gets up here.
    if (o.rise>1.45*swash+.10) return o;
    float column;
    Surge w;
    SeaSurface(p,column,w);
    // Where the last wave has run out, the surface of the sea rests on its bed.
    // Go by how far it would have dropped, or every hollow on the wet side of
    // the still line keeps a puddle and the line itself shows, straight as the
    // terrain mesh.
    float level = w.level-_SurfDomain.x;
    o.thickness = level-y-o.fine.x+stir.height;
    o.sunk = smoothstep(.02,.08,o.thickness);
    o.film = smoothstep(0,.006,o.thickness)*(1-o.sunk);

    // The last three sheets, each gone for so many periods from this height.
    float sheen = 0, mark = 0, dropped = w.wave, crest = w.crest;
    [loop] for (int k=0; k<3; ++k)
    {
        float size = WaveSize(p+_WaveOffset.zw,w.wave-k+1024);
        float peak = w.reach*(1.25*size-.25);
        float share = saturate((o.rise/max(.001,w.reach)+.25)/(1.25*size));
        float gone = w.beat+k-pow(1-asin(share)/3.14159265,1/.6);
        sheen = max(sheen,smoothstep(peak+.003,peak-.012,o.rise)*exp(-.85*max(0,gone)));
        // The highest reach of each keeps the rim of foam it carried there.
        float age = w.beat+k-.32;
        float rim = exp(-Sq((o.rise-peak)/(.012+.05*w.reach)))*saturate(1-.55*age)*step(0,age);
        if (rim>mark) { mark = rim; dropped = w.wave-k; crest = 1.25*w.reach*size; }
    }
    o.damp = 1-smoothstep(.9*swash,1.45*swash+.10,o.rise);
    o.sheen = max(sheen,o.film)*(1-o.sunk);
    // Foam lies down on sand. A rock sheds it, and it never gets far inland.
    float laid = 1-smoothstep(3,7,-coast.x);
    mark *= smoothstep(.35,.8,relief);
    w.left = dropped;
    w.crest = crest;
    [branch] if (o.thickness<.32 && (o.thickness>-.002 || mark>.01)) o.foam = SurfFoam(w,p,o.thickness,o.rise);
    // The sea lays its own foam over the deeper part. Its grid is coarse, and
    // where it dips below a rise of the ground this one shows instead.
    float afloat = smoothstep(-.002,.004,o.thickness)*(1-smoothstep(.12,.32,o.thickness))*laid;
    o.foam.lace *= afloat;
    o.foam.roller *= afloat;
    o.foam.rim = .55*mark*saturate(w.reach*9-.25)*(1-o.sunk)*laid;
    // What boots and wheels whip up has no wave to follow.
    float whipped = .8*stir.foam*smoothstep(-.012,.004,o.thickness)*(1-smoothstep(.12,.32,o.thickness));
    if (whipped>o.foam.rim) { o.foam.rim = whipped; o.foam.rimAt = 0; }
    [branch] if (o.thickness>0 && footprint<.25)
    {
        float e = max(.10,1.5*footprint);
        o.slope = (float2(SeaLevel(p+float2(e,0)),SeaLevel(p+float2(0,e)))-_SurfDomain.x-level)/e+stir.slope;
    }
    return o;
}

// Light that a white, matt pile of bubbles returns. Its hollows are grey.
float3 FoamLight(float3 ambient, float3 sun, Lather foam)
{
    return float3(.60,.64,.66)*lerp(.44,1.08,foam.pile)*(ambient*float3(.44,.52,.62)*(.7+.3*foam.lit)+.56*sun*foam.lit);
}

// The same under lamps. A headlamp a few metres off is far brighter than the
// eye can take on white, so the brightest part gives way.
float3 LampFoam(float3 lamps, Lather foam)
{
    return lamps*float3(.44,.47,.49)*lerp(.5,1,foam.pile)/(1+.22*max(lamps.r,max(lamps.g,lamps.b)));
}

// Rain rings in two staggered coordinate systems. Fade them before they alias.
float2 Rings(float2 p, float2 drift)
{
    float2 id = floor(p);
    float h = frac(52.982 * frac(dot(id, float2(.06711,.00584))));
    float2 v = frac(p) - .5 + .26 * (frac(h * float2(22.4,31.8)) - .5);

    float age = frac(_Time.y * 1.58 + h * 155.6);
    v -= drift * (.003 * age);
    float d = length(v) - .34 * age;
    return v * sin(110*d) * exp2(-1300*d*d) * (1-age);
}
#endif
