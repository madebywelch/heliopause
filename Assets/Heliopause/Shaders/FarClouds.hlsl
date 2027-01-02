#ifndef HELIOPAUSE_FAR_CLOUDS
#define HELIOPAUSE_FAR_CLOUDS
// The clouds of a world as seen from space: one column for each pixel, in closed
// form. It is the march in a single step: the same weather, heads, outlines and
// light, read from four slices of the column at once. It never gambles on a step
// and needs no frame before it, so a warp shows every frame whole.

float _FarShare;  // how much of the sky is drawn from here and not by the march
float _FarStorms; // how much of the great storms, which stand only around the eye

static const float FieldSpread = .185; // deviation of Field
static const float4 FarSlice = float4(.14,.41,.69,.96); // middles, in heights of the cloud

// Share of a bell curve above nought.
float Above(float x) { return rcp(1+exp(-1.702*x)); }

// The part of a field that a pixel still resolves.
float Seen(float cell, float see) { return 1-smoothstep(.2*cell,.7*cell,see); }

// What the map of the march holds for one place, here for any world.
struct FarAir
{
    float wet, cover, storm, vigour, arms, humidity, base;
    float body;   // how much water a deck holds, thick bands and veils
    float shield; // optical depth of the ice that wet weather spreads around itself
    Cyclone cyclone;
};

FarAir FarWeather(float3 n, float3 layer, float world, float see, float coarse)
{
    FarAir a;
    a.humidity = WeatherDomain(world).w;
    // Shear frays the arms of a cyclone, which would look drawn with a compass.
    float3 fray = world==1 ? (CloudShape(layer.zxy,97000,see).gbr-.5)*30000+(CloudShape(layer,31000,see).gbr-.5)*11000 : 0;
    a.cyclone = StormTrack(normalize(n+fray/Radius),world);
    // As coarse as the map that the march reads from so high up.
    float4 front = Front(layer,a.humidity,Circulation(n,layer,world),max(see,880),a.cyclone,world);
    a.storm = front.w;
    a.cover = MeanCover(a.storm,a.cyclone,world);
    a.base = 2040-660*a.humidity-845*a.storm+BankLift(world);
    a.wet = .36+.30*(.5-sin(asin(1-2*saturate(a.cover))/3));
    a.vigour = Clusters(layer,a.storm,2200,a.cyclone,world)*smoothstep(.10,.5,a.cover);
    // The ice of a hurricane as the map holds it, and from far off the gaps that its
    // arms leave in it.
    float2 ice = float2(1.1,.46)*lerp(1,float2(.86,.45),smoothstep(320,1100,coarse));
    a.arms = max(saturate(ice.x*a.cyclone.band+ice.y*a.cyclone.reach-.06)*smoothstep(0,.35,a.cyclone.reach),a.cyclone.wall)*(1-a.cyclone.eye);
    // A deck is thick in the middle of its weather and thins towards the rim, in
    // bands that the wind draws. That is most of what is seen of it from far off.
    // From low orbit the heaps show instead.
    a.body = a.shield = 0;
    [branch] if (coarse>300 && front.x>.45)
    {
        float3 wind = _Trade[(int)world].xyz, drawn = layer-wind*(.6*dot(layer,wind));
        float4 mid = CloudShape(drawn.zxy,410000,see);
        float torn = CloudDetail(drawn.yxz+(mid.gbr-.5)*60000,150000,see).r-.5;
        a.body = (4.5*(front.x-.98)+4*(mid.r-.5)+2.2*(1-.8*smoothstep(1500,6000,coarse))*torn)*smoothstep(300,900,coarse);
        float comb = CloudShape(drawn-wind*(.6*dot(drawn,wind))+(mid.gbr-.5)*120000,330000,see).r;
        a.shield = 1.1*smoothstep(.70,1.25,front.x)*smoothstep(.30,.80,comb)*(1-a.cyclone.eye)*smoothstep(280,900,coarse);
    }
    return a;
}

struct FarHeap
{
    float4 thick, open, tall; // optical depth, light from the sky and height of each slice
    float top, tip;           // height that the eye meets, how far the heads stand out
    float reach;              // distance to sample towards the sun
    float tower;              // share that is covered by towers
};

// One column. See is the width of the pixel on the shell and coarse that of a
// sample of the march, which decides how heaps run together.
FarHeap FarForm(FarAir a, float3 air, float see, float coarse, float rise, float3 slant)
{
    static const float3 Mix = float3(.56,.29,.15);
    FarHeap h;
    // Swells of ten kilometres with a little of the heads on them, and whole decks
    // the farther out one is.
    // Horizon meets the weather at 2400 m. Estimate the bank height before
    // sampling its outline, using CloudField's mean heave and tower profile.
    float moist = saturate((a.wet-.345)*2.9);
    float heap = (860+(710+970*a.humidity)*a.storm)*(.10+1.15*moist);
    float depthGuess = lerp(heap,10900*.61,rise);
    float3 foot = air+slant*(a.base+FarSlice.x*depthGuess-2400);
    float3 head = air+slant*(a.base+FarSlice.w*depthGuess-2400);
    float4 broad = CloudShape(foot.yzx,41300,see);
    float4 upper = broad;
    [branch] if (any(slant!=0)) upper = CloudShape(head.yzx,41300,see);
    // Let broad fronts mix the two scales. Switching on individual round
    // cells and bending the second tile around them outlined each cell in shade.
    float4 wide = CloudShape(air.zxy,163000,see);
    float other = smoothstep(330,700,coarse)*smoothstep(.28,.72,wide.b);
    [branch] if (other>0)
    {
        float4 bank = CloudShape(air,67000,see);
        broad = lerp(broad,bank,other);
        upper = lerp(upper,bank,other);
    }
    // Break up the round heads with smaller, irregular tufts. The blue
    // channel holds gradient noise without the creases between lobes.
    float4 tuft = CloudShape(air,11800,see);
    float detail = smoothstep(330,560,coarse);
    float swell = lerp(.85,.65,detail);
    float blend = .75*smoothstep(700,3200,coarse);
    float grain = .6*smoothstep(1200,6000,coarse);
    float4 shape = lerp(tuft,broad,swell);
    shape.g = lerp(shape.g,tuft.b,.55*detail);
    shape = lerp(lerp(shape,wide,blend),.5,grain);
    // Carry the broad outline through the four slices. The fine tufts and
    // distant fronts are shared. The sun column stays vertical.
    float3 delta = (upper.rga-broad.rga)*swell*(1-blend)*(1-grain);
    delta.y *= 1-.55*detail;
    float4 along = (FarSlice-FarSlice.x)/(FarSlice.w-FarSlice.x);
    float sheet = smoothstep(.55,.88,a.cover)*smoothstep(.16,.40,a.storm)*.6;
    float heave = saturate((broad.r-.22)*1.9);
    float depth = lerp(heap*(.72+.5*heave),10900*(.30+.62*heave),rise);
    float full = lerp(.82,.97,sheet);
    float4 crown = smoothstep(.45,1,FarSlice);
    float3 cap = float3(.74,.18,.08);
    float4 field = dot(shape.rga,Mix)+along*dot(delta,Mix);
    float4 crestField = dot(shape.rga,cap)+along*dot(delta,cap);
    float4 lumps = saturate((lerp(field,crestField,crown)-.20)/.58);
    lumps = lerp(lumps,.40+.60*lumps,sheet);
    lumps = lerp(lumps,.42+.58*lumps,smoothstep(.55,.72,a.cover)*smoothstep(.18,.40,a.storm)*(1-smoothstep(.35,.8,FarSlice)));
    float4 heads = 1-.84*smoothstep(.15,1.10,FarSlice)-.42*smoothstep(.95,1.17,FarSlice);
    float4 deck = 1-smoothstep(.62,1.05,FarSlice);
    float4 fill = saturate(min(moist*1.2,full)+(broad.g-.5)*.30*moist)*lerp(heads,deck,.7*sheet);
    // The march meets a deck from the side as well, which closes most of its gaps.
    lumps += .13*smoothstep(.45,.85,a.cover);
    // A lobe only stands where the broad mass below it does.
    float4 mass = min(lumps-(1-fill),lerp((saturate((shape.r+along*delta.x-.20)/.58)-(1-fill))*2.2+.16,1,sheet));
    // The skin of the march as it is met from so far away.
    float blur = .22+.20*smoothstep(1,4,log2(coarse/92));
    float4 body = pow(saturate((saturate((mass+.05+blur)*1.9/(1+6*blur))-.30)/.70)+1e-5,lerp(.5,1.15,smoothstep(300,560,coarse)));
    float4 share = saturate(body*lerp(.98,1.4,smoothstep(300,560,coarse))*a.cover*a.cover*(2-a.cover));
    h.thick = lerp(CloudThick*body*lerp(.55,1.15,saturate(FarSlice*1.4)),-log(1-.992*share)/max(300,depth*.8),.94)
            * depth*.275*smoothstep(.01,.03,a.cover)*exp(1.6*a.body);
    h.tall = a.base+FarSlice*depth;
    h.open = lerp(.42,1,smoothstep(0,.85,FarSlice))*lerp(1,.62,saturate(mass*3.2));
    float4 met = 1-exp(-2*h.thick);
    h.top = h.tall.x+.27*depth*dot(met.yzw,float3(1,1,1));
    h.tip = field.z-.492;
    // A fixed offset stamps the same silhouette twice in grazing light.
    // Vary the distance smoothly across a bank, keeping the sun direction
    // and the same path length for slope, beam height and ground shade.
    h.reach = max(2600+(broad.b-.5)*4800,coarse*1.5);
    // A tower is steep and shows its crest and its flanks. Find how high it is
    // filled here instead of cutting it into slices.
    h.tower = 0;
    [branch] if (a.vigour>.05)
    {
        // Shift the small repeating crests with the bank. The gradient
        // channel breaks the creases where round heads meet.
        float3 bend = float3(broad.b,wide.b,wide.r)-.5;
        float4 peak = CloudShape(head.zxy+bend*4100,9700,see);
        float crest = dot(peak.rgb,float3(.52,.12,.36));
        float inside = saturate(lerp(field.w,crest,.45)/.58-.345)+.92*saturate(1+(broad.g-.5)*.30)-1;
        h.tower = smoothstep(.05,.36,a.vigour)*smoothstep(-.22,.34,inside)*lerp(1,.25,smoothstep(320,1300,coarse));
        h.tip = lerp(h.tip,.85*(crest-.492),h.tower);
        h.top = lerp(h.top,h.tall.x+9000*(.30+.62*heave)*saturate(1.6*inside+.25),h.tower);
    }
    return h;
}

// Lightning inside the towers. Each cell of the air has its own rhythm and a new
// place for every stroke.
float FarFlash(float3 layer)
{
    float3 p = layer/64000;
    uint3 cell = (uint3)(int3)floor(p)*uint3(1597334677u,3812015801u,2798796415u);
    float4 h = HashCell(cell.x+cell.y+cell.z+uint4(11u,23u,47u,89u));
    float period = 2.2+5*h.x, clock = _Time.y/period+h.y;
    float4 place = HashCell(cell.x+cell.y+cell.z+(uint)clock*977u+uint4(3u,5u,7u,13u));
    float age = (frac(clock)-.5*place.w)*period;
    float3 apart = (frac(p)-.3-.4*place.xyz)*64;
    return age<0 ? 0 : (exp(-age*7)+.7*exp(-abs(age-.19)*24))*pow(saturate(1-dot(apart,apart)/360),3);
}

// Light from the clouds over one point of the datum and the share that passes,
// which carries the shadow they throw as well. See is the width of the pixel, and
// scale that of a plain look from as far away, which decides how coarsely they
// are drawn and does not change under a lens.
float4 FarClouds(float3 n, float3 surface, float3 direction, float world, float see, float scale)
{
    float4 weather = WeatherDomain(world);
    float3 layer = surface+weather.xyz, drift = float3(1.45,.64,-.88)*_AirMass.z, sun = SolarDirection(world);
    float dust = Aerosol(world), up = dot(n,sun), down = max(.10,-dot(n,direction));
    // A slanting look foreshortens the pixel's own patch of ground.
    see *= rsqrt(down);
    float coarse = max(300,2*scale);
    FarAir air = FarWeather(n,layer,world,see,coarse);
    float level = sqrt(max(1e-4,1-up*up)), climb = max(.12,up);
    float3 toward = (sun-n*up)/level, place = layer+drift;
    // The column and the one that stands before it towards the sun, whose shade
    // falls on the ground below as well.
    // Fade to the original column as whole weather systems merge. Bound
    // the tangent-plane approximation near the limb.
    float resolved = world==0 ? 1-smoothstep(450,1100,coarse) : 0;
    float rise = resolved*smoothstep(.05,.80,air.vigour);
    float3 slant = (n*dot(n,direction)-direction)*(resolved/max(.28,down));
    FarHeap here = FarForm(air,place,see,coarse,rise,slant);
    float reach = here.reach;
    FarHeap lee = FarForm(air,place+toward*reach,see,coarse,rise,0);

    float lit = saturate(Insolation(n,world)), cosine = dot(direction,sun);
    float3 lobes = float3(CloudPhase(cosine,1),.5*CloudPhase(cosine,.5),.25*CloudPhase(cosine,.25));
    // Heaps lean towards the sun or away from it and stand in one another's shade.
    float grain = 0;
    [branch] if (see<900) grain = (CloudDetail(place,2990,see).b-.33)*(1-smoothstep(300,900,see));
    float relief = clamp(1-lerp(1.5,.5,smoothstep(320,1300,coarse))*(lee.top-here.top)/reach*level/max(.16,up)+.25*grain,.30,1.7);
    float buried = 7.5*air.cover*saturate(.62-.9*here.tip-.3*grain-.35*air.body);
    float solar = up+sqrt(2*here.top/Radius)*.8, trans = 1-here.tower, over = 0;
    float3 light = here.tower*(CloudSun(dust)*SolarTint(solar,dust)*smoothstep(-.10,.02,solar)*lit*relief
                               *dot(lobes,exp(-max(.3,1.9-7*here.tip)*float3(1,.44,.19)))
                               +CloudSky(dust)*smoothstep(-.18,.16,solar)*saturate(.62+3*here.tip));
    [unroll] for (int i=3;i>=0;i--)
    {
        solar = up+sqrt(2*here.tall[i]/Radius)*.8;
        float day = smoothstep(-.10,.02,solar)*lit, within = over+.5*here.thick[i];
        // A beam climbs through what is left above it here, then through whatever
        // the neighbour holds above the height at which it gets there.
        float4 crossed = saturate((lee.tall-here.tall[i]-reach*up/level)/max(300,.275*(lee.tall[3]-lee.tall[0]))+.5);
        float optical = (.6*within+.6*dot(lee.thick,crossed))/climb+buried;
        float3 beam = dot(lobes,exp(-optical*float3(1,.44,.19))), tint = SolarTint(solar,dust);
        float thick = smoothstep(2,14,within);
        float3 sky = CloudSky(dust)*lerp(float3(1,1,1),tint,lerp(.35,.10,thick))*smoothstep(-.18,.16,solar)*here.open[i]*lerp(.20,1,exp(-.20*within));
        sky *= lerp(float3(1,1,1),lerp(float3(.72,.90,1.15),float3(1,1,1),dust),thick);
        float gone = 1-exp(-here.thick[i]/down);
        light += trans*gone*(CloudSun(dust)*tint*day*beam*relief+max(sky,float3(.005,.009,.019)*here.open[i]))*1.04;
        trans *= 1-gone;
        over += here.thick[i];
    }
    float3 tint = SolarTint(solar,dust);
    float day = smoothstep(-.10,.02,solar)*lit;
    // It lights the whole cloud around it from within and the haze a little.
    [branch] if (day<.4 && air.storm>.4)
        light += (.25+.75*(1-trans))*(1-day)*smoothstep(.4,.9,air.storm)*FarFlash(layer)*float3(.66,.76,1)*.55;

    // The ground lies in the shade of whatever stands on its way to the sun.
    float shade = lerp(1-exp(-.30*dot(lee.thick,float4(1,1,1,1))/climb),1,lee.tower);
    [branch] if (air.shield>0)
    {
        float fade = exp(-air.shield/(down+.12));
        light = light*fade+(1-fade)*(CloudSun(dust)*tint*day*(.45*lobes.x+lobes.y+lobes.z)+CloudSky(dust)*smoothstep(-.18,.16,solar));
        trans *= fade;
    }
    // The ice of storms, as thick as CloudAnvil makes it, met where the march
    // meets it. The four great ones stand only around the eye.
    float3 aside = -(direction+n*down)*(AnvilBase+700-2400)/down;
    bool near = world==_CloudCentre.w && _CloudSpan.x>0;
    [branch] if (air.arms>0 || near && _FarStorms>0)
    {
        float4 broad = CloudShape((place+aside).yzx,41300,see), pouch = CloudShape(place+aside,13000,see);
        float ice = air.arms, dark = air.arms;
        [branch] if (near && _FarStorms>0)
        {
            float ragged = (broad.r-.5)*17;
            ice = max(ice,_FarStorms*StormIce(surface+aside,float2(35,9),ragged));
            dark = max(dark,_FarStorms*StormIce(surface+toward*min(60000,AnvilBase*level/max(.05,up)),float2(35,9),ragged));
        }
        float plate = saturate(1.25*ice-.12+(.75*(broad.g-.5)+.18*(pouch.r-.5))*lerp(2.1,.5,ice))*smoothstep(.01,.08,ice);
        float fade = exp(-lerp(8,3.2,smoothstep(150,420,coarse))*plate*plate*plate/down);
        float puffs = .92+.45*(pouch.r-.45)+.5*(broad.g-.5);
        float3 beam = dot(lobes,exp(-1.2*plate/climb*float3(1,.44,.19)));
        light = light*fade+(1-fade)*(CloudSun(dust)*tint*day*beam+CloudSky(dust)*smoothstep(-.18,.16,solar)*float3(1.45,1.08,.76)*.8)*puffs;
        trans *= fade;
        shade = max(shade,.9*saturate(1.25*dark-.12));
    }
    [branch] if (near)
    {
        aside *= (CirrusBase-2400)/(AnvilBase+700-2400);
        float fade = exp(-CloudCirrus(surface+aside,place+aside,see,n)*smoothstep(0,.09,-dot(n,direction))/(down+.12));
        light = light*fade+(1-fade)*(CloudSun(dust)*tint*day*(.5*lobes.x+lobes.y+lobes.z)*.8+CloudSky(dust)*smoothstep(-.18,.16,solar));
        trans *= fade;
    }
    return float4(light,trans*(1-.62*shade*smoothstep(-.02,.10,up)));
}
#endif
