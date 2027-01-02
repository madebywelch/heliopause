#ifndef HELIOPAUSE_HULL_SURFACE
#define HELIOPAUSE_HULL_SURFACE

// Relief slices hold tangent slopes, height and hairline scratches. Grunge
// holds wiped smears, soft smudges, chip clusters and vertical runs.
// HullFinish generates both once. Coordinates are rest-space ship metres.
TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
TEXTURE2D(_MakeMap);
TEXTURE2D_ARRAY(_HullRelief); SAMPLER(sampler_HullRelief);
TEXTURE2D(_HullGrunge); SAMPLER(sampler_HullGrunge);

float Scatter(float2 p)
{
    float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
    q+=dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
}

struct Sheet
{
    float gap;      // covered fraction of the pixel by an open joint
    float tone;     // batch variation of this panel, -0.5 to 0.5
    float stud;     // flush fastener heads
    float below;    // metres down the flank from the joint above
    float behind;   // metres aft of the last transverse joint
    float3 lip;     // slope of the rolled panel edge
};

// A box filter over a line. Distant joints dim instead of crawling.
float Joint(float d,float reach,float pixel)
{
    return saturate((reach-d)/pixel+.5)*saturate(2*reach/pixel);
}

// What HullWound left on this spot of the skin.
struct Wear
{
    half crush, scrape, eaten, soil, burnt, torn;
    half3 way, dust;
};

// Thin plate folds into flat facets. Each wave has one slope on either side of
// a crease. Returns the slope and how near the closest crease is.
float3 Creases(float3 p,float pixel,out float ridge)
{
    p+=.05*sin(p.yzx*5.3+float3(0,1.7,4.1));
    const float3 way[5]={float3(.62,.51,.60),float3(-.35,.83,.43),float3(.77,-.28,.57),float3(.18,.66,-.73),float3(-.71,.24,.66)};
    const float rate[5]={3.1,4.3,5.9,8.7,12.1};
    float3 slope=0;
    ridge=0;
    [unroll] for(int k=0;k<5;k++)
    {
        float t=dot(p,way[k])*rate[k]+k*.37, s=frac(t)*2-1;
        // A crease runs out after a hand or two. Full lines would read as a grid.
        float seen=saturate(2-pixel*rate[k]*5)*smoothstep(-.15,.55,sin(dot(p,way[(k+2)%5])*(2.1+.55*rate[k])+k*2.4));
        slope+=way[k]*(sign(s)*seen*(k<3?.21:.14));
        float edge=min(abs(s),1-abs(s))/rate[k];
        ridge=max(ridge,saturate(1-edge/max(.006,pixel*1.2))*seen*(k<3?1:.7));
    }
    return slope;
}

// Frames and stringers between the modelled butt joints. The pitch drifts
// along the hull, and distances follow the skin rather than the deck axes.
Sheet Plates(float3 p,float3 n,float pixel,float opened)
{
    const float rise=.92;
    Sheet s=(Sheet)0;
    float flank=smoothstep(.40,.60,abs(n.x)/(abs(n.x)+abs(n.y)+.001));
    bool side=flank>.5;
    // The two projections meet along the shoulder. Fade stringers there.
    float sure=abs(flank*2-1);

    float station=p.z*.74+.16*sin(p.z*1.13), rate=.74+.181*cos(p.z*1.13);
    float frame=floor(station), aft=(station-frame)/rate;
    s.behind=1/rate-aft;
    float2 tilt=rsqrt(max(.02,1-float2(n.z*n.z,side?n.y*n.y:n.x*n.x)));
    float nearest=min(aft,s.behind), dz=nearest*tilt.x;

    float across=side?p.y:p.x;
    float2 row=float2(frame,side?17+sign(n.x):3);
    float phase=Scatter(row), t=across/rise+phase, cell=floor(t), up=(t-cell)*rise;
    s.below=side?rise-up:10;
    float dt=min(up,rise-up)*tilt.y;

    // Joints work open where the sheet is folded.
    float reach=.0016+opened;
    s.gap=max(Joint(dz,reach,pixel),Joint(dt,reach,pixel)*sure);
    // Most plates share a batch. A few are replacements in older paint.
    float lot=Scatter(row+float2(cell*7.3,cell));
    s.tone=(lot-.5-.7*step(.86,lot))*sure;
    float edge=smoothstep(.0055,.0016,dz)*(aft<s.behind?1:-1);
    s.lip=float3(0,0,edge);
    float roll=smoothstep(.0055,.0016,dt)*(up<rise*.5?1:-1)*sure;
    s.lip+=side?float3(0,roll,0):float3(roll,0,0);
    float2 head=float2(dz-.021,(frac(across/.075)-.5)*.075*tilt.y);
    float2 seam=float2(dt-.021,(frac(p.z/.075)-.5)*.075*tilt.x);
    s.lip*=saturate(2-pixel/.0022); // a glint thinner than a pixel crawls
    float seen=saturate(2-pixel/.0026);
    // Give the transverse row priority. Test fixed centres so a changing
    // normal cannot cut through a ring. Filtered radii stay below 7.2 mm.
    // Outside (.033 + .008 * .921) / .559 the centre is always clear.
    [branch] if(seen>0 && nearest<.074 && all(abs(seam)<.008))
    {
        // Across the dominant projection a 21 mm inset spans 14.8 to 21 mm.
        float joint=(cell+step(.5*rise,up)-phase)*rise;
        float cx=joint+(up<.5*rise?.018:-.018);
        float cz=(floor(p.z/.075)+.5)*.075;
        float at=cz*.74+.16*sin(cz*1.13);
        // Station advances at most .921 per metre over a 35.4 mm clearance.
        if(abs(frac(cx/.075)-.5)*.075<.018 && abs(frac(at+.5)-.5)<.033)
            seam.x=1;
    }
    float r=min(length(head),length(seam)+(1-sure));
    s.stud=saturate((.0036-r)/pixel+.5)*seen;
    s.gap=max(s.gap,Joint(abs(r-.0041),.0005,pixel)*.7*seen);
    return s;
}

// Straw, violet, blue, then grey. What steel shows where it has been hot.
half3 Temper(half heat)
{
    half3 c=lerp(half3(1,1,1),half3(.95,.72,.36),smoothstep(.12,.34,heat));
    c=lerp(c,half3(.55,.30,.52),smoothstep(.34,.52,heat));
    c=lerp(c,half3(.24,.34,.62),smoothstep(.52,.70,heat));
    return lerp(c,half3(.42,.42,.44),smoothstep(.74,.95,heat));
}

SurfaceData Finish(float3 p,float3 n,float2 uv,half open,Wear wear,half4 used,bool sheltered)
{
    float3 dx=ddx_fine(p), dy=ddy_fine(p);
    float3 bx=ddx_fine(n), by=ddy_fine(n);
    float pixel=max(max(length(dx),length(dy)),1e-5);
    // Turning per metre. Rolled shoulders and dents are convex; the
    // rounded normals already in the castings give the bevel radius.
    float curve=(dot(bx,dx)+dot(by,dy))/max(dot(dx,dx)+dot(dy,dy),1e-10);

    // Drop a projection once it is faint, and the relief once it is finer
    // than a pixel. The mean of each map is one half, except for scratches.
    float3 w=pow(abs(n),6);
    w=max(0,w/(w.x+w.y+w.z)-.08);
    w/=w.x+w.y+w.z;
    float close=saturate(2-pixel*_Pitch*110), mid=saturate(2-pixel*70);
    #if defined(UNITY_INSTANCING_ENABLED)
    // Upright shelter laminate has 112 threads per tile (HullFinish.Thread).
    // Fade both tint and slope to their means from four to two pixels per thread.
    if(homeDirt.w>0) close=1-smoothstep(.25,.5,pixel*_Pitch*112);
    #endif
    float3 slope=0;
    float2 fibre=float2(.5-.5*close,0);
    float2 chips=.5-.5*mid;
    #define HULL_PLANE(A,W,AXES) \
    [branch] if(W>0 && mid>0) \
    { \
        chips+=mid*W*SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,p.A*1.07,dx.A*1.07,dy.A*1.07).rb; \
        [branch] if(close>0) \
        { \
            float2 q=_Turn>.5?p.A.yx:p.A, qx=_Turn>.5?dx.A.yx:dx.A, qy=_Turn>.5?dy.A.yx:dy.A; \
            float4 g=SAMPLE_TEXTURE2D_ARRAY_GRAD(_HullRelief,sampler_HullRelief,q*_Pitch,_Grain,qx*_Pitch,qy*_Pitch); \
            float2 m=g.xy*2-1; \
            if(_Turn>.5) m=m.yx; \
            slope+=close*W*AXES; \
            fibre+=close*W*g.zw; \
        } \
    }
    HULL_PLANE(zy,w.x,float3(0,m.y,m.x))
    HULL_PLANE(zx,w.y,float3(m.y,0,m.x))
    HULL_PLANE(xy,w.z,float3(m.x,m.y,0))
    #undef HULL_PLANE
    float4 broad=SAMPLE_TEXTURE2D(_HullGrunge,sampler_HullGrunge,.21*float2(p.x+.5*(p.y-p.z),.866*(p.y+p.z)));

    // Veneers carry a mapped figure in UV0. Every other part carries one
    // batch number, so neighbouring castings never match exactly.
    half batch=_Veneer>.5 || uv.x==0 ? 0 : uv.x-.5;
    #ifdef HULL_TABLE
    half4 figure=1; // That texture is the picture of the hull, for all finishes of the mesh.
    #else
    half4 figure=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
    #endif
    // Or a painted hull: one picture along her and once round her axis, and a second
    // one with roughness, the height of joints and rivets, and bare metal.
    half3 make=half3(.42,.5,0);
    float3 fold=0;
    [branch] if(_Veneer>1.5)
    {
        const float turn=6.2831853;
        float2 r=float2(p.x,p.y-_BaseMap_ST.w);
        float q=max(dot(r,r),.01);
        float2 at=float2(p.z*_BaseMap_ST.x+_BaseMap_ST.z,atan2(r.x,r.y)/turn);
        float2 ax=float2(dx.z*_BaseMap_ST.x,(r.y*dx.x-r.x*dx.y)/(q*turn)), ay=float2(dy.z*_BaseMap_ST.x,(r.y*dy.x-r.x*dy.y)/(q*turn));
        figure=half4(SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,at,ax,ay).rgb,1);
        make=SAMPLE_TEXTURE2D_GRAD(_MakeMap,sampler_BaseMap,at,ax,ay).rgb;
        float press=saturate(2-pixel/.003);
        [branch] if(press>0)
        {
            const float t=1.0/2048;
            float along=SAMPLE_TEXTURE2D_GRAD(_MakeMap,sampler_BaseMap,at+float2(t,0),ax,ay).g-SAMPLE_TEXTURE2D_GRAD(_MakeMap,sampler_BaseMap,at-float2(t,0),ax,ay).g;
            float round=SAMPLE_TEXTURE2D_GRAD(_MakeMap,sampler_BaseMap,at+float2(0,t),ax,ay).g-SAMPLE_TEXTURE2D_GRAD(_MakeMap,sampler_BaseMap,at-float2(0,t),ax,ay).g;
            fold=.55*press*(float3(0,0,along)+round*float3(r.y,-r.x,0)*rsqrt(q));
        }
    }
    #ifndef HULL_TABLE
    // A planar ceramic relief. The two slopes follow the map axes and
    // the depth accounts for light lost inside the rounded grooves.
    [branch] if(_CarvingZ!=0 && abs(p.z-_CarvingZ)<.012 && n.z>.8)
    {
        float2 scale=_BaseMap_ST.xy;
        float2 at=p.xy*scale+_BaseMap_ST.zw;
        float3 cut=SAMPLE_TEXTURE2D_GRAD(_MakeMap,sampler_BaseMap,at,dx.xy*scale,dy.xy*scale).rgb;
        fold.xy=sign(scale)*(cut.rg-128.0/255.0)*1.55;
        figure.rgb*=float3(1.15,1.17,1.21)*(1-.53*cut.b);
    }
    #endif
    float3 albedo=lerp(_BaseColor.rgb,_Tint.rgb,saturate(fibre.x+.4*(chips.y-.5)))*figure.rgb;
    // SwiftMid shares the blanket finish with the upholstery. Only dye
    // the 1.30 m of wool on the bunk, including its rounded sides.
    [branch] if(_Veneer<0 && abs(p.z-_Veneer)<.67)
    {
        float along=abs(p.z-_Veneer);
        float stripe=max(Joint(abs(along-.45),.055,pixel),Joint(abs(along-.345),.016,pixel));
        float yarn=saturate(fibre.x+.4*(chips.y-.5));
        float3 cream=lerp(float3(.48,.39,.28),float3(.85,.76,.60),yarn);
        float3 charcoal=lerp(float3(.012,.011,.010),float3(.045,.043,.041),yarn);
        albedo=lerp(cream,charcoal,stripe);
    }
    float smoothness=_Smoothness, coat=_ClearCoatMask, metal=_Metallic, relief=_Relief;
    albedo*=1+.07*batch+.10*(broad.g-.5);
    // Wiping and handling leave gloss that only shows in the reflections.
    float roughness=1-smoothness+.05*batch+.20*(broad.g-.5)+.16*(chips.x-.5)*(1-.6*coat)+.6*(1-figure.a)+make.r-.42;
    metal=max(metal,make.b);

    float grime=0, soot=0, runs=0;
    [branch] if(_Plating>0 && !sheltered)
    {
        Sheet s=Plates(p,n,pixel,.007*wear.crush*wear.crush);
        float2 run=float2(p.z,p.y);
        float2 wake=float2(p.x,p.z);
        const float2 grid=float2(.62,.13);
        float flank=smoothstep(.35,.65,abs(n.x)/(abs(n.x)+abs(n.y)+.001));
        float drip=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,run*grid,float2(dx.z,dx.y)*grid,float2(dy.z,dy.y)*grid).a;
        float draught=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,wake*grid,dx.xz*grid,dy.xz*grid).a;
        // Rain carries dirt down the flanks from each joint. In flight the
        // crown streaks aft instead.
        float streak=lerp(draught*(.10+.90*exp(-s.behind*2.4)),drip*(.08+.92*exp(-s.below*2.8)),flank);
        runs=_Plating*_Soil*(2.4*streak*(.1+1.6*saturate(broad.g-.2))+.5*exp(-min(s.behind,s.below)*26)*chips.x);
        albedo*=1+_Plating*.24*s.tone;
        roughness+=_Plating*(.10*s.tone+.05*s.stud);
        slope+=_Plating*s.lip*(.55/max(relief,.01));
        albedo*=1-_Plating*(.86*s.gap+.10*s.stud);
        coat*=1-s.gap;
        roughness=lerp(roughness,.8,s.gap);
    }
    [branch] if(_Field>0 && !sheltered)
    {
        // Landing jets throw dust over the keel and bake the skin around
        // the nozzles. Positions are the outlets in KestrelDrives.
        float keel=smoothstep(.1,-1.3,p.y)*saturate(.65-.6*n.y);
        grime+=_Field*keel*(.15+1.1*broad.g);
        float3 q=float3(abs(p.x),p.yz);
        float main=smoothstep(-11.4,-13.4,q.z)*smoothstep(1.7,.5,length(q.xy-_Engines.xy));
        float3 a=q-float3(2,-1.012,5.2), b=q-float3(2.2,-.832,-7.1);
        float lift=exp(-2.2*min(dot(a,a),dot(b,b)));
        soot=_Field*saturate(main+.8*lift)*(.2+1.1*broad.g);
    }
    // Screen-space occlusion marks the corners that a cloth cannot reach.
    float corner=smoothstep(.10,.55,1-open);
    // Cloth leaves smears where people clean. Around machines it just builds up.
    grime+=.75*corner*(.5+(_Oil>0 ? chips.y : chips.x));
    grime+=.16*saturate(n.y)*broad.g;
    [branch] if(_Deck>0)
    {
        // Boots polish a lane down the middle, scuff it, and push the
        // dust to the walls. Toes mark the first hand's width above.
        float floorward=smoothstep(.8,.96,n.y)*smoothstep(.16,.06,abs(p.y));
        float lane=exp(-p.x*p.x*2.4);
        float scuff=floorward*lane*smoothstep(.42,.72,chips.x*.7+broad.r*.5);
        float kick=(1-abs(n.y))*exp(-max(p.y,0)*7)*step(-.2,p.y);
        grime+=_Deck*(floorward*(1-.75*lane)*(.25+.8*broad.g)+kick*(.3+.9*chips.x));
        roughness+=_Deck*(.20*scuff-.07*floorward*lane);
        albedo=lerp(albedo,albedo*.74+.02,_Deck*scuff*.6);
    }

    [branch] if(_Oil>0 || _Oil<0 && p.z<-5.45)
    {
        // Oil creeps out of the joints. It runs down whatever is steep, and
        // dries in rings on whatever is level. The crisp edge comes from the
        // finer clouds, so a stain never looks like a blurred picture.
        float level=smoothstep(.60,.90,n.y);
        bool along=abs(n.x)>abs(n.z);
        float2 wall=float2(along?p.z:p.x,p.y), wx=float2(along?dx.z:dx.x,dx.y), wy=float2(along?dy.z:dy.x,dy.y);
        const float2 broadRun=float2(1.35,.42), fineRun=float2(4.3,.8);
        float drip=.6*SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,wall*broadRun,wx*broadRun,wy*broadRun).a
            +.4*SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,wall*fineRun,wx*fineRun,wy*fineRun).a;
        float2 pool=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,p.xz*.83,dx.xz*.83,dy.xz*.83).gb;
        float wet=pool.x+.22*(pool.y-.5)+.12*(chips.y-.5);
        float dried=.55*smoothstep(.60,.64,wet)+.45*smoothstep(.57,.60,wet)*smoothstep(.68,.61,wet);
        float source=broad.r+.20*(chips.x-.5);
        float run=smoothstep(.30,.52,drip*smoothstep(.40,.60,source)+.10*(chips.y-.5));
        // Hands leave their marks on a panel at one height, and boots at another.
        float touch=(1-level)*(exp(-pow(abs(p.y-1.12)*2.4,2))+.7*exp(-max(p.y,0)*6))*smoothstep(.50,.72,chips.x);
        float film=abs(_Oil)*saturate(lerp(.70*run,dried,level)+.5*touch+.22*smoothstep(.45,.85,broad.g));
        // Heat leaves straw and blue rings around the warm end of bare metal.
        float heat=_Metallic*abs(_Oil)*smoothstep(.44,.74,broad.b*.55+broad.g*.45);
        albedo*=lerp(1,lerp(float3(1.02,.80,.56),float3(.58,.62,.78),smoothstep(.35,.95,heat)),.55*heat);
        albedo*=lerp(1,float3(.47,.41,.34),film);
        metal*=1-.45*film;
        roughness=lerp(max(roughness,.62*(1-_Metallic)),.60,.5*film);
    }

    // What the makers of the hull knew about each spot: where hands, boots and
    // loads rub, where it runs hot, what drips on it and where dust stays.
    float oil=0;
    [branch] if(_Handled>0)
    {
        oil=saturate((used.b-.45)/.55);
        float run=saturate(used.b/.45)*(1-abs(n.y));
        if(run>.001)
        {
            float2 hang=float2(p.x+p.z,p.y*.13)*float2(.62,1);
            float2 hx=float2(dx.x+dx.z,dx.y*.13)*float2(.62,1), hy=float2(dy.x+dy.z,dy.y*.13)*float2(.62,1);
            run*=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,hang,hx,hy).a;
        }
        albedo=lerp(albedo,float3(.085,.056,.034),.7*run);
        albedo=lerp(albedo,float3(.014,.012,.010),.8*oil);
        roughness-=.12*oil;
        if(_Metallic>.5) albedo*=Temper(used.g);
        else soot=max(soot,.9*smoothstep(.25,.95,used.g));
        grime+=.5*smoothstep(.45,1,used.a)*(.3+.8*chips.x);
    }

    float resolved=saturate(1.5-pixel/.004);
    float edge=smoothstep(14,62,curve)*resolved;
    // Edges chip in clusters. Faces only collect hairline scratches where
    // the broad smudges say that something keeps rubbing past.
    float chip=smoothstep(.55,.63,edge*_Wear*.62+.75*(chips.y-.5)+.42*(broad.b-.5)+.25+.30*used.r*(.4+edge));
    chip*=max(smoothstep(.02,.25,edge),smoothstep(.55,.90,used.r))*step(.001,_Wear);
    float rub=saturate(fibre.y*(.25+edge)*_Wear*smoothstep(.40,.75,broad.r+.35*edge));

    #if defined(UNITY_INSTANCING_ENABLED)
    // Soil collects against the bottom rail. Break the splash line up with
    // the same clouds and fine flecks that follow each panel's weave.
    [branch] if(homeDirt.w>0 && p.y<.65)
    {
        float height=p.y+.27*(broad.g-.5)+.22*(chips.x-.5)+.09*(fibre.x-.5);
        float dust=1-smoothstep(.04,.48,height);
        float splash=1-smoothstep(.12,.17,height+.26*(chips.y-.5));
        albedo=lerp(albedo,float3(.115,.068,.037),.43*dust+.44*splash);
    }
    #endif
    grime=saturate(grime*_Soil);
    albedo=lerp(albedo,lerp(float3(.105,.088,.068),float3(.33,.265,.19),saturate(.5*n.y+.45)),grime*.62);
    // Old runs stain the paint. They darken pale plates and barely lift navy.
    albedo=lerp(albedo,albedo*.42+.012,saturate(runs)*.6);
    roughness+=.14*saturate(runs);
    albedo*=1-.84*saturate(soot);
    float cover=saturate(grime*.9+soot);
    roughness=lerp(roughness,.80,cover*.8);
    coat*=1-cover;
    metal*=1-.7*cover;

    float bare=chip*(1-.6*cover);
    // Where boots and loads wear a face through, the metal is dull and dirty. Only edges shine.
    float trodden=smoothstep(.55,.90,used.r)*(1-smoothstep(.02,.25,edge));
    albedo=lerp(albedo,_Metallic>.5?albedo*1.25+.06:lerp(float3(.50,.50,.49),float3(.17,.165,.155),trodden),bare);
    metal=max(metal,bare*(1-.6*trodden));
    roughness=lerp(roughness,.40+.25*(chips.x-.5),bare);
    albedo=lerp(albedo,albedo*.8+.09,rub*.55);
    roughness+=.22*rub;
    coat*=1-saturate(bare+.7*rub);

    [branch] if(_Eroded>0 && _Plating>0 && !sheltered)
    {
        // Acid and heat take the paint from exposed faces first and leave
        // dull, pitted metal with a stained edge.
        float eat=_Eroded*1.5+.55*(broad.b-.5)+.75*(broad.g-.5)+.22*n.y+.18*(chips.y-.5);
        float bald=smoothstep(.62,.72,eat), stain=smoothstep(.40,.64,eat);
        albedo=lerp(albedo,albedo*float3(.62,.50,.34),stain*.8);
        albedo=lerp(albedo,lerp(float3(.13,.115,.10),float3(.30,.27,.23),chips.x),bald);
        roughness=lerp(roughness,.62+.3*chips.y,max(bald,.5*stain));
        metal=max(metal*(1-bald),.55*bald);
        coat*=1-max(bald,stain);
    }
    [branch] if(_ScourDust.a>0 && !sheltered)
    {
        // Skin that went through the ground lost its paint in long scratches
        // and holds the soil. Splashes reach a little above that line.
        float under=_Scour.w-dot(p,_Scour.xyz)+1.3*(broad.g-.5), below=smoothstep(-.9,.5,under);
        float2 way=float2(p.z*.045,p.x*.6+p.y*.8);
        float scratch=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,way,float2(dx.z*.045,dx.x*.6+dx.y*.8),float2(dy.z*.045,dy.x*.6+dy.y*.8)).r;
        float raw=.85*below*smoothstep(.58,.70,scratch+.12*(chips.x-.5));
        float caked=.85*saturate(below*(.25+1.1*broad.g))*(1-.7*raw);
        albedo=lerp(albedo,lerp(float3(.40,.40,.39),float3(.56,.55,.53),chips.y),raw);
        roughness=lerp(roughness,.36+.25*chips.x,raw);
        albedo=lerp(albedo,_ScourDust.rgb*(.6+.8*chips.x),caked);
        roughness=lerp(roughness,.92,caked);
        metal=lerp(max(metal,raw),0,caked);
        coat*=1-max(raw,caked);
    }
    #ifdef _CRUMPLED
    [branch] if(wear.crush+wear.scrape+wear.eaten+wear.soil+wear.burnt>.004)
    {
        float ridge;
        float3 bend=Creases(p,pixel,ridge);
        float crush=wear.crush;
        fold+=bend*crush*crush*(1.25-.25*crush);
        // Paint cracks along the creases, then flakes from the faces between
        // them. A rim of grey primer separates it from the bright metal.
        float loose=.54*crush+.46*ridge*crush+.60*(broad.b-.5)+.65*(chips.y-.5);
        float flaked=smoothstep(.80,.86,loose), primed=smoothstep(.72,.78,loose);
        // Long strokes the way the hull slid, laid over each other.
        // Project along the face's main axis, so the strokes run straight over
        // folded metal.
        float3 face=abs(n), up=face.x>face.y&&face.x>face.z?float3(1,0,0):face.y>face.z?float3(0,1,0):float3(0,0,1);
        float3 across=normalize(cross(up,wear.way)+1e-4);
        float2 run=float2(dot(p,wear.way)*.16,dot(p,across)*1.9);
        float2 rx=float2(dot(dx,wear.way)*.16,dot(dx,across)*1.9), ry=float2(dot(dy,wear.way)*.16,dot(dy,across)*1.9);
        float4 drag=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,run,rx,ry);
        float4 fine=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,run*4.3+.37,rx*4.3,ry*4.3);
        float score=wear.scrape*(.52+1.3*(drag.b-.5)+1.1*(fine.b-.5)-.5*(broad.g-.5));
        float gouge=smoothstep(.55,.64,score);
        primed=max(primed,smoothstep(.40,.50,score));
        fold+=across*(wear.scrape*(fine.r-.5)*.8*saturate(2-pixel*90));
        float bright=max(flaked,gouge);
        albedo=lerp(albedo,float3(.20,.205,.19),primed*(1-_Metallic));
        albedo=lerp(albedo,lerp(float3(.44,.44,.43),float3(.62,.61,.59),fine.g),bright);
        albedo*=1-.45*ridge*crush*(1-bright);
        metal=lerp(max(metal,bright),0,primed*(1-bright)*(1-_Metallic));
        roughness=lerp(roughness,.62,primed);
        roughness=lerp(roughness,.30+.30*fine.g,bright);
        roughness=max(roughness,.42*crush);
        coat*=1-saturate(max(primed,1.3*crush));
        // Friction at speed chars the paint that is left.
        float charred=smoothstep(.25,.65,wear.burnt*(.55+.9*broad.g)+.25*(chips.y-.5))*(1-.8*bright);
        albedo*=1-.82*charred;
        roughness=lerp(roughness,.85,charred);
        coat*=1-charred;
        // Eaten through from the outside. Paint blisters and the metal turns
        // to dark, brittle oxide with a stained border.
        float rot=wear.eaten+.42*(broad.b-.5)+.45*(chips.y-.5)+.2*(chips.x-.5);
        float blister=smoothstep(.10,.34,rot), oxide=smoothstep(.34,.52,rot);
        albedo=lerp(albedo,albedo*float3(.60,.47,.28),blister);
        albedo=lerp(albedo,lerp(float3(.035,.026,.020),float3(.17,.082,.036),chips.x*broad.g*2),oxide);
        metal*=1-oxide;
        coat*=1-blister;
        roughness=lerp(roughness,.92,max(oxide,.6*blister));
        fold+=bend*blister*.5;
        // Ground is packed into every hollow and rubbed thin on the ridges.
        float smear=wear.scrape>.02?drag.a:broad.r;
        float packed=wear.soil*(.45+1.3*(broad.g-.5)+.9*(smear-.5)+.5*(chips.y-.5)+.12*n.y)-.12*ridge-.22*gouge;
        packed=saturate(3.2*packed-.35)*.9;
        albedo=lerp(albedo,wear.dust*(.6+.8*chips.x),packed);
        albedo*=1-.35*wear.soil*(1-packed)*saturate(broad.g+.2);
        metal*=1-packed;
        coat*=1-packed;
        roughness=lerp(roughness,.95,packed);

        // The coating splits at the free edge of the fold, exposing fresh alloy
        // even where the scrape packed soil into the surrounding paint.
        float lip=smoothstep(.51,.62,wear.torn+.32*(chips.y-.5)+.18*(fine.b-.5));
        albedo=lerp(albedo,float3(.68,.77,.84)*(.9+.2*fine.g),lip);
        metal=lerp(metal,1,lip);
        roughness=lerp(roughness,.24+.14*fine.g,lip);
        coat*=1-lip;
    }
    #endif

    // Relief finer than a pixel becomes roughness instead of sparkle.
    float3 lean=slope-n*dot(slope,n);
    float hidden=relief*saturate(pixel*_Pitch*160);
    roughness=sqrt(saturate(roughness*roughness+hidden*hidden*2));

    SurfaceData s=(SurfaceData)0;
    s.albedo=saturate(albedo);
    s.metallic=metal;
    s.smoothness=GeometricNormalFiltering(1-clamp(roughness,.07,.96),n,.12,.20);
    s.occlusion=1-.55*corner;
    s.emission=_EmissionColor.rgb;
    #ifndef HULL_TABLE
    // Swift's bunk drawers. In rest space the box slides with the light.
    // Only the inner back, bottom and cheeks receive the strip's wash.
    [branch] if(_DrawerLight.w>0)
    {
        float3 d=p-_DrawerLight.xyz;
        float endFade=saturate((.433-abs(d.z))/.035);
        float back=abs(d.x)<.004 && n.x>.8 ? 1 : 0;
        float inside=max(back,max(step(.8,n.y)*step(.04,-d.y),step(.32,-d.z*n.z)));
        float lens=back*Joint(abs(d.y),.003,pixel)*Joint(abs(d.z),.433,pixel);
        float slot=back*Joint(abs(d.y),.006,pixel)*Joint(abs(d.z),.436,pixel);
        s.albedo*=1-.9*slot;
        float wash=inside*(.6+.4*endFade)/(1+65*dot(d.xy,d.xy));
        s.emission+=wash*s.albedo*half3(3.6,1.85,.72)+lens*half3(6,3.2,1.2);
    }
    #endif
    s.alpha=1;
    s.clearCoatMask=saturate(coat);
    s.clearCoatSmoothness=GeometricNormalFiltering(_ClearCoatSmoothness-.10*broad.g-.05*chips.x,n,.12,.20);
    s.normalTS=normalize(n-relief*lean-(fold-n*dot(fold,n))); // in rest space
    return s;
}
#endif
