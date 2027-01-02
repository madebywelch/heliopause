#ifndef HELIOPAUSE_SOIL
#define HELIOPAUSE_SOIL

// Loose material within a few strides of the eye: stones, grit and dead
// stems. Every piece has its own position, tone and shadow. It all recedes
// before it becomes smaller than a pixel.
struct Litter
{
    float2 slope;   // Height gradient
    float3 tone;    // Multiplies the bed
    float stone;    // Bare mineral showing instead of soil
    float straw;    // Dead stems lying on top
    float shade;    // Sun blocked by the pieces next to this point
};

float4 Scatter(float2 cell)
{
    // Texture coordinates wrap every 4 km. Keep the products small enough
    // for a stable fraction at both ends.
    float4 p = frac(cell.xyxy*float4(.1031,.1030,.0973,.1099));
    p += dot(p,p.wzxy+33.33);
    return frac((p.xxyz+p.yzzw)*p.zywx);
}

// A fallen leaflet fits inside its cell even at a diagonal. Crossing three
// beds hides the spacing and lets the upper leaves overlap the older ones.
void CopperLeaf(inout float3 bed, inout float2 tilt, float2 p, float2 axis, float blur)
{
    float4 seed = Scatter(floor(p));
    float2 d = frac(p)-.5+.1*(seed.xy-.5);
    float2 along = seed.zw-.5;
    along = dot(along,along)>.00001 ? normalize(along) : float2(1,0);
    float2 side = float2(-along.y,along.x);
    float u = dot(d,along)/(.34+.09*seed.y);
    float v = dot(d,side)+.04*(seed.x-.5)*u*u;
    float width = (.12+.09*seed.x)*(1-u*u)*(1+.16*clamp(u,-1,1));
    float edge = width-abs(v);
    float leaf = smoothstep(-blur,blur,edge);
    float rib = 1-smoothstep(.004,.009+blur,abs(v));
    float3 copper = lerp(float3(.105,.027,.009),float3(.48,.186,.036),seed.w);
    bed *= 1-.36*smoothstep(-.045-blur,0,edge);
    bed = lerp(bed,copper*(.85+.24*seed.y+.28*rib),leaf);
    float2 fold = side*(.21*sign(v)-1.8*v)+along*(.16*u);
    tilt = lerp(tilt,axis*fold.x+float2(-axis.y,axis.x)*fold.y,leaf);
}

float StoneFacet(float2 q)
{
    // Broken faces: a few straight cuts keep the outline from being an egg.
    return max(max(dot(q,float2(.94,.34)),dot(q,float2(-.71,.70))),
        max(dot(q,float2(-.42,-.91)),dot(q,float2(.62,-.78))));
}

// The stone of one cell, or its shadow. Top is the highest one here so far.
// Split goes from a worn pebble at 0 to a slab with straight, flat faces at 1.
void Stone(inout Litter o, inout float top, float2 p, float2 cell, float cover, float2 sun, float seen, float split = 0, float pavement = 0)
{
    float4 h = Scatter(cell);
    if (h.z>cover) return;
    float4 k = Scatter(cell+71.7);
    float2 d = p-cell-.18-.64*h.xy;
    float c = cos(6.283*k.x), s = sin(6.283*k.x);
    // Cover varies across a stone. Shrink it instead of slicing it off.
    // On a desert pavement the small stones meet at their edges and sit low.
    // Narrow the fade as the bed fills so even the last cells keep their rims.
    float fade = lerp(.35,.035,pavement);
    float radius = lerp(lerp(.12,.42,k.y*k.y),.53+.14*k.y,pavement)*smoothstep(0,fade,1-h.z/cover);
    if (radius<=0) return;
    float2 stretch = float2(1,lerp(1.25+.7*k.z,1.05+.36*k.z,pavement));
    float2 q = float2(c*d.x+s*d.y,c*d.y-s*d.x)*stretch;
    float facet = StoneFacet(q);
    float r = lerp(length(q),facet*1.04,.55+.45*split)/radius;
    float rise = radius*(.38+.34*k.w)*(1-.52*pavement);
    if (r<1)
    {
        float dome = sqrt(1-r*r*.92)*rise;
        if (dome<=top) return;
        top = dome;
        float2 g = normalize(q+1e-5)*(-r*rise/(radius*max(.32,sqrt(1-r*r*.92))));
        [branch] if (split>0)
        {
            // A tilted top, and at the rim the plane of the nearest cut.
            float2 face = float2(.94,.34);
            if (dot(q,float2(-.71,.70))>=facet) face = float2(-.71,.70);
            if (dot(q,float2(-.42,-.91))>=facet) face = float2(-.42,-.91);
            if (dot(q,float2(.62,-.78))>=facet) face = float2(.62,-.78);
            float2 plane = r>.40+.35*k.w ? -1.1*face : .5*(h.xy-.5);
            g = lerp(g,plane,split);
        }
        g *= stretch;
        float edge = smoothstep(1,.86,r)*seen;
        o.slope = lerp(o.slope,float2(c*g.x-s*g.y,s*g.x+c*g.y),edge);
        o.stone = lerp(o.stone,1,edge);
        float3 mineral = lerp(float3(.62,.66,.72),float3(1.28,1.17,1.02),k.z);
        o.tone = lerp(o.tone,mineral*(.62+.62*h.w),edge);
        o.shade *= 1-.8*seen*(1-edge)*step(.9,r);
        return;
    }
    // Project onto the whole throw in the same stretched frame as the stone.
    // Along the centre line e stays zero from the base to the far cap.
    float2 ray = float2(c*sun.x+s*sun.y,c*sun.y-s*sun.x)*stretch*(rise*.62);
    float2 e = q+ray*saturate(-dot(q,ray)/max(dot(ray,ray),1e-12));
    float shadowR = lerp(length(e),StoneFacet(e)*1.04,.55+.45*split)/radius;
    float cast = 1-smoothstep(.62,1.02,shadowR);
    // Centres lie in [.18,.82]. A cell drops out of the 3x3 search at
    // least 1.18 cells from its centre. Fade radially before that edge.
    cast *= 1-smoothstep(.95,1.17,length(d));
    float seat = 1-smoothstep(1,1.55,r);
    o.shade *= 1-seen*max(.78*cast,.34*seat)*step(top,0);
}

void Stones(inout Litter o, float2 xz, float spacing, float cover, float2 sun, float footprint, float split = 0, float pavement = 0)
{
    float seen = 1-smoothstep(.10,.32,footprint/spacing);
    if (seen<=0 || cover<=.01) return;
    float2 p = xz/spacing, id = floor(p);
    float top = 0;
    [loop] for (int j=-1; j<=1; ++j)
    [loop] for (int i=-1; i<=1; ++i) Stone(o,top,p,id+float2(i,j),cover,sun,seen,split,pavement);
}

// A number for a cell in space. Height wraps to keep the products small.
float2 CellKey(float3 cell)
{
    return cell.xz+(cell.y-64*floor(cell.y/64))*float2(113,271);
}

// Stones in the walls of a pit. They lie in space and the wall cuts through
// them, so no projection stretches them or ends at a seam. Eight cells reach
// every stone, since none strays further than .87 from the middle of its own.
struct Buried
{
    float3 lift;    // Out of the broken face of the stone
    float3 tone;
    float stone;
    float shade;    // Soil in the shelter of a stone
};

// Soil is the local unevenness of the bed, about -.5 to .5. It creeps over the rims.
void BuriedStones(inout Buried o, float3 at, float spacing, float cover, float footprint, float soil)
{
    float seen = 1-smoothstep(.10,.32,footprint/spacing);
    if (seen<=0 || cover<=.01) return;
    float3 p = at/spacing, base = floor(p-.5);
    float nearest = 1;
    [loop] for (int n=0; n<8; ++n)
    {
        float3 cell = base+float3(n&1,(n>>1)&1,n>>2);
        float2 key = CellKey(cell);
        float4 h = Scatter(key);
        if (h.w>cover) continue;
        float4 k = Scatter(key+71.7);
        float3 d = p-cell-.5-.5*(h.xyz-.5);
        // Few large ones among many small.
        float radius = max(.001,lerp(.16,.62,k.x*k.x*k.x)*smoothstep(0,.35,1-h.w/cover));
        // The corners are worn to a ball of 1/.85 radii. The shadow ends at
        // 1.35 radii, plus the grain of the soil.
        float reach = 1.75*radius;
        if (dot(d,d)>reach*reach) continue;
        // Three pairs of broken faces, askew, so the wall cuts out uneven corners.
        float3 axis = normalize(k.yzw-.498), worn = normalize(h.yzx-.497);
        float3 flank = float3(dot(d,axis)*(1.15+.7*h.x),dot(d,worn),dot(d,cross(axis,worn))*(.9+.4*k.y));
        float3 off = abs(flank);
        float size = length(d), block = max(off.x,max(off.y,off.z));
        // The rim is as sharp and as rough on a boulder as on a pebble.
        float metres = radius*spacing, rough = soil*min(1,.05/metres);
        float r = max(.85*size,block)/radius+.24*rough;
        if (r>=1.35) continue;
        float3 away = d/max(1e-4,size);
        if (r<nearest)
        {
            nearest = r;
            float rim = clamp((.005+1.5*footprint)/metres,.02,.16);
            float3 face = off.x>=block ? axis*sign(flank.x) : off.y>=block ? worn*sign(flank.y) : away;
            // Soil lies on what looks up and creeps over the rim.
            float body = seen*(1-smoothstep(1-rim,1,r+.30*rough))*(1-.7*smoothstep(.35,.85,away.y*r+.9*soil));
            o.lift = lerp(o.lift,lerp(away*r,face,.7),body);
            float3 mineral = lerp(float3(.62,.66,.72),float3(1.34,1.14,.90),k.z);
            o.tone = lerp(o.tone,mineral*(.42+.95*k.w*k.w)*(1+.20*face.y),body);
            o.stone = lerp(o.stone,1,body);
        }
        // A dark line where the stone hangs over the soil below it.
        o.shade *= 1-.55*seen*smoothstep(1.35,1,r)*saturate(.30-.70*away.y);
    }
}

// Flat faces of broken rock inside a block. They only lean: a tone or an
// outline of their own would make scraps of them.
float3 RockFacets(float3 at, float spacing, float footprint)
{
    float seen = 1-smoothstep(.10,.32,footprint/spacing);
    if (seen<=0) return 0;
    float3 p = at/spacing, base = floor(p-.5);
    float first = 8;
    float3 pick = .5;
    [loop] for (int n=0; n<8; ++n)
    {
        float3 cell = base+float3(n&1,(n>>1)&1,n>>2);
        float4 h = Scatter(CellKey(cell)+31.3);
        float3 d = p-cell-.5-.6*(h.xyz-.5);
        float r = dot(d,d);
        if (r<first) { first = r; pick = h.zwx; }
    }
    return (pick-.5)*seen;
}

// A line cut into pieces of uneven length. Gives the number of the piece and
// the distances to its lower and its upper end.
float3 UnevenPiece(float p, float row)
{
    float k = floor(p);
    float low = k+.7*(Scatter(float2(k,row)).x-.5), high = k+1+.7*(Scatter(float2(k+1,row)).x-.5);
    float side = p<low ? -1 : p>=high ? 1 : 0;
    if (side!=0)
    {
        float next = k+(side<0 ? -1 : 2);
        float end = next+.7*(Scatter(float2(next,row)).x-.5);
        if (side<0) { high = low; low = end; }
        else { low = high; high = end; }
    }
    return float3(k+side,p-low,high-p);
}

// Bedrock lies in beds of uneven height, and joints break each bed across at
// places of its own. At is along the beds in x and z and through them in y.
struct CutBeds
{
    float3 lean;    // In the frame of the beds
    float sheet;    // One number for each bed
    float tone;
    float crack;
};

CutBeds FindCutBeds(float3 at, float open, float footprint)
{
    const float3 size = float3(.95,.34,1.15);
    CutBeds o;
    float seen = 1-smoothstep(.06,.25,footprint/size.y);
    float3 bed = UnevenPiece(at.y/size.y,17);
    float4 h = Scatter(float2(bed.x,53));
    // Joints stand askew, each bed in its own way.
    float2 across = at.xz/size.xz+(h.xy-.5)*bed.y*.6;
    float3 a = UnevenPiece(across.x,bed.x+.31), b = UnevenPiece(across.y,bed.x+.67);
    float4 block = Scatter(CellKey(float3(a.x,bed.x,b.x))+11.9);
    float3 low = float3(a.y,bed.y,b.y)*size, high = float3(a.z,bed.z,b.z)*size;
    // Edges are worn. The upper one looks up and the lower one down.
    float3 worn = smoothstep(.045,0,high)-smoothstep(.045,0,low);
    o.lean = seen*(.26*(block.xyz-.5)+worn*float3(.22,.42,.22));
    o.sheet = h.z;
    o.tone = 1+.16*seen*(block.w-.5);
    // Long cracks run between the beds, finer ones across. Some are closed.
    float3 gap = min(low,high);
    float3 wide = float3(.003,.003+.010*open,.003);
    float3 line3 = (1-smoothstep(wide,wide+.005+1.2*footprint,gap))*saturate(2*wide/max(.0001,footprint));
    o.crack = seen*max(line3.y*(.45+.55*open),.6*max(line3.x*step(.3,block.x),line3.z*step(.3,block.y)));
    return o;
}

void Stems(inout Litter o, float2 xz, float spacing, float cover, float footprint)
{
    float seen = 1-smoothstep(.012,.05,footprint/spacing);
    if (seen<=0 || cover<=.01) return;
    float2 p = xz/spacing, id = floor(p);
    [loop] for (int j=-1; j<=1; ++j)
    [loop] for (int i=-1; i<=1; ++i)
    {
        float2 cell = id+float2(i,j);
        float4 h = Scatter(cell+19.3);
        if (h.z>cover) continue;
        float2 d = p-cell-h.xy;
        float4 k = Scatter(cell+41.9);
        // Wind combs most of the litter into one rough direction.
        float a = 6.283*h.w*lerp(1,.32,k.z), bend = (k.x-.5)*1.3;
        float2 axis = float2(cos(a),sin(a));
        float along = dot(d,axis), across = dot(d,float2(-axis.y,axis.x))+bend*along*along*.9;
        float reach = lerp(.16,.92,k.y*k.y);
        float width = lerp(.007,.021,k.w)*sqrt(saturate(1.06-abs(along)/reach));
        float aa = footprint/spacing*.6;
        float body = (1-smoothstep(width-aa,width+aa,abs(across)))*step(abs(along),reach);
        float under = (1-smoothstep(width,width*3.2+.006,abs(across-width*.9)))*step(abs(along),reach);
        o.shade *= 1-.5*seen*under*(1-body);
        body *= seen;
        o.straw = lerp(o.straw,1,body);
        o.tone = lerp(o.tone,lerp(float3(.50,.36,.22),float3(1.75,1.50,1.02),k.x*k.x)*(.65+.6*h.x),body);
        o.slope = lerp(o.slope,float2(-axis.y,axis.x)*(-across/max(.004,width))*.8,body);
    }
}

// Smooth value noise with its gradient. Three octaves of crumbs.
float3 Crumb(float2 p)
{
    float2 i = floor(p), f = p-i;
    float2 u = f*f*(3-2*f), du = 6*f*(1-f);
    float a = Scatter(i).x, b = Scatter(i+float2(1,0)).x, c = Scatter(i+float2(0,1)).x, d = Scatter(i+1).x;
    return float3(lerp(lerp(a,b,u.x),lerp(c,d,u.x),u.y),
        du*float2(lerp(b-a,d-c,u.y),lerp(c-a,d-b,u.x)));
}

// The same crumbs in space, for walls. Gradient and value. Each column steps
// through its own sequence with height, so this costs no more than the flat one.
float4 CrumbInside(float3 p)
{
    float3 i = floor(p), f = p-i;
    float3 u = f*f*(3-2*f), du = 6*f*(1-f);
    float4 a = Scatter(i.xz), b = Scatter(i.xz+float2(1,0)), c = Scatter(i.xz+float2(0,1)), d = Scatter(i.xz+1);
    float4 start = float4(a.x,b.x,c.x,d.x), pace = .2+.6*float4(a.y,b.y,c.y,d.y);
    float2 layer = float2(i.y,i.y+1);
    layer -= 64*floor(layer/64);
    float4 low = frac(start+layer.x*pace), rise = frac(start+layer.y*pace)-low, v = low+rise*u.y;
    return float4(du.x*lerp(v.y-v.x,v.w-v.z,u.z),
        du.y*lerp(lerp(rise.x,rise.y,u.x),lerp(rise.z,rise.w,u.x),u.z),
        du.z*lerp(v.z-v.x,v.w-v.y,u.x),
        lerp(lerp(v.x,v.y,u.x),lerp(v.z,v.w,u.x),u.z));
}

// Kessler & Werner, Science 299 (2003). Fine soil in the centres,
// stones squeezed into the borders, longer runs downhill on slopes.
// axis is rotated and scaled by five. A 4 km origin shift moves it
// by whole multiples of 125 cells at 6.4 m spacing.
float3 SortedFrost(float2 axis, float2 downhill, float4 grit, float4 rock, float footprint)
{
    float2 p = axis/32 + .32*(grit.ra-.5) + .09*(rock.ra-.5);
    float2 base = floor(p);
    float2 fall = float2(3*downhill.x-4*downhill.y,4*downhill.x+3*downhill.y)/5;
    float stretch = .68*smoothstep(.06,.34,length(fall));
    fall *= rsqrt(max(.0001,dot(fall,fall)));

    float first = 8, second = 8;
    [unroll] for (int y=-1;y<=1;y++)
    [unroll] for (int x=-1;x<=1;x++)
    {
        float2 cell = base + float2(x,y);
        float2 seed = Scatter(cell-125*floor(cell/125)).xy;
        float2 d = p-cell-.13-.74*seed;
        float along = dot(d,fall);
        float r = dot(d,d)-stretch*along*along;
        second = min(second,max(first,r));
        first = min(first,r);
    }

    // The gap closes on a shared edge. Round off the corners of the
    // fine centres where sorting leaves a wider belt of loose stone.
    float2 radii = sqrt(float2(first,second));
    float edge = .5*(radii.y-radii.x);
    float belt = lerp(edge,.46-radii.x,.32);
    float blur = footprint/6.4;
    float crack = 1-smoothstep(.006,.038+blur,edge);
    float rim = 1-smoothstep(.045,.14+blur,abs(belt-.064));
    float chips = smoothstep(.27,.73,.66*rock.r+.34*grit.g);
    float patch = smoothstep(.16,.60,grit.a+.22*(rock.a-.5));
    float3 stone = float3(.72,.86,1.04)*(.38+1.42*chips);
    return lerp(1,(1+rim*stone)*(1-.79*crack),patch);
}

Litter FindLitter(float2 xz, float turf, float loose, float gravel, float3 l, float dist, float packed, float sand, float rubble, float pavement = 0)
{
    Litter o;
    o.slope = 0;
    o.tone = 1;
    o.stone = o.straw = 0;
    o.shade = 1;
    float footprint = dist*1.25/max(1,_ScreenParams.y);
    if (dist>26) return o;

    // Rounded crumbs, from clods down to sand.
    // Each size is turned and pushed aside by the last to hide its lattice.
    float grain = 0;
    float2 slope = 0, turned = xz, push = 0;
    float2x2 back = float2x2(1,0,0,1);
    const float2x2 turn = float2x2(.737,-.676,.676,.737);
    float size = .027, weight = .8;
    [loop] for (int k=0; k<4; ++k)
    {
        float seen = 1-smoothstep(k==0 ? .05 : .16,k==0 ? .22 : .5,footprint/size);
        turned = mul(turn,turned);
        back = mul(turn,back);
        float3 n = Crumb(turned/size+.34*push+k*17.3);
        push = n.zy;
        // Folding the fine noise at .5 draws connected grooves. Keep its
        // mean and contrast with a continuous slope through the midtones.
        grain += (k>0 ? 1.1*n.x-.61 : .8*(n.x-.5))*weight*seen;
        slope += mul(n.yz,back)*seen*(k==0 ? .20 : .30);
        size *= .42;
        weight *= .95;
    }
    // On bare ground clods lie in patches, with crust and silt between them.
    float strewn = lerp(.12+.88*smoothstep(.32,.68,.65*Crumb(xz/.83).x+.35*Crumb(xz.yx/.29+5.3).x),1,turf);
    grain *= strewn;
    slope *= strewn;
    // Washed sand is too fine to lie in clods.
    o.slope = slope*(1-.88*packed)*(.55+.45*loose)*(1-.80*sand);
    o.tone = max(.2,1+grain*(.42+.20*loose)*(1-.7*packed)*(1-.72*sand));

    float2 sun = l.xz/max(.18,l.y);
    // Frost splits rock into fragments up to 30 cm and wind takes the fines
    // between them. The largest fade before the reach of this layer ends.
    float unpressed = saturate(1-3*packed), far = .33*smoothstep(15,25,dist);
    float2 cover = float2((.10+.55*gravel)*(1-.75*turf)*(1-.85*packed)*(1-.45*rubble),
        lerp(.05+.34*gravel,.72,rubble)*(1-.55*turf)*unpressed);
    cover.x = lerp(cover.x,1,pavement*unpressed);
    [loop] for (int s=0; s<2; ++s)
        Stones(o,s==0 ? xz : xz+3.7,s==0 ? .034 : .17,cover[s],sun,footprint,s==0 ? 0 : .5*rubble,s==0 ? pavement : 0);
    [branch] if (rubble>0)
    {
        // A large piece hides the small ones below it, their shadows too.
        Litter big = (Litter)0;
        big.tone = big.shade = 1;
        Stones(big,xz-5.9,.37,.62*rubble*(1-.55*turf)*unpressed,sun,max(footprint,.37*far),.5*rubble);
        o.slope = lerp(o.slope,big.slope,big.stone);
        o.tone = lerp(o.tone,big.tone,big.stone);
        o.shade = lerp(o.shade,1,big.stone)*big.shade;
        o.stone = max(o.stone,big.stone);
    }
    [loop] for (int m=0; m<3; ++m)
        Stems(o,m==0 ? xz : m==1 ? xz.yx+1.9 : -xz+5.3,m==0 ? .062 : m==1 ? .041 : .027,
            ((m==0 ? .75 : m==1 ? .85 : .80)*turf+(m==1 ? .06 : .10)*loose)*(1-packed),footprint);
    return o;
}
#endif
