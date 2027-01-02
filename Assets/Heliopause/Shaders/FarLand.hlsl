#ifndef HELIOPAUSE_FAR_LAND
#define HELIOPAUSE_FAR_LAND
// Land and sea of a world where a pixel covers more than single trees and
// slopes. It reads the same fields as the ground that is walked on, and takes
// the mean of whatever is too small for the pixel: shores are shares, not cuts,
// and plants, frost and sand keep their colour up to any height.

// Mean of a smoothstep over a field that strays so far from x.
float Soft(float from, float to, float x, float spread)
{
    float wide = (to-from)*.27;
    return Above((x-.5*(from+to))/sqrt(wide*wide+spread*spread));
}

// Shade of the clouds on ground seen from high up. The cells of the light volume
// are kilometres wide there and most of them are full, so plain filtering drew
// them as squares. Shade each cell first, then blur over three of them.
float CellShade(Texture3D volume, float2 p, float width)
{
    float2 at = LightCell(p,width,0).xy*128, cell = floor(at), a = at-cell-.5;
    float2 low = .5*(.5-a)*(.5-a), mid = .75-a*a, high = .5*(.5+a)*(.5+a);
    float3 x = float3(low.x,mid.x,high.x), y = float3(low.y,mid.y,high.y);
    float shade = 0;
    [unroll] for (int j=0;j<3;j++)
    [unroll] for (int i=0;i<3;i++)
        shade += x[i]*y[j]*CloudShade(LOAD_TEXTURE3D(volume,int3(clamp(int2(cell)+int2(i,j)-1,0,127),0)).r);
    return shade;
}

float GroundShade(float3 surface)
{
    float2 p = CloudPlane(surface);
    float now = CellShade(_CloudSun,p+_CloudFade.xy,_CloudLee.w);
    [branch] if (_CloudBefore.y<1) now = lerp(CellShade(_CloudSunPast,p+_CloudFade.zw,_CloudBefore.x),now,_CloudBefore.y);
    return now;
}

// Deviation of the ground that Ground() leaves out for a pixel of this width,
// measured over all four worlds.
float GroundLost(float see) { return 3+8*smoothstep(35,120,see)+14*smoothstep(110,420,see); }

float3 FarPlants(float3 q, float h, float spread, float detail, float world, float see, float3 rock)
{
    float3 r = RotateBand(q);
    float2 keep = float2(Seen(690,see),Seen(370,see));
    float2 field = 0;
    [branch] if (keep.x>0) field.x = (Field(r*.00145)-.5)*keep.x;
    [branch] if (keep.y>0) field.y = (Field(q*.0027)-.5)*keep.y;
    float2 gone = FieldSpread*(1-keep);
    float3 climate = Climate(q,world);
    float calm = 1-.5*climate.z;
    float rain = .5+.68*field.x*calm+.95*climate.y, wet = calm*length(float2(.68*gone.x,.32*FieldSpread));
    float shelter = .5+.62*field.y, close = length(float2(.62*gone.y,.38*FieldSpread));
    float4 w;
    w.w = Soft(.60,.82,rain,wet)*(1-Soft(2,12,h,spread));
    w.x = (1-w.w)*max(1-Soft(.20,.43,rain,wet),Soft(42,81,h,spread));
    w.z = (1-w.w-w.x)*Soft(.38,.62,shelter,close)*Soft(.36,.57,rain,wet);
    w.y = max(0,1-w.w-w.x-w.z);
    // As in ThermalBands.
    float4 domain = _TerrainDomain[(int)world];
    float latitude = ClimateLatitude((q-domain.xyz)/(domain.w*Radius)+float3(0,1,0),world);
    float baseTemp = _WorldClimate[(int)world].x;
    float t = baseTemp+saturate(1+4*baseTemp)*LandWarmth(q,climate,see)-ThermalPolar*latitude*latitude-ThermalLapse*max(0,h), stray = .02+ThermalLapse*spread;
    // Snow lies in drifts and hollows. Far off the bare ground between dims it.
    float2 bands = float2((1-Soft(.18,.38,t,stray))*lerp(1,.62,smoothstep(90,600,see)),Soft(.70,.88,t,stray));
    float3 hold = PlantHold(t,(q-domain.xyz)/(domain.w*Radius)+float3(0,1,0),world,stray);
    float3 tint = BiomeTint(w,world,bands,hold)*(.58+.71*detail);
    float3 leaves = world>2.5 ? float3(.28,.36,.39) : lerp(float3(.053,.122,.084),float3(.43,.094,.032),Biome(world));
    float green = Soft(.1,1.3,h,.35*spread);
    rock = lerp(rock,tint,.76*green);
    return lerp(rock,leaves,.11*green*ForestDensity(w,bands,hold));
}

// Even where the mesh no longer reaches, ranges shade each other and
// sheltered valleys see less of the sky. Match the near horizon.
float3 HighlandRadiance(Upland u, float3 bounce, float3 sun, float elevation, float facing, float dust)
{
    sun *= HighlandSunGain(elevation,dust,u.height);
    return bounce*u.open+float3(.013,.018,.032)+sun*smoothstep(-.03,.05,elevation)*saturate(1.25*facing)*u.sun;
}

// Light that leaves the datum at p towards the eye. Shade is the shadow of
// clouds that are not drawn with their own.
float3 FarGround(float3 p, float3 n, float3 view, float world, float see, float shade)
{
    float3 axis = SolarDirection(world), district;
    float up = dot(n,axis), facing = max(.05,dot(n,view)), dust = Aerosol(world);
    float3 q = Domain(p,world);
    float mass = Continent(q);
    // Ground() drops a band well before its waves are too small for a pixel.
    bool highland = Highland(world);
    Upland upland = (Upland)0;
    float dunes = 0, ground;
    float2 span = 0;
    [branch] if (highland)
    {
        // The area-equivalent width used to pick a map underestimates the
        // distance along the view. Resolve that axis in the slope frame.
        float3 north = normalize(float3(0,-n.z,n.y)+1e-6);
        float2 along = float2(dot(view,cross(n,north)),dot(view,north));
        span = along*(see*sqrt(max(.14,facing))/facing)*smoothstep(130,360,see);
        ground = Land(n,q,mass,world,see,district,upland,span)+.13;
    }
    else
    {
        DunePoint at = (DunePoint)0;
        [branch] if (world==1) at = DuneSphere(p);
        float sand;
        ground = Ground(q,mass,world,.6*see,at,district,dunes,sand)+.13;
    }
    // Dunes stand in rows with flooded flats between them.
    float spread = lerp(GroundLost(.6*see),21,dunes);
    // Lakes and islands by the thousand are noise to the eye. Let them melt into
    // the tone of their country before a pixel is as wide as they are.
    // A whole world is told by its climates and its weather.
    float loose = spread*lerp(1,1.7,smoothstep(90,500,see))*lerp(1,2.6,smoothstep(700,5000,see));
    // Combine subpixel relief with the height change across the pixel.
    float rise = dot(span,upland.slope);
    loose = sqrt(loose*loose+rise*rise/12);
    float land = Above(ground/loose);
    float strata = Field(RotateBand(q)*.00027);
    float detail = Field(RotateBand(RotateBand(q))*.000037+strata*.22);

    float shallow = Soft(-30,1,ground,.6*spread);
    float3 water = lerp(lerp(float3(.006,.020,.041),float3(.022,.095,.112),shallow*shallow),
                        lerp(float3(.004,.055,.050),float3(.026,.205,.150),shallow*shallow),Biome(world));
    water *= (.90+.31*detail)*_SeaMineral[(int)world].rgb;
    // Leads of open water run through the pack where currents pull it apart.
    float ice = SeaIce(world,ClimateLatitude(n,world),LandWarmth(q,Climate(q,world),see))*(.80+.16*smoothstep(.2,.6,strata));
    water = lerp(water,IceTint*(.86+.3*detail),ice);

    float relief = smoothstep(130,300,see)*(1-smoothstep(900,2600,see));
    float3 rock = 0;
    [branch] if (land>.004)
    {
        // The mean height of the part that is dry. A share that was only spread
        // for the eye must not grow mountains.
        float swell = .8*min(loose,42), dry = .5*(ground+sqrt(ground*ground+swell*swell));
        float snowHold = 1;
        [branch] if (highland)
        {
            // A map cell includes ledges as well as rock. Let snow cross
            // moderate slopes so the sun can pick out the whole face.
            // Scour exposed ribs first and keep more snow in gullies.
            float grade = length(upland.slope)+.16*upland.cut;
            snowHold -= relief*smoothstep(.16,.55,grade);
            rock = HighlandDisc(n,q,upland,see,snowHold);
        }
        else
        {
            rock = RegionalPalette(q,TerrainPalette(mass,dry,detail,world),dry,world,district)*(.56+.35*detail);
            rock = FarPlants(q,dry,spread,detail,world,see,rock);
        }
        float warm = SnowWarmer(q,dry,float3(0,1,0),0,0,see,float3(0,1,0));
        SnowLayer snow = GroundSnow(ReadSnow(n,world),warm,1,strata);
        snow.cover *= snowHold;
        rock = SnowOver(rock,snow,1,strata);
        if (!highland) rock = lerp(rock,float3(.64,.75,.82),smoothstep(.72,.93,ClimateLatitude(n,world)+(strata-.5)*.11)*(1-Biome(world)));
    }

    float illumination = Insolation(n,world);
    float3 tint = SolarTint(up,dust);
    float direct = smoothstep(-.02,.13,up)*saturate(.32+1.20*up);
    float3 bounce = SkyIllumination(up)*(.36+.21*saturate(up))*saturate(.03+illumination);
    float3 incident = bounce+tint*direct*illumination*(.70-.55*shade)+float3(.013,.018,.032);
    [branch] if (highland && land>0)
    {
        // Resolve narrow faces away from the limb. The half-resolution
        // sky map misses shelter between neighbouring spurs.
        float resolved = smoothstep(.18,.35,facing);
        float fine = relief*resolved;
        upland.slope = lerp(upland.slope,upland.face,fine);
        upland.open *= 1-.55*fine*smoothstep(0,.045,upland.hollow);
        // Limit the extra tilt on steep rock.
        float grade2 = dot(upland.slope,upland.slope);
        float gain = lerp(3.5/(1+16*grade2),10*rsqrt(1+484*grade2),resolved);
        upland.slope *= 1+relief*gain;
        float slope = dot(HighlandNormal(n,upland),axis);
        float3 slopes = HighlandRadiance(upland,bounce,tint*illumination*(.70-.55*shade),up,slope,dust);
        incident = lerp(incident,slopes,land);
    }
    float3 color = lerp(water,rock,land)*incident;

    // The sun on the waves: Cox and Munk's slopes, rougher where the wind is up.
    float3 middle = normalize(view+axis);
    float c = max(.05,dot(middle,n)), c2 = c*c, rough = .010+.024*strata*strata;
    float slopes = exp(-(1-c2)/(c2*rough))/(rough*c2*c2);
    float mirror = .02+.98*pow(1-saturate(dot(middle,view)),5);
    float glint = min(6,mirror*slopes/(4*facing))*.62*smoothstep(-.01,.10,up);
    color += (1-land)*(1-.95*ice)*(1-.8*shade)*glint*tint*illumination;
    // A wide sea also gives back a little of the sky at its rim.
    color += (1-land)*pow(1-facing,5)*.10*SkyIllumination(up)*lerp(float3(.34,.49,.71),float3(.51,.34,.22),dust);
    // All the air of a world lies before its ground and softens every contrast.
    float3 air = lerp(float3(.20,.36,.62),float3(.62,.42,.22),dust)*SkyIllumination(up)*illumination;
    return lerp(color,air,.13*smoothstep(90,900,see));
}
#endif
