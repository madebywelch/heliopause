#ifndef HELIOPAUSE_SYNOPTIC
#define HELIOPAUSE_SYNOPTIC
// The order that makes weather look like weather from space: lows that wind the
// fronts up around them, and air drawn out along the wind into bands. Match
// Synoptic.cs, which the forecast reads.
#define LOWS 8
float4 _Low[LOWS*WORLDS]; // axis of each low, its radius and the way it turns
float4 _Trade[WORLDS];    // unit wind of each world

// The way the air has been carried round a low, and the moisture of its arm.
float4 Lows(float3 normal, float3 layer, float world)
{
    [loop] for (int i=0;i<LOWS;i++)
    {
        float4 low = _Low[(int)world*LOWS+i];
        float3 d = normal-low.xyz;
        float reach = abs(low.w), r = length(d)/max(1e-4,reach);
        if (r>=1) continue;
        float3 north = normalize(float3(0,-low.z,low.y)), east = cross(low.xyz,north);
        float turn = sign(low.w), spin = 1-smoothstep(0,1,r), twist = turn*3.6*spin*spin;
        float3 plane = d-low.xyz*dot(d,low.xyz);
        // The arm winds in as a logarithmic spiral: cloud on the warm conveyor,
        // and a tongue of dry air close behind it.
        float u = turn*atan2(dot(d,north),dot(d,east)+1e-10)+3.1*log(r+.07);
        // Its rim is torn, or it would look drawn with a compass.
        u += 2.3*(Field(layer*.0000083)-.5)+2.4*(Field(layer*.000029)-.5)+1.5*(Field(layer*.000107)-.5);
        float edge = 1-smoothstep(.55,1,r), eye = smoothstep(.03,.16,r);
        float wet = edge*eye*(.34*smoothstep(.05,.95,cos(u))-.36*smoothstep(.10,.95,cos(u-2.1)))+.14*(1-smoothstep(.05,.24,r));
        return float4(plane*(cos(twist)-1)+cross(low.xyz,plane)*sin(twist),wet);
    }
    return 0;
}

// The shape of the weather away from the first landing sites. Most of it lies in
// whole basins that are fair or foul, and in fronts that part them. Bands drawn
// out down the wind only fray the edges, and MeanCover the finer ones. Even
// shares would cover a world in flecks of one size.
float Weave(float3 p, float band, float world, float footprint)
{
    float3 wind = _Trade[(int)world].xyz, q = p-wind*(.62*dot(p,wind));
    float basin = Field(RotateBand(p)*.00000074+float3(17,3,29)), swell = Field(q*.0000021+basin*1.3);
    float front = 1-smoothstep(.02,.11,abs(Field(RotateBand(q)*.0000013+float3(5,41,11)+swell*.9)-.5));
    float fray = .5;
    // What a pixel cannot resolve goes to the mean of the field.
    [branch] if (footprint<80000) fray = lerp(Field(RotateBand(q)*.0000115+band*1.9),.5,smoothstep(27000,80000,footprint));
    // A dry world has more fair basins than foul ones, a wet one fewer. The last two
    // terms leave the mean wind of each as it was, by which homes make power.
    float wet = .71*(basin-.5)+.30*(swell-.5)+.16*(front-.28)+.22*(fray-.5)+.18*WeatherDomain(world).w-.144;
    // On humid Vesper concentrate rain along fronts and leave the air between them drier.
    if (world==0) wet += .60*(basin-.5)+.22*(front-.5)-.12*(fray-.5);
    return wet;
}

// The first landing sites of every world keep the weather they were chosen for.
float Abroad(float3 surface) { return smoothstep(140000,320000,length(surface)); }

// Around the landing on Vesper the basins of Weave would be wider than all a pilot
// sees from 26 km up. Banks some 45 km wide lie there instead, drawn out down the
// wind. The air is a little drier than at the landing, which keeps its own weather,
// or the clearings would close to holes.
float Homeward(float3 surface, float world)
{
    return world==0 ? smoothstep(6000,30000,length(surface))*(1-Abroad(surface)) : 0;
}
float Banks(float3 p, float band, float world, float footprint)
{
    float3 wind = _Trade[(int)world].xyz, q = p-wind*(.62*dot(p,wind));
    return 1.3*(lerp(Field(RotateBand(q)*.000022+float3(31,7,13)+band*.6),.5,smoothstep(14000,42000,footprint))-.5)-.07;
}
#endif
