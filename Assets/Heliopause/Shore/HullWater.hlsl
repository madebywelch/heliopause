#ifndef HELIOPAUSE_HULL_WATER
#define HELIOPAUSE_HULL_WATER
#include "ShipVolume.hlsl"

// Unbroken hull sections from Tools/Blender/hull.py. All dimensions are in
// ship metres, after wave displacement. A pitch or roll therefore changes
// the water surface and never the hull mask. Distances are signed clearances
// for contact foam, with each closed volume negative on the inside.
struct WaterSection
{
    float z;
    float4 a;
    float4 b;
};

// Bow half-beam, ridge, sill, chine, keel, windscreen sweep and crown ratio.
static const WaterSection WaterBow[12] = {
    { 3.904, float4(1.996,2.706,1.22,.6), float4(-.475,0,.3,0) },
    { 4.117, float4(1.983,2.676,1.142,.598), float4(-.43,.028,.31,0) },
    { 4.377, float4(1.956,2.525,1.076,.58), float4(-.381,.108,.42,0) },
    { 4.65, float4(1.912,2.282,1.058,.567), float4(-.306,.198,.55,0) },
    { 5.04, float4(1.834,1.877,1.025,.543), float4(-.189,.282,.58,0) },
    { 5.458, float4(1.735,1.481,.987,.517), float4(-.044,.35,.58,0) },
    { 5.814, float4(1.599,1.071,.941,.498), float4(.084,.391,.57,0) },
    { 5.972, float4(1.553,1.048,.919,.497), float4(.144,.379,.53,0) },
    { 6.33, float4(1.386,1.012,.883,.506), float4(.239,.344,.49,0) },
    { 6.672, float4(1.154,.974,.821,.537), float4(.351,.28,.38,0) },
    { 6.924, float4(.849,.919,.76,.561), float4(.431,.171,.32,0) },
    { 7.078, float4(.426,.868,.711,.592), float4(.526,0,.31,0) },
};

// Chine root/tip abscissae, deck heights, then depths.
static const WaterSection WaterChine[14] = {
    { -2.423, float4(1.947,2.197,.472,.151), float4(.427,.186,0,0) },
    { -2.267, float4(1.931,2.876,.537,.2), float4(.497,.209,0,0) },
    { -2.047, float4(1.891,3.186,.548,.195), float4(.568,.223,0,0) },
    { -1.583, float4(1.864,3.312,.578,.224), float4(.677,.257,0,0) },
    { -.351, float4(1.817,3.266,.573,.232), float4(.77,.328,0,0) },
    { .396, float4(1.781,3.171,.691,.263), float4(.843,.371,0,0) },
    { 1.432, float4(1.768,3.015,1.001,.364), float4(1.173,.465,0,0) },
    { 2.514, float4(1.783,2.795,1.134,.489), float4(1.215,.499,0,0) },
    { 3.516, float4(1.807,2.471,1.107,.582), float4(1.046,.421,0,0) },
    { 4.263, float4(1.774,2.222,1.019,.659), float4(.852,.348,0,0) },
    { 4.918, float4(1.657,2.037,.967,.733), float4(.473,.291,0,0) },
    { 5.396, float4(1.564,1.831,.864,.762), float4(.264,.227,0,0) },
    { 5.947, float4(1.416,1.581,.831,.747), float4(.209,.157,0,0) },
    { 6.329, float4(1.163,1.312,.761,.708), float4(.147,.088,0,0) },
};

// Aft sections use positive distance astern.
static const WaterSection WaterTail[7] = {
    { 6.272, float4(1.828,1.476,1.11,.629), float4(0,0,0,0) },
    { 6.4, float4(1.7715,1.435,1.118,.667), float4(0,0,0,0) },
    { 6.613, float4(1.5385,1.3465,1.175,.717), float4(0,0,0,0) },
    { 6.917, float4(1.17,1.218,1.25,.634), float4(0,0,0,0) },
    { 7.167, float4(.9335,1.032,1.286,.472), float4(0,0,0,0) },
    { 7.336, float4(.712,.819,1.34,.348), float4(0,0,0,0) },
    { 7.389, float4(.663,.7575,1.34,.321), float4(0,0,0,0) },
};

// Engine spar inner/outer edges, keel and shoulder.
static const WaterSection WaterSpar[10] = {
    { 4.362, float4(1.946,2.091,.394,1.627), float4(0,0,0,0) },
    { 4.451, float4(1.946,2.287,.256,1.825), float4(0,0,0,0) },
    { 4.685, float4(1.946,2.927,.014,1.997), float4(0,0,0,0) },
    { 4.943, float4(1.946,3.314,-.041,2.045), float4(0,0,0,0) },
    { 5.437, float4(1.927,3.33,-.131,2.132), float4(0,0,0,0) },
    { 5.922, float4(1.385,3.54,-.154,2.14), float4(0,0,0,0) },
    { 6.303, float4(1.324,3.607,-.042,2.058), float4(0,0,0,0) },
    { 6.62, float4(.83,3.612,.189,2.028), float4(0,0,0,0) },
    { 6.842, float4(.885,3.615,.435,1.969), float4(0,0,0,0) },
    { 6.941, float4(.985,3.612,.692,1.969), float4(0,0,0,0) },
};

static const WaterSection WaterCowl[10] = {
    { 4.351, float4(1.961,2.096,.901,1.887), float4(0,0,0,0) },
    { 4.46, float4(1.947,2.424,.789,2.111), float4(0,0,0,0) },
    { 4.75, float4(1.938,3.113,.68,2.085), float4(0,0,0,0) },
    { 4.969, float4(1.926,3.333,.608,2.094), float4(0,0,0,0) },
    { 5.405, float4(1.926,3.346,.541,2.011), float4(0,0,0,0) },
    { 5.601, float4(1.913,3.471,.562,2.012), float4(0,0,0,0) },
    { 5.973, float4(1.87,3.62,.592,2.054), float4(0,0,0,0) },
    { 6.297, float4(1.844,3.668,.724,2.229), float4(0,0,0,0) },
    { 6.597, float4(1.227,3.698,.837,2.148), float4(0,0,0,0) },
    { 6.66, float4(1.211,3.702,.893,2.133), float4(0,0,0,0) },
};

static const WaterSection WaterCrown[13] = {
    { -4.031, float4(.154,1.342,2.716,2.484), float4(0,0,0,0) },
    { -3.616, float4(.155,1.712,2.781,2.406), float4(0,0,0,0) },
    { -2.439, float4(.208,1.857,2.862,2.374), float4(0,0,0,0) },
    { -.669, float4(.249,1.982,3.016,2.259), float4(0,0,0,0) },
    { .866, float4(.321,2.098,3.067,2.231), float4(0,0,0,0) },
    { 1.997, float4(.59,2.139,3.063,2.221), float4(0,0,0,0) },
    { 3.339, float4(.644,2.166,2.982,2.274), float4(0,0,0,0) },
    { 4.301, float4(.522,2.214,2.923,2.189), float4(0,0,0,0) },
    { 4.755, float4(.416,2.844,2.932,2.196), float4(0,0,0,0) },
    { 5.734, float4(.234,3.481,2.923,2.051), float4(0,0,0,0) },
    { 6.516, float4(.078,3.624,2.726,2.078), float4(0,0,0,0) },
    { 7.184, float4(.192,3.671,2.49,2.062), float4(0,0,0,0) },
    { 8.057, float4(1.343,3.491,2.051,1.918), float4(0,0,0,0) },
};

static const WaterSection WaterFin[6] = {
    { 4.19, float4(1.645,2.42,2.591,.225), float4(0,0,0,0) },
    { 4.78, float4(1.694,2.36,2.772,.256), float4(0,0,0,0) },
    { 5.524, float4(1.781,2.29,2.991,.299), float4(0,0,0,0) },
    { 6.796, float4(1.995,1.977,3.221,.251), float4(0,0,0,0) },
    { 7.388, float4(2.18,1.919,3.121,.194), float4(0,0,0,0) },
    { 7.539, float4(2.17,1.852,2.373,.179), float4(0,0,0,0) },
};

// Each table holds at most 14 sections. The four comparisons locate
// the enclosing interval without walking the length of the ship.
#define WATER_INTERVAL(table,last,s) \
    int k=0; \
    k=(s>=table[min(8,last)].z) ? min(8,last) : 0; \
    k=(s>=table[min(k+4,last)].z) ? min(k+4,last) : k; \
    k=(s>=table[min(k+2,last)].z) ? min(k+2,last) : k; \
    k=(s>=table[min(k+1,last)].z) ? min(k+1,last) : k; \
    WaterSection r0=table[k], r1=table[k+1]; \
    float t=saturate((s-r0.z)/(r1.z-r0.z))

float WaterTaper(float a,float b,float x)
{
    return saturate((x-a)/(b-a));
}

float WaterNose(float3 p)
{
    // Locate the curved station at this beam. Setback increases quadratically
    // from the centreline to the wraparound side panes.
    int k=0;
    for(int jump=8;jump>0;jump>>=1)
    {
        int index=min(10,k+jump);
        WaterSection row=WaterBow[index];
        float u=min(p.x/row.a.x,1.07);
        if(p.z>=row.z-row.b.y*u*u) k=index;
    }
    WaterSection r0=WaterBow[k], r1=WaterBow[k+1];
    float u0=min(p.x/r0.a.x,1.07), u1=min(p.x/r1.a.x,1.07);
    float z0=r0.z-r0.b.y*u0*u0, z1=r1.z-r1.b.y*u1*u1;
    float t=WaterTaper(z0,z1,p.z);
    float4 a=lerp(r0.a,r1.a,t), b=lerp(r0.b,r1.b,t);
    float u=p.x/a.x;
    float crown=.017*WaterTaper(0,.491,u)+(.073*b.z-.017)*WaterTaper(.491,.676,u)
        +b.z*(.191*WaterTaper(.676,.828,u)+.42*WaterTaper(.828,.937,u)
             +.434*WaterTaper(.937,.985,u))+(1-1.118*b.z)*WaterTaper(.985,1,u);
    float top=lerp(a.y,a.z,crown);
    float flare=max(0,1-abs(lerp(r0.z,r1.z,t)-5.52)/1.56);
    float beam=.995+.077*flare;
    float knuckle=.976+.067*flare;
    float floorRatio=.009*WaterTaper(0,.406,u)+.026*WaterTaper(.406,.701,u)
        +.106*WaterTaper(.701,.867,u)+.163*WaterTaper(.867,.937,u)
        +.294*WaterTaper(.937,knuckle,u)+.402*WaterTaper(knuckle,beam,u);
    float keel=lerp(b.x,a.w,floorRatio);
    float rim=lerp(beam,1,WaterTaper(a.w,a.z,p.y))*a.x;
    // The forward glass is a single surface. Keep the waterline at the
    // laminate rather than cutting the view short at the inner reveal.
    float gasket=.019*WaterTaper(4.20,4.26,p.z)*(1-WaterTaper(5.82,5.88,p.z));
    float lid=max(p.y-top-gasket,keel-p.y);
    return max(max(lid,p.x-rim-gasket),max(3.90-p.z,p.z-7.078));
}

float WaterWing(float3 p)
{
    WATER_INTERVAL(WaterChine,12,p.z);
    float4 a=lerp(r0.a,r1.a,t);
    float4 b=lerp(r0.b,r1.b,t);
    float u=WaterTaper(a.x,a.y,p.x);
    float depth=lerp(b.x,b.y,u);
    float top=lerp(a.z,a.w,u);
    float lip=.045*WaterTaper(.842,.865,u)+.085*WaterTaper(.934,.976,u)
        +.123*WaterTaper(.976,1,u);
    float root=.288-.131*WaterTaper(0,.098,u)-.157*WaterTaper(.098,.30,u);
    float edge=.09*WaterTaper(.819,.947,u)+.19*WaterTaper(.947,.992,u)
        +.24*WaterTaper(.992,1,u);
    float vertical=max(p.y-top+depth*lip,top-depth*(1-root-edge)-p.y);
    return max(max(vertical,max(a.x-p.x,p.x-a.y)),max(-2.423-p.z,p.z-6.329));
}

float WaterBoatTail(float3 p)
{
    float aft=-p.z;
    WATER_INTERVAL(WaterTail,5,aft);
    float4 a=lerp(r0.a,r1.a,t);
    float2 d=abs(float2(p.x,p.y-a.z))-a.xy+a.w;
    float rounded=length(max(d,0))+min(0,max(d.x,d.y))-a.w;
    return max(rounded,max(6.27-aft,aft-7.41));
}

float WaterFairing(float2 p,float4 a)
{
    float u=WaterTaper(a.x,a.y,p.x);
    float lower=.26-.16*WaterTaper(0,.03,u)-.1*WaterTaper(.03,.105,u)
        +.078*WaterTaper(.79,.94,u)+.162*WaterTaper(.94,1,u);
    float upper=.67+.23*WaterTaper(0,.064,u)+.10*WaterTaper(.064,.167,u)
        -.037*WaterTaper(.67,.804,u)-.159*WaterTaper(.804,.952,u)-.174*WaterTaper(.952,1,u);
    return max(max(a.x-p.x,p.x-a.y),max(lerp(a.z,a.w,lower)-p.y,p.y-lerp(a.z,a.w,upper)));
}

float WaterNacelle(float3 p)
{
    float aft=-p.z;
    float d;
    {
        WATER_INTERVAL(WaterSpar,8,aft);
        float4 a=lerp(r0.a,r1.a,t);
        float4 lower=float4(a.x,a.y-.028,a.z-.025,lerp(a.z,a.w,.407));
        float4 core=float4(a.x,max(a.x+.012,a.y-.128),a.z,a.w-.222);
        d=max(min(WaterFairing(p.xy,lower),WaterFairing(p.xy,core)),max(4.362-aft,aft-6.941));
    }
    {
        WATER_INTERVAL(WaterCowl,8,aft);
        float4 a=lerp(r0.a,r1.a,t);
        d=min(d,max(WaterFairing(p.xy,a),max(4.351-aft,aft-6.66)));
    }
    // The narrow outer flange and ventral bridge stop before the bell
    // mouths. Water can run through the slot between the two engines.
    float rim=3.70+.07*WaterTaper(6.645,7.249,aft)-.11*WaterTaper(7.249,7.887,aft);
    float sill=.868-.256*WaterTaper(6.645,7.249,aft)+.38*WaterTaper(7.249,7.887,aft);
    float trim=max(max(p.x-rim,rim-.21-p.x),max(sill-p.y,p.y-2.02));
    d=min(d,max(trim,max(6.645-aft,aft-7.887)));
    float low=.32+.23*WaterTaper(6.735,7.538,aft);
    float bridge=max(max(1.23-p.x,p.x-3.54),max(low-p.y,p.y-.636));
    d=min(d,max(bridge,max(6.735-aft,aft-7.538)));
    float r=length(float2(min(abs(p.x-1.86),abs(p.x-3.0)),p.y-1.135));
    float caseRadius=.54-.1*WaterTaper(7.21,7.69,aft);
    d=min(d,max(r-caseRadius,max(6.76-aft,aft-7.818)));
    // Nozzles use the reduced throat and exit profile of VectorDrive.
    float bell=.397-.13*WaterTaper(7.90,8.06,aft)+.084*WaterTaper(8.07,8.285,aft);
    float wall=max(r-bell,(aft<8.015?-.25:bell-.042)-r);
    d=min(d,max(wall,max(7.818-aft,aft-8.285)));
    float reverse=length(float2(p.x-3.125,p.y-1.32))-.169;
    d=min(d,max(reverse,max(4.595-aft,aft-5.158)));
    // The paired flood lamps cant outboard by 24 degrees.
    float dx=p.x-2.786, dy=p.y+.225;
    float axial=.406737*dx-.913545*dy;
    float flood=length(float2(.913545*dx+.406737*dy,aft-5.19))-.143;
    d=min(d,max(flood,max(axial+.034,-.30-axial)));
    return d;
}

float WaterShoulder(float3 p)
{
    float aft=-p.z;
    WATER_INTERVAL(WaterCrown,11,aft);
    float4 a=lerp(r0.a,r1.a,t);
    float u=WaterTaper(a.x,a.y,p.x);
    float top=lerp(a.z,a.w,pow(u,3.2));
    float radial=saturate((p.x-1.345)/.664);
    if(aft<=5.432) top=max(top,2.204+.521*sqrt(1-radial*radial));
    float lower=aft<6.6?max(2.13,a.w-.179):a.w-.179;
    float depth=aft<4.30?.105:max(.105,top-lower);
    float cover=max(max(a.x-p.x,p.x-a.y),max(p.y-top,top-depth-p.y));
    return max(cover,max(-4.031-aft,aft-8.057));
}

float WaterRadiator(float3 p)
{
    float aft=-p.z;
    WATER_INTERVAL(WaterFin,4,aft);
    float4 a=lerp(r0.a,r1.a,t);
    float u=WaterTaper(a.y,a.z,p.y);
    float x=p.x-a.x-.257*(p.y-a.y);
    float d=max(x-a.w*(1-.62*u),-x-a.w*(.9-.742*u));
    return max(max(d,max(a.y-p.y,p.y-a.z)),max(4.19-aft,aft-7.539));
}
#undef WATER_INTERVAL

float WaterBarrel(float3 p)
{
    float taper=saturate((-5.43-p.z)/.89);
    float2 scale=float2(1-.09*taper,1-.08*taper);
    float2 deck=float2(p.x,p.y-1.1-.01*taper)/scale;
    bool upper=deck.y>0;
    float2 offset=upper?float2(1.35,1.09):float2(1.33,1);
    float2 radius=upper?float2(.64,.51):float2(.66,.57);
    float2 delta=max(abs(deck)-offset,0)/radius;
    return max((length(delta)-1)*min(radius.x,radius.y),max(-6.32-p.z,p.z-3.947));
}

TEXTURE2D(_BowShell); SAMPLER(sampler_BowShell);
float4 _BowScale;

float WaterHullDistance(float3 ship)
{
    if (_KestrelWeather>.5)
    {
        float shell=KestrelDistance(ship);
        bool freighter=_KestrelWeather>1.5;
        bool inBand=freighter ? (ship.y>-1.35 && ship.y<3.46) : (ship.y>.12 && ship.y<2.10);
        if (_BowScale.x>0 && ship.z>1 && ship.z<16 && abs(ship.x)<5 && inBand)
        {
            float x=abs(ship.x);
            float2 uv=float2(ship.z-x-_BowScale.z,ship.y-_BowScale.w)*_BowScale.xy+.5;
            float2 reach=SAMPLE_TEXTURE2D_LOD(_BowShell,sampler_BowShell,uv,0).rg;
            float along=(ship.z+x)*.70710678;
            float clearance=along-reach.y;
            if (freighter)
            {
                // The diagonal captures the steep stem even when a vertical
                // ray misses the last few millimetres of its rolled edge.
                // Keep the foredeck open as far up as the actual visor.
                float2 deckUV=float2(ship.z*_PressureScale.x,x*_BowScale.y);
                float2 gap=SAMPLE_TEXTURE2D_LOD(_BowShell,sampler_BowShell,deckUV,0).ba;
                float openSpan=min(ship.y-gap.x,gap.y-ship.y);
                float skin=min(shell,along-reach.x);
                clearance=min(clearance,max(skin,openSpan));
            }
            // Only use the diagonal projection close to the laminated
            // surface. Restore open-water clearance before the lookup ends,
            // so its boundaries cannot become a stripe in contact shading.
            shell=lerp(clearance,max(clearance,shell),smoothstep(.055,.62,clearance));
        }
        return shell;
    }
    float3 p=float3(abs(ship.x),ship.yz);
    float bounds=max(max(p.x-3.78,abs(p.y-1.3)-1.95),abs(p.z+.57)-7.72);
    if(bounds>2.4) return bounds;
    float d=WaterBarrel(p);
    if(ship.x>0)
    {
        // Recessed sliding airlock and starboard observation laminate.
        if(abs(p.z+3.32)<.558 && abs(p.y-1.03)<1.025) d=max(d,p.x-1.866);
        if(abs(p.z+.825)<1.175 && abs(p.y-1.425)<.565) d=max(d,p.x-1.9495);
    }
    if(p.y<.65)
    {
        // The pintles stop short of the annular lips, leaving the recess wet.
        float3 lip=p.z<0?float3(2.62,-.235,-5.83):float3(1.151,-.622,3.045);
        float rise=p.y-lip.y;
        float radius=length(p.xz-lip.xz);
        float disk=max(radius-.398,max(.057-rise,rise-.28));
        float seal=max(abs(radius-.323)-.018,max(-rise,rise-.062));
        d=min(d,min(disk,seal));
    }
    if(p.z>2.65) d=min(d,WaterNose(p));
    if(p.z< -5.15) d=min(d,WaterBoatTail(p));
    if(p.z> -3.62 && p.y<2.35) d=min(d,WaterWing(p));
    if(p.z< -3.15) d=min(d,WaterNacelle(p));
    if(p.z>0 && p.z<3)
    {
        float roll=length(p.xz-float2(2.46,1.43))-.114;
        d=min(d,max(roll,max(-.16-p.y,p.y-.79)));
    }
    if(p.y>1.1) d=min(d,WaterShoulder(p));
    if(p.y>1.1 && p.z< -3) d=min(d,WaterRadiator(p));
    return d;
}
#endif
