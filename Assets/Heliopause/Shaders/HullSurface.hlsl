#ifndef HELIOPAUSE_HULL_SURFACE
#define HELIOPAUSE_HULL_SURFACE

// Relief slices hold tangent slopes, height and hairline scratches. Grunge
// holds wiped smears, soft smudges, chip clusters and vertical runs.
// HullFinish generates both once. Coordinates are rest-space ship metres.
TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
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

// Frames and stringers between the modelled butt joints. The pitch drifts
// along the hull, and distances follow the skin rather than the deck axes.
Sheet Plates(float3 p,float3 n,float pixel)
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
    float dz=min(aft,s.behind)*tilt.x;

    float across=side?p.y:p.x;
    float2 row=float2(frame,side?17+sign(n.x):3);
    float t=across/rise+Scatter(row), cell=floor(t), up=(t-cell)*rise;
    s.below=side?rise-up:10;
    float dt=min(up,rise-up)*tilt.y;

    s.gap=max(Joint(dz,.0016,pixel),Joint(dt,.0016,pixel)*sure);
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
    float r=min(length(head),length(seam)+(1-sure));
    float seen=saturate(2-pixel/.0026);
    s.stud=saturate((.0036-r)/pixel+.5)*seen;
    s.gap=max(s.gap,Joint(abs(r-.0041),.0005,pixel)*.7*seen);
    return s;
}

SurfaceData Finish(float3 p,float3 n,float2 uv,half open)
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
    half4 figure=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
    float3 albedo=lerp(_BaseColor.rgb,_Tint.rgb,saturate(fibre.x+.4*(chips.y-.5)))*figure.rgb;
    float smoothness=_Smoothness, coat=_ClearCoatMask, metal=_Metallic, relief=_Relief;
    albedo*=1+.07*batch+.10*(broad.g-.5);
    // Wiping and handling leave gloss that only shows in the reflections.
    float roughness=1-smoothness+.05*batch+.20*(broad.g-.5)+.16*(chips.x-.5)*(1-.6*coat)+.6*(1-figure.a);

    float grime=0, soot=0, runs=0;
    [branch] if(_Plating>0)
    {
        Sheet s=Plates(p,n,pixel);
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
    [branch] if(_Field>0)
    {
        // Landing jets throw dust over the keel and bake the skin around
        // the nozzles. Positions are the outlets in KestrelDrives.
        float keel=smoothstep(.1,-1.3,p.y)*saturate(.65-.6*n.y);
        grime+=_Field*keel*(.15+1.1*broad.g);
        float3 q=float3(abs(p.x),p.yz);
        float main=smoothstep(-11.4,-13.4,q.z)*smoothstep(1.7,.5,length(q.xy-float2(3.66,1.45)));
        float3 a=q-float3(2,-1.012,5.2), b=q-float3(2.2,-.832,-7.1);
        float lift=exp(-2.2*min(dot(a,a),dot(b,b)));
        soot=_Field*saturate(main+.8*lift)*(.2+1.1*broad.g);
    }
    // Screen-space occlusion marks the corners that a cloth cannot reach.
    float corner=smoothstep(.10,.55,1-open);
    grime+=.75*corner*(.5+chips.x);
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

    float resolved=saturate(1.5-pixel/.004);
    float edge=smoothstep(14,62,curve)*resolved;
    // Edges chip in clusters. Faces only collect hairline scratches where
    // the broad smudges say that something keeps rubbing past.
    float chip=smoothstep(.55,.63,edge*_Wear*.62+.75*(chips.y-.5)+.42*(broad.b-.5)+.25);
    chip*=smoothstep(.02,.25,edge)*step(.001,_Wear);
    float rub=saturate(fibre.y*(.25+edge)*_Wear*smoothstep(.40,.75,broad.r+.35*edge));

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
    albedo=lerp(albedo,_Metallic>.5?albedo*1.25+.06:float3(.50,.50,.49),bare);
    metal=max(metal,bare);
    roughness=lerp(roughness,.40+.25*(chips.x-.5),bare);
    albedo=lerp(albedo,albedo*.8+.09,rub*.55);
    roughness+=.22*rub;
    coat*=1-saturate(bare+.7*rub);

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
    s.alpha=1;
    s.clearCoatMask=saturate(coat);
    s.clearCoatSmoothness=GeometricNormalFiltering(_ClearCoatSmoothness-.10*broad.g-.05*chips.x,n,.12,.20);
    s.normalTS=normalize(n-relief*lean); // in rest space
    return s;
}
#endif
