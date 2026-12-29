"""Articulate the photographed Kestrel entry. Runs in a temporary export scene."""

import bpy
import boarding as source


# Coordinates as in Source/boarding.py, measured from centre of the hatch.
D=source.DECK
# The hull closes the entry below the deck. Its outer face is level with the
# covers beside it. The ladder leaves through a slot in the sill, the wind
# shutters run in a track across it.
FACE=4.659
SLOT,THROAT=.275,2.095
TRACK=2.247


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
    # Fixed landing behind the wind cover. Leave a slot under the nosing
    # for the guides that carry the ladder out through the hull.
    pan.box('Landing case','graphite',-.949,.949,3.61,4.41,1.026,2.086,.012)
    pan.box('Guide slot','rubber',-.265,.265,4.39,4.407,2.085,2.204,.003)
    pan.box('Landing bed','liner',-1.085,1.085,2.768,4.408,2.202,2.228,.004)
    pan.box('Landing grip','grip',-.75,.75,2.907,4.392,2.228,2.25,.005)
    pan.box('Threshold nosing','edge',-.75,.75,4.392,4.420,2.22,2.25,.005)
    for sign in (-1,1):
        a,b=sorted((sign*.75,sign*.948))
        span=lambda lo,hi: sorted((sign*lo,sign*hi))
        pan.box('Side tread','graphite',a,b,2.906,4.408,2.228,2.247,.005)
        for k in range(11):
            a,b=sorted((sign*.869,sign*.931))
            pan.box('Scuppers','rubber',a,b,3.02+.052*k,3.038+.052*k,2.247,2.249,.0008)
        pan.box('Guide cheek','liner',*span(.265,.948),3.615,4.407,2.084,2.204,.004)
        pan.box('Grip socket','graphite',*span(.91,.955),4.33,4.42,2.247,3.104,.004)
    pan.link()


def apron(col,mats):
    """Hull plates under the sill, where the ship is closed for good."""
    part=source.Parts(col,mats,'Entry apron')
    def notched(w,b,t):
        return [(-w,b),(w,b),(w,t),(SLOT,t),(SLOT,THROAT),(-SLOT,THROAT),(-SLOT,t),(-w,t)]
    def slab(name,mat,points,lo,hi,r=0):
        part.prism(name,mat,[(z,x) for x,z in points],lo,hi,axis=1,bevel=r)

    # The sill beam carries the porch across the opening. It also closes the
    # bottom of the joint round the skin, which ends 12 mm short of the case.
    slab('Sill beam','graphite',notched(1.03,1.012,2.2445),4.405,4.650)
    slab('Apron skin','belly',notched(1.014,1.012,2.2445),4.645,FACE,.003)
    for a,b in ((4.419,4.535),(4.605,FACE)):
        part.box('Sill plate','edge',-1.026,1.026,a,b,2.2445,D,.0015)
    part.box('Shutter track','graphite',-1.578,1.578,4.533,4.607,2.2445,TRACK)
    slab('Stripe','stripe',[(-1.014,1.470),(1.014,1.470),(1.014,1.746),(-1.014,1.746)],FACE,FACE+.003,.001)
    slab('Slot rim','liner',[(-.303,2.187),(-.303,THROAT-.028),(.303,THROAT-.028),(.303,2.187),
         (SLOT,2.187),(SLOT,THROAT),(-SLOT,THROAT),(-SLOT,2.187)],FACE-.003,FACE+.008,.002)
    for sign in (-1,1):
        part.box('Track bed','graphite',*sorted((sign*1.03,sign*1.578)),4.533,4.607,2.20,2.2445)
        # Bolted covers like those over the shutter pockets, clear of the stripe.
        for lo,hi,near in ((1.085,1.430,.020),(1.800,2.135,.345)):
            l,r,c=near,.972,.045
            slab('Apron cover','belly',[(sign*x,z) for x,z in ((l+c,lo),(r-c,lo),(r,lo+c),(r,hi-c),
                 (r-c,hi),(l+c,hi),(l,hi-c),(l,lo+c))],FACE-.003,FACE+.011,.004)
            for x in (l+.050,r-.050):
                for z in (lo+.050,hi-.050):
                    part.rod('Cover screws','graphite',(sign*x,FACE+.010,z),(sign*x,FACE+.013,z),.011,12)
    part.link()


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
    # The shutter runners bear on the tracks all the way to the centre seam.
    frame.box('Keel rail','belly',-1.27,1.27,4.324,4.595,1.003,1.029,.006)
    frame.box('Keel rail','graphite',-1.57,1.57,4.411,4.595,1.021,1.040,.002)

    frame.box('Crown rail','graphite',-1.083,1.083,4.391,4.621,4.302,4.342,.006)
    # The crown follows the shell curved deck and thins into the side
    # caps. Keep its underside above the runners.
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

        # Carry the lower corner armour on the outer sliders.
        shell('Pressure rim','rubber',[(.001,4.345),(.679,4.345),(.989,4.035),
              (.989,2.25),(1.550,2.25),(1.550,3.878),(1.005,4.428),
              (.001,4.428)],4.605,.013,.004)
        shell('Crown chine','shell',[(.001,4.378),(.683,4.378),(1.026,4.035),
              (1.026,3.165),(1.590,3.165),(1.590,4.371),
              (1.158,4.45),(.001,4.45)],4.618,.041,.012)
        shell('Chine return','belly',[(1.026,1.023),(1.590,1.023),
              (1.590,3.165),(1.026,3.165)],4.618,.041,.012)
        frame.box('Heel roller bed','belly',*sorted((sign*1.026,sign*1.59)),
                  4.325,4.659,1.010,1.028,.006)
        shell('Crown bead','liner',[(.001,4.345),(.679,4.345),(.989,4.035),
              (.989,2.25),(1.012,2.25),(1.012,4.044),(.689,4.368),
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
        # The stripe runs level below the door and rises on the fixed
        # coaming. The final turn meets the painted return at the bevel.
        def sweep(a,b):
            top,bottom=[],[]
            for j in range(17):
                x=a+(b-a)*j/16
                if x<1.225:
                    lo,hi=1.470,1.746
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
            skin('Honeycomb','graphite',[(l,2.280),(r,2.280),(r,4.294),(l,4.294)],0,.012,.003)
            leaf.box('Lower wiper','graphite',*side(l,r),d+.001,d+.011,TRACK+.0002,2.283)
            for z in (TRACK,4.281):
                leaf.box('Runner','liner',*side(l,r),d+.001,d+.011,z,z+.027,.001)
            if inner:
                # Weatherstrips follow the moving skins, with a running
                # clearance at the meeting edge and sliding lap.
                leaf.box('Centre gasket','rubber',*side(.00002,.008),d+.002,d+.01,TRACK+.0002,4.301)
                leaf.box('Sliding gasket','rubber',*side(.555,.565),d+.006,4.57598,TRACK+.0002,4.301)
                skin('Crown','shell',[(.015,3.164),(.584,3.164),(.584,4.294),
                      (.195,4.294),(.015,4.114)],.012,.014,.005)
                skin('Pressing','belly',[(.015,2.714),(.189,2.540),(.584,2.540),
                      (.584,3.164),(.015,3.164)],.012,.014,.005)
                skin('Skid','belly',[(.015,2.280),(.584,2.280),(.584,2.526),
                      (.183,2.526),(.015,2.694)],.012,.014,.005)
                skin('Centre edge','liner',[(.003,2.280),(.015,2.280),(.015,4.104),
                      (.003,4.116)],.012,.019)
            else:
                leaf.box('Jamb gasket','rubber',*side(1.030,1.049),d+.006,4.60498,TRACK+.0002,4.298)
                skin('Crown','shell',[(.467,3.164),(.867,3.164),(1.05,3.347),
                      (1.05,4.290),(.467,4.290),(.467,4.063),(.507,4.023),
                      (.507,3.823),(.467,3.783)],.012,.009,.003)
                skin('Pressing','belly',[(.468,2.540),(1.05,2.540),(1.05,3.332),(.882,3.155),(.468,3.155)],.012,.009,.003)
                skin('Skid','belly',[(.468,2.280),(1.05,2.280),(1.05,2.526),
                      (.468,2.526)],.012,.009,.003)
                skin('Shear rib','liner',[(.466,2.545),(.482,2.561),(.482,3.519),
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
    # inner sill down onto the landing case.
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
    sill(col,mats)
    apron(col,mats)
    shutter(col,mats)
