"""A flared stem with an ice belt, a rolled rail and a separate bridge visor."""
from math import sqrt
from loft import (V,X,Y,copper,graphite,rim,enamel,nickel,seal,steel,gap,slate,
                  ease,line,loft,sheet,pipe,trim,bolts,lens,lamp)

stem = 'Lower shell / Sounder / stem'
tie = 'Sounder / bulwark'
brow = 'Crown fairing / Sounder / wheelhouse'
rib = 'Sounder / bridge framing'

# z, half beam, sheer, height to keel, lengthwise rake. The aft ends
# return into the chine above the forward undercarriage and lift aperture.
sections = loft([
    (7.27,3.57,.117,.19,.00),(8.10,3.60,.132,.52,.00),
    (9.02,3.49,.151,.67,.00),(9.58,3.42,.165,1.31,.00),
    (10.70,3.25,.19,1.375,.03),(11.78,2.94,.225,1.405,.11),
    (12.71,2.54,.265,1.425,.25),(13.58,1.99,.31,1.422,.44),
    (14.5,1.25,.364,1.385,.625),(15.22,.547,.40,1.39,.75),
    (15.48,.233,.414,1.394,.776),(15.54,.118,.418,1.398,.78),
    (15.56,0,.42,1.40,.78)
])
# The recess in the deck follows the actual root of the panoramic glass.
root = loft([(7.27,3.63),(8.1,3.48),(10.05,3.02),(11.5,2.48),(12.54,1.83),
             (13.08,1.22),(13.36,.696),(13.48,.255),(13.50,.00)])
shape = loft([(0,.981),(.011,.994),(.038,1),(.32,.96),(.69,.812),(.89,.639),
              (.971,.477),(.993,.32),(1,.00)])


def plank(s,z,d,r=0):
    w,y,h,slant = sections(z)
    dx = shape(d)[0]
    # The short apron over the gear stays outboard of the oleo shoe.
    dx += (1-dx)*.82*ease(9.58,9.02,z)
    return V((s*(w*dx+r),y-d*h,z-slant*d))


def hull(s):
    stations = line(7.27,15.48,132)+line(15.48,15.56,10)[1:]
    gauge = line(0,.038,7)+line(.038,.357,13)[1:]+line(.357,.90,22)[1:]+line(.90,1,14)[1:]
    for material,depths in ((copper,gauge[:21]),(graphite,gauge[20:])):
        sheet(stem,material,[[plank(s,z,d) for d in depths] for z in stations],s*X)
    # Stop at the window sill. The pressure deck and helm stay untouched.
    def deck(z,t):
        p = plank(s,z,0)
        inner = max(0,min(root(z)[0]-.047,abs(p.x)-.001))
        return V((s*inner,.113+ease(13.35,13.84,z)*(p.y-.018-.113),z)).lerp(p,t)
    sheet(stem,slate,[[deck(z,t) for t in line(0,1,18)] for z in stations],Y)
    for depth,radius,mat in ((.034,.012,nickel),(.358,.017,seal),(.388,.007,rim)):
        pipe(tie,mat,[plank(s,z,depth,.002) for z in stations],radius)
    for z in (8.81,10.22,12.39,13.92,15.075):
        pipe(tie,seal,[plank(s,z-.24*d,d,.002) for d in line(.05,.92,34)],.006)
        for d in (.085,.302,.439,.757):
            p = plank(s,z-.24*d-.079,d,.002)
            n = (plank(s,z-.24*d,d,.003)-p).cross(plank(s,z-.24*d,d+.001)-p).normalized()*s
            pipe(tie,steel,[p-.004*n,p+.007*n],.017)
    # Inspection port and inlaid shear couplers on the collision bulkhead.
    for a,b,d,e in ((10.52,11.73,.135,.298),(12.55,13.35,.111,.288)):
        fn = lambda u,v,h:plank(s,u,v,h)
        bounds = a,b,d,e
        trim(tie,seal,fn,bounds,.053,[(0,.002),(.01,.018),(.024,.019)],s*X)
        trim(tie,copper,fn,bounds,.053,[(.018,.008),(.024,.023),(.03,.026)],s*X,True)
        bolts(tie,lambda u,v,h:fn(u,v,h+.026),
              [(a+.056,d+.047),(a+.056,e-.047),(b-.056,d+.047),(b-.056,e-.047)])
    # Move the landing beam onto the new forward face of the impact belt.
    light = 14.068,14.76,.141,.283
    fn = lambda u,v,h:plank(s,u,v,h)
    trim(tie,slate,fn,light,.061,[(0,-.009),(.009,.012),(.017,.026),(.024,.024)],s*X,True)
    trim(lens(0,s),lamp,fn,light,.061,[(.026,.024),(.037,.032)],s*X,True)
    # A low catch rail leaves the helm sight line clear even when pitching down.
    def stanchion(z,h):
        return deck(z,.79)+Y*h
    stations = line(11.03,15.36,60)
    def lift(z):
        return .13*ease(11.03,11.36,z)*ease(15.36,15.1,z)
    pipe(tie,nickel,[stanchion(z,lift(z)) for z in stations],.023,16)
    for z in (11.39,12.21,13.03,13.85,14.66,15.07):
        pipe(tie,steel,[stanchion(z,-.04),stanchion(z,.025)],.055,16)
        pipe(tie,nickel,[stanchion(z,.019),stanchion(z,.126)],.022,12)


# A broad brow cantilevers over the glass. Both its rim and raised roof
# are swept through the same stations so the gasket follows every curve.
canopy = loft([(4.87,3.64,2.39,3.13),(5.35,3.838,2.32,3.28),
               (6.11,3.885,2.21,3.365),(7.31,3.722,2.18,3.39),
               (8.63,3.509,2.14,3.35),(9.65,3.212,2.117,3.29),
               (10.6,2.78,2.135,3.19),(11.47,2.215,2.16,3.08),
               (12.24,1.58,2.186,2.945),(12.82,.89,2.21,2.81),
               (13.02,.415,2.22,2.656),(13.07,.09,2.23,2.602),
               (13.075,0,2.23,2.59)])
# transverse section. Offset from edge is proportional to the beam.
visor = loft([(0,0,1),(.49,.49,.962),(.79,.79,.837),(.915,.915,.65),
              (.956,.956,.38),(.989,.992,.214),(1,1,.096),(1.025,.985,0),
              (1.144,.875,.095),(1.25,.765,.52),(1.62,.32,.853),(2,0,.916)])


def arch(s,z,u):
    w,y,h = canopy(z)
    x,t = visor(u)
    return V((s*x*w,y+(h-y)*t,z))


def bridge(s):
    stations = line(4.87,12.82,107)+line(12.82,13.075,18)[1:]
    us = line(0,.90,25)+line(.9,1.025,19)[1:]
    sheet(brow,enamel,[[arch(s,z,u) for u in us] for z in stations],Y)
    sheet(brow,slate,[[arch(s,z,u) for u in line(1.025,2,20)] for z in stations],-Y)
    for u,r,m in ((1.022,.025,seal),(.994,.012,nickel),(.923,.006,seal),(.596,.005,steel)):
        pipe(rib,m,[arch(s,z,u) for z in stations],r)
    for z in (5.76,7.48,9.64,11.45,12.42):
        pipe(rib,steel,[arch(s,z-.17*u*u,u) for u in line(0,.984,35)],.006)
    # An inlet runs at the shoulder with sloped vanes under a parallel lip.
    def grille(u,v,h):
        return arch(s,u,v)+V((s*.844,.54,0))*h
    for a,b in ((6.27,7.26),(7.73,9.26)):
        bounds = a,b,.842,.945
        trim(rib,steel,grille,bounds,.032,[(0,-.02),(.002,.022),(.008,.028),(.012,.009)],s*X)
        trim(rib,gap,grille,bounds,.032,[(.009,.009),(.015,.013)],s*X,True)
        for z in line(a+.075,b-.09,round((b-a)*10)):
            pipe(rib,slate,[grille(z+(v-.88)*.55,v,.016) for v in line(.855,.93,8)],.014)
    # Bridge cheeks are concentric with the existing windscreen seals.
    for z,x,y,zt,xt,yt in ((12.32,1.99,.159,11.53,1.82,2.14),
                           (10.06,3.02,.158,9.67,2.87,2.06),
                           (7.30,3.627,.16,7.10,3.489,2.216)):
        bottom = V((s*x,y,z))
        top = V((s*xt,yt+.16,zt))
        pipe(rib,slate,[bottom.lerp(top,t) for t in line(0,1,18)],.076,16)


# The windscreen sill and midship armor have different shear lines. Roll
# a reinforced copper rail from the saloon sill into the sloped prow.
waist = loft([(2.12,4.14,-1.28,.586),(3.42,4.047,-1.265,.252),
              (5.20,3.915,-1.221,.174),(8.10,3.48,-1.104,.158),(10.05,3.02,-.935,.158)])
belt = loft([(3.13,.201,.142),(3.6,.167,-.013),(4.42,.137,-.286),
             (5.6,.138,-.418),(6.64,.132,-.306),(7.58,.122,-.055),(8.1,.098,-.025)])


def strap(s):
    def skin(z,u,h=0):
        w,b,y = waist(z)
        top,bottom = belt(z)
        y0 = top+u*(bottom-top)
        cos_a = 1-((y0-b)/(y-b))**(1/1.45)
        strength = ease(3.13,3.74,z)*ease(8.05,7.48,z)
        return V((s*(w*sqrt(1-cos_a*cos_a)+.068*strength-.018+h),y0,z))

    stations = line(3.13,8.1,81)
    profile = [(0,-.077),(0,-.012),(.014,-.004),(.042,0)]+[(u,0) for u in line(.09,.94,15)]+[
               (.98,-.004),(1,-.011),(1,-.095)]
    sheet(stem,copper,[[skin(z,u,h) for u,h in profile] for z in stations],s*X)
    for u,r,m in ((.98,.009,rim),(.064,.008,steel)):
        pipe(tie,m,[skin(z,u) for z in stations],r)
    for z in (4.48,5.91,7.15):
        pipe(tie,seal,[skin(z-.078*u,u) for u in line(.064,.967,20)],.006)
        for u in (.17,.83):
            p=skin(z-.078*u-.065,u)
            pipe(tie,steel,[p-.004*s*X,p+.009*s*X],.016)
    # Return the pillar into the rail on the same line as the glass spline.
    def post(t,w):
        x = 3.655-.130*t+.060*t*(1-t)
        return V((s*x,.066+2.21*t,7.294-.21*t+w))
    for w,r,material in ((-.083,.027,steel),(.083,.027,steel)):
        pipe(rib,material,[post(t,w) for t in line(0,1,17)],r,12)
    sheet(rib,slate,[[post(t,w) for w in line(-.09,.09,5)] for t in line(0,1,17)],s*X)


def build():
    for side in (-1,1):
        hull(side)
        bridge(side)
        strap(side)
