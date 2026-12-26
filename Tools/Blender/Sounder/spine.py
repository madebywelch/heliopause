"""Load-carrying dorsal girder and transverse bridge frames."""
from loft import (V,X,Y,Z,loft,line,sheet,pipe,trim,bolts,corner_rect,
                  graphite,copper,ceramic,enamel,nickel,seal,steel,gap,slate)

back = 'Crown fairing / Sounder / box girder'
brace = 'Topsides / Sounder / bridge frames'
trim_name = 'Sounder / dorsal fasteners'
# Broad at the cabin and tapered into the landing deck above the hold.
station = loft([(-11.14,1.27,3.16,3.95),(-9.82,1.63,3.07,4.246),
                (-7.58,1.845,2.18,4.48),(-6.49,1.99,2.192,4.79),
                (-5.41,2.05,2.242,4.824),(-.43,2.106,2.93,4.845),
                (3.60,2.13,2.99,4.812),(5.02,2.01,3.24,4.684),
                (6.28,1.962,3.61,4.666),(7.45,1.832,3.68,4.606),
                (9.15,1.427,3.75,4.165)])
profile = loft([(0,.018,0),(.523,.011,.77),(.623,.069,.917),(.706,.11,.98),
                (.786,.184,1),(.865,.64,1),(.895,.724,.992),(.927,.85,.906),
                (.958,.959,.824),(.975,.987,.787),(1,1,.728),(1.65,1,0)])


def girder(s,z,t,h=0):
    w,b,y = station(z)
    f,x = profile(t)
    return V((s*(w*x+h),b+f*(y-b),z))


def spine(s):
    stations = line(-11.14,9.15,132)
    for a,b,m,n in ((0,.706,enamel,-Y),(.706,.793,graphite,s*X),
                    (.793,.907,copper,s*X),(.907,.975,graphite,s*X),
                    (.975,1.65,enamel,Y)):
        sheet(back,m,[[girder(s,z,t) for t in line(a,b,17)] for z in stations],n)
    for u,r,m in ((.805,.019,steel),(.914,.014,seal),(1.013,.024,slate)):
        pipe(trim_name,m,[girder(s,z,u) for z in stations],r)
    for z in (-9.12,-7.46,-6.11,-4.59,-3.01,-1.44,.045,1.61,3.21,4.81,6.28,7.87):
        pipe(trim_name,seal,[girder(s,z-.23*(u-.79),u) for u in line(.793,1.64,45)],.009)
    for start in (-6.1,-4.58,-3.0,1.67,3.26):
        def bed(u,v,h):
            return girder(s,u,v,h)
        place = start+.11,start+1.32,.808,.887
        trim(trim_name,slate,bed,place,.03,[(0,-.016),(.003,.032),(.009,.044)],s*X)
        trim(trim_name,gap,bed,place,.03,[(.008,.01),(.013,.016)],s*X,True)
        for z in line(start+.179,start+1.271,13):
            pipe(trim_name,steel,[bed(z+.87*(v-.849),v,.032) for v in line(.82,.875,6)],.015)


def rib(s,profile,width):
    # The stirrup rises beyond the glass, with a return into each stringer.
    # Sweep a rounded rectangular section around the shoulders.
    points = [V((s*x,y,z)) for x,y,z in profile]
    rows=[]
    for k,p in enumerate(points):
        tangent = points[min(k+1,len(points)-1)]-points[max(0,k-1)]
        n = (tangent.cross(Z)*s).normalized()
        rows.append([p+u*n+v*Z for u,v in corner_rect((-.121,.121,-width,width),.043,4)])
    sheet(brace,enamel,rows[::-1] if s>0 else rows,closed=True)
    for a in (3,17):
        pipe(trim_name,steel,[row[a] for row in rows],.013)
    ext = [row[0] for row in rows]
    for shift in (-.044,.044):
        pipe(trim_name,nickel,[p+Z*(shift-width+.043) for p in ext],.012,10)
    for i in (2,4,len(rows)-4):
        pipe(trim_name,graphite,rows[i],.018,closed=True)


def build():
    for s in (-1,1):
        spine(s)
        rib(s,[(3.754,-.23,5.08),(3.902,-.097,5.08),(4.013,.077,5.08),
               (4.08,.278,5.081),(4.112,1.98,4.874),(4.095,2.357,4.813),
               (4.025,2.681,4.818),(3.79,3.066,4.812),(3.281,3.766,4.54),
               (3.007,3.878,4.48),(2.429,4.127,4.431),(1.85,4.251,4.421)],.192)
        rib(s,[(4.04,.239,-1.54),(4.279,.53,-1.598),(4.379,.774,-1.636),
               (4.41,1.17,-1.621),(4.354,1.99,-1.564),(4.305,2.299,-1.5),
               (4.203,2.531,-1.44),(3.849,3.014,-1.37),(3.46,3.421,-1.361),
               (2.816,3.90,-1.352),(2.463,4.077,-1.352),(1.826,4.279,-1.39)],.231)
