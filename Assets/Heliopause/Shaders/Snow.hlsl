#ifndef HELIOPAUSE_SNOW
#define HELIOPAUSE_SNOW

// New snow on whatever faces the sky. Snowfall.cs works out how much has fallen
// and what has blown off or melted. Depth 1 closes over level ground.
#ifndef HELIOPAUSE_MARINE_SKY
TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
#endif
float4 _Snow;     // on open ground in the cold, Celsius at the sea, share since the ship came
#ifndef HELIOPAUSE_AERIAL_PERSPECTIVE
float4 _SnowCoat; // own hull, its drives, flakes in the air, drops on warm glass
#endif
float4 _SnowPlane; // height above the sea, also over a pit where _WaterPlane is lowered
float4 _SnowUp;   // up in the scene, how hard the wind drives it
float4 _SnowWay;  // downwind in the scene, metres a second
float4x4 _SnowToRoof;
TEXTURE2D(_SnowRoof);

static const float3 SnowTint = float3(.65,.695,.74);

// One under open sky, zero beneath the ship. On open ground eddies carry flakes
// in under the hull, further the higher it hangs. No room gets that allowance.
float SnowSky(float3 p, float rise, float swirl, bool ground)
{
    if (_SnowToRoof._44 < .5) return 1;
    float3 q = mul(_SnowToRoof,float4(p,1)).xyz;
    // The picture ends at the hull, the soft edge on the ground beyond it.
    if (any(abs(q.xy-.5) >= (ground ? .57 : .492))) return 1;
    // Steep plating crosses much depth within one cell of the picture.
    float slack = .014+.05*(1-rise);
    float2 size;
    _SnowRoof.GetDimensions(size.x,size.y);
    float open = 0;
    [branch] if (ground)
    {
        // Look around first. A soft edge that began only at the outline of the
        // hull would end there in a line.
        float gap = 0, found = 0, turn = 6.283*swirl;
        [unroll] for (int j=0; j<8; ++j)
        {
            float a = turn+j*2.4;
            float2 at = q.xy*size+float2(52,38)*sqrt((j+.5)/8)*float2(cos(a),sin(a));
            float below = any(at<0) || any(at>=size) ? 0 : max(0,q.z-LOAD_TEXTURE2D(_SnowRoof,int2(at)).r-slack);
            gap += below;
            found += step(1e-5,below);
        }
        if (found<.5) return 1;
        float2 reach = float2(52,38)*clamp(3.5*gap/found,.12,1);
        [unroll] for (int k=0; k<16; ++k)
        {
            float a = turn+k*2.4;
            float2 at = q.xy*size+reach*sqrt((k+.5)/16)*float2(cos(a),sin(a));
            open += .0625*(any(at<0) || any(at>=size) ? 1 : step(q.z,LOAD_TEXTURE2D(_SnowRoof,int2(at)).r+slack));
        }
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

// Metres of ground cool the air at the rate Habitat uses.
float SnowChill(float height) { return 1-smoothstep(.5,3.5,_Snow.y-.16*max(0,height)); }

struct SnowSkin
{
    float cover;  // share of this spot that is snow
    float height; // metres, for the relief of its edge
};

// It lies on the flat first, then creeps over the shoulders. Wind packs it
// against the side that faces it and leaves more behind a crest. The levels of
// the noise are chosen by hand, because this runs inside branches.
static const float SnowCells = 24; // across the volume, one step coarser than it is stored
SnowSkin SnowLies(float depth, float3 p, float3 n, float3 up, float3 way, float pixel)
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
    float laid = hold*depth*1.75+(grain-.5)*(1.35-.55*min(1,depth));
    float soft = .10+.15*smoothstep(.01,.2,pixel);
    s.cover = smoothstep(.34-soft,.34+soft,laid)*saturate(depth*14)*smoothstep(.02,.12,hold);
    s.height = s.cover*(.004+.012*min(1,depth)*hold+.0022*fine.a);
    return s;
}

// Shade the rounded edge from the height itself, at whatever scale it is seen.
float3 SnowRelief(float3 dx, float3 dy, float3 n, float height, float pixel)
{
    float3 a = cross(dy,n), b = cross(n,dx);
    float det = dot(dx,a);
    float3 slope = sign(det)*(ddx(height)*a+ddy(height)*b)*saturate(.012/max(1e-5,pixel));
    return SafeNormalize(abs(det)*n-slope);
}

#ifdef HELIOPAUSE_HULL_SURFACE
// Ship, trike and freight. Bit 30 of the renderer's value marks something that
// travels and brings its own depth, bit 29 one with no rooms. All else belongs to the ship on which the
// player stands, or has stood beside it since before the snow.
void SnowOnHull(float3 p, float3 local, float3 n, inout SurfaceData s, inout float3 normal)
{
    uint tag = unity_RendererUserValue;
    bool own = (tag>>30)&1;
    [branch] if (max(own ? tag&255 : 0,max(_Snow.x,max(_SnowCoat.x,_SnowCoat.y)))<=.004) return;
    float3 up = _SnowUp.xyz, way = _SnowWay.xyz;
    float depth;
    if (own)
    {
        depth = _Shelter>0 || _Shelter<0 && !((tag>>29)&1) ? 0 : (tag&255)*(1.6/255);
        p = local;
        n = TransformWorldToObjectNormal(n);
        up = TransformWorldToObjectDir(up);
        way = TransformWorldToObjectDir(way);
    }
    else
    {
        // The skin around the drives warms with them.
        depth = lerp(_SnowCoat.x,_SnowCoat.y,smoothstep(2.9,3.5,abs(p.x))*smoothstep(-5,-7.5,p.z));
        float3 q = _SnowToRoof._44<.5 ? 9 : mul(_SnowToRoof,float4(p,1)).xyz;
        if (any(abs(q-.5)>.51)) depth = _Shelter>0 ? 0 : _Snow.x*SnowChill(dot(_SnowPlane,float4(p,1)));
        if (_Shelter<0) depth = 0;
    }
    float3 dx = ddx(p), dy = ddy(p);
    float pixel = max(length(dx),length(dy));
    SnowSkin skin = (SnowSkin)0;
    [branch] if (depth>.004 && dot(n,up)>.12)
    {
        if (!own) depth *= SnowSky(p,dot(n,up),0,false);
        skin = SnowLies(depth,p,n,up,way,pixel);
    }
    float3 bed = SnowRelief(dx,dy,n,skin.height,pixel);
    if (own) bed = TransformObjectToWorldNormal(bed);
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
// Seen from a distance the grain is gone and only the snowline is left.
float3 SnowOnLand(float3 rock, float h, float rise, float tone)
{
    float depth = _Snow.x*SnowChill(h+14*(tone-.5));
    // Wind leaves old crust, fresh powder and thin places, so it is never one white.
    float held = smoothstep(.10,.75,depth*smoothstep(.45,.92,rise)*1.75+.5*(tone-.5));
    return lerp(rock,SnowTint*(.80+.34*tone),.90*held);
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
float SnowDrift(float2 xz, float dist, float low, float footprint)
{
    float lift = smoothstep(6,15,length(_AirMass.xy))*saturate(1.5*_Snow.x)*saturate(1-3*_RainAmount);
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
