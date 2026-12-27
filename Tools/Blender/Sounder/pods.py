"""Paired cargo shoulders with chamfered plate corbels and exposed thermal loops."""
from math import cos, sin, pi
import drives
from shipcut import ROOT, SEAT
from loft import (V,X,Y,Z,copper,graphite,rim,enamel,ceramic,nickel,seal,steel,gap,slate,lamp,
                  line,loft,sheet,pipe,trim,bolts,lens)

hold = 'Topsides / Sounder / vault'
plant = 'Sounder / exchanger'
cover = 'Crown fairing / Sounder / cargo roof'

# Distance aft, inboard and outer reaches, sole and crown heights. Never
# carry the pod under a landing socket, over an engine bell or into a hatch.
sections = loft([
    # Leave the sliding flight skins clear through the last centimetre of travel.
    (5.367,3.19,4.286,.68,2.136),(5.676,2.94,4.422,.27,2.356),
    (5.78,2.84,4.509,.142,2.56),(6.22,2.65,5.82,-.241,3.45),
    (6.823,2.586,6.76,-.348,3.811),
    (7.31,2.595,7.035,-.381,3.942),(7.44,2.61,7.035,-.39,3.959),
    (10.5,2.609,7.035,-.298,3.916),(11.79,2.64,7.035,.021,3.657),
    (12.24,2.83,6.76,.33,3.11),(12.46,3.36,6.39,.741,2.745),
    (12.51,3.5,6.22,.902,2.552)
])
# Corner radii blend into the keel and upper cover. Leave a straight belt
# for the exchanger flange, with the lower sill protecting exposed pipes.
section = loft([(0,0,.24),(.11,.046,.081),(.22,.17,.021),(.61,.64,0),
                (.73,.79,.037),(.86,.926,.111),(.97,.997,.179),
                (1,1,.202),(1.5,1,.667),(1.63,.986,.768),(1.74,.925,.91),
                (1.893,.803,.985),(2,.66,1),(2.32,.202,.972),(2.41,.057,.881),
                (2.52,0,.721),(3,0,.24)])


def panel(s,a,u):
    left,right,b,t = sections(a)
    x,y = section(u)
    return V((s*(left+(right-left)*x),b+(t-b)*y,-a))


def cowl(s,a):
    # The engine's own loft where it crosses this station.
    half = drives.half_outline()[:-1]
    points = [drives.surface(a,u,v) for u,v in half+[(-u,-v) for u,v in half]]
    return [V((s*(3.66+SEAT[0]+p.y),p.z-2.25+SEAT[1],-a)) for p in points]


def toward(ring,hub,p):
    """Where the line from the hub to p crosses a closed ring."""
    d = p-hub
    for a,b in zip(ring,ring[1:]+ring[:1]):
        e,f = b-a,a-hub
        det = d.x*e.y-d.y*e.x
        if abs(det)<1e-12:
            continue
        t,k = (f.x*e.y-f.y*e.x)/det,(f.x*d.y-f.y*d.x)/det
        if t>0 and -1e-9<=k<=1+1e-9:
            return V((hub.x+t*d.x,hub.y+t*d.y,a.z))
    raise ValueError("The engine is not inside its opening")


def seat(s):
    # The engine passes through the aft end of the housing. A clamp ring grips
    # the cowl and a rubber bellows closes the gap to the lip, so the pair can
    # grow and shake without tearing the skin. Every ring overlaps the next.
    aft = 12.51
    lip = [panel(s,aft,u) for u in line(0,3,132)[:-1]]
    skin = cowl(s,aft+.10)
    hub = sum(skin,V((0,0,0)))/len(skin)
    grip = [toward(skin,hub,p) for p in lip]
    out = [V((p.x-g.x,p.y-g.y,0)).normalized() for p,g in zip(lip,grip)]
    def edge(d,h):
        return [V((p.x-n.x*d,p.y-n.y*d,-aft-h)) for p,n in zip(lip,out)]
    def collar(d,h):
        return [V((g.x+n.x*d,g.y+n.y*d,-aft-h)) for g,n in zip(grip,out)]
    sheet(hold,slate,[edge(d,h) for d,h in ((0,0),(.010,.024),(.026,.038),(.048,.038),
                                           (.058,.031),(.063,.014),(.064,-.075))],-Z,True)
    pipe(plant,steel,edge(.010,.024),.012,closed=True)
    start,end = edge(.060,0),collar(.082,0)
    sheet(plant,seal,[[p.lerp(q,k)-Z*(.032*cos(4*pi*k)-.034) for p,q in zip(start,end)]
                      for k in line(0,1,24)],-Z,True)
    sheet(plant,steel,[collar(d,h) for d,h in ((.086,-.075),(.086,.062),(.081,.076),(.070,.082),
                                              (.030,.082),(.020,.077),(.016,.066))],-Z,True)
    sheet(plant,seal,[collar(d,h) for d,h in ((.022,.068),(.020,.094),(.013,.106),(-.008,.110))],-Z,True)
    ring = collar(.050,.082)
    steps = [(b-a).length for a,b in zip(ring,ring[1:]+ring[:1])]
    for i in range(32):
        rest,k = sum(steps)*(i+.5)/32,0
        while rest>steps[k]:
            rest -= steps[k]
            k += 1
        p = ring[k].lerp(ring[(k+1)%len(ring)],rest/steps[k])
        pipe(plant,nickel,[p+Z*.004,p-Z*.012],.015,12)
        pipe(plant,gap,[p-Z*.010,p-Z*.0135],.007,6)
    # The wing ends against the housing. This rib closes its cut section, a
    # centimetre proud of the skin all round.
    section = [(12.40,.77),(12.55,.84),(12.66,.885),(12.715,.915),(12.715,1.055),
               (12.66,1.125),(12.60,1.212),(12.52,1.285),(12.40,1.30)]
    sheet(plant,slate,[[V((s*x,1.03+k*(y-1.03),-(12.55+k*(a-12.55)))) for a,y in section]
                       for x,k in ((ROOT-.022,.02),(ROOT-.022,1),(ROOT+.022,1),(ROOT+.022,.02))],-Z,True)


def pod(s):
    stations = line(5.367,7.44,41)+line(7.44,11.79,57)[1:]+line(11.79,12.51,26)[1:]
    for m,start,end,n in ((graphite,0,1,25),(copper,1,1.63,28),(ceramic,1.63,1.74,8),
                          (enamel,1.74,2.52,31),(graphite,2.52,3,9)):
        # The long sidewall is the back face of the radiator at x=7.035.
        expected = s*X if m in (copper,ceramic) else Y if m==enamel else -Y if start==0 else -s*X
        sheet(cover if m==enamel else hold,m,[[panel(s,a,u) for u in line(start,end,n)]
                                             for a in stations],expected)
    center = panel(s,5.367,.48).lerp(panel(s,5.367,2.25),.55)
    outer = [panel(s,5.367,u) for u in line(0,3,88)[:-1]]
    rows = [[p.lerp(center,k)+Z*h for p in outer] for k,h in
            ((0,0),(.03,.022),(.11,.042),(.96,.042))]
    sheet(hold,slate,rows,Z,True)
    pipe(plant,steel,rows[1],.012,closed=True)
    for u,r,m in ((.987,.015,seal),(1.015,.007,rim),(1.63,.012,seal),
                  (1.68,.006,steel),(1.972,.008,seal),(2.291,.006,slate)):
        pipe(plant,m,[panel(s,a,u) for a in stations],r)
    for a in (5.78,6.58,7.40,8.83,10.35,11.79,12.205):
        for u,v in ((.32,1.005),(1.599,2.4)):
            pipe(plant,seal,[panel(s,a+.059*(t-u),t) for t in line(u,v,44)],.007)
        if a<7.41 or a>11.76:
            pipe(plant,seal,[panel(s,a,t) for t in line(1.01,1.636,20)],.008)
    # Three insulated top covers. Compression ribs, paired retaining strips
    # and socket heads follow the arch and its taper.
    for a in (7.58,9.05,10.55):
        def skin(z,u,h):
            return panel(s,z,u)+Y*h
        bounds = a,a+1.047,2.133,2.277
        trim(plant,slate,skin,bounds,.072,[(0,-.013),(.014,.036),(.023,.047)],Y,True)
        trim(plant,enamel,skin,bounds,.072,[(.021,.018),(.031,.081),(.047,.087)],Y,True)
        for z in (a+.242,a+.81):
            pipe(plant,steel,[skin(z,u,.084) for u in line(2.156,2.25,15)],.019)
        bolts(plant,lambda z,u,h:skin(z,u,.09+h),
              [(a+i,u) for i in (.083,.962) for u in (2.186,2.219)],.021)


def plumbing(s):
    def plate(a,y,h):
        return V((s*(7.035+h),y,-a))
    # The armored coaming projects past the pipes. The airspace below
    # the fins remains open. Each copper return terminates on an end tank.
    frame = 7.512,11.67,.905,1.983
    trim(plant,slate,plate,frame,.185,[(0,-.008),(.028,.094),(.061,.152),(.088,.158)],s*X)
    trim(plant,copper,plate,frame,.185,[(.061,.152),(.068,.161),(.115,.165)],s*X)
    trim(plant,steel,plate,frame,.185,[(.114,.165),(.131,.142),(.143,.042)],s*X)
    trim(plant,gap,plate,frame,.185,[(.139,.039),(.146,.009)],s*X,True)
    for i in (0,1):
        dx = 1 if i==0 else -1
        start = 7.721 if i==0 else 11.461
        end = start+dx*.935
        trim(plant,steel,plate,(end-.058,end+.058,1.073,1.802),.042,
             [(0,0),(.013,.105),(.024,.123)],s*X,True)
        for y,d in ((1.208,1),(1.69,-1)):
            a = start+dx*(.136 if d==1 else .42)
            b = .117
            points = [plate(end,y,.084),plate(a+dx*b,y,.084)]
            for t in line(0,pi/2,11)[1:]:
                points.append(plate(a+dx*b*(1-sin(t)),y+d*b*(1-cos(t)),.084))
            points.append(plate(a,y+d*.239,.084))
            pipe(plant,nickel,points,.043,16)
            pipe(plant,steel,[plate(a,y+d*.239,.083),plate(a,y+d*.239,-.024)],.069,16)
            for pos in (end-dx*.11,a+dx*.18):
                pipe(plant,rim,[plate(pos-.027,y,.084),plate(pos+.027,y,.084)],.061,16)
                pipe(plant,seal,[plate(pos-.012,y,.084),plate(pos+.012,y,.084)],.064,14)
    for a in line(8.768,10.407,37):
        pipe(plant,steel,[plate(a,1.105,.082),plate(a,1.808,.082)],.015,8)
    for y in (1.105,1.803):
        pipe(plant,slate,[plate(8.69,y,.081),plate(10.485,y,.081)],.032,12)
    bolts(plant,lambda a,y,h:plate(a,y,h+.165),
          [(a,y) for a in line(7.733,11.456,8) for y in (.989,1.902)])
    # The original ground floods and running lights move to the outer skin.
    def down(a,u,h):
        return panel(s,a,u)-Y*h
    well = 9.703,10.265,.486,.583
    trim(plant,steel,down,well,.046,[(0,-.021),(.007,.012),(.011,.019)],-Y,True)
    trim(lens(5,s),lamp,down,well,.046,[(.017,.018),(.023,.031)],-Y,True)
    for a,m in ((11.328,'K / starboard' if s>0 else 'K / port'),(7.808,lamp)):
        housing = a-.215,a+.215,.778,.887
        trim(plant,slate,plate,housing,.053,[(0,-.025),(.008,.015),(.018,.028)],s*X,True)
        trim(lens(7 if m==lamp else 8,s),m,plate,housing,.053,[(.024,.026),(.032,.034)],s*X,True)


def build():
    for s in (-1,1):
        pod(s)
        seat(s)
        plumbing(s)
