"""Kestrel aft accommodations. All dimensions in metres above the installed deck."""
import bpy
from math import pi, sin, cos
from mathutils import Vector

DECK=2.25
TAU=2*pi
M={}
axes=[Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))]


def material(key,name,color,metal=.0,rough=.35,glow=0,grain=None,transmission=0):
    m=bpy.data.materials.new("Kestrel  /  "+name)
    m.use_nodes=True
    m.diffuse_color=(*color,1)
    tree=m.node_tree
    shader=tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value=m.diffuse_color
    shader.inputs["Metallic"].default_value=metal
    shader.inputs["Roughness"].default_value=rough
    if transmission:
        shader.inputs["Transmission Weight"].default_value=transmission
        shader.inputs["IOR"].default_value=1.47
    if glow:
        shader.inputs["Emission Color"].default_value=(*color,1)
        shader.inputs["Emission Strength"].default_value=glow
    if grain:
        tex=tree.nodes.new("ShaderNodeTexCoord")
        scale=tree.nodes.new("ShaderNodeVectorMath");scale.operation="MULTIPLY"
        scale.inputs[1].default_value=grain
        noise=tree.nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value=1
        noise.inputs["Detail"].default_value=3.5
        noise.inputs["Roughness"].default_value=.67
        col=tree.nodes.new("ShaderNodeValToRGB")
        high=1.38 if key=="oak" else 1.15
        col.color_ramp.elements[0].color=(*(c*(2-high) for c in color),1)
        col.color_ramp.elements[1].color=(*(c*high for c in color),1)
        bump=tree.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value=.23
        bump.inputs["Distance"].default_value=.00048 if key=="cloth" else .00014
        for node,loc in zip((tex,scale,noise,col,bump),((-1190,40),(-970,40),(-750,40),(-480,180),(-440,-170))):
            node.location=loc
        for a,b in [(tex.outputs["Object"],scale.inputs[0]),(scale.outputs[0],noise.inputs[0]),
                    (noise.outputs[0],col.inputs[0]),(col.outputs[0],shader.inputs["Base Color"]),
                    (noise.outputs[0],bump.inputs["Height"]),(bump.outputs["Normal"],shader.inputs["Normal"])]:
            tree.links.new(a,b)
    M[key]=m


def finishes():
    material("shell","Bone porcelain",(.78,.727,.628),.15,.28)
    material("milk","Vitreous china",(.86,.84,.77),0,.19)
    material("body","Warm enamel",(.47,.44,.395),.23,.34)
    material("petrol","Deep marine lacquer",(.008,.044,.056),.31,.245)
    material("iron","Black anodic oxide",(.061,.071,.079),.73,.34,grain=(48,320,320))
    material("rubber","Nitrile",(.011,.014,.016),.06,.52)
    material("grip","Mineral non-slip",(.089,.085,.074),.15,.54,grain=(310,310,310))
    material("steel","Satin titanium",(.35,.37,.38),.85,.265,grain=(35,420,420))
    material("bright","Chromed brass",(.68,.66,.61),.94,.159)
    material("bronze","Brushed warm alloy",(.59,.344,.151),.74,.25,grain=(21,290,290))
    material("copper","Annealed copper",(.46,.152,.068),.88,.24)
    material("light","Diffuser • 3000 K",(1,.592,.295),0,.25,6)
    material("glow","Cove • 2600 K",(1,.448,.14),0,.32,3.8)
    material("oak","Smoked teak",(.243,.105,.047),0,.34,grain=(2,78,95))
    material("cloth","Jacquard linen",(.044,.111,.114),0,.84,grain=(540,540,540))
    material("mirror","Silvered glass",(.9,.92,.935),1,.041)
    material("glass","Low iron privacy screen",(.86,.947,.942),0,.031,transmission=.99)


def child(parent,name):
    c=bpy.data.collections.new(name)
    parent.children.link(c)
    return c


def form(c,axis):
    a=(axis+1)%3;b=(axis+2)%3
    return Vector(c),axes[a],axes[b],axes[axis]


def rect(w,h,r,n):
    u=w/2-r;v=h/2-r
    return [(sx*u+r*cos(t),sy*v+r*sin(t)) for q,(sx,sy) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1)))
            for t in ((q+i/n)*pi/2 for i in range(n+1))]


class Part:
    def __init__(self,name,collection):
        self.col=collection
        self.name=name
        self.vertices=[];self.faces=[];self.mat=[];self.smooth=[]
        self.keys=[]

    def face(self,indices,m,smooth=True):
        self.faces.append(indices)
        if m not in self.keys:self.keys.append(m)
        self.mat.append(self.keys.index(m))
        self.smooth.append(smooth)

    def loft(self,rings,m,closed=False,smooth=True):
        start=len(self.vertices)
        n=len(rings[0])
        for row in rings:self.vertices.extend(row)
        for k in range(len(rings) if closed else len(rings)-1):
            a=start+k*n;b=start+((k+1)%len(rings))*n
            for j in range(n):
                i=(j+1)%n
                self.face((a+j,a+i,b+i,b+j),m,smooth)
        if not closed:
            end=start+(len(rings)-1)*n
            self.face(tuple(reversed(range(start,start+n))),m,False)
            self.face(tuple(range(end,end+n)),m,False)

    def panel(self,c,size,m,r=.024,b=.003,ax=2,trim=0,n=5):
        """Filleted rectangular section with rolled edge, optional open annulus."""
        origin,u,v,w=form(c,ax)
        a,h,d=(size[(ax+i)%3] for i in (1,2,0))
        r=min(r,min(a,h)*.497)
        b=min(b,d*.47,r*.46,trim*.45 if trim else 1)
        outline=[(b,-d/2),(.293*b,-d/2+.293*b),(0,-d/2+b),(0,d/2-b),
                 (.293*b,d/2-.293*b),(b,d/2)]
        if trim:outline+=[(trim-k,z) for k,z in reversed(outline)]
        rings=[]
        for k,z in outline:
            p=origin+w*z
            rr=max(.0001,r-k)
            rings.append([p+u*x+v*y for x,y in rect(a-2*k,h-2*k,rr,n)])
        self.loft(rings,m,bool(trim))

    def turn(self,c,ax,profile,m,n=48,closed=False,aspect=1):
        o,u,v,w=form(c,ax)
        angles=[(cos(TAU*k/n),sin(TAU*k/n)) for k in range(n)]
        self.loft([[o+w*d+u*(r*x)+v*(r*y*aspect) for x,y in angles] for d,r in profile],m,closed)

    def disc(self,c,ax,r,d,m,b=.0018,n=40,inner=0,aspect=1):
        b=min(b,d*.44,r*.35,(r-inner)*.42)
        path=[(-d/2,r-b),(-d/2+b,r),(d/2-b,r),(d/2,r-b)]
        if inner:path+=[(d/2,inner+b),(d/2-b,inner),(-d/2+b,inner),(-d/2,inner+b)]
        self.turn(c,ax,path,m,n,bool(inner),aspect)

    def pipe(self,points,r,m,b=.075,n=16):
        """Pipe along a centreline with swept bends and a parallel transported section."""
        points=list(map(Vector,points));path=[points[0]]
        for a,p,c in zip(points,points[1:],points[2:]):
            l=min((a-p).length*.48,(c-p).length*.48,b)
            h=p+(a-p).normalized()*l;t=p+(c-p).normalized()*l
            for i in range(10):
                w=i/9
                path.append(h*(1-w)**2+p*(2*w*(1-w))+t*w*w)
        path.append(points[-1])
        rings=[]
        for i,q in enumerate(path):
            w=(path[min(i+1,len(path)-1)]-path[max(0,i-1)]).normalized()
            u=w.orthogonal().normalized() if not i else (u-w*u.dot(w)).normalized()
            v=w.cross(u)
            rings.append([q+(u*cos(j*TAU/n)+v*sin(j*TAU/n))*r for j in range(n)])
        self.loft(rings,m)

    def arc(self,x,y,z,r1,r2,t1,t2,depth,m,n=14):
        pts=[t1+(t2-t1)*i/n for i in range(n+1)]
        rings=[]
        for t in pts:
            rings.append([Vector((x+dx,y+r*cos(t),z+r*sin(t))) for dx,r in
                          ((-depth/2,r1),(depth/2,r1),(depth/2,r2),(-depth/2,r2))])
        self.loft(rings,m,False,False)

    def link(self):
        mesh=bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.vertices,[],self.faces)
        for name in self.keys:mesh.materials.append(M[name])
        mesh.polygons.foreach_set("material_index",self.mat)
        mesh.polygons.foreach_set("use_smooth",self.smooth)
        mesh.update()
        obj=bpy.data.objects.new(self.name,mesh)
        obj.location.z=DECK
        self.col.objects.link(obj)
        return obj


def light(c,name,point,aim,power,width,height,color=(1,.679,.418)):
    data=bpy.data.lights.new(name,"AREA")
    data.energy=power;data.color=color;data.shape='RECTANGLE'
    data.size=width;data.size_y=height
    obj=bpy.data.objects.new(name,data);c.objects.link(obj)
    obj.location=Vector(point)+Vector((0,0,DECK))
    obj.rotation_euler=(Vector(aim)-Vector(point)).to_track_quat('-Z','Y').to_euler()


def machine(c,s):
    y=s*1.479;z=1.028
    p=Part(("Port" if s>0 else "Starboard")+"   /   induction compressor",c)
    p.panel((7.686,y,.142),(3.31,1.056,.281),"iron",.144,.019)
    p.panel((7.69,y,.316),(3.244,1.014,.065),"steel",.117,.012)
    for x in (6.502,7.66,8.714):
        p.arc(x,y,z,.413,.55,pi+.387,TAU-.387,.153,"iron",36)
        for k in (-1,1):
            p.arc(x+k*.064,y,z,.531,.56,pi+.4,TAU-.4,.019,"steel",36)
        p.panel((x,y,.445),(.198,.757,.193),"petrol",.075,.019,0)
        for side in (-1,1):
            p.panel((x,y+side*.325,.467),(.16,.093,.239),"steel",.032,.009,1)
            p.disc((x,y+side*.378,.453),1,.038,.014,"iron",n=20)
            p.disc((x,y+side*.389,.453),1,.023,.009,"bright",n=6)
    def collar(x,r,d,m,b=.008):
        p.disc((x,y,z),0,r,d,m,b,64)
    p.turn((0,y,z),0,[(6.239,.377),(6.268,.438),(6.33,.467),(6.5,.475),(6.57,.443),
                       (6.73,.434),(6.77,.421),(8.727,.421),(8.89,.457),(9.25,.394),(9.68,.377)],"iron",80)
    for x,r,d,m in [(6.354,.49,.055,"steel"),(6.446,.495,.09,"shell"),(6.535,.487,.038,"bronze"),
                    (6.631,.47,.063,"steel"),(7.096,.469,.118,"petrol"),(7.219,.477,.059,"steel"),
                    (7.657,.505,.076,"iron"),(7.734,.48,.028,"bronze"),(8.133,.489,.084,"steel"),
                    (8.72,.498,.096,"petrol"),(8.846,.49,.045,"steel"),(9.17,.454,.078,"steel")]:
        collar(x,r,d,m)
    for x in (6.684,7.785,8.278):
        for i in range(9):collar(x+.04*i,.457,.023,"copper" if x!=7.785 else "steel",.003)
    # Enamel fairings are partial shells, leaving the thermal coils exposed.
    for x,d,r in ((7.448,.342,.488),(8.43,.457,.493)):
        p.arc(x,y,z,r-.021,r,-.26,pi+.26,d,"shell",56)
        for u in (-1,1):
            collar(x+u*(d/2-.013),r+.004,.026,"steel",.003)
    # Gasketed service flange, recessed canted vanes and splined nose.
    for x,ri,ro,d,m in [(6.236,.315,.431,.081,"steel"),(6.176,.333,.432,.043,"petrol"),
                         (6.149,.346,.407,.016,"shell"),(6.147,.319,.338,.014,"bronze"),
                         (6.203,.312,.318,.045,"glow")]:
        p.disc((x,y,z),0,ro,d,m,.003,80,ri)
    for i in range(12):
        t=i*TAU/12;v=y+.379*cos(t);w=z+.379*sin(t)
        p.disc((6.139,v,w),0,.009,.008,"iron",.001,8)
    for i in range(27):
        t=TAU*i/27
        rings=[]
        for k in range(7):
            r=.121+.19*k/6
            a=t+.18*(k/6)**1.62
            rings.append([Vector((6.20+dx,y+r*cos(a+dt),z+r*sin(a+dt))) for dx,dt in
                          ((-.031,-.047),(.016,.034),(.016,.049),(-.031,-.032))])
        p.loft(rings[::-1],"steel",False,False)
    p.turn((0,y,z),0,[(6.072,.022),(6.078,.058),(6.097,.095),(6.123,.119),
                      (6.147,.129),(6.21,.13),(6.223,.119),(6.245,.117)],"petrol",56)
    collar(6.157,.133,.014,"bronze",.002)
    collar(6.07,.029,.009,"bright",.002)
    # Insulated feed and return runs anchored to the pressure bulkhead.
    for j in range(2):
        v=y+s*(.20 if j else -.20);h=1.73+.122*j
        p.pipe([(6.494,v,1.432),(6.494,v,h),(9.684,v,h)],.047,"copper" if j else "steel",.166,24)
        for x in (6.90,7.13,8.156,8.256,9.25,9.51):
            p.disc((x,v,h),0,.062,.045,"bronze" if x<7 or x>9.5 else "iron",.005,28)
        for x in (7.54,8.93):
            p.disc((x,v,h),0,.071,.076,"steel",.006,32)
            p.pipe([(x,v,h-.066),(x,v,1.392)],.023,"steel",n=14)
            p.disc((x,v,1.464 if x<8 else 1.422),2,.047,.049,"iron",.004,24)
        p.disc((9.657,v,h),0,.102,.038,"iron",.009,36)
        p.disc((6.494,v,1.501),2,.078,.082,"steel",.01,32)
    # Personnel barrier and a pair of lower manifold pipes.
    v=s*.891
    p.pipe([(6.153,v,.026),(6.153,v,1.012),(9.306,v,1.012),(9.306,v,.026)],.027,"bright",.165,24)
    for x in (6.153,9.306):
        p.disc((x,v,.036),2,.068,.04,"steel")
        p.disc((x,v,.097),2,.041,.076,"iron")
    for x in (6.326,9.054):
        p.panel((x,y-s*.263,.501),(.137,.115,.308),"petrol",.042,.01,0)
        p.disc((x,y-s*.278,.664),1,.044,.096,"steel")
        p.disc((x,y-s*.278,.542),1,.044,.096,"steel")
    for j in range(2):
        p.pipe([(6.326,y-s*.254,.542+.125*j),(6.326,s*.987,.542+.125*j),
                (9.054,s*.987,.542+.125*j),(9.054,y-s*.254,.542+.125*j)],.027,"bronze",.131)
    # Captive closures straddle the split between service covers.
    for x in (7.448,8.43):
        for a in (.49,1.23,pi-1.23,pi-.49):
            p.arc(x,y,z,.484,.511,a-.039,a+.039,.123,"petrol",4)
            p.arc(x,y,z,.508,.52,a-.029,a+.029,.086,"steel",4)
            p.arc(x+.028,y,z,.518,.529,a-.017,a+.017,.022,"bronze",3)
    for i in range(7):
        x=6.383+.433*i
        p.panel((x,s*.942,.151),(.399,.03,.196),"steel",.036,.004,1)
        p.panel((x,s*.923,.151),(.375,.013,.172),"petrol",.032,.003,1)
        for dx in (-.158,.158):
            p.disc((x+dx,s*.912,.156),1,.011,.012,"bright",.001,8)
        for j in range(3):
            p.panel((x,s*.912,.115+j*.036),(.225,.009,.014),"rubber",.006,.002,1,n=2)
    p.link()


def exchanger(c):
    p=Part("Aft pressure casing   /   thermal core",c)
    # The backing faces close the radiused corners of removable liner plates.
    p.panel((9.772,0,1.026),(.012,4.21,2.052),"rubber",.021,.003,0)
    p.panel((9.73,0,1.052),(.083,4.254,2.096),"iron",.175,.009,0)
    for s in (-1,1):
        p.panel((7.612,s*2.093,1.021),(4.269,.018,2.042),"rubber",.016,.003,1)
        p.panel((7.574,s*2.004,.057),(4.195,.063,.114),"steel",.016,.004,1)
        p.panel((9.68,s*1.541,1.034),(.023,1.081,1.928),"body",.127,.006,0)
        p.panel((8.872,s*2.057,1.035),(1.548,.063,2.063),"iron",.116,.019,1)
        p.panel((6.8,s*2.057,1.035),(2.622,.063,2.063),"iron",.116,.019,1)
        for i in range(5):
            x=5.939+.818*i
            p.panel((x,s*2.008,1.01),(.782,.038,1.943),"body",.081,.007,1)
            p.panel((x,s*1.978,1.65),(.622,.017,.355),"petrol",.069,.004,1)
            for j in range(7):
                p.panel((x,s*1.963,1.54+j*.036),(.478,.012,.015),"iron",.007,.002,1,n=2)
    y=0;z=1.037
    p.disc((9.645,0,z),0,.992,.088,"petrol",.018,112)
    for x,r,inner,d,m in ((9.55,.952,.777,.107,"steel"),(9.495,.899,.858,.015,"light"),
                           (9.463,.846,.713,.115,"petrol"),(9.401,.763,.728,.014,"bronze"),
                           (9.528,.708,.535,.044,"rubber"),(9.495,.533,.439,.097,"copper"),
                           (9.423,.51,.446,.05,"steel"),(9.387,.456,.411,.039,"glow")):
        p.disc((x,y,z),0,r,d,m,.005,112,inner)
    for i in range(12):
        t=i*TAU/12
        p.arc(9.447,y,z,.783,.831,t+.005,t+TAU/12-.005,.09,"shell")
        for k in range(5):
            a=t+k*TAU/60
            p.arc(9.479,y,z,.544,.709,a,a+.029,.051,"steel",2)
        for a in (t+.023,t+.098):
            p.disc((9.493,.925*cos(a),z+.925*sin(a)),0,.014,.015,"iron",.002,6)
    p.turn((0,0,z),0,[(9.299,.238),(9.304,.29),(9.32,.352),(9.355,.403),(9.399,.418),(9.605,.418)],"iron",88)
    p.disc((9.294,0,z),0,.223,.021,"steel",.006,64)
    p.disc((9.279,0,z),0,.165,.018,"petrol",.004,64)
    for i in range(6):
        a=i*TAU/6
        p.disc((9.277,.19*cos(a),z+.19*sin(a)),0,.017,.012,"bright",.002,6)
    for s in (-1,1):
        p.pipe([(9.277,.113*s,z-.06),(9.202,.113*s,z-.06),(9.202,.113*s,z+.06),
                (9.277,.113*s,z+.06)],.012,"bronze",.026)
    p.link()


def portal(p,axis,position,centre,width,h,radius,finish,lip,depth=.09):
    """Continuous U-profile lintel, tangent to the straight jambs. No entrance step."""
    half=width*.5
    def point(u,v,z):
        return Vector((position+v,centre+u,z) if axis==0 else (centre+u,position+v,z))
    def arch(wall,d,mat,edge):
        sections=[]
        section=[(edge,-d/2),(0,-d/2+edge),(0,d/2-edge),(edge,d/2),
                 (wall-edge,d/2),(wall,d/2-edge),(wall,-d/2+edge),(wall-edge,-d/2)]
        for side in (-1,1):
            def part(angle,low=False):
                return [point(side*(half-radius+(radius+t)*cos(angle)),v,
                              .018 if low else h-radius+(radius+t)*sin(angle)) for t,v in section]
            if side<0:sections.append(part(0,True))
            segments=[part(i*pi/32) for i in range(17)]
            sections.extend(segments if side<0 else reversed(segments))
            if side>0:sections.append(part(0,True))
        if axis==0:sections.reverse()
        p.loft(sections,mat,False,False)
    arch(.081,depth,finish,.005)
    half+=.014;h+=.014;radius+=.014
    arch(.011,depth+.004,lip,.001)
    half+=.049;h+=.049;radius+=.049
    arch(.008,depth+.005,"bronze",.001)


def canopy(c):
    p=Part("Headliner   /   flush light wells",c)
    p.panel((3.407,.56,2.133),(3.914,6.273,.031),"rubber",.066)
    p.panel((2.18,-3.111,2.139),(1.46,1.065,.045),"body",.025)
    # Four separate pressure liner panels with recessed perimeter luminaires.
    for x,y,a,b,material in [(2.176,-.754,1.404,3.5,"body"),(4.117,-.754,2.409,3.5,"body"),
                              (2.306,2.405,1.651,2.424,"body"),(4.244,2.405,2.159,2.424,"body")]:
        p.panel((x,y,2.097),(a,b,.041),material,.115,.012)
        p.panel((x,y,2.068),(a-.122,b-.154,.019),"iron",.12,.003,2,.041)
        p.panel((x,y,2.057),(a-.151,b-.183,.006),"light",.106,.001,2,.012)
        p.panel((x,y,2.065),(a-.244,b-.284,.021),"shell",.094,.009)
    p.panel((7.561,0,2.091),(4.172,4.062,.038),"iron",.084,.01)
    for i in range(5):
        x=5.955+i*.795
        p.panel((x,0,2.045),(.775,1.876,.051),"steel",.097,.009)
        p.panel((x,0,2.006),(.624,.982,.028),"petrol",.071,.008)
        for j in range(11):
            p.panel((x,(j-5)*.071,1.988),(.472,.027,.013),"iron",.012,.002,n=2)
        for s in (-1,1):
            p.panel((x,s*.739,2.011),(.671,.138,.021),"rubber",.064)
            p.panel((x,s*.739,1.997),(.626,.098,.011),"light",.047)
    p.link()


def floors(c):
    p=Part("Companionway   /   teak sole and sill plates",c)
    for i in range(20):
        y=1.025-i*.18
        p.panel((3.401,y,.009),(3.882,.177,.018),"oak",.004,.002,n=2)
    for i in range(6):
        p.panel((2.178,-2.575-i*.18,.009),(1.431,.177,.018),"oak",.004,.001,n=2)
    for y in (-.80,.80):
        p.panel((3.43,y,.0195),(3.835,.011,.003),"bronze",.005,.0007)
    p.panel((4.09,-2.528,.009),(1.797,.094,.018),"steel",.026)
    p.panel((4.09,-1.724,.022),(1.674,1.408,.009),"rubber",.119)
    p.panel((4.09,-1.724,.029),(1.603,1.335,.006),"grip",.086)
    for i in range(19):
        p.panel((4.09,-2.298+.064*i,.033),(1.442,.019,.003),"rubber",.009,.001,n=3)
    p.panel((7.524,0,.008),(4.321,4.078,.016),"rubber",.071)
    for i in range(6):
        x=5.708+.673*i
        p.panel((x,0,.020),(.661,1.598,.011),"steel",.063,.002)
        p.panel((x,0,.03),(.606,1.533,.013),"grip",.049)
        for s in (-1,1):
            p.panel((x,s*.769,.038),(.508,.013,.005),"glow",.006,.001)
            for v in (-1,1):
                p.disc((x+.267*v,s*.703,.037),2,.012,.004,"iron",.0006,8)
        for u in (-1,1):
            for j in range(7):
                p.panel((x-.209+j*.069,u*.398,.0377),(.017,.451,.0032),"rubber",.008,.0008,n=3)
            # Fold-down latches lie flush with the surrounding anti-slip surface.
            q=x-.223
            p.panel((q,u*.077,.037),(.062,.124,.009),"iron",.026,.003)
            p.panel((q,u*.077,.042),(.052,.108,.004),"rubber",.021,.001)
            p.panel((q,u*.077,.045),(.041,.086,.006),"steel",.014,.001,2,.007)
    p.link()


def lobby(c):
    p=Part("Main access   /   perimeter jambs",c)
    # Aligned to the open pressure collar on the stair cassette.
    for x in (3.067,5.132):
        p.panel((x,-2.535,1.071),(.256,.081,2.112),"petrol",.043,.011,1)
        p.panel((x,-2.488,1.078),(.194,.019,1.942),"body",.067,.006,1)
        p.panel((x,-2.475,1.084),(.044,.009,1.652),"iron",.019,.003,1)
        p.panel((x,-2.466,1.084),(.019,.009,1.546),"light",.009,.002,1)
    for x in (2.06,4.684):
        w=1.139 if x<3 else 1.323
        p.panel((x,1.074,.054),(w,.072,.106),"iron",.023,.004,1)
        p.panel((x,1.035,.096),(w-.042,.013,.012),"bronze",.005,.002,1)
    p.panel((2.921,-3.093,1.059),(.066,1.127,2.092),"petrol",.069,.009,0)
    p.panel((2.163,-3.618,1.054),(1.389,.078,2.071),"iron",.065,.013,1)
    p.panel((2.166,-3.104,.228),(1.388,.942,.419),"oak",.06,.019)
    p.panel((2.166,-3.076,.48),(1.336,.923,.094),"cloth",.093,.029)
    for i in range(3):
        x=1.711+i*.455
        p.panel((x,-3.218,1.317),(.443,.68,1.481),"iron",.043,.011,1)
        p.panel((x,-2.85,1.317),(.423,.056,1.433),"shell",.052,.012,1)
        p.panel((x,-2.815,1.759),(.317,.017,.266),"petrol",.032,.005,1)
        for j in range(5):
            p.panel((x,-2.803,1.679+j*.04),(.251,.009,.015),"steel",.007,.002,1,n=3)
        p.disc((x,-2.807,1.157),1,.059,.031,"steel",.005,36)
        p.disc((x,-2.788,1.157),1,.047,.009,"rubber",.003,36)
        p.pipe([(x,-2.787,1.126),(x,-2.75,1.126),(x,-2.75,1.188),(x,-2.787,1.188)],.008,"bronze",.015)
        p.panel((x,-2.618,.24),(.401,.031,.321),"petrol",.042,.009,1)
        p.panel((x,-2.598,.341),(.239,.014,.024),"bronze",.011,.004,1)
    p.link()

    p=Part("Engine room   /   acoustic door pocket",c)
    for s,end in ((-1,2.578),(1,3.625)):
        p.panel((5.424,s*(end+.884)/2,1.059),(.122,end-.884,2.107),"iron",.031,.009,0)
        if s<0:
            p.panel((5.351,-1.737,1.055),(.035,1.442,1.937),"shell",.109,.008,0)
            p.panel((5.316,-1.737,1.071),(.039,1.278,1.751),"petrol",.115,.008,0)
            p.panel((5.284,-1.737,1.186),(.031,1.111,1.213),"oak",.096,.009,0)
            # Continuous brushed rail, wall saddles and jacket hooks.
            p.pipe([(5.291,-2.178,.946),(5.193,-2.178,.946),(5.193,-1.294,.946),
                    (5.291,-1.294,.946)],.019,"bright",.063)
            for i in range(4):
                v=-2.105+.244*i
                p.disc((5.259,v,1.664),0,.041,.021,"iron")
                p.pipe([(5.25,v,1.664),(5.172,v,1.664),(5.172,v,1.727)],.014,"bronze",.032)
                p.disc((5.172,v,1.727),2,.019,.009,"bronze")
        p.panel((5.504,s*1.456,1.037),(.044,1.003,1.938),"body",.067,.006,0)
        p.pipe([(5.51,s*1.124,.412),(5.628,s*1.124,.412),(5.628,s*1.124,1.612),
                (5.51,s*1.124,1.612)],.022,"steel",.077)
    portal(p,0,5.424,0,1.629,2.024,.163,"petrol","light",.157)
    p.panel((5.425,0,2.108),(.12,1.782,.025),"iron",.009,.003,0)
    p.link()


def suite(c):
    p=Part("Washroom   /   watertight pocket and liner",c)
    # The entry is left open. Slim parked stiles sit in the side returns.
    p.panel((3.414,3.621,1.056),(3.871,.064,2.098),"iron",.051,.013,1)
    p.panel((1.527,2.376,1.055),(.112,2.433,2.096),"iron",.066,.016,0)
    p.panel((1.6,2.376,1.067),(.034,2.319,1.987),"body",.095,.008,0)
    for u,w in ((2.286,1.296),(3.54,1.165),(4.736,1.182)):
        p.panel((u,3.562,1.062),(w,.054,2.056),"shell" if w>1.25 else "oak",.047,.013,1)
    p.panel((5.336,2.375,1.056),(.05,2.325,2.038),"shell",.059,.008,0)
    p.panel((3.451,2.369,.013),(3.719,2.454,.026),"body",.049,.007)
    for x,w in ((2.028,1.103),(4.702,1.319)):
        p.panel((x,1.15,1.067),(w,.131,2.092),"iron",.029,.009,1)
        p.panel((x,1.068,1.07),(w-.093,.043,1.993),"shell",.069,.009,1)
        p.panel((x,1.236,1.07),(w-.11,.042,1.971),"body",.056,.007,1)
        p.panel((x,1.037,.257),(w-.175,.027,.194),"petrol",.035,.008,1)
        for i in range(4):
            p.panel((x,1.019,.207+.033*i),(w-.275,.012,.012),"iron",.006,.001,1,n=3)
        p.panel((x,1.035,1.748),(w-.25,.023,.436),"oak",.057,.006,1)
        p.panel((x,1.017,1.748),(w-.339,.03,.354),"petrol",.041,.007,1,.022)
    portal(p,1,1.15,3.31,1.329,2.027,.159,"petrol","light",.161)
    p.panel((3.31,1.15,2.11),(1.493,.122,.023),"iron",.01,.003,1)
    for s in (-1,1):
        x=3.31+s*.645
        p.panel((x,1.151,.972),(.042,.063,1.898),"steel",.018,.005,1)
        p.panel((x-s*.023,1.15,1.002),(.006,.051,1.847),"rubber",.002,.0007,0)
    p.link()
    # Continuous formed returns seal all wall-to-sole interfaces. The brass
    # rubbing strip can be removed without disturbing the underlying liner.
    p=Part("Washroom   /   continuous coved upstand",c)
    for x in (1.624,5.299):
        p.panel((x,2.361,.053),(.052,2.428,.106),"body",.016,.009,1)
        p.panel((x,2.361,.102),(.054,2.428,.014),"bronze",.006,.002,1)
        p.panel((x,3.525,1.058),(.052,.047,2.041),"bronze",.022,.006,2)
    for x,w,y in ((3.459,3.667,3.521),(2.113,.974,1.245),(4.655,1.294,1.245)):
        p.panel((x,y,.057),(w,.051,.108),"body",.017,.008,0)
        p.panel((x,y,.108),(w,.053,.011),"bronze",.005,.002,0)
    p.panel((3.316,1.149,.016),(1.303,.091,.029),"steel",.029,.004,2)
    p.panel((3.316,1.148,.031),(1.28,.019,.004),"rubber",.009,.001,2)
    p.panel((5.302,2.397,1.066),(.019,2.116,1.751),"bronze",.116,.002,0,.008)
    p.panel((5.302,2.397,1.066),(.018,2.073,1.708),"body",.102,.003,0,.013)
    # Flush return grille under the vanity.
    p.disc((3.552,2.834,.027),2,.088,.006,"steel",.002,48)
    p.disc((3.552,2.834,.03),2,.071,.003,"iron",.001,48)
    for i in range(-4,5):
        length=2*(.073**2-(i*.015)**2)**.5
        p.panel((3.552,2.834+i*.015,.032),(length,.008,.003),"bright",.003,.0005,n=2)
    p.link()


def shower(c):
    p=Part("Washroom   /   teak grate and wet screen",c)
    p.panel((2.278,2.439,.03),(1.258,2.111,.008),"iron",.061,.008)
    for i in range(20):
        p.panel((2.276,1.472+i*.096,.043),(1.144,.088,.018),"oak",.02,.005,n=3)
    p.panel((2.276,3.399,.039),(1.14,.091,.012),"steel",.019,.002)
    for i in range(23):
        p.panel((1.75+i*.048,3.399,.046),(.02,.062,.003),"rubber",.009,.001,n=2)
    p.panel((2.944,2.836,1.014),(.018,1.394,1.928),"glass",.058,.003,0)
    p.panel((2.944,2.836,.047),(.047,1.389,.04),"bronze",.019,.004,2)
    p.panel((2.944,3.508,1.02),(.044,.048,1.927),"bronze",.019,.005)
    p.panel((2.944,2.151,1.012),(.023,.023,1.817),"bright",.01,.003)
    p.link()
    p=Part("Washroom   /   rain rose and thermostatic mixer",c)
    x=2.296
    for z in (1.257,1.741):
        p.disc((x,3.519,z),1,.051,.034,"bronze",.006,36)
        p.disc((x,3.483,z),1,.022,.057,"bright",.004,32)
    p.pipe([(x,3.444,1.119),(x,3.444,2.026),(x,2.912,2.026),
            (x,2.912,1.979)],.017,"bright",.091,24)
    p.turn((x,2.912,1.978),2,[(-.012,.172),(-.008,.18),(.005,.18),(.013,.166),
                                (.019,.091),(.029,.04),(.038,.026)],"bronze",72)
    p.disc((x,2.912,1.966),2,.169,.008,"petrol",.003,64)
    for k in range(1,6):
        for j in range(5*k):
            t=TAU*j/(5*k)+.141*k
            p.disc((x+.029*k*cos(t),2.912+.029*k*sin(t),1.961),2,.0038,.004,"bright",.0008,10)
    p.panel((x,3.506,1.109),(.448,.064,.214),"petrol",.079,.009,1)
    for s in (-1,1):
        v=x+s*.141
        p.disc((v,3.475,1.104),1,.057,.019,"bronze")
        p.disc((v,3.445,1.104),1,.045,.046,"steel",.005)
        p.disc((v,3.414,1.104),1,.043,.021,"bright",.005)
        p.disc((v,3.401,1.104),1,.035,.004,"petrol")
        p.panel((v,3.396,1.126),(.004,.007,.02),"milk",.001,.0005,1)
    p.disc((x,3.460,1.11),1,.036,.073,"bright")
    p.pipe([(1.875,3.536,.693),(1.875,3.411,.693),(1.875,3.411,1.697),
            (1.875,3.536,1.697)],.018,"bronze",.069,24)
    p.link()


def porcelain(c):
    p=Part("Washroom   /   floating vanity",c)
    x=3.552
    p.panel((x,3.278,.515),(.946,.524,.509),"petrol",.106,.024)
    p.panel((x,3.275,.783),(.993,.539,.034),"bronze",.115,.004)
    p.panel((x,3.25,.815),(1.024,.568,.039),"milk",.123,.01)
    for z in (.412,.632):
        p.panel((x,3.008,z),(.749,.024,.206),"oak",.04,.006,1)
        p.panel((x,2.984,z+.061),(.401,.027,.023),"bronze",.01,.004,1)
    p.panel((x,3.159,.252),(.718,.173,.019),"glow",.045,.004)
    y=3.246
    p.turn((x,y,0),2,[(.833,.142),(.842,.18),(.857,.219),(.883,.26),(.922,.293),
                       (.954,.305),(.962,.304),(.966,.298),(.965,.289),(.952,.28),
                       (.922,.266),(.895,.226),(.878,.167),(.872,.096),(.87,.039),(.864,.035)],
                      "milk",80,False,.65)
    p.disc((x,y,.869),2,.041,.008,"rubber")
    p.disc((x,y,.874),2,.034,.008,"bright")
    p.disc((x,3.506,1.101),1,.052,.061,"bronze",.008)
    p.pipe([(x,3.487,1.101),(x,3.257,1.101),(x,3.257,1.044)],.017,"bright",.052,24)
    p.disc((x,3.257,1.043),2,.018,.012,"steel",.002)
    for s in (-1,1):
        v=x+s*.19
        p.disc((v,3.52,1.103),1,.048,.032,"bronze",.004)
        p.disc((v,3.485,1.103),1,.033,.04,"bright",.003)
        p.pipe([(v,3.469,1.103),(v+s*.058,3.469,1.103)],.011,"steel",n=14)
    # Recessed mirror, rolled brass edge and indirect lamp.
    p.disc((x,3.505,1.538),1,.383,.064,"bronze",.012,88)
    p.disc((x,3.47,1.538),1,.363,.012,"light",.002,88,.343)
    p.disc((x,3.465,1.538),1,.339,.016,"mirror",.005,88)
    p.link()

    p=Part("Washroom   /   vacuum head, bowl and flush plate",c)
    x=4.647;y=3.115
    p.turn((x,0,.304),1,[(3.233,.123),(3.302,.124),(3.351,.108),(3.41,.106),
                          (3.464,.119),(3.502,.142),(3.523,.144)],"milk",56,False,1.28)
    p.disc((x,3.525,.304),1,.15,.024,"steel",.004,56,0,1.33)
    # The wall-hung bowl tapers toward the trap and has a real inner surface.
    p.turn((x,y,0),2,[(.151,.105),(.156,.128),(.182,.155),(.221,.177),(.289,.201),
                       (.361,.214),(.394,.212),(.404,.205),(.408,.198),(.404,.179),
                       (.39,.172),(.34,.168),(.29,.148),(.266,.119),(.253,.085),
                       (.249,.043),(.23,.027)],"milk",72,False,1.33)
    for dx in (-.099,.099):
        p.disc((x+dx,y+.215,.428),0,.03,.065,"bright",.005)
    p.turn((x,y,0),2,[(.415,.177),(.415,.2),(.418,.211),(.428,.213),(.44,.201),
                       (.445,.182),(.441,.157),(.43,.15),(.418,.15)],"milk",72,True,1.292)
    p.turn((x,y,0),2,[(.45,.204),(.455,.21),(.467,.205),(.475,.187),(.478,.14),
                       (.48,.064)],"milk",72,False,1.292)
    p.panel((x,3.517,.954),(.37,.037,.178),"steel",.047,.006,1)
    p.panel((x,3.493,.954),(.348,.014,.156),"petrol",.042,.005,1)
    for dx,r in ((-.052,.047),(.067,.033)):
        p.disc((x+dx,3.482,.954),1,r,.011,"bronze",.003)
        p.disc((x+dx,3.474,.954),1,r-.006,.006,"bright",.002)
    # Continuous perimeter handhold, with two wall shoulders per return.
    p.pipe([(5.32,2.485,.771),(5.198,2.485,.771),(5.198,3.239,.771),
            (5.32,3.239,.771)],.018,"bronze",.067)
    for v in (2.485,3.239):
        p.disc((5.299,v,.771),0,.041,.025,"steel")
    p.link()


def towel(c):
    p=Part("Washroom   /   rail, folded hand towel and binding",c)
    p.pipe([(5.321,1.434,1.39),(5.154,1.434,1.39),(5.154,2.271,1.39),
            (5.321,2.271,1.39)],.018,"bronze",.084,24)
    for v in (1.434,2.271):
        p.disc((5.297,v,1.39),0,.049,.031,"steel",.004,28)
    # Develop the weave over a semicircular cross-section, then let the two
    # drops relax independently. Thickness turns back along both short hems.
    path=[(0,.452*(1-i/30)) for i in range(30)]
    path+=[(i*pi/24,0) for i in range(25)]
    path+=[(pi,.601*i/36) for i in range(1,37)]
    rings=[]
    for a,length in path:
        strip=[]
        for side in (1,-1):
            for i in (range(49) if side>0 else range(48,-1,-1)):
                u=i/48
                s=length/.601
                wave=.9*sin(6*pi*u+.11)+.36*sin(13*pi*u+4.2*s)+.1*sin(24*pi*u)
                r=.021+.003*side+.022*s*(1.15+.78*wave)
                x=5.154+cos(a)*r
                y=1.854+(u-.5)*(.465-.013*s)+.009*s*sin(7*u)
                z=1.39+sin(a)*r-length-.018*s*sin(pi*u)
                strip.append((x,y,z))
        rings.append(strip)
    p.loft(rings,"cloth")
    n=len(rings[0])
    p.keys.append("body")
    for i in (1,3,len(path)-3,len(path)-6):
        for j in range(n):p.mat[-(len(path)-1-i)*n-2+j]=len(p.keys)-1
    p.link()


def build():
    finishes()
    parent=child(bpy.context.collection,"Kestrel   /   Aft accommodations")
    machinery=child(parent,"Machinery   /   access bay")
    wash=child(parent,"Washroom   /   water recovery")
    lobby_c=child(parent,"Companionway   /   pressure locks")
    roof=child(parent,"Engineering canopy")
    lights=child(parent,"Engineering practical lights")
    canopy(roof)
    floors(lobby_c)
    lobby(lobby_c)
    suite(wash)
    shower(wash)
    porcelain(wash)
    towel(wash)
    for s in (-1,1):machine(machinery,s)
    exchanger(machinery)
    for s in (-1,1):
        light(lights,"Compressor grazing strip",(7.474,s*.706,1.97),(7.55,s*1.401,.932),
              52,2.98,.113,(1,.75,.528))
        light(lights,"Service downlight",(6.025,s*.685,1.96),(6.51,s*1.55,.713),24,.51,.21)
    light(lights,"Core inspection beam",(8.364,0,1.93),(9.52,0,1.02),29,1.218,.203)
    light(lights,"Teak entry cove",(3.65,-.448,2.018),(3.73,-.433,.005),87,2.57,1.88)
    light(lights,"Outboard threshold",(4.092,-2.197,2.008),(4.09,-2.865,.19),33,1.53,.215)
    light(lights,"Companionway bounce",(3.712,-.448,2.014),(3.442,1.15,1.272),26,1.66,.5)
    light(lights,"Shower ceiling",(2.249,2.093,1.935),(2.32,3.042,.449),33,.896,.835)
    light(lights,"Washroom ceiling",(4.036,2.32,2.021),(4.017,3.039,.593),40,1.59,.951)
    light(lights,"Vanity ring",(3.552,3.434,1.531),(3.552,2.433,.896),7,.534,.534)
    return parent
