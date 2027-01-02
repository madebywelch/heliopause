#ifndef HELIOPAUSE_CLOUD_HEAPS
#define HELIOPAUSE_CLOUD_HEAPS
// Low banks of fair weather between the ground and the high deck of Vesper.
// Each has a pair of crowns over a common base, so one flies
// into it, through it in seconds and out again. Match Heaps.cs, which the
// forecast and the sight from the helm read.
//
// Loose groups with clear sky between (Joseph and Cahalan 1990, Nearest
// neighbor spacing of fair weather cumulus). Spend the same sky on fewer,
// wider groups. Small scraps come from erosion along their edges.
static const float HeapCell = 2600;  // metres from one to the next
static const float HeapStray = .22;  // how far a bank stands off the middle of its cell, in cells
static const float HeapLife = 1196;  // metres off the shell at which one is born and dies
static const float HeapFoot = 1180, HeapLid = 3650; // no heap reaches past these
static const float HeapRough = .7;   // how far the lobes push the outline in and out

struct Heap
{
    float mass;   // one near the middle, nought at the skin, negative outside
    float hn, depth;
    float clear;  // metres of empty air at least
    float tail;   // how far downwind of the middle, in widths of the heap
};

// Share of the places that hold a heap. They keep company in streets along the
// circles of latitude, and fewer stand under a storm.
float HeapShare(float3 layer, float3 surface, float storm)
{
    float share = smoothstep(.36,.54,Field(layer/float3(18000,9000,18000)+float3(7,19,3)))*(1-.6*smoothstep(.75,1,storm));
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
    h.mass = -9; h.hn = (y-HeapFoot)/900; h.depth = 900; h.clear = 1e5; h.tail = 0;
    float3 at = RotateBand(layer)/HeapCell-.5, low = floor(at), part = at-low, axis = RotateBand(up), lee = RotateBand(_CloudTrade.xyz);
    float3 row = lee-axis*dot(lee,axis);
    // No middle outside the eight about this place is nearer than this.
    float3 rim = 1+min(part,1-part);
    // Maximum reach (1 + .58 + .62 * HeapRough) * 770 < 1565 m.
    float open = (min(rim.x,min(rim.y,rim.z))-HeapStray)*HeapCell;
    h.clear = max(0,sqrt(max(0,open*open-HeapLife*HeapLife))-1565)/level;
    float rise = max(0,y-HeapFoot), sum = 0, tall = 0, tail = 0;
    [loop] for (int i=0;i<8;i++)
    {
        float3 step = float3(i&1,(i>>1)&1,i>>2);
        uint3 cell = (uint3)(int3)(low+step)*uint3(1597334677u,3812015801u,2798796415u);
        float4 dice = HashCell(cell.x+cell.y+cell.z+uint4(101u,211u,307u,401u));
        float seed = saturate((share-.17-dice.w)/.28);
        if (seed<=0) continue;
        float3 pull = 1-4*frac((low+step)*.5); // towards the other cell of each pair
        float3 d = (step-part+HeapStray*lerp(2*dice.xyz-1,pull,.75))*HeapCell;
        float off = dot(d,axis)/HeapLife;
        float grown = seed*saturate(1-off*off*off*off);
        if (grown<=0) continue;
        // A bank thins faster than it narrows as it dissolves. Its two
        // overlapping crowns lie along the trade, widest at the flat foot.
        float body = frac(dice.x*4096), lift = sqrt(grown);
        float wide = lerp(540,770,body)*sqrt(lift);
        float high = lerp(380,940,body*body)*lift;
        d -= axis*dot(d,axis);
        float along = dot(d,lee);
        float3 flank = d-row*(along<0 ? -.58 : .58)*wide;
        float a = length(flank)/wide, b = rise/high;
        float radius = sqrt(a*a+b*b);
        // Heaps that touch grow together. Taking the nearest left a straight seam.
        float w = exp(-6*min(radius,12));
        sum += w; tall += w*high; tail -= w*along/wide;
        h.clear = min(h.clear,max((radius-1-.62*HeapRough)*min(wide,high),(a-1-.62*HeapRough)*wide/level));
    }
    h.clear = max(h.clear,HeapFoot-y);
    [branch] if (sum>1e-20)
    {
        // Even merged crowns must thin away before the march stops.
        float cap = saturate(1-(HeapLid-y)/320);
        h.mass = 1+log(sum)/6-cap*cap;
        h.depth = tall/sum;
        h.tail = tail/sum;
        h.hn = (y-HeapFoot)/h.depth;
    }
    return h;
}
#endif
