#ifndef HELIOPAUSE_COUNTRY
#define HELIOPAUSE_COUNTRY
// Warm and cold, wet and dry over hundreds of kilometres, so that a world has
// deserts, forests and ice of its own that can be told apart from orbit. The
// last part is how far they replace the local mix: not at all where the first
// ships land. Match Region in WorldClimate.cs.
float3 RegionalClimate(float3 q, float4 domain)
{
    float share = smoothstep(140000,320000,length(q-domain.xyz)/domain.w);
    [branch] if (share<=0) return 0;
    float3 r = RotateBand(q);
    return share*float3(Field(r*.0000021+float3(31,7,53))+.5*Field(q*.0000071+float3(13,3,29))-.75,
                        Field(q*.0000023+float3(5,71,19))+.5*Field(r*.0000075+float3(43,61,2))-.75,1);
}

// Heath, meadow, woodland and marsh, from the same spherical fields as
// Habitat and BiomeBlend. Filter the fine patch boundaries on orbital views.
float4 CountryWeights(float3 q, float h, float footprint, float3 climate, bool highland)
{
    float3 r = RotateBand(q);
    float fine = 1-smoothstep(28,135,footprint);
    float2 detail = float2(.5,.5);
    [branch] if (fine>0) detail=lerp(float2(.5,.5),float2(Field(q*.0067),Field(r*.011)),fine);
    float rain = .5+(.68*Field(r*.00145)+.32*detail.x-.5)*(1-.5*climate.z)+.95*climate.y;
    float shelter = .62*Field(q*.0027)+.38*detail.y;
    if (highland) { rain += .06; shelter += .13; }
    float marsh = smoothstep(.60,.82,rain)*(1-smoothstep(2,12,h));
    float heath = (1-marsh)*max(1-smoothstep(.20,.43,rain),smoothstep(42,81,h));
    float forest = (1-marsh-heath)*smoothstep(.38,.62,shelter)*smoothstep(.36,.57,rain);
    return float4(heath,max(0,1-marsh-heath-forest),forest,marsh);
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


float3 CountryBands(float3 q, float h, float3 climate, float baseTemp, float latitude, float polar)
{
    float t = baseTemp+saturate(1+4*baseTemp)*LandWarmth(q,climate,0)-polar*latitude*latitude-ThermalLapse*max(0,h);
    return float3(1-smoothstep(.18,.38,t),smoothstep(.70,.88,t),t);
}

#endif
