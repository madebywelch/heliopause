# Curved service panels follow the loft's (station, girth) chart. Retainers
# sit on the same normal as the surrounding skin, even around the flare.
rivets=[];slots=[];crown=[]
def bolt(side,x,u,r=.019,level=.026):
    n=normal(x,u,side)
    a=V((1,0,0)).cross(n).normalized()
    c=n.cross(a)
    p=F(x,u,side,level)
    points=[]
    for h,rr in ((0,r),(.005,r*.92),(.009,r*.70)):
        points+=[p+h*n+(cos(t)*a+sin(t)*c)*rr for t in line(0,2*pi,10)[:-1]]
    crown.append(u>1)
    rivets.append(points)
    slots.append([p+.0095*n+(cos(t)*a+sin(t)*c)*r*.435 for t in line(0,2*pi,6)[:-1]])
def close_bolts():
    for isroof in (True,False):
     for m,cloud,n in ((blade,rivets,10),(carbon,slots,6)):
        vertex=[];faces=[]
        for group,roof in zip(cloud,crown):
            if isroof!=roof:continue
            base=len(vertex)
            vertex.extend(group)
            k=len(group)//n-1
            for j in range(k):
                for i in range(n):
                    a=base+j*n
                    faces.append((a+i,a+(i+1)%n,a+n+(i+1)%n,a+n+i))
            faces.append(tuple(range(base+k*n,base+k*n+n)))
        mesh(skin if isroof else keel,'Flush titanium retainers'if n==10 else 'Hex sockets',vertex,faces,m,smooth=False)
def plate(c,side,name,x,u,w,h,m=warm,depth=.027,edge=.012,skew=.0,r=.19,screws=False):
    cols=max(6,int(w/.077));rows=max(6,int(h*37))
    f=[];v=[];seam=[]
    n=cols+1
    def pt(t,k):
        f=max(0,abs(t)-1+r)/r
        half=.5*w-.5*min(w,h*2.7)*r*(1-sqrt(max(0,1-f*f)))
        return x+k*half+skew*t,u+t*h*.5
    pairs=[]
    for t in line(-1,1,rows):
        pairs.append([pt(t,k) for k in line(-1,1,cols)])
    for row in pairs:
        v.extend([F(xx,uu,side,depth)for xx,uu in row])
    for i in range(rows):
        for j in range(cols):
            l=i*n+j;face=(l,l+1,l+1+n,l+n)
            f.append(face if side<0 else face[::-1])
    seam=pairs[0]+[row[-1]for row in pairs[1:]]+pairs[-1][-2::-1]+[row[0]for row in pairs[-2:0:-1]]
    if edge:surface_line(c,name+' • seal',seam,side,edge,seal,depth-.003,True)
    plate=mesh(c,name,v,f,m)
    if depth>.012:
        mod=plate.modifiers.new('Laminate','SOLIDIFY')
        mod.thickness=depth+.003
        bevel(plate,min(.005,depth*.2),2)
    if screws:
        for k in (-1,1):
            for t in (-1,1):
                xx,uu=pt(.75*t,k*.843)
                bolt(side,xx,uu,min(.023,w*.035),depth+.001)
    return plate
def duct(side,x,u,w,h,tilt=0):
    plate(skin,side,'Intake / raised shoulder',x,u,w+.13,h+.043,warm,.026,.010,tilt,.40,True)
    plate(skin,side,'Intake / inner lip',x,u,w,h,slate,.045,.016,tilt,.48)
    plate(skin,side,'Intake / shadow well',x,u,w-.086,h*.83,carbon,.051,.009,tilt,.46)
    for i in range(3):
        k=(i-1)*.47
        plate(skin,side,'Weather separator',x+tilt*k,u+k*h*.5,w-.19,h*.076,steel if i==2 else slate,.075,.003,0,.2)
    plate(skin,side,'Intake / raked edge',x+tilt*.82,u+.40*h,w-.165,h*.09,blade,.078,.005,0,.2)
def marker(c,side,x,u,w,h,shade=light):
    plate(c,side,'Marker bed',x,u,w,h,slate,.022,.009,0,.74)
    plate(c,side,'Optical well',x,u,w*.83,h*.68,carbon,.035,.005,0,.65)
    plate(c,side,'Refractor',x,u,w*.57,h*.37,shade,.044,0,0,.57)
def joint(c,x,t0,t1,d,side,r=.0065):
    surface_line(c,'Butt joint',[(x+d*i*i*(3-2*i),mix(t0,t1,i))for i in line(0,1,64)],side,r,gap,.004)
for side in (-1,1):
    # Keel fairings and pressure service. The forward assembly wraps along
    # the shoulder of the observation window.
    for x,rake in [(-12.1,.27),(-9.82,-.47),(-7.38,-.26),(-4.5,-.75),(-2.02,-.72),(.42,-.34),(2.52,-.31),(5.69,.58),(7.54,.52),(9.62,.28),(11.84,.16)]:
        joint(keel,x,.21,1,rake,side,.0075)
    for x,rake in [(-12.32,.37),(-10.06,.49),(-7.14,.40),(-4.36,.91),(-1.28,1.04),(.86,.68),(2.74,-.39),(5.43,-.65),(7.32,-.74),(10.35,.35),(11.9,.31)]:
        joint(skin,x,2,3,rake,side)
    for x,h in [(1.77,.12),(2.83,.0),(5.39,.0),(6.19,-.2),(9.95,.13),(11.67,.13)]:
        joint(skin,x,1,2,h,side)
    surface_line(skin,'Continuous roof spar',[(x,2.53+.078*smooth(-8,-2,x))for x in samples(-11.82,10.74)],side,.0075,gap,.001)
    surface_line(keel,'Keel heat shield',[(x,.228+.054*sin(x*.37))for x in samples(-12.58,12.49)],side,.010,slate,.008)
    for x in (-11.4,-10.25,-8.88,-7.52,-6.15,-4.72,-3.26,-1.95,-.65,.58,1.82,2.67,5.53,6.28,7.34,8.37,9.65,10.87):
        bolt(side,x,.985,.022,.025);bolt(side,x,2.092,.021,.008)
    # Wide access plates, chamfered edges and inlaid catches.
    for x,u,w,h,tilt in [(-10.68,.61,1.38,.16,-.084),(-3.47,.48,1.12,.145,.105),(-1.31,.705,1.35,.174,.113),(.842,.786,1.015,.122,.032),(6.06,.641,.878,.139,.095),(10.46,.623,1.677,.121,.032)]:
        plate(keel,side,'Service door / belly',x,u,w,h,warm,.026,.012,tilt,.26,True)
        plate(keel,side,'Flush release',x+.263*w,u,w*.191,h*.124,steel,.037,.005)
    for x,u,w,h,tilt in [(-10.99,2.34,1.12,.29,.13),(-7.97,2.285,1.71,.296,.205),(-5.44,2.38,2.085,.307,.18),(-2.33,2.273,1.527,.224,.118),(1.14,2.84,1.55,.193,-.11),(5.86,2.618,1.078,.112,-.093),(9.67,2.835,2.38,.174,.052)]:
        plate(skin,side,'Flush inspection hatch',x,u,w,h,porcelain,.019,.009,tilt,.22,True)
        for k in (-1,1):
            xx=x+tilt*(-.8)+k*.232*w
            plate(skin,side,'Recessed cam',xx,u-.392*h,.113,.014,slate,.025,.004)
            plate(skin,side,'Lock flag',xx+.021,u-.392*h,.04,.004,blade,.032,0)
    for x,u,w,h in [(-11.41,.821,.61,.064),(-3.96,.382,.542,.04),(-.05,.492,.53,.041),(1.7,.584,.343,.035),(6.467,.467,.51,.041),(9.872,.62,.494,.049)]:
        marker(keel,side,x,u,w,h)
    marker(skin,side,1.97,1.778,.425,.129)
    marker(skin,side,5.69,1.627,.415,.115)
    marker(skin,side,11.39,1.45,.435,.27,green if side<0 else red)
    marker(skin,side,-2.0,2.098,.269,.05)
    # A concertina expansion boot and angled reversing shutters behind each intake.
    duct(side,-.34,2.422,1.77,.139,-.097)
    duct(side,3.67,2.41,1.46,.165,.086)
    duct(side,6.065,2.272,1.105,.128,.082)
    for x,u in [(-9.488,2.394),(-3.488,2.59),(.89,.968),(2.15,2.311),(6.4,.743),(8.01,.601)]:
        layer=skin if u>1 else keel
        plate(layer,side,'Purge vent',x,u,.531,.078,slate,.018,.009,.016,.31)
        for k in range(5):plate(layer,side,'Fin',x+(k-2)*.087,u,.032,.048,blade,.033,.002,.016)
    # Lift thruster heating panels and wing root access.
    for x,u in [(7.211,.43),(8.219,.722),(10.646,.746)]:
        plate(keel,side,'Wing root / expansion plate',x,u,.835,.093,belly,.026,.008,.07,.24,True)
    plate(skin,side,'Tinted overhead aperture',-6.872,2.859,3.25,.203,smoke,.026,.024,.034,.49)
    for x in (-7.93,-7.263,-6.571,-5.928):
        plate(skin,side,'Overhead spar',x,2.859,.047,.202,steel,.041,.005,.022)
    plate(skin,side,'Antenna saddle',-.848,2.947,2.15,.102,slate,.036,.014,.265,.65)
    plate(skin,side,'Ka-band radome',-.886,2.947,2.08,.091,warm,.098,.009,.291,.68)
    plate(skin,side,'Thermal slot',3.618,2.878,3.31,.169,slate,.022,.013,.17,.31)
    for j in range(16):
        plate(skin,side,'Conformal radiator',2.162+j*.197,2.878,.132,.151,steel,.037,.003,.155)
    if side>0:
        # Companionway clerestory on the side opposite the airlock.
        plate(skin,side,'Port recess',3.752,1.61,2.984,.538,slate,.024,.023,.032,.68,True)
        plate(skin,side,'Reflective port',3.752,1.61,2.814,.455,smoke,.052,.013,.032,.68)
        for x in (3.102,4.271):
            plate(skin,side,'Port bridge',x,1.61,.052,.474,steel,.069,.005,.024)
    # Tailboard detail frames the aft service edge.
    surface_line(keel,'Thermal break',[(12.661,u) for u in line(.036,2.864,96)],side,.019,steel,.011)
close_bolts()

# Slatted pressure vents line the narrow trailing edge between the nacelles.
cube(keel,'Transom / throat',(12.692,0,3.222),(.052,4.82,.147),slate,.021)
cube(keel,'Transom / pressure slots',(12.727,0,3.216),(.021,3.055,.103),carbon,.009)
for j in range(-13,14):
    cube(keel,'Pressure fin',(12.747,j*.11,3.216),(.032,.019,.104),steel,.004,(.36,0,0))
for side in (-1,1):
    cube(keel,'Tail light / surround',(12.728,side*1.934,3.221),(.056,.769,.111),seal,.027)
    cube(keel,'Tail light / lens',(12.754,side*1.934,3.221),(.027,.68,.064),smoke,.013)
    cube(keel,'Rear running light',(12.767,side*1.966,3.221),(.012,.538,.024),red,.005)
    cube(keel,'Tail illumination',(12.766,side*1.636,3.221),(.012,.043,.024),light,.004)
