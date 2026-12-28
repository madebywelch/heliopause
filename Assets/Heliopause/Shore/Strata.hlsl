#ifndef HELIOPAUSE_STRATA
#define HELIOPAUSE_STRATA

// The ground below the surface, as Strata.cs defines it. A vein is evaluated
// per pixel at the place it occupies in the planet. Nothing is painted on.
int _LodeCount;
float4 _LodePlace[8];   // Ship-centred metres, height above datum, half thickness
float4 _LodePlane[8];   // Normal and seed
float4 _LodeKind[8];    // Reach and ore
float _Placer;

struct CutGround
{
    float3 albedo;
    float3 bump;    // Added to the normal
    float gloss;
};

float OpenSky(float4 ground)
{
    if (!Dug(ground)) return 1;
    float open = saturate(4-ground.z);
    // Lit walls pass some light on to the ones that see less of the sky.
    return max(.002,min(1,1.3*pow(open,.7)));
}

// How much of a pixel has been cut or poured rather than left alone.
float CutShare(float4 ground)
{
    return !Dug(ground) ? 0 : saturate(max(smoothstep(.02,.09,abs(ground.x)),ground.w));
}

// Broken rock has flat faces. Take them from the triangle itself, since a
// normal shared between vertices would round every edge.
void CutFacet(inout float3 n, float3 face, float4 ground, inout half4 cover, float share)
{
    float rock = smoothstep(-.05,.10,ground.x-ground.y)*(1-ground.w);
    if (dot(face,n)<0) face = -face;
    n = normalize(lerp(n,face,.8*rock*share));
    cover = lerp(cover,half4(0,rock,.35*rock,1-rock),share);
}

// The sheet bends by 1.8 m at most. Leave before the sines where it cannot be.
bool LodeFar(int i, float3 q, float spread)
{
    return any(abs(q)>_LodeKind[i].x) || abs(dot(q,_LodePlane[i].xyz))>1.9+spread;
}

float LodeAcross(int i, float3 q, out float thickness, out float2 uv)
{
    float4 plane = _LodePlane[i];
    float3 along = normalize(cross(plane.xyz,float3(.31,.12,.94))), down = cross(plane.xyz,along);
    float u = dot(q,along), v = dot(q,down), seed = plane.w;
    float bend = 1.1*sin(u*.071+seed*6)+.55*sin(v*.113+u*.049+seed*17)+.16*sin(u*.53-v*.37+seed*29);
    float swell = .62+.38*sin(u*.19+seed*11)*sin(v*.157+seed*23)+.16*sin(u*.83+v*.61);
    thickness = _LodePlace[i].w*swell*(1-smoothstep(.72,1,length(float2(u,v))/_LodeKind[i].x));
    uv = float2(u,v);
    return dot(q,plane.xyz)-bend;
}

float4 Mineral(float3 p, float cell, float footprint)
{
    return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/cell,log2(max(1,footprint*128/cell)));
}

// Ore, the quartz around it and the rust that it leaves in the wall rock.
void Lodes(inout CutGround o, float3 p, float3 local, float depth, float fresh, float texel, float footprint)
{
    [loop] for (int i=0; i<min(_LodeCount,8); ++i)
    {
        float3 q = p-_LodePlace[i].xyz;
        if (LodeFar(i,q,_LodePlace[i].w+.8)) continue;
        float thickness;
        float2 uv;
        float across = LodeAcross(i,q,thickness,uv);
        if (thickness<.015) continue;
        float4 rough = Mineral(local,.8,footprint), broad = Mineral(local.zxy,4,footprint);
        float4 fine = Mineral(local.yxz+.05*rough.r,.25,footprint);
        float ragged = across+.16*(rough.r-.5)+.07*(fine.a-.5);
        float r = abs(ragged)/thickness;
        float halo = 1-smoothstep(1,1+(.10+.35*broad.g)/thickness,r+.5*(rough.a-.5));
        float body = 1-smoothstep(.93,1.03+footprint/thickness,r);
        float ore = _LodeKind[i].y;
        float weathered = 1-smoothstep(5,14,depth+6*(broad.r-.5));
        float shoot = .5+.5*sin(uv.x*.31+_LodePlane[i].w*31+.8*sin(q.y*.09));
        float rich = saturate(.16+.44*shoot+.4*saturate(depth/45));
        // Bands grew inward from both walls and broke up again and again. Ore
        // fills what was left open: strings along the bands, then pockets.
        float tone = .38+1.25*texel;
        float band = frac(r*2.6+.9*rough.r+.35*fine.r);
        float seam = smoothstep(.62,.80,band)*(1-smoothstep(.90,.99,band));
        float pocket = smoothstep(.60-.17*rich,.70-.15*rich,.42*rough.g+.30*fine.r+.16*broad.a+.12*texel+.13*seam);
        float3 gangue = lerp(float3(.385,.365,.325),float3(.235,.225,.205),smoothstep(.35,.65,fine.g))*tone;
        gangue = lerp(gangue,float3(.105,.105,.105)*tone,smoothstep(.56,.64,rough.a+.2*(fine.b-.5))*.8);
        float3 metal = float3(.31,.225,.080)*tone;
        float shine = .60;
        if (ore>5.5 && ore<6.5)
        {
            gangue = lerp(float3(.150,.050,.030),float3(.085,.050,.044),smoothstep(.3,.7,band))*tone*1.2;
            metal = float3(.085,.078,.083)*tone;
            shine = .5;
        }
        else if (ore<5.5 && ore>4.5)
        {
            float3 green = lerp(float3(.022,.120,.075),float3(.060,.190,.120),fine.a);
            green = lerp(green,float3(.018,.055,.150),smoothstep(.61,.68,broad.g+.25*(rough.r-.5)));
            metal = lerp(metal,green*(.55+.9*texel),weathered);
            shine = lerp(shine,.22,weathered);
        }
        else if (ore>6.5)
        {
            metal = float3(.70,.45,.12);
            pocket *= smoothstep(.58,.66,fine.g+.10*rich);
        }
        else pocket = 0;
        float3 rust = lerp(float3(.155,.074,.034),float3(.098,.036,.020),rough.g)*tone;
        o.albedo = lerp(o.albedo,rust,.75*halo*(1-body)*(.35+.65*weathered)*fresh);
        // Iron runs out of the vein and stains its own margin.
        gangue = lerp(gangue,rust*1.3,weathered*smoothstep(.55,.95,r+.6*(rough.b-.3))*.6);
        o.albedo = lerp(o.albedo,lerp(gangue,metal,pocket),body*fresh);
        o.gloss = lerp(o.gloss,lerp(.30,shine,pocket),body*fresh);
    }
}

// Soil by depth, then the rock with its beds and joints, then what is wet.
CutGround FindCut(float3 p, float3 local, float4 ground, float3 n, float texel, float dist)
{
    CutGround o;
    o.bump = 0;
    float footprint = dist*1.25/max(1,_ScreenParams.y);
    float4 broad = Mineral(local,8,footprint), middle = Mineral(local.zxy,2,footprint);
    float4 grain = Mineral(local.yzx+.11*middle.r,.5,footprint);
    float biome = Biome(_WorldVariant);
    float depth = ground.x, loose = ground.y;
    float level = depth+.30*(broad.r-.5)+.14*(middle.g-.5);

    // The same loam that the turf grows in, then paler and stonier earth.
    float tone = (.34+1.35*texel)*(.70+.34*grain.r+.34*middle.r);
    float3 humus = lerp(float3(.052,.036,.023),float3(.096,.045,.022),biome);
    float3 earth = lerp(float3(.122,.088,.052),float3(.240,.092,.040),biome);
    float3 clay = lerp(float3(.176,.138,.089),float3(.315,.150,.070),biome);
    float deep = level/max(.2,loose);
    float3 soil = lerp(humus,earth,smoothstep(.10,.34,level));
    soil = lerp(soil,clay,smoothstep(.40,.80,deep))*tone;
    // Stones sit in the bank, more of them towards the rock below. They lie
    // in the plane that faces the eye, since one from above would smear.
    float3 side = abs(n);
    bool flat = side.y>.62;
    bool facing = side.x>side.z;
    float2 plane = flat ? local.xz : facing ? local.zy : local.xy;
    float stony = smoothstep(.25,1,deep)*(1-ground.w)+.55*ground.w;
    Litter rubble = (Litter)0;
    rubble.tone = rubble.shade = 1;
    const float3 sizes = float3(.075,.23,.61), shares = float3(.10+.22*stony,.03+.25*stony,.16*stony*stony), aside = float3(0,3.1,-7.7);
    [loop] for (int k=0; k<3; ++k) BuriedStones(rubble,plane+aside[k],sizes[k],shares[k],footprint);
    float3 slate = lerp(float3(.150,.150,.142),float3(.27,.165,.095),biome)*(.45+1.1*texel);
    soil = lerp(soil*rubble.shade,slate*rubble.tone,rubble.stone);
    // Roots reach half a metre down.
    float root = (1-smoothstep(.010,.035,abs(broad.a+.35*middle.r-.67)))*(1-smoothstep(.15,.65,depth));
    soil = lerp(soil,float3(.105,.074,.043)*tone,.55*root);

    float bed = (.125*local.x+.98*local.y-.075*local.z)/.625+.05*(middle.r-.5)+.03*(grain.g-.5);
    float sheet = frac(sin(floor(bed)*12.9898)*43758.5453);
    float crossing = (.71*local.x-.09*local.y+.69*local.z)/.8+.07*(middle.g-.5), second = -.66*local.x+.16*local.y+.73*local.z+.07*(middle.a-.5);
    float3 joints = abs(frac(float3(bed,crossing,second))-.5);
    // From the distance and not from the neighbouring pixels. A derivative in
    // here would make every pixel of whole ground pay for this branch as well.
    float3 width = 1.5*footprint/float3(.625,.8,1);
    float3 line3 = smoothstep(.482-width,.497,joints)*(1-saturate(width*4));
    float joint = max(line3.x,.55*max(line3.y,line3.z)*step(.35,broad.g));
    float3 rock = lerp(float3(.128,.135,.140),float3(.245,.238,.218),sheet*.75+.25*broad.r);
    rock = lerp(rock,lerp(float3(.21,.085,.036),float3(.38,.23,.12),sheet),biome)*_RockMinerals.rgb;
    rock *= (.42+1.25*texel)*(.68+.40*grain.r)*(.72+.45*middle.a)*(1-.38*joint*smoothstep(.2,.7,middle.b+.5*grain.a));
    // The top metre of the bedrock has rotted along its joints.
    float rotten = 1-smoothstep(.1,1.5,level-loose);
    rock = lerp(rock,rock*float3(1.45,1.08,.72)+.02,rotten*(.35+.5*middle.g));

    float solid = smoothstep(-.06,.05,depth-loose)*(1-ground.w);
    o.albedo = lerp(soil,rock,solid);
    o.gloss = lerp(.02,.16,solid);
    float3 lift = flat ? float3(rubble.slope.x,0,rubble.slope.y) :
        facing ? float3(0,rubble.slope.y,rubble.slope.x) : float3(rubble.slope,0);
    o.bump = -.8*lift*(1-solid);

    // Heavy grains lie where the old water left them, on top of the rock.
    float lens = _Placer*smoothstep(-.42,-.30,depth-loose)*(1-solid)*(1-ground.w);
    float lamina = smoothstep(.35,.65,frac((depth-loose)*17+.8*middle.r));
    o.albedo = lerp(o.albedo,lerp(float3(.030,.028,.034),earth,lamina)*(.6+.8*grain.r),lens*.85);
    float fleck = smoothstep(.80,.86,Mineral(local.zyx,.125,footprint).g)*lens*(1-lamina);
    o.albedo = lerp(o.albedo,float3(.80,.50,.12),fleck);
    o.gloss = lerp(o.gloss,.7,fleck);

    // Poured ground is a mixture of all that came out of the hole.
    float3 mixed = lerp(earth,clay,middle.r)*tone*.92;
    mixed = lerp(mixed*rubble.shade,slate*rubble.tone,rubble.stone);
    o.albedo = lerp(o.albedo,mixed,ground.w);

    Lodes(o,p,local,depth,solid,texel,footprint);

    // Rain sinks through the soil, meets the rock and runs out along that
    // line and down the wall below it.
    float wall = 1-smoothstep(.35,.85,abs(n.y));
    float thread = Mineral(float3(local.x,local.y*.16,local.z),4,footprint).r;
    float below = depth-loose;
    float seep = wall*smoothstep(-.10,.10,below)*exp2(-max(0,below)*.45)*smoothstep(.38,.70,.7*thread+.3*broad.a+.12*middle.g);
    float sump = smoothstep(.75,.95,n.y)*smoothstep(.45,.62,broad.g)*smoothstep(.6,2,depth)*.55;
    float wet = saturate(max(seep,sump)+.35*smoothstep(1,7,depth)*middle.g+.3*_RainAmount*(1-solid)*saturate(n.y));
    o.albedo *= 1-.42*wet;
    o.gloss = max(o.gloss,wet*(.45+.45*seep));
    return o;
}

// What a vein does to the ground above it: rust and bleached stones along a
// line, with green stains where there is copper. It says look here, not what.
void Prospect(inout float3 albedo, inout float gloss, float3 p, float3 local, float dist)
{
    [loop] for (int i=0; i<min(_LodeCount,8); ++i)
    {
        float3 q = p-_LodePlace[i].xyz-float3(0,.4,0);
        if (LodeFar(i,q,_LodePlace[i].w*3+1.6)) continue;
        float thickness;
        float2 uv;
        float across = abs(LodeAcross(i,q,thickness,uv));
        if (thickness<.02) continue;
        float footprint = dist*1.25/max(1,_ScreenParams.y);
        float spread = 1-smoothstep(thickness+.2,thickness*3+1.6,across);
        if (spread<=0) continue;
        float4 broad = Mineral(local,8,footprint), rough = Mineral(local.zxy,1,footprint);
        float stain = spread*smoothstep(.34,.62,.5*broad.g+.5*rough.r+.35*spread);
        float3 rust = lerp(float3(.215,.095,.038),float3(.135,.045,.022),rough.g)*(.6+.7*rough.a);
        albedo = lerp(albedo,rust,.6*stain);
        float ore = _LodeKind[i].y;
        if (ore>4.5 && ore<5.5)
            albedo = lerp(albedo,float3(.050,.120,.082)*(.6+.8*rough.r),.45*spread*spread*smoothstep(.58,.70,broad.a+.25*(rough.g-.5)));
        if (ore<5.5 || ore>6.5)
        {
            // Quartz outlasts the rock around it and lies about as pale stones.
            Litter chips = (Litter)0;
            chips.tone = chips.shade = 1;
            [loop] for (int k=0; k<2; ++k)
                BuriedStones(chips,local.xz+(k==0 ? 9.3 : -5.1),k==0 ? .11 : .045,(k==0 ? .55 : .42)*spread,footprint);
            albedo = lerp(albedo*chips.shade,float3(.46,.44,.39)*chips.tone,chips.stone);
            gloss = lerp(gloss,.3,chips.stone);
        }
    }
}
#endif
