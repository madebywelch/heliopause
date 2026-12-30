#ifndef HELIOPAUSE_UPLAND
#define HELIOPAUSE_UPLAND
// Reads the nested maps that ReliefView keeps round the eye, and the globe
// behind them. Only Vesper has them. _UplandOn is nought elsewhere.
#define UPLAND_LEVELS 10
#define UPLAND_SIZE 1024
TEXTURE2D_ARRAY(_UplandHeight); TEXTURE2D_ARRAY(_UplandCover); TEXTURE2D_ARRAY(_UplandShade);
TEXTURECUBE(_UplandGlobe);
float4 _UplandPhase[UPLAND_LEVELS]; // lattice point under the ship, in texels
float4 _UplandRect[UPLAND_LEVELS];  // valid ground, in arc metres from the ship
float4 _UplandLight;                // the sun before any hill stands in its way
float4 _UplandGround;               // highest ground nearby, map loaded, latitude sine and cosine

bool Highland(float world) { return _UplandGround.y>.5 && world<.5; }

struct Upland
{
    float height, rise, flow, cut; // metres over the sea and over the valley floor, river, gully
    float2 slope;                  // rise per metre to the east and north
    float2 face;                   // slope across one cell for distant lighting
    float hollow;                  // mean rise to the four neighbours per metre
    float sun, open;               // light and sky that the hills around leave
};

// Height as plants feel it, and as the cold does. See OceanWorld.AboveValley.
float LifeHeight(float rise) { return rise<=10 ? rise : 10+(rise-10)*(1.0/16); }
// Forest soil holds on slopes that stand bare elsewhere.
float3 HeldSlope(float3 n) { return float3(n.x,n.y+.4*(1-n.y),n.z); }

float3 UplandUV(float2 arc, int level)
{
    return float3((_UplandPhase[level].xy+arc*(.25/float(1u<<uint(level)))+.5)*(1.0/UPLAND_SIZE),level);
}

float UplandTap(float3 uv) { return SAMPLE_TEXTURE2D_ARRAY_LOD(_UplandHeight,sampler_LinearRepeat,uv.xy,uv.z,0).r; }

// Metres from a place to the edge of a level, negative outside.
float UplandEdge(float2 arc, int level)
{
    float4 r = _UplandRect[level];
    float2 d = min(arc-r.xy,r.zw-arc);
    return min(d.x,d.y);
}

// Height for a vertex. A level that is still filling, or rests while the ship
// is high above it, leaves its place to the next one that holds ground.
float UplandStand(float2 arc, int level)
{
    [loop] while (level<UPLAND_LEVELS-1 && UplandEdge(arc,level)<4*float(1u<<uint(level))) level++;
    return UplandTap(UplandUV(arc,level));
}

Upland UplandAt(float2 arc, int level, float2 span)
{
    Upland o;
    float3 uv = UplandUV(arc,level);
    const float d = 1.0/UPLAND_SIZE;
    float texel = 4*float(1u<<uint(level));
    o.height = UplandTap(uv);
    float2 plus = float2(UplandTap(uv+float3(d,0,0)),UplandTap(uv+float3(0,d,0)));
    float2 minus = float2(UplandTap(uv-float3(d,0,0)),UplandTap(uv-float3(0,d,0)));
    o.slope = (plus-minus)/(2*texel);
    // The two-cell difference cancels alternating crests and hollows.
    // Keep the shorter difference separate from the snow and shore filters.
    float2 east = float2(.5*d,0);
    o.face = float2(UplandTap(uv+east.xyy)-UplandTap(uv-east.xyy),
                    UplandTap(uv+east.yxy)-UplandTap(uv-east.yxy))/texel;
    o.hollow = (.25*(plus.x+plus.y+minus.x+minus.y)-o.height)/texel;
    // Reuse the slope samples to average the height along a grazing pixel.
    // A box spans variance length squared / 12. Keep the centre in the mix
    // even when the footprint reaches beyond both neighbours.
    float2 size = span/texel;
    float2 weight = size*size;
    o.height += dot(.5*(plus+minus)-o.height,weight)/max(12,1.25*(weight.x+weight.y));
    float4 c = SAMPLE_TEXTURE2D_ARRAY_LOD(_UplandCover,sampler_LinearRepeat,uv.xy,uv.z,0);
    o.rise = 4000*c.x*c.x;
    o.flow = c.y;
    o.cut = c.z*2-1;
    float2 light = SAMPLE_TEXTURE2D_ARRAY_LOD(_UplandShade,sampler_LinearRepeat,uv.xy,uv.z,0).rg;
    o.sun = light.x;
    o.open = light.y;
    return o;
}

Upland UplandMix(Upland a, Upland b, float t)
{
    a.height = lerp(a.height,b.height,t); a.rise = lerp(a.rise,b.rise,t);
    a.flow = lerp(a.flow,b.flow,t); a.cut = lerp(a.cut,b.cut,t);
    a.slope = lerp(a.slope,b.slope,t);
    a.face = lerp(a.face,b.face,t);
    a.hollow = lerp(a.hollow,b.hollow,t);
    a.sun = lerp(a.sun,b.sun,t); a.open = lerp(a.open,b.open,t);
    return a;
}

// The globe carries heights only. Whole ranges are smaller than its texels.
Upland UplandGlobe(float3 n, float footprint)
{
    Upland o = (Upland)0;
    float2 g = SAMPLE_TEXTURECUBE_LOD(_UplandGlobe,sampler_LinearClamp,n,log2(max(1,footprint*(1.0/2600)))).rg;
    o.height = g.x;
    o.rise = max(0,g.y);
    o.sun = o.open = 1;
    return o;
}

// Most pixels read one level. The two only meet where the finer one would alias.
float UplandBlend(float past) { return smoothstep(.5,1,past); }

// Height alone, filtered and blended as below.
float UplandHeight(float2 arc, float footprint)
{
    float want = clamp(log2(max(4,footprint)*.25),0,UPLAND_LEVELS-1);
    int level = int(want);
    [loop] while (level<UPLAND_LEVELS-1 && UplandEdge(arc,level)<8*float(1u<<uint(level))) level++;
    float texel = 4*float(1u<<uint(level));
    float t = max(UplandBlend(want-level),1-saturate((UplandEdge(arc,level)-2*texel)/(80*texel)));
    return lerp(UplandTap(UplandUV(arc,level)),UplandTap(UplandUV(arc,min(level+1,UPLAND_LEVELS-1))),t);
}

// arc is metres east and north along the ship's own latitude and longitude, n
// the direction from the centre of the planet.
Upland ReadUpland(float2 arc, float3 n, float footprint, float2 span = 0)
{
    float want = clamp(log2(max(4,footprint)*.25),0,UPLAND_LEVELS);
    // A logical test need not short circuit on the GPU. The globe is not a
    // slice of the array, so even a speculative edge read must stay in range.
    int level = min(int(want),UPLAND_LEVELS-1);
    [loop] while (level<UPLAND_LEVELS-1 && UplandEdge(arc,level)<8*float(1u<<uint(level))) level++;
    float texel = 4*float(1u<<uint(level));
    float edge = UplandEdge(arc,level);
    Upland o;
    [branch] if (want>=UPLAND_LEVELS || edge<2*texel) o = UplandGlobe(n,footprint);
    else
    {
        o = UplandAt(arc,level,span);
        // Fade out by size and before the edge, so no level shows its border.
        float t = max(UplandBlend(want-level),1-saturate((edge-2*texel)/(80*texel)));
        [branch] if (t>0)
        {
            int next = min(level+1,UPLAND_LEVELS-1);
            Upland coarse;
            [branch] if (next==level || UplandEdge(arc,next)<0) coarse = UplandGlobe(n,footprint);
            else coarse = UplandAt(arc,next,span);
            o = UplandMix(o,coarse,t);
        }
    }
    return o;
}

// Arc metres from the ship to a point of the unit sphere.
float2 UplandArc(float3 n)
{
    float3 up = cross(_SphereNorth.xyz,_SphereEast.xyz);
    float s = _UplandGround.z, c = _UplandGround.w;
    float e = dot(n,_SphereEast.xyz), u = dot(n,up), v = dot(n,_SphereNorth.xyz);
    float across = c*u-s*e;
    return _WorldShape[0].x*float2(atan2(s*u+c*e,length(float2(across,v)))-atan2(s,c),atan2(v,across));
}
#endif
