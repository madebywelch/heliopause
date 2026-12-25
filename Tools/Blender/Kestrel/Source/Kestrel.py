"""Kestrel • 27 m survey cutter. Blender 5.3, metric, +X aft, -Y boarding side."""
import bpy as b, math, sys, os, importlib, time, random
from pathlib import Path
from mathutils import Vector, Euler
from math import sin, cos, pi, radians, acos, asin, sqrt
from functools import lru_cache

here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
out=Path(os.getenv("KESTREL_OUT",here.parent))
out.mkdir(exist_ok=True,parents=True)
b.ops.wm.read_factory_settings(use_empty=True)
s=b.context.scene
s.name='Kestrel | Survey cutter'
s.unit_settings.system='METRIC'
s.unit_settings.length_unit='METERS'
V=Vector
rng=random.Random(212)
def collection(name,parent=None):
    c=b.data.collections.new(name)
    (parent or s.collection).children.link(c)
    return c
ship=collection('Kestrel')
keel=collection('Lower monocoque',ship)
skin=collection('Upper aeroshell',ship)
windows=collection('Observation glazing',ship)
deck=collection('Pressure deck',ship)
stage=collection('Pilot station 7',None)
cameras=collection('Views')
def srgb(h):
    return tuple((int(h[i:i+2],16)/255)**2.2 for i in (0,2,4))+(1,)
def mat(name,color,metal=0,rough=.4,coat=0,emission=0,grain=0):
    m=b.data.materials.new(name)
    m.diffuse_color=srgb(color)
    m.use_nodes=True
    tree=m.node_tree
    n=tree.nodes
    bs=n.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=srgb(color)
    bs.inputs['Metallic'].default_value=metal
    bs.inputs['Roughness'].default_value=rough
    bs.inputs['Coat Weight'].default_value=coat
    bs.inputs['Coat Roughness'].default_value=rough*.56
    if emission:
        bs.inputs['Emission Color'].default_value=srgb(color)
        bs.inputs['Emission Strength'].default_value=emission
    if grain:
        tex=n.new('ShaderNodeTexCoord'); tex.location=(-800,-100)
        wave=n.new('ShaderNodeTexNoise'); wave.location=(-550,-100)
        wave.inputs['Scale'].default_value=grain
        wave.inputs['Detail'].default_value=3.5
        tree.links.new(tex.outputs['Object'],wave.inputs['Vector'])
        ramp=n.new('ShaderNodeValToRGB'); ramp.location=(-300,-100)
        for pt,num in zip(ramp.color_ramp.elements,[rough*.55,rough*1.42]):
            pt.color=(num,num,num,1)
        tree.links.new(wave.outputs[0],ramp.inputs[0])
        tree.links.new(ramp.outputs[0],bs.inputs['Roughness'])
        bump=n.new('ShaderNodeBump'); bump.location=(-300,-400)
        bump.inputs['Distance'].default_value=.0018
        bump.inputs['Strength'].default_value=.17
        tree.links.new(wave.outputs[0],bump.inputs['Height'])
        tree.links.new(bump.outputs[0],bs.inputs['Normal'])
    return m
porcelain=mat('K / opaline titanium','E4DED2',.32,.31,.32,grain=11)
warm=mat('K / ceramic hatches','D6D1C6',.32,.34,.30,grain=8)
belly=mat('K / ablation shield','CBC7BE',.50,.34,.15,grain=12)
teal=mat('K / deep ocean enamel','153D46',.33,.28,.46,grain=12)
pinline=mat('K / burnished petrol','29616A',.54,.26,.36)
seal=mat('K / rubber','10191B',.08,.48)
gap=mat('K / hairline','303735',.27,.37)
blade=mat('K / bright reveal','B6B7B0',.86,.235)
steel=mat('K / seam stainless','666D6C',.83,.32)
slate=mat('K / gunmetal','31393A',.72,.37)
carbon=mat('K / air gap','0A1014',.37,.53)
gold=mat('K / champagne','C89B62',.73,.28)
light=mat('K / warm locator','FFCC87',.1,.22,.5,4)
cold=mat('K / moonstone','CEF1FF',.1,.23,.3,3)
red=mat('K / port','FF432C',.1,.23,.5,5)
green=mat('K / starboard','4EF3C3',.1,.23,.5,4)
walnut=mat('K / linoleum','54483D',.08,.4,.12,grain=18)
def glazing(name,tint,reflect):
    g=mat(name,'647278',.67,.079,.23)
    nt=g.node_tree
    n=nt.nodes
    p=n.get('Principled BSDF')
    clear=n.new('ShaderNodeBsdfTransparent')
    clear.inputs[0].default_value=srgb(tint)
    mix=n.new('ShaderNodeMixShader')
    f=n.new('ShaderNodeLayerWeight')
    f.inputs[0].default_value=.4
    ramp=n.new('ShaderNodeMapRange')
    ramp.inputs['To Min'].default_value=reflect
    ramp.inputs['To Max'].default_value=.67
    nt.links.new(f.outputs['Fresnel'],ramp.inputs['Value'])
    nt.links.new(ramp.outputs[0],mix.inputs[0])
    nt.links.new(clear.outputs[0],mix.inputs[1]);nt.links.new(p.outputs[0],mix.inputs[2])
    nt.links.new(mix.outputs[0],n.get('Material Output').inputs[0])
    return g
glass=glazing('K / silica laminate','E1E5DD',.075)
smoke=mat('K / ceramic blackout','202D36',.63,.18,.62)
def obj(group,name,data):
    ob=b.data.objects.new(name,data)
    group.objects.link(ob)
    return ob
def mesh(group,name,verts,faces,mats,inds=None,smooth=True):
    me=b.data.meshes.new(name)
    me.from_pydata(verts,[],faces)
    me.update()
    ob=obj(group,name,me)
    for m in (mats if type(mats)==list else [mats]):
        me.materials.append(m)
    if smooth: me.polygons.foreach_set('use_smooth',[True]*len(faces))
    if inds is not None: me.polygons.foreach_set('material_index',inds)
    return ob
def bevel(o,r,segs=3):
    if r<=0:return o
    mod=o.modifiers.new('Rolled edge','BEVEL');mod.width=r;mod.segments=segs
    mod.harden_normals=True
    return o
def cube(c,name,center,dims,m,r=.0,rot=None):
    a,b,h=[d*.5 for d in dims]
    v=[(x*a,y*b,z*h) for z in (-1,1) for x,y in ((-1,-1),(1,-1),(1,1),(-1,1))]
    f=[(3,2,1,0),(4,5,6,7)]+[(i,(i+1)%4,(i+1)%4+4,i+4)for i in range(4)]
    o=mesh(c,name,v,f,m,smooth=False);o.location=center
    if rot:o.rotation_euler=rot
    return bevel(o,r)
def tube(c,name,path,r,m,closed=False,res=2):
    data=b.data.curves.new(name,'CURVE')
    data.dimensions='3D';data.bevel_depth=r;data.bevel_resolution=res;data.use_fill_caps=True
    spline=data.splines.new('POLY')
    spline.points.add(len(path)-1)
    for p,q in zip(spline.points,path):
        p.co=(q[0],q[1],q[2],1)
        if len(q)>3:p.radius=q[3]
    spline.use_cyclic_u=closed
    data.materials.append(m)
    return obj(c,name,data)
def line(x,y,n):
    return [x+(y-x)*i/n for i in range(n+1)]
def sat(t):
    return min(1,max(t,0))
def smooth(a,b,x):
    u=sat((x-a)/(b-a))
    return u*u*(3-2*u)
def mix(a,b,t):
    return a+(b-a)*t
def form(keys):
    # Shape-preserving cubic interpolation at the loft stations.
    from bisect import bisect_right
    xs,ys=zip(*keys)
    slope=[(v-u)/(b-a) for a,b,u,v in zip(xs,xs[1:],ys,ys[1:])]
    d=[slope[0]]+[0 if a*b<=0 else 2*a*b/(a+b)for a,b in zip(slope,slope[1:])]+[slope[-1]]
    @lru_cache(1024)
    def sample(x):
        i=max(0,min(len(xs)-2,bisect_right(xs,x)-1))
        h=xs[i+1]-xs[i];u=sat((x-xs[i])/h)
        return mix(ys[i],ys[i+1],u*u*(3-2*u))+h*u*(1-u)*((1-u)*d[i]-u*d[i+1])
    return sample
# Lengthwise stations: half beam, keel, side knuckle, window cap, crown
stocks=[
(-13.50,.004,2.385,2.418,3.859,3.951),
(-13.48,.255,2.35,2.418,3.861,3.956),
(-13.36,.696,2.255,2.415,3.872,3.989),
(-13.08,1.22,2.092,2.410,3.901,4.081),
(-12.54,1.83,1.84,2.408,3.961,4.242),
(-11.50,2.48,1.56,2.408,4.068,4.59),
(-10.05,3.02,1.315,2.408,4.235,4.995),
( -8.10,3.48,1.146,2.408,4.386,5.292),
( -5.20,3.915,1.029,2.424,4.492,5.464),
( -3.42,4.047,.985,2.502,4.457,5.488),
( -2.12,4.14,.97,2.836,4.302,5.475),
( -.72,4.225,.935,3.108,4.126,5.445),
( 1.25,4.31,.965,3.332,4.16,5.270),
( 2.90,4.35,1.03,3.24,4.44,5.064),
( 5.30,4.35,1.03,3.23,4.44,4.812),
( 6.20,4.76,1.131,3.18,4.195,4.698),
( 7.10,5.254,1.218,3.16,3.875,4.641),
( 8.70,5.81,1.368,3.143,3.644,4.615),
(10.25,5.95,1.74,3.19,3.505,4.57),
(11.25,5.901,2.208,3.18,3.448,4.221),
(12.00,5.754,2.697,3.174,3.409,3.811),
(12.50,5.395,3.017,3.171,3.319,3.555),
(12.70,4.98,3.15,3.195,3.249,3.305)]
W,B,S,T,H=[form([(r[0],r[i])for r in stocks])for i in range(1,6)]
def patch(r):
    return smooth(1.52,.99,r)
def mount(x,y,x0,y0,z0,rx,ry,z):
    if abs(x-x0)>rx*1.53 or abs(y-y0)>ry*1.53: return z
    return mix(z,z0,patch(sqrt(((x-x0)/rx)**2+((y-y0)/ry)**2)))
def underside(x,y,z):
    if x<-6.8: return mount(x,y,-8.1,2.1,1.57,.934,.535,z)
    if x<-4.1: return mount(x,y,-5.2,2.0,1.28,.664,.664,z)
    if x<6.0: return z
    z=mount(x,y,7.1,2.2,1.46,.664,.664,z)
    return mount(x,y,8.7,3.25,1.86,.934,.535,z)
def roof(x,y,w,z):
    wing=smooth(5.32,8.07,x)*smooth(12.7,12.45,x)
    if wing>0:
        inner=smooth(1.92,2.62,y)
        edge=smooth(w,4.73,y)
        z=mix(z,3.89-.36*(x-8.1)/4.4,wing*inner*edge)
        z=mix(z,H(x)-.072*(y/1.92)**3,wing*(1-inner)*smooth(11.21,9.9,x))
    # Long raised spines either side of the pressure cabin and dorsal cap.
    cap=smooth(-5.5,.44,x)*smooth(8.36,1.22,x)
    z+=cap*(.60*smooth(1.96,.85,y)+.171*smooth(3.15,2.55,y)*smooth(1.7,2.27,y))
    return z
def P(x,u,sign=-1):
    w=W(x); knuckle=S(x); cap=T(x)
    door=smooth(.42,2.9,x)*smooth(7.54,5.3,x) if sign<0 else 0
    nose=smooth(-7.7,-13.50,x)
    wing=smooth(5.33,8.1,x)
    tuck=(.043+.054*nose+.024*wing)*(1-door)
    if u<=1:
        # Lower fairbody changes from an ellipse to a slab at the entrance.
        y=w*mix(sin(.5*pi*u),min(1,u*1.10),door)
        d=(1-cos(.5*pi*u))**mix(1.45,.91,nose)
        d=mix(d,smooth(.30,.96,y/w)**1.30,wing)
        d=mix(d,sat((u-.90909)/.09091),door)
        z=underside(x,y,mix(B(x),knuckle,d))
        xx=x+.173*nose*(1-u)**2
    elif u<=2:
        t=u-1
        y=w*(1-tuck*t**1.26)
        z=mix(knuckle,cap,t)
        # Lean the glass face into the bow and sweep aft window corners.
        tip=smooth(-4.38,-1.2,x)*smooth(1.76,-1.22,x)
        xx=x+nose*(.76*t+.092*t*t)+tip*.79*(4*t*(1-t))**.72
    else:
        t=3-u
        y=w*(1-tuck)*sin(.5*pi*t)
        z=roof(x,y,w,cap+(H(x)-cap)*max(0,cos(.5*pi*t))**.76)
        xx=x+nose*(.852+.12*(1-t)**2)
    return V((xx,sign*y,z))
def normal(x,u,side):
    dx=P(x+.0001,u,side)-P(x-.0001,u,side)
    dy=P(x,u+.0001,side)-P(x,u-.0001,side)
    return dx.cross(dy).normalized()*(-side)
def F(x,u,side=-1,h=.0):
    p=P(x,u,side)
    return p+normal(x,u,side)*h if h else p
def shell(c,name,xs,us,side,m,offset=0):
    verts=[F(x,u,side,offset)for x in xs for u in (us(x)if callable(us)else us)]
    n=len(verts)//len(xs)
    f=[]
    for i in range(len(xs)-1):
        for j in range(n-1):
            v=i*n+j
            face=(v,v+n,v+n+1,v+1)
            f.append(face if side<0 else face[::-1])
    return mesh(c,name,verts,f,m)
def inverse(x,y):
    lo=0.;hi=1.
    for i in range(21):
        mid=(lo+hi)*.5
        if abs(P(x,mid).y)>y:hi=mid
        else:lo=mid
    return (lo+hi)*.5
def surface_line(c,name,pairs,side,thickness,m,offset=0,closed=False):
    return tube(c,name,[F(x,u,side,offset)for x,u in pairs],thickness,m,closed)
def samples(a,z):
    knots=[a]+[r[0]for r in stocks if a<r[0]<z]+[z]
    return [x for l,h in zip(knots,knots[1:]) for x in line(l,h,max(3,math.ceil((h-l)/.057)))[:-1]]+[z]
bandLower=form([(-8.8,1.44),(-6.35,1.17),(-5,1.31),(-3.5,1.66),(-1.84,2.05),(.72,2.535),(2.15,2.676),(4.21,2.61),(6.34,2.518),(8.54,2.66),(11.35,3.00),(12.70,3.177)])
bandUpper=form([(-8.8,1.52),(-6.35,1.93),(-5,2.263),(-3.5,2.467),(-1.84,2.86),(.72,3.331),(2.15,3.434),(4.21,3.387),(6.34,3.242),(8.54,3.302),(11.35,3.293),(12.70,3.243)])
def target_u(x,side,z):
    if z>S(x):return min(1.94,1+(z-S(x))/(T(x)-S(x)))
    a=.35;h=1
    for i in range(17):
        t=(a+h)*.5
        if P(x,t,side).z>z:h=t
        else:a=t
    return (a+h)*.5
def aftcap(side):
    upper=[P(12.7,i,side) for i in line(2,3,57)]
    lower=[P(12.7,i,side) for i in line(0,2,66)]
    v=[V((12.703,side*2.35,3.195))]+lower+upper[1:]
    mesh(keel,'Tail wedge',v,[(0,i+1,i)for i in range(1,len(v)-1)],slate,smooth=False)
def build_base():
    for side in (-1,1):
        # Split the lower laminate around circular lift stators.
        ends=[(-13.5,-8.2),(-8.2,-5.77),(-4.63,2.90),(2.9,5.3),(5.3,6.53),(7.67,12.70)]
        for a,z in ends:
            if a==2.9 and side<0:
                shell(keel,'Boarding box • keel',samples(a,z),line(0,inverse(4.1,2.60),44),side,belly)
                continue
            shell(keel,'Lower shell',samples(a,z),line(0,1,116),side,belly)
        for cx,cy in [(-5.2,2.0),(7.1,2.2)]:
            ts=line(-pi/2,pi/2,48)
            xlist=[cx+.57*sin(t)for t in ts]
            for k in (-1,1):
                limits={x:inverse(x,cy+k*.57*cos(t))for x,t in zip(xlist,ts)}
                shell(keel,'Lift well / aperture',xlist,(lambda x:line(0,limits[x],38)) if k<0 else (lambda x:line(limits[x],1,44)),side,belly)
        for a,z in [(-13.5,2.9),(5.3,12.7)]+([(2.9,5.3)]if side>0 else []):
            shell(skin,'Crown fairing',samples(a,z),line(2,3,60),side,porcelain)
        if side<0:shell(skin,'Hatch crown',samples(2.9,5.3),line(2,3,60),side,porcelain)
        # Side fairings isolate the pressure aperture from exterior cladding.
        for a,z in [(-1.28,2.9),(5.30,12.7)]+([(2.9,5.3)]if side>0 else []):
            shell(skin,'Topsides',samples(a,z),line(1,2,36),side,porcelain)
        for a,z in ([(-7.21,2.90),(5.30,12.66)]if side<0 else [(-7.21,12.66)]):
            def ulist(x):
                fade=0 if side>0 else max(smooth(1.1,2.90,x)*smooth(4,3,x),smooth(7.70,5.30,x)*smooth(4,5,x))
                lo=target_u(x,side,mix(bandLower(x),1.44,fade))
                hi=target_u(x,side,mix(bandUpper(x),1.47,fade))
                if x<-5.75:
                    blend=smooth(-7.20,-5.75,x)
                    hi=mix(.065,hi,blend)
                    lo=mix(.063,lo,blend)
                if abs(x+5.2)<.86:lo=max(lo,inverse(x,2.68)*smooth(.86,.58,abs(x+5.2)))
                return line(lo,hi,44)
            coords=samples(a,z)
            shell(keel,'Ocean • continuous enamel',coords,ulist,side,teal,.012)
            surface_line(keel,'Hand finished upper keyline',[(x,ulist(x)[-1])for x in coords],side,.012,pinline,.024)
        a,z=-13.5,-1.28
        shell(windows,'Panoramic quartz / wrap',samples(a,z),line(1,2,34),side,glass)
        for u in (1,2):
            surface_line(windows,'Structural rabbet',[(x,u)for x in samples(a,z)],side,.052,seal)
            surface_line(windows,'Metal reveal',[(x,u)for x in samples(a,z)],side,.023,steel,.04)
        for x in (-12.32,-10.06,-7.3,-4.56,-2.81,-1.28):
            rail=[(x+.21*sin((x+13.5)*.22)*t,t+1)for t in line(0,1,33)]
            if x==-1.28:rail=[(x,u)for u in line(1,2,45)]
            surface_line(windows,'Glazing spline',rail,side,.065 if x in (-7.3,-1.28) else .043,seal)
            surface_line(windows,'Anodized spine',rail,side,.028,slate,.045)
        for u in (1.04,1.955):
            surface_line(windows,'Inner spiral seal',[(x,u)for x in samples(a,z)],side,.013,slate)
        aftcap(side)
    tube(windows,'Forward binding',[P(-13.5,u)for u in line(1,2,26)],.029,seal)
    tube(skin,'Crown joint',[P(-13.5,u)for u in line(2,3,26)],.014,steel)
    tube(keel,'Stem joint',[P(-13.5,u)for u in line(0,1,26)],.012,steel)
    xs=samples(-12.18,10.27)
    def deckwidth(x):
        if x>2.8 and x<5.3:return 2.59
        return min(W(x)*(.95-.19*smooth(-10.9,-12.28,x))-.062, mix(3.96,2.25,smooth(5.3,7.9,x)))
    pts=[(x,y,2.25)for x in xs for y in (-deckwidth(x),min(W(x)*(.95-.19*smooth(-10.9,-12.28,x))-.062,mix(3.96,2.25,smooth(5.3,7.9,x))))]
    o=mesh(deck,'Honeycomb sandwich deck',pts,[(i,i+2,i+3,i+1)for i in range(0,len(pts)-2,2)],walnut,smooth=False)
    o.modifiers.new('Pressure tray','SOLIDIFY').thickness=.13
    bevel(o,.033)
    # A weather gutter runs around the base of the glass, returning into the cowl.
    for side in (-1,1):
        path=[P(x,1,side)+V((.03,-.16*side,-.035)) for x in samples(-13.50,-1.03)]
        tube(deck,'Sill / collection manifold',path,.118,slate)
        tube(deck,'Coaming / warm light',[p+V((0,-.10*side,.091))for p in path],.012,light)
build_base()
exec((here/'detail.py').read_text())
def run_module(name):
    group=collection(name.title(),ship)
    def find(c):
        if c.collection==group:return c
        for d in c.children:
            q=find(d)
            if q:return q
    view=b.context.view_layer
    view.active_layer_collection=find(view.layer_collection)
    importlib.import_module(name).build()
    view.active_layer_collection=view.layer_collection
for part in ('gear','boarding','drives','interior','engineering'):
    run_module(part)
def area(c,name,p,target,size,sizeY,val,rgb,shape='RECTANGLE'):
    d=b.data.lights.new(name,'AREA');d.energy=val;d.shape=shape;d.size=size;d.size_y=sizeY;d.color=rgb
    o=obj(c,name,d);o.location=p;o.rotation_euler=(V(target)-V(p)).to_track_quat('-Z','Y').to_euler()
    return o
def camera(name,campos,target,lens,ortho=0):
    d=b.data.cameras.new(name);o=obj(cameras,name,d);o.location=campos;d.lens=lens;d.clip_start=.025;d.clip_end=600
    o.rotation_euler=(V(target)-V(campos)).to_track_quat('-Z','Y').to_euler()
    if ortho:d.type='ORTHO';d.ortho_scale=ortho
    return o
views={'Bow':camera('Forward quarter',(-30.5,-42.8,2.75),(-.38,0,2.75),65),
       'Stern':camera('Aft quarter',(33.7,37.7,7.8),(2.05,0,2.86),60),
       'Deck':camera('Plan',(0,-1.28,42),(0,-1.28,1),55,31),
       'Helm':camera('Helm',(-8.68,-.91,3.39),(-14,-.91,3.41),24),
       'Berth':camera('Berth',(-5.52,.1,3.61),(-6.77,2.46,3.17),24),
       'Lounge':camera('Observation table',(-5.68,1.37,3.46),(-2.0,-1.61,2.99),25),
       'Saloon':camera('Saloon',(-7.74,-.51,3.54),(-1.76,-.09,3.34),17),
       'Companionway':camera('Companionway',(3.02,-.345,3.671),(6.195,.07,3.211),19),
       'Engineering':camera('Drive service',(5,0,3.53),(9.73,0,3.34),19),
       'Entrance':camera('From the gangway',(4.125,-3.065,3.714),(3.596,1.215,3.285),18),
       'WetRoom':camera('Washroom',(3.428,1.409,3.624),(3.45,3.28,3.22),15),
       'Boarding':camera('Boarding',(-1.85,-12.8,2.22),(4.1,-5.28,2.03),33),
       'Bridge':camera('Pilot bays',(-5.65,-.88,3.62),(-9.55,.27,3.29),20),
       'Keel':camera('Lift ports',(6.2,-9.5,.54),(4.2,-1.1,1.4),22),
       'Rear':camera('Aft pods',(24.9,6.35,5.82),(9.35,0,3.44),36)}
s.camera=views['Bow']
s.world=b.data.worlds.new('Overcast')
s.world.use_nodes=True
bg=s.world.node_tree.nodes.get('Background')
bg.inputs[0].default_value=(.63,.726,.88,1);bg.inputs[1].default_value=.535
s.render.engine='CYCLES'
s.cycles.device='CPU'
s.cycles.samples=int(os.getenv('SAMPLES','16'));s.cycles.use_denoising=True
s.cycles.max_bounces=5;s.cycles.glossy_bounces=3;s.cycles.transparent_max_bounces=10
s.render.resolution_x=int(os.getenv('WIDTH','1920'));s.render.resolution_y=int(s.render.resolution_x*9/16)
s.render.resolution_percentage=100
s.render.use_persistent_data=True
s.cycles.adaptive_threshold=.129
s.cycles.adaptive_min_samples=3
s.render.image_settings.file_format='PNG'
s.view_settings.view_transform='AgX'
s.view_settings.look='AgX - Medium High Contrast'
s.view_settings.exposure=-.61
exec((here/'stage.py').read_text())
b.context.view_layer.update()
s.render.filepath='//Bow.png'
for ob in stage.objects:
    if ob.name.startswith(('Kerb','Overhead','Crane','Weather','Base shoe','Perimeter')):
        ob.hide_render=ob.location.xy.dot(s.camera.location.xy) >= 460
# Store a clean modelling view. Hangar objects remain enabled for rendering.
for ob in stage.objects:
    ob.hide_set(True)
for ob in cameras.objects:
    ob.hide_set(True)
for ob in b.context.selected_objects:ob.select_set(False)
b.context.view_layer.objects.active=None
for screen in b.data.screens:
    for area0 in screen.areas:
        if area0.type!='VIEW_3D':continue
        v=area0.spaces.active
        v.overlay.show_floor=False;v.overlay.show_axis_x=False;v.overlay.show_axis_y=False
        v.overlay.show_extras=False
        v.shading.color_type='MATERIAL'; v.shading.show_cavity=True
        v.region_3d.view_rotation=views['Bow'].rotation_euler.to_quaternion()
        v.region_3d.view_distance=31
        v.region_3d.view_location=(0,0,2.40)
for label,cam in views.items():
    cam['View']=label
if os.getenv('SAVE'):
    b.context.preferences.filepaths.save_version=0
    b.ops.wm.save_as_mainfile(filepath=str(out/'Kestrel.blend'),compress=True)
for k in filter(None,os.getenv('VIEWS','Bow').split(',')):
    s.camera=views[k]
    if os.getenv('FINAL'):
        hero=k in ('Bow','Stern','Deck')
        s.render.resolution_x=1920 if hero else 1280
        s.render.resolution_y=s.render.resolution_x*9//16
        s.cycles.samples=12 if hero else 9
    s.view_settings.exposure=-.61 if k not in ('Saloon','Berth','Lounge','Engineering','Helm','Companionway','Bridge','WetRoom') else -.23
    for ob in stage.objects:
        if ob.name.startswith(('Kerb','Overhead','Crane','Weather','Base shoe','Perimeter')):
            ob.hide_render=ob.location.xy.dot(s.camera.location.xy) >= 460
    if k=='Deck':
        for ob in stage.objects:
            if ob.type!='LIGHT' and (ob.location.z>.02 or ob.type=='CURVE'):ob.hide_render=True
        for c in b.data.collections:
            if c in (skin,windows) or any(p in c.name.lower()for p in ['roof','canopy']):c.hide_render=True
    s.render.filepath=str(out/(k+'.png'))
    b.ops.render.render(write_still=True)
    if k=='Deck':
        for ob in stage.objects:ob.hide_render=False
        for c in b.data.collections:
            if c in (skin,windows) or any(p in c.name.lower() for p in ['roof','canopy']):c.hide_render=False
