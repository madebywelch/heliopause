import sys,os,math,collections,bpy,bmesh,time,hashlib
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from math import ceil,floor,sqrt
t=time.perf_counter
started=t()
sc=bpy.context.scene
dg=bpy.context.evaluated_depsgraph_get()
key=hashlib.sha256(open(bpy.data.filepath,'rb').read()).hexdigest()
print('TEST',bpy.data.filepath,key,flush=True)
failures=[];total=0;tri=0;objs=0;cached=collections.defaultdict(list)
def cell(x):return floor(x/.5)
hull=bpy.data.collections['Kestrel']
for o in sc.objects:
 if o.type!='MESH' or o.hide_render:continue
 if o.name not in hull.all_objects and 'Concrete' not in o.name: continue
 bounds=[o.matrix_world@V(p) for p in o.bound_box]
 x0,y0,z0=lo=[min(p[i] for p in bounds) for i in range(3)]
 x1,y1,z1=hi=[max(p[i] for p in bounds) for i in range(3)]
 if x1<-11 or x0>11 or y0>4 or z0>4.8:continue
 if z1<2 and (x0>5.6 or x1<2.75 or y0>-2.35) and 'Concrete' not in o.name:continue
 bm=bmesh.new()
 bm.from_object(o,dg)
 if len(bm.verts)==0: bm.free();continue
 bm.transform(o.matrix_world)
 tri+=sum(len(p.verts)-2 for p in bm.faces)
 tree=BVHTree.FromBMesh(bm)
 objs+=1
 for i in range(cell(max(-12,x0-.66)),cell(min(11,x1+.66))+1):
  for j in range(cell(max(-9,y0-.66)),cell(min(4,y1+.66))+1):
   cached[i,j].append((o.name,tree,lo,hi))
 bm.free()
print('GEOM',objs,tri,'build_sec',round(t()-started,2),flush=True)
paths={
'boarding':[(4.1,-7.82),(4.1,-3.82),(4.1,-1.31),(4.10,0)],
'salon':[(4.10,0),(1.36,0),(-.57,0),(-3.15,0),(-6.38,0)],
'helm': [(-6.38,0),(-8.85,0)],
'port_helm':[(-6.38,0),(-7.50,.84),(-7.94,1.3),(-8.14,1.44),(-8.24,1.54),(-8.54,1.70),(-8.71,1.77),(-8.83,1.82)],
'starboard_helm':[(-6.38,0),(-7.75,-1.82),(-8.83,-1.82)],
'berth':[(-6.38,0),(-6.38,1.34),(-7.42,1.34)],
 'table':[(-3.15,0),(-3.15,-.74)],
'settee':[(-3.15,0),(-4.62,-.71),(-4.60,-1.91)],
'galley':[(-3.15,0),(-3.15,2.09),(-4.1,2.11)],
'storage':[(-3.15,2.09),(-.29,2.10)],
'engineering':[(4.10,0),(8.73,0)],
'compressors':[(6.31,0),(6.84,.42),(8.36,.42),(8.36,-.42),(6.84,-.42),(6.31,0)],
'bath':[(4.10,0),(3.31,.30),(3.31,1.69),(3.48,2.51)],
'shower':[(3.31,1.69),(2.28,1.69),(2.28,2.48)],
'toilet':[(3.31,1.69),(4.18,1.90)]}
def sample(xy,dx):
 out=[]
 for p,q in zip(xy,xy[1:]):
  a,b=V(p),V(q);n=ceil((a-b).length/dx)
  out += [tuple(a.lerp(b,i/n)) for i in range(n)]
 out.append(tuple(xy[-1]))
 return out
def surface(x,y,guess):
 best=guess-.37;name=None
 for n,b,a,c in cached[cell(x),cell(y)]:
  if x<a[0]-.01 or y<a[1]-.01 or x>c[0]+.01 or y>c[1]+.01 or c[2]<best-.01 or a[2]>guess+.255: continue
  hit=b.ray_cast((x,y,guess+.251),(0,0,-1),.61)
  if hit[0]!=None and hit[0].z>best:best=hit[0].z;name=n
 if not name and guess<.1:return 0,'apron'
 return best,name
def capsule(x,y,base,r=.307,height=1.804,dz=.029):
 # radius=.285+2.2cm guard, height=1.76+2*.022
 length=height-2*r
 n=ceil(length/dz)
 eps=sqrt(r*r+(.5*length/n)**2+.011**2)-r
 low=base+r
 gap=.65
 body=.65
 flag=None
 near=None
 side=.7
 for name,bvh,lo,hi in cached[cell(x),cell(y)]:
  if hi[2]<base-.03 or lo[2]>base+height+.4:continue
  if lo[0]>x+.65 or lo[1]>y+.65 or hi[0]<x-.65 or hi[1]<y-.65:continue
  for i in range(n+1):
   z=low+length*i/n
   if z<lo[2]-.65 or z>hi[2]+.65:continue
   v,normal,idx,d=bvh.find_nearest((x,y,z),.65)
   if d is None: continue
   if d<gap:gap=d;near=(name,(x,y,z),tuple(v))
   if d<body and v.z>base+.19:
    body=d;flag=(name,(x,y,z),tuple(v))
 return gap-r-eps,near,body-r-eps,flag
def run(name,points):
 global total
 pitch=.003 if name=="boarding" else .009
 pts=sample(points,pitch)
 h=0 if name=='boarding' else 2.25
 heights=[]
 maxstep=0;fails=[];tips=[];ground=[]
 for i,(x,y) in enumerate(pts):
  floor,n=surface(x,y,h)
  if not n:
   fails.append(('no_support',x,y,h));floor=h
  maxstep=max(maxstep,abs(floor-h)) if i else maxstep
  h=floor;heights.append(h);ground.append(n)
 minclear=.65;worst=None;minhead=99;mins=5
 for i,(x,y) in enumerate(pts):
  # Radius-offset support envelope across leading and trailing treads.
  # The standing solver may move upward by 25 cm when it encounters a step.
  here=heights[i]
  # Resolve the capsule over both rails of the grated service sole.
  # A single ray through a channel misses the raised edge underfoot.
  for offset in (.018,.036,.054,.072,.09,.108):
   for u,v in ((0,offset),(offset,0),(0,-offset),(-offset,0)):
    support,n=surface(x+u,y+v,heights[i])
    if n:here=max(here,support-.307+sqrt(.307**2-offset*offset))
  for j in range(max(0,i-ceil(.317/pitch)),min(len(pts),i+ceil(.317/pitch)+1)):
   if heights[j]<=here:continue
   u,v=pts[j];d=(x-u)**2+(y-v)**2
   if d<.307**2:here=max(here,heights[j]-.307+sqrt(.307**2-d))
  base=here+.010
  g,near,c,who=capsule(x,y,base)
  mins=min(mins,g)
  for n,b,a,k in cached[cell(x),cell(y)]:
   if k[2]<base+.90 or a[2]>base+minhead:continue
   pos,normal,idx,d=b.ray_cast((x,y,base+.9),(0,0,1),minhead)
   if d is not None: minhead=min(minhead,d+.9)
  if c<minclear:minclear=c;worst=who
  if g<0:fails.append((round(g,4),near))
  # Additional 36 cm horizontal shoulder envelope above deck.
  for n,b,a,k in cached[cell(x),cell(y)]:
   if k[2]<base+.93 or a[2]>base+1.93:continue
   for z in (1.10,1.16,1.22,1.28,1.34,1.40,1.46,1.52):
    pos,normal,idx,d=b.find_nearest((x,y,base+z),.365)
    if d is not None and d<.362:tips.append((d,n,x,y))
 total+=len(pts)
 if maxstep>.25 or fails or tips or minhead<1.804: failures.append(name)
 print('ROUTE',name,'count',len(pts),'rise',round(maxstep,4),'blocking',len(fails),'sleeve',len(tips),'body_gap',round(minclear,4), 'head',round(minhead,4),'all_gap',round(mins,4),'near',worst and worst[0],flush=True)
 if fails:
  print(' ISSUES',fails[0],fails[len(fails)//2],fails[-1],flush=True)
 if tips:print(' SLEEVE',min(tips),flush=True)
for name,p in paths.items():run(name,p)
for x,y,axis,world in ((4.1,-2.67,(1,0,0),'entry'),(4.1,-3.14,(1,0,0),'grips'),(1.285,0,(0,1,0),'salon'),(5.42,0,(0,1,0),'engine'),(3.31,1.15,(1,0,0),'bath'),(-8.83,0,(0,1,0),'cockpit')):
 h,n=surface(x,y,2.25)
 def side(dir,eq):
  return min([dist for n,b,a,k in cached[cell(x),cell(y)] if (dist:=b.ray_cast((x,y,h+eq),V(axis)*dir,2.5)[3]) is not None]+[2.5])
 vals=[(side(-1,i/100),side(1,i/100)) for i in range(8,174)]
 if min(min(t) for t in vals)<.307: failures.append('portal/'+world)
 print('PORTAL',world,'minwidth',round(min(sum(t) for t in vals),4),'half',round(min(min(t) for t in vals),4))
levels=[surface(4.1,-3.795-.289*(j+.5),2.25-.1875*(j+1))[0] for j in range(11)]
dz=[a-b for a,b in zip([2.25]+levels,levels+[0.])]
pitch=math.degrees(math.atan2(max(dz),.289))
print("STAIR",len(dz),"rises",round(min(dz),4),round(max(dz),4),"pitch",round(pitch,3))
if max(dz)>.25 or pitch>45 or any(v<.02 for v in dz):failures.append("stair pitch/step")
print("CAMERA ROUTES",len(paths),"POINTS",total,"FAIL",failures)
if failures:raise RuntimeError(str(failures))
print('DONE sec' ,round(t()-started,2))
