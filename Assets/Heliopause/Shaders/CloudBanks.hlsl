#ifndef HELIOPAUSE_CLOUD_BANKS
#define HELIOPAUSE_CLOUD_BANKS
#include "Synoptic.hlsl"
// Match Squall.Sample at the ground track. The same pressure belts
// drive the local forecast, the ray march and the far-world disc.
float4 _Gyre[WORLDS];
float4 _Bank[WORLDS];
float3 BankShift(float world) { return _Bank[(int)world].xyz; }

float4 Circulation(float3 normal, float3 layer, float world)
{
    float4 pole = _Gyre[(int)world], low = Lows(normal,layer,world);
    low.xyz *= Radius;
    float3 plane = normal-pole.xyz*dot(normal,pole.xyz);
    // Field is in [0,1], so the tightest possible shear scales the
    // radius by .84. Outside that envelope twist and eyewall are zero.
    float distanceToPole = length(plane)/max(.001,pole.w);
    [branch] if (distanceToPole*.84>=1) return low;
    float shear = Field(layer*.0000052)-.5;
    float radius = distanceToPole*(1+.32*shear);
    float spin = 1-smoothstep(0,1,radius);
    float twist = 4.35*spin*spin;
    float3 shift = plane*(cos(twist)-1)+cross(pole.xyz,plane)*sin(twist);
    float eyewall = .31*(1-smoothstep(.08,.36,radius))-.74*(1-smoothstep(.012,.052,radius));
    return float4(shift*Radius,eyewall)+low;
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

float4 Front(float3 p, float humidity, float4 spiral, float footprint, Cyclone cyclone, float world)
{
    float3 sector = RotateBand(p+spiral.xyz);
    float pressure = Field(sector*float3(.0000014,.0000042,.0000018)+float3(2,0,0));
    float band = Field(RotateBand(sector)*.000011+pressure*1.62);
    float cell = .5;
    // Integrate unresolved cells at the mean of the field. Leaving the
    // 4.5 km noise unfiltered on a distant disc flashes like static.
    [branch] if (footprint<3600)
        cell = lerp(Field(p*.00022+band*.81),.5,smoothstep(900,3600,footprint));
    band = lerp(band,.5,smoothstep(15000,90000,footprint));
    float moisture = .52*pressure+.29*band+.19*cell+.24*humidity;
    float abroad = Abroad(p-WeatherDomain(world).xyz);
    [branch] if (abroad>0) moisture += abroad*Weave(p+spiral.xyz,band,world,footprint);
    float storm = smoothstep(.51,.86,moisture+spiral.w);
    storm = lerp(max(storm,cyclone.band),.025,cyclone.eye);
    return float4(max(moisture+spiral.w,cyclone.band),band,pressure,lerp(storm,_TestFront.x,cyclone.test));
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

// Mean cover of heaps too small to tell apart. Weather gathers in bands along the
// wind and in swirls, thick here and thin there: few heaps are as even as their
// mean. The map of the march is resolved to every band. A pixel that spans
// more metres than a band is wide takes the mean of it.
float MeanCover(float3 normal, float3 layer, float storm, Cyclone cyclone, float world, float see)
{
    float mean = smoothstep(.17,.85,.5+.46*(storm-.5));
    mean = (1-cyclone.eye)*max(mean,.98*smoothstep(.16,.71,cyclone.band));
    float3 wind = _Trade[(int)world].xyz, drawn = layer+(Field(layer/310000)-.5)*160000*cross(normal,wind);
    drawn -= wind*(dot(drawn,wind)*.72);
    float4 f = .5, seen = 1-smoothstep(float4(24000,8200,3300,1340),float4(83000,29000,11500,4700),see);
    [branch] if (seen.x>0) f.x = Field(drawn/118000);
    [branch] if (seen.y>0) f.y = Field(drawn/41000+7);
    [branch] if (seen.z>0) f.z = Field(RotateBand(drawn)/16500);
    [branch] if (seen.w>0) f.w = Field(drawn/6700+3);
    float streak = .62+dot((f-.5)*seen,float4(.42,.27,.19,.12));
    mean = lerp(smoothstep(.62-.52*mean,1.06-.52*mean,streak),mean,max(cyclone.reach,smoothstep(.75,1,mean)));
    return lerp(mean,clamp(mean,_TestFront.y,_TestFront.z),cyclone.test);
}

// Not all of a wet front is storm. Towers stand in clusters some tens of
// kilometres apart, and always where a cyclone or a test front drives them. The
// greatest of them are drawn one by one, see CloudStorm.
float Clusters(float3 layer, float storm, float texel, Cyclone cyclone, float world)
{
    float cluster = .50*Field(RotateBand(layer)/34000)+.30*Field(layer/14500)+.20*(texel<5000 ? Field(RotateBand(layer)/6100) : .5);
    return max(.58*smoothstep(.56,.70,cluster)*(1-cyclone.test),cyclone.band)*smoothstep(.38,.66,storm);
}

TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);

#include "CloudRay.hlsl"
#include "FarClouds.hlsl"
#endif
