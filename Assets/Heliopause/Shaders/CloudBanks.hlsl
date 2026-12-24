#ifndef HELIOPAUSE_CLOUD_BANKS
#define HELIOPAUSE_CLOUD_BANKS
// Match Squall.Sample at the ground track. The same pressure belts
// drive the local forecast, the ray march and the far-world disc.
float4 _GyreA, _GyreB;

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
    cell = lerp(cell,.5,smoothstep(710,5800,footprint));
    band = lerp(band,.5,smoothstep(15000,90000,footprint));
    float moisture = .52*pressure+.29*band+.19*cell+.24*humidity;
    return float4(cell,band,pressure,smoothstep(.51,.86,moisture+spiral.w));
}

// Match Squall.BankCover, including rotation before scaling. The weather
// field follows the spherical ground track through the entire cloud depth.
float BankCover(float3 layer, float storm)
{
    float3 p = RotateBand(layer);
    float mass = .65*Field(p*.00066) + .35*Field(RotateBand(p)*.00185);
    return smoothstep(.36,.66,mass+.46*(storm-.5));
}

float CloudCoverage(float3 surfacePoint, float world)
{
    float4 weather = WeatherDomain(world);
    float3 layer = surfacePoint+weather.xyz;
    float3 normal = surfacePoint/Radius+float3(0,1,0);
    float4 front = Front(layer,weather.w,Circulation(normal,layer,world),0);
    return BankCover(layer,front.w);
}

TEXTURE3D(_CloudTexture); SAMPLER(sampler_CloudTexture);

float4 CloudNoise(float3 p, float mip)
{
    return SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,p,mip);
}

// A pressure front organizes broad cloud streets. Short-lived billows
// advect across them, with fine rivulets in the drier upper air.
float2 CloudSheet(float3 layer, float4 front, float humidity, float footprint,
                  float3 normal, float3 sun)
{
    float mip = log2(max(1,footprint/2400));
    float3 p = RotateBand(layer);
    float4 bank = CloudNoise(p/480000 + .029*front.yzz,mip);
    float3 eddy = .13*(bank.arg-.5);
    float3 uv = RotateBand(p)/114000;
    uv.y *= .52+.48*humidity;
    float4 swell = CloudNoise(uv+eddy,mip);
    float3 drift = _AirMass.z*float3(.6,.32,-.85);
    float3 q = RotateBand(p+drift)/24500 + .22*(swell.gar-.5);
    float cellMip = log2(max(1,footprint/460));
    float fineMip = log2(max(1,footprint/122));
    float4 cells = CloudNoise(q,cellMip);
    float3 curl = RotateBand(q)*4.77+.085*cells.gar;
    float4 whorls = CloudNoise(curl,fineMip);
    float body = .34*bank.r+.21*swell.r+.11*swell.g+.12*cells.r+.09*cells.g+.13*whorls.r;
    float cover = smoothstep(.403,.691,body+.36*(front.w-.47)+.136*(front.x-.5)+.087*(whorls.g-.5));
    // Keep rain over its surface catchment as the volume thins to a
    // distant layer. Above that, broad pressure fronts replace small cells.
    if (footprint < 660)
        cover = lerp(BankCover(layer,front.w),cover,smoothstep(70,660,footprint));

    // Probe the sun-facing slope at two depths in the advected volume.
    // The same cells light their windward rims and occlude their lee sides.
    float3 tangent = sun-normal*dot(sun,normal);
    float3 toward = RotateBand(RotateBand(tangent));
    float4 upper = CloudNoise(q+toward*.046,cellMip);
    float4 tuft = CloudNoise(curl+RotateBand(toward)*.061,fineMip);
    float slope = (cells.g-upper.g)*1.18 + (cells.r-upper.r)*1.94
                 +(whorls.g-tuft.g)*.77 + (whorls.r-tuft.r)*.81;
    float textureWeight = 1-smoothstep(370,3100,footprint);
    float crest = .55*cells.g+.33*whorls.g+.12*whorls.r;
    float light = .84+.20*(swell.a-.5)+textureWeight*(.46*(crest-.5)+.48*clamp(slope,-1,1));
    cover = saturate(cover+textureWeight*cover*(1-cover)*(1.6*(crest-.49)-.27*whorls.b));
    return float2(max(.24,light),cover);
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
    float direct = .19+.95*sqrt(saturate(solarY))+.34*forward*(1-cloud.y);
    float3 diffuse = ambient*(.58+.46*cloud.x);
    float3 lit = lerp(float3(.005,.009,.019)*cloud.x,diffuse+sunlight*direct*cloud.x,light);
    return lerp(sky,lit,cloud.y*.96);
}

float3 OrbitClouds(float3 globe, float3 n, float3 p, float3 direction, float world, float footprint)
{
    float4 weather = WeatherDomain(world);
    float3 layer = p + weather.xyz;
    float4 front = Front(layer,weather.w,Circulation(n,layer,world),footprint);
    float2 cloud = CloudSheet(layer,front,weather.w,footprint,n,SolarDirection(world));
    return CloudTops(globe,cloud,n,direction,world);
}
// Clip the view ray against both boundaries of a finite spherical
// cloud volume. This also handles looking out from inside a cloud.
float2 LayerPath(float rayY, float height, float bottom, float top, float ground)
{
    float b = rayY*(Radius+height);
    float outer = b*b-(height-top)*(2*Radius+height+top);
    if (outer<0) return 0;
    float finish = sqrt(outer)-b;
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
    float4 front = Front(layer,weather.w,Circulation(normal,layer,world),path.x/max(1,_ScreenParams.y));
    float3 sun = SolarDirection(world);
    float solarAltitude = dot(normal,sun);
    float illumination = smoothstep(-.18,.13,solarAltitude)*saturate(Insolation(normal,world));
    float3 night = float3(.005,.009,.019);
    float dust = Aerosol(world);
    float3 sunlight = lerp(float3(.97,.99,1),float3(1,.853,.679),dust)*SolarTint(solarAltitude,dust);
    float3 ambient = lerp(float3(.049,.078,.116),float3(.124,.093,.074),dust);

    float storm = lerp(_CloudLayer.z,front.w,smoothstep(1200,12000,path.x));
    float bottom = fairBase-845*storm;
    float thickness = 860+depth*storm;
    path = LayerPath(rayY,height,bottom,bottom+thickness,ground);
    if (path.y<=.01) return sky;
    float fadeToSheet = smoothstep(19000,67000,path.x);
    float3 farSky = sky;
    if (fadeToSheet>0)
    {
        // Evaluate the illuminated crown closer to the observer than the
        // ground track. Clamp the displacement on long, nearly tangent rays.
        float slant = saturate(-dot(normal,direction));
        float3 crown = layer-(direction+normal*slant)*min(path.y*.24,3400);
        float footprint = path.x/max(1,_ScreenParams.y)*rsqrt(max(.18,slant));
        float2 cloud = CloudSheet(crown,front,weather.w,footprint,normal,sun);
        farSky = CloudTops(sky,cloud,normal,direction,world);
    }

    // A grazing ray can reach the first cloud tens of kilometres out.
    // Extinguish it in the foreground haze before the sea occludes the layer.
    float lowerAir = 1-smoothstep(bottom*.55,bottom+thickness,height);
    float cover = exp2(-max(0,path.x-480)*lerp(.000072,.00023,storm)*lowerAir);
    // At grazing angles a low bank may be dozens of kilometres away
    // even when both the eye and the cloud occupy the same altitude shell.
    float horizontal = 1-smoothstep(0,.13,abs(rayY));
    cover *= 1-.73*horizontal*(1-smoothstep(2200,7500,height))*(1-.64*storm);
    if (cover<.003) return sky;
    if (fadeToSheet>=1) return lerp(sky,farSky,cover);

    float3 warp = float3(1.45,.64,-.88)*_AirMass.z;
    float3 reference = origin+weather.xyz;
    float3 sunRay = RotateBand(sun)*.046;
    float phase = pow(saturate(.5+.5*dot(direction,sun)),11);
    float shade = smoothstep(bottom*.66,bottom+thickness+530,height);
    float trans = 1;
    float3 scatter = 0;
    // Long grazing paths need finer spacing. Dither the sample centres in
    // screen space to break visible contour lines without temporal flicker.
    float spacing = smoothstep(1300,14000,path.y);
    float steps = lerp(18,46,spacing);
    float3 seed = frac(pixel.xyx*.1031);
    seed += dot(seed,seed.yzx+33.33);
    float offset = frac((seed.x+seed.y)*seed.z);
    float phaseOffset = lerp(.5,offset,spacing*.62);
    float stepSize = path.y/steps;
    float mip = clamp(log2(max(1,stepSize/152)),0,2.30);
    float radius = Radius+height;
    [loop]
    for (int i=0;i<steps;i++)
    {
        float sigma = min(stepSize, path.y-i*stepSize);
        float distanceAlong = path.x+i*stepSize+sigma*phaseOffset;
        float radial = distanceAlong*(distanceAlong+2*radius*rayY);
        float y = height+radial/(sqrt(max(0,radius*radius+radial))+radius);
        float z = (y-bottom)/thickness;
        if (z<=0 || z>=1) continue;
        float3 samplePoint = reference+direction*distanceAlong;
        float3 vertical = (samplePoint-weather.xyz+float3(0,Radius,0))/(Radius+y);
        float3 p = RotateBand(samplePoint);
        float4 broad = CloudNoise(p/59800,0);
        float3 uv = p/14800 + .21*(broad.arg-.5);
        float4 shape = CloudNoise(uv,mip*.47);
        // Keep the lifting base over the wet ground track, then let
        // turbulent air roll the crown over its edges at higher levels.
        float3 curl = (shape.gar-.50)*1310*smoothstep(.25,.84,z);
        float coverage = BankCover(samplePoint-vertical*y+curl,storm);
        if (coverage<.015) continue;
        float core = smoothstep(.37,.94,coverage);
        float3 fine = RotateBand(p+warp)/3590 + .15*(shape.arg-.5);
        float4 billow = CloudNoise(fine,mip);
        float body = .30*shape.r+.17*shape.g+.30*broad.a+.15*billow.g+.08*billow.r;
        float crown = max(.40+.19*core,saturate(.06+.62*shape.r+.30*billow.g+.51*broad.g));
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
        float occlusion = (.14+2.6*shadow+1.44*edge+.89*density)*(1.54-z);
        float exposure = exp2(-occlusion);
        float3 source = ambient*(.55+.64*z) +
            sunlight*(exposure*(.51+.80*z+phase*.71)+.047*z);
        // With the star below the horizon, dense cores occlude diffuse
        // skylight while optically thin rims still scatter it.
        float skylight = (.26+.76*z)*(2.28-1.19*density-.68*smoothstep(.35,.62,body));
        source = lerp(night*skylight,source*(.29+.71*shade),illumination);
        float fair = (1-smoothstep(.12,.76,_CloudLayer.z))*smoothstep(.05,.45,_LocalSun.x)*
                     _LocalSun.z*(1-.86*_LocalSun.w)*(1-_Flight);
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
