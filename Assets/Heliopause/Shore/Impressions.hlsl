#ifndef HELIOPAUSE_IMPRESSIONS
#define HELIOPAUSE_IMPRESSIONS

// Height maps from Footprints.cs, in ship-centred tangent metres. Red is the
// offset from the undisturbed ground in metres and green is packing, or pale
// dust on bare rock where it is negative.
TEXTURE2D(_TreadNearMap); SAMPLER(sampler_TreadNearMap);
TEXTURE2D(_TreadFarMap); SAMPLER(sampler_TreadFarMap);
TEXTURE2D(_RutWideMap); SAMPLER(sampler_RutWideMap); // Ten times the height and packing of wheel tracks
float4 _TreadNear, _TreadFar, _RutWide; // Centre, 1/span, metres per texel

float4 _TreadRange; // How far a ship's mark lies below the ground and its rim above it, zero while there is none
// A slip face of dry sand swallows the boot to the ankle.
#define TreadFloor max(_TreadRange.x,_WorldVariant==1 ? .110 : .058)
#define TreadRim max(_TreadRange.y,.026)

struct Impression
{
    float2 slide;  // Where the view ray meets the displaced surface
    float2 slope;  // Height gradient there
    float height, packing, sky, sun;
};

float2 TreadSample(float2 xz, float footprint)
{
    float2 a = (xz-_TreadNear.xy)*_TreadNear.z, b = (xz-_TreadFar.xy)*_TreadFar.z;
    float2 fine = 0, broad = 0;
    float close = 1-smoothstep(.42,.49,max(abs(a.x),abs(a.y)));
    if (close>0) fine = SAMPLE_TEXTURE2D_LOD(_TreadNearMap,sampler_TreadNearMap,a+.5,log2(max(1,footprint/_TreadNear.w))).rg;
    if (close<1) broad = SAMPLE_TEXTURE2D_LOD(_TreadFarMap,sampler_TreadFarMap,b+.5,log2(max(1,footprint/_TreadFar.w))).rg
        * (1-smoothstep(.47,.5,max(abs(b.x),abs(b.y))));
    return lerp(broad,fine,close);
}

// Past the fine maps a wheel track is a few pixels wide. Its slopes, tone and
// the shade in its floor still draw two lines across the land.
Impression DistantTracks(float2 xz, float3 n, float3 l, float footprint)
{
    Impression o = (Impression)0;
    o.sky = o.sun = 1;
    if (_RutWide.z<=0) return o;
    float2 a = (xz-_RutWide.xy)*_RutWide.z;
    float edge = max(abs(a.x),abs(a.y));
    if (edge>.5) return o;
    float shown = 1-smoothstep(.40,.5,edge);
    float level = log2(max(1,footprint/_RutWide.w)), e = _RutWide.z*max(_RutWide.w,footprint);
    float2 here = SAMPLE_TEXTURE2D_LOD(_RutWideMap,sampler_RutWideMap,a+.5,level).rg*float2(.1,1)*shown;
    if (abs(here.x)+here.y<.0004) return o;
    o.height = here.x;
    o.packing = here.y;
    o.slope = float2(SAMPLE_TEXTURE2D_LOD(_RutWideMap,sampler_RutWideMap,a+.5+float2(e,0),level).r
            -SAMPLE_TEXTURE2D_LOD(_RutWideMap,sampler_RutWideMap,a+.5-float2(e,0),level).r,
        SAMPLE_TEXTURE2D_LOD(_RutWideMap,sampler_RutWideMap,a+.5+float2(0,e),level).r
            -SAMPLE_TEXTURE2D_LOD(_RutWideMap,sampler_RutWideMap,a+.5-float2(0,e),level).r)*(.05*shown*_RutWide.z/e);
    float sunk = max(0,-here.x);
    o.sky = 1/(1+20*sunk);
    // The wall towards the sun shades the floor of a rut. The floor under a
    // ship's shoe is so wide that most of it stays in the light.
    float wall = .1*shown*SAMPLE_TEXTURE2D_LOD(_RutWideMap,sampler_RutWideMap,a+.5+.14*l.xz*_RutWide.z,level+1.5).r;
    o.sun = 1-saturate(7*min(sunk,max(0,wall-here.x))/max(.12,dot(l,n)));
    return o;
}

// March the view ray from the top of the rim to the bottom of the deepest
// print, then the sun ray back out. n, v and l are unit vectors in the frame
// of the terrain, where y is up.
Impression FindImpression(float2 xz, float3 n, float3 v, float3 l, float dist)
{
    Impression o = (Impression)0;
    o.sky = o.sun = 1;
    float footprint = dist*1.25/max(1,_ScreenParams.y);
    if (_TreadFar.z<=0) return o;
    // One tap of a coarse level tells whether anything lies within reach.
    float2 b = (xz-_TreadFar.xy)*_TreadFar.z;
    float edge = max(abs(b.x),abs(b.y));
    if (edge>.47 || dist>40) return DistantTracks(xz,n,l,footprint);
    // Looking down, the ray cannot reach a mark that is farther than its shadow.
    float drop = max(dot(v,n)/max(.3,n.y),.10); // Descent per metre along the ray
    float rim = TreadRim, depth = TreadFloor+rim;
    float span = max(.10,max(depth*length(v.xz)/drop,min(.30,rim/max(.02,dot(l,n)))));
    float2 found = abs(SAMPLE_TEXTURE2D_LOD(_TreadFarMap,sampler_TreadFarMap,b+.5,clamp(log2(2*span/_TreadFar.w),4,6)).rg);
    if (4*found.x+found.y<.0002) return o;

    // The walls of a ship's mark stand steeper than the bowl of a print.
    int steps = _TreadRange.x>0 ? min(40,(int)ceil(depth*286)) : 24;
    float t = -rim/drop, stride = depth/(drop*steps);
    float before = 0, gap = 0;
    [loop] for (int i=0; i<steps; ++i)
    {
        gap = -t*drop-TreadSample(xz-v.xz*t,footprint).r;
        if (gap<=0) break;
        before = gap;
        t += stride;
    }
    if (gap<=0) t -= stride*saturate(-gap/max(1e-5,before-gap));
    else t = 0;
    o.slide = -v.xz*t;
    float2 q = xz+o.slide;
    float2 here = TreadSample(q,footprint);
    o.height = here.r;
    o.packing = here.g;

    // Dry sand has no edge finer than a few grains deep.
    float e = max(_WorldVariant==1 ? .009 : .0035,footprint);
    o.slope = float2(TreadSample(q+float2(e,0),footprint).r-TreadSample(q-float2(e,0),footprint).r,
                     TreadSample(q+float2(0,e),footprint).r-TreadSample(q-float2(0,e),footprint).r)/(2*e);

    // Compare with the surrounding level to find how much sky is hidden.
    float around = TreadSample(q,max(footprint,.045)).r;
    o.sky = 1/(1+42*max(0,around-here.r)+20*max(0,-here.r));

    float rise = dot(l,n)/max(.3,n.y);
    if (rise>.02)
    {
        float reach = min((rim-here.r)/rise,.30);
        float block = 0;
        [loop] for (int k=1; k<=12; ++k)
        {
            float s = reach*(k-.5)/12;
            float over = TreadSample(q+l.xz*s,footprint).r-(here.r+s*rise);
            block = max(block,saturate(over/(.0015+.05*s)));
        }
        o.sun = 1-block;
    }
    [branch] if (edge>.42)
    {
        Impression a = DistantTracks(xz,n,l,footprint);
        float away = smoothstep(.42,.47,edge);
        o.slide *= 1-away;
        o.slope = lerp(o.slope,a.slope,away);
        o.height = lerp(o.height,a.height,away);
        o.packing = lerp(o.packing,a.packing,away);
        o.sky = lerp(o.sky,a.sky,away);
        o.sun = lerp(o.sun,a.sun,away);
    }
    return o;
}
#endif
