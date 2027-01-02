#ifndef HELIOPAUSE_STRATA
#define HELIOPAUSE_STRATA

// The ground below the surface, as Strata.cs defines it. Bodies of ore in a cut
// wall come from Outcrop.hlsl, at the place that they occupy in the planet.
float _Placer;
float _CutProfile; // GroundTool.Profile: Today, Basalt, Deep
#include "TubeRoof.hlsl"

// Integrate the lit part of the sight line in the damp air below the vault.
float TubeLight(float3 q, float3 view, float dist, float3 sun)
{
    float span = min(16,dist);
    float sum = 0;
    [loop] for (int j=0;j<8;j++)
    {
        float3 sampleAt = q+view*(dist-span*((j+.5)/8));
        sum += ThroughRoof(sampleAt,sun)*smoothstep(0,.5,-sampleAt.y)*smoothstep(-7,-5,sampleAt.y);
    }
    return sum*span/8;
}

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

// Metres that the ground here was raised. A dug wall lies below all of its own
// depth, and what somebody poured is a bank wherever it lies.
float Raised(float4 ground)
{
    return Dug(ground) ? lerp(-ground.x,1,ground.w) : ground.w;
}

// How much of a pixel has been cut or poured rather than left alone.
float CutShare(float4 ground)
{
    return !Dug(ground) ? 0 : saturate(max(smoothstep(.01,.035,abs(ground.x)),ground.w));
}

// The turf ends in clods. Depth runs straight across each triangle, so a fixed
// depth would draw the teeth of the mesh along the rim.
float CutRim(float4 ground, float3 local)
{
    float share = CutShare(ground);
    [branch] if (share>0 && ground.x>0 && ground.x<.10 && ground.w<1)
    {
        float ends = .012+.068*smoothstep(.25,.75,CrumbInside(local/.09).w);
        share = max(smoothstep(ends-.006,ends+.014,ground.x),ground.w);
    }
    return share;
}

// Broken rock has flat faces. Take them from the triangle itself, since a
// normal shared between vertices would round every edge. Near the eye the
// beds and facets of FindCut break the rock, and the long edges of the mesh would
// stand as seams between them.
void CutFacet(inout float3 n, float3 face, float4 ground, inout half4 cover, float share, float dist)
{
    float rock = smoothstep(-.05,.10,ground.x-ground.y)*(1-ground.w);
    if (dot(face,n)<0) face = -face;
    n = normalize(lerp(n,face,lerp(.2,.8,smoothstep(2,7,dist))*rock*share));
    cover = lerp(cover,half4(0,rock,.35*rock,1-rock),share);
}

float4 CutGrain(float3 p, float cell, float footprint)
{
    return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p/cell,log2(max(1,footprint*128/cell)));
}

// Soil by depth, then the rock with its beds and joints, then what is wet.
CutGround FindCut(float3 p, float3 local, float4 ground, float3 n, float texel, float dist, half4 cuttings, float2 column)
{
    CutGround o;
    o.bump = 0;
    float footprint = dist*1.25/max(1,_ScreenParams.y);
    float4 broad = CutGrain(local,8,footprint), middle = CutGrain(local.zxy,2,footprint);
    float4 grain = CutGrain(local.yzx+.11*middle.r,.5,footprint);
    // GroundContour marks the exposed lid and bell with negative thickness.
    if (ground.y<0)
    {
        float frost = 1-smoothstep(.1,1.3,ground.x+.18*(middle.g-.5));
        o.albedo = lerp(float3(.045,.125,.165),float3(.54,.72,.79),frost)*(.72+.36*broad.b+.2*grain.r);
        o.gloss = lerp(.72,.32,frost);
        o.bump = .08*(grain.rgb-.5);
        return o;
    }
    float biome = Biome(_WorldVariant);
    // Keep ground.xy intact for the ore and contact passes. Only the
    // wall measures from the old surface, as GroundLedger.LayerAt does.
    bool layered = _CutProfile>.5 && Dug(ground) && ground.w<1;
    float depth = layered ? ground.x-column.y : ground.x;
    float loose = layered ? column.x : ground.y;
    float level = depth+.30*(broad.r-.5)+.14*(middle.g-.5);

    // The same loam that the turf grows in, then paler and stonier earth.
    float tone = (.34+1.35*texel)*(.70+.34*grain.r+.34*middle.r);
    float3 humus = lerp(float3(.052,.036,.023),float3(.096,.045,.022),biome);
    float3 earth = lerp(float3(.122,.088,.052),float3(.240,.092,.040),biome);
    float3 clay = lerp(float3(.176,.138,.089),float3(.315,.150,.070),biome);
    float deep = level/max(.2,loose);
    float3 soil = lerp(humus,earth,smoothstep(.10,.34,level));
    soil = lerp(soil,clay,smoothstep(.40,.80,deep))*tone;
    // Keep the horizons tied to the actual loose layer. Small variations in
    // the cut expose pockets of gravel at the change from loam to clay.
    float detail = (1-smoothstep(1.4,2.4,dist))*(1-ground.w);
    float horizon = deep+.07*(grain.r-.5);
    float gravel = detail*(1-smoothstep(.10,.31,abs(horizon-.60)));
    float3 profile = lerp(.68*humus,earth,smoothstep(.15,.21,level));
    profile = lerp(profile,1.24*clay,smoothstep(.54,.62,horizon));
    soil = lerp(soil,profile*tone,detail);
    float stony = smoothstep(.25,1,deep)*(1-ground.w)+.55*ground.w;
    Buried rubble = (Buried)0;
    rubble.tone = rubble.shade = 1;
    // Pockets of broken gravel in the upper soil. Let the small chips
    // thin out before the bedrock and keep the large buried stones round.
    float lip = (1-ground.w)*(1-smoothstep(.12,.46,depth))*(1-smoothstep(.55,.95,deep));
    float chips = lip*lerp(.45,1,smoothstep(.28,.68,broad.g));
    const float3 sizes = float3(.075,.23,.61);
    float3 shares = float3(.10+.22*stony,.03+.25*stony,.16*stony*stony)+chips*float3(.52,.38,0);
    shares = saturate(shares+detail*float3(.32,.16,.04)+gravel*float3(.40,.54,.24));
    // Stones lie in nests and in bands, with nearly clean soil between them.
    // None of the large ones are left in the topsoil.
    float nest = smoothstep(.38,.62,.6*middle.b+.4*broad.b);
    float band = smoothstep(-.2,.8,sin(8*level+5*broad.g));
    shares = saturate(shares*float3(lerp(.35,2.1,nest),lerp(.12,1.7,nest*band),lerp(.15,1,band)*smoothstep(.20,.60,depth)));
    // The loose layer ends in a ragged line on the bedrock.
    float solid = smoothstep(-.05,.05,depth-loose+.16*(middle.g-.5)+.10*(grain.g-.5))*(1-ground.w);
    [branch] if (solid<1)
    {
        [loop] for (int k=0; k<3; ++k)
            BuriedStones(rubble,local,sizes[k],shares[k],footprint,grain.b-.5);
        // The bedrock covers a stone or it does not. Half of each is a ghost.
        solid = lerp(solid,smoothstep(.45,.55,solid),rubble.stone);
    }
    float3 slate = lerp(float3(.150,.150,.142),float3(.27,.165,.095),biome)*(.45+1.1*texel);
    soil = lerp(soil*rubble.shade,slate*rubble.tone,rubble.stone);
    // Roots reach half a metre down.
    float root = (1-smoothstep(.010,.035,abs(broad.a+.35*middle.r-.67)))*(1-smoothstep(.15,.65,depth));
    soil = lerp(soil,float3(.105,.074,.043)*tone,.55*root);

    // Match LayerBelow. Break the contacts over a few centimetres with
    // the same grain that cuts across the beds, without moving the mesh.
    float weathering = saturate(loose*.5);
    float belowCover = depth-loose+.12*(middle.g-.5)+.06*(grain.g-.5);
    float firm = layered ? smoothstep(.94,1.06,belowCover-weathering) : 0;
    float dense = layered && _CutProfile>1.5 ? smoothstep(3.94,4.06,belowCover-2*weathering) : 0;
    float weathered = layered ? 1-firm : 0;
    CutBeds beds = (CutBeds)0;
    beds.sheet = .5;
    beds.tone = 1;
    [branch] if (solid>0)
    {
        // Bend the beds gently and roughen the cracks by a few millimetres only.
        // More would tear every edge into scraps.
        const float3x3 dip = float3x3(.71,-.09,.69, .125,.98,-.075, -.66,.16,.73);
        float3 along = mul(dip,local)+.10*(broad.gbr-.5)+.03*(middle.rgb-.5)+.010*(grain.rgb-.5);
        float joints = smoothstep(.35,.65,middle.b);
        joints = lerp(joints,1,.65*weathered)*(1-.92*dense);
        beds = FindCutBeds(along,joints,footprint);
        beds.lean = mul(beds.lean+.30*RockFacets(along*float3(1,1.6,1),.27,footprint),dip);
    }
    float bright = .2+.35*beds.sheet+.45*broad.r;
    float3 rock = lerp(float3(.128,.135,.140),float3(.245,.238,.218),bright);
    rock = lerp(rock,lerp(float3(.21,.085,.036),float3(.38,.23,.12),bright),biome)*_RockMinerals.rgb;
    rock *= (.57+.75*texel)*(.77+.22*grain.r)*(.83+.23*middle.a)*beds.tone;
    // The top metre of the bedrock has rotted along its joints.
    float rotten = 1-smoothstep(.1,1.5,level-loose);
    rock = lerp(rock,rock*float3(1.45,1.08,.72)+.02,rotten*(.35+.5*middle.g));

    // Oxidised, pitted faces give way to clean blue-grey facets. The
    // lowest beds have tight joints and a fine, dark fracture surface.
    rock *= 1+weathered*float3(.36,.04,-.22);
    rock *= lerp(1,float3(.56,.66,.78),firm)*lerp(1,float3(.38,.40,.45),dense);
    rock *= 1-(.72-.32*dense)*beds.crack;
    beds.lean *= 1+.32*weathered-.38*dense;
    o.albedo = lerp(soil,rock,solid);
    o.gloss = lerp(.02,.16+.07*firm+.09*dense,solid);
    o.bump = .75*rubble.lift*(1-solid)+.85*beds.lean*solid;

    // Stagger the lips of successive Soil Hose scoops. Distance across the
    // ground bends each lip down in the middle, even as the wall turns.
    float scoops = smoothstep(.04,.15,depth)*(1-smoothstep(.76,.97,abs(n.y)))
        *(1-solid)*(1-rubble.stone)*(1-ground.w)*(1-smoothstep(3,6,dist));
    [branch] if (Dug(ground) && scoops>0)
    {
        float2 uv = local.xz/.56+.18*(broad.gb-.5);
        float2 a = frac(uv)-.5, b = frac(uv+.5)-.5;
        float2 bend = float2(dot(a,a),dot(b,b))*.20;
        float d = depth+.075*(broad.r-.5)+.032*(middle.g-.5)+.012*(grain.g-.5);
        float2 lips = (frac((d+bend)/.40+float2(.5,0))-.5)*.40;
        float edge = abs(lips.x)<abs(lips.y) ? lips.x : lips.y;
        // A broad light face above a short, dark undercut reads through the grit.
        float crest = 1-smoothstep(.006,.047,abs(edge+.023));
        float shade = smoothstep(-.008,.008,edge)*(1-smoothstep(.008,.063,edge));
        o.albedo *= 1+scoops*(.32*crest-.62*shade);
        o.bump.y += scoops*(.24*crest-.32*shade);
    }

    [branch] if (detail>0)
    {
        // Crumbs catch raking light even between stones. Finer grit is
        // filtered out first. In rock they stay faint: strong specks with
        // hard edges read as camouflage.
        // The lattice is turned so that no wall runs along it.
        const float3x3 turn = float3x3(.36,.48,-.8,-.8,.6,0,.48,.64,.6);
        float3 turned = mul(turn,local);
        float4 crumbs = CrumbInside(turned/.018+.37*middle.r);
        float4 grit = CrumbInside(turned.zxy/.005+.42*grain.g);
        float fine = 1-smoothstep(.0015,.004,footprint);
        float interstitial = 1-rubble.stone*(1-solid);
        // Stones are pitted by the same grit, at half its depth.
        float pitted = 1-.5*rubble.stone*(1-solid);
        float coarse = 1+solid*(.65*weathered-.38*firm-.45*dense);
        float3 slope = mul(.34*coarse*crumbs.xyz+.23*fine*grit.yzx,turn)*pitted;
        float2 speck = float2(crumbs.w,grit.w)-.5;
        float shade = 1+pitted*(.76*lerp(1,.3,solid)*coarse*speck.x+.56*lerp(1,.6,solid)*fine*speck.y);
        // Fine exposed roots trail down through the dark cap.
        if (abs(n.y)<.62 && depth<.55)
        {
            float4 fibre = CrumbInside(local*float3(19,3,19)+.56*middle.r);
            float strand = (1-smoothstep(.012,.055,abs(fibre.w-.5)))*
                (1-smoothstep(.12,.55,depth))*interstitial*(1-solid);
            o.albedo = lerp(o.albedo,float3(.29,.17,.078)*tone,strand*detail);
            slope += strand*sign(fibre.w-.5)*float3(fibre.x,0,fibre.z);
        }
        o.albedo *= lerp(1,shade,detail);
        o.bump -= detail*slope;
    }
    // Only what leans along the wall turns its normal.
    o.bump -= n*dot(n,o.bump);

    // Heavy grains lie where the old water left them, on top of the rock.
    float lens = _Placer*smoothstep(-.42,-.30,depth-loose)*(1-solid)*(1-ground.w);
    float lamina = smoothstep(.35,.65,frac((depth-loose)*17+.8*middle.r));
    o.albedo = lerp(o.albedo,lerp(float3(.030,.028,.034),earth,lamina)*(.6+.8*grain.r),lens*.85);
    float fleck = smoothstep(.80,.86,CutGrain(local.zyx,.125,footprint).g)*lens*(1-lamina);
    o.albedo = lerp(o.albedo,float3(.80,.50,.12),fleck);
    o.gloss = lerp(o.gloss,.7,fleck);

    // Poured ground is a mixture of all that came out of the hole.
    float3 mixed = lerp(earth,clay,middle.r)*.92;
    // RGB is premultiplied by the share of coloured fill at this pixel.
    mixed = (mixed*(1-cuttings.a)+cuttings.rgb)*tone;
    mixed = lerp(mixed*rubble.shade,slate*rubble.tone,rubble.stone);
    o.albedo = lerp(o.albedo,mixed,ground.w);

    // Rain sinks through the soil, meets the rock and runs out along that
    // line and down the wall below it.
    float wall = 1-smoothstep(.35,.85,abs(n.y));
    float thread = CutGrain(float3(local.x,local.y*.16,local.z),4,footprint).r;
    float below = depth-loose;
    float seep = wall*smoothstep(-.10,.10,below)*exp2(-max(0,below)*.45)*smoothstep(.38,.70,.7*thread+.3*broad.a+.12*middle.g);
    float sump = smoothstep(.75,.95,n.y)*smoothstep(.45,.62,broad.g)*smoothstep(.6,2,depth)*.55;
    float wet = saturate(max(seep,sump)+.35*smoothstep(1,7,depth)*middle.g+.3*_RainAmount*(1-solid)*saturate(n.y));
    o.albedo *= 1-.42*wet;
    o.gloss = max(o.gloss,wet*(.45+.45*seep));
    return o;
}
#endif
