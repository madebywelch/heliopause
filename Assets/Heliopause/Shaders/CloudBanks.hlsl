#ifndef HELIOPAUSE_CLOUD_BANKS
#define HELIOPAUSE_CLOUD_BANKS
// Match Squall.Sample at the ground track. The same pressure belts
// drive the local forecast, the ray march and the far-world disc.
float4 _GyreA, _GyreB;
float4 _BankA, _BankB;
float3 BankShift(float world) { return lerp(_BankA.xyz,_BankB.xyz,world); }

float4 Circulation(float3 normal, float3 layer, float world)
{
    float4 pole = lerp(_GyreA,_GyreB,world);
    float3 plane = normal-pole.xyz*dot(normal,pole.xyz);
    float shear = Field(layer*.0000052)-.5;
    float radius = length(plane)/max(.001,pole.w)*(1+.32*shear);
    float spin = 1-smoothstep(0,1,radius);
    float twist = 4.35*spin*spin;
    float3 shift = plane*(cos(twist)-1)+cross(pole.xyz,plane)*sin(twist);
    float eyewall = .31*(1-smoothstep(.08,.36,radius))-.74*(1-smoothstep(.012,.052,radius));
    return float4(shift*Radius,eyewall);
}

float4 Front(float3 p, float humidity, float4 spiral, float footprint)
{
    float3 sector = RotateBand(p+spiral.xyz);
    float pressure = Field(sector*float3(.0000014,.0000042,.0000018)+float3(2,0,0));
    float band = Field(RotateBand(sector)*.000011+pressure*1.62);
    float cell = Field(p*.00022+band*.81);
    // Integrate unresolved cells at the mean of the field. Leaving the
    // 4.5 km noise unfiltered on a distant disc flashes like static.
    cell = lerp(cell,.5,.91*smoothstep(25,180,footprint)+.09*smoothstep(220,1800,footprint));
    band = lerp(band,.5,smoothstep(15000,90000,footprint));
    float moisture = .52*pressure+.29*band+.19*cell+.24*humidity;
    return float4(cell,band,pressure,smoothstep(.51,.86,moisture+spiral.w));
}

// Match Squall.BankCover, including rotation before scaling. The weather
// field follows the spherical ground track through the entire cloud depth.
float BankCover(float3 layer, float storm, float3 shift, float filterWidth)
{
    float3 p = RotateBand(layer);
    float detail = Field(RotateBand(p)*.00185+shift);
    // A long ray segment can span a whole 540 m cell. Integrate the
    // unresolved detail toward its mean, keeping the rain column exact.
    float mass = .65*Field(p*.00066) + .35*lerp(detail,.5,smoothstep(165,570,filterWidth));
    return smoothstep(.36,.66,mass+.46*(storm-.5));
}

float CloudCoverage(float3 surfacePoint, float world)
{
    float4 weather = WeatherDomain(world);
    float3 layer = surfacePoint+weather.xyz;
    float3 normal = surfacePoint/Radius+float3(0,1,0);
    float4 front = Front(layer,weather.w,Circulation(normal,layer,world),0);
    return BankCover(layer,front.w,BankShift(world),0);
}

TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);

float4 CloudNoise(float3 p, float mip)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,p,mip);
}

// At orbital range a pixel can still resolve a shower, but what is seen
// through the whole column is the parent front. Warp its broad lobes with
// the same pressure gradients that organize the low cloud streets.
float4 CloudDeck(float3 layer, float4 front, float footprint)
{
    float3 p = RotateBand(layer);
    float4 bank = CloudNoise(p/685000+.14*front.yzz,log2(max(1,footprint/15500)));
    float3 uv = RotateBand(p)/156000;
    uv.y *= .68;
    float4 swell = CloudNoise(uv+.31*(bank.arg-.5),log2(max(1,footprint/3800)));
    float fold = .84*(bank.r-.5)+.51*(bank.a-.5)+.72*(swell.r-.5)+.21*(swell.g-.54);
    float wet = front.w + fold*(.36+.64*front.w);
    float deck = smoothstep(.38,1.04,wet);
    return float4(swell.gar,deck);
}

// Project the same cloud deck onto the ground and ocean. The local column
// also drives the CPU direct beam, chart, rain and lightning.
float CloudShade(float3 layer, float4 front, float footprint, float world)
{
    float w = smoothstep(21,73,footprint);
    float local = 0, bank = 0;
    if (w<1) local = BankCover(layer,front.w,BankShift(world),0);
    if (w>0) bank = CloudDeck(layer,front,footprint).w;
    return lerp(local,bank,w)*(1-smoothstep(880,2600,footprint));
}

// Two levels of billows shape the sunlit crowns. Keep their erosion
// inside existing banks so fine noise cannot seed isolated white dots.
float2 CloudSheet(float3 layer, float4 front, float footprint, float3 normal, float3 sun)
{
    float4 deck = CloudDeck(layer,front,footprint);
    if (deck.w<.001) return 0;
    float3 drift = _AirMass.z*float3(.6,.32,-.85);
    float3 q = RotateBand(RotateBand(layer)+drift)/48200 + .17*(deck.xyz-.5);
    float mip = log2(max(1,footprint/1030));
    float fineMip = log2(max(1,footprint/280));
    float4 cells = CloudNoise(q,mip);
    float3 curl = RotateBand(q)*3.62+.16*(cells.gar-.5);
    float4 tufts = CloudNoise(curl,fineMip);
    float mound = .62*cells.r+.38*cells.g;
    float crown = .52*tufts.r+.48*tufts.g;
    float erosion = .41*(mound-.53)+.27*(crown-.53)+.13*(.21-tufts.b);
    float cover = deck.w*(.93+erosion*(2.4-1.4*deck.w));

    // Measure relief along the tangent component of sunlight. A sunward
    // neighbour taller than this point casts shade into the lower layer.
    float3 tangent = sun-normal*dot(sun,normal);
    float3 toward = RotateBand(RotateBand(tangent));
    float4 lee = CloudNoise(q+toward*.082,mip);
    float4 upper = CloudNoise(curl+RotateBand(toward)*.084,fineMip);
    float slope = (mound-dot(lee.rg,float2(.62,.38)))*1.65
                + (crown-dot(upper.rg,float2(.52,.48)))*1.18;
    float relief = .76*(mound-.51)+.40*(crown-.52)+.46*clamp(slope,-1,1);
    float light = .60+.15*(deck.x-.5)+relief;
    return float2(clamp(light,.20,1.09),saturate(cover));
}

// Use the same radiance for the planetary disc and the resolved orbital
// cloud shell. Sunlit towers sit above the cooler light within each bank.
float3 CloudTops(float3 sky, float2 cloud, float3 normal, float3 direction, float world)
{
    float3 sun = SolarDirection(world);
    float solarY = dot(normal,sun);
    float light = smoothstep(-.13,.104,solarY)*saturate(Insolation(normal,world));
    float dust = Aerosol(world);
    float3 sunlight = lerp(float3(1,.925,.835),float3(1,.804,.60),dust)*SolarTint(solarY,dust);
    float3 ambient = lerp(float3(.049,.078,.116),float3(.124,.093,.074),dust);
    float forward = pow(saturate(dot(direction,sun)),9);
    float direct = .15+.84*sqrt(saturate(solarY))+.26*forward*(1-cloud.y);
    float3 diffuse = ambient*(.65+.57*cloud.x);
    float3 lit = lerp(float3(.005,.009,.019)*cloud.x,diffuse+sunlight*direct*cloud.x,light);
    return lerp(sky,lit,cloud.y*.96);
}

float3 OrbitClouds(float3 globe, float3 n, float3 p, float3 direction, float world, float footprint)
{
    float4 weather = WeatherDomain(world);
    float3 layer = p + weather.xyz;
    float4 front = Front(layer,weather.w,Circulation(n,layer,world),footprint);
    float2 cloud = CloudSheet(layer,front,footprint,n,SolarDirection(world));
    return CloudTops(globe,cloud,n,direction,world);
}
// Clip the view ray against both boundaries of a finite spherical
// cloud volume. This also handles looking out from inside a cloud.
float2 LayerPath(float rayY, float height, float bottom, float top, float ground)
{
    float b = rayY*(Radius+height);
    float outer = b*b-(height-top)*(2*Radius+height+top);
    if (outer<0) return 0;
    float root = sqrt(outer);
    float finish = b>0 ? (top-height)*(2*Radius+height+top)/max(.001,root+b) : root-b;
    float start = 0;
    if (height>top) start = Intersection(rayY,height,top);
    float inner = Intersection(rayY,height,bottom);
    if (height<bottom) start = inner;
    else if (inner>0) finish = min(finish,inner);
    if (ground>0) finish = min(finish,ground);
    if (start<0 || finish<=start) return 0;
    return float2(start,min(finish-start,24000));
}

// Integrate in a common spherical shell. Its outer bounds enclose all
// weather on the planet, so crossing a front cannot move the horizon.
float3 CloudVolume(float3 sky, float3 origin, float3 direction, float rayY, float height, float ground, float world, float2 pixel)
{
    float4 weather = WeatherDomain(world);
    float fairBase = 2040-660*weather.w;
    float depth = 710+970*weather.w;
    float2 path = LayerPath(rayY,height,fairBase-845,fairBase+860+max(0,depth-845),ground);
    if (path.y<=.01) return sky;

    float3 centre = origin+direction*(path.x+path.y*.5);
    float3 normal = normalize(centre+float3(0,Radius,0));
    float3 layer = (normal-float3(0,1,0))*Radius+weather.xyz;
    float slant = abs(dot(normal,direction));
    float footprint = path.x/max(1,_ScreenParams.y)*rsqrt(max(.18,slant));
    float4 front = Front(layer,weather.w,Circulation(normal,layer,world),footprint);
    float3 sun = SolarDirection(world);
    float solarAltitude = dot(normal,sun);
    float illumination = smoothstep(-.18,.13,solarAltitude)*saturate(Insolation(normal,world));
    float3 night = float3(.005,.009,.019);
    float dust = Aerosol(world);
    float3 sunlight = lerp(float3(.97,.99,1),float3(1,.853,.679),dust)*SolarTint(solarAltitude,dust);
    float3 ambient = lerp(float3(.049,.078,.116),float3(.124,.093,.074),dust);

    // A second intersection against the centre sample's estimated base
    // would move every foreground sample when the far end crosses a front.
    // March the fixed bounds and vary the lift at each point instead.
    float local = lerp(_CloudLayer.z,front.w,smoothstep(1200,12000,path.x));
    float bottom = fairBase-845*local;
    float thickness = 860+depth*local;
    float fadeToSheet = smoothstep(19000,67000,path.x);
    float3 farSky = sky;
    if (fadeToSheet>0)
    {
        // Evaluate the illuminated crown closer to the observer than the
        // ground track. Clamp the displacement on long, nearly tangent rays.
        float3 crown = layer-(direction-normal*dot(normal,direction))*min(path.y*.24,3400);
        float2 cloud = CloudSheet(crown,front,footprint,normal,sun);
        farSky = CloudTops(sky,cloud,normal,direction,world);
    }

    // A grazing ray can reach the first cloud tens of kilometres out.
    // Extinguish it in the foreground haze before the sea occludes the layer.
    float lowerAir = 1-smoothstep(bottom*.55,bottom+thickness,height);
    float cover = exp2(-max(0,path.x-480)*lerp(.000072,.00023,local)*lowerAir);
    // At grazing angles a low bank may be dozens of kilometres away
    // even when both the eye and the cloud occupy the same altitude shell.
    float horizontal = 1-smoothstep(0,.13,abs(rayY));
    cover *= 1-.73*horizontal*(1-smoothstep(2200,7500,height))*(1-.64*local);
    if (cover<.003) return sky;
    if (fadeToSheet>=1) return lerp(sky,farSky,cover);

    float3 warp = float3(1.45,.64,-.88)*_AirMass.z;
    float3 shift = BankShift(world);
    float3 reference = origin+weather.xyz;
    float3 sunRay = RotateBand(sun)*.046;
    float phase = pow(saturate(.5+.5*dot(direction,sun)),11);
    float shade = smoothstep(bottom*.66,bottom+thickness+530,height);
    float fair = (1-smoothstep(.12,.76,_CloudLayer.z))*smoothstep(.05,.45,_LocalSun.x)*
                 _LocalSun.z*(1-.86*_LocalSun.w)*(1-_Flight)*(1-.93*shade);
    float trans = 1;
    float3 scatter = 0;
    // Spend the grazing ray budget on the nearer billows. Stratify each
    // 2x2 pixel quad across a full integration interval: a partial jitter
    // leaves regular bands visible on the sides of descending cloud towers.
    float spacing = smoothstep(1300,14000,path.y);
    float steps = lerp(18,46,spacing);
    float bend = .69*spacing;
    float3 seed = frac(floor(pixel.xyx*.5)*.1031);
    seed += dot(seed,seed.yzx+33.33);
    float offset = frac((seed.x+seed.y)*seed.z+dot(floor(pixel),float2(.5,.25)));
    float segment = 0;
    float radius = Radius+height;
    [loop]
    for (int i=0;i<steps;i++)
    {
        float t = min(1,(i+1)/steps);
        float end = path.y*t*(1-bend*(1-t));
        float sigma = end-segment;
        float phaseOffset = lerp(.5,offset,smoothstep(85,215,sigma));
        float distanceAlong = path.x+segment+sigma*phaseOffset;
        segment = end;
        float radial = distanceAlong*(distanceAlong+2*radius*rayY);
        float y = height+radial/(sqrt(max(0,radius*radius+radial))+radius);
        float storm = lerp(_CloudLayer.z,front.w,smoothstep(1200,12000,distanceAlong));
        float z = (y-fairBase+845*storm)/(860+depth*storm);
        if (z<=0 || z>=1) continue;
        float3 samplePoint = reference+direction*distanceAlong;
        float3 vertical = (samplePoint-weather.xyz+float3(0,Radius,0))/(Radius+y);
        float mip = clamp(log2(max(1,sigma/152)),0,2.30);
        float3 p = RotateBand(samplePoint);
        float4 broad = CloudNoise(p/59800,0);
        float3 uv = p/14800 + .21*(broad.arg-.5);
        float4 shape = CloudNoise(uv,mip*.47);
        // Keep the lifting base over the wet ground track, then let
        // turbulent air roll the crown over its edges at higher levels.
        float3 curl = (shape.gar-.50)*1020*smoothstep(.25,.84,z);
        float coverage = BankCover(samplePoint-vertical*y+curl,storm,shift,sigma);
        if (coverage<.015) continue;
        float core = smoothstep(.37,.94,coverage);
        float3 fine = RotateBand(p+warp)/3590 + .15*(shape.arg-.5);
        float4 billow = CloudNoise(fine,mip);
        float body = .30*shape.r+.17*shape.g+.30*broad.a+.15*billow.g+.08*billow.r;
        float crown = saturate(.09+.31*core+.38*shape.r+.24*billow.g+.30*broad.g);
        float floor = clamp(.21*(billow.a-.30)+.18*(broad.g-.5),.003,.14);
        float envelope = smoothstep(floor,floor+.12,z)*(1-smoothstep(crown*.66,crown,z));
        float density = body-.511+.11*(storm-.50)+.21*(envelope-.80)+.072*(coverage-.5);
        if (density<-.085 && core==0) continue;

        float4 wisps = CloudNoise(RotateBand(fine)*4.16-.001*warp,mip);
        density += .168*(wisps.r-.51)+.112*(.23-wisps.b)+.07*(.25-billow.b);
        // The solid moisture core feeds rain. Erosion can scallop a bank's
        // edge, but must never cut a clear shaft over a falling shower.
        density = max(.33*core*(1-smoothstep(.38,.74,z)),saturate(density*6.4)*smoothstep(.015,.78,coverage))*envelope;
        if (density<.003) continue;
        float4 lit = CloudNoise(uv+sunRay,mip*.47);
        float4 closeLight = CloudNoise(fine+RotateBand(sunRay)*2.37,mip);
        float shadow = max(0,lit.r*.73+lit.g*.27-.38+.13*storm);
        float edge = smoothstep(.32,.71,.58*closeLight.g+.42*closeLight.r);
        float overburden = saturate((crown-z)/max(.24,solarAltitude));
        float occlusion = (.18+2.6*shadow+1.36*edge+.85*density)*(.49+1.19*overburden);
        float exposure = exp2(-occlusion);
        float3 source = ambient*(.55+.64*z) +
            sunlight*(exposure*(.51+.80*z+phase*.71)+.047*z);
        // With the star below the horizon, dense cores occlude diffuse
        // skylight while optically thin rims still scatter it.
        float skylight = (.26+.76*z)*(2.28-1.19*density-.68*smoothstep(.35,.62,body));
        source = lerp(night*skylight,source*(.29+.71*shade),illumination);
        source = lerp(source,source*float3(1.85,1.75,1.65)+float3(.25,.268,.284),fair);
        source += min(1,_SheetFlash)*float3(.11,.16,.22)*(.55+billow.a);
        // Aerosols wash out far banks before the cloud layer meets the limb.
        float haze = 1-exp2(-max(0,distanceAlong-5200)*.000041);
        source = lerp(source,sky,haze*lowerAir);
        float fade = exp2(-sigma*density*.0055);
        scatter += trans*(1-fade)*source;
        trans *= fade;
        if (trans<.037) break;
    }
    return lerp(sky,lerp(sky*trans+scatter,farSky,fadeToSheet),cover);
}

#endif
