#ifndef HELIOPAUSE_AIRLESS
#define HELIOPAUSE_AIRLESS
// Impact ground and its light on a body without air. The height mirrors
// AirlessTerrain.cs. Shading carries the exact gradient beside it, so crater
// walls stay round where the mesh has flat triangles or none at all.
int _AirlessSeed;
float4 _PlanetLight; // Direction to the parent in the planet frame, its light over that of the star
float4 _PlanetTint;  // One in w once the star has set and the parent lights the ground alone
// Stars alone, as an adapted eye sees them. Standing in the dark it opens up.
float NightFloor() { return .036*lerp(lerp(3.2,1.9,_PlanetTint.w),1,smoothstep(1500,11000,_FlightPosition.y)); }
// The eye opens to the light of the planet as well, most to a thin crescent.
// SatelliteLight.Adapted is the same curve.
float PlanetShine() { return lerp(_PlanetLight.w,.90*sqrt(saturate(_PlanetLight.w/.16)),_PlanetTint.w); }

struct Regolith
{
    float height;
    float3 slope;    // Change of height per metre, along the surface
    float sunlit;    // One unless a crater rim stands before the star
    float bright;    // Young ejecta and its rays
    float mare;
    float tone;      // Paler rims and blankets, darker floors
};

uint Scramble(uint h)
{
    h = (h ^ (h >> 16)) * 0x7feb352du;
    h = (h ^ (h >> 15)) * 0x846ca68bu;
    return h ^ (h >> 16);
}

// Field() with its gradient in yzw.
float4 FieldSlope(float3 p)
{
    float3 at = floor(p);
    uint3 index = (uint3)(int3)at * uint3(1597334677u,3812015801u,2798796415u);
    uint4 h = index.x+index.y+index.z + uint4(0u,3812015801u,2798796415u,2315844920u);
    float3 f = p-at, w = f*f*(3-2*f), d = 6*f*(1-f);
    float4 low = HashCell(h), high = HashCell(h+1597334677u);
    float4 a = lerp(low,high,w.x), x = high-low;
    float2 b = lerp(a.xz,a.yw,w.y), y = a.yw-a.xz;
    x.xy = lerp(x.xz,x.yw,w.y);
    return float4(lerp(b.x,b.y,w.z),lerp(x.x,x.y,w.z)*d.x,lerp(y.x,y.y,w.z)*d.y,(b.y-b.x)*d.z);
}

float4 Wave(float3 p, float wave, uint axis)
{
    float4 v = FieldSlope(p/wave+float3((Scramble((uint)_AirlessSeed+axis*1597334677u) >> 20)*.37,40+axis*7.0,axis*13.0));
    return float4(v.x,v.yzw/wave);
}

// The same along other axes, so two bands never share their lattice.
float4 Askew(float3 p, float wave, uint axis)
{
    float4 v = Wave(RotateBand(p),wave,axis);
    return float4(v.x,v.y*float3(.36,.48,-.80)+v.z*float3(-.80,.60,0)+v.w*float3(.48,.64,.60));
}

float4 Ramp(float lo, float hi, float4 v)
{
    float t = saturate((v.x-lo)/(hi-lo));
    return float4(t*t*(3-2*t),6*t*(1-t)/(hi-lo)*v.yzw);
}

float4 Mare(float3 p)
{
    // Lava found its level among older ground, so the shores are ragged.
    return Ramp(.505,.575,.46*Wave(p,95000,1)+.31*Askew(p,52000,12)+.15*Wave(p,17000,13)+.08*Askew(p,5200,14));
}

float4 Times(float4 a, float4 b) { return float4(a.x*b.x,a.x*b.yzw+b.x*a.yzw); }
float4 Blend(float4 a, float4 b, float4 t) { return a+Times(b-a,t); }

float2 SmoothLeast(float2 a, float2 b, float k)
{
    float t = saturate(.5+.5*(b.x-a.x)/k);
    return lerp(b,a,t)-float2(k*t*(1-t),0);
}

static const float CraterCell[16] =
    { 120000,56000,26000,12000,5600,2600,1200,560,260,120,56,26, 150000,34000,7000,1400 };
static const uint CraterShare[16] = { 190,184,178,172,172,172,168,160,150,136,104,72, 88,88,88,88 };

// Eight cells around the point hold every crater that can reach it. The
// height always counts in full, the shading only by its share.
void Craters(inout Regolith o, float3 p, float3 up, int band, float weight, float share, bool shade, float3 sun, float pixel)
{
    float cell = CraterCell[band];
    bool young = band >= 12;
    int3 corner = (int3)floor(p/cell-.5);
    uint key = (uint)_AirlessSeed+0x9e3779b9u*(uint)(band+1);
    float rise = dot(sun,up);
    float3 flat = sun-up*rise;
    float run = max(1e-4,length(flat));
    [loop] for (int k=0; k<8; ++k)
    {
        int3 at = corner+int3(k&1,k>>1&1,k>>2);
        uint id = Scramble(key+(uint)at.x*1597334677u+(uint)at.y*3812015801u+(uint)at.z*2798796415u);
        if ((id&255u) >= CraterShare[band]) continue;
        uint place = Scramble(id+0x6a09e667u);
        float3 jitter = float3(place&1023u,(place>>10)&1023u,(place>>20)&1023u)-512;
        float3 centre = (at+.5+jitter*(.7/1024))*cell;
        if (abs(length(centre+float3(0,Radius,0))-Radius) > .5*cell) continue;
        float3 d = p-centre;
        d -= up*dot(d,up);
        float roll = ((id>>8)&255u)/255.0, age = ((id>>16)&255u)/255.0;
        float r = cell*(young ? .05+.025*roll : .12+.17*roll*roll);
        float range = length(d), a = range/r;
        float fresh = young ? 1 : age*age;
        [branch] if (shade && young && a<9)
        {
            // Material thrown out by the blow: a bright blanket, then rays
            // that break into separate splashes.
            float3 side = normalize(cross(up,float3(.31,.52,.79)));
            float turn = atan2(dot(d,side),dot(d,cross(up,side)));
            float seed = age*40;
            float streak = .5+.5*sin(turn*7+seed+1.9*sin(turn*3-seed));
            streak *= .55+.45*sin(turn*19+seed*3+sin(turn*11));
            float splash = Field(centre/cell+d*(5.5/r)+seed);
            float blanket = 1-smoothstep(1.1,2.8,a);
            float ray = saturate(streak*1.5-.45)*smoothstep(.05,.85,splash+.35*exp2(-a*.4))*(1-smoothstep(3,9,a));
            // Small blows are many and soon forgotten. Few keep their rays.
            float lasting = band==12 ? 1 : band==13 ? .85 : band==14 ? .60 : .35;
            ray *= smoothstep(band==12 ? 0 : .35,.75,age);
            o.bright = max(o.bright,share*lasting*max(blanket*(.72+.5*(splash-.5)),.62*ray));
        }
        if (a>=2.41) continue;
        float4 warp = FieldSlope(d*(2.1/r)+float3(id>>24,place&255u,place>>22));
        float bent = 1+.17*(warp.x-.5);
        float3 slip = d*(bent/(r*max(range,.001)))+warp.yzw*(a*.17*2.1/r);
        a *= bent;
        if (a>=2.2) continue;
        float depth = .31*r/(1+r/1900);
        depth *= young ? 1 : (.14+.80*fresh)*(1-o.mare*(r>900 ? .78 : .40));
        float rim = .19*depth, broad = smoothstep(1500,9000,r);
        float steep = (1+1.3*broad)*(depth+rim);
        float2 wall = float2(rim+steep*(a*a-1),2*steep*a);
        wall = -SmoothLeast(-wall,float2(depth,0),.02*depth+.30*depth*broad);
        float apron = (2.2-a)/1.2;
        float2 bank = rim*float2(apron*apron*apron,-2.5*apron*apron);
        float2 h = SmoothLeast(wall,bank,depth*lerp(.34,.035,fresh));
        if (broad>0 && a<.2)
        {
            float t = saturate((a-.02)/.18);
            h += broad*.32*depth*float2(1-t*t*(3-2*t),-6*t*(1-t)/.18);
        }
        o.height += weight*h.x;
        o.slope += slip*(share*h.y);
        if (shade && !young)
        {
            // A blow turns up paler ground, thickest at the rim. Dust
            // creeps back to the floor and in the end hides all of it.
            float lip = (a-1)*4.6;
            float turned = fresh*(.33*exp2(-lip*lip)+.24*(1-smoothstep(1,2.2,a))*step(1,a));
            o.tone += share*(turned-.13*(1-smoothstep(.15,.8,a)));
        }
        [branch] if (shade && a<1.02 && r>2*pixel)
        {
            // The sun ray leaves the bowl over the rim. Compare its climb
            // with the height of that rim above this point.
            float2 u = float2(dot(d,flat)/run,0)/r;
            float reach = -u.x+sqrt(max(0,u.x*u.x+1-a*a));
            float crest = rim*lerp(.45,.93,fresh);
            float wallRise = max(0,crest-h.x)/max(reach*r,.04*r);
            float soft = .012+.5*pixel/r*.36;
            o.sunlit *= lerp(1,smoothstep(wallRise-soft,wallRise+soft,rise/run),share*smoothstep(1.02,.94,a));
        }
    }
}

// Where a mesh carries the ground, its vertices shade the broad forms and
// its pixels the fine ones. They meet at the split, in metres across.
static const int Whole = 0, Broad = 1, Fine = 2;
float Share(float size, float split, int part)
{
    if (part==Whole) return 1;
    float broad = smoothstep(.7*split,1.4*split,size);
    return part==Broad ? broad : 1-broad;
}

Regolith Impacts(float3 p, float pixel, bool shade, float3 sun, int part, float split, float plain)
{
    Regolith o = (Regolith)0;
    o.sunlit = 1;
    float3 up = normalize(p+float3(0,Radius,0));
    if (part==Fine)
    {
        o.mare = plain;
        // Only the smallest swells fall below any split.
        [branch] if (pixel<50) o.slope = 2.6*(1-smoothstep(16,50,pixel))*Wave(p,93,7).yzw;
        [branch] if (pixel<210) o.slope += (13*(1-smoothstep(70,210,pixel))*lerp(1,.14,plain)*Share(430,split,part))*Wave(p,430,6).yzw;
    }
    else
    {
        float4 mare = Mare(p);
        o.mare = mare.x;
        float4 h = 220*Wave(p,70000,2)+120*Wave(p,22000,3);
        h.x += 420-170;
        float4 hills = 0;
        [branch] if (pixel<3000) hills += 110*(Wave(p,6100,4)-float4(.5,0,0,0))*(1-smoothstep(1000,3000,pixel));
        [branch] if (pixel<800) hills += 44*(Wave(p,1700,5)-float4(.5,0,0,0))*(1-smoothstep(300,800,pixel));
        [branch] if (pixel<210) hills += 13*(Wave(p,430,6)-float4(.5,0,0,0))*(1-smoothstep(70,210,pixel))*float4(1,Share(430,split,part).xxx);
        h = Blend(h+hills,float4(320,0,0,0)+.14*hills,mare);
        [branch] if (pixel<50) h += 2.6*(Wave(p,93,7)-float4(.5,0,0,0))*(1-smoothstep(16,50,pixel))*float4(1,Share(93,split,part).xxx);
        [branch] if (pixel<400)
        {
            float fine = 1-smoothstep(120,400,pixel);
            float4 bend = .030*(Wave(p,3300,8)-float4(.5,0,0,0));
            float4 rille = Wave(p,41000,9)-float4(.5,0,0,0)+bend;
            rille *= rille.x<0 ? -1 : 1;
            float4 cut = Ramp(.56,.68,Wave(p,57000,10));
            h -= fine*92*Times(cut,float4(1,0,0,0)-Ramp(.0021,.0095,rille));
            float4 fold = Wave(p,33000,11)-float4(.5,0,0,0)+bend;
            fold *= fold.x<0 ? -1 : 1;
            float4 crest = float4(1,0,0,0)-Ramp(0,.021,fold);
            h += fine*30*Times(mare,Times(crest,crest));
        }
        o.height = h.x;
        o.slope = h.yzw;
    }
    [loop] for (int band=0; band<16; ++band)
    {
        float cell = CraterCell[band]*(band>=12 ? .4 : 1);
        float weight = 1-smoothstep(.08*cell,.25*cell,pixel);
        float share = weight*Share(cell,split,part);
        if ((part==Fine ? share : weight)>0) Craters(o,p,up,band,weight,share,shade,sun,pixel);
    }
    if (shade)
    {
        // Swells and hummocks too low for the height field to carry.
        static const float Hummock[4] = { 187,61,23,8.3 };
        [loop] for (int k=0; k<4; ++k)
        {
            float size = Hummock[k], seen = 1-smoothstep(.10*size,.38*size,pixel);
            float amount = part==Broad ? 0 : seen*(k==0 ? .11 : .105)*size;
            [branch] if (amount>0) o.slope += amount*lerp(1,.6,o.mare)*Askew(p,size,20+k).yzw;
        }
    }
    if (part==Fine) return o;
    if (o.height>560)
    {
        float over = o.height-420;
        o.slope *= 19600/(over*over);
        o.height = 560+140*(o.height-560)/over;
    }
    else if (o.height<60)
    {
        float t = exp((o.height-60)/56);
        o.height = 4+56*t;
        o.slope *= t;
    }
    o.slope -= up*dot(o.slope,up);
    return o;
}

Regolith Impacts(float3 p, float pixel, bool shade, float3 sun) { return Impacts(p,pixel,shade,sun,Whole,1,0); }
float AirlessHeight(float3 p, float pixel) { return Impacts(p,pixel,false,float3(0,1,0)).height; }

// Dark glassy plains, paler highlands and the fresh rock below both. The
// tints are slight, since a grey world still has some colour in it.
float3 RegolithAlbedo(float3 p, Regolith g, float pixel)
{
    float broad = Field(p/31000+17), patchy = Field(p/2900+5);
    float3 high = lerp(float3(.150,.147,.142),float3(.177,.172,.165),patchy);
    float3 low = lerp(float3(.060,.062,.067),float3(.080,.077,.073),broad);
    float3 albedo = lerp(high,low,g.mare*(.80+.35*(patchy-.5)));
    albedo *= .84+.32*broad;
    // Old splashes and thin dust, from hillsides down to a few strides.
    float mottle = 0, size = 540;
    [loop] for (int k=0; k<5; ++k, size *= .29)
        mottle += (Field(p/size+k*9.7)-.5)*(1-smoothstep(.15*size,.6*size,pixel))*(k==0 ? .34 : .27);
    albedo *= clamp(1+mottle+g.tone,.45,1.9);
    // Steep walls shed their dark skin.
    float steep = smoothstep(.22,.55,length(g.slope));
    albedo = lerp(albedo,albedo*1.45+.02,.55*steep);
    return lerp(albedo,float3(.288,.282,.272),saturate(g.bright)*(1-.25*g.mare));
}

// Dust scatters straight back at the light and hides its own shadows there.
// A full disc therefore stays bright out to its limb.
float RegolithPhase(float nl, float nv, float opposition)
{
    float seeliger = 2*nl/max(.02,nl+nv);
    float surge = 1+.62*exp2(-(1-opposition)*42);
    return lerp(nl,seeliger*sqrt(saturate(nl*4)),.36)*surge;
}

// The whole globe, from the sky of another world or from orbit. View points
// from the ground to the eye. All vectors are in the planet frame.
float3 AirlessGlobe(float3 n, float3 view, float world, float pixel, float3 sun, float power)
{
    Radius = _WorldShape[(int)world].x;
    float3 p = (n-float3(0,1,0))*Radius;
    float incidence = saturate(dot(n,view));
    Regolith g = Impacts(p,pixel,true,sun);
    float3 albedo = RegolithAlbedo(p,g,pixel);
    float3 normal = normalize(n-g.slope);
    float direct = RegolithPhase(saturate(dot(normal,sun)),max(.05,incidence),dot(view,sun))
        *smoothstep(-.004,.012,dot(n,sun))*g.sunlit*power;
    float lit = saturate(dot(normal,_PlanetLight.xyz));
    float shine = PlanetShine()*lerp(lit,2.05*RegolithPhase(lit,max(.05,incidence),dot(view,_PlanetLight.xyz)),_PlanetTint.w);
    // Inside the shadow of its planet only light bent through that planet's
    // air arrives, a ring of every sunset at once.
    float3 ember = float3(.030,.0088,.0034)*(1-saturate(power))*saturate(dot(n,sun)+.2);
    return albedo*(2.05*direct*float3(1,.985,.955)+shine*_PlanetTint.rgb+(world==_WorldVariant ? NightFloor() : .03))+ember*albedo*3;
}
#endif
