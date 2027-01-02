#ifndef HELIOPAUSE_SNOW
#define HELIOPAUSE_SNOW

// New snow on whatever faces the sky. Snowfall.cs works out how much has fallen
// and what has blown off or melted. Depth 1 closes over level ground.
#ifndef HELIOPAUSE_MARINE_SKY
TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
#endif
float4 _Snow;     // where the observer is, for hulls; Celsius at the sea; share since the ship came
#ifndef HELIOPAUSE_AERIAL_PERSPECTIVE
float4 _SnowCoat; // own hull, its drives, flakes in the air, drops on warm glass
#endif
float4 _SnowPlane; // height above the sea, also over a pit where _WaterPlane is lowered
float4 _SnowUp;   // up in the scene, how hard the wind drives it
float4 _SnowWay;  // downwind in the scene, metres a second
float4x4 _SnowToRoof;
TEXTURE2D(_SnowRoof);

#ifndef HELIOPAUSE_SNOW_TINT
#define HELIOPAUSE_SNOW_TINT
static const float3 SnowTint = float3(.65,.695,.74);
#endif
#ifdef HELIOPAUSE_MARINE_SKY
#include "SnowField.hlsl"
#endif

// One under open sky, zero beneath the ship. On open ground eddies carry flakes
// in under the hull, further the higher it hangs. No room gets that allowance.
float SnowSky(float3 p, bool ground)
{
    if (_SnowToRoof._44 < .5) return 1;
    float3 q = mul(_SnowToRoof,float4(p,1)).xyz;
    // The picture ends at the hull, the soft edge on the ground beyond it.
    if (any(abs(q.xy-.5) >= (ground ? .57 : .492))) return 1;
    const float slack = .014;
    float2 size;
    _SnowRoof.GetDimensions(size.x,size.y);
    float open = 0;
    [branch] if (ground)
    {
        // Anchor the taps to the roof. Rotating them per pixel puts dots in
        // both the cover and the normal derived from its height. A tap fades
        // to zero before it leaves the footprint, even across a cell edge.
        float2 stride = float2(52,38)/2.5;
        float2 cell = q.xy*size/stride, centre = floor(cell)+.5;
        float total = 0, blocked = 0, gap = 0;
        [loop] for (int j=-2; j<=2; ++j)
        [unroll] for (int k=-2; k<=2; ++k)
        {
            float2 tap = centre+float2(j,k), delta = (tap-cell)/2.5;
            float weight = saturate(1-dot(delta,delta));
            weight *= weight;
            float2 at = tap*stride;
            float below = any(at<0) || any(at>=size) ? 0 : max(0,q.z-LOAD_TEXTURE2D(_SnowRoof,int2(at)).r-slack);
            total += weight;
            blocked += weight*step(1e-5,below);
            gap += weight*below;
        }
        // A low hull has a narrower transition than a high one.
        float reach = clamp(3.5*gap/max(blocked,1e-5),.12,1);
        open = saturate(.5+(.5-blocked/total)/reach);
        float2 rim = abs(q.xy-.5);
        open = lerp(open,1,smoothstep(.52,.568,max(rim.x,rim.y)));
        // The stern ramp is let down on snow that already lies there.
        return lerp(open,1,smoothstep(-15.8,-17.8,p.z));
    }
    // Blend between four samples a hand apart, so the edge has no steps.
    float2 stride = float2(4.5,3.1), at = q.xy*size/stride-.5, low = floor(at), blend = smoothstep(0,1,at-low);
    [unroll] for (int k=0; k<4; ++k)
    {
        float2 side = float2(k&1,k>>1), share = lerp(1-blend,blend,side);
        float roof = LOAD_TEXTURE2D(_SnowRoof,int2(clamp((low+side+.5)*stride,0,size-1))).r;
        open += share.x*share.y*step(q.z,roof+slack);
    }
    return open;
}

struct SnowSkin
{
    float cover;  // share of this spot that is snow
    float height; // metres, for the relief of its edge
    float grain;  // the finest of the noise, about .5
};

// It lies on the flat first, then creeps over the shoulders. Wind packs it
// against the side that faces it and leaves more behind a crest. The levels of
// the noise are chosen by hand, because this runs inside branches.
static const float SnowCells = 24; // across the volume, one step coarser than it is stored
// Stuck is what the wind has driven against a steep face, from none to 1.
SnowSkin SnowLies(float depth, float stuck, float3 p, float3 n, float3 up, float3 way, float pixel)
{
    SnowSkin s;
    float rise = dot(n,up), hold = smoothstep(.30,.86,rise-.20*_SnowUp.w*dot(n,way)*(1-abs(rise)));
    float4 broad = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p*.37,log2(max(1,pixel*24)));
    // Up close the light would show every cell of the noise as a flat facet, so
    // the way from one cell to the next is rounded.
    float3 grid = (p*2.9+.11*broad.agr)*SnowCells+.5, cell = floor(grid), ease = grid-cell;
    ease *= ease*ease*(ease*(ease*6-15)+10);
    float4 fine = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,(cell+ease-.5)/SnowCells,max(1,log2(max(1,pixel*190))));
    float grain = .45*broad.g+.33*fine.g+.22*fine.a;
    s.grain = .55*fine.g+.45*fine.a;
    float laid = hold*depth*1.75+(grain-.5)*(1.35-.55*min(1,depth));
    float soft = .10+.15*smoothstep(.01,.2,pixel);
    s.cover = smoothstep(.34-soft,.34+soft,laid)*saturate(depth*14)*smoothstep(.02,.12,hold);
    [branch] if (stuck>.01)
    {
        // Driven snow starts as a dusting of single grains and closes from there.
        float rough = .30*broad.g+.38*fine.g+.32*fine.a;
        float dust = .50*saturate(2.4*stuck)*smoothstep(.36,.60,rough+.22*stuck);
        s.cover = max(s.cover,max(dust,.96*smoothstep(.08,.78,1.25*stuck+(rough-.5)*1.5)));
    }
    s.height = s.cover*(.004+.012*max(min(1,depth)*hold,.6*stuck)+.0022*fine.a);
    return s;
}

SnowSkin SnowLies(float depth, float3 p, float3 n, float3 up, float3 way, float pixel) { return SnowLies(depth,0,p,n,up,way,pixel); }

// Shade the rounded edge from the height itself, at whatever scale it is seen.
float3 SnowRelief(float3 dx, float3 dy, float3 n, float height, float pixel)
{
    float3 a = cross(dy,n), b = cross(n,dx);
    float det = dot(dx,a);
    float3 slope = sign(det)*(ddx(height)*a+ddy(height)*b)*saturate(.012/max(1e-5,pixel));
    return SafeNormalize(abs(det)*n-slope);
}

#ifdef HELIOPAUSE_HULL_SURFACE
// What the wind has driven against the four sides of things, to +x, -x, +z and -z
// of the scene. HullFrost.cs keeps the account.
float4 _HullDrift; // on the ship on which the player stands
float4 _LandDrift; // on whatever stands on the ground, as homes do
float4 _HullHoar;  // hoar on her skin, on her drives, heat of the drives
float4 _DriftWay;  // downwind before the wind turned, 1 if it ever has
float4x4 _SnowToLee, _DriftToLee;
TEXTURE2D(_SnowLee); TEXTURE2D(_DriftLee);

// How much of a face the wind reached, from the picture of the ship from upwind,
// and how far the spot stands out before what is around it.
float2 SnowLee(TEXTURE2D(picture), float4x4 frame, float3 p, float3 n)
{
    if (frame._44 < .5) return float2(1,0);
    // Ask a step in front of the face. Outside that is open air, whichever way the face
    // slants. Behind a pane it is still the room, so nothing sticks to the frames in there.
    const float ahead = .30;
    float3 q = mul(frame,float4(p+ahead*n,1)).xyz;
    if (any(abs(q.xy-.5) >= .49)) return float2(1,0);
    float2 size;
    picture.GetDimensions(size.x,size.y);
    float deep = length(frame[2].xyz), slack = .05*deep, level = q.z-ahead*dot(n,frame[2].xyz), open = 0, proud = 0;
    // Eddies fray the edge of a shelter. Blended between four samples it has no steps.
    float2 fray = sin(p.yz*5.3+p.zx*2.9)+.6*sin(p.zy*13.7-p.xz*9.1);
    const float stride = 5;
    float2 at = (q.xy*size+2.4*fray)/stride-.5, low = floor(at), blend = smoothstep(0,1,at-low);
    [unroll] for (int k=0; k<4; ++k)
    {
        float2 side = float2(k&1,k>>1), share = lerp(1-blend,blend,side);
        float gap = LOAD_TEXTURE2D(picture,int2(clamp((low+side+.5)*stride,0,size-1))).r;
        open += share.x*share.y*step(q.z-slack,gap);
        proud += share.x*share.y*saturate((gap-level-.10*deep)/(.35*deep));
    }
    return float2(open,proud);
}

// Snow stuck to a face that looks into the wind, or has done so before.
float SnowStuck(float4 sides, float3 p, float3 n, float3 dx, float3 dy, float3 nx, float3 ny, bool ship)
{
    float2 h = n.xz*n.xz;
    float stuck = dot(h,float2(n.x>0 ? sides.x : sides.y,n.z>0 ? sides.z : sides.w));
    [branch] if (stuck<.01) return 0;
    // Nothing is driven upwards. An overhang keeps clean.
    stuck *= smoothstep(-.45,-.05,dot(n,_SnowUp.xyz));
    float edge = 0;
    [branch] if (ship)
    {
        float fresh = smoothstep(.02,.30,dot(n,-_SnowWay.xyz)), old = _DriftWay.w*smoothstep(.02,.30,dot(n,-_DriftWay.xyz))*(1-fresh);
        float2 lee = 0;
        [branch] if (fresh>0) lee += fresh*SnowLee(_SnowLee,_SnowToLee,p,n);
        [branch] if (old>0) lee += old*SnowLee(_DriftLee,_DriftToLee,p,n);
        stuck *= lee.x;
        edge = lee.y;
    }
    // Rounded edges, ribs and bolts catch most.
    float bend = dot(dx,nx)+dot(dy,ny), size = dot(dx,dx)+dot(dy,dy);
    edge = max(edge,saturate(bend/max(1e-8,size)*.012));
    return saturate(stuck*(.50+1.05*edge));
}

// Ship, trike and freight. Bit 30 of the renderer's value marks something that
// travels and brings its own depth, bit 29 one with no rooms. All else belongs to the ship on which the
// player stands, or has stood beside it since before the snow. Dry is a face that
// belongs to a room, or the back of a plate that somebody sees from inside.
void SnowOnHull(uint tag, float3 p, float3 local, float3 n, bool dry, float wetness, inout SurfaceData s, inout float3 normal)
{
#ifdef HULL_TABLE
    // All of them travel. Chosen by the tag, the next line makes a cast that Metal refuses,
    // and the hulls come out in one flat blue.
    const bool own = true;
#else
    bool own = (tag>>30)&1;
#endif
    [branch] if ((own ? (tag&0xfffffff)!=0 : any(float4(_Snow.x,_SnowCoat.xy,_HullHoar.x+_HullHoar.y)>.004) || any(_HullDrift+_LandDrift>.004))==false) return;
    float3 up = _SnowUp.xyz, way = _SnowWay.xyz;
    float depth, stuck = 0, hoar = 0;
    float3 dx = ddx(p), dy = ddy(p), nx = ddx(n), ny = ddy(n);
    if (own)
    {
        dry = dry || _Shelter>0 || _Shelter<0 && !((tag>>29)&1);
        depth = dry ? 0 : (tag&255)*(1.6/255);
        [branch] if (!dry && (tag&0xfffff00)!=0)
            stuck = SnowStuck(float4((tag>>8)&31,(tag>>13)&31,(tag>>18)&31,(tag>>23)&31)/31,p,n,dx,dy,nx,ny,false);
        p = local;
        n = TransformWorldToObjectNormal(n);
        up = TransformWorldToObjectDir(up);
        way = TransformWorldToObjectDir(way);
    }
    else
    {
        // The skin around the drives warms with them.
        float drive = smoothstep(2.9,3.5,abs(p.x))*smoothstep(-5,-7.5,p.z);
        depth = lerp(_SnowCoat.x,_SnowCoat.y,drive);
        float3 q = _SnowToRoof._44<.5 ? 9 : mul(_SnowToRoof,float4(p,1)).xyz;
        bool ship = !any(abs(q-.5)>.51);
        if (!ship) depth = _Snow.x;
        // No room lets it in, whichever way its walls look.
        dry = dry || _Shelter!=0;
        if (dry) depth = 0;
        else
        {
            float4 sides = ship ? _HullDrift*(1-drive*_HullHoar.z) : _LandDrift;
            [branch] if (any(sides>.004)) stuck = SnowStuck(sides,p,n,dx,dy,nx,ny,ship);
            hoar = ship ? lerp(_HullHoar.x,_HullHoar.y,drive) : 0;
        }
    }
    dx = ddx(p); dy = ddy(p);
    float pixel = max(length(dx),length(dy));
    SnowSkin skin = (SnowSkin)0;
    float rise = dot(n,up);
    bool lies = depth>.004 && rise>.12;
    // Without wind a little ice grows out of the air, where a face sees the sky.
    hoar *= smoothstep(-.25,.75,rise)*(1-saturate(2*stuck));
    [branch] if (lies || stuck>.01 || hoar>.01)
    {
        // A wall or a slope asks for the sky a step in front of it, as in SnowLee.
        float sky = own ? 1 : 0;
        [branch] if (!own && (lies || hoar>.01)) sky = SnowSky(p+.35*(1-smoothstep(.75,.95,rise))*n,false);
        skin = SnowLies(lies ? depth*sky : 0,stuck,p,n,up,way,pixel);
        // Fine needles: a breath of white that never closes.
        float thin = (1-wetness)*hoar*sky*smoothstep(.30,.72,skin.grain+.25*hoar)*.42*(1-skin.cover);
        s.albedo = lerp(s.albedo,SnowTint,thin);
        s.smoothness = lerp(s.smoothness,.34,thin);
        s.metallic *= 1-thin;
        s.clearCoatMask *= 1-thin;
    }
    float3 bed = SnowRelief(dx,dy,n,skin.height,pixel);
    if (own) bed = TransformObjectToWorldNormal(bed);
    skin.cover *= 1-wetness;
    normal = normalize(lerp(normal,bed,skin.cover));
    s.albedo = lerp(s.albedo,SnowTint,skin.cover);
    s.smoothness = lerp(s.smoothness,.24,skin.cover);
    s.metallic *= 1-skin.cover;
    s.clearCoatMask *= 1-skin.cover;
    s.occlusion = lerp(s.occlusion,1,.6*skin.cover);
    s.emission *= 1-.7*skin.cover;
}
#endif

#ifdef HELIOPAUSE_REGIONAL_TERRAIN
// The snow of one spot of the ground, by its metres east and north of the ship.
SnowMap SnowAt(float2 xz, float h, float3 n)
{
    return SnowDrift(ReadSnow(ArcPoint(xz)/_SphereOrigin.w+float3(0,1,0),_WorldVariant),h,n);
}

// Seen from a distance the grain is gone.
SnowLayer SnowOnLand(float2 xz, float3 q, float h, float3 n, float shade, float tone, float footprint)
{
    float bare = 1-smoothstep(.61,.96,n.y);
    return GroundSnow(SnowAt(xz,h,n),SnowWarmer(q,h,n,bare,shade,footprint,SnowSun(_WorldVariant)),n.y,tone);
}

// Dunes light themselves, so what lies on them comes with its own light. Lay is the
// normal of the snow where it is rounder than its bed, share how much of it stays.
float3 SnowOnDune(float3 lit, float2 xz, float h, float3 n, float3 lay, float share, float footprint, float beam)
{
    [branch] if (!SnowAbout(xz)) return lit;
    float3 q = Domain(ArcPoint(xz),_WorldVariant), sun = SnowSun(_WorldVariant);
    float depth = SnowDepth(SnowAt(xz,h,n),SnowWarmer(q,h,n,0,0,footprint,sun));
    depth = min(depth,lerp(.75,1.6,share*share))*share;
    [branch] if (depth<=.004) return lit;
    float tone = Field(RotateBand(q)*.00027), fine = Field(q*.13)*(1-smoothstep(2,7,footprint));
    return lerp(lit,SnowReflectance(tone)*TerrainLight(dot(lay,sun),beam),SnowOpacity*SnowHeld(depth,n.y,lerp(tone,fine,.4)));
}

float3 SnowOnDune(float3 lit, float2 xz, float h, float3 n, float footprint, float beam)
{
    return SnowOnDune(lit,xz,h,n,n,1,footprint,beam);
}

// Single crystals flash as the eye moves. Each cell of a fixed grid holds one,
// and coarser grids take over before the cells shrink below a pixel.
float SnowGlint(float2 xz, float3 n, float3 l, float3 v, float footprint, float dist)
{
    float lobe = pow(saturate(dot(n,normalize(l+v))),7)*(1-smoothstep(5,13,dist));
    if (lobe<.02) return 0;
    float level = log2(max(.0018,footprint)/.0018), first = floor(level), sum = 0;
    [unroll] for (int k=0; k<2; ++k)
    {
        uint2 c = (uint2)(int2)floor(xz/(.0018*exp2(first+k)));
        uint h = c.x*1597334677u^c.y*3812015801u^(uint)(first+k)*2798796415u;
        h = (h^h>>15)*2246822519u;
        h ^= h>>13;
        float bright = (h&1023)/1023.0;
        sum += (k==0 ? 1-level+first : level-first)*step(1-.0035*lobe,(h>>10)/4194303.0)*bright*bright;
    }
    return sum*lobe;
}

// Loose snow runs over the ground in long threads once the wind is strong. The
// value is how much of the ground it hides.
float SnowDrift(float2 xz, float depth, float dist, float low, float footprint)
{
    float lift = smoothstep(6,15,length(_AirMass.xy))*saturate(1.5*depth)*saturate(1-3*_RainAmount);
    [branch] if (lift<=0) return 0;
    float2 way = _AirMass.xy/max(.1,length(_AirMass.xy)), q = xz-_WindDrift.xz*.7;
    q = float2(dot(q,way),dot(q,float2(-way.y,way.x)));
    float4 bend = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(q/47,.37),0);
    float4 thread = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        float3(q.x/23,q.y/3.9+.8*bend.g,.71),log2(max(1,footprint*26)));
    return lift*smoothstep(.46,.72,.60*thread.r+.40*bend.a)*saturate(.30+1.6*(1-abs(low)))*smoothstep(3,14,dist);
}
#endif
#endif
