#ifndef HELIOPAUSE_SAND
#define HELIOPAUSE_SAND
// Dune sand and the sandstone that stands out of it, lit the same way by the
// contact mesh, the regional grid and loose blocks. DuneRelief.cs supplies the
// form and the light. Everything here is finer than one of its texels.
#include "Impressions.hlsl"
#include "Soil.hlsl"

float _RainAmount;
float4 _SandTransport; // Surface wind east and north, then metres along and across at the observer
float4 _DuneSkin; // Finer grid underfoot: middle from the ship in arc metres, half its width, 1 when drawn
float4 _DuneMaps[3]; // Centre in arc metres from the ship, 1/span, layer
TEXTURE2D_ARRAY(_DuneSlopes); SAMPLER(sampler_DuneSlopes);
TEXTURE2D_ARRAY(_DuneLight); SAMPLER(sampler_DuneLight);
TEXTURE2D_ARRAY(_DuneHeights); SAMPLER(sampler_DuneHeights);
TEXTURE2D(_SandRipples); TEXTURE2D(_SandSlides); SAMPLER(sampler_SandRipples);
TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
TEXTURE2D(_Micro); SAMPLER(sampler_Micro);

struct DuneSample
{
    float2 slope;               // Height gradient, east and north
    float cover, share;         // Sand over rock, sand sea over older ground
    float sun, sky;
};

// Pass the arc derivatives, so that a grazing view filters along the ray.
DuneSample ReadDunes(float2 arc, float2 dx, float2 dy)
{
    DuneSample o = (DuneSample)0;
    o.sun = o.sky = 1;
    [branch] if (_WorldVariant!=1 || _DuneMaps[2].z<=0) return o;
    float left = 1;
    float4 form = 0;
    float2 light = 0;
    [loop] for (int k=0; k<3 && left>0; ++k)
    {
        if (_DuneMaps[k].z<=0) continue;
        float2 uv = (arc-_DuneMaps[k].xy)*_DuneMaps[k].z;
        float inside = k==2 ? 1 : 1-smoothstep(.40,.49,max(abs(uv.x),abs(uv.y)));
        if (inside<=0) continue;
        float scale = _DuneMaps[k].z, weight = left*inside;
        form += weight*SAMPLE_TEXTURE2D_ARRAY_GRAD(_DuneSlopes,sampler_DuneSlopes,uv+.5,_DuneMaps[k].w,dx*scale,dy*scale);
        // The painter turned its rays at every texel. Four taps even them out.
        [loop] for (int j=0; j<4; ++j)
            light += .25*weight*SAMPLE_TEXTURE2D_ARRAY_LOD(_DuneLight,sampler_DuneLight,
                uv+.5+(float2(j & 1,j >> 1)*1.5-.75)/512,_DuneMaps[k].w,0).rg;
        left -= weight;
    }
    o.slope = form.xy;
    o.cover = saturate(form.z);
    o.share = saturate(form.w);
    o.sun = light.x;
    o.sky = light.y;
    return o;
}

// Metres across a pixel at one metre, from the lens in use.
float PixelSpread()
{
    return 2/(max(.05,abs(UNITY_MATRIX_P._m11))*max(1,_ScreenParams.y));
}

// Relief baked by Tools/Dunes, one tile in every span of metres. Each corner of
// a triangular lattice turns its own piece of the tile along the given heading,
// so no part returns and the crests bend around a slope. Counts divide the
// lattice span evenly on both axes. Returns slope and height.
float3 Grains(TEXTURE2D_PARAM(tile,tileSampler), DunePoint p, float2 dx, float2 dy, float2 heading, float stray,
    float2 span, int2 count)
{
    float2 pitch = DuneSpan/count, m = p.uv*DuneSpan;
    float2 at = p.uv*count;
    at.x -= .5*at.y;
    int2 base = int2(p.cell.x*count.x-p.cell.y*(count.y/2),p.cell.y*count.y);
    float2 f = floor(at), t = at-f;
    bool upper = t.x+t.y>1;
    float3 weight = upper ? float3(t.x+t.y-1,1-t.x,1-t.y) : float3(1-t.x-t.y,t.x,t.y);
    float3 sum = 0;
    float total = 0;
    [loop] for (int k=0; k<3; ++k)
    {
        int2 corner = upper ? int2(k!=1,k!=2) : int2(k==1,k==2);
        int2 id = (int2)f+corner;
        float2 d = m-float2(id.x+.5*id.y,id.y)*pitch;
        uint h = DuneCell(base+id,1 << 12);
        float2 way = heading+stray*(float2(DuneHash(h+3),DuneHash(h+4))-.5);
        way /= max(.2,length(way));
        float2 side = float2(-way.y,way.x), scale = 1/span;
        float4 tap = SAMPLE_TEXTURE2D_GRAD(tile,tileSampler,
            float2(dot(d,way),dot(d,side))*scale+float2(DuneHash(h+1),DuneHash(h+2)),
            .7*float2(dot(dx,way),dot(dx,side))*scale,.7*float2(dot(dy,way),dot(dy,side))*scale);
        // The higher crest wins the seam. A plain mix would blur all three.
        float w = pow(weight[k]*(.55+tap.b),9);
        tap.rg -= .5;
        sum += w*float3(way*tap.r+side*(tap.g*span.x/span.y),tap.b);
        total += w;
    }
    return sum/total;
}

// Gravity bends the hop of a grain downhill.
float3 Ripples(DunePoint p, float2 dx, float2 dy, float2 slope, float size, int2 count)
{
    return Grains(TEXTURE2D_ARGS(_SandRipples,sampler_SandRipples),p,dx,dy,_DuneWind.xy-1.15*slope,.22,size*float2(4.5,7),count);
}

// Quartz faces that happen to mirror the sun, one pixel at most and only within
// a few strides. Two cell sizes cross-fade with distance, so none swims.
float Glints(DunePoint p, float3 n, float3 l, float3 v, float footprint, float dist)
{
    float lobe = pow(saturate(dot(n,normalize(l+v))),22)*(1-smoothstep(3,7,dist));
    if (lobe<.02) return 0;
    float level = log2(max(.0011,footprint)/.0011), first = floor(level), sum = 0;
    [loop] for (int k=0; k<2; ++k)
    {
        float size = .0011*exp2(first+k);
        int2 c = (int2)floor(p.uv*(DuneSpan/size));
        uint h = DuneCell(c,4096)+(uint)(first+k)*77u+_DuneSeed;
        float bright = DuneHash(h+5);
        sum += (k==0 ? 1-level+first : level-first)*step(1-.0022*lobe,DuneHash(h))*bright*bright;
    }
    return sum*lobe;
}

// A bed keeps its tone across the whole massif. Finer laminae fade as they
// shrink below a pixel.
float Lamina(float b, float seed)
{
    float i = floor(b), f = b-i;
    f *= f*(3-2*f);
    float2 h = frac(sin(float2(i,i+1)*12.9898+seed)*437.585);
    return lerp(h.x,h.y,f);
}

float3 Beds(float b, float footprint)
{
    float2 seen = 1-smoothstep(float2(.12,.03),float2(.55,.14),footprint);
    return float3(Lamina(b/3.4,1),lerp(.5,Lamina(b/.9,7),seen.x),lerp(.5,Lamina(b/.21,13),seen.y));
}

struct RockFace
{
    float3 albedo, normal;
    float shade;
};

RockFace Sandstone(DunePoint p, float y, float3 n, float level, float shift, float loose, float3 sun, float footprint)
{
    RockFace o;
    float2 m = p.uv*DuneSpan;
    float up = min(n.y,level), steep = 1-smoothstep(.45,.86,n.y);
    float bend = 5*(DuneNoise(p,16,21)-.5)+1.3*(DuneNoise(p,128,22)-.5);
    // A fallen block kept the beds of the cliff it came from.
    float b = y+bend+shift;
    float3 beds = Beds(b,footprint);
    // No band keeps its strength all the way along a cliff.
    float tone = lerp(.5,dot(beds,float3(.44,.34,.22)),.5+.5*smoothstep(.25,.7,DuneNoise(p,32,28)));
    float mip = log2(max(1,footprint*14));
    // Periods divide the lattice span, so the texture closes at its seam.
    float4 block = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        float3(m*(160/DuneSpan),y/21)+.05*beds.zyx,mip);
    float4 chip = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
        float3(m.yx*(720/DuneSpan),y/3.1)+.07*block.arg,mip+2);
    float joint = 1-smoothstep(.015,.085,block.b), crack = 1-smoothstep(.02,.10,chip.b);

    // Whole formations differ in colour: rust below, buff and grey toward the top.
    float formation = Lamina((b+9*DuneNoise(p,8,23))/31,3);
    float3 rock = lerp(float3(.250,.112,.053),float3(.390,.200,.096),smoothstep(.22,.70,tone+.34*(block.r-.5)));
    rock = lerp(rock,lerp(float3(.360,.200,.100),float3(.520,.318,.160),tone),.80*smoothstep(.52,.80,formation));
    rock = lerp(rock,float3(.47,.285,.155),.45*smoothstep(.66,.90,.55*beds.x+.45*beds.y));
    // Soft beds weather to an even slope of their own dust.
    float soft = smoothstep(.50,.74,up);
    rock = lerp(rock,float3(.430,.232,.112)*(.72+.56*tone),.62*soft);
    // Manganese varnish hangs below a few old ledges and leaves most of the
    // wall clean.
    float old = smoothstep(.60,.76,.6*DuneNoise(p,64,24)+.4*DuneNoise(p,32,25));
    [branch] if (old*steep>0)
    {
        float4 streak = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
            float3(m*(430/DuneSpan),y/70),log2(max(1,footprint*14)));
        float run = frac(b/11.3+.6*streak.a);
        rock = lerp(rock,float3(.075,.040,.027),.45*old*steep*smoothstep(.42,.72,streak.r+.3*(chip.r-.5))*run);
    }
    // Fresh breaks on a loose block are paler than the weathered wall.
    rock = lerp(rock,float3(.470,.262,.135)*(.70+.6*tone),.42*loose);
    rock *= .78+.44*chip.a;
    // Scanned grain at arm's length and again at the size of a wall. The mesh
    // can stand steeper than the maps, so the steeper of the two picks the plane.
    float3 to = normalize(float3(n.x,up,n.z)+float3(1e-3,0,1e-3));
    to *= to;
    to *= to;
    to /= to.x+to.y+to.z;
    float2 turn = 0;
    [unroll] for (int k=0; k<3; ++k)
    {
        float tiles = k==0 ? 720 : k==1 ? 163 : 2600, seen = 1-smoothstep(.4,1.6,footprint*tiles/DuneSpan*42);
        [branch] if (seen<=0) continue;
        float3 q = float3(m.x*tiles/DuneSpan,(y+.3*bend+shift)*tiles/DuneSpan*lerp(1.7,1,loose),m.y*tiles/DuneSpan);
        float grain = dot(float3(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.zy).g,
            SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.xz).g,SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.xy).g),to);
        rock *= lerp(1,clamp(grain/.052,.5,1.6),seen*(k==1 ? .45 : .60-.20*loose));
        turn += seen*(1-.35*loose)*((SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.zy).rg-.5)*to.x+(SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.xz).rg-.5)*to.y
            +(SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.xy).rg-.5)*to.z);
    }
    o.shade = (1-.55*joint*(1-smoothstep(.10,.5,footprint)))*(1-.35*crack*(1-smoothstep(.02,.10,footprint)));

    // Hard beds stand proud, so a face turns to the ground below each of them.
    float e = max(.10,footprint);
    float3 rise = Beds(b+e,footprint)-Beds(b-e,footprint);
    float lip = dot(rise,float3(1.25,.50,.12))/(2*e);
    n.y -= steep*clamp(lip,-1.1,1.3);
    o.shade *= 1-.42*steep*saturate(lip);
    float2 rough = (block.ar-.5)*.55+(chip.ra-.5)*(.95*(1-smoothstep(.02,.16,footprint)));
    n += float3(rough.x+.9*turn.x,.35*(chip.g-.5)+.9*turn.y,rough.y+.9*turn.x);
    o.normal = normalize(n);

    // Rubble covers the apron, and sand lies on every level ledge.
    Litter litter = (Litter)0;
    litter.tone = litter.shade = 1;
    float patches = .55*DuneNoise(p,256,26)+.45*DuneNoise(p,1024,27)+.4*(block.a-.5);
    float apron = smoothstep(.62,.80,n.y)*smoothstep(.40,.66,patches);
    [loop] for (int s=0; s<2; ++s)
        Stones(litter,s==0 ? m : m+5.1,s==0 ? .52 : .21,(s==0 ? .45 : .40)*apron,sun.xz/max(.2,sun.y),footprint);
    o.normal = normalize(o.normal-float3(litter.slope.x,0,litter.slope.y));
    rock = lerp(rock,rock*(.55+.45*litter.tone.x),litter.stone);
    float drift = .85*smoothstep(.80,.965,up)*smoothstep(.34,.62,1-patches+.35*(block.g-.5)+.5*smoothstep(.93,.99,up))*(1-litter.stone);
    o.albedo = lerp(rock,float3(.540,.262,.082),drift);
    o.shade *= litter.shade;
    return o;
}

struct SandScene
{
    float3 normal;     // Of the mesh, where it knows more than the maps
    float form;        // Share of that normal: craters and loose blocks
    float block, lap;  // 1 on a loose block, and how far sand covers it there
    float shift;       // Metres between its beds and those of the cliff
    float3 view, sun;  // Unit vectors, east up north
    float dist, height;
    float shadow, ao;
    float4 scar;
    Impression tread;
    float3 relief;     // Comes back with every ripple and print in it, for the lamps
};

float3 ShadeSand(DuneSample dune, float2 arc, float2 dx, float2 dy, inout SandScene s)
{
    DunePoint p = DuneAt(arc);
    float2 m = p.uv*DuneSpan, wind = _DuneWind.xy;
    float footprint = s.dist*PixelSpread();
    float3 base = normalize(lerp(float3(-dune.slope.x,1,-dune.slope.y),s.normal/max(.2,s.normal.y),s.form));
    float2 slope = -base.xz/max(.2,base.y);
    // Sand feathers out over rough ground instead of ending on a contour.
    float ragged = .35*DuneNoise(p,1024,34)+.65*DuneNoise(p,4096,35);
    float cover = lerp(dune.cover,s.lap,s.block);
    cover = smoothstep(.22,.78,cover+3.2*cover*(1-cover)*(ragged-.5));
    float3 n = base, albedo = 0, l = s.sun;
    float shade = 1, glint = 0, veil = 0, rough = 0;

    [branch] if (cover>0)
    {
        float steep = length(slope), fall = -dot(slope,wind);
        float patchy = DuneNoise(p,256,32);
        // Sand slides only past the angle of repose. Its edge follows the tongues.
        float slip = smoothstep(-.035,.035,steep-.50+.13*(ragged-.5))*smoothstep(-.12,.18,fall)*(1-s.block);
        // Three sizes together hide the squares of the lattice.
        float broad = .44*DuneNoise(p,16,31)+.33*DuneNoise(p,32,36)+.23*DuneNoise(p,128,37);
        broad = saturate(.5+1.35*(broad-.5));
        // Nor has the wind reached sand that was turned over just now.
        float calm = (1-slip)*(1-smoothstep(.50,.62,steep))*(1-s.scar.a);
        float2 g = slope;
        float crest = .5;
        // Each size of ripple gives way to its mean before it is finer than a
        // pixel: a little darker, and rougher to the light.
        float seen = 1-smoothstep(.018,.085,footprint), strength = calm*(.75+1.0*smoothstep(.25,.75,patchy));
        rough = strength*(1-seen);
        // Whatever stood here has pressed the ripples flat.
        float trod = smoothstep(0,.7,s.tread.packing);
        [branch] if (seen*calm>0)
        {
            float3 ripple = Ripples(p,dx,dy,slope,1,int2(640,740));
            float keen = strength*seen*(1-trod);
            // The lee of a ripple is short and steep.
            float along = dot(ripple.xy,wind);
            g += (ripple.xy+wind*(.80*min(0,along)))*keen*lerp(1.12,1.70,smoothstep(.004,.02,footprint));
            crest = lerp(.5,ripple.z,keen);
        }
        // Coarse grains gather into longer waves, tallest where the wind is slow.
        float trough = calm*(1-smoothstep(.05,.17,steep))*smoothstep(.40,.66,.6*broad+.4*DuneNoise(p,64,33));
        float wide = calm*(1-trod)*(1-smoothstep(.10,.50,footprint))*lerp(.26+.28*patchy,.95,trough);
        [branch] if (wide>0)
        {
            float3 wave = Ripples(p,dx,dy,slope,14,int2(54,62));
            g += wave.xy*wide;
            crest = lerp(crest,wave.z,.5*wide);
        }
        // Low swells keep the texture of the wind on dunes a kilometre away.
        float swell = calm*(1-smoothstep(.5,2.2,footprint));
        [branch] if (swell>0)
        {
            float3 wave = Ripples(p,dx,dy,slope,64,int2(12,14));
            g += wave.xy*(.26*swell);
            crest = lerp(crest,wave.z,.22*swell);
        }
        // Dry avalanches run down the slip face in overlapping tongues.
        [branch] if (slip>0)
        {
            float clear = 1-smoothstep(.05,.30,footprint);
            float3 slide = Grains(TEXTURE2D_ARGS(_SandSlides,sampler_SandRipples),p,dx,dy,-slope/max(.2,steep),.10,20.48,int2(76,88));
            g += slide.xy*(1.25*slip*clear*(1-trod));
            crest = lerp(crest,slide.z,.5*slip*clear);
        }
        // Pebbles left behind where the sand has blown away.
        Litter lag = (Litter)0;
        lag.tone = lag.shade = 1;
        float bare = (1-s.block)*(1-smoothstep(.10,.24,steep))*smoothstep(.40,.86,.62*(1-broad)+.38*patchy+.25*(1-dune.cover));
        [branch] if (bare>0 && footprint<.3)
        {
            float2 low = l.xz/max(.2,l.y);
            Stones(lag,m+7.7,.19,.10*bare,low,footprint);
        }
        // Prints and stones are finer than the slope of the dune.
        g += lag.slope+s.tread.slope;

        float3 sand = lerp(float3(.455,.208,.060),float3(.625,.312,.100),saturate(.30+.70*broad-.10*bare+.25*slip));
        sand *= (.90+.20*crest)*(.94+.12*patchy)*(1-.05*rough);
        [branch] if (footprint<.004)
        {
            float grain = DuneHash(DuneCell((int2)floor(m/.0011),4096));
            sand *= 1+(grain-.5)*.62*(1-smoothstep(.0006,.004,footprint));
        }
        // Damp sand lies a hand below the surface.
        sand *= 1-.14*saturate(-s.tread.height*26);
        sand = lerp(sand,lerp(float3(.130,.066,.038),float3(.42,.25,.135),saturate(.9*lag.tone.x-.35)),lag.stone);
        n = normalize(float3(-g.x,1,-g.y));
        albedo = sand;
        shade *= lag.shade*lerp(1,.80+.4*crest,.5*(1-lag.stone));
        glint = Glints(p,n,l,s.view,footprint,s.dist)*(1-lag.stone);
        // A strong wind carries a knee-high sheet of grains in long threads.
        float speed = length(_SandTransport.xy), lift = smoothstep(11,19,speed)*saturate(1-3*_RainAmount);
        [branch] if (lift>0)
        {
            float2 flow = _SandTransport.xy/speed;
            float2 offset = arc-_GroundObserver.xz;
            float2 q = _SandTransport.zw+float2(dot(offset,flow),dot(offset,float2(-flow.y,flow.x)));
            float4 thread = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                float3(q.x/31,q.y/3.1+.4*broad,.13),log2(max(1,footprint*30)));
            float4 gust = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,float3(q/210,.61),0);
            veil = lift*smoothstep(.47,.74,.62*thread.r+.38*gust.g)*(1-slip)
                *saturate(.35+1.6*(1-abs(s.view.y)))*smoothstep(1.5,9,s.dist);
        }
    }
    [branch] if (cover<1)
    {
        RockFace rock = Sandstone(p,s.height,base,s.normal.y,s.shift,s.block,l,footprint);
        // Steel grinds a ledge to pale dust, which Footprints marks as less than no packing.
        rock.albedo *= 1+1.7*saturate(-s.tread.packing);
        n = normalize(lerp(rock.normal,n,cover));
        albedo = lerp(rock.albedo,albedo,cover);
        shade = lerp(rock.shade,shade,cover);
    }
    albedo = lerp(albedo,s.scar.rgb,s.scar.a);
    s.relief = n;

    // Rough grains return light toward the lamp, which keeps the terminator of
    // a dune firm (Oren and Nayar 1994, in the form of Fujii 2012).
    float nl = saturate(dot(n,l)), nv = saturate(dot(n,s.view));
    float back = dot(l,s.view)-nl*nv;
    float direct = nl*(.99+(.42+.10*rough)*(back>0 ? back/max(.05,max(nl,nv)) : back));
    float sun = min(dune.sun,s.shadow)*s.tread.sun;
    float3 beam = _MainLightColor.rgb;
    float3 color = albedo*beam*max(0,direct)*sun*lerp(1,shade,.55);
    color += beam*sun*glint*float3(.95,.76,.50);
    float3 day = GroundLight();
    // Sunlit walls close to one another light the hole between them.
    float sky = dune.sky*lerp(1,s.tread.sky,.48)*s.ao;
    color += albedo*day*float3(.37,.44,.55)*(sky*(.62+.38*n.y)*shade);
    // Sunlit sand fills its own shadows with warm light.
    float3 warm = beam*saturate(l.y)*float3(.40,.205,.08);
    color += albedo*warm*(s.ao*(.09+.55*(1-dune.sky)+.45*(1-n.y)))+albedo*beam*(saturate(l.y)*.10*(1-s.tread.sun));
    color = lerp(color,float3(.41,.235,.105)*(beam*(.42*lerp(.35,1,sun))+day*.30),.55*veil);
    return color;
}
#endif
