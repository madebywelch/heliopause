#ifndef HELIOPAUSE_HIGHLAND
#define HELIOPAUSE_HIGHLAND
// What Vesper's slopes are made of, from a few metres off to the horizon. The
// contact mesh, the ranges and the painted planet all read it, so no seam
// shows where one hands over to the next.

// Metres of ground, rise over the valley, slope. The normal is the real one.
struct Slope { float height, rise, flow, cut, steep, hollow; float3 held; };

Slope SlopeOf(Upland u, float3 normal)
{
    Slope s;
    s.height = u.height; s.rise = LifeHeight(u.rise); s.flow = u.flow; s.cut = u.cut;
    s.hollow = u.hollow; s.steep = normal.y; s.held = HeldSlope(normal);
    return s;
}

// The survey gives q on the sea-level sphere. Lift the rock volume along
// the local radius so a vertical face crosses fresh material at every height.
// Keep climate and plant placement on the survey coordinates.
float3 HighlandStonePoint(float3 q, float height)
{
    float3 radial = q-_TerrainDomain[0].xyz;
    radial.y += _TerrainDomain[0].w*_WorldShape[0].x;
    return q+radial*(height/_WorldShape[0].x);
}

// Dark slate, darker where water runs over it. Beds and joints break it up.
float3 WetRock(float3 q, Slope s, float detail, float footprint)
{
    float grain = lerp(Field(HighlandStonePoint(q,s.height)*.0023),.5,smoothstep(120,420,footprint));
    float3 stone = lerp(float3(.040,.045,.050),float3(.118,.112,.100),.55*detail+.45*grain);
    float bed = .5, cliff = .5;
    [branch] if (footprint<60) bed = lerp(Field(float3(q.xz*.003,s.height*.045+2.6*grain)),.5,smoothstep(14,60,footprint));
    // Thick beds still band a face ten kilometres off.
    [branch] if (footprint<150) cliff = lerp(Field(float3(q.zx*.0009,s.height*.017+1.7*grain)),.5,smoothstep(50,150,footprint));
    stone *= float3(.84,.96,1.06)*(.72+.56*bed)*(.70+.60*cliff);
    float seep = saturate(-1.5*s.cut)*(1-smoothstep(.60,.86,s.steep));
    stone *= 1-.48*seep;
    // Weathered crests are paler, with lichen.
    stone = lerp(stone,float3(.158,.156,.132),.45*smoothstep(.15,.9,s.cut)*smoothstep(.55,.8,s.steep));
    return stone;
}

float _SunFloor; // 1 from land 4 on, from IslandStream.cs

// Beds reshapes the height before it reaches the survey. Read the face
// from its resulting normal, not a second set of fixed altitude contours.
// A concave break in grade traps chips, except where a stream clears them.
float CliffToe(Slope s)
{
    return smoothstep(.012,.085,s.hollow-.036*s.cut)*smoothstep(.68,.83,s.steep)
        *(1-smoothstep(.90,.978,s.steep))*(1-smoothstep(.08,.48,s.flow));
}

// RGB is dry stone or darker washed material, alpha its share of the slope.
// Use the sea-level position for long joints that continue down a wall.
// The finer courses cross them in height, dipping gently around each spur.
float4 CliffStone(float3 q, Slope s, float footprint)
{
    float toe = CliffToe(s);
    float bare = 1-smoothstep(.70,.91,s.steep-.065*s.cut+.12*max(0,s.hollow));
    float share = max(bare,.83*toe)*smoothstep(1.8,5,s.height)
        *(1-smoothstep(.25,.60,s.flow))*(1-smoothstep(14,38,footprint));
    [branch] if (share<=0) return 0;

    float3 at = RotateBand(q)/_TerrainDomain[0].w;
    float block = Field(at/24)-.5;
    float fold = Field(at/175)-.5;
    float level = s.height+14*fold+2*block;
    float bed = lerp(Field(float3(at.xz/55,level/9)),.5,smoothstep(3,12,footprint));
    float fracture = 0, seam = 0;
    [branch] if (footprint<6)
    {
        float seen = 1-smoothstep(1,6,footprint);
        float joint = Field(at/6+level*float3(.008,-.015,.006));
        fracture = seen*(1-smoothstep(.18,.39,joint))*smoothstep(.28,.64,bed-block);
        seam = (1-smoothstep(.7,2.5,footprint))*(Field(float3(at.zy/14,level/2.3))-.5);
    }
    float washed = smoothstep(.05,.58,-s.cut-.53*block+.32*fracture);
    float pale = smoothstep(.20,.79,bed+.36*block+.38*seam+.12*s.cut);
    float3 stone = lerp(float3(.092,.065,.051),float3(.335,.235,.149),pale);
    stone *= (1+.54*block+.44*seam)*(1-.56*fracture);
    stone = lerp(stone,float3(.194,.154,.112)*(1+.58*seam+.4*block),toe);
    // A charcoal cap above nine 64 m beds from the local valley floor.
    // Bend the contact with the courses and keep their joints and wet streaks.
    float dip = 96*fold+12*block;
    float cap = smoothstep(LifeHeight(544-dip),LifeHeight(608-dip),s.rise);
    stone *= lerp(float3(1,1,1),float3(.22,.32,.54),cap);
    return float4(stone*(1-.50*washed),share);
}

// Short floods sort what they carry onto a hot dry plain. Pebbles stay on the
// apron and close into a dark pavement (x), pale silt settles on the low grades
// beyond (y), and damp silt darkens the channels (z). Wet country stays out. Broken
// is a field of about 50 m that makes lobes of the edge between the two.
static const float3 SunPavement = float3(.108,.098,.086), SunFines = float3(.400,.335,.245);
static const float3 SunDamp = float3(.084,.075,.061);
float3 SunFloor(Slope s, float4 region, float heat, float broken)
{
    float dry = heat*smoothstep(.20,.80,region.x)*smoothstep(1.5,4,s.height);
    float drained = (1-smoothstep(.35,.75,s.flow))*(1-smoothstep(.35,.90,-s.cut));
    float grade = sqrt(max(0,1/max(.01,s.steep*s.steep)-1));
    float apron = smoothstep(.035,.105,grade+.07*(broken-.5));
    dry *= 1-smoothstep(.45,.75,grade);
    return dry*float3(drained*apron,drained*(1-apron),1-drained);
}

// What rain does to a green hill. The steeper it is the less soil it holds, so
// ribs lie bare first (x). Dry grass stands on the flanks (y) and the wet floors
// of the gullies stay dark (z). Level ground and valley floors keep their turf.
float3 Erosion(float3 q, Slope s, float footprint)
{
    float grade = sqrt(max(0,1/max(.01,s.steep*s.steep)-1));
    // Gentle slopes lose soil first on the dry side of a divide.
    // The survey cut there is only a few hundredths of a full gully.
    float shoulder = smoothstep(.055,.14,grade)*(1-smoothstep(.17,.27,grade));
    float worn = max(smoothstep(.11,.27,grade),.82*shoulder)*smoothstep(4,9.5,s.rise)*(1-smoothstep(25,70,footprint));
    [branch] if (worn<=0) return 0;
    float patch = .5, fine = .5;
    [branch] if (footprint<45) patch = lerp(Field(q*.023),.5,smoothstep(14,45,footprint));
    [branch] if (footprint<12) fine = lerp(Field(q*.083),.5,smoothstep(4,12,footprint));
    float broken = .42*(patch-.5)+.26*(fine-.5);
    float bare = smoothstep(.02,.34,s.cut+broken+.75*(grade-.30));
    float wet = smoothstep(.04,.34,-s.cut+.4*broken);
    [branch] if (shoulder>0)
    {
        float divide = 3*s.cut+broken+.32*(Field(RotateBand(q)*.009)-.5);
        bare = max(bare,shoulder*smoothstep(.085,.29,divide));
        wet = max(wet,shoulder*smoothstep(.04,.24,-divide));
    }
    return worn*float3(bare*(1-wet),1-wet,wet);
}

// Everything but the trees.
float3 OpenSlope(float3 q, Slope s, float footprint, float4 region, float2 bands, float3 cover, float3 erosion, out float3 grit)
{
    float detail = Field(RotateBand(q)*.00027);
    float patch = .5;
    [branch] if (footprint<90) patch = lerp(Field(q*.019),.5,smoothstep(25,90,footprint));
    // One set of mineral bands breaks up stone and turf alike, from a few
    // metres to half a kilometre.
    // Bedrock adds the ship's phase. Supply the displacement from it so
    // the mineral bands stay on the same face when the ship moves.
    float3 offset = HighlandStonePoint(q,s.height)-Domain(_SphereOrigin.xyz,_WorldVariant);
    grit = Bedrock(offset,float3(1,1,1),s.height,footprint);
    // Turf reaches up the gully floors and gives out on the ribs between them.
    // A texel of the far maps averages a face with the ground below it, so
    // the same face looks less steep from there.
    float far = smoothstep(3,30,footprint);
    float hold = smoothstep(.54,.73,s.steep+.10*(patch-.5)-(.05+.09*far)*s.cut-.055*far);
    float3 turf = BiomeTint(region,0,bands,cover)*(.62+.50*detail+.34*(patch-.5));
    turf *= (1-.24*saturate(-s.cut))*lerp(1,grit,.55);
    [branch] if (_SunFloor>.5 && bands.y>0)
    {
        float3 sorted = SunFloor(s,region,bands.y,patch);
        float3 tone = (.72+.34*detail+.22*patch)*lerp(1,grit,.55);
        turf = turf*(1-sorted.x-sorted.y-sorted.z)
            + tone*(SunPavement*sorted.x+SunFines*sorted.y+SunDamp*sorted.z);
    }
    turf = lerp(turf,float3(.112,.114,.050)*(.62+.50*detail+.50*(patch-.5))*lerp(1,grit,.55),.50*erosion.y*(1-bands.y));
    turf *= 1-.42*erosion.z;
    // Thin brown soil, and pale broken stone where the mineral bands are bright.
    float3 thin = lerp(float3(.112,.088,.058),float3(.182,.171,.150),smoothstep(.35,.75,patch))*lerp(1,grit,.8);
    turf = lerp(turf,thin,.78*erosion.x);
    hold *= smoothstep(.6,2.2,s.height);
    float3 ground = turf;
    [branch] if (hold<.999) ground = lerp(WetRock(q,s,detail,footprint)*grit,turf,hold);
    // Rubble fans out of the gullies at the foot of a face.
    float fan = smoothstep(.64,.72,s.steep)*(1-smoothstep(.80,.88,s.steep))*smoothstep(.10,.65,.45*(detail-.3)-s.cut)*smoothstep(10,18,s.rise);
    ground = lerp(ground,float3(.150,.144,.130)*(.75+.5*patch),.62*fan);
    [branch] if (_SunFloor>.5 && s.steep<.98)
    {
        float4 face = CliffStone(q,s,footprint);
        ground = lerp(ground,face.rgb*grit,face.a);
    }
    // Shingle by the sea, and bars of it along the rivers.
    float shore = (1-smoothstep(1.1,2.6+2.2*patch,s.height))*smoothstep(.80,.95,s.steep);
    float bar = smoothstep(.62,.95,s.flow)*smoothstep(.35,.62,patch+.5*(s.flow-.7))*(1-smoothstep(25,90,footprint))*.7;
    float3 shingle = lerp(float3(.118,.112,.098),float3(.235,.212,.168),patch)*lerp(.55,1,smoothstep(.1,1.4,s.height));
    // Keep a damp strip below the dry shingle as the close strand gives
    // way to the regional mesh. Let the local bank vary the high water mark.
    float damp = shore*(1-smoothstep(.38,.84+.65*patch,s.height))*(1-smoothstep(3,12,footprint));
    shingle *= 1-.61*damp;
    ground = lerp(ground,shingle,max(shore,bar*smoothstep(.93,.985,s.steep)));
    // Snow lies where it is cold and not too steep, and blows off the ribs.
    float snow = smoothstep(.36,.84,bands.x+.24*(patch-.5)-.16*s.cut+.10*(detail-.5))*smoothstep(.54,.76,s.steep);
    return lerp(ground,float3(.70,.75,.80),snow);
}

// How far slope and water shift a place toward an opening in the wood.
float GladeSite(float up, float drain) { return 1.6*(1-up)-.12*drain; }

// Bare middle of a glade, and the young trees in and around it. Match Habitat.
float2 Glade(float3 q, float site)
{
    float gap = Field(q*.0173+float3(67,11,29))+site;
    return float2(smoothstep(.62,.67,gap),smoothstep(.54,.62,gap));
}

// The share of ground under crowns, and their mean colour from afar.
float WoodShare(float3 q, Slope s, float4 region, float2 bands, float footprint)
{
    float wild = .5;
    [branch] if (footprint<220) wild = lerp(Field(q*.0061),.5,smoothstep(60,220,footprint));
    float wood = saturate(1.35*region.z+.42*region.y-.55*region.x)*(1-bands.x)*(1-bands.y);
    wood = smoothstep(.22,.55,wood+.55*(wild-.5)-.12*s.cut);
    // Glades stay open until a pixel spans one.
    [branch] if (footprint<36) wood *= 1-.94*Glade(q,GladeSite(s.held.y,max(s.flow,saturate(-s.cut)))).x*(1-smoothstep(12,36,footprint));
    // The last trees stand in the gullies, so the edge of the wood is ragged.
    float limit = s.rise+26*(wild-.5)+11*s.cut;
    return wood*smoothstep(.61,.74,s.steep)*smoothstep(1.2,3,s.height)*(1-smoothstep(58,78,limit))*(1-.8*smoothstep(.7,.95,s.flow));
}

// Slopes from afar, with the woods painted on. near is the share of them that
// the caller draws itself.
float3 HighlandGround(float3 q, Slope s, float footprint, float near, out float4 kind, out float2 climate, out float wood, out float3 cover, out float3 grit, float snowHold = 1, float canopySpan = 0)
{
    float3 climateField = Climate(q,0);
    kind = BiomeWeights(q,s.rise,footprint,climateField,0);
    // Stands and pastures are a few hundred metres wide. From orbit they mix.
    kind = lerp(kind,float4(.16,.30,.50,.04),smoothstep(70,240,footprint));
    float3 bands = ThermalBands(q,s.height,0,climateField);
    climate = bands.xy;
    float3 up = (q-_TerrainDomain[0].xyz)/(_TerrainDomain[0].w*_WorldShape[0].x)+float3(0,1,0);
    cover = PlantHold(bands.z,up,0,0);
    float3 erosion = Erosion(q,s,footprint);
    wood = cover.x*WoodShare(q,s,kind,climate,footprint)*(1-near);
    // At grazing angles one pixel can cross a dozen crowns in depth.
    // Fade the 11 m clumps over that span. Keep a finer, lower contrast
    // variation across the stand while a crown still spans a pixel sideways.
    float crown = .5;
    [branch] if (wood>0 && footprint<14)
    {
        float clumps = 1-smoothstep(3,14,max(footprint,canopySpan));
        // On the nearer slopes a clump can still span several rows but
        // stretch five times as far across them. Switch to tips there too.
        clumps *= 1-smoothstep(2,5,canopySpan/max(.01,footprint));
        [branch] if (clumps>0) crown += clumps*(Field(q*.09)-.5);
        float tips = (1-clumps)*(1-smoothstep(2,6,footprint));
        [branch] if (tips>0) crown += .52*tips*(Field(RotateBand(q)*.32)-.5);
    }
    float stand = .5;
    [branch] if (footprint<70) stand = lerp(Field(q*.021),.5,smoothstep(18,70,max(footprint,canopySpan)));
    // Thin both the frost tint and the snow above it without changing the woods.
    float2 surface = float2(climate.x*snowHold,climate.y);
    return lerp(OpenSlope(q,s,footprint,kind,surface,cover,erosion,grit),lerp(float3(.021,.043,.022),float3(.044,.066,.024),stand)*(.45+1.1*crown),wood);
}

// Broken ground between a texel of the maps and a pixel, as an extra slope.
// Steep faces are rough, valley floors are not.
float2 Crags(float2 arc, float height, float2 slope, float footprint)
{
    float amount = smoothstep(.12,.55,length(slope))*smoothstep(.4,1.6,footprint)*(1-smoothstep(16,45,footprint));
    [branch] if (amount<=0) return 0;
    float mip = clamp(log2(max(.125,footprint)*.26),0,5), d = max(4,footprint);
    // Ten periods fill the lattice of the finest map, so nothing slides.
    float3 q = float3(_UplandPhase[0].xy*4+arc,height).xzy/409.6;
    #define CRAG(o) dot(SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,q+(o)/409.6,mip).ra,float2(1,.6))
    float h = CRAG(float3(0,0,0));
    float2 g = float2(CRAG(float3(d,0,0))-h,CRAG(float3(0,0,d))-h);
    #undef CRAG
    return g*(22*amount/d);
}

// The painted planet has no mesh to ask. Give it the same ground.
float Land(float3 n, float3 q, float mass, float world, float footprint, out float3 district, out Upland u, float2 span = 0)
{
    district = 0;
    [branch] if (Highland(world))
    {
        [branch] if (_WorldVariant!=world || _SphereOrigin.w<=0) u = UplandGlobe(n,footprint);
        else u = ReadUpland(UplandArc(n),n,footprint,span);
        return u.height;
    }
    u = (Upland)0;
    return Ground(q,mass,world,footprint,district);
}

float3 HighlandNormal(float3 n, Upland u)
{
    float3 north = normalize(float3(0,-n.z,n.y)+1e-6);
    return normalize(n-u.slope.x*cross(n,north)-u.slope.y*north);
}

float3 HighlandDisc(float3 n, float3 q, Upland u, float footprint, float snowHold = 1)
{
    float4 kind; float2 climate; float wood; float3 cover, grit;
    Slope s = SlopeOf(u,normalize(float3(-u.slope.x,1,-u.slope.y)));
    return HighlandGround(q,s,footprint,0,kind,climate,wood,cover,grit,snowHold);
}
#endif
