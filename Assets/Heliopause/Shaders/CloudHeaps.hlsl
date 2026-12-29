#ifndef HELIOPAUSE_CLOUD_HEAPS
#define HELIOPAUSE_CLOUD_HEAPS
// Single heaps of fair weather between the ground and the high deck of Vesper.
// Each is a body of its own with a middle, a width and a height, so one flies
// into it, through it in seconds and out again. Match Heaps.cs, which the
// forecast and the sight from the helm read.
//
// About as wide as tall, and many small ones for each large: Plank 1969, The size
// distribution of cumulus clouds in representative Florida populations. Some four
// radii and more from one to the next, in loose groups, under two fifths of the
// sky: Joseph and Cahalan 1990, Nearest neighbor spacing of fair weather cumulus.
static const float HeapCell = 2600;  // metres from one to the next
static const float HeapStray = .22;  // how far each stands off the middle of its cell, in cells
static const float HeapLife = 1196;  // metres off the shell at which one is born and dies
static const float HeapFoot = 1180, HeapLid = 3650; // no heap reaches past these
static const float HeapRough = .7;   // how far the lobes push the outline in and out

struct Heap
{
    float mass;   // one in the middle of the foot, nought at the skin, negative outside
    float hn, depth;
    float clear;  // metres of empty air at least
};

// Share of the places that hold a heap. They keep company, and fewer stand under a storm.
float HeapShare(float3 layer, float3 surface, float storm)
{
    float share = smoothstep(.27,.52,Field(layer/13000+float3(7,19,3)))*(1-.6*smoothstep(.75,1,storm));
    [branch] if (_TestSite.w==1)
        share *= 1-(1-smoothstep(5000,16000,length(surface-_TestSite.xyz)))*(1-smoothstep(.2,.5,_TestFront.z));
    return share;
}

// The middles lie on a lattice in the moving air. The shell of the planet cuts
// through it, and where the wind carries a middle across the shell its heap
// grows, stands and shrinks away again. No heap ever jumps.
// Level is how far a sightline gets across the ground for each metre of its way:
// a steep one passes by what stands beside it.
Heap HeapAt(float3 layer, float3 up, float y, float share, float level)
{
    Heap h;
    h.mass = -9; h.hn = (y-HeapFoot)/900; h.depth = 900; h.clear = 1e5;
    float3 at = RotateBand(layer)/HeapCell-.5, low = floor(at), part = at-low, axis = RotateBand(up);
    // No middle outside the eight about this place is nearer than this.
    float3 rim = 1+min(part,1-part);
    float open = (min(rim.x,min(rim.y,rim.z))-HeapStray)*HeapCell;
    h.clear = max(0,sqrt(max(0,open*open-HeapLife*HeapLife))-1505)/level;
    float rise = max(0,y-HeapFoot), sum = 0, tall = 0;
    [loop] for (int i=0;i<8;i++)
    {
        float3 step = float3(i&1,(i>>1)&1,i>>2);
        uint3 cell = (uint3)(int3)(low+step)*uint3(1597334677u,3812015801u,2798796415u);
        float4 dice = HashCell(cell.x+cell.y+cell.z+uint4(101u,211u,307u,401u));
        float3 d = (step-part+2*HeapStray*(dice.xyz-.5))*HeapCell;
        float off = dot(d,axis)/HeapLife, grown = saturate((1.3*share-dice.w)/.35)*(1-off*off*off*off);
        if (off*off>=1 || grown<=.02) continue;
        // Two more numbers from the digits that the place did not need.
        float2 more = frac(dice.xy*float2(4096,4096));
        float wide = lerp(420,1050,more.x*sqrt(more.x))*sqrt(grown), high = wide*lerp(1.5,2.3,more.y);
        d -= axis*dot(d,axis);
        float a = length(d)/wide, b = rise/high, e = sqrt(a*a+b*b);
        // Heaps that touch grow together. Taking the nearest left a straight seam.
        float w = exp(-6*min(e,12));
        sum += w; tall += w*high;
        h.clear = min(h.clear,max((e-1-.62*HeapRough)*min(wide,high),(a-1-.62*HeapRough)*wide/level));
    }
    h.clear = max(h.clear,HeapFoot-y);
    [branch] if (sum>1e-20)
    {
        h.mass = 1+log(sum)/6;
        h.depth = tall/sum;
        h.hn = (y-HeapFoot)/h.depth;
    }
    return h;
}
#endif
