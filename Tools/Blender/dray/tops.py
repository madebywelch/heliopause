"""tops.py: the boxes that make the drawn top of the Dray solid under boots.

Plain Python. Reads the exported Dray.bytes and DrayPlan.json and prints the table
of DrayWalls.Tops. Run it again after an export that changes the outside.
"""
import array,gzip,json,math,pathlib,struct

MODELS=pathlib.Path(__file__).resolve().parents[3]/'Assets/Heliopause/Models/Resources'
S=.25           # one column, metres
LOWEST=2.6      # what lies lower has its own colliders
SPREAD=.24      # heights that one box may stand for
DEEP=.45


def parts():
    b=gzip.open(MODELS/'Dray.bytes').read(); o=4
    def number():
        nonlocal o; o+=4; return struct.unpack_from('<i',b,o-4)[0]
    def text():
        nonlocal o; n=number(); o+=n; return b[o-n:o].decode()
    for _ in range(number()): text(); o+=56
    for _ in range(number()):
        path,_,body,_=text(),text(),text(),text(); o+=12; nv,ni=number(),number()
        v=array.array('f',b[o:o+nv*24]); o+=nv*24
        f=array.array('I',b[o:o+ni*4]); o+=ni*4
        yield path,body,v,f


def heights():
    top={}
    for path,body,v,f in parts():
        # These carry colliders that move with them.
        if body.startswith(('Leg','Stair','Ramp','Bell','Crew')): continue
        for k in range(0,len(f),3):
            a,b,c=(v[6*f[k+j]:6*f[k+j]+3] for j in range(3))
            d=(b[0]-a[0])*(c[2]-a[2])-(c[0]-a[0])*(b[2]-a[2])
            if abs(d)<1e-9 or max(a[1],b[1],c[1])<LOWEST: continue
            xs,zs=(a[0],b[0],c[0]),(a[2],b[2],c[2])
            for i in range(math.ceil(min(xs)/S-.5),math.floor(max(xs)/S-.5)+1):
                for q in range(math.ceil(min(zs)/S-.5),math.floor(max(zs)/S-.5)+1):
                    x,z=(i+.5)*S,(q+.5)*S
                    u=((x-a[0])*(c[2]-a[2])-(c[0]-a[0])*(z-a[2]))/d
                    w=((b[0]-a[0])*(z-a[2])-(x-a[0])*(b[2]-a[2]))/d
                    if u<0 or w<0 or u+w>1: continue
                    y=a[1]+u*(b[1]-a[1])+w*(c[1]-a[1])
                    if y>=LOWEST and y>top.get((i,q),0): top[i,q]=y
    return top


def closed(top):
    """Fill pits that a suit could only wedge in, narrower than half a metre."""
    near=[(i,q) for i in(-1,0,1) for q in(-1,0,1)]
    grown={}
    for (i,q),y in top.items():
        for a,b in near: grown[i+a,q+b]=max(y,grown.get((i+a,q+b),0))
    return {c:min(grown.get((c[0]+a,c[1]+b),0) for a,b in near) for c in grown if min(grown.get((c[0]+a,c[1]+b),0) for a,b in near)>=LOWEST}


def boxes(top):
    left=dict(top); out=[]
    while left:
        best=None
        for (i,q),y in left.items():
            wide=99; lo=hi=y; r=0
            while True:
                n=0; a,b=lo,hi
                while n<wide and (i+n,q+r) in left:
                    y2=left[i+n,q+r]
                    if max(b,y2)-min(a,y2)>SPREAD: break
                    a,b=min(a,y2),max(b,y2); n+=1
                if n==0: break
                # A row that is cut short narrows all the rows before it.
                wide=min(wide,n); r+=1; lo,hi=a,b
                area=wide*r
                if best is None or area>best[0]: best=(area,i,q,wide,r)
        _,i,q,w,h=best
        ys=[left.pop((i+a,q+b)) for a in range(w) for b in range(h)]
        if w*h>1: out.append((i*S,(i+w)*S,max(ys)-.04,q*S,(q+h)*S))
    return out


if __name__=='__main__':
    plan=json.load(open(MODELS/'DrayPlan.json'))
    # Girders and nacelles are solid to walkers all the way down, or a suit
    # could squeeze in under their top.
    whole=[(s['center'],s['size']) for s in plan['sweep'] if s['name'].startswith(('Spine','Fore frame','Shield','Nacelle','Engine cage'))]
    rows=[]
    for l,r,t,a,f in boxes(closed(heights())):
        bottom=t-DEEP
        for c,s in whole:
            if abs((l+r)/2-c['x'])<s['x']/2 and abs((a+f)/2-c['z'])<s['z']/2 and t>c['y']: bottom=min(bottom,c['y']-s['y']/2)
        if a<16.6 and f>7.6 and l<1.5 and r>-1.5: bottom=max(bottom,3.62)     # the ceiling of cell and cab
        elif a<7.7 and f>-8.5 and l<2.4 and r>-2.4: bottom=max(bottom,2.85)   # the ceiling of hold and lock
        if t-bottom>=.06: rows.append('new(%.2f,%.2f,%.2f,%.2f,%.2f,%.2f)'%(l,r,bottom,t,a,f))
    print(len(rows)); print(','.join(rows))
