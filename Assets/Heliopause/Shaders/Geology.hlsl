#ifndef HELIOPAUSE_GEOLOGY
#define HELIOPAUSE_GEOLOGY
#include "Dunes.hlsl"
float4 _TerrainDomain[WORLDS], _Geology[WORLDS];
float _WorldLiving[WORLDS]; // 1 where plants colour the ground, from OceanWorld.HasLife
float4 _WorldNight[WORLDS]; // Axis of the way round the sun, half the depth of the night in degrees. See PlantLine.cs
float4 _BedrockPhase[4]; // Where the ship stands in each texture of Bedrock
float4 _SeaMinerals, _RockMinerals, _SeaMineral[WORLDS], _RockMineral[WORLDS];

float3 Domain(float3 p, float world)
{
    float4 d = _TerrainDomain[(int)world];
    return p*d.w+d.xyz;
}

// Warm and cold, wet and dry over hundreds of kilometres, so that a world has
// deserts, forests and ice of its own that can be told apart from orbit. The
// last part is how far they replace the local mix: not at all where the first
// ships land. Match Region in WorldClimate.cs.
float3 Climate(float3 q, float world)
{
    float4 domain = _TerrainDomain[(int)world];
    float share = smoothstep(140000,320000,length(q-domain.xyz)/domain.w);
    [branch] if (share<=0) return 0;
    float3 r = RotateBand(q);
    return share*float3(Field(r*.0000021+float3(31,7,53))+.5*Field(q*.0000071+float3(13,3,29))-.75,
                        Field(q*.0000023+float3(5,71,19))+.5*Field(r*.0000075+float3(43,61,2))-.75,1);
}

// Heath, meadow, woodland and marsh, from the same spherical fields as
// Habitat and BiomeBlend. Filter the fine patch boundaries on orbital views.
float4 BiomeWeights(float3 q, float h, float footprint, float3 climate, float world)
{
    float3 r = RotateBand(q);
    float fine = 1-smoothstep(28,135,footprint);
    float2 detail = .5;
    [branch] if (fine>0) detail=lerp(.5,float2(Field(q*.0067),Field(r*.011)),fine);
    float rain = .5+(.68*Field(r*.00145)+.32*detail.x-.5)*(1-.5*climate.z)+.95*climate.y;
    float shelter = .62*Field(q*.0027)+.38*detail.y;
    if (Highland(world)) { rain += .06; shelter += .13; }
    float marsh = smoothstep(.60,.82,rain)*(1-smoothstep(2,12,h));
    float heath = (1-marsh)*max(1-smoothstep(.20,.43,rain),smoothstep(42,81,h));
    float forest = (1-marsh-heath)*smoothstep(.38,.62,shelter)*smoothstep(.36,.57,rain);
    return float4(heath,max(0,1-marsh-heath-forest),forest,marsh);
}

float4 BiomeWeights(float3 q, float h, float footprint, float3 climate)
{
    return BiomeWeights(q,h,footprint,climate,_WorldVariant);
}

// Warm and cold air of the land as an index about 0: countries 95 km wide and, in
// them, a few degrees between one valley and the next. What a pixel this wide
// cannot tell goes to the mean. Match Field in WorldClimate.cs.
float LandWarmth(float3 q, float3 climate, float footprint)
{
    float2 keep = float2(1-smoothstep(19000,66000,footprint),1-smoothstep(1300,4600,footprint)), field = 0;
    [branch] if (keep.x>0) field.x = (Field(RotateBand(q)*.0000105+float3(16,57,28)+.5*(Field(q*.000021)-.5))-.5)*keep.x;
    [branch] if (keep.y>0) field.y = (Field(q*.00015)-.5)*keep.y;
    return .36*field.x*(1-.5*climate.z)+.055*field.y+.80*climate.x;
}
// Two degrees in 100 m of height, as ThermalZone.Lapse.
static const float ThermalLapse = .00025;

// Match ThermalZone and WorldClimate on the planet sphere, across all LODs.
// Frost, heat and the index itself.
float3 ThermalBands(float3 q, float h, float world, float3 climate)
{
    float4 domain = _TerrainDomain[(int)world];
    float latitude = ClimateLatitude((q-domain.xyz)/(domain.w*_WorldShape[(int)world].x)+float3(0,1,0),world);
    float baseTemp = _WorldClimate[(int)world].x;
    float t = baseTemp+saturate(1+4*baseTemp)*LandWarmth(q,climate,0)-ThermalPolar*latitude*latitude-ThermalLapse*max(0,h);
    return float3(1-smoothstep(.18,.38,t),smoothstep(.70,.88,t),t);
}

// Share of trees, ferns and turf that the cold leaves standing, on a world with
// plants. Up is the radial there, and stray how far the index strays in a pixel.
// Match PlantLine.cs.
float3 PlantHold(float t, float3 up, float world, float stray)
{
    float4 night = _WorldNight[(int)world];
    float low = dot(up,night.xyz), warmth = -35+80*t-night.w*sqrt(saturate(1-low*low)), wide = 80*stray;
    if (world==2)
    {
        float mean = -35+80*t;
        return float3(0,0,smoothstep(-7,-3,mean)*(1-smoothstep(15,18,mean)));
    }
    return _WorldLiving[(int)world]*smoothstep(float3(2,0,-5)-wide,float3(8,5.5,1)+wide,warmth);
}

float ForestDensity(float4 weights, float2 bands, float3 hold)
{
    return hold.x*(dot(weights,float4(.04,.12,1,.07))*(1-bands.x-bands.y)+dot(bands,float2(.025,.015)));
}

float3 BiomeTint(float4 weights, float world, float2 bands, float3 hold)
{
    // Warm dry heath, flowering grass, shaded understory and dark wet sedges.
    float3 heath = float3(.39,.23,.146), meadow = float3(.293,.335,.089);
    float3 wood = float3(.052,.122,.077), marsh = float3(.055,.207,.189);
    // Nothing grows on the others. The same fields sort their loose ground:
    // dry silt, blown sand, gravel in the lee and mud or salt in the wet.
    if (world==1)
    {
        heath=float3(.50,.235,.098); meadow=float3(.565,.335,.150);
        wood=float3(.270,.128,.068); marsh=float3(.520,.400,.270);
    }
    else if (Highland(world))
    {
        // Moor, pasture, closed wood and sedge under a wet sky.
        heath=float3(.118,.104,.054); meadow=float3(.092,.128,.040);
        wood=float3(.034,.066,.030); marsh=float3(.056,.092,.048);
    }
    else if (world==2)
    {
        heath=float3(.420,.385,.335); meadow=float3(.340,.318,.278);
        wood=float3(.225,.220,.210); marsh=float3(.150,.143,.130);
    }
    else if (world==3)
    {
        heath=float3(.52,.60,.63); meadow=float3(.41,.47,.50);
        wood=float3(.185,.232,.262); marsh=float3(.18,.283,.363);
    }
    if (world==2)
    {
        heath = lerp(heath,float3(.20,.085,.022),hold.z);
        meadow = lerp(meadow,float3(.075,.080,.022),hold.z);
        wood = lerp(wood,float3(.075,.080,.022),hold.z);
        marsh = lerp(marsh,float3(.036,.068,.017),hold.z);
    }
    else if (_WorldLiving[(int)world]>0)
    {
        // What the cold has cleared shows its scree and grey silt.
        wood = lerp(meadow,wood,.5*(hold.x+hold.y));
        heath = lerp(float3(.33,.285,.235),heath,hold.z);
        meadow = lerp(float3(.285,.255,.215),meadow,hold.z);
        wood = lerp(float3(.225,.205,.180),wood,hold.z);
        marsh = lerp(float3(.150,.143,.130),marsh,hold.z);
    }
    float3 mild = weights.x*heath+weights.y*meadow+weights.z*wood+weights.w*marsh;
    float3 frost = lerp(float3(.49,.64,.73),float3(.81,.86,.88),weights.x);
    float3 sand = lerp(float3(.74,.42,.17),float3(.57,.18,.074),weights.x);
    return mild*(1-bands.x-bands.y)+frost*bands.x+sand*bands.y;
}

float Continent(float3 q)
{
    float3 r = RotateBand(q);
    float bend = Field(RotateBand(r)*.000029)-.5;
    return .62*Field(r*.000014+float3(81+bend,102,47+bend*.61)) +
           .24*Field(q*.000046+float3(11,27,38)) + .14*Field(r*.00018);
}

float3 District(float3 q, float3 r, float3 s)
{
    return float3(Field(s*.000028+float3(24,2,21)), Field(r*.000014+float3(12,10,18)),
        Field(q*.000035+float3(17,15,10)))-.5;
}

float Crater(float3 r, float bend, bool volcano)
{
    float3 p = r*(volcano ? .00054 : .00032);
    uint3 index = (uint3)(int3)floor(p)*uint3(1597334677u,3812015801u,2798796415u);
    float4 cell = HashCell(index.x+index.y+index.z+uint4(0u,1u,2u,3u));
    if (cell.x < .31) return 0;
    float3 delta = frac(p)-.5+.32*(cell.yzw-.5);
    float a = length(delta)/(.13+.19*cell.x)*(1+bend*.11);
    if (volcano) return 144*(1-smoothstep(.09,1,a))-94*(1-smoothstep(.10,.26,a));
    float rim = 1-smoothstep(.03,.19,abs(a-.72));
    return 31*rim-65*(1-smoothstep(.32,.72,a))+28*(1-smoothstep(.04,.19,a));
}

// Erosion bands mirror OceanWorld.Erode.
float Erode(float3 q, float3 r, float3 d, float4 g, float h, float bend,
    float basin, float ridge, float pixel)
{
    float fade = 1 - smoothstep(33, 140, pixel);
    if (fade <= 0) return h;
    float faulting = smoothstep(.06, .31, abs(d.y) + .48 * abs(d.x));
    float deposit = smoothstep(.07, .27, abs(d.z));
    float rock = (.34 + .66 * faulting) * (1 - .83 * deposit);
    float outwash = Field(q * .0028 + bend) - .5;
    float incision = basin + .57 * outwash;
    float high = smoothstep(3, 51, h);
    float ridgeLine = 1 - smoothstep(.008, .26, abs(incision));
    float raised = rock * (11 + 28 * high) * (ridgeLine * ridgeLine - .19);
    float valley = 1 - smoothstep(.05, .27, outwash + .32);
    float fill = (.24 + .58 * deposit) * valley * (1 - smoothstep(7, 34, abs(h)));
    float surface = lerp(h + raised, 2.5 + 4 * outwash + h * .18, fill);
    if (pixel < 42)
    {
        float fine = 1 - smoothstep(9, 42, pixel);
        float shear = Field(r * .0098 + (.47 * incision)) - .5;
        float gully = 1 - smoothstep(.007, .124, abs(shear + .23 * ridge));
        float ledge = surface / g.w + .78 * outwash + .42 * shear;
        float phase = ledge - floor(ledge);
        float beds = (smoothstep(.23, .66, phase) - phase) * g.w;
        float cuts = (1 + 12 * high) * gully * gully + 4 * abs(ridge + shear);
        surface += fine * rock * (.25 + .75 * ridgeLine) * (1 - fill) * (beds * (.51 + .63 * g.z) + 1.9 - cuts);
    }
    return lerp(h, surface, fade);
}


// See OceanWorld.Relief for the matching analytical contact surface.
float Relief(float3 q, float3 r, float3 s, float h, float pixel, float4 g, float basin, float ridgeNoise, float3 d)
{
    float local = 1-smoothstep(28,245,pixel);
    float bend = 0;
    [branch] if (local>0 || d.z<-.067) bend=Field(s*.00043)-.5;
    if (abs(d.x) > .09 && local > 0)
        h += local*smoothstep(.09,.27,abs(d.x))*Crater(r,bend,d.x<0);
    if (abs(d.y) > .08)
    {
        float motion = d.y<0 ? 6 : 9;
        [branch] if (local>0)
        {
            float shear = Field(r*.00071+bend)-.5;
            float strain = abs(shear+.11*bend);
            float ridge = 1-smoothstep(.007,d.y<0 ? .095 : .179,strain);
            motion = d.y<0 ? 6-local*70*ridge : 9+local*(107*ridge*ridge-24);
        }
        h += smoothstep(.08,.265,abs(d.y))*motion;
    }
    if (d.z < -.067)
    {
        float salt = .73*bend+.12*h+3;
        h = lerp(h,salt,smoothstep(.067,.25,-d.z)*(1-smoothstep(21,54,abs(h))));
    }
    if (d.z > .075)
    {
        float bed = h*.66+9;
        float dry = smoothstep(1,18,bed)*(1-smoothstep(4,44,pixel));
        if (dry > 0)
        {
            float eddy = Field(s*.0023);
            float gust = Field(q*.0051+eddy);
            float phase = frac(r.x*.0056-r.y*.0034+1.9*bend+1.54*eddy+.86*gust);
            float crest = .78-.25*smoothstep(3,18,pixel);
            float dune = smoothstep(0,crest,phase)-smoothstep(crest,1,phase);
            bed += 21*dry*(dune-.5)*(.34+.80*gust);
        }
        h = lerp(h,bed,smoothstep(.075,.27,d.z));
    }
    if (pixel < 140) h = Erode(q,r,d,g,h,bend,basin,ridgeNoise,pixel);
    return Headroom(h*g.y);
}

// Continent, bays and chains, the widest bands of a world. Its bedrock and
// its dunes both stand on them. Match OceanWorld.Shelf.
float3 Shelf(float3 r, float3 s, float land, float world, float pixel)
{
    float3 broad = float3((land-_Geology[(int)world].x)*244,0,0);
    if (pixel < 1080)
    {
        float bay = Field(s*.00047)-.5;
        broad.y = bay*(1-smoothstep(320,1080,pixel));
        [branch] if (pixel<430)
            broad.z = (Field(r*.00115+float3(19,37,61)+.5*bay)-.5)*(1-smoothstep(115,430,pixel));
    }
    return broad;
}

// Match OceanWorld.Strata. Suppress each noise band as its
// features become smaller than the footprint of a display pixel.
float Strata(float3 q, float3 r, float3 s, float3 broad, float world, float pixel, float3 district)
{
    float4 g = _Geology[(int)world];
    float basin=0, ridge=0;
    // Apply the regional processes once, after resolving visible detail.
    // Multiple returns duplicate their full branch tree in the Metal shader.
    float elevation = broad.x+48*broad.y+67*broad.z;
    if (pixel < 140)
    {
        basin = Field(s*.0042)-.5;
        elevation += 39*basin*(1-smoothstep(35,140,pixel));
        if (pixel < 42)
        {
            ridge = Field(q*.0151)-.5;
            float fine = 1-smoothstep(4,15,pixel);
            float scree = 0;
            [branch] if (fine>0) scree=Field(q*.048)-.5;
            float top = elevation+15*ridge+3*fine*scree;
            float ribs = top+12*(.19-abs(ridge+.33*basin));
            float bed = top/max(1,g.w);
            float terrace = (floor(bed)+smoothstep(.28,.72,frac(bed)))*g.w+1.35*basin+.38*fine*scree;
            elevation = lerp(lerp(ribs,terrace,g.z),elevation,smoothstep(10,42,pixel));
        }
    }
    return Relief(q,r,s,elevation,pixel,g,basin,ridge,district);
}

// Match OceanWorld.Survey. Share is how far the sand sea has replaced the
// older ground, and cover how much of that is sand.
float Ground(float3 q, float land, float world, float footprint, DunePoint at,
    out float3 district, out float share, out float cover)
{
    float3 r = RotateBand(q), s = RotateBand(r);
    float pixel = footprint*_TerrainDomain[(int)world].w;
    float3 broad = Shelf(r,s,land,world,pixel);
    district = District(q,r,s);
    share = cover = 0;
    float h = 0, dunes = 0;
    [branch] if (world==1 && district.z>.125)
    {
        share = DuneShare(district,at);
        [branch] if (share>0) dunes = Dunes(at,r,s,broad,_Geology[1].y,footprint,cover);
    }
    // Deep in the sand sea nothing of the older ground shows.
    [branch] if (share<1) h = Strata(q,r,s,broad,world,pixel,district);
    return lerp(h,dunes,share);
}

float Ground(float3 q, float land, float world, float footprint, out float3 district)
{
    float4 domain = _TerrainDomain[(int)world];
    DunePoint at = (DunePoint)0;
    [branch] if (world==1) at = DuneSphere((q-domain.xyz)/domain.w);
    float share, cover;
    return Ground(q,land,world,footprint,at,district,share,cover);
}

float Ground(float3 q, float land, float world, float footprint)
{
    float3 district;
    return Ground(q,land,world,footprint,district);
}

float3 TerrainPalette(float land, float height, float detail, float world)
{
    float3 rock = lerp(float3(.085,.104,.116),float3(.26,.248,.198),land);
    float chalk = smoothstep(.15,.80,.50*detail+.56*land+.084*smoothstep(12,81,height));
    float3 minerals = _RockMineral[(int)world].rgb;
    float3 albedo = lerp(rock,lerp(float3(.34,.094,.025),float3(.71,.51,.29),chalk),Biome(world));
    float strata = .86 + .22*detail + .17*smoothstep(8,62,height);
    return albedo*max(minerals,.58)*strata + float3(.025,.022,.018);
}

// Wind strips the rime from exposed faces. Fine deposits on the flats
// scatter a broader spectrum than the blue-grey slate underneath.
float3 FrostedStone(float3 rock, float deposit)
{
    float value = dot(rock,float3(.31,.57,.12));
    float3 slate = float3(.54,.71,.81)*value;
    float3 powder = float3(.61,.76,.83)*(.29+.73*value);
    return lerp(slate,powder,deposit);
}

float3 RegionalPalette(float3 q, float3 rock, float height, float world, float3 d)
{
    float3 s = RotateBand(RotateBand(q));
    float veins = Field(s*.00046);
    float3 basalt = rock*float3(.45,.54,.67)+float3(.018,.017,.024);
    float3 oxides = rock*float3(1.22,.72,.45)+float3(.079,.026,.01);
    float3 brine = lerp(float3(.32,.39,.40),float3(.76,.77,.68),veins);
    float3 quartz = lerp(float3(.33,.164,.065),float3(.70,.46,.24),veins);
    // Keep the local mineral spectrum through transitions in deposition.
    quartz = lerp(2.1*rock*float3(1.26,1.10,.86),quartz,smoothstep(.13,.28,rock.r-rock.b));
    rock = lerp(rock,basalt,smoothstep(.06,.32,-d.x));
    rock = lerp(rock,oxides,smoothstep(.08,.32,-d.y)*.86);
    rock = lerp(rock,brine,smoothstep(.10,.30,-d.z)*(1-smoothstep(5,22,abs(height)))*.88);
    rock = lerp(rock,float3(.59,.60,.64),smoothstep(.07,.25,d.y)*smoothstep(53,124,height));
    rock = lerp(rock,quartz,smoothstep(.09,.32,d.z)*.86);
    rock = lerp(rock,rock.bgr*float3(.74,.87,.90),smoothstep(.09,.30,d.x)*.63);
    if (world>2.5)
        rock = FrostedStone(rock,saturate(.32+.51*veins+.18*smoothstep(1,28,height)));
    return rock*(.78+.4*veins);
}

float3 RegionalPalette(float3 q, float3 rock, float height, float world)
{
    float3 r=RotateBand(q);
    return RegionalPalette(q,rock,height,world,District(q,r,RotateBand(r)));
}

// Filter metre-scale texture at the same footprint on both sides of the
// mesh-to-planet handover. A planet is too wide for a float: measured from its
// middle the rock shakes by a hand's breadth at every step. So the offset is
// from the ship, in domain metres, and the phase brings it to the planet frame.
float3 Bedrock(float3 q, float3 rock, float height, float footprint)
{
    [branch] if (footprint >= 189) return rock;
    float3 p = RotateBand(q);
    // Irregular erosion cuts through several differently oriented layers.
    // Random channels carry grit. Cellular distance alone reads as paving.
    float mip = clamp(log2(max(.125,footprint)*.26),0,5);
    float4 vein = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/547+_BedrockPhase[0].xyz,mip);
    float3 r = RotateBand(p);
    float4 strata = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        r/152+_BedrockPhase[1].xyz + .089*vein.arg,min(mip+.21,5));
    float4 grit = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        q.zxy/69+_BedrockPhase[2].xyz + .064*strata.rag,clamp(log2(max(.5,footprint)*.66),0,5));
    float4 sand = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        r.zxy/25+_BedrockPhase[3].xyz + .073*grit.rar,clamp(log2(max(.25,footprint)*1.73),0,5));
    float wave = .51*vein.r+.26*strata.a+.23*grit.r;
    float faults = (1-smoothstep(.019,.081,abs(.5-wave)))*smoothstep(.42,.66,strata.r);
    float slip = .058*height+1.23*vein.a+.31*strata.r+.17*grit.a;
    float bedding = (1-smoothstep(.012,.121,abs(frac(slip)-.5)))*(1-smoothstep(2,24,footprint));
    float material = .92+.42*(vein.a-.5)+.53*(strata.r-.5)+.72*(grit.a-.5)+.75*(sand.r-.5);
    float scale = max(.31,material-.16*faults-.079*bedding);
    float3 stain = lerp(float3(.76,.66,.58),float3(1.12,1.14,1.18),smoothstep(.25,.72,wave));
    return rock*lerp(scale*stain,1,smoothstep(13,189,footprint));
}

#endif
