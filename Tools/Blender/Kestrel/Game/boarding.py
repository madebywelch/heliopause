"""Articulate the photographed Kestrel entry. Runs in a temporary export scene."""

from math import cos,pi
from pathlib import Path
import runpy

import bpy
from mathutils import Vector
import boarding as source


# Coordinates as in Source/boarding.py, measured from centre of the hatch.
D=source.DECK
flank=runpy.run_path(str(Path(__file__).with_name('flank.py')))
skin,outline,HALF,SILL,HEAD,GAP,SLOT=(flank[k] for k in ('skin','outline','HALF','SILL','HEAD','GAP','SLOT'))
ROOM,END=.957,3.86       # half width of the porch and where its outer wall stands
STEP=.030                # the stop that the leaf seals on, inside the opening
BACK=.071                # inner face of the leaf below the skin
RAILS=1.02,1.74          # height of the two rails that carry the leaf


def cut(w,b,t,chamfer,foot=None):
    """Eight flats. Chamfer the brow more than the kick edge for foot room."""
    shoe=chamfer if foot is None else foot
    return [(w-shoe,b),(w,b+shoe),(w,t-chamfer),(w-chamfer,t),
            (-w+chamfer,t),(-w,t-chamfer),(-w,b+shoe),(-w+shoe,b)]


def ring(part,name,mat,outer,inner,a,b,radius):
    # Keep both ends of every profile open, including the sight-glass rebate.
    n=len(outer)
    assert len(inner)==n and a<b
    points=[(x,d,z) for d in (a,b) for profile in (outer,inner) for x,z in profile]
    faces=[]
    for i in range(n):
        j=(i+1)%n
        faces.extend(((i,j,j+n,i+n),(i+2*n,i+3*n,j+3*n,j+2*n),
                      (i,i+2*n,j+2*n,j),(i+n,j+n,j+3*n,i+3*n)))
    part.add((name,mat,radius),points,faces)


def collar(frame):
    # Paired, open-bottom forgings sit on the existing floor pan. Between
    # the two black lips is a 72 mm dry slot for the moving pressure leaf.
    outer=cut(.956,2.251,4.34,.053,.011)
    seat=cut(.816,2.251,4.282,.308,.149)
    def horseshoe(label,material,outer,inner,a,b,r):
        profile=outer+inner[::-1]
        frame.prism(label,material,[(z,x) for x,z in profile],a,b,axis=1,bevel=r)

    for cabin in (True,False):
        back,front=(2.515,2.639) if cabin else (2.724,2.753)
        horseshoe('Portal casting','graphite',outer,seat,back,front,.006)
        # Raised shoulders taper into the headliner. The last return bears
        # directly on the black gasket, clear of the travelling leaf.
        def face(a,b):
            return (back-b,back-a) if cabin else (front+a,front+b)
        horseshoe('Outer shoulder','liner',cut(.945,2.252,4.335,.114,.031),
                  cut(.837,2.252,4.294,.296,.143),*face(0,.011),.003)
        horseshoe('Clamp yoke','pearl',cut(.915,2.253,4.33,.197,.093),
                  cut(.858,2.253,4.307,.274,.134),*face(.011,.016),.002)
        horseshoe('Seat lip','rubber',cut(.837,2.252,4.294,.296,.143),
                  seat,*face(0,.008),.003)
        a,b=(2.639,2.6455) if cabin else (2.7175,2.724)
        horseshoe('Blade wiper','rubber',cut(.836,2.251,4.295,.304,.148),seat,a,b,.002)
        for side in (-1,1):
            for x,z in ((.865,4.193),(.888,3.869),(.888,2.746),(.888,2.492)):
                # Captive hex fasteners clamp the replaceable shoulder strip.
                h=.011 if z>4 else .016
                a,b=face(h,h+.003)
                frame.rod('Shoulder seat','rubber',(side*x,a,z),(side*x,b,z),.016,24,.0008)
                a,b=face(h+.003,h+.006)
                frame.rod('Shoulder stud','brass',(side*x,a,z),(side*x,b,z),.010,6,.001)

    # The inboard wash is a real vestibule fixture, fed by the porch bus.
    frame.box('Inboard baffle','graphite',-.567,.567,2.078,2.197,4.291,4.326,.012)
    frame.box('Inboard wash','flood',-.518,.518,2.112,2.168,4.287,4.291,.0015)


def shutter_leaf(leaf):
    centre=2.6815
    def plate(label,finish,profile,lo,hi,radius):
        leaf.prism(label,finish,[(z,x) for x,z in profile],lo,hi,axis=1,bevel=radius)

    # One hollow machined spine and a through aperture. Nothing, including
    # an outboard lock boss, may occupy the space behind the glass.
    window=cut(.351,3.443,4.032,.159)
    seat=cut(.369,3.425,4.050,.169)
    rim=cut(.438,3.356,4.119,.209)
    shell=cut(.496,2.264,4.295,.012)
    ring(leaf,'Pressure web','liner',shell,seat,centre-.013,centre+.013,.003)
    ring(leaf,'Sight gasket','rubber',seat,window,centre-.018,centre+.018,.002)
    plate('Observation pane','glass',window,centre-.009,centre+.009,.0015)

    # Offset the handles across the leaf, not in depth. Each opens into its
    # own pocket, yielding 39 mm for gloved fingers inside a 68 mm cassette.
    for face in (-1,1):
        def depth(a,b):
            return sorted((centre+face*a,centre+face*b))
        def band(name,mat,bounds,hole,a,b,r=.002):
            ring(leaf,name,mat,bounds,hole,*depth(a,b),r)
        def pad(name,mat,outline,a,b,r=.002):
            plate(name,mat,outline,*depth(a,b),r)
        def cap(name,mat,x,z,r,a,b,n=32):
            lo,hi=depth(a,b)
            leaf.rod(name,mat,(x,lo,z),(x,hi,z),r,n,.0007)
        band('Weather skin','pearl',cut(.493,2.319,4.21,.16),rim,.013,.023,.004)
        band('Pane liner','petrol',rim,seat,.013,.021)
        band('Capture flange','edge',cut(.434,3.360,4.115,.207),
             cut(.385,3.409,4.066,.178),.021,.027)
        band('Glass bead','rubber',cut(.385,3.409,4.066,.178),seat,.021,.024,.001)
        for sign in (-1,1):
            for x,h in ((.409,3.7375),(.174,3.385),(.174,4.090)):
                cap('Flange stud','graphite',sign*x,h,.012,.027,.030,24)
                cap('Flange key','edge',sign*x,h,.006,.030,.0315,6)
        # Pressed load path around the lower panel and a replaceable kick strip.
        field=cut(.457,2.508,3.295,.142)
        band('Lower swage','pearl',field,cut(.409,2.556,3.247,.114),.023,.031,.003)
        pad('Impact insert','petrol',cut(.402,2.563,3.24,.109),.023,.025,.0008)
        pad('Toe guard','liner',cut(.420,2.375,2.481,.044),.023,.028)
        for z in (2.412,2.445):
            pad('Toe rib','edge',cut(.358,z-.005,z+.005,.004),.028,.031,.001)
        for i in (-1,0,1):
            z=2.896+i*.124
            pad('Shear rib','liner',cut(.341,z-.029,z+.029,.024),.025,.032,.003)

        u=face*.6205
        def rail(w,b,t,c):
            return [(u+x,z) for x,z in cut(w,b,t,c)]
        pocket=rail(.086,2.957,3.591,.051)
        ring(leaf,'Lock rail','petrol',rail(.1245,2.264,4.295,.004),pocket,
             *depth(-.027,.027),.004)
        band('Finger guard','brass',rail(.106,2.937,3.611,.061),pocket,.027,.031,.0015)
        pad('Hand recess','rubber',rail(.092,2.951,3.597,.054),-.031,-.027,.001)
        # The two return bends terminate in turned bushes on the back wall.
        a=centre-face*.016
        b=centre+face*.023
        leaf.bent_rail('Recess pull','rail',u,[(a,3.066),(b,3.066),(b,3.482),(a,3.482)],.011,.028)
        for z in (3.066,3.482):
            cap('Pull bearing','brass',u,z,.032,-.027,-.016)
            cap('Pull collar','liner',u,z,.018,-.016,-.009)
        # Side reinforcement continues above and below the glove pocket.
        for lo,hi in ((2.559,2.901),(3.648,3.993)):
            pad('Channel return','liner',rail(.08,lo,hi,.041),.027,.031,.0015)
            for z in (lo+.052,hi-.052):
                cap('Channel lock','brass',u,z,.012,.031,.033,6)
    leaf.box('Pocket tail','liner',.745,.942,2.652,2.711,2.264,4.295,.003)
    leaf.box('Bottom sweep','rubber',-.745,.942,2.651,2.712,2.252,2.264,.002)


def doors(col,mats):
    frame=source.Parts(col,mats,'Pressure tracks',(0,2.60,D))
    collar(frame)
    # Lap the head of the pressure casting over the sliding cassette. Leave
    # the upper face of the travelling door clear of the return at 4.295 m.
    frame.box('Baffle feed','graphite',-.36,.36,2.15,2.606,4.319,4.357,.006)
    frame.box('Track header','graphite',-1.212,1.38,2.575,2.77,4.297,4.39,.006)
    frame.box('Aft header','graphite',1.115,1.45,2.39,2.763,4.297,4.389,.005)
    frame.box('Sill backing','graphite',-1.247,1.247,2.523,2.80,1.50,2.232,.008)
    frame.box('Inboard jamb','graphite',-1.18,-.94,2.632,2.738,1.50,4.357,.006)
    frame.box('Aft sill','graphite',.93,1.215,2.632,2.738,1.50,2.239,.006)
    # The boot drawers occupy the forward pocket. The full panel travels aft.
    leaf=source.Parts(col,mats,'Aft leaf',(0,2.6815,3.266))
    stile=source.Parts(col,mats,'Fore leaf',(0,2.6815,3.266))
    for sign in (1,-1):
        def span(a,b):
            return sorted((sign*a,sign*b))
        frame.box('Porch wall','petrol',*span(ROOM,1.20),2.724,END+.02,2.05,4.40,.006)
        frame.box('Inner reveal','petrol',*span(ROOM,1.20),2.60,2.639,1.50,4.44,.006)
        if sign<0:
            frame.box('Strike plate','liner',*span(.846,.953),2.640,2.723,2.254,4.286,.004)
            frame.box('Compression seal','rubber',*span(.837,.846),2.650,2.713,2.254,4.286,.002)
        else:
            frame.box('Pocket lining','rubber',*span(.953,2.608),2.638,2.64,2.261,4.275,.0005)
    stile.box('Pressure edge','rubber',-.837,-.823,2.651,2.712,2.252,4.295,.004)
    stile.box('Stile','liner',-.823,-.745,2.646,2.717,2.252,4.295,.008)
    frame.box('Sill seal','rubber',-.837,.91,2.65,2.713,2.249,2.252,.001)
    shutter_leaf(leaf)
    leaf.link()
    stile.link()
    frame.link()


def strips(part,name,mat,toward,*rings,lower=None):
    """Smooth bands between closed rings, facing the way toward(middle) tells. The
    points of a ring that lie at its bottom can take a finish of their own."""
    for a,b in zip(rings,rings[1:]):
        n=len(a)
        assert len(b)==n
        faces={}
        for i in range(n):
            j=(i+1)%n
            p,q,r,s=(Vector(v) for v in (a[i],a[j],b[j],b[i]))
            normal=(r-p).cross(s-q)
            if normal.length<1e-9: continue
            face=(i,j,j+n,i+n)
            if normal.dot(toward((p+q+r+s)/4))<0: face=face[::-1]
            faces.setdefault(lower if lower and 66<=i<78 else mat,[]).append(face)
        for finish,polys in faces.items():
            part.add((name,finish,0),[*a,*b],polys,len(polys))


def inward(p):
    # Towards the middle of the opening.
    return Vector((-p.x,0,D+1-p.z))


def porch(col,mats):
    """The room between the doors, as wide as the pressure door, and its narrow way out."""
    part=source.Parts(col,mats,'Porch')
    half,low,high=SLOT
    # Beams on both sides of the ladder slot carry the floor.
    part.box('Landing bed','liner',-1.085,1.085,2.768,END+.02,2.232,2.242)
    part.box('Landing grip','grip',-.75,.75,2.907,END,2.242,2.25,.003)
    part.box('Floor beam','graphite',-1.085,1.085,2.768,3.40,2.06,2.232,.004)
    for sign in (-1,1):
        span=lambda a,b: sorted((sign*a,sign*b))
        part.box('Floor beam','graphite',*span(.285,1.085),3.395,END+.02,2.06,2.232,.004)
        part.box('Side tread','graphite',*span(.75,ROOM),2.906,END,2.242,2.247)
        for k in range(11):
            part.box('Scuppers','rubber',*span(.869,.931),3.02+.052*k,3.038+.052*k,2.247,2.249,.0008)
    top=HEAD+.045+D
    part.box('Weather head','graphite',-1.19,1.19,2.704,END+.02,top,top+.05,.006)
    part.box('Ceiling tray','liner',-.936,.936,2.76,END,top-.012,top)
    for s in (2.919,3.62):
        part.box('Glare baffle','graphite',-.765,.765,s-.052,s+.052,top-.026,top-.012,.004)
        part.box('Recess lighting','flood',-.71,.71,s-.022,s+.022,top-.030,top-.026,.0015)

    # The outer wall, then the jamb with a step that the leaf seals on.
    wide=outline(HALF,SILL,HEAD,.24,.07)
    tight=outline(HALF-STEP,0,HEAD-STEP,.21,.04)
    def flat(ring,y): return [(x,y,z+D) for x,z in ring]
    def on(ring,off): return [skin(x,z,off) for x,z in ring]
    def edge(p):
        x,z=p[0],p[1]-1.06
        k=1/max(abs(x)/(ROOM+.03),abs(z)/1.10)
        return x*k,z*k+1.06
    strips(part,'Outer wall','petrol',lambda p: Vector((0,-1,0)),flat([edge(p) for p in tight],END),flat(tight,END))
    lip=[Vector((p.x,p.y-BACK-.011,p.z)) for p in on(tight,0)]
    seat=[Vector((p.x,p.y-BACK-.011,p.z)) for p in on(wide,0)]
    strips(part,'Door jamb','graphite',inward,flat(tight,END),lip,lower='edge')
    strips(part,'Door stop','liner',lambda p: Vector((0,1,0)),lip,seat)
    strips(part,'Door jamb','graphite',inward,seat,on(wide,.002),lower='edge')
    # Bulb seal on the stop, just clear of the shut leaf.
    def bulb(inset,rise):
        ring=outline(HALF-inset,SILL+inset*.45,HEAD-inset,.24-inset,.065-inset)
        return [Vector((p.x,p.y-BACK-.011+rise,p.z)) for p in on(ring,0)]
    strips(part,'Door seal','rubber',lambda p: Vector((0,1,0)),bulb(.013,0),bulb(.016,.009),bulb(.022,.009),bulb(.025,0))

    # A flush doubler round the opening. It thins out over the ladder slot.
    def doubler(d,off):
        n=len(wide);ring=[]
        for i,(x,z) in enumerate(wide):
            tx,tz=wide[(i+1)%n][0]-wide[i-1][0],wide[(i+1)%n][1]-wide[i-1][1]
            k=(tx*tx+tz*tz)**.5
            out=Vector((tz/k,-tx/k))
            grow=d*(1-.85*max(0,-out.y)**2)
            ring.append(skin(x+out.x*grow,z+out.y*grow,off))
        return ring
    away=lambda p: Vector((0,1,0))
    strips(part,'Door doubler','liner',inward,doubler(0,-.004),doubler(0,.022))
    strips(part,'Door doubler','liner',away,doubler(0,.022),doubler(.003,.025))
    strips(part,'Door doubler','liner',away,doubler(.003,.025),doubler(.041,.025))
    strips(part,'Door doubler','liner',away,doubler(.041,.025),doubler(.045,.021))
    strips(part,'Door doubler','liner',lambda p: -inward(p),doubler(.045,.021),doubler(.045,-.004))
    under,over=doubler(.022,.024),doubler(.022,.028)
    for i in (5,14,18,27,36,42,48,54,90,96,102,108):
        part.rod('Doubler studs','graphite',under[i],over[i],.008,6)

    for z in RAILS:
        part.box('Carrier housing','liner',-.531,-.462,END+.004,skin(0,z).y-BACK-.202,D+z-.030,D+z+.030,.006)

    # The slot of the ladder below the sill. Its lid drops into a pocket behind the skin.
    mouth=outline(half,low,high,.02,.02)
    middle=(low+high)/2
    into=lambda p: Vector((-p.x*.2,0,D+middle-p.z))
    deep=flat(mouth,3.45)
    strips(part,'Guide slot','graphite',into,deep,[Vector((p.x,p.y-.112,p.z)) for p in on(mouth,0)])
    strips(part,'Guide slot','rubber',lambda p: Vector((0,1,0)),deep,[Vector((0,3.45,D+middle))]*len(deep))
    around=outline(half+.03,low-.24,high+.006,.02,.02)
    def sunk(ring,d): return [Vector((p.x,p.y-d,p.z)) for p in on(ring,0)]
    strips(part,'Lid pocket','rubber',lambda p: Vector((-p.x*.4,0,D+low-.12-p.z)),sunk(around,.003),sunk(around,.115))
    strips(part,'Lid pocket','rubber',away,sunk(mouth,.112),sunk(around,.115))
    part.link()
    return part.parent


def leaf(col,mats):
    """One leaf of hull plate. It comes out of the jamb and glides forward."""
    part=source.Parts(col,mats,'Side door',(0,4.2,D+1))
    ring=outline(HALF-GAP,SILL+GAP,HEAD-GAP,.23,.06)
    def deep(ring,off,back=0): return [skin(x,z,off)-Vector((0,back,0)) for x,z in ring]
    away=lambda p: -inward(p)
    strips(part,'Leaf rim','rubber',away,deep(ring,.0115),deep(ring,-.018))
    strips(part,'Leaf rim','liner',away,deep(ring,-.018),deep(ring,0,BACK))
    # The back in rows, so that it follows the curve.
    n=40;low,high=SILL+GAP+.0004,HEAD-GAP-.0004;points=[];faces=[]
    for i in range(n+1):
        z=low+(high-low)*(.5-.5*cos(pi*i/n))
        xs=[ax+(bx-ax)*(z-az)/(bz-az) for (ax,az),(bx,bz) in zip(ring,ring[1:]+ring[:1]) if az!=bz and min(az,bz)<=z<=max(az,bz)]
        for k in range(7):
            points.append(skin(min(xs)+(max(xs)-min(xs))*k/6,z)-Vector((0,BACK,0)))
    for i in range(n):
        for k in range(6):
            a=i*7+k
            faces.append((a,a+7,a+8,a+1))
    p,q,r=(points[i] for i in faces[60][:3])
    if (q-p).cross(r-p).y>0: faces=[f[::-1] for f in faces]
    part.add(('Leaf lining','liner',0),points,faces,len(faces))
    # A pressed bead stiffens the lining. The carriers run on the rails.
    def bead(inset): return outline(HALF-inset,SILL+inset,HEAD-inset,.24-inset,.24-inset)
    strips(part,'Leaf bead','liner',lambda p: Vector((0,-1,0)),deep(bead(.090),0,BACK),deep(bead(.099),0,BACK+.004),
           deep(bead(.126),0,BACK+.004),deep(bead(.135),0,BACK))
    for z in RAILS:
        y=skin(0,z).y-BACK
        for k in (-.022,.022):
            part.box('Leaf rail','edge',-.52,.52,y-.010,y+.012,D+z+k-.004,D+z+k+.004,.001)
    part.link()

    # Beam and carrier. The beam runs half as far and always bridges both.
    beam=source.Parts(col,mats,'Side door beam',(0,4.2,D+1))
    carrier=source.Parts(col,mats,'Side door carrier',(0,4.2,D+1))
    for z in RAILS:
        y=skin(0,z).y-BACK-.012
        beam.box('Door beam','rail',-.52,.14,y-.034,y,D+z-.016,D+z+.016,.003)
        for x in (-.47,-.33,-.19):
            beam.rod('Beam rollers','graphite',(x,y-.004,D+z),(x,y+.004,D+z),.015,16)
        carrier.box('Door carrier','graphite',-.525,-.460,y-.075,y-.035,D+z-.034,D+z+.034,.004)
        # A lip above the upper beam and below the lower one. Between them the tie runs through.
        k=.027 if z==RAILS[1] else -.027
        carrier.box('Door carrier','graphite',-.525,-.460,y-.040,y-.002,D+z+k-.008,D+z+k+.008,.002)
        carrier.rod('Carrier ram','rail',(-.492,y-.28,D+z),(-.492,y-.07,D+z),.013,16)
    # One body each: a tie between the upper and the lower one, hidden behind the leaf.
    low,high=((skin(0,z).y-BACK-.012,D+z) for z in RAILS)
    def tie(on,mat,a,b,outer,inner):
        on.prism('Tie',mat,[(low[0]-outer,low[1]),(high[0]-outer,high[1]),(high[0]-inner,high[1]),(low[0]-inner,low[1])],a,b,axis=0,bevel=.002)
    tie(beam,'rail',-.44,-.40,.002,.020)
    tie(carrier,'graphite',-.525,-.500,.050,.074)
    beam.link()
    carrier.link()

    lid=source.Parts(col,mats,'Ladder lid',(0,4.03,D-.10))
    half,low,high=SLOT
    flange=outline(half+.014,low-.014,high+.004,.02,.02)
    def back(off): return [skin(x,z)-Vector((0,off,0)) for x,z in flange]
    plug=outline(half-.005,low+.005,high-.005,.015,.015)
    face=lambda p: Vector((0,1,0))
    strips(lid,'Lid flange','rubber',face,back(.004),deep(plug,0,.004))
    strips(lid,'Lid flange','rubber',lambda p: Vector((p.x,0,p.z-D+.105)),deep(plug,0,.004),deep(plug,.005))
    strips(lid,'Lid flange','liner',lambda p: Vector((p.x,0,p.z-D+.105)),back(.004),back(.024))
    middle=[Vector((0,skin(0,(low+high)/2).y-.024,D+(low+high)/2))]*len(flange)
    strips(lid,'Lid flange','liner',lambda p: Vector((0,-1,0)),back(.024),middle)
    lid.link()


def prepare():
    col=bpy.data.collections['Boarding']
    mats={k:bpy.data.materials['Entry  /  '+v] for k,v in dict(
         pearl='Pearlescent ceramic',petrol='Enamel',liner='Titanium lining',edge='Nickel edge guard',
         rail='Brushed rail',graphite='Anodized frame',grip='Carborundum tread',rubber='Weather seal',
         brass='Bronze bearing',lamp='Diffused tread marker').items()}
    mats['glass']=bpy.data.materials['Kestrel  /  Low iron privacy screen']
    mats['flood']=bpy.data.materials['Entry  /  Vestibule lens']
    # Kept of the design: the inner sill and what stands along the walls of the porch.
    kept={'Inner sill','Draught breaks','Light jamb','Jamb insert','Vertical diffuser','Cover fixings',
          'Assist lugs','Assist necks','Door grip','Grip ferrules'}
    for ob in [*col.objects,*bpy.data.collections['Entry roof'].objects]:
        if ob.type=='MESH' and ob.name.removeprefix('Entry  /  ').split('.')[0] not in kept:
            bpy.data.objects.remove(ob,do_unlink=True)
    # The jamb ends bear directly on the floor beams.
    for ob in col.objects:
        if ob.name=='Entry  /  Light jamb':
            for v in ob.data.vertices:
                if v.co.z<.01:
                    v.co.z-=.065
                    v.co.x*=1.018
        if ob.name=='Entry  /  Inner sill':
            for v in ob.data.vertices:
                if v.co.z<-.02:
                    v.co.z-=.026
    doors(col,mats)
    # What stays hangs on the new walls.
    hall=porch(col,mats)
    bpy.context.view_layer.update()
    for ob in col.objects:
        if ob.type=='MESH' and ob.parent and ob.parent.name=='Entry  /  pressure threshold':
            place=ob.matrix_world.copy()
            ob.parent=hall
            ob.matrix_world=place
    leaf(col,mats)
