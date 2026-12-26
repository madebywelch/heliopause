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
    inner.box('Apron','liner',-.745,.745,3.759,L,2.152,2.229,.005)
    for body in (inner,outer,*rails.values()):
        body.link()


def doors(col,mats):
    frame=source.Parts(col,mats,'Pressure tracks',(0,2.60,D))
    # Split the pressure collar in depth so leafs never pass through a solid jamb.
    for lo,hi in ((2.578,2.639),(2.724,2.738)):
        frame.portal('Pocket frame','graphite',1.043,2.106,4.435,.273,.146,lo,hi,.004)
        frame.portal('Guide bead','liner',.897,2.254,4.289,.127,.012,max(lo,2.606),hi,.002)
    # Stow the entire leaf aft of the passage. The forward bay contains
    # the cabin's boot drawers. There is no pocket on that side of the hull.
    leaf=source.Parts(col,mats,'Aft leaf',(0,2.6815,3.266))
    stile=source.Parts(col,mats,'Fore leaf',(0,2.6815,3.266))
    for sign in (1,-1):
        def span(a,b):
            return sorted((sign*a,sign*b))
        outline=[(sign*x,y) for x,y in ((1.20,2.724),(1.20,4.35),(1.087,4.35),
                 (1.024,4.196),(.963,3.61),(.957,2.724))]
        frame.prism('Splayed reveal','petrol',outline,1.03,4.44,bevel=.015)
        frame.box('Inner reveal','petrol',*span(.957,1.20),2.60,2.639,1.03,4.44,.006)
        # Double wipers cover the slot on both sides when the leaf is parked.
        for a,b in ((2.639,2.6455),(2.7175,2.724)):
            frame.box('Blade wiper','rubber',*span(.824,.914),a,b,2.254,4.286,.003)

        if sign<0:
            frame.box('Strike plate','liner',*span(.846,.953),2.640,2.723,2.254,4.286,.004)
            frame.box('Compression seal','rubber',*span(.837,.846),2.650,2.713,2.254,4.286,.002)
        else:
            frame.box('Pocket lining','rubber',*span(.953,2.608),2.638,2.64,2.261,4.275,.0005)
    stile.box('Pressure edge','rubber',-.837,-.823,2.651,2.712,2.252,4.295,.004)
    stile.box('Stile','liner',-.823,-.745,2.646,2.717,2.252,4.295,.008)
    leaf.box('Pressure web','graphite',-.745,.942,2.676,2.687,2.252,4.295,.002)
    leaf.box('Bottom sweep','rubber',-.745,.942,2.655,2.708,2.252,2.263,.002)
    frame.box('Sill seal','rubber',-.837,.91,2.65,2.713,2.249,2.252,.001)
    for face in (-1,1):
        def depth(a,b):
            return sorted((2.6815+face*a,2.6815+face*b))
        def panel(name,mat,u,v,low,high,r,a,b,edge=.002):
            profile=source.rounded(u,v,low,high,r)
            leaf.prism(name,mat,[(z,x) for x,z in profile],*depth(a,b),axis=1,bevel=edge)
        if face>0:
            # Fit the outboard relief inside the sliding pressure pocket. The
            # outer wiper starts at 36 mm, the lock bosses stop at 32 mm.
            def plate(name,mat,half,bottom,top,chamfer,a,b):
                points=[(-half+chamfer,bottom),(half-chamfer,bottom),(half,bottom+chamfer),
                        (half,top-chamfer),(half-chamfer,top),(-half+chamfer,top),
                        (-half,top-chamfer),(-half,bottom+chamfer)]
                leaf.prism(name,mat,[(z,x+.038) for x,z in points],*depth(a,b),axis=1,bevel=.002)
            plate('Pressure gasket','rubber',.773,2.27,4.282,.242,.0055,.012)
            plate('Armour flange','edge',.728,2.308,4.244,.226,.012,.016)
            plate('Armour plate','petrol',.704,2.333,4.219,.217,.016,.020)
            plate('Service panel','graphite',.57,2.473,4.079,.19,.020,.022)
            def disc(name,mat,x,z,r,a,b,n=32):
                lo,hi=depth(a,b)
                leaf.rod(name,mat,(x,lo,z),(x,hi,z),r,n,.0006)
            for mat,r,a,b,n in [('rubber',.476,.022,.024,12),('liner',.445,.024,.026,12),
                                ('edge',.353,.026,.027,40),('petrol',.326,.027,.028,40),
                                ('rubber',.247,.028,.029,40),('brass',.181,.029,.031,8),
                                ('graphite',.136,.031,.032,8)]:
                disc('Lock drum',mat,.038,3.34,r,a,b,n)
            for k in range(12):
                angle=pi*k/6
                disc('Lock bolt','brass',.038+.395*cos(angle),3.34+.395*sin(angle),.021,.026,.030,8)
            for side in (-1,1):
                x=.038+side*.623
                for level in (2.74,3.26,3.78):
                    panel('Latch','liner',x-.061,x+.061,level-.107,level+.107,.024,.020,.028)
                    panel('Witness','lamp',x-.022,x+.022,level-.048,level+.048,.009,.028,.029)
            for k in range(5):
                x=.038+(k-2)*.104
                panel('Index','brass' if k else 'lamp',x-.036,x+.036,3.907,3.968,.009,.022,.025)
            panel('Toe plate','liner',-.324,.40,2.54,2.686,.034,.022,.026)
            for k in range(3):
                h=2.565+k*.042
                panel('Tread','rubber',-.271,.347,h,h+.015,.004,.026,.028)
            continue
        panel('Compression rail','petrol',-.745,-.517,2.266,4.288,.03,.0055,.009)
        panel('Cladding','pearl',-.513,.939,2.267,4.287,.084,.0055,.028,.007)
        panel('Shoe guard','liner',-.498,.923,2.289,2.474,.064,.028,.030,.0008)
        panel('Pull well','rubber',-.715,-.547,3.045,3.489,.074,.009,.010,.0004)
        panel('Grip surround','liner',-.715,-.547,2.28,3.035,.06,.009,.028,.004)
        panel('Grip surround','liner',-.715,-.547,3.499,4.274,.06,.009,.028,.004)
        # Keep both returns within the stile's depth throughout the stroke.
        a,b=(2.6815+face*v for v in (.009,.028))
        leaf.bent_rail('Recess pull','rail',-.631,
                       [(a,3.116),(b,3.116),(b,3.418),(a,3.418)],.007,.012)
        for z in (3.116,3.418):
            leaf.rod('Pull bearing','brass',(-.631,a,z),(-.631,a+face*.005,z),.018,28,.001)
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
        pan.box('Side tread','graphite',a,b,2.906,3.623,2.228,2.247,.005)
        for k in range(11):
            a,b=sorted((sign*.869,sign*.931))
            pan.box('Scuppers','rubber',a,b,3.02+.052*k,3.038+.052*k,2.247,2.249,.0008)
    pan.link()


def shutter(col,mats):
    # Six nested blades run on each side of the weather casing. They are
    # suspended from the header, leaving the inclined stair sweep unobstructed.
    housing=source.Parts(col,mats,'Shutter case')
    housing.box('Header','pearl',-1.191,1.191,4.349,4.593,4.34,4.423,.024)
    housing.box('Rail channel','graphite',-1.174,1.174,4.468,4.591,4.297,4.345,.008)
    for sign,label in ((1,'Aft'),(-1,'Fore')):
        def span(a,b):
            return sorted((sign*a,sign*b))
        profile=[(sign*x,d) for x,d in ((1.174,4.367),(1.20,4.367),(1.20,4.548),
                                        (1.167,4.598),(.981,4.598),(.981,4.581),(1.174,4.581))]
        housing.prism('Shutter cheek','pearl',profile,1.056,4.34,bevel=.007)
        housing.box('Lower keeper','graphite',*span(.977,1.184),4.371,4.59,1.034,1.124,.012)
        for i in range(6):
            u=i*.163
            x=4.571-i*.017
            leaf=source.Parts(col,mats,f'Wind shutter {label} {i}',(sign*u,x,D))
            # Offset the tracks in depth. The edges overlap in silhouette,
            # with clearance for a lip seal between adjacent blades.
            leaf.box('Telescope','pearl',*span(u+.001,u+.193),x-.006,x+.006,1.129,4.295,.004)
            leaf.box('Runner','liner',*span(u+.006,u+.187),x-.005,x+.005,4.29,4.306,.001)
            leaf.box('Splash apron','petrol',*span(u+.002,u+.192),x+.006,x+.008,1.135,1.949,.0007)
            leaf.link()
    housing.link()


def prepare():
    col=bpy.data.collections['Boarding']
    mats={k:bpy.data.materials['Entry  /  '+v] for k,v in dict(
         pearl='Pearlescent ceramic',petrol='Enamel',liner='Titanium lining',edge='Nickel edge guard',
         rail='Brushed rail',graphite='Anodized frame',grip='Carborundum tread',rubber='Weather seal',
         brass='Bronze bearing',lamp='Diffused tread marker').items()}
    replaced={'Stowed stair well','Landing bed','Landing grip','Threshold nosing','Threshold guide','Side tread','Scuppers',
              'Pocket return','Door stile','Bulb seal','Pressure collar','Guide fillet','Door reveal'}
    for ob in list(col.objects):
        if ob.parent and (ob.parent.name.endswith('boarding stair pivot') or
                          ob.name.removeprefix('Entry  /  ') in replaced):
            bpy.data.objects.remove(ob,do_unlink=True)
    staircase(col,mats)
    doors(col,mats)
    sill(col,mats)
    shutter(col,mats)
