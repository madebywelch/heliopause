#ifndef HELIOPAUSE_SEA_OPTICS
#define HELIOPAUSE_SEA_OPTICS
#include "Strand.hlsl"

float4 _SeaWind; // Tangent surface wind and speed, independent of ship motion.

// The far grid undersamples short waves. Reconstruct the same SeaSurface
// harmonics per pixel, filtering the second harmonic at twice the frequency.
// This is optical only. The mesh, hull and wake keep the unfiltered height.
float3 FilteredSwell(float2 p, float pixel, float column)
{
    float3 wave = 0;
    [unroll] for (int i=0; i<10; ++i)
    {
        float4 w = _Swell[i];
        float s,c;
        sincos(dot(w.xy,p)+w.z,s,c);
        float a = exp2(-.18*pixel*pixel*dot(w.xy,w.xy));
        float b = a*a*a*a;
        wave += w.w*float3(s*a+.24*(s*s-.5)*b,w.xy*c*(a+.48*s*b));
    }
    return wave*sin(clamp(column,0,_SurfDomain.w)*_SurfDomain.y);
}

float3 SeaPackets(float2 p, float pixel, float depth,
                  float distanceToSea, float3 position)
{
    // A tangent spectrum can be extrapolated only a few wavelengths.
    // Beyond the wake its long, parallel trains refract through
    // two oblique current fields anchored to the spherical ocean.
    float offshore = smoothstep(28,97,distanceToSea);
    float3 flow = RotateBand(position-PlanetVector(_WindDrift.xyz)*.038);
    float4 packet = SAMPLE_TEXTURE3D_LOD(_CloudTexture,sampler_CloudTexture,
        flow/float3(720,1130,567),log2(max(1,pixel/12)));
    float4 current = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        flow/float3(1139,729,1417)+.39*packet.arg,log2(max(1,pixel/14)));
    float4 streak = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        RotateBand(flow)/float3(237,692,347)+.13*current.gar,log2(max(1,pixel/5)));
    float2 bend = 107*(packet.ra-.5)+17*(current.ar-.5)+3.1*(streak.ra-.5);
    // Blend wave energy, never sampling coordinates. Moving the
    // observer changes the detail level without dragging a crest.
    // A current can compress several crests into one sample, even when
    // the unbent grid is well resolved. Filter in the refracted coordinates.
    float2 refracted = p+bend;
    float projected = max(length(ddx(refracted)),length(ddy(refracted)));
    float3 wave = FilteredSwell(refracted,clamp(projected,pixel,6*pixel),depth);
    float energy = smoothstep(.32,.69,.38*packet.g+.37*current.g+.25*streak.r);
    float2 patchSlope = .25*(current.ra-.5)+.34*(streak.ar-.5);
    float unresolved = smoothstep(.76,5.9,pixel);
    float variance = lerp(.52,.89,unresolved);
    wave = lerp(wave,float3(.8*(energy-.46),patchSlope),variance);
    wave *= .53+.81*energy;
    [branch] if (offshore<1)
        wave = lerp(FilteredSwell(p,pixel,depth),wave,offshore);
    return wave;
}

struct SeaSkin
{
    float3 n;
    float2 ripple;
    float roughness;
    float rise;
    float breaking;
    float cells;
    float lace;
};

// An oblique slice through a 48-texel volume. Integer coefficients on the
// 4 km address ensure the phase closes at the floating-origin wrap in X and Z.
float4 WaterBand(float2 p, float2 axis, float2 vertical, float3 warp, float pixel)
{
    float3 uv = float3(dot(p,axis),dot(p,float2(-axis.y,axis.x)),dot(p,vertical))/4000;
    float texels = pixel*(48.0/4000)*sqrt(dot(axis,axis)+dot(vertical,vertical));
    return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,uv+warp,log2(max(1,texels)));
}

SeaSkin WaterFacet(float2 tangent, float3 wave, float pixel, float churn, float open)
{
    // The wind barely reaches a pond between its banks.
    float shelter = lerp(.30,1,saturate(sqrt(5*open)));
    float wind = saturate(_SeaWind.w/17)*shelter;
    float2 p = tangent+_WaveOffset.zw;
    float2 drift = _WindDrift.xz;
    float4 fold = WaterBand(p-.055*drift,float2(142,63),float2(31,-77),0,pixel);
    float4 chop = WaterBand(p-.033*drift,float2(471,-539),float2(221,59),
        .069*(fold.arg-.5),pixel);
    float4 fine = WaterBand(p-.017*drift,float2(1933,2709),float2(-843,637),
        .104*(chop.agr-.5),pixel);
    float4 froth = WaterBand(p-.022*drift,float2(8267,-3893),float2(1523,2054),
        .136*(fine.gar-.5),pixel);
    // Filter capillary slope into roughness as the pixel footprint grows.
    // The two channels describe slopes, never colour or emissive flecks.
    float2 micro = .117*(fold.ar-.5)+.188*(chop.ra-.5)+.152*(fine.ar-.5);
    float unresolved = smoothstep(.014,.28,pixel);
    float2 slope = wave.yz + micro*(.41*shelter+.75*wind+.56*churn);
    float crest = wave.x/max(.3,_Swell[0].w);
    float steep = length(wave.yz);
    float2 downwind = _SeaWind.xz/max(1,_SeaWind.w);
    float lip = steep-.44*dot(wave.yz,downwind);
    SeaSkin skin;
    skin.ripple = .54*(chop.ra-.5)+.24*(fine.ar-.5);
    skin.n = normalize(float3(-slope.x,1,-slope.y));
    // Transfer subpixel normal variance into the reflection lobe, so that
    // glints crossing a pixel boundary retain energy without flashing.
    float2 dx = ddx(slope), dy = ddy(slope);
    float variance = min(.065,.25*(dot(dx,dx)+dot(dy,dy)));
    float roughness = .18*shelter+.31*wind+.17*unresolved+.19*churn;
    skin.roughness = saturate(sqrt(roughness*roughness+variance));
    skin.rise = smoothstep(.15,2.08,crest+.35*steep);
    skin.breaking = smoothstep(1.70,2.39,crest+.92*lip+.36*wind+.43*(fold.g-.5))
                  * smoothstep(.065,.35,lip)*(.16+.84*wind);
    skin.cells = saturate(.49+.43*(fold.g-.5)+.69*(chop.g-.5)+.43*(fine.r-.5)+.47*(froth.g-.5));
    skin.lace = .22*chop.b+.35*fine.b+.43*froth.b;
    // Past a gale the wind combs the foam of broken crests into long streaks.
    // Averaging the pattern along the wind draws them without a turned grid,
    // which would swing about as the wind does.
    float gale = smoothstep(15,40,_SeaWind.w)*shelter;
    [branch] if (gale>.01)
    {
        float streak = 0;
        float2 aside = .07*float2(-downwind.y,downwind.x);
        for (int k=-3; k<=3; ++k)
        {
            float2 q = p-.022*drift+downwind*(.45*k);
            streak += WaterBand(q+aside,float2(1933,-1747),float2(-843,637),0,pixel).g
                     -WaterBand(q-aside,float2(1933,-1747),float2(-843,637),0,pixel).g;
        }
        float comb = smoothstep(.022,.075,streak/7);
        skin.breaking = max(skin.breaking,gale*comb*smoothstep(.34,.62,.6*fold.g+.4*chop.g)*(.34+.42*skin.cells));
        skin.breaking = max(skin.breaking,gale*smoothstep(1.05,1.9,crest+.6*lip)*.8);
    }
    return skin;
}

// Set once a cube of the live sky, clouds and all, stands ready.
float _SkyCube;

// Near is one within a few strides. There a ray that a steep little face sends
// down meets the next face, which is as bright, so nothing goes black.
float3 WaterSky(SeaSkin skin, float3 reflected, float3 illumination, float near)
{
    float3 horizon = illumination*float3(.021,.051,.082);
    float3 sky;
    [branch] if (_SkyCube>0)
    {
        // The cube is drawn in the frame of the ship. Waves too small to see
        // spread the reflection over it.
        float3 ray = normalize(float3(reflected.x,max(.02,reflected.y),reflected.z)), q = -_FlightRotation.xyz;
        ray += 2*cross(q,cross(q,ray)+_FlightRotation.w*ray);
        sky = SAMPLE_TEXTURECUBE_LOD(_GlossyEnvironmentCubeMap,sampler_GlossyEnvironmentCubeMap,ray,skin.roughness*4.5).rgb;
    }
    else sky = MarineSky(reflected,skin.roughness);
    // Cool the reflected band towards violet in both the live cube and the fallback.
    float rose = RoseDusk(dot(PlanetVector(reflected),_SunObserver.xyz));
    sky *= lerp(float3(1,1,1),float3(.68,.73,1),rose*(1-smoothstep(.08,.42,reflected.y)));
    return lerp(lerp(horizon,sky,.6*near),sky,smoothstep(-.18,.25,reflected.y));
}

// What the water itself sends to the eye, and the share of the light from
// behind it that still gets through.
struct WaterLook { float3 light, through; };

WaterLook WaterRadiance(SeaSkin skin, float3 v, float3 sun, float3 incident,
                        float3 ambient, float3 minerals, float3 sky, float3 clear, Lather foam, float3 lamps)
{
    WaterLook look;
    float light = saturate(dot(skin.n,sun));
    float3 deep = lerp(float3(.006,.027,.045),float3(.004,.058,.042),Biome(_WorldVariant));
    float3 scatter = lerp(float3(.023,.126,.154),float3(.026,.176,.117),Biome(_WorldVariant));
    float rim = pow(saturate(dot(-v,sun)),3);
    float3 water = deep*(.68+.68*light)+scatter*(skin.rise*(.13+.50*rim+.17*light)+.16);

    // Facets below pixel scale broaden the solar reflection without
    // increasing its integrated energy. Mask self-shadowed grazing facets.
    float grazing = 1-saturate(dot(skin.n,v));
    float fresnel = .021+.979*pow(grazing,5)*(1-.57*skin.roughness);
    // Sunlight that enters the water comes back out in its own colour.
    float3 body = (water*ambient+scatter*(incident*(.12*light)+.20*lamps))*minerals;
    look.light = lerp(body*(1-clear),sky,fresnel);
    float alignment = saturate(dot(reflect(-v,skin.n),sun));
    float width = .003+.062*skin.roughness*skin.roughness;
    float glint = width/(width+1-alignment);
    look.light += incident*light*glint*glint*(.0028/width)*(.69+fresnel);
    look.light = lerp(look.light,FoamLight(ambient+_SheetFlash,incident*(.25+.75*light),foam)+LampFoam(lamps,foam),foam.cover);
    look.through = clear*(1-fresnel)*(1-foam.cover);
    return look;
}

// Crests that fall over in the open and the wash of a hull. The cell texture
// only opens holes in existing foam.
Lather Whitecap(SeaSkin skin, float aeration)
{
    float foam = max(aeration,skin.breaking);
    float veil = smoothstep(.075,.55,foam*(.24+1.14*skin.cells)-1.08*skin.lace);
    float strand = 1-smoothstep(.045,.19,skin.lace);
    Lather o = { saturate(.79*veil+.17*strand*foam), .35+.65*skin.cells, 1 };
    return o;
}

#endif
