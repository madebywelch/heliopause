#ifndef HELIOPAUSE_CLOUD_BANKS
#define HELIOPAUSE_CLOUD_BANKS
// Match Squall.Sample at the ground track. The same pressure belts
// drive the local forecast, the ray march and the far-world disc.
float4 _Gyre[4];
float4 _Bank[4];
float3 BankShift(float world) { return _Bank[(int)world].xyz; }

float4 Circulation(float3 normal, float3 layer, float world)
{
    float4 pole = _Gyre[(int)world];
    float3 plane = normal-pole.xyz*dot(normal,pole.xyz);
    // Field is in [0,1], so the tightest possible shear scales the
    // radius by .84. Outside that envelope twist and eyewall are zero.
    float distanceToPole = length(plane)/max(.001,pole.w);
    [branch] if (distanceToPole*.84>=1) return 0;
    float shear = Field(layer*.0000052)-.5;
    float radius = distanceToPole*(1+.32*shear);
    float spin = 1-smoothstep(0,1,radius);
    float twist = 4.35*spin*spin;
    float3 shift = plane*(cos(twist)-1)+cross(pole.xyz,plane)*sin(twist);
    float eyewall = .31*(1-smoothstep(.08,.36,radius))-.74*(1-smoothstep(.012,.052,radius));
    return float4(shift*Radius,eyewall);
}

// The eye, wall and bands use OchreStorms' moving spherical tracks.
// Keep the texture domain in the rotating air rather than painting arcs on
// the globe. Both the lit hemisphere and the distant disc see this field.
float4 _Cyclone[6], _CycloneWind[6];
float4 _TestSite, _TestFront;

struct Cyclone
{
    float band, eye, wall, reach, angle, radius, test;
    float3 curl;
};

Cyclone StormTrack(float3 normal, float world)
{
    Cyclone c = (Cyclone)0;
    // Match WeatherDebug.Blend at the surface, including the feathered edge.
    [branch] if (_TestSite.w==world+1)
        c.test=1-smoothstep(5000,16000,length((normal-float3(0,1,0))*Radius-_TestSite.xyz));
    [branch] if (world!=1) return c;
    [loop] for (int i=0;i<6;i++)
    {
        float4 track = _Cyclone[i];
        float3 d = normal-track.xyz;
        if (dot(d,d)*Radius*Radius>=track.w*track.w) continue;
        float4 wind = _CycloneWind[i];
        float3 north = normalize(float3(0,-track.z,track.y));
        float3 east = cross(track.xyz,north);
        float r = length(d)*Radius/track.w;
        float t = r/max(.001,wind.w);
        float a = atan2(dot(d,north),dot(d,east)+1e-10);
        float twist = 4.25*log(1+6*r)-wind.y;
        float u = wind.x*a+twist;
        c.angle = u;
        c.radius = r;
        float arm = smoothstep(-.32,.88,sin(3*u+.56*sin(a+wind.y))+.25*sin(5*u-wind.y));
        c.eye = 1-smoothstep(.52,.98,t);
        c.wall = smoothstep(.58,1,t)*(1-smoothstep(1.20,2.25,t));
        c.reach = 1-smoothstep(.57,1,r);
        c.band = saturate(wind.z*(c.reach*(1-c.eye)*(.24+.74*arm)+.82*c.wall));
        float sn,cs;
        sincos(wind.x*twist,sn,cs);
        float3 radial = d-track.xyz*dot(d,track.xyz);
        c.curl = Radius*(radial*(cs-1)-cross(track.xyz,radial)*sn);
        break;
    }
    return c;
}

float4 Front(float3 p, float humidity, float4 spiral, float footprint, Cyclone cyclone)
{
    float3 sector = RotateBand(p+spiral.xyz);
    float pressure = Field(sector*float3(.0000014,.0000042,.0000018)+float3(2,0,0));
    float band = Field(RotateBand(sector)*.000011+pressure*1.62);
    float cell = .5;
    // Integrate unresolved cells at the mean of the field. Leaving the
    // 4.5 km noise unfiltered on a distant disc flashes like static.
    [branch] if (footprint<1800)
        cell = lerp(Field(p*.00022+band*.81),.5,.91*smoothstep(25,180,footprint)+.09*smoothstep(220,1800,footprint));
    band = lerp(band,.5,smoothstep(15000,90000,footprint));
    float moisture = .52*pressure+.29*band+.19*cell+.24*humidity;
    float storm = smoothstep(.51,.86,moisture+spiral.w);
    storm = lerp(max(storm,cyclone.band),.025,cyclone.eye);
    return float4(cell,band,pressure,lerp(storm,_TestFront.x,cyclone.test));
}

// Match Squall.BankCover, including rotation before scaling. The weather
// field follows the spherical ground track through the entire cloud depth.
float BankCover(float3 layer, float storm, float3 shift, float filterWidth, Cyclone cyclone)
{
    float3 p = RotateBand(layer);
    // A long ray segment can span a whole 540 m cell. Integrate the
    // unresolved detail toward its mean, keeping the rain column exact.
    float detail = .5;
    [branch] if (filterWidth<570)
        detail = lerp(Field(RotateBand(p)*.00185+shift),.5,smoothstep(165,570,filterWidth));
    float mass = .65*Field(p*.00066) + .35*detail;
    float cover = smoothstep(.36,.66,mass+.46*(storm-.5));
    cover=(1-cyclone.eye)*max(cover,.98*smoothstep(.16,.71,cyclone.band));
    return lerp(cover,clamp(cover,_TestFront.y,_TestFront.z),cyclone.test);
}

TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);

float4 CloudNoise(float3 p, float mip)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,p,mip);
}

// At orbital range a pixel can still resolve a shower, but what is seen
// through the whole column is the parent front. Warp its broad lobes with
// the same pressure gradients that organize the low cloud streets.
float4 CloudDeck(float3 layer, float4 front, float footprint, Cyclone cyclone)
{
    float3 p = RotateBand(layer);
    float4 bank = CloudNoise(p/685000+.14*front.yzz,log2(max(1,footprint/15500)));
    float3 uv = RotateBand(p)/156000;
    uv.y *= .68;
    float4 swell = CloudNoise(uv+.31*(bank.arg-.5),log2(max(1,footprint/3800)));
    float fold = .84*(bank.r-.5)+.51*(bank.a-.5)+.72*(swell.r-.5)+.21*(swell.g-.54);
    float wet = front.w + fold*(.36+.64*front.w);
    float deck = smoothstep(.38,1.04,wet);
    if (cyclone.reach>0)
    {
        float3 stream = RotateBand(layer+cyclone.curl);
        float4 eddy = CloudNoise(stream/166000+.21*(swell.arg-.5),log2(max(1,footprint/2140)));
        // Rain follows the pressure field below. Shear fans the upper
        // cloud out into streamers and breaks the regular edges of each arm.
        float4 cell = CloudNoise(p/385000+.21*(swell.arg-.5),log2(max(1,footprint/7200)));
        float shear = 2.74*(cell.a-.5)+1.4*(cell.g-.5)+.73*(swell.g-.5);
        float angle = cyclone.angle+shear;
        float plume = .27*sin(3*angle)+.19*sin(angle-.6)+.54*sin(2*angle-.8);
        float convective = .65*(eddy.g-.52)+1.12*(cell.r-.5)+1.26*(swell.g-.54);
        float core = 1-smoothstep(.12,.52,cyclone.radius);
        float vapour = .38*cyclone.band+.61*core+.46*plume+convective;
        float spiral = smoothstep(-.08,.89,vapour);
        float cirrus = lerp(deck*.41,1,spiral);
        deck = lerp(deck,cirrus,cyclone.reach);
        deck = max(deck,(.91+.09*eddy.g)*cyclone.wall)*(1-cyclone.eye);
        swell = lerp(swell,eddy,cyclone.reach*.45);
    }
    return float4(swell.gar,deck);
}

// Two levels of billows shape the sunlit crowns. Keep their erosion
// inside existing banks so fine noise cannot seed isolated white dots.
float2 CloudSheet(float3 layer, float4 front, float footprint, float3 normal, float3 sun, Cyclone cyclone)
{
    float4 deck = CloudDeck(layer,front,footprint,cyclone);
    if (deck.w<.001) return 0;
    float3 drift = _AirMass.z*float3(.6,.32,-.85);
    float3 q = RotateBand(RotateBand(layer)+drift)/48200 + .17*(deck.xyz-.5);
    // Turbulence travels around the eye. Fade contributions, never
    // coordinates, so the outskirts of the vortex cannot stretch.
    float3 spun = RotateBand(RotateBand(cyclone.curl))/48200;
    float mip = log2(max(1,footprint/1030));
    float fineMip = log2(max(1,footprint/280));
    float4 cells = CloudNoise(q,mip);
    if (cyclone.reach>0)
        cells = lerp(cells,CloudNoise(q+spun,mip+.6),.34*cyclone.reach);
    float3 curl = RotateBand(q)*3.62+.16*(cells.gar-.5);
    float4 tufts = CloudNoise(curl,fineMip);
    float mound = .62*cells.r+.38*cells.g;
    float crown = .52*tufts.r+.48*tufts.g;
    float erosion = .41*(mound-.53)+.27*(crown-.53)+.13*(.21-tufts.b);
    float cover = deck.w*(.93+erosion*(2.4-1.4*deck.w+.77*cyclone.reach));

    // Measure relief along the tangent component of sunlight. A sunward
    // neighbour taller than this point casts shade into the lower layer.
    float3 tangent = sun-normal*dot(sun,normal);
    float3 toward = RotateBand(RotateBand(tangent));
    float4 lee = CloudNoise(q+toward*.082,mip);
    float4 upper = CloudNoise(curl+RotateBand(toward)*.084,fineMip);
    if (cyclone.reach>0)
        lee = lerp(lee,CloudNoise(q+spun+toward*.14,mip+.6),.34*cyclone.reach);
    float slope = (mound-dot(lee.rg,float2(.62,.38)))*1.65
                + (crown-dot(upper.rg,float2(.52,.48)))*1.18;
    float relief = .76*(mound-.51)+.40*(crown-.52)+.46*clamp(slope,-1,1);
    float light = .60+.15*(deck.x-.5)+relief;
    light += .12*cyclone.wall+.06*cyclone.band-.27*cyclone.eye
           + cyclone.reach*(.53*relief+.12*(deck.w-.5));
    return float2(clamp(light,.20,1.09),saturate(cover));
}

// Use the same radiance for the planetary disc and the resolved orbital
// cloud shell. Sunlit towers sit above the cooler light within each bank.
// Returns their light and the share of the view they cover.
float4 CloudTops(float2 cloud, float3 normal, float3 direction, float world, float reach, float exposure)
{
    [branch] if (cloud.y<=0) return 0;
    float3 sun = SolarDirection(world);
    float solarY = dot(normal,sun);
    float light = smoothstep(-.13,.104,solarY)*saturate(Insolation(normal,world));
    float dust = Aerosol(world);
    float3 sunlight = lerp(float3(1,.925,.835),float3(1,.804,.60),dust)*SolarTint(solarY,dust);
    // The tallest convective towers protrude through the mineral haze.
    sunlight = lerp(sunlight,float3(1.14,1.11,1.04)*SolarTint(solarY,dust),reach);
    float3 ambient = lerp(float3(.049,.078,.116),float3(.124,.093,.074),dust);
    ambient = lerp(ambient,float3(.049,.075,.108),reach);
    float forward = pow(saturate(dot(direction,sun)),9);
    float direct = .15+.84*sqrt(saturate(solarY))+.26*forward*(1-cloud.y);
    float3 diffuse = ambient*(.65+.57*cloud.x);
    float3 lit = lerp(float3(.005,.009,.019)*cloud.x,diffuse+sunlight*direct*cloud.x,light);
    return float4(lit*exposure,cloud.y*.96);
}

float3 OrbitClouds(float3 globe, float3 n, float3 p, float3 direction, float world, float footprint)
{
    float4 weather = WeatherDomain(world);
    float3 layer = p + weather.xyz;
    Cyclone cyclone = StormTrack(n,world);
    float4 front = Front(layer,weather.w,Circulation(n,layer,world),footprint,cyclone);
    float2 cloud = CloudSheet(layer,front,footprint,n,SolarDirection(world),cyclone);
    float4 tops = CloudTops(cloud,n,direction,world,cyclone.reach,1);
    return lerp(globe,tops.rgb,tops.a);
}
#ifndef HELIOPAUSE_ORBIT_ONLY
#include "CloudRay.hlsl"
#endif
#endif
