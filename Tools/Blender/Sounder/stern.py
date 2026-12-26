"""Open-backed freight trunk, thermal guards and landing-light housings."""
from loft import (V,X,Y,Z,loft,line,sheet,pipe,trim,bolts,graphite,copper,
                  enamel,nickel,steel,seal,slate,gap)

base = 'Lower shell / Sounder / freight keel'
wall = 'Topsides / Sounder / freight case'
roof = 'Crown fairing / Sounder / freight roof'
detail = 'Sounder / freight trim'

# Distance aft, half beam, keel and crown. Both walls run between the
# existing engine bells. Outer edges clear the inner jets.
hull = loft([(7.81,2.515,-.44,3.43),(8.65,2.555,-.77,3.89),
             (9.30,2.594,-1.048,4.07),(10.54,2.594,-1.033,4.09),
             (12.75,2.575,-.926,3.97),(14.15,2.575,-.79,3.84),
             (16.97,2.648,-.479,3.494),(17.60,2.65,-.47,3.44)])


def ring(s,a,t):
    w,b,y = hull(a)
    chart = [
        (0,b),(.68*w,b),(.74*w,b+.012),(.78*w,b+.043),
        (w-.211,b+.217),(w-.104,b+.27),(w-.064,b+.312),(w-.021,b+.382),
        (w,b+.46),(w,.21),(w,.32),(w,1.18),(w,2.31),(w,2.50),(w,2.74),
        (w-.018,2.827),(w-.062,2.889),(w-.431,y-.213),(w-.572,y-.096),
        (w-.644,y-.051),(w-.772,y-.016),(w-.91,y),(0,y)]
    i = min(int(t),len(chart)-2)
    f = t-i
    x,h = chart[i]
    u,v = chart[i+1]
    return V((s*(x+(u-x)*f),h+(v-h)*f,-a))


def opening(s,t):
    if t<8:
        return V((s*2.23*t/8,-.08,-17.6))
    if t<=14:
        return V((s*2.23,-.08+2.78*(t-8)/6,-17.6))
    return V((s*2.23*(22-t)/8,2.70,-17.6))


def body(s):
    stations = line(7.81,17.60,90)
    for start,end,name,m,normal in ((0,10,base,graphite,-Y),(10,13,wall,graphite,s*X),
            (13,18,wall,copper,s*X),(18,22,roof,enamel,Y)):
        ts = list(range(start,end+1))
        if start==0:
            ts = line(0,1,14)+ts[2:]
        if start==10:
            ts = line(10,13,18)
        if end==22:
            ts = ts[:-1]+line(21,22,14)[1:]
        sheet(name,m,[[ring(s,a,t) for t in ts] for a in stations],normal)
    ts = line(0,22,44)
    section = [ring(s,17.60,t) for t in ts]
    mouth = [opening(s,t) for t in ts]
    for name,m,rows in ((wall,graphite,[(0,0),(.23,.003),(.75,0)]),
                        (wall,steel,[(.75,0),(.79,.011),(.945,.011),(1,0)])):
        sheet(name,m,[[p.lerp(q,f)+Z*h for p,q in zip(section,mouth)] for f,h in rows],-Z)
    sheet(wall,slate,[mouth,[p+Z*.243 for p in mouth]],-s*X)
    for a in (9.37,11.23,12.945,14.062,15.71,17.273,17.49):
        pipe(detail,seal,[ring(s,a,t) for t in ts],.009)
    for t in (2,9,13.05,17.99,20.5):
        pipe(detail,steel,[ring(s,a,t) for a in stations],.012)
    for a in (12.93,14.37,15.94,17.318):
        for t0,t1 in ((1,8),(14,21)):
            path = [ring(s,a,u) for u in line(t0,t1,28)]
            pipe(detail,slate,path,.046,12)
            pipe(detail,nickel,[p+Z*.045 for p in path],.009)
    # Fair the forward edge into the common crown above engineering.
    top = [ring(s,7.81,t) for t in line(12,22,40)]
    sheet(roof,enamel,[top,[V((p.x,2.156,-7.46)) for p in top]],Z)
    def side(a,y,h):
        return V((s*(hull(a)[0]+h),y,-a))
    # Heat shields beside each of the inner engine bells. Side seams
    # align with the overhead rings on the same transverse frames.
    for a,b in ((13.12,13.85),(14.25,15.48),(15.88,17.11)):
        profile = a,b,.52,2.28
        trim(detail,seal,side,profile,.123,[(0,-.003),(.012,.016),(.024,.017)],s*X,True)
        trim(detail,slate,side,profile,.123,[(.018,.015),(.034,.027),(.047,.028)],s*X,True)
        bolts(detail,lambda u,v,h:side(u,v,h+.028),
              [(u,v) for u in (a+.088,b-.088) for v in (.625,1.4,2.161)],.025)
    # Raised longitudinal rails stop short of the loading portal.
    for x in (.78,1.582):
        def rail(a,h):
            return V((s*x,hull(a)[2]+h,-a))
        pipe(detail,slate,[rail(a,.02) for a in line(10.87,17.31,62)],.056,12)
        for a in (10.89,11.31,12.79,14.38,15.86,17.22):
            pipe(detail,steel,[rail(a-.073,.018),rail(a+.073,.018)],.075,12)
    for a in (11.57,14.29):
        def panel(u,v,h):
            return V((s*v,hull(u)[2]+h,-u))
        profile = a,a+1.18,.14,.63
        trim(detail,slate,panel,profile,.124,[(0,-.012),(.012,.027),(.033,.032)],Y,True)
        trim(detail,gap,panel,profile,.124,[(.028,.026),(.04,.033)],Y,True)
        for u in line(a+.084,a+1.095,14):
            pipe(detail,steel,[panel(u,v,.044) for v in (.19,.579)],.017,8)


def build():
    for side in (-1,1):
        body(side)
