#ifndef HELIOPAUSE_REGIONAL_TERRAIN
#define HELIOPAUSE_REGIONAL_TERRAIN
#include "../Shaders/TerrainNoise.hlsl"
#include "../Shaders/Geology.hlsl"
#ifdef AIRLESS_GROUND
static float Radius = _SphereOrigin.w;
float4 _FlightPosition;
#include "../Shaders/Airless.hlsl"
#endif
#include "Excavation.hlsl"
#include "Lodes.hlsl"
float4 _GroundObserver; // Eye in ship-centred tangent metres when walking outside
#include "Sand.hlsl"
#include "Relief.hlsl"
#include "../Shaders/Snow.hlsl"
#include "Highland.hlsl"
#ifndef ROOT_SAMPLE_LOOP
#define ROOT_SAMPLE_LOOP [unroll]
#endif

// FloraField supplies only roots beyond the last mesh. RG is the offset
// in a half-metre cell, B the radius in half-millimetres.
TEXTURE2D(_PaneRoots);
int _PaneBedCount;
float4 _PaneBeds[4]; // east, north from the ship, frost, unused

float3 PanewortPaint(float3 ground, float2 arc, float2 dx, float2 dy, float3 light)
{
    [loop] for (int bed=0; bed<_PaneBedCount; ++bed)
    {
        float2 at = arc-_PaneBeds[bed].xy;
        if (any(abs(at)>31.5)) continue;
        // A large skirt can cross a cell boundary. Only the four cells
        // touching the nearest corner can reach this point.
        float2 grid = at*2+64;
        int2 start = (int2)floor(grid-.5);
        ROOT_SAMPLE_LOOP for (int j=0; j<4; ++j)
        {
            int2 cell = start+int2(j&1,j>>1);
            float3 root = LOAD_TEXTURE2D(_PaneRoots,cell+int2(0,128*bed)).rgb;
            float radius = root.b*.1275;
            float2 delta = (grid-cell-root.rg)*.5;
            float d = length(delta);
            float blur = min(.08,.5*(length(dx)+length(dy)));
            if (radius<=0 || d>=radius+blur) continue;
            float edge = max(.001,blur);
            float cover = 1-smoothstep(radius-edge,radius+edge,d);
            float skirt = smoothstep(.31,.47,d/radius);
            // Snow can outlast plant frost. The skirt follows the already lit surface.
            float3 centre = lerp(float3(.065,.094,.04),SnowTint*.95,_PaneBeds[bed].z*.65);
            float3 plant = lerp(centre*light,ground*.95,skirt);
            ground = lerp(ground,plant,cover*saturate(radius/edge));
        }
        break;
    }
    return ground;
}

#include "GroundRings.hlsl"

float ContactRange(float2 offset, float height)
{
    return ContactRange(offset,height,_GroundObserver.y);
}

// Keep the physical surface under the player and a deployed stern ramp
// while the first few cells are publishing. Never blend from camera range 0.
float ContactCore(float edge)
{
    return min(32,.75*edge);
}

float RegionalBlend(float distanceToEye)
{
    float end = clamp(_GroundCoverage,1,363);
    return smoothstep(max(ContactCore(end),end-105),end,distanceToEye);
}

// Collapse alternate vertices onto the parent lattice before the band
// changes. The last row of each fine grid always coincides with the coarse
// samples. Camera motion can then recycle rows without moving a ridgeline.
float2 RegionalOffset(float2 position, float2 spacing)
{
    float2 offset = position-fmod(_TerrainFocus.xy,spacing);
    float2 odd = abs(fmod(round((offset+_TerrainFocus.xy)/spacing),2));
    float2 edge = max(96,_RegionalBands.x*spacing-_RegionalBands.y);
    float2 morph = smoothstep(edge-8*spacing,edge-2*spacing,abs(offset));
    return offset-odd*spacing*morph*(1-step(128,spacing));
}

// Sample parent triangles in the published height atlas, on precisely the
// diagonal used for the physical tiles. Unpublished slots never participate.
float ParentBed(float2 xz, float spacing)
{
    float2 phase = _TerrainFocus.xy+xz-_GroundObserver.xz;
    float2 t = frac(phase/spacing);
    float2 origin = xz-t*spacing;
    bool upper = t.x+t.y>1;
    float apex = SeaBed(origin+(upper ? spacing : 0)).x;
    float east = SeaBed(origin+float2(spacing,0)).x;
    float north = SeaBed(origin+float2(0,spacing)).x;
    return upper ? apex*(t.x+t.y-1)+north*(1-t.x)+east*(1-t.y)
        : apex*(1-t.x-t.y)+east*t.x+north*t.y;
}

#ifdef AIRLESS_GROUND
float RegionalElevation(float2 xz, float sampleWidth) { return AirlessHeight(ArcPoint(xz),sampleWidth); }
#endif

// Tree roots share the 64 m patch, SiteSeed, and xorshift sequence used by
// FloraField.Grow. Test the four closest jitter cells together. Retain
// metre-scale coordinates even when the planetary origin is millions away.
uint _CanopySeed, _WillowSeed;
float4 _CanopyPatch;
float4 _CanopyEye;
float _CanopySpan;
float _TreeShade; // Metres from the eye at which tree meshes stop casting
float4 _TreeWindow;
TEXTURE2D(_TreeSites); SAMPLER(sampler_TreeSites);
TEXTURE2D(_TreeKinds);
float4 _TreeProfiles[32]; // Crown radius, centre height, shade, trunk radius

float2 TreeUV(int2 cell)
{
    return (cell+_TreeWindow.xy+.5)/_CanopySpan;
}

// One is an empty site. A tree is two to four, by variety, plus eight for each
// twentieth of its size.
float TreeSite(int2 cell)
{
    // _TreeWindow.xy is the ring offset and zw its lower inclusive cell.
    // Reject cells outside the window before wrapping the texture lookup.
    float2 offset = cell-_TreeWindow.zw;
    if (any(offset<0) || any(offset>=_CanopySpan)) return 0;
    float2 uv = TreeUV(cell);
    return round(SAMPLE_TEXTURE2D_LOD(_TreeSites,sampler_TreeSites,uv,0).r*255);
}

float4 CanopyDraw(inout uint4 state)
{
    state ^= state << 13;
    state ^= state >> 17;
    state ^= state << 5;
    return (state >> 8) * (1.0/16777216.0);
}

struct CanopySites
{
    float4 dx, dz, sites, draw, scale, yaw, individual;
    uint4 families;
};

CanopySites NearbyRoots(float2 local, float fidelity)
{
    float2 uv = local*_CanopyPatch.z;
    int2 cell = (int2)floor(uv);
    float2 f = frac(uv);
    int2 side = (int2)step(.5,f)*2-1;
    int4 x = int4(0,side.x,0,side.x);
    int4 z = int4(0,0,side.y,side.y);
    uint4 h = _CanopySeed + (uint4)(x+cell.x)*1597334677u + (uint4)(z+cell.y)*2798796415u;
    h = (h ^ (h >> 16))*0x7feb352du;
    h = (h ^ (h >> 15))*0x846ca68bu;
    h = max(1u,(h ^ (h >> 16)) ^ 0xa341316cu);
    uint4 families = h;
    float4 dx = x+.1+.8*CanopyDraw(h)-f.x;
    float4 dz = z+.1+.8*CanopyDraw(h)-f.y;
    float4 sites = 0;
    if (fidelity>0)
    {
        sites = float4(TreeSite(cell),TreeSite(cell+int2(side.x,0)),
                       TreeSite(cell+int2(0,side.y)),TreeSite(cell+side));
    }
    // Grow thins roots on a separate stream so scale and yaw stay fixed.
    uint4 selection = h ^ 0x9e3779b9u;
    float4 draw = CanopyDraw(selection);
    float4 scale = CanopyDraw(h);
    float4 yaw = CanopyDraw(h);
    CanopySites roots = { dx, dz, sites, draw, scale, yaw, CanopyDraw(h), families };
    return roots;
}

float2 CanopyRoot(float2 local, float fidelity, out float3 values, out float record, out int2 rootCell)
{
    CanopySites roots = NearbyRoots(local,fidelity);
    float4 d = roots.dx*roots.dx+roots.dz*roots.dz;
    // A rejected root must not cut a straight edge off its neighbour.
    d += (1-step(.5,abs(roots.sites-1)))*fidelity;
    int a = d.x<d.y ? 0 : 1, b = d.z<d.w ? 2 : 3;
    int i = d[a]<d[b] ? a : b;
    values = float3(roots.scale[i],roots.yaw[i],roots.draw[i]);
    record = roots.sites[i];
    float2 offset = float2(roots.dx[i],roots.dz[i]);
    // Jitter stays inside the cell, even when the nearest root is a neighbour.
    rootCell = (int2)floor(local*_CanopyPatch.z+offset);
    return offset/_CanopyPatch.z;
}

// FloraLineage.Branch, for the minority of pioneers outside WoodEdge.
uint WillowBranch(uint parent, uint child)
{
    uint h = parent+0x9e3779b9u*(child+1u);
    h = (h ^ (h >> 16))*0x7feb352du;
    h = (h ^ (h >> 15))*0x846ca68bu;
    return h ^ (h >> 16);
}

bool WillowPioneer(float3 root, uint lineage, float individual, uint variety)
{
    uint family = WillowBranch(WillowBranch(_WillowSeed,0u),variety);
    float3 basin = float3(family&1023u,(family>>10)&1023u,family>>20);
    float population = Field(RotateBand(root)*.009+basin)+.16*(individual-.5);
    uint seed = WillowBranch(family,population<.5 ? 0u : 1u);
    return (WillowBranch(seed,lineage)>>8)*(1.0/16777216.0)<.12;
}

// Shared by individual crowns and the stand average beyond them.
float3 WillowGrove(float3 root, float ground)
{
    float grove = saturate((Field(root*.043+float3(31,17,53))-.31)/.38);
    float edge = saturate((Field(RotateBand(root)*.019+float3(13,71,37))+ground-.31)/.16);
    return float3(grove,edge,lerp(.56,1,smoothstep(.48,.95,grove)));
}

// Height and aspect describe the ground supporting the stand.
float CanopyHabitat(float3 root, float h, float3 normal, float4 region, float2 bands,
                    float3 hold, float clearance, float drain, bool willow, out float soil, out float stress, out float water)
{
    bool arid = Biome(_WorldVariant) > .5;
    float4 domain = _TerrainDomain[(int)_WorldVariant];
    float4 geology = _Geology[(int)_WorldVariant];
    float humid = WeatherDomain(_WorldVariant).w;
    float3 q = root*domain.w+domain.xyz;
    float grade = smoothstep(.025,.31,1-normal.y);
    float drainage = Field(RotateBand(q)*.0175);
    float seam = 1-smoothstep(.024,.22,abs(frac(h/geology.w+.47*drainage)-.5));
    float high = smoothstep(17,93,h);
    float exposed = smoothstep(.17,.89,.86*grade+.53*drainage+.21*high+.18*seam);
    float cracks = saturate(.18+.47*seam+.36*exposed+.27*grade-.13*drainage);
    float sediment = saturate(.98-.77*exposed-.39*grade-.24*high+.26*(.5-drainage));
    float retention = saturate(.38+.45*(1-drainage)+.24*cracks-.34*grade-.29*high
        -.17*geology.z+.23*(1-smoothstep(0,12,h)));

    // Domain.z holds the upper 20 bits of the same site hash as Squall.Flow.
    // Recover the prevailing bearing without binding changing gust uniforms.
    float sn,cs;
    sincos((domain.z+524288)*(6.2831853/1048576),sn,cs);
    float facing = dot(normal.xz,float2(cs,-sn))*(.5+.5*humid);
    high = smoothstep(14,83,h);
    float wind = saturate(.12+.62*high+.40*exposed+.64*facing);
    float fines = Field(root*.133+domain.xyz*.00091);
    float scoured = 1-smoothstep(.18,.43,fines-.09*wind);
    float canopy = 0, lee = 0;
    if (willow)
    {
        // Highland roots bind soil even where wind would scour open turf.
        float3 r = RotateBand(q);
        lee = Field(r*.011);
        float bank = smoothstep(.3,1.2,clearance)*(1-smoothstep(5,13,clearance));
        float stand = Field(r*.0231+float3(31,7,19));
        float copse = Field(q*.061+float3(5,43,11));
        float drive = .80*region.z+.44*drain+.34*bank-.42*region.x-.30*region.w
            -.62*smoothstep(.30,.62,wind)+.62*(.62*stand+.38*copse-.5);
        float site = smoothstep(.82,.90,normal.y)*smoothstep(.25,.7,clearance)
            *(1-smoothstep(36,49,h))*(1-bands.x)*(1-bands.y)*(1-exposed);
        canopy = site*smoothstep(.26,.34,lee)*smoothstep(.37,.55,drive);
        scoured *= 1-.92*canopy;
    }
    soil = saturate(sediment*(1-.83*scoured)-.15*wind);
    cracks = max(cracks,scoured*(1-smoothstep(.015,.08,abs(fines-.265))));
    float3 m = RotateBand(root*.00054+domain.xyz*.013);
    float rain = saturate(.45*humid+.31*Field(m)+.24*Field(m*5.73)-.28*abs(root.x)/_SphereOrigin.w);
    water = saturate(.48*rain+.46*retention+.12*cracks+.10*(1-wind)-.12*high+.09*.92*canopy+.06*drain);
    stress = water-((arid?.51:.58)+.22*humid)+.14*(soil-.68)-.26*(wind-.23);
    float grass = smoothstep(.16,.74,soil)*smoothstep(arid?.17:.30,arid?.54:.65,water)
        *(1-max(exposed,scoured))*smoothstep(.78,.96,normal.y)*(1-high);
    if (willow)
    {
        stress += .18*(region.w-region.x)+.08*region.z-.23*bands.y-.17*bands.x;
        float viable = smoothstep(.49,.55,grass*hold.z)*(1-smoothstep(.45,.49,wind))
            *smoothstep(.51,.55,water)*(1-smoothstep(.57,.63,bands.x));
        float richness = grass*(1-bands.x-bands.y)*(1-region.x)*(1-smoothstep(.22,.58,wind))
            *smoothstep(.40,.64,water+.11*region.w);
        float grove = smoothstep(.26,.70,.46*lee+.34*fines+.20*region.z);
        float abundance = lerp(ForestDensity(region,bands,hold),hold.x,canopy);
        return viable*lerp(abundance,hold.x,richness*(.04+.29*grove)*(1-region.w));
    }
    // Grass above .52 already requires soil above .36 and less than .65 rock.
    return ForestDensity(region,bands,hold)*smoothstep(.52,.61,grass)*(1-smoothstep(.42,.47,wind))
        *smoothstep(arid?.40:.53,arid?.44:.57,water);
}

// The last tidewillow mesh has a high, narrow curtain of fronds. A
// footprint painted flat on the soil collapses to a line at low angles.
// Project the crown onto the eye ray and keep its root in the site grid.
static const float WillowHeight = 5.6;

// Follow the eye ray from the ground up through the canopy. Extrapolating
// one pixel's slope over tens of metres folds the projection at a ridge.
// Interpolate the first crossing of the mean crown height above the survey.
static const int WillowSteps = 10;
static const float WillowReach = 8.0*WillowSteps;
float WillowCrossing(float2 xz, float altitude, float3 eye, out float incidence)
{
    float gap = WillowHeight;
    [loop] for (int i=1; i<=WillowSteps; i++)
    {
        float t = 8.0*i;
        float bed = UplandTap(UplandUV(xz+eye.xz*t,0));
        float nextGap = WillowHeight+(bed-altitude)-eye.y*t;
        if (nextGap<=0)
        {
            float travel = t-8+8*gap/(gap-nextGap);
            incidence = WillowHeight/max(.01,travel);
            return travel;
        }
        gap = nextGap;
    }
    // A ray still inside the canopy loses detail as its clearance falls.
    incidence = (WillowHeight-gap)/WillowReach;
    return WillowReach;
}

void Willow(float3 eye, float3 normal, float2 delta, float2 probe, float4 site, float siteRecord,
            uint lineage, float3 root, float ground, float terrain,
            float2 shift, float2 xz, float altitude, float survey,
            float growth, float suitable, float fidelity, float stress, float pixel, float weight,
            inout float4 foliage, inout float opacity, inout float shadow)
{
    // At half a cell the four-site search changes neighbours. Even a
    // fully jittered root on the departing side is at least .60 cells off.
    float record = fmod(siteRecord,8);
    float resolved = step(.5,record)*fidelity;
    float variety = stress<-.06 ? 1 : stress>.07 ? 2 : 0;
    float occupied = smoothstep(site.z-.06,site.z+.06,suitable)*smoothstep(0,.06,suitable);
    [branch] if (_CanopyPatch.z>7.0/64.0 && resolved<1 && occupied>0)
    {
        float3 woods = WillowGrove(root,ground);
        float2 rolls = HashCell(lineage^uint4(0x87bc129du,0xd12c4a79u,0u,0u)).xy;
        if (rolls.x>=woods.x) occupied = 0;
        else if (rolls.y>=woods.y && !WillowPioneer(root,lineage,site.w,(uint)variety)) occupied = 0;
        growth *= woods.z;
    }
    // A recorded crown can project onto a steep bank or a bare beach.
    float standing = lerp(terrain*occupied,step(2,record),resolved);
    standing *= weight*(1-smoothstep(.30,.60,length(delta)*_CanopyPatch.z));
    [branch] if (standing<=0) return;
    float variant = lerp(variety,record-2,resolved);
    // Measure the arm from the original ray, wherever we found this root.
    delta += probe;
    float recordedScale = floor(siteRecord/8)*.05;
    float scale = max(.05,lerp((.62+.72*site.x)*growth,recordedScale,recordedScale>0 ? resolved : 0));
    float radius = 2.15*scale;
    float bed = -dot(normal.xz,delta)/normal.y;
    // The crossing selects candidates only. Measure each crown from its
    // own terrain height so neighbouring pixels agree on its centre.
    float2 foot = shift+delta;
    float3 offset = float3(delta.x,WillowHeight*(scale-1)+bed,delta.y);
    if (survey>0)
    {
        float rise = UplandTap(UplandUV(xz+foot,0))-altitude+WillowHeight*scale;
        offset = lerp(offset,float3(foot.x,rise,foot.y),survey);
    }
    float3 arm = (eye*dot(eye,offset)-offset)/radius;
    arm.y *= .74;
    // Merge the split edges once a pixel spans several branches.
    float mip = clamp(log2(max(1,pixel*4)),0,3);
    float4 frond = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        arm*.24+site.xyy,mip);
    float3 tip = arm+float3(frond.g-.5,0,frond.r-.5)*.72;
    tip.xz *= 1+.23*arm.y;
    float radial = length(tip)+.93*(.50-frond.g)+.62*(.50-frond.r);
    float blur = min(.36,pixel/radius);
    float crown = (1-smoothstep(.63-blur,1.05+blur,radial))*standing;
    float3 sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
    float3 n = normalize(arm+eye*sqrt(saturate(1-dot(arm,arm))));
    // Thin sunlit fronds transmit light even on the shadowed side.
    float light = saturate(.41+.45*arm.y+.35*dot(n,sun)+1.25*(frond.a-.5)+.52*(frond.g-.5));
    // DistantWillow light pigments converted from sRGB as in Flora.shader.
    float3 sunlit = lerp(float3(.089,.181,.054),float3(.138,.209,.063),saturate(variant*(2-variant)));
    sunlit = lerp(sunlit,float3(.061,.138,.065),saturate(variant-1));
    float3 leaves = lerp(float3(.007,.016,.009),sunlit,light*(.62+.38*light));
    float shade = 1-smoothstep(.64,1.72,length(arm+.78*sun));
    // Overlapping probes can see the same tree. Count its opacity once.
    shadow = max(shadow,shade*standing);
    opacity = max(opacity,crown);
    // Keep RGB between sampled leaf colours even at faint crown edges.
    // Alpha carries the total weight across all nine probes.
    float sampleWeight = crown*crown;
    foliage.a += sampleWeight;
    foliage.rgb = lerp(foliage.rgb,leaves,saturate(sampleWeight/max(1e-6,foliage.a)));
}

float3 Canopy(float3 rock, float3 p, float h, float2 xz, float3 normal, float distanceToEye,
              float4 region, float2 bands, float3 hold, float altitude, float drain, bool willow)
{
    // Match the ellipsoidal reach of the last 3D tree mesh.
    // Reach and shore clearance use sea level. Only the exposure of a root
    // uses the rise above its valley on relief terrain.
    float3 ray = float3(_CanopyEye.x-xz.x,_CanopyEye.y-altitude,_CanopyEye.z-xz.y);
    float reach = length(ray*float3(1,_CanopyEye.w,1));
    float fade = smoothstep(.75*_CanopyPatch.w,_CanopyPatch.w,reach);
    if (fade<=0 || _CanopyPatch.z<=0) return rock;

    float fidelity = _CanopySpan>0 ? 1-smoothstep(_CanopyPatch.w,_CanopyPatch.w+62,reach) : 0;
    fidelity *= 1-smoothstep(535,636,willow ? abs(ray.y) : _TerrainFocus.z);
    float survey = 0;
    float raySlope = 0;
    float2 shift = 0;
    float2 delta = 0;
    float3 site = 0;
    float detail = 1-smoothstep(520,1180,distanceToEye);
    float3 eye = ray*rsqrt(max(1,dot(ray,ray)));
    float clearance = altitude;
    // With no tree cover, terrain stays zero even after the survey.
    // Only a recorded tree can still contribute before fidelity fades.
    if (willow && detail>0 && (hold.x>0 || fidelity>0))
    {
        float incidence = dot(eye,normal);
        float travel = WillowHeight*normal.y/max(.10,incidence);
        // Leave room for the full ray and outer roots before the atlas wraps.
        float margin = WillowReach+4/_CanopyPatch.z;
        survey = smoothstep(margin,margin+72,UplandEdge(xz,0));
        [branch] if (survey>0)
        {
            // A change of slope behind the fronds must not erase their tips.
            // Use the clearance along the surveyed ray for the grazing fade.
            float crossingIncidence;
            float crossing = WillowCrossing(xz,altitude,eye,crossingIncidence);
            travel = lerp(travel,crossing,survey);
            raySlope = crossingIncidence;
            incidence = lerp(incidence,crossingIncidence,survey);
        }
        detail *= smoothstep(.035,.14,incidence);
        shift = eye.xz*travel;
        float habitat = survey*smoothstep(0,.1,detail);
        [branch] if (habitat>0)
        {
            // Share one continuous sample across the overlapping roots.
            // Keep the original altitude for the ray to each crown.
            Upland bed = UplandAt(xz+shift,0,0);
            float3 slope = HeldSlope(normalize(float3(-bed.slope.x,1,-bed.slope.y)));
            normal = normalize(lerp(normal,slope,habitat));
            clearance = lerp(altitude,bed.height,habitat);
            h = lerp(h,LifeHeight(bed.rise),habitat);
            drain = lerp(drain,max(bed.flow,saturate(-bed.cut)),habitat);
        }
    }
    float terrain = smoothstep(.92,.95,normal.y)*smoothstep(.40,.60,clearance+_SurfDomain.x)
        *(1-smoothstep(44,49,h))*(hold.x>0 ? 1 : 0);
    if (terrain<=0 && (!willow || fidelity<=0 || detail<=0)) return rock;
    float record = 0;
    int2 unusedCell;
    if (!willow && detail>0) delta = CanopyRoot(xz+_CanopyPatch.xy+shift,fidelity,site,record,unusedCell);
    record = fmod(record,8);
    float resolved = step(.5,record)*fidelity;
    if (!willow) fade *= terrain;
    float2 foot = delta+shift;
    // Sample shared willow habitat continuously at the crown plane. Snapping
    // it to one root switches the whole stand at that root's cell boundary.
    float anchor = willow ? smoothstep(0,.1,detail) : detail;
    float3 root = p+PlanetVector(float3(foot.x,0,foot.y*_SphereEast.x))*anchor;
    float soil, stress, water;
    float suitable = CanopyHabitat(root,h,normal,region,bands,hold,clearance+_SurfDomain.x,drain,willow,soil,stress,water);
    float2 glade = 0;
    if (willow) glade = Glade(Domain(root,_WorldVariant),GladeSite(normal.y,drain));
    float fringe = 1, meanSurvival = 1;
    float ground = .40*(soil-.62)+.55*(water-.65)-2.5*(1-normal.y)-.22*region.w;
    // RowsForTrees doubles the seven rows in a 64 m patch only on revision 4.
    [branch] if (willow && _CanopyPatch.z>7.0/64.0)
    {
        // Recruit uses Wooded before the glade reduction.
        suitable *= lerp(.5,1,saturate((suitable-.12)/.31));
        float3 woods = WillowGrove(root,ground);
        fringe = woods.z;
        meanSurvival = woods.x*lerp(.12,1,woods.y);
    }
    suitable *= 1-.94*glade.x;
    float standing = willow ? terrain*suitable*meanSurvival : lerp(suitable,step(2,record),resolved);
    // Integrate unresolved crown area over the candidate cell as detail fades.
    // A sparse crown admits light through gaps between branches. Match
    // its projected silhouette and opacity as the last stems recede.
    float sparse = _WorldVariant==1 ? 1 : _WorldVariant==2 ? .56 : 0;
    float growth = (.76+.38*soil)*(1-.19*sparse)*(1-.60*glade.y);
    if (willow)
    {
        float stature = dot(region,float4(.76,.95,1.16,.92))*(1-bands.x-bands.y)+dot(bands,float2(.62,.74));
        growth *= stature*lerp(.55,1,hold.x);
    }
    float leafy = standing*(1-.48*sparse);
    float coverage = 2.64*growth*fringe*_CanopyPatch.z;
    float density = leafy*saturate(3.141593*coverage*coverage);
    float3 stand = _WorldVariant>2.5 ? float3(.14,.18,.195) : lerp(float3(.052,.107,.049),float3(.160,.045,.020),Biome(_WorldVariant));
    if (willow) stand = float3(.021,.043,.022);
    float3 undergrowth = lerp(rock,stand,.55*density);
    float3 color = lerp(undergrowth,stand,.66*density);
    if (willow && detail>0)
    {
        float pixel = distanceToEye/max(1,_ScaledScreenParams.y);
        float4 foliage = 0;
        float shadow = 0, opacity = 0;
        float spread = 1-smoothstep(.32,.65,dot(eye,normal));
        // Visit every root within the taper. A closer neighbour can be
        // shorter or absent and must never clip the first tree's fronds.
        [branch] if (suitable>0 || fidelity>0)
        {
            // On a shallow ray one cell spans only a fraction of a crown
            // in height. Follow both halves of the fronds, fading extra
            // probes once their projected rise exceeds the crown radius.
            float risePerProbe = .76*raySlope/_CanopyPatch.z;
            [loop] for (int side=-4; side<=4; side++)
            {
                float weight = side==0 ? 1 : spread;
                if (abs(side)>1)
                    weight *= survey*(1-smoothstep(2.9,4.5,abs(side)*risePerProbe));
                if (weight<=0) continue;
                float2 probe = side*.76*eye.xz/_CanopyPatch.z;
                CanopySites roots = NearbyRoots(xz+_CanopyPatch.xy+shift+probe,fidelity);
                [loop] for (int i=0; i<4; i++)
                {
                    float2 offset = float2(roots.dx[i],roots.dz[i]);
                    if (dot(offset,offset)>=.36) continue;
                    float4 seed = float4(roots.scale[i],roots.yaw[i],roots.draw[i],roots.individual[i]);
                    float2 arm = offset/_CanopyPatch.z;
                    float2 baseXZ = shift+probe+arm;
                    float3 pointOnGround = p+PlanetVector(float3(baseXZ.x,0,baseXZ.y*_SphereEast.x));
                    Willow(eye,normal,arm,probe,seed,roots.sites[i],
                           roots.families[i],pointOnGround,ground,terrain,
                           shift,xz,altitude,survey,
                           growth,suitable,fidelity,stress,pixel,weight,foliage,opacity,shadow);
                }
            }
        }
        float3 tree = lerp(undergrowth*(1-.38*shadow),foliage.rgb,opacity);
        color = lerp(color,tree,detail);
    }
    else if (detail>0)
    {
        // Filter the edge of each spreading crown before the footprint
        // outgrows it. A common understorey holds the colour at distance.
        float radius = 2.69*(.62+.72*site.x)*growth;
        float2 uv = delta/radius;
        float mip = clamp(log2(max(1,distanceToEye*6/_ScaledScreenParams.y)),0,2);
        float4 lobes = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
            float3(uv*.34+site.xy,site.y),mip);
        float radial = length(uv)+.87*(.52-lobes.g)+.55*(.47-lobes.r);
        // Streamed occupancy and variety override the distant estimate.
        float variant = stress<-.06 ? 1 : stress>.07 ? 2 : 0;
        float crown = (1-smoothstep(.59,1.05,radial))*leafy;
        float3 weights = lerp(1-saturate(abs(variant-float3(0,1,2))),
                              1-saturate(abs(record-float3(2,3,4))),resolved);
        float3 green = weights.x*float3(.089,.181,.054)+weights.y*float3(.14,.21,.064)
            +weights.z*float3(.061,.138,.065);
        float3 amber = weights.x*float3(.231,.058,.023)+weights.y*float3(.195,.037,.042)
            +weights.z*float3(.305,.144,.042);
        float3 leaves = _WorldVariant>2.5 ? stand : lerp(green,amber,Biome(_WorldVariant));
        leaves = lerp(leaves,stand,.45*sparse);
        // A rounded crown catches light on its sunward edge and casts a
        // soft, offset shade, even after the last stem has left the mesh.
        float3 sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
        float3 localNormal = normalize(float3(-uv.x,.77,-uv.y));
        float shade = saturate(.55-.32*radial+1.75*(lobes.a-.5)+.86*(lobes.b-.16)
                               +.39*dot(localNormal,sun));
        float shadow = (1-smoothstep(.56,1.29,length(uv-.72*sun.xz)))*leafy*saturate(sun.y*4);
        float3 tree = lerp(undergrowth*(1-.32*shadow),leaves*(.13+1.45*shade),crown);
        color = lerp(color,tree,detail);
    }
    return lerp(rock,color,fade);
}

// The sun that standing willows leave on the ground between the last real
// shadow and the painted crowns. cast is how far the shadow map has faded.
float WillowShade(float2 xz, float altitude, float3 normal, float3 sun, float cast, float distanceToEye)
{
    if (_CanopySpan<=0 || _CanopyPatch.z<=0) return 1;
    float3 ray = float3(_CanopyEye.x-xz.x,_CanopyEye.y-altitude,_CanopyEye.z-xz.y);
    float reach = length(ray*float3(1,_CanopyEye.w,1));
    // Canopy paints a crown with its own shade, except at a grazing angle.
    float painted = smoothstep(.75*_CanopyPatch.w,_CanopyPatch.w,reach)
        *smoothstep(.06,.32,dot(ray,normal)*rsqrt(max(1,dot(ray,ray))));
    float strength = max(cast,smoothstep(.86*_TreeShade,1.1*_TreeShade,distanceToEye))*(1-painted)
        *(1-smoothstep(_CanopyPatch.w,_CanopyPatch.w+62,reach))*smoothstep(.06,.16,sun.y);
    [branch] if (strength<=.004) return 1;

    // Follow the sunbeam up from the ground. At each height the closest root
    // is the tree that can stand in it, however long the shadow.
    float incidence = max(.12,dot(sun,normal));
    const float4 fallback = float4(2.15,WillowHeight,.84,.5);
    float blend = smoothstep(100,120,distanceToEye);
    float mass = 0, stem = 0, shade = fallback.z;
    float3 through = 0;
    ROOT_SAMPLE_LOOP for (int k=0; k<3; k++)
    {
        float2 shift = sun.xz*((.9+2.6*k)*normal.y/incidence);
        float3 site;
        float record;
        int2 rootCell;
        float2 delta = CanopyRoot(xz+_CanopyPatch.xy+shift,1,site,record,rootCell);
        float size = floor(record/8)*.05;
        if (size<=0) continue;
        float2 foot = delta+shift;
        float bed = -dot(normal.xz,foot)/normal.y;
        float4 profile = fallback;
        float span = 1;
        [branch] if (blend>0 && _TreeProfiles[0].x>0)
        {
            // A positive size already passed TreeSite's window check.
            int kind = (int)round(SAMPLE_TEXTURE2D_LOD(_TreeKinds,sampler_TreeSites,TreeUV(rootCell),0).r*255);
            float4 row = _TreeProfiles[min(kind,31)];
            if (kind<32 && row.x>0 && row.y>0 && row.w>0)
            {
                profile = lerp(fallback,row,blend);
                // A wide crown can reach beyond the willow cell fade.
                span = lerp(1,max(1,row.x*size*_CanopyPatch.z/.60),blend);
            }
        }
        float near = 1-smoothstep(.35,.60,length(delta)*_CanopyPatch.z/span);
        // Keep broad crowns shallow enough to clear the ground.
        float3 stretch = float3(1,max(.74,profile.x/(.54*profile.y)),1);
        float3 axis = normalize(sun*stretch);
        float3 arm = float3(foot.x,bed+profile.y*size,foot.y)*stretch/(profile.x*size);
        arm -= axis*dot(arm,axis);
        float crown = near*saturate(1.3-length(arm));
        if (crown>mass) { mass = crown; through = arm+site.xyy; shade = profile.z; }
        // The trunk ties the shadow of the crown to the root.
        float level = max(.05,length(sun.xz));
        float height = dot(foot,sun.xz)*sun.y/(level*level)-bed;
        float aside = abs(foot.x*sun.z-foot.y*sun.x)/level;
        float trunk = (1-smoothstep(.24,1,aside/(size*profile.w)))*smoothstep(-.5,.1,height)
            *(1-smoothstep(4.0/WillowHeight,1,height/(size*profile.y)));
        stem = max(stem,near*max(.7*trunk,.5*(1-smoothstep(.2,1.5,length(foot)/size))));
    }
    float leaves = 0;
    [branch] if (mass>0)
    {
        float4 frond = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,through*.24,1);
        leaves = smoothstep(.20,.68,mass+.5*(frond.g-.5)+.35*(frond.r-.5))*smoothstep(0,.12,mass);
    }
    return 1-strength*max(shade*leaves,stem);
}

// Rainferns past their last mesh. They keep the roots of FloraField.Grow, so a
// fern seen from the air stands where one will be met on foot.
uint _BrushSeed;
float4 _BrushPatch; // Offset in the 32 m patch, cells per metre, reach of the meshes

// Returns how much of the pixel a crown covers and, in y, the sun left beside it.
float2 Brush(float2 xz, float altitude, float elevation, float3 normal, float3 sun, float4 cover,
             float wet, float distanceToEye, out float3 leaves)
{
    leaves = 0;
    float strength = smoothstep(.75*_BrushPatch.w,_BrushPatch.w,distanceToEye)*(1-smoothstep(240,345,distanceToEye))
        *smoothstep(.34,.46,cover.w)*(1-smoothstep(.46,.59,cover.y))*smoothstep(.10,.30,cover.x)
        *smoothstep(.82,.88,normal.y)*smoothstep(.6,1.4,altitude)*(1-smoothstep(56,65,elevation));
    [branch] if (_BrushPatch.w<=0 || strength<=.004) return float2(0,1);

    float3 ray = float3(_CanopyEye.x-xz.x,_CanopyEye.y-altitude,_CanopyEye.z-xz.y);
    float3 eye = ray*rsqrt(max(1,dot(ray,ray)));
    // The eye meets the crowns half a metre above the soil.
    float2 shift = eye.xz*(.5*normal.y/max(.2,dot(eye,normal)));
    float2 uv = (xz+shift+_BrushPatch.xy)*_BrushPatch.z;
    int2 cell = (int2)floor(uv);
    float2 f = frac(uv);
    int2 side = (int2)step(.5,f)*2-1;
    int4 x = int4(0,side.x,0,side.x);
    int4 z = int4(0,0,side.y,side.y);
    uint4 h = _BrushSeed + (uint4)(x+cell.x)*1597334677u + (uint4)(z+cell.y)*2798796415u;
    h = (h ^ (h >> 16))*0x7feb352du;
    h = (h ^ (h >> 15))*0x846ca68bu;
    h = max(1u,(h ^ (h >> 16)) ^ 0x468262d8u);
    float4 lineage = HashCell(h);
    float4 dx = x+.1+.8*CanopyDraw(h)-f.x;
    float4 dz = z+.1+.8*CanopyDraw(h)-f.y;
    uint4 selection = h ^ 0x9e3779b9u;
    float4 d = dx*dx+dz*dz+4*step(.75,CanopyDraw(selection));
    float4 size = CanopyDraw(h);
    int a = d.x<d.y ? 0 : 1, b = d.z<d.w ? 2 : 3;
    int i = d[a]<d[b] ? a : b;
    if (d[i]>=4) return float2(0,1);
    float2 delta = float2(dx[i],dz[i])/_BrushPatch.z, foot = delta+shift;

    // The same thickets and gaps as on foot.
    float3 root = ArcPoint(xz+foot);
    float pocket = Field(RotateBand(root)*.11);
    float density = saturate((pocket-.43)/.18);
    if (lineage[i]<.9*(1-density)) return float2(0,1);
    // Thin only the surviving roots. Use the broad stand from CanopyHabitat
    // to join neighbouring pockets, with wider margins on wet ground and
    // where the stand gives way to meadow. Keep the small noise at the root.
    float stand = Field(RotateBand(Domain(root,_WorldVariant))*.0231+float3(31,7,19));
    // A mix of standing and vacant tree sites marks a wood edge.
    int2 tree = (int2)floor((xz+foot+_CanopyPatch.xy)*_CanopyPatch.z-.5);
    float4 sites = float4(TreeSite(tree),TreeSite(tree+int2(1,0)),
                          TreeSite(tree+int2(0,1)),TreeSite(tree+int2(1,1)));
    float wood = dot(step(2,sites),.25);
    float fringe = 4*wood*(1-wood);
    float bed = stand+.38*(pocket-.5)+.18*max(fringe,wet);
    float margin = smoothstep(.47,.64,bed);
    strength *= margin;
    if (strength<=.004) return float2(0,1);
    float scale = (.44+1.12*size[i])*lerp(.55,1,saturate((pocket-.43)/.35))*lerp(.65,1,margin);
    float radius = 1.15*scale;
    float3 arm = float3(foot.x,.5*scale-dot(normal.xz,foot)/normal.y,foot.y)/radius;
    float3 across = arm-eye*dot(arm,eye);
    float blur = clamp(distanceToEye/max(1,_ScaledScreenParams.y)/radius,.02,.5);
    float4 frond = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        across*.3+float3(size[i],lineage[i],size[i]),clamp(log2(max(1,blur*12)),0,3));
    float radial = length(across)+.9*(.5-frond.g)+.5*(.5-frond.r);
    float crown = 1-smoothstep(.72-blur,.98+blur,radial);
    // arm points from the soil to the middle of the fern, so the lit side is its far end.
    float3 face = normalize(eye*sqrt(saturate(1-dot(across,across)))-across);
    float light = saturate(.42+.50*dot(face,sun)+1.1*(frond.a-.5));
    leaves = lerp(float3(.014,.030,.013),float3(.085,.150,.045),light);
    float3 cast = arm-sun*dot(arm,sun);
    float shade = (1-smoothstep(.55,1.35,length(cast)))*smoothstep(.06,.16,sun.y);
    return float2(crown*strength,1-.62*shade*strength);
}

// Shallow wind ripples on Lumen. Keep whole cycles across SeaState's 4000 m
// wrap so a shift of the floating origin never slides the snow underfoot.
float LumenRipple(float2 xz, out float crest)
{
    float2 wind = _CloudTrade.xz;
    float2 along = float2(-wind.y,wind.x);
    float2 at = xz/4000;
    // Eight cells per tile bend neighbouring ribs together about every
    // three metres along a crest, with smaller kinks about a metre apart.
    float2 uv = float2(dot(at,round(52*wind)),dot(at,round(156*along)));
    float4 drift = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(uv,.37),0);
    float4 detail = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(uv*3,.71),0);
    // Broad bends pass through several crests. Shorter ones break up each lip.
    float phase = dot(at,round(4800*wind))+1.15*(drift.g-.5)+.25*(detail.g-.5);
    float wave = .5+.5*cos(2*PI*phase);
    float strength = .35+.65*smoothstep(.22,.76,drift.a+.32*(detail.a-.5));
    crest = lerp(.5,wave*wave,strength);
    return .068*wave*wave*strength;
}

// Old snow packs into ribs along the prevailing wind. Use whole repeats
// across the 4096 m relief lattice so neither gusts nor a map wrap move them.
float WindCrust(float2 xz, float footprint, float slope, out float tint)
{
    tint = .5;
    [branch] if (footprint>=4) return .5;
    float2 at = (_UplandPhase[0].xy*4+xz)/4096;
    float2 wind = _CloudTrade.xz;
    float2 uv = float2(dot(at,round(17*wind)),dot(at,round(68*float2(-wind.y,wind.x))));
    float4 bank = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(uv,.45),log2(max(1,footprint*.8)));
    // The narrowest ribs span 4096/(68*4*48) metres. Fade their contrast
    // before a pixel spans one, especially where thin snow amplifies the grain.
    float tone = 0;
    [branch] if (footprint<.31)
    {
        float2 ripple = uv*4+.18*(bank.ag-.5);
        float4 crest = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(ripple,bank.g*.4),0);
        tone = (.62*(bank.r-.5)+.72*(crest.g-.52)+.56*(crest.a-.5))*(1-smoothstep(.08,.31,footprint));
    }
    float resolved = 1-smoothstep(1,4,footprint);
    float crust = .5+clamp(tone,-.5,.5)*resolved;
    tint = crust;

    // On the valley floor, group the colour into roughly 130 by 20 m streaks.
    float flat = 1-smoothstep(.05,.14,slope);
    [branch] if (flat>0)
    {
        float2 across = float2(-wind.y,wind.x);
        float2 patchUV = float2(dot(at,round(3*wind)),dot(at,round(7*across)));
        float group = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(patchUV,.28),0).g;
        float2 lane = float2(dot(at,round(4*wind)),dot(at,round(26*across)));
        lane.y += .16*(group-.5);
        float ridge = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(lane,.63),log2(max(1,footprint*.31))).g;
        float swept = smoothstep(.42,.73,ridge+.55*(group-.52)+.15*(bank.g-.52));
        tint = lerp(crust,.5+resolved*(.33-.83*swept+.15*tone),flat);
    }
    return crust;
}

// The weather volume has eight cells across 512 m. Let those pockets
// shelter whole banks of snow and the finer red noise roughen their edges.
float WindScour(float3 normal, float2 xz, float footprint)
{
    float slope = length(normal.xz);
    [branch] if (slope<=.08 || footprint>=4) return 0;
    float2 at = (_UplandPhase[0].xy*4+xz)/512;
    float4 shelter = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(at,.45),0);
    float exposure = slope-.42*dot(normal.xz,_CloudTrade.xz);
    float cut = smoothstep(.11,.21,exposure+.22*(.5-shelter.g)+.05*(.5-shelter.r));
    return cut*smoothstep(.08,.14,slope)*(1-smoothstep(1,4,footprint));
}

float3 UplandSurface(out float green, out float3 grit, float3 p, float footprint, float2 xz, float3 normal, Upland u, bool stained, float grains = 0, float4 fern = 0)
{
    float3 q = Domain(p,_WorldVariant);
    Slope s = SlopeOf(u,normal);
    float4 kind; float2 climate; float3 hold;
    float wood, eye = footprint*max(1,_ScaledScreenParams.y);
    float near = 1-smoothstep(520,1500,eye);
    // Only the crown shading needs the long axis of the pixel. Keep
    // glades on the same habitat survey as the last individual trees.
    float3 toEye = _CanopyEye.xyz-float3(xz.x,s.height,xz.y);
    float incidence = abs(dot(normal,toEye))*rsqrt(max(1,dot(toEye,toEye)));
    float canopySpan = footprint/max(.04,incidence);
    float3 rock = HighlandGround(q,s,footprint,near,kind,climate,wood,hold,grit,1,canopySpan);
    green = hold.y*saturate(1-climate.x-climate.y)*(1-kind.x);
    [branch] if (stained && _LodeMains>0) rock = HillStain(rock,p,xz,u.height,footprint,normal);
    rock = lerp(rock,fern.rgb,fern.a);
    [branch] if (near>0) rock = lerp(rock,Canopy(rock,p,s.rise,xz,s.held,eye,kind,climate,hold,s.height,max(s.flow,saturate(-s.cut)),true),near*(1-wood));
    // Both meshes see the same titanium beach. Beyond the individual storm
    // layers use the broad band and the midpoint of the swept cover.
    if (stained && near>0) grains = BlackSand(q,u.height)*smoothstep(.86,.97,normal.y);
    rock = lerp(rock,float3(.045,.041,.055),.85*.94*(.62+.38*.5)*near*grains);
    [branch] if (SnowAbout(xz))
    {
        float tint;
        float crust = WindCrust(xz,footprint,length(normal.xz),tint);
        SnowLayer snow = SnowOnLand(xz,q,u.height,normal,.7*kind.z,crust,footprint);
        // Scour removes the same fraction of a thin dusting as of deep snow.
        // Weight the revealed slate by cover only once, as on the contact mesh.
        float scour = WindScour(normal,xz,footprint);
        [branch] if (scour*snow.cover>0) rock = lerp(rock,WetRock(q,s,crust,footprint),scour*snow.cover);
        snow.cover *= 1-scour;
        rock = SnowOver(rock,snow,normal.y,tint);
    }
    return rock;
}

float3 UplandRock(float3 p, float footprint, float2 xz, float3 normal, Upland u, bool stained, float grains = 0, float4 fern = 0)
{
    float green; float3 grit;
    return UplandSurface(green,grit,p,footprint,xz,normal,u,stained,grains,fern);
}

// Adapt to the moonlit bank and slopes, leaving the foreground in darkness.
// Apply before haze on both meshes. Roll off the gain on bright reflections.
float _GroundMoon;
float3 MoonlitGround(float3 light, float dist)
{
    [branch] if (_GroundMoon<=0) return light;
    float gain = 7*_GroundMoon*smoothstep(5,24,dist)*(1-smoothstep(1200,3500,dist));
    return light*(1+gain/(1+45*max(light.r,max(light.g,light.b))));
}

float3 HighlandLight(float3 rock, float facing, float beam, Upland u)
{
    float open = lerp(.34,1,u.open*u.open);
    float3 diffuse = GroundLight()*(.59-.12*saturate(-facing))*open;
    float3 sun = _UplandLight.rgb*HighlandSunGain(_LocalSun.x,Aerosol(_WorldVariant),u.height);
    return rock*(diffuse+.47*sun*beam*saturate(facing)*u.sun);
}

// Every world but the Highland ones. Ground close by draws its own ore, so it asks
// for the land without it, and it has its own Upland already.
float3 PlainRock(float h, float footprint, float2 xz, float3 normal, bool stained, float sandCover = 0)
{
    float3 offset = ArcOffset(xz), p = _SphereOrigin.xyz+offset;
    float3 q = Domain(p,_WorldVariant);
    float mass = Continent(q);
    float detail = Field(RotateBand(q)*.00027);
    float3 rock = RegionalPalette(q,TerrainPalette(mass,h,detail,_WorldVariant),h,_WorldVariant);
    rock = Bedrock(offset*_TerrainDomain[(int)_WorldVariant].w,rock,h,footprint)*(.52+.35*detail+.29*abs(Field(q*.0151)-.5));
    float distanceToEye = footprint*max(1,_ScaledScreenParams.y);
    float3 climate = Climate(q,_WorldVariant);
    float4 region = BiomeWeights(q,h,footprint,climate);
    float3 bands = ThermalBands(q,h,_WorldVariant,climate), hold = PlantHold(bands.z,normalize(p),_WorldVariant,0);
    float lowland = smoothstep(.1,1.3,h)*smoothstep(.61,.96,normal.y);
    rock = lerp(rock,BiomeTint(region,_WorldVariant,bands.xy,hold)*(.58+.71*detail),.76*lowland);
    [branch] if (stained && _LodeMains>0) rock = HillStain(rock,p,xz,h,footprint,normal);
    float grains = stained ? BlackSand(q,h) : 0;
    [branch] if (grains>0) sandCover = grains*SandLaminae(p,h,footprint);
    bool snowy = SnowAbout(xz);
    SnowLayer snow = (SnowLayer)0;
    [branch] if (snowy)
    {
        snow = SnowOnLand(xz,q,h,normal,.7*region.z,detail,footprint);
        // Only uncovered grains tint the beach. Divide out the ground weight
        // that SnowOver applies below so thin patches fade just once.
        if (BroadSand()) sandCover *= (1-snow.cover)/(1-SnowOpacity*snow.cover);
    }
    rock = lerp(rock,float3(.045,.041,.055),sandCover*smoothstep(.80,.96,normal.y));
    rock = Canopy(rock,p,h,xz,normal,distanceToEye,region,bands.xy,hold,h,0,false);
    [branch] if (snowy) rock = SnowOver(rock,snow,normal.y,detail);
    return rock;
}

float3 RegionalRock(float h, float footprint, float2 xz, float3 normal, bool stained)
{
    [branch] if (Highland(_WorldVariant))
    {
        float3 p = _SphereOrigin.xyz+ArcOffset(xz);
        Upland u = ReadUpland(xz,normalize(p+float3(0,_SphereOrigin.w,0)),footprint);
        u.height = h;
        return UplandRock(p,footprint,xz,normal,u,stained);
    }
    return PlainRock(h,footprint,xz,normal,stained);
}

float3 RegionalLighting(float3 rock, float facing, float3 pos)
{
    return rock*TerrainLight(facing,CloudBeam(pos));
}

half4 RegionalColor(float3 pos, float h, float2 xz)
{
    float range = length(xz-_GroundObserver.xz);
    float distanceToEye = distance(_WorldSpaceCameraPos,pos);
    float coverage = RegionalBlend(ContactRange(xz-_GroundObserver.xz,h))*(1-smoothstep(9000,10900,range))
            *(1-smoothstep(3050,5560,_TerrainFocus.z));
    // The sea has no depth out here. Land that has sunk behind the horizon is
    // hidden by the water in front of it, as in Highland.shader.
    float eye = max(.03,_SeaDistance+AirTangent(_WorldSpaceCameraPos).y);
    float fall = AirTangent(pos-_WorldSpaceCameraPos).y/max(.001,distanceToEye);
    float slant = fall*(_SphereOrigin.w+eye), chord = slant*slant-eye*(2*_SphereOrigin.w+eye);
    float sea = chord>0 && slant<0 ? eye*(2*_SphereOrigin.w+eye)/(sqrt(chord)-slant) : 1e9;
    coverage *= lerp(1,saturate(1.5-(distanceToEye-sea)/max(4,.004*distanceToEye)),smoothstep(2000,4000,range));
    // Let the sky's volumetric layer occlude distant terrain during entry.
    float overhead = smoothstep(_CloudLayer.x-100,_CloudLayer.y,_TerrainFocus.z);
    coverage *= 1-overhead*saturate(.24+_CloudLayer.z);
    // A grazing pixel can cover both sides of the waterline. Resolve the
    // projected bed coverage instead of toggling the whole pixel at datum.
    coverage *= saturate(.5 + (h+_SurfDomain.x)/max(.001,fwidth(h)));
    clip(coverage-.002);
    float footprint = distanceToEye/max(1,_ScaledScreenParams.y);
    float2 dx = ddx(xz), dy = ddy(xz);
    DuneSample dune = ReadDunes(xz,dx,dy);
    float4 scar = ExcavatedStone(float3(xz.x,h,xz.y),footprint,-1,false,dune.share*dune.cover);
    // The triangles fold as they change size. Light the ground by its survey,
    // which stands still, and only a crater newer than that by its own faces.
    float3 up = ReliefNormal(xz,xz-_GroundObserver.xz,dx,dy).xyz;
    float3 face = TransformWorldToObjectDir(SafeNormalize(cross(ddy(pos),ddx(pos))));
    up = normalize(lerp(up,face.y<0 ? -face : face,scar.a));
    float3 rock = 0;
    [branch] if (dune.share<1)
    {
        rock = RegionalRock(h,footprint,xz,up,true);
        rock = RegionalLighting(lerp(rock,scar.rgb,scar.a),dot(TransformObjectToWorldNormal(up),_MainLightPosition.xyz),pos);
    }
    [branch] if (dune.share>0)
    {
        SandScene scene = (SandScene)0;
        scene.normal = up;
        scene.form = scar.a;
        scene.view = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(pos));
        scene.sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
        scene.dist = distanceToEye;
        scene.height = h;
        scene.shadow = CloudBeam(pos);
        scene.ao = scene.tread.sun = scene.tread.sky = 1;
        scene.scar = scar;
        float3 sand = SnowOnDune(ShadeSand(dune,xz,dx,dy,scene),xz,h,up,footprint,scene.shadow);
        rock = lerp(rock,sand,dune.share);
    }
    [branch] if (_PaneBedCount>0 && _WorldVariant==1)
        rock = PanewortPaint(rock,xz,dx,dy,TerrainLight(dot(TransformObjectToWorldNormal(up),_MainLightPosition.xyz),CloudBeam(pos)));
    rock = MoonlitGround(rock,distanceToEye);
    float extinction = distanceToEye*_MarineFog.w;
    float fog = 1-exp(-min(36,extinction*extinction));
    float3 haze = HazeRadiance(PlanetVector(TransformWorldToObjectDir(pos-_WorldSpaceCameraPos)));
    return half4(ExteriorAir(lerp(rock,haze,fog),pos,distanceToEye,fog,1),coverage);
}
#endif
