#ifndef HELIOPAUSE_OUTCROP
#define HELIOPAUSE_OUTCROP

// A hand's breadth of ore: bands, grains, crust, rust and the faces that throw
// the sun back. One path for every ore. The rows in Lodes.hlsl differ.
struct OreSkin
{
    float3 albedo, bump, metal, facet;
    float gloss, shine, skySpread, fire, resolved;   // Whether a pixel can hold a single face
    float folded;
};

float3 Hash3(float3 c)
{
    // The lattice repeats after a thousand grains, which keeps the products
    // exact enough for a stable fraction.
    c = frac(fmod(c,1024)*float3(.1031,.1030,.0973));
    c += dot(c,c.yxz+33.33);
    return frac((c.xxy+c.yxx)*c.zyx);
}

// The grain that fills this point, its reach from the middle in w, and how
// close its neighbour is. Vary makes giants beside crumbs.
float4 Grain(float3 p, float vary, out float edge)
{
    float3 base = floor(p-.5);
    float4 id = 0;
    float first = 9, second = 9;
    [loop] for (int k=0; k<8; ++k)
    {
        float3 cell = base+float3(k&1,k>>1&1,k>>2);
        float3 h = Hash3(cell);
        float3 d = p-cell-.5-.62*(h-.5);
        // Straight sided cells, longer one way than the other.
        float r = max(abs(d.x+.31*d.y),max(abs(d.y-.22*d.z),abs(d.z+.17*d.x)))*(1+vary*(h.y-.5));
        if (r<first) { second = first; first = r; id.xyz = h; }
        else second = min(second,r);
    }
    edge = second-first;
    id.w = first;
    return id;
}

// Broad holds the masses of this rock at a cell of 3.125 m.
OreSkin OreFace(OreLook o, float3 p, float3 axis, float3 n, float4 broad, float grade, float weathered, float texel, float footprint)
{
    OreSkin s;
    s.folded = 0;
    s.skySpread = 0;
    float4 mid = Masses(p.yzx+.12*(broad.a-.5),1.25,footprint), fine = .5;
    [branch] if (footprint<.03) fine = Mineral(p.yxz+.02*mid.r,.25,footprint);
    // The photographed stone frays every edge that the noise draws.
    float fray = texel-1;
    float warp = dot(p,axis)+.22*(broad.r-.5)+.09*(mid.r-.5)+.010*(fine.r-.5);

    // Beds come in packets, as the seasons and the centuries laid them down. A rock
    // without beds only has streaks, which straight packets would turn into furrows.
    float phase = warp*o.build.z, fineness = footprint*o.build.z;
    float packetPhase = phase*.137+lerp(1.7,.4,o.dark.a)*broad.a;
    float thin = smoothstep(.34,.62,abs(frac(phase)*2-1)), packet = smoothstep(.28,.66,abs(frac(packetPhase)*2-1));
    float hair = smoothstep(.30,.75,abs(frac(phase*3.7)*2-1));
    float band = lerp(.5,.52*thin+.18*lerp(.5,hair,1-saturate(fineness*12)),1-saturate(fineness*4.5))+.42*(packet-.5)*(1-saturate(fineness*1.5));
    band = lerp(band,smoothstep(.36,.58,band),o.dark.a);
    if (o.iron)
    {
        // Fold the whole stack along the lode so adjacent jasper seams
        // turn together, including where a cut exposes another face.
        float bend = .048*(broad.r-.5);
        if (!o.rubble)
        {
            float3 along, dip;
            LodeAxes(axis,along,dip);
            float run = dot(p,dip), strike = dot(p,along);
            bend = .16*sin(4.2*run+1.3*strike+1.5*(broad.a-.5))
                 + .07*sin(3.1*strike-1.7*run);
        }
        float depth = dot(p,axis)+bend+.018*(mid.r-.5)+.004*(fine.r-.5);
        // Keep the broad beds legible after the fine laminae blur together.
        float beds = depth*(o.rubble ? 16 : 2.6)+.16*(broad.a-.5);
        float seam = abs(frac(beds)*2-1);
        float width = .08+min(.4,footprint*(o.rubble ? 32 : 5));
        float jasper = smoothstep(.54-width,.54+width,seam);
        float edge = o.rubble ? .54 : .54+.18*(mid.a-.5);
        float lamina = smoothstep(edge-.12,edge+.12,abs(frac(depth*o.build.z)*2-1));
        band = lerp(jasper,lamina,(o.rubble ? .34 : .8)*(1-smoothstep(.12,.45,fineness)));
        band = lerp(band,.46,smoothstep(.07,.20,footprint));
    }
    float patches = lerp(smoothstep(.40,.60,.55*broad.r+.45*mid.r+.10*fray),.5,.92*smoothstep(.03,.11,footprint));
    float3 rock = lerp(o.pale.rgb,o.dark.rgb,saturate(lerp(.75*patches,band,o.dark.a)));
    // Between its crusts a standing body of copper is brown rock.
    if (o.body) rock = lerp(rock,o.dark.rgb*1.2,.6);
    s.bump = 0;

    float3 plate = .5;
    float sheet = 0;
    // The rock breaks into flat faces of every size.
    // A body that Shards.cs broke has real ones, and needs only a trace of these.
    float chunk = (1-smoothstep(.02,.065,footprint))*(o.body ? .3 : 1), lathed = max(0,o.habit.x);
    [branch] if (chunk>.02)
    {
        float edge;
        float3 lath = float3(dot(p,float3(.71,.12,.69)),dot(p,float3(-.18,.98,.02)),dot(p,float3(-.68,-.14,.72)));
        float3 cells = lath*lerp(float3(4.6,3.3,5.0),float3(8.5,1.7,10),lathed)+(.5*mid.rar+(.05+.28*lathed)*fine.rab)*(1-.5*lathed);
        // Flatten the same fractures along the schist's cleavage. Let the
        // sheets bend together, with a little relief along each broken lip.
        if (o.graphite)
        {
            float3 along, dip;
            LodeAxes(axis,along,dip);
            cells = float3(dot(p,along)*3,warp*18,dot(p,dip)*5);
        }
        float4 facet = Grain(cells,1.1,edge);
        if (o.graphite)
        {
            plate = facet.xyz;
            float lip = 1-smoothstep(.015,.09+footprint*5,edge);
            sheet = lerp(.32+.68*plate.x,1,lip)*chunk;
        }
        // Pockets in a pegmatite hold single crystals as long as an arm: spodumene,
        // feldspar, smoky quartz, tourmaline. The rest is sugar of the same, and
        // most crystals differ little from it, or they would look like painted fields.
        float pocket = lathed*smoothstep(.47,.60,broad.r+.16*(facet.x-.5)+.14*(fine.r-.5))*step(facet.z,.46)*smoothstep(0,.09,edge);
        float3 crystal = facet.x<.40 ? lerp(o.pale.rgb,o.bloom.rgb,.55) : facet.x<.70 ? o.pale.rgb*1.08 : facet.x<.90 ? lerp(o.pale.rgb,o.dark.rgb,.7) : facet.x<.96 ? float3(.40,.385,.36) : float3(.050,.047,.052);
        // Cleavage runs the length of every lath.
        crystal *= (.84+.26*facet.y)*(.84+.24*smoothstep(.25,.7,abs(frac(lath.x*60+facet.z*7+.6*mid.a)*2-1)));
        rock = lerp(rock,crystal,pocket);
        rock *= lerp(1,lerp(.62,.92+.16*facet.y,smoothstep(0,.05+footprint*4,edge)),chunk*(1-.6*o.build.w)*(1-lathed*(1-pocket)));
        s.bump = (facet.xyz-.5)*(.62-.30*o.build.w)*chunk*(1-.7*lathed*(1-pocket));
    }

    // Air burned hollows as wide as a thumb into metal that fell.
    if (o.habit.x<0)
    {
        float3 turn = p*float3(23,26,21)+2.2*sin(p.yzx*13);
        s.bump += .55*cos(turn)*sin(turn.yzx)*chunk;
        rock *= 1-.40*chunk*smoothstep(.1,.9,sin(turn.x)*sin(turn.y)*.5+.5*sin(turn.z));
    }

    // Rusted boxes are left where the sulfides dissolved.
    float hollow = smoothstep(.42,.80,mid.g+.22*(fine.r-.5)), pit = smoothstep(.50,.82,fine.g);
    float pores = o.build.w*saturate(.75*hollow+.5*pit);
    rock *= 1-.78*pores;
    s.bump += o.build.w*(fine.rab-.5)*1.1;

    // Rust and crust sit in the cracks first and spread from there.
    float crack = 1-smoothstep(.015,.075,broad.b+.03*(fine.r-.5)), hairline = 1-smoothstep(.02,.09,mid.b);
    rock *= 1-.55*crack*(1-.6*o.build.w)-.22*hairline;
    float rust = weathered*o.stain.a*saturate(.95*crack+.55*hairline*smoothstep(.50,.60,broad.r)
        +1.3*smoothstep(.52,.68,.55*broad.a+.45*mid.r-.12*fray));
    float blur = smoothstep(.04,.14,footprint);
    rust = lerp(rust,.34*weathered*o.stain.a,blur);
    float3 oxide = o.stain.rgb*(.65+.7*fine.r)*(.8+.4*mid.a);
    rock = lerp(rock,oxide,saturate(rust));
    float patchy = .45*broad.r+.35*mid.a+.20*mid.r-.12*fray;
    float azure = broad.a;
    float bloom = o.bloom.a*weathered*(1-lathed)*(.22+1.5*grade)*saturate(smoothstep(.50,.58,patchy)*1.1+.7*crack*smoothstep(.45,.60,mid.r)
        +.5*hairline*smoothstep(.49,.56,patchy));
    bloom = lerp(bloom,.45*o.bloom.a*weathered*(1-lathed)*(.22+1.5*grade),blur);
    // Loose copper carries two sets of joints through the stone. Bend each
    // separately and let the fine grain break up the edges of the crust.
    [branch] if (o.rubble && !o.iron)
    {
        float4 chip = Masses(p.zxy,.55,footprint);
        float3 along, dip;
        LodeAxes(axis,along,dip);
        float2 joints = float2(dot(p,along),dot(p,dip+.32*along));
        joints += .065*(chip.ra-.5)+.012*(fine.rg-.5);
        float2 spacing = float2(.17,.23);
        float2 gaps = abs(frac(joints/spacing)-.5)*spacing;
        float edge = min(gaps.x-.011,gaps.y-.008)+.004*fray;
        float soft = .002+footprint*.65;
        float seams = 1-smoothstep(-soft,soft,edge);
        bloom = weathered*(.52+.24*grade)*lerp(seams,.19,smoothstep(.009,.035,footprint));
        azure = .55*chip.g+.45*mid.a+.08;
    }
    // On a standing body water left the crust in the joints. It thins out over
    // the broken faces, and only few patches lie out there by themselves.
    [branch] if (o.body)
    {
        float4 chip = Masses(p.zxy+.1*(mid.rga-.5),1.1,footprint);
        float reach = .62*o.hollow+1.1*(.6*chip.r+.4*mid.a-.5)+.5*(fine.r-.5)-.10*fray;
        bloom = .62*weathered*smoothstep(.16,.34,reach);
        azure = .3*broad.a+.7*chip.g;
    }
    // Malachite coats whole joint faces of weathered copper ore in solid green,
    // with azurite between. Only copper has a second hue in its crust.
    bloom *= 1+1.1*o.habit.z;
    // Copper carbonate is green where air reached it and blue where it did not.
    float blue = o.habit.z*smoothstep(.58,.66,azure+.4*(mid.r-.5));
    float3 crust = lerp(o.bloom.rgb,o.bloom.rbg*float3(.2,.80,1.5),blue);
    // Thin crust lets the rock through. Thick crust grew in rounded beads.
    crust *= .42+.95*smoothstep(.25,.85,fine.g)+.25*fine.r;
    rock = lerp(rock,crust,saturate(bloom*1.2)*lerp(.78+.22*smoothstep(.3,.6,fine.g),1,blue));
    s.bump += (fine.gar-.5)*.7*saturate(bloom);

    s.bump += (float3(mid.r,fine.r,mid.a)-.5)*.42*(1-smoothstep(.004,.03,footprint));
    float gloss = .7*o.pale.a*(1-.65*rust)*(1-.8*pores)*(1-.6*saturate(bloom));
    float relief = (.80+.22*fine.r+.16*mid.r)*lerp(texel,1,.35);
    if (o.graphite)
    {
        // A packet reflects as one face. Average the flashes into the broad
        // sheen before the sheets fall below a pixel.
        float visible = 1-smoothstep(.009,.033,footprint);
        float flake = lerp(.42,sheet,visible);
        // On a fresh cut several sheets turn together. Follow the same
        // warped packets as the dark beds, leaving fine chips on each crest.
        float fresh = 1-smoothstep(.2,.75,weathered);
        float fold = fresh*(1-smoothstep(.035,.12,footprint));
        float crest = smoothstep(.38,.90,abs(frac(packetPhase)*2-1));
        s.folded = fold*crest;
        float pitch = sin(6.2832*packetPhase);
        float3 tilt = axis-dot(axis,n)*n;
        s.facet = normalize(n+lerp(.68,.16,fold)*visible*(plate-.5)+.22*fold*pitch*tilt);
        s.metal = o.metal.rgb;
        s.shine = o.build.x*(.16+.84*flake)*(1-.6*rust);
        s.shine *= lerp(1,.18+1.65*crest,fold);
        // Even between bright chips the whole crest reflects the sky.
        s.shine = max(s.shine,o.build.x*s.folded);
        // Unresolved flakes catch light from across the cloud deck, even
        // when the average face mirrors the ground. Keep the wider beds.
        float beds = lerp(packet,.5,smoothstep(.12,.5,fineness*.137));
        s.skySpread = (1-visible)*(.18+.54*beds)*saturate(.55+.65*n.y);
        s.resolved = lerp(.28,.07,fold)*visible;
        s.fire = 0;
        s.gloss = gloss+.18*lerp(flake,crest,fold);
        s.albedo = rock*relief*(.68+1.35*flake*flake);
        return s;
    }

    // Grains of the ore itself, from dust to a fingertip, crowded along the
    // cracks that brought them and in a few knots.
    float size = o.build.y, close = 1-smoothstep(.22,.85,footprint/size), split;
    float knots = saturate(1.5*smoothstep(.50,.62,.5*broad.r+.5*mid.r+.06*fray)+.8*hairline*smoothstep(.46,.56,broad.a));
    float share = saturate(o.metal.a*(.35+1.1*grade)*(1-.45*weathered*saturate(rust))*2.6*knots);
    if (o.iron) share *= 1-.92*band;
    float gem = o.build.x<0;
    // Opal fills thin seams in grey potch. Most stones have no fire at all.
    if (gem) share = smoothstep(.55,.75,grade)*smoothstep(.30,.10,abs(frac(phase*.45+.8*mid.r)-.5))*smoothstep(.44,.54,mid.a);
    float4 id = .5;
    float ore = share;
    [branch] if (close>0 && share>.004)
    {
        id = Grain(p/size+.5*(fine.rag-.5),1.6,split);
        float reach = lerp(.10,.52,id.y*id.y), soft = .05+.9*footprint/size;
        float grains = smoothstep(share*1.5+.02,share*1.5-.02,id.z)*smoothstep(reach+soft,reach-soft,id.w);
        ore = lerp(share,gem ? share : grains,close);
    }
    float3 tone = o.metal.rgb*(.55+.75*lerp(.5,id.y,close));
    rock = lerp(rock,tone,ore*saturate(1-.5*max(0,o.build.x)));
    // Mica, cleavage and sugar grains glitter without being metal.
    float glitter = o.habit.y*step(.955-.05*o.habit.y,id.x)*smoothstep(.40,.25,id.w)*close;
    s.metal = lerp(1,o.metal.rgb*1.15,ore);
    s.shine = max(ore*saturate(abs(o.build.x)),.25*glitter);
    s.fire = gem*ore;
    s.resolved = close;
    s.facet = normalize(n+1.15*close*(id.yxz-.5)*2);
    s.gloss = lerp(gloss,.6,ore*close);
    s.albedo = rock*relief;
    return s;
}

// The mirror faces of the grains. Broad sheen stays when they are too small to
// see one by one, so an outcrop does not go dead as the player walks away.
float3 OreGlint(OreSkin s, Light lamp, float3 n, float3 facet, float3 view)
{
    float3 h = SafeNormalize(view+lamp.direction);
    float nl = saturate(dot(n,lamp.direction));
    float3 tint = lerp(s.metal,.55+.55*cos(6.2832*(3.1*dot(facet,view)+dot(facet,float3(1.7,.6,2.3))+float3(0,.33,.67))),s.fire);
    float spark = 20*s.resolved*(1-.9*s.fire)*pow(saturate(dot(facet,h)),190);
    // The curved sheets catch the beam across a wider range of angles.
    float sheen = lerp(.40,1.2,s.folded)*pow(saturate(dot(facet,h)),lerp(18,4,s.folded))+1.3*s.fire;
    return lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation*nl*s.shine)*tint*(spark+sheen);
}

// What the bodies do to the open ground above them: rust that runs downhill,
// chips, and bare rock where the body itself comes out. The strongest one is
// left in vein for OreFace, so its cost is paid once.
struct Vein { float4 broad; float3 axis; float ore, grade, bare, marked, fresh; };

// The bodies that can touch the ground around this corner, one bit for each. The
// corners ask, so that a pixel out of their reach pays for one compare and any
// other looks at its own bodies only. Rust and wash end where Prospect lets them
// fall below a fiftieth. The margin covers the widest triangle.
uint OresNear(float3 p, float grade)
{
    uint near = 0;
    [loop] for (int i=0; i<min(_LodeCount,14); ++i)
    {
        float3 q = p-_LodePlace[i].xyz;
        float form = _LodeKind[i].w, wave = _LodeTrail[i].z, away = LodeGap(i,q), margin = 7;
        if (away>37) continue;
        if (form<1)
        {
            float thickness, rot = Look(_LodeKind[i].y).stain.a;
            float2 uv;
            float run = abs(LodeAcross(i,q,thickness,uv))-thickness;
            away = run-1-min(3,1.1*thickness)-min(8,1.6*thickness)
                -max((min(8,thickness*1.8)+1.3)*(.25+1.7*rot),4*(.8+min(24,130*grade*rot)));
            // Small faults shift a sheet between one corner and the next.
            margin += 4*wave;
        }
        else if (form<3) away = LodeSolid(i,q)-max(2*max(1,wave),4*(1+min(10+.3*wave,70*grade)));
        near |= away<margin ? 1u<<i : 0;
    }
    return near;
}

// Land is the smooth normal of the ground and relief the light and shade of its
// grain, which stays visible under any stain. Dug is the share of turned ground
// here and cut the metres that it was raised. A hole goes down into the same
// bodies, so its walls and floor show them where they are. Mirrors Lode.Holds.
Vein Prospect(inout float3 albedo, inout float gloss, inout float3 n, float3 land, float relief, float3 p, float3 local, float2 sun, float dist, float dug, float cut, uint near)
{
    Vein o;
    o.axis = float3(0,1,0);
    o.ore = o.grade = o.bare = o.marked = o.fresh = 0;
    // A bank is loose spoil. Nothing in it says what lies below.
    float spoil = dug*smoothstep(.05,.30,cut);
    float footprint = dist*1.25/max(1,_ScreenParams.y);
    // Three masses at the sizes that HillStain draws, so the land looks alike
    // where one hands over to the other. The widest bends the smallest, which would
    // else show its lattice on a wide bed. Each cell divides the 4 km after which
    // the origin wraps.
    float4 wide = Masses(local,250,footprint), fine = Masses(local.yzx+8*(wide.rga-.5),3.125,footprint);
    float4 mid = Masses(local.zxy+6*(wide.a-.5)+2.4*(fine.rar-.5),31.25,footprint);
    o.broad = fine;
    // From the air the smallest masses would fret every edge like camouflage.
    fine = lerp(fine,.5,.7*smoothstep(.05,.18,footprint));
    // Grit breaks every painted edge underfoot.
    float grit = .5;
    [branch] if (dist<40) grit = lerp(.5,Mineral(local.zyx,.5,footprint).r,1-smoothstep(15,40,dist));
    fine.r += .22*(grit-.5);
    float grade = length(land.xz)/max(.2,land.y);
    float chips = 0;
    float3 stone = 1;
    [loop] for (; near!=0; near &= near-1)
    {
        int i = firstbitlow(near);
        float3 q = p-_LodePlace[i].xyz-float3(0,.1,0);
        // Below zero for a body that no ground shows until somebody digs.
        float show = max(0,_LodeTrail[i].w), form = _LodeKind[i].w;
        OreLook look = Look(_LodeKind[i].y);
        float bare, loose, stain, open;
        float3 ground;
        if (form>=1)
        {
            float core, body, halo = max(1,_LodeTrail[i].z), seed = _LodePlane[i].w, small = 1-smoothstep(25,70,_LodeKind[i].x);
            if (form>=3)
            {
                // Weathered ground is a layer. A deep hole goes through it.
                body = LodeCover(i,q.xz)*smoothstep(.1,-.1,-cut-2*_LodePlace[i].w);
                open = smoothstep(.42,.55,body);
                stain = smoothstep(.10,.75,body+.9*body*(1.6*(mid.r-.5)+1.2*(wide.r-.5)+.5*(fine.r-.5)));
            }
            else
            {
                // Wash carries the colour down the slope, so the edge is torn there.
                float2 fall = _LodeTrail[i].xy;
                fall /= max(.03,length(fall));
                float below = dot(q.xz,fall);
                float gap = LodeSolid(i,q), away = max(0,gap);
                float wash = .8*saturate(.3*below)*exp(-away/(1+min(10+.3*halo,70*grade)));
                [branch] if (wash>.01) wash *= smoothstep(.42,.62,Masses(float3(dot(q.xz,float2(-fall.y,fall.x)),50*seed,below*.12),12,footprint).r+.24*exp(-away*.35));
                body = 1-smoothstep(-.7,.2,gap+.8*(fine.r-.5));
                open = 1-smoothstep(-.25,.05,gap+.4*(fine.r-.5));
                stain = max(LodeStainCover(q,gap,halo,mid.r),wash*saturate(4*look.stain.a));
            }
            ground = RoofColor(look,form,length(q.xz)/_LodeKind[i].x,wide,mid,fine,footprint,1-land.y,core);
            // Rock breaks the surface in a few places, and only where the body
            // itself lies under the turf. The slow waves belong to this one
            // body, so its patches never repeat.
            float zone = sin(q.x*.043+seed*61+1.9*sin(q.z*.019+seed*13))*sin(q.z*.037+seed*29+1.7*sin(q.x*.023));
            bare = show*body*smoothstep(.49,.66,.5*mid.r+.3*wide.r+.2*fine.r+.05*core+.03*zone+.09*small-.03*step(3,form));
            loose = show*stain*(.10+.45*body*smoothstep(-.4,.8,zone));
            stain *= show;
        }
        else if (_LodeKind[i].y==6 && i>=_LodeMains)
        {
            // Small iron beds. Start at the same folded sheet as Reefs.Reef,
            // with less oxide along stretches where the ribs have worn away.
            float thickness;
            float2 uv;
            float across = LodeAcross(i,q,thickness,uv);
            show *= smoothstep(.02,.45*_LodePlace[i].w,thickness);
            float run = max(0,abs(across)-thickness);
            // Project gravity along the surface, then across the bed. On a
            // flat the short skirt remains on both sides without a step.
            float3 fall = land*land.y-float3(0,1,0);
            float slope = dot(fall,_LodePlane[i].xyz)*across/max(.25,abs(across));
            float reach = 1.5+6*smoothstep(0,.18,slope);
            // Masses samples a UNorm volume, so .65 + .7*furrow is at most 1.35.
            stain = 0;
            [branch] if (show>0 && run<1.35*reach)
            {
                float seed = _LodePlane[i].w;
                float rib = .5+.5*sin(uv.x*.37+seed*71+1.3*sin(uv.x*.137+seed*23));
                float source = lerp(.34,1,smoothstep(.08,.62,rib));
                float furrow = Masses(float3(uv.x,50*seed,run*.16),11,footprint).r;
                float wash = 1-smoothstep(0,reach*(.65+.7*furrow),run);
                stain = show*source*wash*(.58+.32*fine.r+.10*mid.a);
            }
            ground = look.stain.rgb*float3(1.22,.74,.50)*(.68+.64*fine.a);
            loose = stain;
            // Keep the bright bands on standing blocks and freshly cut faces.
            bare = 0;
            float seam = abs(across+.4*(fine.r-.5)+.4*thickness*(mid.r-.5))/max(.02,thickness);
            open = (1-smoothstep(.88,1.02,seam))*step(.02,thickness);
        }
        else
        {
            float thickness;
            float2 uv;
            float across = LodeAcross(i,q,thickness,uv);
            // The rust thins out with the vein, at both ends.
            show *= smoothstep(.02,.45*_LodePlace[i].w,thickness);
            float ragged = across+.8*(fine.r-.5)+min(6,2.2*thickness)*(mid.r-.5)+min(16,3.2*thickness)*(wide.r-.5);
            // Rust may stray. The ore itself is painted where the body is.
            float seam = abs(across+.4*(fine.r-.5)+.4*thickness*(mid.r-.5))/max(.02,thickness);
            float run = max(0,abs(ragged)-thickness), rot = look.stain.a;
            // How far the rust spreads depends on the ore, on the slope, and on
            // where along the vein the water came out.
            float wet = smoothstep(.38,.62,wide.a+.4*(mid.a-.5));
            float trail = step(0,ragged*dot(land.xz,_LodePlane[i].xz))*exp(-run/(.8+min(24,130*grade*rot)));
            [branch] if (trail>.01) trail *= smoothstep(.44,.60,Masses(float3(uv.x,50*_LodePlane[i].w,run*.10),11,footprint).r+.14*exp(-run*.5));
            float skirt = 1-smoothstep(.1,(min(8,thickness*1.8)+1.3)*(.25+1.7*rot*wet),run);
            stain = show*saturate(max(skirt*smoothstep(.36,.60,.5*mid.r+.5*fine.r+.24*skirt),.9*trail*(.3+.7*wet)))*(.55+.45*wet);
            ground = lerp(look.stain.rgb*(.62+.70*fine.a),look.roof.rgb*(.7+.5*fine.r),look.roof.a*smoothstep(.47,.57,mid.r+.3*(fine.r-.5)));
            // Only a bed of some width shows its layers from standing height.
            float inside = 1-smoothstep(.9,1.05,seam);
            ground = lerp(ground,BedColor(look,across,uv.x,mid,fine,footprint),smoothstep(2.5,7,thickness)*inside*smoothstep(.42,.52,.45*wide.a+.35*mid.r+.2*fine.r)*.65);
            stain = max(stain,show*inside*smoothstep(2.5,7,thickness)*.9);
            // A pegmatite rots to grit between its crystals.
            bare = show*(1-smoothstep(.80,1.04,seam))*smoothstep(.43,.60,.5*fine.r+.5*mid.r+.03*saturate(thickness)-.04*max(0,look.habit.x));
            loose = show*saturate(.62*skirt+.38*trail);
            open = (1-smoothstep(.88,1.02,seam))*step(.02,thickness);
        }
        // The hull left some of the soil lying on the rock that it broke.
        open *= abs(_LodeTrail[i].w)*(.35+.65*smoothstep(.40,.50,.5*mid.r+.5*fine.r));
        // Untouched soil over copper shows no rock face, whose flat cells would lie
        // there like tiles. It is soaked with green salts that ran down the slope.
        float soak = 0;
        if (_LodeKind[i].y==5)
        {
            soak = max(smoothstep(.12,.62,bare),.5*stain)*(1-dug)*(1-spoil);
            bare = 0;
            open *= dug;
        }
        bare = lerp(bare,open,dug)*(1-spoil);
        stain *= 1-spoil;
        albedo = lerp(albedo,ground*relief,stain*.90);
        [branch] if (soak>.01)
        {
            float2 fall = _LodeTrail[i].xy;
            float steep = length(fall);
            fall = steep>.001 ? fall/steep : float2(1,0);
            float across = dot(q.xz,float2(-fall.y,fall.x))+1.2*(mid.a-.5)+.5*(fine.a-.5);
            float4 rill = Masses(float3(across,50*_LodePlane[i].w,.22*dot(q.xz,fall)),5.5,footprint);
            // The edge frays into the grain of the soil, which shows through the tint.
            float salt = smoothstep(.43,.64,.42*rill.r+.33*fine.r+.25*grit-.22*(1-soak))*smoothstep(0,.35,soak);
            float3 green = lerp(look.bloom.rgb,look.bloom.rbg*float3(.2,.80,1.5),.3*smoothstep(.54,.74,.6*rill.a+.4*fine.a));
            albedo = lerp(albedo,albedo*float3(.42,.82,.60)+.32*green*relief,.85*salt);
            stain = max(stain,salt);
        }
        gloss *= 1-.5*stain;
        o.marked = max(o.marked,stain);
        if (loose*look.habit.w>chips) { chips = loose*look.habit.w; stone = lerp(look.pale.rgb,look.stain.rgb,.30*look.stain.a); }
        if (bare>o.bare)
        {
            o.bare = bare;
            o.ore = _LodeKind[i].y;
            o.axis = form<1 ? _LodePlane[i].xyz : normalize(float3(sin(_LodePlane[i].w*40),.35,cos(_LodePlane[i].w*40)));
            // The leached roof of a stock keeps less than a vein does.
            o.grade = frac(form)*lerp(form<1 ? .66 : .30,.8,dug);
        }
    }
    chips *= (1-o.bare)*(1-dug)*smoothstep(.72,.88,land.y);
    [branch] if (chips>.01 && dist<60)
    {
        Litter litter = (Litter)0;
        litter.tone = litter.shade = 1;
        Stones(litter,local.xz+9.3,.115,.55*chips,sun,footprint);
        // Stones blends into the existing slope, so carry it into ZX and back.
        litter.slope = litter.slope.yx;
        Stones(litter,local.zx-5.1,.043,.48*chips,sun.yx,footprint);
        litter.slope = litter.slope.yx;
        albedo = lerp(albedo*litter.shade,stone*litter.tone*.95,litter.stone);
        gloss = lerp(gloss,.42,litter.stone);
        n = normalize(n-float3(litter.slope.x,0,litter.slope.y)*n.y*.8);
        o.marked = max(o.marked,litter.stone);
    }
    o.bare = smoothstep(.12,.62,o.bare);
    o.fresh = dug;
    return o;
}
#endif
