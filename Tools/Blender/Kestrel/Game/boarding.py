"""Articulate the photographed Kestrel entry. Runs in a temporary export scene."""
from math import cos, hypot, pi, sin

import bpy
import boarding as source


# Coordinates as in Source/boarding.py, measured from centre of the hatch.
D=source.DECK
L=source.LANDING
run=source.RUN
rise=source.RISE
step=hypot(run,rise)
cosine=run/step
sine=rise/step
split=6*step+.031


def at(s,n):
    return L+s*cosine+n*sine, D-s*sine+n*cosine


def along(y,z):
    return (y-L)*cosine-(z-D)*sine


def clip(profile,near):
    # A clearance cut across both stringers, their enamel inlay and the shield.
    out=[]
    for i,q in enumerate(profile):
        p=profile[i-1]
        a=along(*p)-split
        b=along(*q)-split
        if not near:a,b=-a,-b
        if (a<-.002)!=(b<-.002):
            t=(-.002-a)/(b-a)
            out.append(tuple(x+(y-x)*t for x,y in zip(p,q)))
        if b<-.002:out.append(q)
    return out


def staircase(col,mats):
    inner=source.Parts(col,mats,'Inner flight',source.PIN)
    outer=source.Parts(col,mats,'Outer flight',(0,*at(split,-.385)))
    rails={}
    for side,name in ((1,'aft'),(-1,'fore')):
        for near,flight in ((True,'Inner'),(False,'Outer')):
            rails[near,side]=source.Parts(col,mats,flight+' '+name+' rail',(side*.856,*at(0,.047)))

    class Stair(source.Parts):
        def __init__(self):
            pass

        def add(self,key,points,faces,smooth=0):
            # Rotary trunnions replace struts, which would cross the folding flight.
            name=key[0]
            if name in ('Upper anchor','Lower anchor','Lift lug','Lift pin','Ram pin head',
                        'Strut cylinder','Gland','Polished ram'):
                return
            if name in ('Rail boots','Rail collars','Weather cuffs','Socket pin','Pivot cap','Rail key'):
                # Move both top posts just clear of the sill when collapsed.
                if points[0][1]<5:
                    points=[(x,y+.29,z-.29*rise/run) for x,y,z in points]
            near=sum(along(y,z) for _,y,z in points)/len(points)<split
            if name in ('Lamp holder','Return guard','Progress lights','Lens clamps','Retainers','Rolled nose'):
                near=points[0][1] < L+6.5*run
            body=inner if near else outer
            if name in ('Rail collars','Weather cuffs'):
                body=rails[near,1 if points[0][0]>0 else -1]
            body.add(key,points,faces,smooth)

        def prism(self,name,mat,xy,lo,hi,axis=2,bevel=0):
            if name in ('Rear shield','Box stringers','Stringer enamel','Spine reveal'):
                for target in (inner,outer):
                    target.prism(name,mat,clip(xy,target==inner),lo,hi,axis,bevel)
            else:super().prism(name,mat,xy,lo,hi,axis,bevel)

        def bent_rail(self,name,mat,x,profile,r,bend):
            side=1 if x>0 else -1
            for near in (True,False):
                # A slip joint divides the continuous rail directly over the pin.
                y=4.332 if near else 6.779
                z=D-(y-L)*rise/run
                nodes=[(y,z+.021),(y,z+.922),at(split+(-.002 if near else .002),.922*cosine)]
                rail=rails[near,side]
                rail.bent_rail(name,mat,x,nodes,r,bend)
                p=at(split+(-.04 if near else .04),.922*cosine)
                rail.rod('Grip ferrule','liner',(x,*p),(x,*nodes[-1]),.025,32,.001)

    source.stair(Stair())
    for side in (-1,1):
        # Each half carries a trunnion on its own cheek. The common pin is
        # below the rear shield, so neither stair tread cuts through its mate.
        y,z=at(split,-.385)
        for flight,direction,a,b in ((inner,-1,.819,.858),(outer,1,.86,.899)):
            web=[at(split+s*direction,h) for s,h in ((.179,-.105),(.045,-.12),
                                                     (.008,-.348),(.024,-.419),(.168,-.287))]
            flight.prism('Fold lug','liner',web,*sorted((side*a,side*b)),axis=0,bevel=.008)
        for label,finish,a,b,r in (
                ('Fold bearing','graphite',.804,.921,.049),('Axle','edge',.794,.931,.042),
                ('Axle cap','brass',.931,.941,.030),('Axle key','rubber',.941,.942,.014)):
            inner.rod(label,finish,(a*side,y,z),(b*side,y,z),r,6 if label=='Axle key' else 40,.0015)
    # The stair turns on a through-shaft. Close the gap below the nosing
    # with its cylindrical bearing instead of extending the moving tread.
    _,y,z = source.PIN
    inner.rod('Root shaft','liner',(-.79,y,z),(.79,y,z),.128,64,.002)
    inner.box('Apron','liner',-.745,.745,3.759,L,2.152,2.229,.005)
    for body in (inner,outer,*rails.values()):
        body.link()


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
    frame.box('Sill backing','graphite',-1.247,1.247,2.523,4.343,1.024,1.132,.008)
    frame.box('Inboard jamb','graphite',-1.18,-.94,2.632,2.738,1.107,4.357,.006)
    frame.box('Aft sill','graphite',.93,1.215,2.632,2.738,1.107,2.239,.006)
    # The boot drawers occupy the forward pocket. The full panel travels aft.
    leaf=source.Parts(col,mats,'Aft leaf',(0,2.6815,3.266))
    stile=source.Parts(col,mats,'Fore leaf',(0,2.6815,3.266))
    for sign in (1,-1):
        def span(a,b):
            return sorted((sign*a,sign*b))
        outline=[(sign*x,y) for x,y in ((1.20,2.724),(1.20,4.35),(1.087,4.35),
                 (1.024,4.196),(.963,3.61),(.957,2.724))]
        frame.prism('Splayed reveal','petrol',outline,1.03,4.44,bevel=.015)
        frame.box('Inner reveal','petrol',*span(.957,1.20),2.60,2.639,1.03,4.44,.006)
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


def sill(col,mats):
    pan=source.Parts(col,mats,'Sill recess')
    pan.prism('Stowed well','graphite',[(3.625,1.185),(4.308,1.185),(4.308,1.314),
              (3.625,1.838)],-.961,.961,axis=0,bevel=.014)
    pan.box('Landing bed','liner',-1.085,1.085,2.768,3.623,2.202,2.228,.004)
    pan.box('Landing grip','grip',-.75,.75,2.907,3.657,2.228,2.25,.005)
    pan.box('Threshold nosing','edge',-.75,.75,3.657,3.685,2.22,2.25,.005)
    pan.box('Threshold guide','lamp',-.72,.72,3.685,3.689,2.23,2.239,.001)
    for sign in (-1,1):
        a,b=sorted((sign*.75,sign*.948))
        # Straight wipers run along the flared reveals outside the rail
        # and hub envelopes. Their lower ends bear against the well.
        span=lambda lo,hi: sorted((sign*lo,sign*hi))
        pan.box('Side wiper','rubber',*span(.951,1.078),3.888,4.49,1.141,1.984,.004)
        pan.box('Bearing return','rubber',*span(.963,1.078),3.61,3.914,1.141,2.052,.004)
        pan.box('Side tread','graphite',a,b,2.906,3.623,2.228,2.247,.005)
        for k in range(11):
            a,b=sorted((sign*.869,sign*.931))
            pan.box('Scuppers','rubber',a,b,3.02+.052*k,3.038+.052*k,2.247,2.249,.0008)
    _,y,z=source.PIN
    arc=[(y-.130*cos(t*pi/60),z+.130*sin(t*pi/60)) for t in range(-6,21)]
    pan.prism('Sill bearing','rubber',[(3.59,2.064),*arc,(3.617,2.227)],-.754,.754,axis=0)
    pan.box('Landing rib','graphite',-.753,.753,3.596,3.6265,1.692,2.209,.001)
    pan.link()


def approach_lights(case):
    # Move the complete fixtures off the swept hull (aft slider) and
    # forward shoulder (freighter brace). These are the original mounting
    # planes in the source .blend. Both new pads share the same flat skin.
    from mathutils import Matrix
    for side,num,centre,axes in (
            (-1,'006',(1.9748956,-4.299962,4.0628467),
             ((.976506,-.101594,.190038),(.116441,.990823,-.068637),(-.181321,.089152,.979375))),
            (1,'007',(5.6804237,-4.4705663,3.9357612),
             ((.887595,-.406810,-.216059),(.412022,.910897,-.022467),(.205947,-.069080,.976122)))):
        pad=Matrix.Translation(source.point((side*1.318,4.663,3.64)))
        rotation=Matrix(axes).to_4x4()
        move=pad @ rotation @ Matrix.Translation(tuple(-n for n in centre))
        for part in ('Marker bed','Optical well','Refractor','Marker bed • seal','Optical well • seal'):
            light=bpy.data.objects[part+'.'+num]
            fitted=move @ light.matrix_world
            light.parent=case
            light.matrix_basis=case.matrix_basis.inverted() @ fitted


def shutter(col,mats):
    # Each half has two telescoping armoured skins. The aft rail follows
    # the hull flare. Neither skin needs an outward stroke to clear it.
    frame=source.Parts(col,mats,'Shutter case')
    approach_lights(frame.parent)
    # The two tracks continue across the bottom of the pocket, below the
    # lowest point swept by the inverted stair. The shutter runners bear on
    # them all the way to the centre seam.
    frame.box('Keel rail','belly',-1.27,1.27,4.324,4.595,1.003,1.029,.006)
    frame.box('Keel rail','graphite',-1.57,1.57,4.411,4.595,1.021,1.040,.002)

    frame.box('Crown rail','graphite',-1.083,1.083,4.391,4.621,4.302,4.342,.006)
    # The crown follows the shell curved deck and thins into the side
    # caps. Keep its underside above the vertical flight and runners.
    crown=[(4.290,4.342),(4.618,4.342),(4.618,4.446),(4.411,4.477),(4.290,4.482)]
    frame.prism('Crown return','shell',crown,-1.158,1.158,axis=0,bevel=.008)
    for sign,label in ((1,'Aft'),(-1,'Fore')):
        def patch(part,name,material,points,d,t,r=.002):
            part.prism(name,material,[(z,sign*x) for x,z in points],d,d+t,axis=1,bevel=r)

        def shell(name,material,points,d,t,r=.002):
            patch(frame,name,material,points,d,t,r)

        points=[(sign*x,y,z) for x,profile in (
                (1.158,crown),(1.590,[(4.290,4.342),(4.618,4.342),(4.618,4.371),
                                      (4.411,4.427),(4.290,4.475)])) for y,z in profile]
        faces=[(i,(i+1)%5,(i+1)%5+5,i+5) for i in range(5)]
        faces.extend((tuple(reversed(range(5))),tuple(range(5,10))))
        if sign<0: faces=[tuple(reversed(f)) for f in faces]
        frame.add(('Crown shoulder','shell',.006),points,faces)

        # The inverted flight sweeps the two lower corners. Carry their
        # armour on the outer sliders rather than narrowing the stairwell.
        shell('Pressure rim','rubber',[(.001,4.345),(.679,4.345),(.989,4.035),
              (.989,1.534),(1.550,1.785),(1.550,3.878),(1.005,4.428),
              (.001,4.428)],4.605,.013,.004)
        shell('Crown chine','shell',[(.001,4.378),(.683,4.378),(1.026,4.035),
              (1.026,3.165),(1.590,3.165),(1.590,4.371),
              (1.158,4.45),(.001,4.45)],4.618,.041,.012)
        shell('Chine return','belly',[(1.026,1.023),(1.590,1.023),
              (1.590,3.165),(1.026,3.165)],4.618,.041,.012)
        frame.box('Heel roller bed','belly',*sorted((sign*1.026,sign*1.59)),
                  4.325,4.659,1.010,1.028,.006)
        shell('Crown bead','liner',[(.001,4.345),(.679,4.345),(.989,4.035),
              (.989,1.535),(1.012,1.550),(1.012,4.044),(.689,4.368),
              (.001,4.368)],4.618,.016,.005)
        shell('Entry spine','graphite',[(1.066,1.137),(1.186,1.137),(1.186,4.318),
              (1.066,4.318)],4.383,.139,.012)
        shell('Rail seal','rubber',[(1.084,1.151),(1.160,1.151),(1.160,4.302),
              (1.084,4.302)],4.522,.01,.003)
        # Return the jamb to the cast reveal. The motion envelope of the
        # retracted telescopic leaf starts at 4.540 m.
        side=lambda lo,hi:sorted((sign*lo,sign*hi))
        frame.box('Jamb return','graphite',*side(1.027,1.10),4.372,4.536,1.033,4.307,.004)
        frame.box('Pocket wiper','rubber',*side(1.027,1.053),4.536,4.53998,1.041,4.307)
        frame.box('Lower jamb seal','rubber',*side(1.026,1.063),4.605,4.626,1.021,1.633)
        frame.box('Pocket sole','belly',*side(1.13,1.601),4.199,4.437,1.034,1.227,.01)
        frame.box('Cassette web','graphite',*side(1.19,1.59),4.334,4.515,1.081,4.348,.007)
        # Close the outboard end of the rail beyond both fully retracted
        # panels. Otherwise the slot opens down the length of the pocket.
        frame.box('Pocket stop','rubber',*side(1.579,1.601),4.483,4.628,1.019,4.321,.004)
        frame.box('Approach light base','graphite',*side(1.165,1.471),4.650,4.668,3.61,3.67,.006)
        # A hard return behind the pocket must clear all four skins to
        # x=1.576. The fore and aft livery have different heights where
        # they wrap onto the hull. Carry each stripe through the bevels.
        fore=sign<0
        outer=1.914 if fore else 1.871
        outline=[(1.586,4.609),(1.586,4.250),(outer,4.250),
                 (outer-.005,4.342 if fore else 4.56),
                 (1.679,4.631),(1.611,4.654),(1.589,4.658)]
        def fillet(mat,low,high):
            n=len(outline)
            points=[(sign*x,y,z) for h in (low,high)
                    for (x,y),z in zip(outline,h)]
            faces=[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
            faces.extend((tuple(reversed(range(n))),tuple(range(n,n*2))))
            if sign<0: faces=[tuple(reversed(f)) for f in faces]
            frame.add(('Pocket return',mat,.003),points,faces)

        low=[1.044,1.047,1.329,1.361,1.138,1.057,1.052]
        high=[4.371,4.475,4.268,4.266,4.345,4.362,4.371]
        if fore:
            edge=[1.663,1.705,1.887,1.877,1.707,1.666,1.663]
            rim =[1.905,1.960,2.167,2.153,1.965,1.908,1.905]
        else:
            edge=[1.547,1.544,1.648,1.646,1.575,1.550,1.547]
            rim =[1.717,1.712,1.813,1.811,1.745,1.720,1.717]
        fillet('belly',low,edge)
        fillet('stripe',edge,rim)
        fillet('belly',rim,[3.165]*7)
        fillet('shell',[3.165]*7,high)
        # Lay the same sweep across both parked panels and the fixed
        # coaming. The final turn meets the painted return at the bevel.
        def sweep(a,b):
            top,bottom=[],[]
            for j in range(17):
                x=a+(b-a)*j/16
                if x<1.225:
                    t=.5+.5*cos(pi*x/1.225)
                    lo,hi=1.470+.402*t,1.746+.526*t
                else:
                    t=((x-1.225)/.365)**2
                    lo=1.470+(edge[-1]-1.470)*t
                    hi=1.746+(rim[-1]-1.746)*t
                bottom.append((x,lo))
                top.append((x,hi))
            return bottom+top[::-1]
        shell('Sweep return','stripe',sweep(1.026,1.590),4.659,.003,.001)

        for i in range(2):
            inner=i==0
            d=4.540 if inner else 4.576
            leaf=source.Parts(col,mats,f'Wind shutter {label} {i}',(0,d,D))
            def skin(name,material,profile,v=0,t=.006,bevel=.0018):
                patch(leaf,name,material,profile,d+v,t,bevel)
            l,r=(.001,.584) if inner else (.462,1.05)
            skin('Honeycomb','graphite',[(l,1.129),(r,1.129),(r,4.294),(l,4.294)],0,.012,.003)
            leaf.box('Lower wiper','graphite',*side(l,r),d+.001,d+.011,1.041,1.132)
            for z in (1.029,4.281):
                leaf.box('Runner','liner',*side(l,r),d+.001,d+.011,z,z+.027,.001)
            if inner:
                # Weatherstrips follow the moving skins, with a running
                # clearance at the meeting edge and sliding lap.
                leaf.box('Centre gasket','rubber',*side(.00002,.008),d+.002,d+.01,1.04002,4.301)
                leaf.box('Sliding gasket','rubber',*side(.555,.565),d+.006,4.57598,1.041,4.301)
                skin('Crown','shell',[(.015,3.164),(.584,3.164),(.584,4.294),
                      (.195,4.294),(.015,4.114)],.012,.014,.005)
                skin('Pressing','belly',[(.015,2.638),(.278,2.375),(.584,2.375),
                      (.584,3.164),(.015,3.164)],.012,.014,.005)
                skin('Skid','belly',[(.015,1.129),(.584,1.129),(.584,2.361),
                      (.272,2.361),(.015,2.618)],.012,.014,.005)
                skin('Sweep','stripe',sweep(.015,.584),.026,.003,.001)
                skin('Centre edge','liner',[(.003,1.174),(.015,1.174),(.015,4.104),
                      (.003,4.116)],.012,.019)
            else:
                leaf.box('Jamb gasket','rubber',*side(1.030,1.049),d+.006,4.60498,1.043,4.298)
                skin('Crown','shell',[(.467,3.164),(.867,3.164),(1.05,3.347),
                      (1.05,4.290),(.467,4.290),(.467,4.063),(.507,4.023),
                      (.507,3.823),(.467,3.783)],.012,.009,.003)
                skin('Pressing','belly',[(.468,2.374),(.737,2.374),(1.05,2.061),
                      (1.05,3.332),(.882,3.155),(.468,3.155)],.012,.009,.003)
                skin('Skid','belly',[(.468,1.129),(.487,1.129),(1.05,1.692),
                      (1.05,2.041),(.73,2.361),(.468,2.361)],.012,.009,.003)
                skin('Shoe','belly',[(.501,1.129),(1.05,1.129),
                      (1.05,1.678)],.012,.009,.003)
                skin('Sweep','stripe',sweep(.468,1.05),.021,.003,.001)
                skin('Shear rib','liner',[(.466,2.385),(.482,2.401),(.482,3.519),
                      (.466,3.535)],.021,.004)
            leaf.link()
    frame.link()


def prepare():
    col=bpy.data.collections['Boarding']
    mats={k:bpy.data.materials['Entry  /  '+v] for k,v in dict(
         pearl='Pearlescent ceramic',petrol='Enamel',liner='Titanium lining',edge='Nickel edge guard',
         rail='Brushed rail',graphite='Anodized frame',grip='Carborundum tread',rubber='Weather seal',
         brass='Bronze bearing',lamp='Diffused tread marker').items()}
    for key,name in [('stripe','deep ocean enamel'),('shell','opaline titanium'),('belly','ablation shield')]:
        mats[key]=bpy.data.materials['K / '+name]
    mats['glass']=bpy.data.materials['Kestrel  /  Low iron privacy screen']
    mats['flood']=bpy.data.materials['Entry  /  Vestibule lens']
    replaced={'Seating flange','Seal lip','Stowed stair well','Landing bed','Landing grip','Threshold nosing','Threshold guide','Side tread','Scuppers',
              'Pocket return','Door stile','Bulb seal','Pressure collar','Guide fillet','Door reveal'}
    for ob in list(col.objects):
        if ob.parent and (ob.parent.name.endswith('boarding stair pivot') or
                          ob.name.removeprefix('Entry  /  ') in replaced):
            bpy.data.objects.remove(ob,do_unlink=True)
    # The jamb ends bear directly on the shoulder fairings. Carry the
    # inner sill down onto the cassette beneath the folding stair.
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
    staircase(col,mats)
    doors(col,mats)
    sill(col,mats)
    shutter(col,mats)
