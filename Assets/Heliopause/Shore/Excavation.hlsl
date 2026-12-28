#ifndef HELIOPAUSE_EXCAVATION
#define HELIOPAUSE_EXCAVATION

// These metres are relative to the ship's tangent origin, not the tile.
// A mark can cross a streaming seam and the ship can turn over it.
int _ImpactCount;
float4 _Impact[16], _Furrow[16];
// What the pull on a buried hull tears open. The end of its outline from the ship, the
// bearing of its axis and the length back along it. Then half its width, how far the
// cracks have run, how wide they gape in metres and a seed. No width, no cracks.
float4 _Rupture, _RuptureReach;
float4 _Spoil[16]; // operation plus share of rock, height and reach of the banks, share of the depth at the near end

struct Excavation
{
    float delta;
    float exposure;
    float rim;
    float2 track;
    float seed;
    float rock;  // share of bedrock where the stroke ended
    float split; // open cracks round a hull that is being pulled out
};

float SpoilBank(float e, bool press)
{
    return (press ? 1.35-.35*smoothstep(0,1,e*4) : .72+.28*smoothstep(0,1,e*7))*(1-smoothstep(0,1,e));
}

float2 Kinked(float2 x) { return abs(frac(x)-.5)*4-1; }

// Mirror GroundStroke.Sample, where the heap and the pit of a hull on its way out
// are two strokes. The physical grid and its height atlas have already
// been displaced. Only the independent approach mesh needs delta again.
Excavation FindExcavation(float2 xz)
{
    Excavation hit = (Excavation)0;
    [loop] for (int i=0; i<min(_ImpactCount,16); ++i)
    {
        float4 mark = _Impact[i], furrow = _Furrow[i];
        float2 axis = furrow.xy, p = xz-mark.xy;
        float along = dot(p,axis);
        float back = clamp(-along,0,furrow.z);
        float t = back/max(.001,furrow.z);
        float4 spoil = _Spoil[i];
        float rock = frac(spoil.x)/.9;
        if (spoil.x>=1)
        {
            float share = lerp(1,spoil.w,t), span = mark.w*(.35+.65*sqrt(share));
            float2 o = p+axis*back;
            float d = length(o);
            if (d>=span+1.8*spoil.z) continue;
            float plate = sin(1.7*p.x+6.3*furrow.w+1.2*sin(.9*p.y))*sin(2.1*p.y-4.1*furrow.w+1.1*sin(1.1*p.x));
            float rough = .75*plate/(abs(plate)+.25)+.4*sin(.63*p.x+.41*p.y+9*furrow.w);
            float edge = d/span*(1+.07*rough);
            bool press = floor(spoil.x)==2;
            float hole = press ? 0 : 1-smoothstep(0,1,(edge-.35)/.73);
            float bank = SpoilBank(max(0,d-span)/max(spoil.z,.001),press);
            if (!press) bank *= smoothstep(0,1,(edge-.5)*2);
            float throwOut = d>.01 ? 1+.3*dot(o,axis)/d : 1;
            hit.delta += share*(spoil.y*bank*throwOut*(1+.42*rough)-mark.z*hole);
            // Loose soil was flung out in rays, so the turned ground has no
            // clean outline.
            float way = atan2(o.y,o.x), ray = .5+.5*sin(way*9+.6*back+furrow.w*40+.3*d)*sin(way*5-.37*back-furrow.w*23);
            float fling = (d-span)/max(spoil.z,.001);
            float fringe = lerp(1,.25+1.5*ray,smoothstep(.10,.75,fling));
            float thrown = .62*ray*ray*smoothstep(1.8,.5,fling)*step(.01,bank+fling);
            // The ground round a hull that strains to get out opens in rings. A heap
            // has no depth, and its number says how wide they gape.
            if (press && mark.z>0) hit.split = max(hit.split,mark.z*smoothstep(.75,.1,fling)*
                (1-smoothstep(.03,.085,abs(frac(.42*d+.10*rough+.16*sin(way*3+furrow.w*9))-.5))));
            float turned = saturate(max(max(hole,1.6*bank*fringe),thrown)*min(1,1.3*sqrt(share)));
            if (turned<=hit.exposure) continue;
            hit.exposure = turned;
            hit.rim = saturate(bank);
            hit.rock = rock;
            hit.track = float2(along,dot(p,float2(-axis.y,axis.x)));
            hit.seed = furrow.w;
            continue;
        }
        float cut = smoothstep(0,.62,t);
        float2 q = (p+axis*back)/(mark.w*(1-.56*cut));
        if (dot(q,q)>2.56) continue;
        float r = length(q)*(1+.085*sin(q.x*4+furrow.w*6)*sin(q.y*5-furrow.w*4));
        if (r>=1.46) continue;
        float bowl = saturate(1-r*r);
        float ridge = 1-smoothstep(0,.42,abs(r-1.04));
        float fade = 1-.54*cut-.23*t;
        hit.delta += mark.z*fade*(.28*ridge*(1+.30*clamp(dot(q,axis),-1,1))-bowl*bowl);
        float intensity = saturate((bowl+.70*ridge)*sqrt(fade));
        if (intensity<=hit.exposure) continue;
        hit.exposure = intensity;
        hit.rim = ridge;
        hit.rock = rock;
        hit.track = float2(along,dot(p,float2(-axis.y,axis.x)));
        hit.seed = furrow.w;
    }
    [branch] if (_RuptureReach.z>0)
    {
        float2 p = xz-_Rupture.xy;
        float2 axis = float2(cos(_Rupture.z),sin(_Rupture.z));
        float2 o = p+axis*clamp(-dot(p,axis),0,_Rupture.w);
        float d = length(o)-_RuptureReach.x, front = _RuptureReach.y;
        if (d<front*1.25 && d>-2)
        {
            // They run out from the hull in kinked lines, each to its own length, and
            // fork on the way. Rings between them part the crust into slabs.
            // Broken lines, not bent ones: straight runs with a corner between them.
            float2 bent = o+.42*Kinked(.21*p.yx+.13*p.xy+_RuptureReach.w)+.13*Kinked(.62*p.xy-.41*p.yx)+.04*Kinked(1.9*p.yx+1.1*p.xy);
            float way = atan2(bent.y,bent.x)*.15915494*15+_RuptureReach.w*7;
            float line_ = 1e3;
            [unroll] for (int fork=0; fork<2; ++fork)
            {
                float turn = way*(1+fork)+fork*(.31+.05*d), spoke = floor(turn);
                float chance = frac(sin(fmod(spoke+30,15*(1+fork))*12.9898+fork*4.1)*43758.5453);
                float run = front*(.35+.85*chance)*(fork ? .75 : 1), begins = fork ? .25*front : -2;
                if (d>run || d<begins) continue;
                float apart = abs(frac(turn)-.25-.5*chance)*(max(0,d)+_RuptureReach.x)*6.2831853/(15*(1+fork));
                line_ = min(line_,apart/max(.02,(1-smoothstep(.35,1,d/run))));
            }
            float sector = frac(sin(floor(way*1.4+.7*floor(.40*d+.16*Kinked(way*.9).x))*78.233)*43758.5453);
            float ring = abs(frac(.40*d+.16*Kinked(way*.9).x+.10*Kinked(.33*p+.21*p.yx).y)-.5)/.40;
            if (sector>.42) line_ = min(line_,ring*(1.1+1.2*sector)/max(.02,1-smoothstep(.25,.62,d/front)));
            float gape = _RuptureReach.z*(1-.6*saturate(d/front));
            // None in the hole itself, whose walls have run down since.
            float open = (1-smoothstep(.25*gape,gape,line_))*smoothstep(-2,-.3,d)*smoothstep(-1.1,-.35,hit.delta);
            hit.split = max(hit.split,open);
            hit.exposure = max(hit.exposure,.55*open);
        }
    }
    return hit;
}

// Cut faces expose successive mineral beds. Scoring follows the incoming
// hull and gives way to pale fines and fractured clasts on the raised lip.
// Bedrock is the share of rock at this point, as GroundMatter has it. A caller
// that does not know it passes a negative number and gets that of the stroke.
// A lump that was thrown out is turned ground wherever it lies. Sand is the share
// of dune sand here, which runs smooth and only shows its damp inside.
float4 ExcavatedStone(float3 at, float footprint, float bedrock, bool lump, float sand)
{
    Excavation hit = FindExcavation(at.xz);
    if (lump) { hit.exposure = 1; hit.rim = .5; hit.track = at.xz; }
    if (hit.exposure<=0) return 0;
    if (bedrock<0) bedrock = hit.rock;
    float2 uv = hit.track;
    // The true height keeps steep walls from smearing the grain.
    float3 p = float3(uv,at.y);
    float lod = log2(max(1,footprint*3));
    float4 split = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p/float3(37,29,17)+hit.seed,lod);
    float4 dust = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p.zxy/float3(9,16,7)+.18*split.arg+hit.seed,lod+1);
    float4 streak = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p*float3(.024,.45,.12)+.048*dust.bgr+hit.seed,lod);
    float grain = .41*split.r+.30*dust.a+.29*dust.g;
    float cover = smoothstep(.038,.81,hit.exposure*(.29+1.37*grain));
    float crack = 1-smoothstep(.025,.125,split.b);
    float chips = 1-smoothstep(.028,.134,dust.b);
    float fracture = (.55*crack+.45*chips)*(1-smoothstep(.05,.5,footprint));
    float gouge = (1-smoothstep(.038,.145,streak.b))*smoothstep(.21,.63,streak.r)
                * (1-smoothstep(.034,.14,footprint));
    float face = saturate(-hit.delta*.54);
    float3 fresh = lerp(float3(.145,.174,.181),float3(.373,.166,.066),Biome(_WorldVariant));
    float3 powder = lerp(float3(.26,.29,.27),float3(.445,.275,.141),Biome(_WorldVariant));
    float beds = .47+.59*split.g+.39*dust.r;
    float3 rock = fresh*beds*(1-.43*face);
    float fines = saturate(hit.rim*(.26+.47*split.a)+.33*dust.g*(1-face));
    float3 stone = lerp(rock,powder,fines)*_RockMinerals.rgb*(.20+1.5*grain);
    if (_WorldVariant>2.5) stone = FrostedStone(stone,.18+.75*fines);
    stone *= (1-.63*fracture)*(1-.47*gouge*(1-hit.rim));
    [branch] if (bedrock<.99)
    {
        // Freshly turned ground: dark damp crumbs with paler dry clods, scored
        // along the course. The edge breaks up into clods and torn turf.
        float ochre = Biome(_WorldVariant);
        float3 damp = _WorldVariant>2.5 ? float3(.44,.50,.57) : lerp(float3(.060,.040,.026),float3(.200,.083,.034),ochre);
        float3 dry = _WorldVariant>2.5 ? float3(.70,.76,.82) : lerp(float3(.215,.156,.102),float3(.46,.250,.115),ochre);
        damp = lerp(damp,float3(.385,.172,.051),sand);
        dry = lerp(dry,float3(.560,.272,.088),sand);
        grain = lerp(grain,.40+.25*grain,sand);
        chips *= 1-.8*sand;
        gouge *= 1-.6*sand;
        float4 patchy = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p.yxz/23+hit.seed*.7,max(0,lod-1));
        float clods = smoothstep(.36,.70,.55*split.a+.45*dust.r);
        float3 soil = lerp(damp,dry,saturate(.45*clods+.20*hit.rim+.9*(patchy.r-.42)))*(.62+.80*grain)*(1-.38*chips)*(1-.30*gouge);
        soil *= 1-.8*hit.split*(1-smoothstep(.05,.4,footprint));
        float torn = smoothstep(.17,.30,hit.exposure*(.35+1.3*grain)+.10*(dust.b-.5));
        return float4(lerp(soil,stone,bedrock),lerp(torn,cover,bedrock));
    }
    return float4(stone,cover);
}
#endif
