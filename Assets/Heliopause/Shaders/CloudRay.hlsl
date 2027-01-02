#ifndef HELIOPAUSE_CLOUD_RAY
#define HELIOPAUSE_CLOUD_RAY
#include "CloudField.hlsl"

// Droplets throw most light forward, which lights the thin rims of a cloud
// that stands before the sun. Isotropic scattering is one.
float CloudPhase(float cosine, float narrowness)
{
    float2 g = float2(.8,-.3)*narrowness;
    float2 lobe = rcp(1+g*g-2*g*cosine);
    return min(8,dot((1-g*g)*lobe*sqrt(lobe),float2(.8,.2)));
}

// The far end of a sightline inside the shell that holds all weather, and
// where it enters. Rationalized like Intersection to keep metres near the ground.
float2 CloudShell(float rayY, float height, float ground, float roof)
{
    float b = rayY*(Radius+height), c = (height-roof)*(2*Radius+height+roof);
    float root = b*b-c;
    if (root<0 || (c>0 && b>0)) return -1;
    root = sqrt(root);
    float start = c>0 ? c/(root-b) : 0;
    float finish = b>0 ? -c/(root+b) : root-b;
    if (ground>0) finish = min(finish,ground);
    return float2(start,min(finish,start+440000));
}

float3 CloudSun(float dust) { return lerp(float3(1.86,1.77,1.60),float3(1.88,1.52,1.16),dust); }
float3 CloudSky(float dust) { return lerp(float3(.19,.31,.52),float3(.40,.32,.25),dust); }

// Light on one point of a cloud from the sun and the open sky.
float3 CloudGlow(CloudColumn c, CloudPlace p, CloudPoint o, float dense, float anvil, float rain, float spray, float3 lobes,
                 float3 sun, float world, float dust, float stride, float trans, float aloft, float heaps, float pace)
{
    float extinction = dense+anvil+rain;
    // Coloured extinction: the sun is still up over a head that stands
    // above the dusk, and its light has crossed less air on the way.
    float slope = dot(p.up,sun), solar = slope+sqrt(2*max(0,p.y)/Radius)*.8;
    float day = smoothstep(-.10,.02,solar)*saturate(Insolation(p.up,world));
    // Far off a cell of the light is wider than the heaps and holds their shade as
    // well as their tops. Read it over them, or the whole deck turns dark.
    float afar = smoothstep(90,260,p.see), over = 1000*afar;
    // At its rim one cell holds many kilometres, and one tower in it threw a
    // shadow with four corners.
    float2 rim = abs(CloudPlane(p.surface))/_CloudLee.w;
    float trust = 1-.7*afar*smoothstep(.25,.7,max(rim.x,rim.y));
    float2 depth = trust*CloudLight(p.surface,p.y+over);
    float3 beam = 0;
    if (day>.001)
    {
        // Step towards the sun through the form at hand for the creases
        // between heads, then read the rest of the way from the volume.
        float step = max(anvil>dense ? 160 : 45,stride*.45), along = 0, optical = 0;
        // Ice, rain and whatever shines out of the depth of a cloud need no
        // fine shadow. Nor do far heads: a second tap in their long strides
        // reaches past the crease and darkens a crest that stands in the sun.
        // The domes on a plate of ice are wide enough for one at any distance.
        [branch] if (heaps>0)
        {
            // Low takes one local shadow sample for the creases. Let the light
            // volume take over sooner on the side facing away from the sun.
            step = max(50,stride*.45);
            [loop] for (int k=0;k<(pace>2 ? 1 : 2);k++)
            {
                float at = along+step*.5;
                CloudPlace q = p;
                q.surface = p.surface+(sun-p.up*slope)*at; q.y = p.y+slope*at;
                q.air = p.air+sun*at; q.see = max(p.see,step*.3);
                Heap h;
                CloudColumn b = HeapColumn(q,heaps,1,h);
                if (h.mass>-.5 && h.hn>0)
                {
                    float mass = HeapTorn(b,HeapOutline(h,b.shape));
                    if (k<1) mass += (CloudDetail(q.air+float3(b.shape.b-.5,0,.5-b.shape.b)*150,1300,q.see).b-.40)*.34*smoothstep(-.05,.1,mass);
                    optical += CloudRolls(b,q)*CloudThick*saturate((mass-.06)*3)*step;
                }
                along += step;
                step *= 3.4;
            }
        }
        int taps = heaps>0 ? 0 : trans>.7 && (dense>anvil+rain ? p.see<22 && depth.r<14 : anvil>rain && p.y>AnvilBase) ? 2 : 1;
        for (int j=0;j<taps;j++)
        {
            float at = along+step*.5, hn, h = p.y+slope*at;
            CloudPlace q = p;
            q.air = p.air+sun*at; q.y = h; q.see = max(p.see,step*.3);
            float4 shape = CloudHeads(q.air,h,c.deep,q.see,c.broad);
            float mass = CloudMass(c,shape,h,hn);
            if (hn>0 && hn<1.2)
            {
                float3 curl = float3(shape.b-.5,c.broad.a-.5,.5-shape.b)*lerp(150,300,c.deep);
                if (j<1) mass += (CloudDetail(q.air+curl,1300,q.see).b-.40)*.34*smoothstep(-.05,.1,mass);
                optical += CloudRolls(c,q)*CloudThick*saturate((mass-.06)*3)*exp(-8*c.melt)*step;
            }
            if (anvil>0) optical += CloudAnvil(c,q,false)*step;
            along += step;
            step *= 3;
        }
        optical += trust*CloudLight(p.surface+(sun-p.up*slope)*along,p.y+slope*along+over).r;
        // From orbit the raised light lookup can clear the entire bank, and
        // the local step can clear its face. Estimate the missing sun path
        // through the deck above the sample, leaving the crowns in full light.
        float heightInBank = (p.y-c.base)/c.depth;
        float roof = 1-smoothstep(.18,.78,heightInBank);
        float bank = aloft*afar*c.cover*roof*dense/extinction;
        optical = max(optical,3*bank/max(.25,slope));
        // Each octave stands for light scattered again. It travels deeper
        // and forgets its direction, so dense towers still glow within.
        beam = dot(lobes,exp(-optical*float3(1,.44,.19)))*(1-.7*(rain-spray)/extinction);
        // Vesper's low sun turns exposed rims amber. Fade the tint as
        // the path into the cloud deepens and scattered light takes over.
        float amber = world==0 ? (1-smoothstep(.12,.29,slope))*(1-smoothstep(.5,3,optical)) : 0;
        beam *= lerp(float3(1,1,1),float3(1.38,.68,.22),amber);
    }
    float3 night = float3(.005,.009,.019), tint = SolarTint(solar,dust);
    // Sky from above, dimmed by all the cloud overhead. What still arrives
    // under a great depth has been scattered so often that it turned blue.
    float thick = smoothstep(2,14,depth.g);
    float least = lerp(.20,.46,anvil/extinction*smoothstep(6,18,length(c.place.xy)));
    float3 ambient = CloudSky(dust)*lerp(float3(1,1,1),tint,lerp(.35,.10,thick))*smoothstep(-.18,.16,solar)
                   * o.sky*lerp(least,1,exp(-.20*depth.g));
    ambient *= lerp(float3(1,1,1),lerp(float3(.72,.90,1.15),float3(1,1,1),dust),thick);
    // Ice is lit through its own depth and keeps the white of the sun.
    ambient *= lerp(float3(1,1,1),float3(1.45,1.08,.76),(1-dust)*anvil/extinction);
    // A little returns from the ground, where sunlight reaches it.
    float lit = 0;
    [branch] if (p.y<5000 && day>0) lit = exp(-.5*CloudLight(p.surface,0).r);
    ambient += float3(.075,.085,.085)*day*tint*(1-smoothstep(0,5000,p.y))*lit*(1-.5*o.sky);
    float3 light = (CloudSun(dust)*tint*day*beam+max(ambient,night*o.sky))*o.relief;
    [unroll] for (int k=0;k<3;k++)
    {
        float3 away = (p.surface+p.up*p.y-_CloudBolt[k].xyz)/1000;
        float gone = dot(away,away);
        // Distant strokes light the bank. Only a little spills into the rain below.
        float scatter = k>0 && world==0 ? 1-.92*rain/extinction : 1;
        light += scatter*_CloudBolt[k].w*float3(.66,.76,1)*exp(-sqrt(gone)/3.2)/(1+.5*gone)*(.4+.6*o.sky);
    }
    return light;
}

// The cirrus is one thin sheet. Light from it, and the share that passes.
float4 CloudIce(float3 q, float3 air, float3 direction, float see, float world, float3 lobes, float3 sun, float dust)
{
    float3 up = normalize(q+float3(0,Radius,0));
    float solar = dot(up,sun)+.085, day = smoothstep(-.10,.02,solar)*saturate(Insolation(up,world));
    // Seen edge on from above, the threads stood over the rim of the world as dashes.
    float slant = abs(dot(up,direction)), fade = exp(-CloudCirrus(q-up*CirrusBase,air,see,up)*smoothstep(0,.09,slant)/(slant+.12));
    float3 sunlight = CloudSun(dust)*SolarTint(solar,dust)*day*(.5*lobes.x+lobes.y+lobes.z)*1.35;
    return float4((1-fade)*(sunlight+CloudSky(dust)*smoothstep(-.18,.16,solar)),fade);
}

// The share of a cloud lost in the air before it. The mist lies below it, but
// over a hundred kilometres clean air alone hides the most of a storm.
float CloudHaze(float away, float rayY, float height)
{
    float far = away/90000;
    return 1-pow(1-min(.999,AirHaze(away,rayY,height)),.28)*exp(-far*far*_AirMass.w);
}

#ifdef CLOUD_PASSED
// What is left of a sightline after 2, 6 and 18 kilometres and at its end. The
// ranges are drawn later and ask how much cloud stands before them.
static float4 CloudPassed = 1;
#endif

// The foot of a shower throws up fine droplets over open water. Keep the
// footprint on the same wet column, but let the wind roll the top into lobes.
float SeaSpray(CloudPlace p, float rain, float range)
{
    if (rain<=0 || p.y>=96 || range>=24000 || !Highland(_CloudCentre.w)) return 0;
    float bed = UplandHeight(UplandArc(p.up),max(32,p.see));
    float sea = smoothstep(0,8,-bed);
    float4 billow = CloudDetail(p.air+p.up*p.y*2,1800,p.see);
    float crest = lerp(24,96,smoothstep(.25,.75,billow.r));
    float bank = 1-smoothstep(.12*crest,crest,p.y);
    float visible = smoothstep(160,950,range)*(1-smoothstep(15000,24000,range));
    return sea*visible*bank*(.4+billow.g)*min(.006,4*rain);
}

// March one sightline. Returns the light added and the share of whatever
// lies behind that remains, with the mean distance of what was met. A pixel
// spans so many metres per metre of distance. A quicker pace is coarser.
float4 CloudRay(float3 origin, float3 direction, float rayY, float height, float ground, float world,
                float offset, float pixel, int budget, float pace, out float distance)
{
    distance = 0;
    float2 path = CloudShell(rayY,height,ground,CloudRoof);
    if (_CloudSpan.x<=0 || _CloudCentre.w!=world || path.y<=path.x) return float4(0,0,0,1);

    float4 weather = WeatherDomain(world);
    float3 drift = weather.xyz+float3(1.45,.64,-.88)*_AirMass.z;
    float3 sun = SolarDirection(world);
    float dust = Aerosol(world), cosine = dot(direction,sun);
    float3 lobes = float3(CloudPhase(cosine,1),.5*CloudPhase(cosine,.5),.25*CloudPhase(cosine,.25));

    float trans = 1, veil = 0, weight = 0, far = 0;
    float3 light = 0;
    float sheet = height<CirrusBase ? CloudShell(rayY,height,0,CirrusBase).y : CloudShell(rayY,height,0,CirrusBase).x;
    if (sheet<=0 || sheet>path.y) sheet = 1e9;
    // From far above the whole shell is near in depth. Cross it in few strides.
    float aloft = smoothstep(14000,60000,height), broad = .010*(path.y-path.x)*aloft;
    // The shell is a few pixels thick at the limb. End it softly there.
    float limb = ground>0 ? 1 : lerp(1,smoothstep(6500,0,(Radius+height)*sqrt(saturate(1-rayY*rayY))-Radius),aloft);
    // Draw the ice ahead of the march. Neighbours reach its sheet in different
    // rounds, and pixels marched as a group would wait for each one in turn.
    float4 ice = float4(0,0,0,1);
    float mist = 0;
    [branch] if (sheet<1e9)
    {
        float3 q = origin+direction*sheet;
        // It has no thickness, so it thins out about an eye that comes near.
        // Whoever flew through it saw it leap from above to below.
        ice = lerp(ice,CloudIce(q,q+drift,direction,sheet*pixel,world,lobes,sun,dust),limb*smoothstep(0,4000,sheet));
        mist = CloudHaze(sheet,rayY,height);
    }
    // Metres of the way that the low heaps may fill. From orbit they are too fine.
    float low = Heaped() ? 1-smoothstep(45000,75000,height) : 0;
    float heaps = 0, asked = -1e9; // share of low heaps, and where it was read
    float free = -1; // how far along the deck and its rain are known to be absent
    float t = path.x, clear = path.x, shut = 0, grow = 1, owed = 1e9;
    float3 glow = 0;
    CloudColumn c = (CloudColumn)0;
    int most = budget*7/5;
    float skin = lerp(1.5,.7,aloft); // how closely the skin is met, in strides
    [loop] for (int i=0;i<=budget;i++)
    {
        // The skin of a cloud is met with strides of about three pixels. Longer
        // sightlines that graze a whole sky of heaps open them up in the end.
        float fine = pace*max(max(lerp(31,26,aloft),t*pixel*lerp(2.6,1.9,aloft)),broad)*(1+max(0,i-budget*3/8)*.03);
        float spare = i>budget*2/3 ? (path.y-t)/(budget+1-i) : 0;
        bool late = i>budget-6; // no time left to look closely
        bool over = t>=path.y || trans<CloudCutoff || i==budget;
        if (t>=sheet || over && sheet<path.y && trans>CloudCutoff)
        {
            light += trans*(1-mist)*ice.rgb;
            veil += trans*(1-ice.a)*mist;
            trans *= ice.a;
            sheet = 1e9;
        }
        if (over) break;
        offset = frac(offset+.6180340);
        float radius = Radius+height, radial = t*(t+2*radius*rayY);
        float3 q = origin+direction*t;
        CloudPlace p;
        p.y = height+radial/(sqrt(max(0,radius*radius+radial))+radius);
        p.up = (q+float3(0,Radius,0))/(Radius+p.y);
        p.surface = q-p.up*p.y;
        p.air = q+drift;
        p.see = max(t*pixel,fine*lerp(.42,.6,aloft));
        float rise = dot(p.up,direction), room = 1e9;
        float mass = -1, hn = 0;
        bool heaped = false;
        [branch] if (low>0)
        {
            // A level sightline climbs too, for the planet falls away under it.
            float under = HeapFoot-p.y;
            room = under>0 ? 2*under/(rise+sqrt(rise*rise+2*under/Radius)) : p.y>HeapLid ? rise<0 ? (p.y-HeapLid)/-rise : 1e9 : 0;
            [branch] if (room<=0)
            {
                // It changes over kilometres, and a stride inside a heap is thirty metres.
                if (abs(t-asked)>250) { heaps = HeapsShare(p); asked = t; }
                // Where the air holds none for kilometres the map of their share says so.
                // The deck gap also bounds the way to the next shower.
                // Even where no fair heap grows a rain head can stand.
                room = 2600;
                [branch] if (heaps>0 || free<=t)
                {
                    Heap h;
                    CloudColumn b = HeapColumn(p,heaps,max(.15,sqrt(saturate(1-rise*rise))),h);
                    room = b.rain>0 ? fine : max(h.clear,fine*.5);
                    heaped = h.mass>-.5 && h.hn>0;
                    if (heaped)
                    {
                        mass = HeapOutline(h,b.shape); hn = h.hn;
                        heaped = mass>-.15;
                    }
                    if (heaped) c = b;
                }
            }
        }
        // Between the foot and the tops of low heaps the map alone knows of no gap.
        bool among = p.y>c.base-200 && p.y<c.scraps;
        [branch] if (!heaped && t>=free && shut<=0 && grow<=1 && !among) free = t+CloudGap(p,weather.w,rise);
        // The deck is known to be empty as far as that. Between two low heaps ask only
        // for the way to the next one: the whole column of the deck costs many times more.
        if (!heaped && free-t>(shut>0 ? 0 : fine))
        {
            clear = t;
            if (shut>0)
            {
                t = !late && shut-t>fine*skin ? .5*(t+shut) : shut;
                if (t==shut) clear = shut-fine*.5;
            }
            else
            {
                grow = 1;
                t += max(max(min(room,free-t),fine*.8),spare)*(.85+.15*offset);
            }
            continue;
        }
        float clearing = room;
        [branch] if (!heaped)
        {
            c = CloudColumnAt(p,weather.w);
            mass = CloudMass(c,c.shape,p.y,hn);
            clearing = CloudAway(c,mass,hn,p.y,t);
        }
        // The heads of a great storm stand many deep. A sightline that comes near
        // one may take longer, or its far crest is leapt over and turns to glass.
        if (c.trunk<6000) budget = most;
        CloudPoint o = CloudWhole(c,p,mass,hn,clearing,heaped);
        if (heaped) o.extinction *= low;
        bool dense = o.extinction>2e-6;
        // A leap ended inside. Halve the way back until the skin is about a
        // stride away. The uneven strides hide what is left.
        if (dense && !late && t-clear>fine*skin) { shut = t; t = .5*(t+clear); continue; }
        if (!dense && shut>0)
        {
            clear = t;
            t = !late && shut-t>fine*skin ? .5*(t+shut) : shut;
            if (t==shut) clear = shut-fine*.5;
            continue;
        }
        shut = 0;
        float anvil = heaped ? 0 : CloudAnvil(c,p,true);
        // Around the eye the rain is drawn as drops and as fog.
        float distant = smoothstep(700,6500,t);
        float rain = heaped ? 0 : CloudRain(c,p)*lerp(.15,world==0 ? 2.4 : 1,distant);
        float spray = SeaSpray(p,rain,t);
        rain += spray;
        float extinction = o.extinction+anvil+rain, step;
        if (dense)
        {
            // Lengthen the strides only as the cloud closes in. Grown in the thin
            // air around it they cut the solid part into slices, and its face
            // swirled like paint under a thumb.
            step = max(fine*grow,late ? spare : 0);
            grow = min(grow*1.9,lerp(1.1,8,saturate((1-trans)*1.8)));
        }
        else
        {
            grow = 1;
            clear = t;
            // Clear air above and beside the heads, and the thin media in it.
            // A march finer than the live one trusts its metres less.
            step = o.clear*min(1,pace);
            if (p.y<c.base) step = max(step,(c.base-p.y)/(max(0,rise)+.12));
            // A plate is wide and no thicker than two kilometres. The flatter it
            // is crossed the longer the strides may be.
            float glide = (250+.012*t)*min(3,.45/(abs(rise)+.08));
            bool stormy = c.rain>.02 || c.place.z>0 && dot(c.place.xy,c.place.xy)<600;
            float thin = extinction>1e-7 ? (anvil>rain ? glide : 450+.02*t) : stormy ? 1300+.03*t : 5000+.05*t;
            // Below Vesper's low heads a dry sample can be just outside a
            // kilometre-wide shower. Only CloudGap can rule out the whole stretch.
            if (world==0 && p.y<HeapFoot)
                thin = min(thin,(rain>0 ? 110 : 450)+.009*t);
            float2 plate = AnvilSpan(c);
            if (extinction<1e-7 && c.anvil>.01)
                thin = min(thin,max(1.4*glide,max((plate.x-p.y)/(max(0,rise)+.06),(p.y-plate.y)/(max(0,-rise)+.06))));
            step = clamp(step,fine*1.3,max(fine*1.3,thin));
            step = min(step,max(fine*1.3,room));
            step = max(step,spare);
        }
        // Neighbours stride out of step. What each one misses is then grain that
        // the frames average away, and not a contour drawn through all of them. Long
        // leaps through clear air sway less, which keeps neighbours in one round. Not
        // so near ice or rain: strides in step drew lines along the plate of a storm.
        float even = step; // light read at uneven depths would only add to the grain
        float sway = dense || extinction>1e-7 || c.anvil>.01 ? .38 : lerp(.38,.15,smoothstep(1.5,5,step/fine));
        step *= 1+lerp(sway,.6,aloft)*(2*offset-1);
        if (extinction>1e-7)
        {
            // The plate of a storm is dark underneath and open to the sky on top.
            // Light scattered on through the ice washes out the shade between its
            // domes, so from above the hollows are drawn darker than the crests.
            float icy = anvil/extinction, above = saturate(-5*rise);
            o.sky = lerp(o.sky,lerp(.45,1,smoothstep(-900,900,p.y-AnvilBase)),icy);
            o.relief = lerp(1,o.relief,o.extinction/extinction)*lerp(1,lerp(.50,1.06,smoothstep(-500,1100,p.y-AnvilBase)),icy*above);
            // Sky scattered through a distant shower stands out over dark water.
            float rainAlbedo = world==0 ? lerp(.42,.85,distant) : .42;
            // Fine mist scatters like cloud droplets in the same light.
            o.albedo = lerp(o.albedo,rainAlbedo,rain/extinction)+(1-rainAlbedo)*spray/extinction;
            float fade = exp(-extinction*limb*min(step,path.y-t));
            // Distant banks sink into the haze that already colours the sky
            // behind them, so the horizon never cuts them off.
            float haze = CloudHaze(t,rayY,height);
            float share = trans*(1-fade);
            // What adds next to nothing takes the light of the point before.
            owed += share;
            [branch] if (owed>(heaped ? .05 : .02)*pace)
            {
                glow = CloudGlow(c,p,o,o.extinction,anvil,rain,spray,lobes,sun,world,dust,even,trans,aloft,heaped ? heaps : 0,pace);
                owed = 0;
            }
            light += share*(1-haze)*o.albedo*glow;
            veil += share*haze;
            far += share*t;
            weight += share;
            trans *= fade;
            #ifdef CLOUD_PASSED
                CloudPassed.xyz = t<float3(2000,6000,18000) ? trans : CloudPassed.xyz;
            #endif
        }
        t += step;
        if (dense) clear = t;
    }
    #ifdef CLOUD_PASSED
        CloudPassed.w = trans;
    #endif
    trans = CloudTransmission(trans);
    distance = weight>0 ? far/weight : path.y;
    // Looking down, the haze lies before the ground and not before the sky.
    if (ground>0) light += veil*HazeRadiance(direction);
    else trans += veil;
    return float4(light,trans);
}
#endif
