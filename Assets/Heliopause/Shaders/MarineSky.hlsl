#ifndef HELIOPAUSE_MARINE_SKY
#define HELIOPAUSE_MARINE_SKY
float _WorldVariant, _SheetFlash, _OchreAcid;
#define WORLDS 5
// Radius in metres, air, sea, and the radius of the world whose shadow is
// nearest over the radius of this one.
float4 _WorldShape[WORLDS];
float4 _WorldClimate[WORLDS]; // mean warmth as the index of WorldClimate.cs, axis of its cold poles
float4 _Weather[WORLDS], _Aerosols; // advected coordinates in metres, column humidity
float4 _MarineFog;           // matching streamed terrain extinction and color
float4 _AirMass;             // xy wind in east/north metres per second, time, local air density
float4 _SphereOrigin, _SphereEast, _SphereNorth, _CloudLayer, _WindDrift;
#include "Upland.hlsl"
TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
// Direction to the emitter in the shared planet frame. The eye sees a
// different angular diameter as it moves away from the binary.
float4 _SunObserver; // unit direction, sine of angular radius
float4 _Sun[WORLDS]; // direction and relative brightness at each centre
float4 _Transit[WORLDS]; // companion vector in planet radii, solar angular sine
float4 _LocalSun; // elevation sine, relative brightness, visible disc fraction, cloud cover
float4 _GroundLight; // linear colour multiplier, diffuse fraction

// The march stops when little light remains. Fade that last light to zero.
static const float CloudCutoff = .04;
float CloudTransmission(float trans)
{
    return saturate(trans*(1+CloudCutoff)-CloudCutoff);
}

// Biomes share pigments and adaptations. Orbital and climate lookups use the body ID.
float Biome(float world) { return fmod(world,2); }

float3 SolarDirection(float world)
{
    float3 axis = _Sun[(int)world].xyz;
    return dot(axis,axis) > .5 ? axis : float3(.774,.53,.346);
}

// Sine of the latitude that counts for warmth, from the warm belt to a cold pole.
float ClimateLatitude(float3 normal, float world) { return abs(dot(normal,_WorldClimate[(int)world].yzw)); }

// What a pole is colder than the warm belt, as ThermalZone.Polar.
static const float ThermalPolar = .50;

// Share of the sea that is frozen over: all of Rime, and the high latitudes of
// milder worlds. Match SeaIce in WorldClimate.cs.
static const float3 IceTint = float3(.46,.545,.61);
// Warmth is that of the country, LandWarmth in Geology.hlsl.
float SeaIce(float world, float latitude, float warmth)
{
    return 1-smoothstep(.12,.30,_WorldClimate[(int)world].x+saturate(1+4*_WorldClimate[(int)world].x)*warmth-ThermalPolar*latitude*latitude);
}

// Daylight that the air scatters, in proportion to the star over this world.
float SkyPower()
{
    return _LocalSun.y>0 ? lerp(1,pow(min(_LocalSun.y,4),.75),smoothstep(-.18,.10,_LocalSun.x)) : 1;
}

// The moonless side retains a small amount of blue skylight so that
// industrial lamps, lightning and running lights can define the silhouette.
float3 SkyIllumination(float elevation)
{
    float day = smoothstep(-.18,.13,elevation);
    return lerp(float3(.016,.023,.041),float3(1,1,1),day);
}

float3 SolarDepth(float elevation, float dust)
{
    float mass = 1-smoothstep(-.086,.34,elevation);
    float3 extinction = lerp(float3(.29,1.53,3.68),float3(.44,2.16,5.08),dust);
    return mass*extinction;
}

float3 SolarTint(float elevation, float dust)
{
    return exp2(-SolarDepth(elevation,dust));
}

float RemainingAir(float altitude, float dust)
{
    return exp2(-altitude/lerp(5500,4350,dust));
}

// The incoming beam already has its sea-level tint. Undo only the optical
// depth below the slope, leaving the horizon and hill shadows in charge of visibility.
float3 HighlandSunGain(float elevation, float dust, float height)
{
    float missing = 1-RemainingAir(max(0,height),dust);
    return exp2(missing*SolarDepth(elevation,dust));
}

float3 GroundLight()
{
    return _SunObserver.w>0 ? _GroundLight.rgb : float3(1,1,1);
}

// Use precisely the same ambient and direct terms on approach terrain
// and the resolved planet wherever their projected footprints overlap. The
// beam is the sunlight here relative to that on the ship.
float3 TerrainLight(float facing, float beam)
{
    float3 diffuse = GroundLight()*(.59-.12*saturate(-facing));
    return diffuse+.47*beam*_MainLightColor.rgb*saturate(facing);
}

float3 TerrainLight(float facing) { return TerrainLight(facing,1); }

// Finite angular source. A foreground companion creates a moving penumbra
// in the same place in the navigation disc and the orbital ground image.
float Insolation(float3 normal, float world)
{
    float4 body = _Transit[(int)world];
    float power = _Sun[(int)world].w;
    if (body.w<=0) return 1;
    float3 blocker = body.xyz-normal;
    float3 axis = SolarDirection(world);
    float range = length(blocker);
    float eclipse = 0;
    if (dot(blocker,axis)>0)
    {
        float width = max(.0001,range*body.w);
        float size = _WorldShape[(int)world].w;
        eclipse = 1-smoothstep(size-width,size+width,length(cross(blocker,axis)));
    }
    return power*(1-eclipse);
}

float4 WeatherDomain(float world) { return _Weather[(int)world]; }
float Aerosol(float world) { return world<4 ? _Aerosols[(int)world] : 0; }

float3 PlanetVector(float3 v)
{
    if (_SphereOrigin.w == 0) return v;
    float3 up = cross(_SphereNorth.xyz,_SphereEast.xyz);
    return v.x * _SphereEast.xyz + v.y * up + v.z * _SphereNorth.xyz;
}

// From the ship to the spot of the globe so many metres of latitude and of
// longitude away. A ship steers by these metres, and the ground under it is laid
// out in them. Every surface has to use them at every range, or the land between
// near and far stretches like rubber as the ship moves.
float3 ArcOffset(float2 arc)
{
    float R = _SphereOrigin.w, c = _SphereEast.x;
    float s = _SphereNorth.y*_SphereEast.z-_SphereNorth.z*_SphereEast.y;
    float2 p = float2(arc.x+arc.y*arc.y*c*s/(2*R),arc.y*(c-s*arc.x/R));
    float r = dot(p,p);
    return PlanetVector(float3(p.x,-r/(R+sqrt(max(0,R*R-r))),p.y));
}

float3 ArcPoint(float2 arc) { return _SphereOrigin.xyz+ArcOffset(arc); }

// Forward scattering by haze droplets, one where light would leave evenly in
// every direction. The narrow lobe is capped before the solar disc itself.
float SunPhase(float cosine)
{
    float wide = rcp(1.25-cosine), narrow = rcp(1.64-1.6*cosine);
    return .5625*wide*sqrt(wide)+.25*min(16,.36*narrow*sqrt(narrow));
}

// Follow the sun into the horizon. Leave the daylight sky and the direct beam alone.
float RoseDusk(float cosine)
{
    return _WorldVariant==0 ? (1-smoothstep(.08,.24,abs(_LocalSun.x)))*smoothstep(.25,.94,cosine) : 0;
}

// The colour every distant surface fades into. Land, sea, plants and the sky
// at the horizon share it, so no edge shows where one takes over from another.
float3 HazeRadiance(float3 direction)
{
    float3 sun = SolarTint(_LocalSun.x,Aerosol(_WorldVariant))*smoothstep(-.05,.06,_LocalSun.x)
               * _LocalSun.y*_LocalSun.z*(1-.86*_LocalSun.w)*(1-smoothstep(.12,.76,_CloudLayer.z));
    float cosine = dot(direction,_SunObserver.xyz);
    float glow = SunPhase(cosine);
    sun = lerp(sun,sun.r*float3(1,.40,.94),RoseDusk(cosine));
    return _MarineFog.rgb*lerp(float3(1,1,1),float3(1,1.04,1.09),saturate(sun.g))+sun*float3(.31,.196,.086)*glow;
}

// Mean density of an exponential layer along a straight path. Valley mist
// thins within a few hundred metres, so a ridge stands clear of the one
// behind it. The deeper layer tints everything beyond a couple of kilometres.
float AirHaze(float distanceToSurface, float rayY, float height)
{
    // Only the highland profile has long sightlines between mountain ranges.
    float2 haze = Highland(_WorldVariant) ? float2(.00007,.000016) : float2(.00022,.00008);
    if (_WorldVariant==0) haze *= .5;
    float2 low = max(0,height)/float2(170,1400);
    float2 rise = max(0,height+rayY*distanceToSurface)/float2(170,1400)-low;
    rise += abs(rise)<.001 ? .002 : 0;
    // Take the density at each end, not their ratio. Looking down from 15 km
    // the ratio passes the largest float and turns the whole planet into NaN.
    float2 mean = (exp(-low)-exp(-low-rise))/rise;
    return 1-exp(-distanceToSurface*_AirMass.w*dot(mean,haze)*(1+Aerosol(_WorldVariant)));
}

// Shared background radiance for the sky, exposed water and wet rock. At low
// elevation, long slant paths through precipitation soften the advancing fronts.
float3 MarineSky(float3 ray, float roughness)
{
    float storm = _CloudLayer.z;
    float dust = Aerosol(_WorldVariant);
    float elevation = max(0,ray.y);
    float3 direction = PlanetVector(ray);
    float3 front = _SphereOrigin.xyz + WeatherDomain(_WorldVariant).xyz;
    float3 p = front + direction * (max(300,_CloudLayer.x)/(.13+elevation));
    float4 bank = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/28800,roughness*2.3);
    float4 detail = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        p/5130 + .071*bank.bga,roughness*2.7+.31);
    float veil = saturate(.39*bank.g + .21*bank.r + .24*detail.g + .16*detail.a);
    float horizon = exp2(-elevation*lerp(6,12,storm)/max(.48,_AirMass.w));
    float3 horizonLight = lerp(float3(.248,.367,.53),float3(.56,.369,.217),dust);
    float3 upper = lerp(float3(.059,.154,.33),float3(.25,.192,.137),dust);
    float3 sky = lerp(upper,horizonLight,horizon);
    float3 rain = lerp(float3(.015,.029,.056),float3(.076,.045,.027),dust);
    float cover = smoothstep(.26,.94,.64*storm+.56*veil);
    float3 overcast = rain*(.55+veil) + horizonLight*(.13+.31*horizon)*(1.21-veil);
    // Sulphate aerosols absorb blue sky most strongly on a grazing
    // sightline. The same spectrum appears in the ocean and wet basalt.
    float acid = _WorldVariant==1 ? saturate(_OchreAcid) : 0;
    float3 mineral = lerp(float3(.048,.052,.042),float3(.215,.166,.094),horizon);
    overcast = lerp(overcast,mineral*(1.18-.55*veil),acid*.72);
    sky = lerp(sky,overcast,cover);
    float cosine = saturate(dot(direction,_SunObserver.xyz));
    float elevationSun = _LocalSun.x;
    // The low sun gilds the whole horizon. Only after it has set does the band
    // turn red and draw together over the place where it went down.
    float low = smoothstep(-.05,.07,elevationSun);
    float twilight = exp2(-lerp(15,8,low)*abs(elevationSun+.023));
    float scatter = lerp(.16+.84*pow(cosine,4),.55+.65*pow(cosine,3),low);
    float3 dusk = lerp(lerp(float3(.81,.19,.035),float3(.95,.62,.25),low),float3(1,.28,.062),dust);
    dusk = lerp(dusk,lerp(float3(.81,.13,.32),float3(.98,.32,.46),low),RoseDusk(cosine));
    float clearing = (1-smoothstep(.12,.76,storm))*smoothstep(.05,.45,elevationSun)*
                     (1-.86*_LocalSun.w)*_LocalSun.z;
    // What the low sun turns warm is the light on the ground. The sky away from
    // it stays blue.
    float3 cast = GroundLight();
    sky *= lerp(cast,dot(cast,float3(.33,.34,.33))*float3(.84,1,1.06),low*(1-smoothstep(.05,.45,elevationSun))*(1-cover));
    float power = SkyPower();
    sky *= power;
    float3 fair = lerp(float3(.034,.148,.41)*GroundLight(),HazeRadiance(direction)*1.06,exp2(-7.5*elevation));
    sky = lerp(sky,fair,clearing*(1-.52*dust));
    sky += power*twilight*dusk*horizon*scatter*(lerp(.61,2.6,low)-.41*cover);
    float light = lerp(.25*pow(cosine,14),.42*pow(cosine,64),clearing) + .54*pow(cosine,lerp(710,32,roughness));
    sky += lerp(float3(1,1,1),float3(1.05,.82,.55),clearing)*SolarTint(elevationSun,dust)*light*(1-.91*cover)*_LocalSun.z;
    return sky + _SheetFlash*float3(.24,.33,.51)*(.49+veil);
}
#endif
