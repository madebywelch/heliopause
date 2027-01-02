#ifndef HELIOPAUSE_LODES
#define HELIOPAUSE_LODES

// Bodies of ore as Lode.cs defines them, and the colour that the large ones
// give to whole hillsides. The first _LodeMains entries are the main bodies.
TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);
int _LodeCount, _LodeMains;
float4 _LodePlace[14];  // Ship-centred metres, height above datum, half thickness
float4 _LodePlane[14];  // Normal and seed
float4 _LodeKind[14];   // Reach, ore, reach down the dip, form with richness in its fraction
float4 _LodeTrail[14];  // Downhill grade in x and z, waviness of a sheet or metres of rotten rock around a pod, strength
float _BlackSand;
float4 _OilSeep; // Ship-relative east and north, wet radius, known vent

// La Brea. A ragged apron of bitumen remains after the wet skin recedes.
// Shade the existing floor so a cut cannot leave a disc hanging in midair.
float SeepFilm(float2 at, float up, float printDepth, float packing,
               inout float3 albedo, inout float gloss, inout float3 normal)
{
    float2 q = at-_OilSeep.xy;
    [branch] if (_OilSeep.w==0 || dot(q,q)>81 || up<.58) return 0;
    float broad = Field(float3(q*1.3,2));
    float fine = Field(float3(q*6,7));
    float d = length(q)*(.85+.24*broad+.06*fine);
    float stain = (1-smoothstep(3.05,4.6,d))*smoothstep(.58,.88,up);
    float track = saturate(max(-printDepth*65,packing*1.6))*(1-smoothstep(4,8,d));
    albedo *= 1-max(stain*(.91-.18*fine),track*.97);
    float wet = (1-smoothstep(_OilSeep.z-.09,_OilSeep.z,d))*smoothstep(.78,.96,up);
    [branch] if (wet>0)
    {
        // A slow gas dome collapses into one spreading ring.
        float t = frac(_Time.y*.21);
        float2 vent = q-float2(.72,-.53);
        float r = length(vent);
        float size = .19*smoothstep(0,.68,t);
        float dome = smoothstep(0,.07,size)*(1-smoothstep(.68,.74,t))
                   * (1-smoothstep(.78,1,r/max(.001,size)));
        float ring = (r-.16-max(0,t-.68)*1.2)*22;
        float wave = ring*exp(-ring*ring)*smoothstep(.64,.73,t)*(1-smoothstep(.75,1,t));
        float2 slope = (.85*dome+.34*wave)*vent/max(.03,r);
        slope += .055*(float2(broad,fine)-.5)+.12*normal.xz;
        normal = normalize(lerp(normal,float3(slope.x,1,slope.y),wet));
        albedo = lerp(albedo,float3(.004,.0028,.0035)*(.68+.65*broad),wet);
        gloss = lerp(gloss,1,wet);
    }
    return wet;
}

// One row for each ore, in the order of Matter from Quartz on. The last row is
// the red layered rock that carries the rare earths on Rime.
static const int OreRows = 20;
struct OreLook
{
    bool graphite, iron, rubble, body;
    float hollow;   // How near a joint of a broken body lies, 1 in its groove
    float4 pale;    // Rock, and its gloss
    float4 dark;    // The other rock in its bands, and how banded it is
    float4 metal;   // Ore mineral, and its share of the rock
    float4 stain;   // What weather makes of it, and how much of that
    float4 build;   // Metallic shine (below 0 for fire that turns with the eye), grain in metres, bands in a metre, pores
    float4 bloom;   // Bright crust, and its share
    float4 habit;   // Large crystals, glitter of small faces, second hue of the crust, loose chips
    float4 roof;    // Ground above the body, and how much of it is this instead of stain
};

static const float4 OreTable[OreRows*8] = {
    // Quartz reef
    float4(.66,.645,.60,.38), float4(.46,.435,.39,.18), float4(.11,.055,.028,.05), float4(.290,.160,.080,.55),
    float4(.15,.006,3,.05), float4(.40,.20,.06,.06), float4(0,.30,0,.9), float4(.40,.33,.24,.5),
    // Copper
    float4(.40,.345,.26,.22), float4(.21,.155,.105,.25), float4(.52,.35,.095,.22), float4(.200,.094,.050,.80),
    float4(.80,.006,4,.22), float4(.020,.235,.140,.60), float4(0,.12,.85,.55), float4(.62,.57,.47,.62),
    // Banded iron
    float4(.115,.110,.118,.50), float4(.222,.056,.034,1), float4(.24,.235,.25,.34), float4(.190,.092,.058,.42),
    float4(.85,.006,11,.04), float4(.33,.125,.05,.10), float4(0,.25,0,.65), float4(.085,.060,.058,.45),
    // Gold in quartz
    float4(.66,.63,.57,.38), float4(.36,.35,.33,.40), float4(.95,.62,.13,.030), float4(.250,.128,.060,.75),
    float4(1,.0032,9,.18), float4(.38,.19,.055,.12), float4(0,.30,0,.9), float4(.39,.31,.21,.5),
    // Bauxite
    float4(.36,.115,.052,.06), float4(.60,.44,.33,.22), float4(.42,.16,.075,.30), float4(.270,.115,.062,.45),
    float4(0,.010,5,.35), float4(.62,.50,.41,.16), float4(0,0,0,.8), float4(.46,.27,.19,.30),
    // Black sand
    float4(.030,.027,.037,.45), float4(.30,.25,.18,.5), float4(.10,.09,.13,.30), float4(.05,.04,.045,.2),
    float4(.5,.002,40,0), float4(0,0,0,0), float4(0,.5,0,0), float4(.05,.045,.06,1),
    // Graphite schist
    float4(.046,.054,.066,.72), float4(.012,.016,.023,.88), float4(.31,.34,.38,.40), float4(.071,.079,.089,.34),
    float4(.78,.009,18,.02), float4(.19,.18,.16,.04), float4(0,.35,0,.55), float4(.086,.091,.100,.85),
    // Zinc and lead under a gossan
    float4(.185,.076,.032,.16), float4(.080,.029,.021,.25), float4(.34,.33,.35,.09), float4(.300,.170,.070,.55),
    float4(.85,.005,3,1), float4(.46,.26,.055,.38), float4(0,.08,0,.6), float4(.115,.045,.026,.6),
    // Nickel laterite
    float4(.150,.040,.022,.14), float4(.048,.025,.019,.35), float4(.035,.040,.065,.12), float4(.185,.072,.042,.5),
    float4(.1,.008,3,.55), float4(.115,.33,.12,.17), float4(0,0,0,.7), float4(.085,.046,.034,.42),
    // Tin greisen
    float4(.46,.455,.42,.32), float4(.29,.285,.265,.25), float4(.070,.034,.018,.16), float4(.145,.125,.115,.25),
    float4(.38,.011,5,.04), float4(.50,.49,.46,.1), float4(0,.9,0,.7), float4(.66,.65,.61,.7),
    // Lithium pegmatite
    float4(.66,.645,.595,.42), float4(.64,.53,.475,.10), float4(.50,.52,.47,.05), float4(.235,.180,.125,.18),
    float4(.35,.06,.4,0), float4(.50,.565,.45,.25), float4(1,.45,0,.9), float4(.52,.49,.44,.75),
    // Silver and cobalt
    float4(.60,.58,.53,.30), float4(.235,.235,.245,.35), float4(.88,.88,.85,.13), float4(.15,.12,.105,.35),
    float4(1,.004,7,.05), float4(.53,.060,.19,.32), float4(0,.15,0,.6), float4(.30,.245,.235,.7),
    // Uranium
    float4(.52,.40,.255,.08), float4(.40,.265,.145,.45), float4(.042,.038,.036,.10), float4(.40,.205,.08,.35),
    float4(.25,.009,5,.05), float4(.66,.49,.040,.42), float4(0,.05,0,.5), float4(.50,.39,.17,.7),
    // Chromite
    float4(.44,.44,.415,.24), float4(.013,.013,.015,1), float4(.045,.044,.050,.30), float4(.19,.16,.13,.18),
    float4(.35,.004,2.6,0), float4(0,0,0,0), float4(0,.20,0,.45), float4(.21,.205,.195,.7),
    // Opal
    float4(.30,.335,.36,.72), float4(.185,.20,.205,.25), float4(.34,.38,.40,.10), float4(.36,.17,.065,.30),
    float4(-1,.030,3,0), float4(.52,.52,.49,.15), float4(0,.03,0,.8), float4(.50,.385,.255,.6),
    // Meteoric iron
    float4(.060,.052,.048,.62), float4(.115,.050,.026,.15), float4(.48,.47,.46,.035), float4(.150,.075,.040,.22),
    float4(1,.009,2,.30), float4(0,0,0,0), float4(-1,.04,0,.10), float4(.16,.10,.065,.3),
    // Rare earths in carbonatite
    float4(.64,.575,.46,.16), float4(.150,.080,.040,.28), float4(.44,.25,.115,.16), float4(.155,.070,.030,.55),
    float4(.15,.020,3,.12), float4(.56,.33,.12,.2), float4(0,.15,0,.7), float4(.70,.63,.50,.50),
    // Platinum metals
    float4(.21,.21,.205,.30), float4(.085,.085,.085,.4), float4(.46,.335,.165,.09), float4(.21,.105,.045,.45),
    float4(.9,.006,5,0), float4(0,0,0,0), float4(0,.35,0,.4), float4(.17,.145,.12,.6),
    // Kimberlite
    float4(.115,.145,.155,.10), float4(.35,.27,.115,.20), float4(.30,.010,.018,.10), float4(.39,.265,.09,.55),
    float4(.25,.007,1.2,.12), float4(.075,.30,.055,.10), float4(0,.05,0,.7), float4(.17,.195,.19,.34),
    // Eudialyte rock on Rime
    float4(.50,.50,.475,.30), float4(.020,.020,.024,1), float4(.42,.035,.060,.34), float4(.24,.105,.06,.18),
    float4(.10,.010,.9,0), float4(.45,.05,.075,.18), float4(.15,.25,0,.6), float4(.21,.10,.10,.6)
};

OreLook Look(float ore)
{
    int row = clamp((int)(ore-3.5),0,OreRows-2);
    if (row==16 && _WorldVariant>2.5) row = OreRows-1;
    OreLook o;
    o.graphite = row==6;
    o.iron = row==2;
    // Shards.cs adds a quarter to loose copper and iron and .4 to the skin of a standing body.
    o.rubble = frac(ore)>.1 && frac(ore)<.3;
    o.body = frac(ore)>.3;
    o.hollow = 0;
    row *= 8;
    o.pale = OreTable[row]; o.dark = OreTable[row+1]; o.metal = OreTable[row+2]; o.stain = OreTable[row+3];
    o.build = OreTable[row+4]; o.bloom = OreTable[row+5]; o.habit = OreTable[row+6]; o.roof = OreTable[row+7];
    return o;
}

float4 Mineral(float3 p, float cell, float footprint)
{
    return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/cell,log2(max(1,footprint*48/cell)));
}

// Smooth masses from a quarter to a twenty-fourth of the cell in r and a. The
// cells of Mineral are round, and on open ground they look like dots.
float4 Masses(float3 p, float cell, float footprint)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,p/cell,log2(max(1,footprint*48/cell)));
}

// Thin branching lines where a mass crosses its mean, and their average once
// they are finer than a pixel.
float Veinlets(float mass, float width, float fineness)
{
    return lerp(1-smoothstep(0,width,abs(mass-.5)),.16,smoothstep(.006,.024,fineness));
}

void LodeAxes(float3 n, out float3 along, out float3 dip)
{
    along = dot(n.xz,n.xz)>1e-5 ? normalize(float3(n.z,0,-n.x)) : float3(1,0,0);
    dip = cross(n,along);
    if (dip.y>0) dip = -dip;
}

float LodeRim(float2 p, float seed)
{
    float turn = atan2(p.y,p.x);
    return 1+.13*sin(turn*2+seed*19)+.08*sin(turn*3+seed*41)+.05*sin(turn*7+seed*73);
}

// Gold and tin lie in a sheaf of cracks.
float LodeStrands(float ore) { return ore==13 ? 2 : ore==7 ? 1 : 0; }

// The middle and the half thickness of a sheet. Mirrors Lode.Across.
float LodeAcross(int i, float3 q, out float thickness, out float2 uv)
{
    float4 plane = _LodePlane[i], kind = _LodeKind[i];
    float3 along, dip;
    LodeAxes(plane.xyz,along,dip);
    float seed = plane.w, slow = max(1,kind.x/68), wide = _LodePlace[i].w;
    uv = float2(dot(q,along),dot(q,dip));
    float a = uv.x/slow, b = uv.y/slow;
    float bend = 1.1*sin(a*.071+seed*6)+.55*sin(b*.113+a*.049+seed*17)+.16*sin(a*.53-b*.37+seed*29)
        +.9*clamp(9*sin(a*.083+seed*47),-1,1);
    float swell = .62+.38*sin(a*.19+seed*11)*sin(b*.157+seed*23)+.16*sin(a*.83+b*.61);
    thickness = wide*swell*(1-smoothstep(.72,1,length(uv/float2(kind.x,kind.z))));
    float w = dot(q,plane.xyz)-bend*_LodeTrail[i].z*slow, strands = LodeStrands(kind.y);
    if (strands==0) return w;
    float fork = (.8+2.6*wide)*(1+.8*sin(a*.13+seed*37));
    return w-fork*clamp(round(w/fork),-strands,strands);
}

// Metres to the skin of a pod or a pipe, below zero inside. Mirrors Lode.Gap.
float LodeSolid(int i, float3 q)
{
    float4 plane = _LodePlane[i], kind = _LodeKind[i];
    float rim = LodeRim(q.xz,plane.w), wide = _LodePlace[i].w;
    if (kind.w>=2) return max(length(q.xz)*rim-wide*(1-.75*saturate(-q.y/kind.z)),max(q.y,-kind.z-q.y));
    float3 along, dip;
    LodeAxes(plane.xyz,along,dip);
    float3 s = float3(kind.x,wide,kind.z), t = float3(dot(q,along)*rim,dot(q,plane.xyz),dot(q,dip)*rim)/s;
    float k = length(t);
    return k*(k-1)/max(1e-5,length(t/s));
}

// A stock bleaches up to 150 m of soil. Scaling the repeating 31.25 m
// mineral tile by that much stamps rows of holes across the whole hill.
// Break the edge in metres relative to the body, shared by both meshes.
// Smaller halos keep the mineral grain that follows the exposed ore.
float LodeStainCover(float3 q, float gap, float halo, float grain)
{
    [branch] if (halo>32)
    {
        float broad = Field(RotateBand(q)/73);
        float fine = Field(q/23);
        grain = .68*broad+.32*fine;
    }
    return 1-smoothstep(-.2*halo,halo,gap+halo*2*(grain-.5));
}

// Share of the ground that a blanket covers. Mirrors Lode.Cover.
float LodeCover(int i, float2 p)
{
    float seed = _LodePlane[i].w, reach = _LodeKind[i].x, r = length(p)*LodeRim(p,seed)/reach;
    float patches = sin(p.x*.021+seed*31)*sin(p.y*.017+seed*47)+.5*sin(p.x*.047-p.y*.039+seed*7);
    return smoothstep(-.25,.35,1.5*(1-r)+.55*patches)*(1-smoothstep(.8,1,length(p)/reach));
}

// Ground over a stock, a pipe or a blanket. Rain has drawn the iron out of the
// rim and left pale clay, a yellow belt lies inside it, and rust is thickest
// over the middle. The noise tears the belts, so nothing in it is a ring.
float3 RoofColor(OreLook o, float form, float r, float4 wide, float4 mid, float4 fine, float footprint, float steep, out float core)
{
    float torn = 2.0*(wide.r-.5)+1.3*(mid.r-.5)+.5*(fine.r-.5);
    core = saturate(1.15-1.25*r+torn);
    float3 rust = o.stain.rgb*(.62+.76*fine.r), clay = o.roof.rgb*(.80+.40*fine.a);
    float3 belt = lerp(clay,(rust+clay)*float3(.66,.55,.36),smoothstep(.12,.48,core+.7*(mid.a-.5)+.35*(fine.a-.5)));
    belt = lerp(belt,rust,smoothstep(.42,.84,core+.8*(mid.r-.5)+.4*(fine.r-.5)));
    // Laterite has no rings. Its crust and its clay lie in patches.
    if (form>=3) belt = lerp(rust,clay,.9*smoothstep(.55-.3*o.roof.a,.82-.3*o.roof.a,.5+1.6*(.4*wide.a+.35*mid.r+.25*fine.r-.5)));
    // Bright crust follows the cracks, and shows best where a bank cuts them.
    float lines = Veinlets(fine.a+.25*(fine.r-.5),.020,footprint/3.125);
    float crust = o.bloom.a*lines*smoothstep(.44,.62,.6*mid.a+.4*fine.r)*(form>=3 ? lerp(.45,1.6,steep) : core);
    crust += .30*o.bloom.a*core*step(form,2.5)*smoothstep(.50,.68,.55*mid.a+.45*fine.r);
    return lerp(belt,o.bloom.rgb*(.42+.6*fine.r),saturate(1.2*crust));
}

// Beds of a thick body as they cross the land, from the ledge to the ridge. A
// bed narrower than two pixels gives way to its mean, and the belts of beds
// that a pilot sees differ in width and strength along the ridge.
float3 BedColor(OreLook o, float across, float along, float4 mid, float4 fine, float footprint)
{
    float beds = across+9*(mid.r-.5)+1.4*(fine.r-.5);
    float thin = lerp(.5,smoothstep(.25,.75,.5+.5*sin(beds*2.1)),1-smoothstep(.4,1.4,footprint));
    float middle = lerp(.5,smoothstep(.25,.75,.5+.5*sin(beds*.71+1.7*sin(along*.011))),1-smoothstep(1.5,4,footprint));
    float broad = smoothstep(.15,.85,.5+.5*sin(beds*.19+2*sin(along*.0047)+.7*sin(along*.013)));
    float belt = .16*thin+.34*middle*(.6+.8*mid.a)+.50*broad;
    return lerp(o.pale.rgb,o.dark.rgb,lerp(.45,smoothstep(.22,.74,belt),o.dark.a))*(.70+.60*lerp(fine.r,mid.r,.5));
}

// Metres from this point to the nearest ground that the body can colour. Most
// of the land around a long bed is far from it, and stops here.
float LodeGap(int i, float3 q)
{
    float4 kind = _LodeKind[i], place = _LodePlace[i];
    float flatness = abs(_LodePlane[i].y), gap = max(abs(q.x),abs(q.z));
    if (kind.w>=3) return gap-kind.x;
    if (kind.w>=2) return gap-1.35*place.w-_LodeTrail[i].z;
    if (kind.w>=1) return gap-1.35*max(kind.x,kind.z*flatness)-_LodeTrail[i].z;
    float swing = 1.2*place.w+2.8*_LodeTrail[i].z*max(1,kind.x/68)+1.8*LodeStrands(kind.y)*(.8+2.6*place.w);
    return max(gap-max(kind.x,kind.z*flatness),abs(dot(q,_LodePlane[i].xyz)))-swing;
}

// Main bodies on the hills, for the regional ground and everything beyond the
// reach of the close detail. Costs one compare where no body is near.
float3 HillStain(float3 rock, float3 p, float2 xz, float h, float footprint, float3 normal)
{
    float nearest = 1e9;
    [loop] for (int k=0; k<min(_LodeMains,5); ++k)
        nearest = min(nearest,LodeGap(k,float3(xz.x,h,xz.y)-_LodePlace[k].xyz));
    if (nearest>140) return rock;
    float4 wide = Masses(p,250,footprint), fine = Masses(p.yzx+8*(wide.rga-.5),3.125,footprint);
    float4 mid = Masses(p.zxy+6*(wide.a-.5)+2.4*(fine.rar-.5),31.25,footprint);
    fine = lerp(fine,.5,.7*smoothstep(.05,.18,footprint));
    float value = dot(rock,float3(.30,.59,.11));
    [loop] for (int i=0; i<min(_LodeMains,5); ++i)
    {
        float3 q = float3(xz.x,h,xz.y)-_LodePlace[i].xyz;
        float show = _LodeTrail[i].w, form = _LodeKind[i].w;
        if (LodeGap(i,q)>140) continue;
        OreLook o = Look(_LodeKind[i].y);
        if (form>=1)
        {
            float core, gap = form<3 ? LodeSolid(i,q) : 0, halo = max(2,_LodeTrail[i].z);
            float cover = form>=3 ? LodeCover(i,q.xz) : LodeStainCover(q,gap,halo,mid.r);
            float3 roof = RoofColor(o,form,length(q.xz)/_LodeKind[i].x,wide,mid,fine,footprint,1-normal.y,core);
            float bare = (form>=3 ? cover : 1-smoothstep(-2,.3,gap))*smoothstep(.49,.66,.5*mid.r+.3*wide.r+.2*fine.r+.05*core);
            roof = lerp(roof,lerp(o.pale.rgb,o.dark.rgb,.5)*.8,.8*bare);
            // The same tile's alpha would stamp its repeat back onto the edge.
            float edge = halo>32 ? .5 : mid.a;
            rock = lerp(rock,roof*(.78+.8*value),.94*show*smoothstep(.12,.60,cover+.9*(edge-.5)*cover));
            continue;
        }
        float thickness;
        float2 uv;
        float across = LodeAcross(i,q,thickness,uv), away = abs(across);
        // A thin bed still shows as a line while it is wider than a pixel.
        float inside = (1-smoothstep(thickness*.9,thickness*1.06+footprint*1.5,away))*saturate(thickness/max(.2,footprint));
        // Red scree covers the slope below and hides the foot of the ridge.
        float below = step(0,across*dot(_LodeTrail[i].xy,_LodePlane[i].xz));
        float run = max(0,away-thickness);
        float scree = exp(-run/(min(130,1.6*thickness+20)*lerp(.30,1,below)))*step(.02,thickness)
            *smoothstep(.42,.60,.6*mid.r+.4*wide.a+.22*exp(-run/12));
        rock = lerp(rock,o.stain.rgb*(.62+1.3*value),.85*scree*(1-inside)*show*saturate(thickness/6)*saturate(.35+o.stain.a));
        float3 face = BedColor(o,across,uv.x,mid,fine,footprint);
        rock = lerp(rock,lerp(face,o.stain.rgb,.25+.35*o.stain.a*smoothstep(.45,.58,wide.a)),inside*show*(.60+.35*smoothstep(.98,.86,normal.y)));
    }
    return rock;
}

// Where the storm line keeps its heavy grains. Mirrors Strata.Sand.
float BlackSand(float3 q, float h)
{
    if (h>4.6 || h<.1 || _BlackSand<=0) return 0;
    return _BlackSand*smoothstep(.57,.64,Field(q*.00042+float3(7,31,3)))*smoothstep(.1,.5,h)*(1-smoothstep(1.9,4.2,h));
}

static const float MeanSandCover = .77;
bool BroadSand() { return _WorldVariant==1 || _WorldVariant==2; }

// Each storm left one lamina, and they follow the height of its waves.
float SandLaminae(float3 p, float h, float footprint)
{
    const float cell = 20;
    if (!BroadSand())
    {
        // A level slice of the tile repeats every 20 m, which a pilot sees as a grid.
        // Cut it at a slant and let the cut wander in depth. The place wraps at 4 km,
        // so 250 m must divide that and the turn has to stay in steps of 1/200.
        p.y += 40*(Masses(p,250,footprint).r-.5);
        p = p.x*float3(.905,.385,.185)+p.y*float3(.42,-.875,-.24)+p.z*float3(.07,.29,-.955);
    }
    float4 swash = Masses(p,cell,footprint);
    float phase = h*3.1+2.6*(swash.r-.5)+1.1*(swash.a-.5);
    float line3 = smoothstep(.18,.62,abs(frac(phase)*2-1)), thin = smoothstep(.25,.7,abs(frac(phase*4.3)*2-1));
    // Wind has blown pale sand over parts of every layer.
    float swept = smoothstep(.36,.54,swash.a+.4*(swash.r-.5));
    float cover = lerp(saturate(.60+.45*line3+.20*thin),.94,smoothstep(.02,.16,footprint))*(.62+.38*swept);
    // On Ochre and Lumen the 20 m swash repeats across broad beaches.
    // As several tiles fit in view, use their mean cover on both meshes.
    if (BroadSand())
        cover = lerp(cover,MeanSandCover,smoothstep(4*cell,5*cell,footprint*_ScreenParams.y));
    return cover;
}
#endif
