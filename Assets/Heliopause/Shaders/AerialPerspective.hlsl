#ifndef HELIOPAUSE_AERIAL_PERSPECTIVE
#define HELIOPAUSE_AERIAL_PERSPECTIVE
#include "MarineSky.hlsl"

#ifndef AIR_SAMPLE_LOOP
#define AIR_SAMPLE_LOOP [unroll]
#endif

float4 _FlightRotation, _WaterPlane;
float _SeaDistance; // Height at the ship, even where the contact plane is lowered.
float4 _FrontRain;  // precipitation, severity, indoor extinction, fall speed
float4 _SnowCoat;   // z: flakes in the air, the rest in Snow.hlsl

float3 AirTangent(float3 v)
{
    float3 q = _FlightRotation.xyz;
    return v+2*cross(q,cross(q,v)+_FlightRotation.w*v);
}

// Contact tiles and the ranges beyond them must see the same column of
// valley mist. The deeper layer follows Squall.DensityFor on Vesper.
float HighlandFog(float eye, float height, float extinction, out float dry)
{
    float2 layer = float2(160,9600);
    float2 low = min(eye,max(0,height))/layer;
    float2 rise = max(.001,abs(eye-max(0,height))/layer);
    float2 mean = exp(-low)*(1-exp(-rise))/rise;
    dry = mean.y;
    // Let optical depth grow linearly over long paths to distant ridges.
    return 1-exp(-min(36,extinction*extinction/(1+.6*extinction))*mean.x);
}

// Cool the first few kilometres of clear daylight between overlapping ridges.
// Bound the extra optical depth so the far peaks keep their contrast and
// long paths still converge on the weather's horizon colour.
float3 HighlandDryAir(float3 color, float3 horizon, float dist, float dry, float riverTree)
{
    float path = max(0,dist-400);
    // Leave the first ridge clear. As the column thickens, scatter blue
    // skylight into the view before the longer path fades to the horizon.
    float daylight = smoothstep(-.08,.22,_LocalSun.x)*(1-saturate(_CloudLayer.z));
    float column = dry*path/5200;
    float depthBlue = .85*daylight*saturate(_LocalSun.z)*smoothstep(.04,.35,_LocalSun.x)
                    * column*column/(1+column*column);
    color = lerp(color,horizon*float3(.36,.66,1.15),1-exp(-depthBlue));

    // River terrain also has wavelength-dependent extinction.
    if (riverTree>.5)
    {
        float3 spectralDepth = dry*path*float3(.000018,.000033,.000056);
        return lerp(color,horizon,1-exp(-spectralDepth));
    }
    float depth = path/58000 + .20*daylight*path/(3000+path);
    float air = 1-exp(-dry*depth);
    float3 sky = horizon*lerp(1,float3(.10,.38,1),daylight*(1-air));
    return lerp(color,sky,air);
}

// Integrate the lower atmosphere only to the first exterior surface. The
// cloud deck has its own longer march. Here the moist layer below it and
// illuminated wisps at its base provide parallax on short sightlines.
float3 ScatterLayer(float3 color, float3 origin, float3 direction, float rayY,
                    float height, float reach, float strength, float existingFog)
{
    float storm = _CloudLayer.z;
    float dust = Aerosol(_WorldVariant);
    float4 weather = WeatherDomain(_WorldVariant);
    float3 sun = _SunObserver.xyz;
    float forward = saturate(.5+.5*dot(direction,sun));
    // Henyey-Greenstein phase at g = .68, normalized to one facing the sun.
    float phase = .1024/(.1024+2.72*(1-forward));
    phase *= sqrt(phase);
    float daylight = smoothstep(-.18,.13,_LocalSun.x);
    float3 beam = float3(1,.80,.56)*SolarTint(_LocalSun.x,dust)*_LocalSun.z*min(1.4,_LocalSun.y)
                * daylight*(.12+1.43*phase)*(1-.67*_LocalSun.w);
    float3 bounce = lerp(float3(.004,.007,.014),_MarineFog.rgb,
                        daylight*(.44+.56*_LocalSun.z));
    float3 air = bounce*(.68+.25*storm)+_SheetFlash*float3(.09,.13,.21);
    float acid = _WorldVariant==1 ? saturate(_OchreAcid) : 0;
    float speed = max(2,_FrontRain.w);
    float3 fall = PlanetVector(float3(_AirMass.x,-speed,_AirMass.y));

    // A fixed number of advected samples avoids temporal dither on the
    // window glass. Distant taps use wider cells than near-camera wisps.
    float transmittance = 1;
    float3 scattered = 0;
    AIR_SAMPLE_LOOP for (int i=0;i<3;i++)
    {
        float t = (i+.5)/3;
        float distanceAlong = 8+reach*t*t;
        float stepLength = reach*(2*t/3);
        float altitude = height+rayY*distanceAlong;
        float bank = smoothstep(_CloudLayer.x-470,_CloudLayer.x+95,altitude)
                   *(1-smoothstep(_CloudLayer.y-280,_CloudLayer.y+140,altitude));
        float surface = exp2(-max(0,altitude)/180);
        float3 samplePoint = origin+weather.xyz+direction*distanceAlong;
        float4 mass = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,samplePoint/4620,0);
        float4 wisp = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                          samplePoint.zxy/1370+.14*mass.arg,smoothstep(210,900,distanceAlong));
        float moisture = smoothstep(.36,.79,.55*mass.g+.25*wisp.r+.20*wisp.g+.15*storm);
        float suspension = (.11+.18*storm+.09*dust)*(.5+.5*surface)*(_WorldVariant==0 ? .35 : 1)
                         + bank*(.09+.84*storm)*(.18+moisture);
        // Trace slanted precipitation back to the base of its parent
        // column. Samples on the same falling streak share the same UV.
        if (_FrontRain.x>.01)
        {
            float3 sheet = samplePoint+fall*((altitude-_CloudLayer.x)/speed);
            float4 veil = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                sheet/1930+.082*mass.arg,smoothstep(280,1100,distanceAlong));
            float rain = smoothstep(.29,.72,.61*veil.g+.39*veil.a);
            suspension += (.75*_FrontRain.x+.25*acid)*(.15+.35*rain)*
                (1-smoothstep(_CloudLayer.x,_CloudLayer.x+540,altitude));
        }
        float optical = strength*stepLength*.0011*suspension*(.44+.87*moisture);
        float transmission = exp2(-optical);
        // Dense pockets scatter less sky light than their translucent edges.
        float aperture = 1-.78*moisture;
        float lighting = .64+.72*aperture+.48*(mass.a-.5);
        scattered += transmittance*(1-transmission)*(air*lighting+aperture*beam);
        transmittance *= transmission;
    }
    // Preserve detail inside the densest banks and reduce the contribution
    // wherever the marine extinction already accounts for the air column.
    float weight = .88*(1-.91*saturate(existingFog))/(2-transmittance);
    color += weight*(scattered-(1-transmittance)*color);
    // On long sky rays a dense rain shaft also hides the distant cloud
    // edge. Keep the nearby moving sheets and subdued storm light visible.
    float curtain = smoothstep(.27,.86,_FrontRain.x*_FrontRain.y) *
                    smoothstep(300,1200,reach)*(1-saturate(existingFog));
    // Snow is brighter than rain and closes the whole sky, not only its edge.
    float white = smoothstep(.12,.62,_SnowCoat.z)*smoothstep(150,900,reach);
    color = lerp(color,_MarineFog.rgb+scattered*.2,white*.9*(1-saturate(existingFog)));
    return lerp(color,_MarineFog.rgb*.8+scattered*.42,curtain*.87);
}

float3 AirColumn(float3 color, float3 origin, float3 direction, float rayY,
                 float height, float distanceToSurface, float existingFog)
{
    float strength = _AirMass.w*(1-smoothstep(_CloudLayer.y,_CloudLayer.y+580,height));
    float reach = min(distanceToSurface,1600)-8;
    [branch] if (strength>.001 && reach>0 && height>0)
        color = ScatterLayer(color,origin,direction,rayY,height,reach,strength,existingFog);
    return color;
}

float _DuneDust; // Share of the sand sea around the observer, from DuneRelief.cs

// Dust hangs over a sand sea in a layer some 400 m deep. It gives a far ridge
// the colour of the sky at the horizon. The ray is in the tangent frame.
float3 DesertDust(float3 color, float3 ray, float height, float reach)
{
    [branch] if (_DuneDust<=0) return color;
    float climb = ray.y*reach/400;
    float column = reach*exp(-max(0,height)/400)*(abs(climb)<.001 ? 1 : (1-exp(-max(-20,climb)))/climb);
    return lerp(color,HazeRadiance(PlanetVector(ray)),1-exp(-_DuneDust*column/9000));
}

// Fog on the pans of Ochre from a map fixed to the ground. Match WeatherFog.cs.
TEXTURE2D(_PanMap); // density, density times floor over the datum
float4 _PanFog;     // Ochre strength and lamp, Vesper extinction and top over origin
float4 _PanGrid;    // place of the scenery's origin in the map, map turns a metre east and north
float4 _PanSlab;    // lowest floor and highest top of any bank in the map, height of the origin

// Integral of a linear falloff from the hollow floor to five metres up.
float PanColumn(float h)
{
    float y = clamp(h,0,5);
    return min(h,0)+y*(1-.1*y);
}

// Density and floor at a place in the tangent frame. The map ends out of sight.
float2 PanSite(float2 xz,float2 eye)
{
    float2 away = (xz-eye)*_PanGrid.zw*32;
    float2 s = SAMPLE_TEXTURE2D_LOD(_PanMap,sampler_WeatherVolume,_PanGrid.xy+xz*_PanGrid.zw,0).rg;
    return float2(s.x*(1-smoothstep(9,14,length(away))),s.y/max(.0001,s.x));
}

float3 PanFog(float3 color,float3 ray,float reach)
{
    // On Vesper the valley fills to a common level. Integrate the full
    // density below the cap and its linear taper through the last 35 m.
    // No additional texture reads, even looking through the whole bank.
    [branch] if (_PanFog.z>0)
    {
        float depth = _PanFog.w-AirTangent(_WorldSpaceCameraPos).y;
        float2 ends = float2(depth,depth-ray.y*reach);
        float2 cap = clamp(ends,0,35);
        float2 column = max(0,ends-35)+cap*cap/70;
        float spanY = abs(ends.y-ends.x);
        float mean = spanY<.1 ? saturate(depth/35) : abs(column.y-column.x)/max(.1,spanY);
        float tau = _PanFog.z*mean*reach;
        return lerp(color,.95*TerrainLight(AirTangent(_MainLightPosition.xyz).y),1-exp(-tau));
    }
    [branch] if (_PanFog.x<=0) return color;
    float3 eye = AirTangent(_WorldSpaceCameraPos);
    // Only the part of the path between the lowest floor and the highest top counts.
    float rise = abs(ray.y)<.0001 ? .0001 : ray.y;
    float2 span = (_PanSlab.xy-eye.y)/rise;
    float from = max(0,min(span.x,span.y));
    float to = min(min(reach,1400),max(span.x,span.y));
    float tau = 0, centre = 0;
    [branch] if (to>from)
    {
        // Each stretch lies over a floor of its own. Inside the bank the
        // short ones come first, from above all are alike.
        float inside = saturate(1-from/50);
        float a = from;
        AIR_SAMPLE_LOOP for (int i=1;i<=6;i++)
        {
            float b = lerp(from,to,i/6.0*lerp(1,i/6.0,inside)), mid = .5*(a+b);
            float2 xz = eye.xz+ray.xz*mid;
            float2 site = PanSite(xz,eye.xz);
            float2 off = ray.xz*mid;
            float h = eye.y+ray.y*a+dot(off,off)/(2*_SphereOrigin.w)-site.y;
            float climb = ray.y*(b-a);
            float mean = abs(climb)<.01 ? saturate(1-.2*(h+.5*climb)) : (PanColumn(h+climb)-PanColumn(h))/climb;
            float part = max(0,mean)*(b-a)*site.x;
            tau += part;
            centre += part*mid;
            a = b;
        }
    }
    [branch] if (tau>.001)
    {
        // Breakup where most of the fog on this sightline is, anchored to the planet.
        float along = centre/tau;
        float3 p = _SphereOrigin.xyz+PlanetVector(eye+ray*along+float3(0,_PanSlab.z,0));
        float billow = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/95,log2(max(1,along/300))).r;
        tau *= _PanFog.x*(.03+.068*billow); // sight ends near 100 m in a full bank
        // Droplets scatter nearly all light, so a bank is as bright as snow would be,
        // by the moon too. The haze colour left it darker than the ground at night.
        float3 bank = .95*TerrainLight(AirTangent(_MainLightPosition.xyz).y);
        color = lerp(color,bank,1-exp(-tau));
    }
    // The hand lamp points along the wearer's gaze. Only nearby droplets
    // catch its beam, even when the sightline continues through a whole bank.
    [branch] if (_PanFog.y>0)
    {
        float2 here = PanSite(eye.xz,eye.xz);
        float aim = dot(ray,AirTangent(-UNITY_MATRIX_V[2].xyz));
        float glow = smoothstep(.79,.995,aim)*saturate(1-.2*(eye.y-here.y))*here.x*_PanFog.x;
        color += float3(.105,.087,.064)*glow*(1-exp(-reach*.35));
    }
    return color;
}

float3 ExteriorAir(float3 color,float3 pos,float distanceToEye,float existingFog,float marineShare)
{
    float3 eye = AirTangent(_WorldSpaceCameraPos);
    float h = _SeaDistance+eye.y;
    float3 origin = _SphereOrigin.xyz+PlanetVector(float3(eye.x,h,eye.z));
    float3 ray = AirTangent(pos-_WorldSpaceCameraPos)/max(.001,distanceToEye);
    float3 direction = PlanetVector(ray);
    float3 mist = HazeRadiance(direction);
    // Local URP materials use a weaker cabin-safe fog than open terrain.
    // Restore only the unaccounted exterior optical depth, varying along
    // wind-stretched sheets of falling rain without screen-space overlays.
    if (marineShare < 1 && _FrontRain.z > 0 && _MarineFog.w > _FrontRain.z)
    {
        float factor = lerp(.71,1,smoothstep(0,.012,_MarineFog.w-_FrontRain.z));
        float reach = distanceToEye * _MarineFog.w * factor;
        float applied = distanceToEye * _FrontRain.z * .71;
        // Offshore water and regional ground already carry the full
        // extinction. Only local, cabin-capped surfaces need the remainder.
        float tau = max(0,reach*reach - applied*applied)*(1-marineShare);
        float3 sampleWS = origin + direction*min(50,distanceToEye*.55);
        float3 shear = float3(_AirMass.x,0,_AirMass.y);
        float3 sheet = sampleWS + PlanetVector(shear) * ((ray.y*min(50,distanceToEye*.55))/max(2,_FrontRain.w));
        float4 veil = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
            (sheet+WeatherDomain(_WorldVariant).xyz)/145,0);
        float scale = 1+_FrontRain.y*.95*(veil.r-.5);
        float scattering = 1+_FrontRain.y*.33*(veil.g-.5)*(1-smoothstep(46,110,distanceToEye));
        color = lerp(color,mist*scattering,1-exp(-min(36,tau*scale)));
        existingFog = max(existingFog,1-exp(-min(36,reach*reach)));
    }
    color = DesertDust(color,ray,h,distanceToEye);
    float air = AirHaze(distanceToEye,ray.y,h);
    color = lerp(color,mist,air);
    existingFog = 1-(1-existingFog)*(1-air);
    color = AirColumn(color,origin,direction,ray.y,h,distanceToEye,existingFog);
    return PanFog(color,ray,distanceToEye);
}

float3 ExteriorAir(float3 color,float3 pos,float distanceToEye,float existingFog)
{
    return ExteriorAir(color,pos,distanceToEye,existingFog,0);
}

#endif
