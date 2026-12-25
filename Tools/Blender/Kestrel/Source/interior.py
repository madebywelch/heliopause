"""Kestrel interior. Metres, X aft, Y athwartships, Z up from the salon sole."""
import bpy
from math import sin, cos, pi, radians, sqrt, exp, copysign, atan2
from mathutils import Matrix, Vector as V
from random import Random

DECK = 2.25
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
I = Matrix.Identity(3)
AX = Matrix(((0, 0, 1), (1, 0, 0), (0, 1, 0)))   # face aft
AY = Matrix(((1, 0, 0), (0, 0, -1), (0, 1, 0)))  # face across
FORE = Matrix.Rotation(pi, 3, 'Z') @ AX
TAU = 2*pi
M = {}


def rgb(hexcode):
    return tuple((int(hexcode[i:i+2], 16)/255)**2.2 for i in (0, 2, 4)) + (1,)


def finish(name, tone, rough=.42, metal=.0, tint=None, grain=None, relief=.0003, glow=0):
    m = bpy.data.materials.new('Kestrel cabin | '+name)
    M[name] = m
    m.use_nodes = True
    m.diffuse_color = rgb(tone)
    nt = m.node_tree
    shader = nt.nodes.get('Principled BSDF')
    base = shader.inputs
    base['Base Color'].default_value = rgb(tone)
    base['Roughness'].default_value = rough
    base['Metallic'].default_value = metal
    if glow:
        base['Emission Color'].default_value = rgb(tone)
        base['Emission Strength'].default_value = glow
    if grain:
        tex = nt.nodes.new('ShaderNodeTexCoord')
        scale = nt.nodes.new('ShaderNodeVectorMath')
        scale.operation = 'MULTIPLY'
        scale.inputs[1].default_value = grain
        noise = nt.nodes.new('ShaderNodeTexNoise')
        noise.inputs['Scale'].default_value = 1
        noise.inputs['Detail'].default_value = 4
        noise.inputs['Roughness'].default_value = .68
        nt.links.new(tex.outputs['Object'], scale.inputs[0])
        nt.links.new(scale.outputs[0], noise.inputs['Vector'])
        if tint:
            ramp = nt.nodes.new('ShaderNodeValToRGB')
            for stop, v, c in zip(ramp.color_ramp.elements, (.24, .76), (tone, tint)):
                stop.position = v
                stop.color = rgb(c)
            nt.links.new(noise.outputs['Fac'], ramp.inputs[0])
            nt.links.new(ramp.outputs[0], base['Base Color'])
        bump = nt.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = .27
        bump.inputs['Distance'].default_value = relief
        nt.links.new(noise.outputs['Fac'], bump.inputs['Height'])
        nt.links.new(bump.outputs[0], base['Normal'])


def palette():
    finish('Ebony', '1a1c1d', .46, .13)
    finish('Enamel', 'e4dac7', .32, .1)
    finish('Glaze', '17272e', .16, .52)
    finish('Smoked', '304044', .29, .52)
    finish('Pewter', '787c7d', .29, .82)
    finish('Bronze', 'cb9962', .28, .76)
    finish('Aluminium', 'c6c8c8', .19, .86)
    finish('Copper', 'c45b33', .5, .26)
    finish('Ash', '785037', .38, .06, 'b68657', (1.6, 72, 14))
    finish('Walnut', '573421', .4, .03, '966240', (65, 38, 1.08))
    finish('Floor', '705039', .44, .06, '94745a', (1.3, 53, 8))
    finish('Headlining', 'c1baa9', .73, .01, 'e0dac9', (340, 220, 140))
    finish('Charcoal hide', '282928', .56, 0, '45423d', (345, 302, 345))
    finish('Cognac', '593a2d', .52, 0, '915d42', (330, 315, 330))
    finish('Cashmere', 'c2a888', .81, 0, 'e6dcc8', (185, 201, 242), .0007)
    finish('Linen', 'd6cab5', .95, 0, 'fff4d9', (197, 215, 248), .0009)
    finish('Atlantic', '214b50', .78, 0, '477773', (158, 230, 140), .00075)
    finish('Wool', '564d41', .87, 0, '807161', (160, 175, 222), .001)
    finish('Graphite', '313536', .67, .03, '434647', (190, 160, 120), .0006)
    finish('Porcelain', 'e4d9c4', .27, 0, 'fff9e2', (6, 12, 4))
    finish('Moss', '28432b', .47, 0, '657a33', (75, 92, 106))
    finish('Fern', '54752d', .43, 0, '9aa549', (75, 92, 106))
    finish('Light', 'ffcb88', .47, glow=5.4)
    finish('Night light', 'ffb66a', .52, glow=1.7)
    finish('Cove', 'ffba71', .4, glow=14)


class Fixture:
    """Keep each built-in assembly independently selectable in the source model."""
    def __init__(self, label, collection):
        self.label, self.collection = label, collection
        self.points, self.faces, self.shading, self.materials = [], [], [], {}

    def face(self, indices, mat, smooth=True):
        self.faces.append(indices)
        self.shading.append((self.materials.setdefault(mat, len(self.materials)), smooth))

    def skin(self, rows, mat, caps=True, closed=False, smooth=True):
        n, m = len(rows), len(rows[0])
        first = len(self.points)
        for row in rows:
            self.points.extend(row)
        for i in range(n-1+int(closed)):
            a, b = first+i*m, first+(i+1)%n*m
            for j in range(m):
                k = (j+1)%m
                self.face((a+j, a+k, b+k, b+j), mat, smooth)
        if caps and not closed:
            self.face(tuple(range(first+m-1, first-1, -1)), mat, False)
            self.face(tuple(range(first+(n-1)*m, first+n*m)), mat, False)

    def flush(self):
        mesh = bpy.data.meshes.new(self.label)
        mesh.from_pydata(self.points, [], self.faces)
        for name in self.materials:
            mesh.materials.append(M[name])
        for face, (index, smooth) in zip(mesh.polygons, self.shading):
            face.material_index = index
            face.use_smooth = smooth
        mesh.update()
        ob = bpy.data.objects.new(self.label, mesh)
        ob.location.z = DECK
        self.collection.objects.link(ob)
        return ob

    def panel(self, p, dims, mat, radius=.035, bevel=.005, q=I, steps=6):
        p = V(p)
        w, h, d = [v*.5 for v in dims]
        r = min(radius, .995*w, .995*h)
        b = min(.98*r, .98*d, bevel)
        path = []
        for i, (a, c) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
            for j in range(steps+1):
                t = .5*pi*(i+j/steps)
                path.append(((w-r)*a,(h-r)*c,cos(t),sin(t)))
        rows = []
        for s in (-1,1):
            for t in ((-pi/2,-pi/3,-pi/6,0) if s<0 else (0,pi/6,pi/3,pi/2)):
                rr, z = r-b*(1-cos(t)), s*(d-b)+b*sin(t)
                row = [p+q@V((x+u*rr,y+v*rr,z)) for x,y,u,v in path]
                rows.append(row)
        self.skin(rows, mat)

    def turned(self, p, profile, mat, q=I, n=36, closed=False):
        p = V(p)
        axes = [(cos(TAU*i/n),sin(TAU*i/n)) for i in range(n)]
        self.skin([[p+q@V((r*c,r*s,z)) for c,s in axes] for r,z in profile],
                  mat, closed=closed)

    def disc(self, p, r, h, mat, q=I, n=32, b=.002):
        b = min(b,.43*h,.44*r)
        self.turned(p, ((r-b,-h/2),(r-.25*b,-h/2+.23*b),(r,-h/2+b),
                        (r,h/2-b),(r-.25*b,h/2-.23*b),(r-b,h/2)), mat,q,n)

    def rod(self, path, r, mat, closed=False, sides=10):
        path = [V(p) for p in path]
        count = len(path)
        if isinstance(r,(int,float)):
            r = [r]*count
        rows, u = [], None
        for i,center in enumerate(path):
            a = path[(i-1)%count] if closed or i else center
            b = path[(i+1)%count] if closed or i+1<count else center
            axis = (b-a).normalized()
            if u is None:
                u = axis.cross(Z if abs(axis.z)<.92 else X).normalized()
            v = axis.cross(u).normalized()
            u = v.cross(axis)
            rows.append([center+r[i]*(cos(TAU*j/sides)*u+sin(TAU*j/sides)*v) for j in range(sides)])
        self.skin(rows,mat,closed=closed)

    def arc(self, a,b,c,d,r,mat,n=16):
        a,b,c,d = map(V,(a,b,c,d))
        ts = [i/n for i in range(n+1)]
        self.rod([a*(1-t)**3+3*t*(1-t)**2*b+3*t*t*(1-t)*c+d*t**3 for t in ts],r,mat)

    def pillow(self, p, dims, mat, trim, q=I, kind=0):
        # Rounded tensioned perimeter, soft crown, seam piping and near-edge gathers.
        p = V(p)
        a,b,c = (v/2 for v in dims)
        def power(x,n):
            return copysign(abs(x)**n,x)
        def ring(phi):
            row = []
            lift = power(sin(phi),.56)
            for i in range(72):
                t = i*TAU/72
                spread = power(cos(phi),.40)
                x,y = power(cos(t),.44)*spread,power(sin(t),.44)*spread
                if kind:
                    x *= 1+.024*sin(3*y+1.6*kind)
                    y *= 1+.022*sin(4*x+2.3*kind)
                gather = .002*(sin(32*t+4*phi)+.6*cos(49*t-3*phi))*exp(-2*phi*phi)
                z = c*lift*(1-.08*x*x-.06*y*y)+gather
                row.append(p+q@V((x*a,y*b,z)))
            return row
        phis = [-pi/2+.0001]+[(j-9)*pi/18 for j in range(1,18)]+[pi/2-.0001]
        self.skin([ring(t) for t in phis],mat)
        self.rod(ring(.045),.0034,trim,True,8)


def width(x):
    pairs = [(-11.65,1.44),(-10.6,2.30),(-9,2.84),(-7,3.25),(-4,3.59),(-1,3.70),(1.45,3.7)]
    for (a,m),(b,n) in zip(pairs,pairs[1:]):
        if x<b:
            return m+(n-m)*(x-a)/(b-a)
    return 3.7


def rotate(axis,angle):
    return Matrix.Rotation(radians(angle),3,axis)


def deck(group):
    f = Fixture("Salon | Quarter-sawn sole",group)
    # Planks end on the actual envelope, inset from the panoramic sill.
    for i in range(-19,20):
        y = i*.18
        lo,hi = -11.65,1.36
        for _ in range(12):
            m = (lo+hi)/2
            if width(m)<abs(y)+.168: lo=m
            else: hi=m
        start = hi
        while start<1.31:
            end = min(1.36,start+3.02+.45*sin(21*i+start))
            f.panel(((start+end)/2,y,.009), (end-start-.002,.178,.018), 'Floor',.004,.002,steps=2)
            start=end
    # Resilient runner under the helm and a separate woven salon inlay.
    for x,y,w,h,mat in ((-9.415,0,2.817,4.43,'Graphite'),(-3.36,-1.58,3.85,2.46,'Wool')):
        f.panel((x,y,.022),(w,h,.009),'Ebony',.36,.003)
        f.panel((x,y,.028),(w-.055,h-.055,.007),mat,.338,.002)
    f.flush()


def helm(group):
    f = Fixture("Bridge | Swept composite fascia",group)
    chord = [-2.36+4.72*i/88 for i in range(89)]
    def line(y):
        return -9.94+.127*y*y
    def loft(profile,mat):
        rows = []
        for y in chord:
            k = max(0,(abs(y)-2.18)/.18)
            rows.append([(line(y)+x*(1-.075*k*k),y,z-.036*k*k) for x,z in profile])
        f.skin(rows, mat)
    loft([(-.389,.62),(-.409,.654),(-.416,.725),(-.40,.763),(-.251,.786),
          (.224,.782),(.279,.766),(.291,.722),(.275,.681),(.093,.596),(-.344,.596)], 'Enamel')
    loft([(-.408,.729),(-.42,.744),(-.418,.774),(-.389,.801),(.262,.801),
          (.294,.785),(.304,.773),(.298,.748),(.28,.738)],'Charcoal hide')
    loft([(.28,.694),(.299,.703),(.302,.728),(.295,.733),(.279,.734)],'Ash')
    f.rod([(line(y)+.302-.036*max(0,(abs(y)-2.18)/.18)**2,y,.737-.036*max(0,(abs(y)-2.18)/.18)**2) for y in chord],.0024,'Bronze')
    f.rod([(line(y)+.237,y,.669-.036*max(0,(abs(y)-2.18)/.18)**2) for y in chord],.004,'Night light')
    for y in (0,-1.77,1.77):
        x=line(y)
        f.panel((x-.11,y,.056),(.84,.255,.049),'Ebony',.096,.014)
        # Reversed cantilever puts the knee space clear of the central yoke.
        post = [(x-.296,y,.065),(x-.297,y,.129),(x-.265,y,.20),(x+.011,y,.555),(x+.018,y,.614)]
        f.rod(post,[.082,.075,.071,.072,.087],'Pewter',sides=20)
        f.rod([V(a)-X*.071 for a in post],.025,'Ebony',sides=14)
    for side in (-1,1):
        # The displays are dark at berth. Etched scales, recesses and hand
        # controls survive even at zero bus power.
        for offset,w,h in ((-.48,.349,.219),(0,.544,.241),(.48,.349,.219)):
            y=side*(.9+offset)
            turn=rotate('Z',-atan2(.254*y,1)*180/pi)
            q=turn@rotate('Y',-21)@AX
            origin=V((line(y)+.056,y,.910))
            f.panel(origin,(w,h,.069),'Pewter',.032,.014,q)
            f.panel(origin+q@Z*.032,(w-.012,h-.012,.018),'Ebony',.026,.008,q)
            f.panel(origin+q@Z*.041,(w-.038,h-.040,.004),'Glaze',.014,.0018,q)
            for s in (-1,1):
                f.disc(origin+q@V((s*(w*.5-.016),-.5*h+.016,.042)),.0034,.003,'Aluminium',q,14,.0006)
            f.panel(origin+q@V((.5*w-.054,-h*.5+.012,.042)),(.025,.003,.002),'Night light',.001,.0005,q,3)
            f.panel(origin+q@V((0,h*.5-.004,.022)),(w+.008,.016,.119),'Charcoal hide',.007,.005,q)
        # Twin foot controls articulated on a single sprung spindle.
        y=side*.90
        x=line(y)+.115
        f.panel((x,y,.060),(.483,.533,.05),'Pewter',.058,.013)
        f.panel((x,y,.090),(.431,.497,.024),'Graphite',.043,.008)
        f.rod([(x-.113,y-.231,.148),(x-.113,y+.231,.148)],.018,'Aluminium')
        for j in (-1,1):
            q=rotate('Y',-38)@AX
            cp=V((x-.152,y+.133*j,.229))
            f.panel(cp,(.131,.217,.032),'Ebony',.027,.008,q)
            for l in range(-3,4):
                f.panel(cp+q@V((0,.025*l,.017)),(.098,.010,.005),
                        'Pewter',.004,.002,q,steps=3)
    # Precision compass on the axis of the forward brow.
    f.disc((-9.916,0,.823),.152,.053,'Ebony',n=64,b=.009)
    f.disc((-9.916,0,.851),.137,.008,'Bronze',n=64)
    f.disc((-9.916,0,.856),.126,.006,'Smoked',n=64)
    origin=V((-9.916,0,.861))
    for j in range(36):
        q=rotate('Z',10*j)
        f.panel(origin+q@X*.11,(.018 if j%3==0 else .009,.0024,.001),
                'Enamel',.001,.0004,q,steps=2)
    f.rod([origin-X*.080,origin,origin+X*.077],[.001,.006,.001],'Copper')
    f.disc(origin+Z*.003,.009,.007,'Aluminium')
    # Keep the brow well below the sightline without lowering the pedal box.
    f.points = [(x,y,z-min(.073,max(0,z-.36)*.28)) for x,y,z in f.points]
    f.flush()


def flight_seat(group,side):
    base=V((-8.83,.91*side,0))
    f=Fixture("Bridge | "+("Starboard" if side<0 else "Port")+" suspension chair",group)
    for j in (-1,1):
        foot=base+Y*.207*j
        f.panel(foot+Z*.051,(.948,.075,.039),'Pewter',.026,.009)
        f.panel(foot+Z*.070,(.868,.036,.009),'Ebony',.015,.002)
        f.panel(foot+Z*.086,(.504,.048,.035),'Aluminium',.02,.008)
    f.panel(base+Z*.125,(.545,.524,.064),'Ebony',.091,.018)
    f.turned(base,[(.20,.150),(.20,.167),(.192,.18),(.135,.199),(.118,.217),
                   (.112,.298),(.145,.333),(.214,.360),(.215,.404)],'Pewter',n=64)
    f.disc(base+Z*.253,.125,.064,'Ebony',n=60)
    f.disc(base+Z*.283,.127,.005,'Bronze',n=60)
    f.panel(base+Z*.403,(.652,.643,.089),'Smoked',.153,.034)
    f.pillow(base+V((-.029,0,.488)),(.609,.565,.134),'Cognac','Cashmere')
    # An uninterrupted wrap from the hip restraint to the head restraint.
    outline=[(.395,.107,.270,.249),(.409,.103,.302,.257),(.47,.085,.331,.274),
             (.58,.079,.337,.278),(.727,.070,.318,.3),(.887,.061,.309,.329),
             (1.04,.061,.335,.362),(1.107,.054,.327,.377),(1.167,.055,.252,.395),
             (1.25,.054,.232,.408),(1.302,.053,.220,.410),(1.333,.048,.199,.41),
             (1.35,.035,.166,.41),(1.357,.018,.121,.410)]
    shell=[]
    for z,w,h,x in outline:
        row=[]
        for i in range(56):
            t=TAU*i/56
            u=copysign(abs(sin(t))**.68,sin(t))
            v=copysign(abs(cos(t))**.68,cos(t))
            row.append(base+V((x+w*v-.079*u*u,h*u,z)))
        shell.append(row)
    f.skin(shell,'Smoked')
    f.rod(shell[2],.006,'Aluminium',True)
    for j in (-1,1):
        edge=[row[14 if j>0 else 42] for row in shell[1:-1]]
        f.rod(edge,.0037,'Bronze')
        f.rod([p+V((.034,-.021*j,0)) for p in edge[2:-2]],.012,'Pewter',sides=12)
        f.pillow(base+V((.148,j*.244,.84)),(.116,.531,.140),
                 'Charcoal hide','Cognac',rotate('Y',12)@FORE)
    for z,h,x,w in ((.625,.170,.181,.397),(.829,.245,.213,.422),
                    (1.042,.173,.251,.451),(1.241,.181,.307,.380)):
        f.pillow(base+V((x,0,z)),(w,h,.137),'Charcoal hide','Cognac',rotate('Y',12)@FORE)
    # A recess on the back gives access to the two shoulder anchor points.
    q=rotate('Y',11)@AX
    p=base+V((.404,0,.986))
    f.panel(p,(.351,.243,.027),'Pewter',.047,.010,q)
    f.panel(p+q@Z*.012,(.332,.223,.015),'Charcoal hide',.038,.006,q)
    for j in (-1,1):
        f.panel(p+q@V((j*.106,.055,.022)),(.088,.034,.020),'Ebony',.015,.006,q)
        f.rod([p+q@V((j*.106-.031,.055,.032)),p+q@V((j*.106+.031,.055,.032))],.008,'Bronze')
        arm=base+Y*(j*.351)
        f.arc(arm+V((.139,0,.428)),arm+V((.237,0,.478)),
              arm+V((.170,0,.614)),arm+V((.071,0,.678)),.027,'Pewter')
        f.disc(arm+V((.14,0,.449)),.052,.107,'Ebony',AY)
        f.disc(arm+V((.14,j*.055,.449)),.036,.006,'Aluminium',AY)
        f.panel(arm+V((-.09,0,.669)),(.535,.112,.061),'Smoked',.054,.023)
        f.pillow(arm+V((-.018,0,.710)),(.346,.102,.062),'Charcoal hide','Cognac')
        ctl=arm+V((-.277,0,.695))
        if j==1:
            f.disc(ctl,.047,.016,'Ebony')
            for i in range(4):
                f.disc(ctl+Z*(.009+i*.008),.041-.004*i,.011,'Graphite',n=20,b=.003)
            f.rod([ctl+V((0,0,.03)),ctl+V((-.007,0,.067)),ctl+V((-.029,0,.125)),
                   ctl+V((-.022,0,.157))],[.019,.018,.022,.027],'Charcoal hide',sides=16)
            f.disc(ctl+V((-.022,0,.157)),.025,.012,'Ebony')
            f.disc(ctl+V((-.014,.009,.166)),.009,.008,'Copper',n=16)
        else:
            f.panel(ctl,(.117,.071,.016),'Ebony',.021,.005)
            f.rod([ctl+Z*.01,ctl+V((.021,0,.083))],.012,'Aluminium')
            f.disc(ctl+V((.021,0,.083)),.026,.111,'Charcoal hide',AY,b=.007)
            f.disc(ctl+V((.021,-.056,.083)),.020,.006,'Bronze',AY)
    f.flush()


def banquet(group):
    f=Fixture('Salon | Sectional seating',group)
    # The swept settee follows the glass, then returns across the aft bay.
    # All positions are measured from the centre of the seat pan.
    def run(center,angle,length,count):
        q=rotate('Z',angle)
        def at(x,y,z):
            return V(center)+q@V((x,y,z))
        f.panel(at(0,0,.119),(length-.16,.738,.202),'Ebony',.161,.03,q)
        f.panel(at(0,0,.208),(length-.08,.847,.045),'Night light',.158,.008,q)
        f.panel(at(0,0,.274),(length,.87,.132),'Ash',.166,.037,q)
        f.panel(at(0,.321,.604),(length,.206,.733),'Walnut',.094,.04,q@rotate('X',-6))
        unit=length/count
        for j in range(count):
            s=-length/2+unit*(j+.5)
            f.pillow(at(s,-.094,.398),(unit-.009,.723,.159),'Cashmere','Linen',q,j+1)
            f.pillow(at(s,.137,.729),(unit-.013,.537,.200),'Cashmere','Cognac',
                     q@rotate('X',75),j+1)
        return at
    outer=run((-3.18,-2.82,0),180,3.22,4)
    back=run((-1.101,-2.12,0),-90,2.26,3)
    f.pillow(outer(1.206,-.148,.691),(.451,.425,.165),'Atlantic','Cashmere',
             rotate('Z',201)@rotate('X',61),4)
    f.pillow(outer(-1.137,-.133,.637),(.552,.314,.181),'Linen','Cashmere',
             rotate('Z',174)@rotate('X',52),6)
    f.pillow(back(-.708,-.111,.684),(.472,.420,.166),'Linen','Cashmere',
             rotate('Z',-79)@rotate('X',64),2)
    f.pillow(back(.712,-.155,.692),(.446,.449,.183),'Atlantic','Linen',
             rotate('Z',-121)@rotate('X',63),1)
    for p,d,q in (((-4.814,-2.78,.407),(.143,.78,.414),I),
                  ((-1.076,-.956,.407),(.76,.156,.414),I)):
        f.panel(p,d,'Walnut',.062,.032,q)
        f.pillow(V(p)+Z*.22,(d[0],d[1],.104),'Cognac','Cashmere',q)
    f.flush()

    f=Fixture('Salon | Cantilevered tea table',group)
    # Two turned stems keep both long sides clear for knees.
    for s in (-1,1):
        center=V((-3.105+.54*s,-1.575,0))
        f.turned(center,[(.146,.031),(.146,.039),(.143,.044),(.078,.059),(.069,.066),
                         (.062,.089),(.056,.339),(.068,.364),(.135,.385),
                         (.148,.396),(.148,.41)],'Pewter',n=48)
        f.disc(center+Z*.093,.063,.011,'Bronze')
    for z,w,h,th,mat in ((.428,1.956,.79,.056,'Ebony'),(.457,1.999,.818,.009,'Bronze'),
                           (.48,2.012,.825,.045,'Ash')):
        f.panel((-3.105,-1.575,z),(w,h,th),mat,.381,min(.014,.36*th),steps=15)
    f.flush()


def plant(group):
    f=Fixture('Salon | Atrium planter',group)
    # At the boundary between wheelhouse and salon, the inboard side
    # doubles as a narrow chart shelf. A glazed planter sits in a collar.
    center=V((-5.83,-2.205,0))
    f.panel(center+Z*.108,(.69,1.63,.175),'Ebony',.205,.035)
    f.panel(center+Z*.455,(.765,1.73,.681),'Walnut',.233,.052)
    f.panel(center+Z*.790,(.787,1.74,.016),'Bronze',.238,.005)
    f.panel(center+Z*.828,(.827,1.78,.070),'Ash',.243,.023)
    for i in range(3):
        c=center+V((.388,.404*(i-1),.459))
        f.panel(c,(.396,.511,.032),'Smoked',.025,.008,AX)
        f.panel(c+X*.016,(.382,.498,.015),'Walnut',.018,.006,AX)
        f.panel(c+V((.024,0,.169)),(.137,.018,.016),'Bronze',.008,.005,AX)
    for j in range(12):
        y=-.595+j*.108
        f.panel(center+V((-.384,y,.440)),(.021,.021,.502),'Ash',.008,.006)
    base=center+V((0,.14,.863))
    f.turned(base,[(.179,.00),(.204,.004),(.214,.025),(.23,.234),(.231,.245),(.224,.252),
                   (.213,.252),(.206,.242),(.202,.217),(.190,.216)],'Porcelain',n=64)
    f.disc(base+Z*.218,.207,.018,'Ebony',n=48)
    f.disc(base+Z*.015,.222,.024,'Bronze',n=50)
    rng=Random(719)
    for i in range(8):
        angle=i*2.399
        d=V((cos(angle),sin(angle),0))
        side=d.cross(Z)
        reach=.12+.216*rng.random()
        high=.34+.427*rng.random()
        def stem(t):
            return base+Z*(.213+high*t)+d*reach*(.22+.78*t*t)+side*.04*sin(3*t)
        f.rod([stem(k/15) for k in range(16)],[.006-.004*k/15 for k in range(16)],'Moss',sides=7)
        for j in range(11):
            t=.25+.075*j
            o=stem(t)
            ray=rotate('Z',j*137+23)@d
            length=(.097+.119*rng.random())*(1-.28*t)
            transverse=Z.cross(ray)
            bend=.35+rng.random()*.65
            tint='Moss' if rng.random()<.65 else 'Fern'
            rows=[]
            for k in range(10):
                u=k/9
                w=length*(.008+.173*max(0,sin(pi*u))**.77)
                mid=o+length*(ray*u+Z*(bend*u-.84*u*u)+transverse*.097*sin(4*u))
                row=[]
                for l in (-1,0,1):
                    row.append(mid+w*(l*transverse+Z*(.28*abs(l)+l*(.18-.54*u))))
                rows.append(row)
            start=len(f.points)
            for row in rows: f.points.extend(row)
            for k in range(9):
                for l in (0,1):
                    a=start+k*3+l
                    f.face((a,a+3,a+4,a+1),tint)
            if j%2==0: f.rod([p[1] for p in rows[:7]],.00074,'Fern',sides=4)
    f.flush()


def rounded(cx,cy,z,w,h,r):
    return [V((cx+sx*(w*.5-r)+r*cos(a),cy+sy*(h*.5-r)+r*sin(a),z))
            for i,(sx,sy) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1)))
            for j in range(11) for a in [pi*.5*(i+j/10)]]


def galley(group):
    f=Fixture('Galley | Lower galley and wet worktop',group)
    f.panel((-2.637,2.913,.091),(5.74,.594,.141),'Ebony',.124,.023)
    f.panel((-2.637,2.913,.153),(5.77,.628,.018),'Night light',.134,.003)
    f.panel((-2.637,2.893,.435),(5.838,.648,.551),'Smoked',.12,.026)
    for a,b in ((-5.556,-4.427),(-3.79,.282)):
        f.panel(((a+b)*.5,2.893,.781),(b-a,.648,.144),'Smoked',.063,.009)
        f.panel(((a+b)*.5,2.894,.849),(b-a,.689,.032),'Bronze',.043,.008)
    f.panel((-4.106,2.561,.849),(.639,.022,.032),'Bronze',.007,.004)
    # Full-height cabinet doors flank the pan drawers.
    for i in range(8):
        x=-5.039+.687*i
        for z,h in (((.518,.668),) if i in (0,1,2,7) else ((.325,.286),(.575,.196),(.761,.168))):
            p=V((x,2.567,z))
            f.panel(p,(.678,h,.044),'Walnut' if i<3 or i>5 else 'Enamel',.022,.012,AY)
            at=p+V((0,-.027,h/2-.040))
            f.panel(at,(.298,.032,.013),'Ebony',.015,.005,AY)
            f.panel(at+V((0,-.004,.011)),(.298,.011,.014),'Bronze',.005,.003,AY)
    # A single solid-surface top returns down into a radiused basin. There is
    # no second plane crossing the inside of the bowl.
    basin=(-4.106,2.787)
    countertop=[rounded(*basin,z,w,h,r) for z,w,h,r in
                ((.726,.455,.305,.053),(.739,.49,.337,.061),(.857,.546,.395,.079),(.864,.559,.404,.086))]
    countertop+=[rounded(-2.637,2.893,z,w,h,r) for z,w,h,r in
                 ((.864,5.903,.744,.160),(.872,5.925,.762,.169),(.907,5.925,.762,.169),
                  (.918,5.918,.755,.165),(.923,5.904,.745,.160))]
    for z,w,h,r in ((.923,.551,.392,.085),(.919,.543,.384,.080),(.905,.536,.377,.076),
                    (.774,.499,.351,.066),(.752,.473,.322,.058),(.742,.438,.287,.049)):
        countertop.append(rounded(*basin,z,w,h,r))
    f.skin(countertop,'Porcelain')
    f.disc((*basin,.743),.046,.004,'Pewter')
    f.disc((*basin,.745),.032,.003,'Ebony')
    f.disc((*basin,.748),.026,.004,'Aluminium')
    # Formed spout with a single continuous bend and rotary side control.
    tap=V((-4.106,3.104,.923))
    f.disc(tap+Z*.013,.041,.026,'Aluminium')
    f.disc(tap+Z*.074,.026,.104,'Pewter')
    path=[tap+Z*.084,tap+Z*.235]
    for i in range(25):
        a=pi*i/24
        path.append(tap+V((0,.13*(cos(a)-1),.241+.13*sin(a))))
    path.append(tap+V((0,-.26,.181)))
    f.rod(path,.015,'Aluminium',sides=18)
    f.disc(path[-1],.019,.038,'Pewter')
    f.disc(tap+X*.035+Z*.083,.023,.044,'Aluminium',AX)
    f.rod([tap+X*.055+Z*.084,tap+X*.058+Z*.159],.007,'Bronze')
    # Flush induction plate, two protected control wheels.
    hob=V((-1.773,2.845,.928))
    f.panel(hob,(1.022,.561,.014),'Glaze',.056,.006)
    for i,s in enumerate((-1,1)):
        for r in (.151,.171):
            f.rod([hob+V((s*.231+r*cos(t),.048+r*sin(t),.0072))
                   for t in [TAU*j/64 for j in range(64)]],.0011,'Pewter',True,6)
        o=hob+V((s*.226,-.202,.012))
        f.disc(o,.034,.012,'Aluminium')
        f.disc(o+Z*.008,.029,.012,'Ebony')
        f.panel(o+V((0,-.018,.014)),(.003,.016,.0014),'Enamel',.001,.0005)
    f.flush()


def bulkhead(group):
    f=Fixture('Salon | Aft arch and stowage',group)
    for side in (-1,1):
        f.panel((1.363,side*2.19,1.069),(.156,2.984,2.137),'Pewter',.078,.023)
        f.panel((1.274,side*2.204,1.055),(2.87,2.09,.063),'Walnut',.071,.019,FORE)
        f.panel((1.223,side*.992,1.074),(.366,2.044,.055),'Enamel',.06,.021,FORE)
        f.panel((1.192,side*.933,1.226),(.051,.273,.017),'Smoked',.019,.005,FORE)
        f.panel((1.182,side*.933,1.25),(.009,.125,.006),'Light',.003,.001,FORE)
    f.panel((1.361,0,2.261),(.151,6.582,.305),'Pewter',.061,.018)
    f.panel((1.255,0,2.248),(5.726,.334,.094),'Walnut',.084,.027,FORE)
    outline=rounded(0,1.049,0,1.5,2.17,.191)
    for x,r,mat in ((1.27,.06,'Smoked'),(1.214,.020,'Bronze'),(1.19,.006,'Night light')):
        # Terminate both jambs at sole level, with no lip across the aisle.
        path=[V((x,o.x,o.y)) for o in outline[:22]]
        f.rod([(x,.75,.019)]+path+[(x,-.75,.019)],r,mat,sides=16)
    # Starboard sideboard with recessed lithic backsplash and under-light.
    f.panel((.906,-2.351,.461),(.727,2.197,.875),'Walnut',.126,.035)
    f.panel((.890,-2.351,.913),(.795,2.246,.068),'Porcelain',.118,.019)
    f.panel((1.225,-2.355,1.343),(2.166,.815,.057),'Smoked',.088,.012,FORE)
    for i in range(3):
        y=-3.054+.701*i
        f.panel((.548,y,.461),(.693,.712,.055),'Enamel',.036,.014,FORE)
        f.panel((.509,y,.724),(.243,.026,.025),'Bronze',.012,.007,FORE)
        f.panel((.975,y,1.784),(.696,.527,.563),'Walnut',.043,.024,FORE)
        f.panel((.688,y,1.784),(.683,.513,.041),'Ebony',.038,.016,FORE)
        f.panel((.665,y,1.784),(.641,.474,.015),'Glaze',.024,.005,FORE)
        f.panel((.653,y,1.58),(.261,.012,.016),'Bronze',.005,.004,FORE)
    f.panel((.864,-2.353,1.511),(.236,2.027,.023),'Light',.010,.005)
    # Tall insulated cold store and upper galley lockers.
    f.panel((.81,2.34,1.051),(.946,2.187,2.095),'Smoked',.071,.027)
    for i in range(3):
        y=1.644+.692*i
        f.panel((.334,y,1.038),(.679,1.986,.049),'Walnut',.047,.017,FORE)
        if i==1:
            f.panel((.302,y,1.227),(.606,.707,.047),'Ebony',.039,.013,FORE)
            f.panel((.273,y,1.166),(.512,.479,.022),'Glaze',.034,.009,FORE)
            f.rod([(.263,y-.24,1.45),(.232,y-.24,1.45),(.214,y-.222,1.45),
                   (.214,y+.222,1.45),(.232,y+.24,1.45),(.263,y+.24,1.45)],.015,'Aluminium')
            for k in (-1,1):
                f.disc((.265,y+.205*k,1.532),.033,.035,'Aluminium',FORE,b=.005)
        else:
            sy=y+(.225 if i==0 else -.225)
            f.rod([(.312,sy,.712),(.262,sy,.712),(.244,sy,.739),(.244,sy,1.376),
                   (.262,sy,1.402),(.312,sy,1.402)],.014,'Bronze')
    f.panel((-.809,3.261,1.492),(2.210,.09,1.238),'Walnut',.042,.016)
    f.panel((-.815,3.04,1.799),(2.174,.429,.573),'Enamel',.086,.029)
    for k in range(3):
        at=V((-1.507+.697*k,2.828,1.809))
        f.panel(at,(.684,.493,.034),'Smoked',.032,.012,AY)
        f.panel(at+V((0,-.028,-.178)),(.21,.015,.025),'Bronze',.006,.005,AY)
    f.panel((-.835,2.957,1.506),(1.966,.189,.026),'Light',.035,.007)
    f.flush()


def canopy(group):
    f=Fixture("Salon | Tensioned canopy and indirect cove",group)
    def ceiling(x,u):
        # The outer rails stay above the top seal even on the downturned nose.
        center=2.769-.028*(x+4.09)**2/2
        if x<-9: center-=.074*(-9-x)
        edge=2.115-.011*(x+5.35)**2
        return center+(edge-center)*abs(u)**3
    def point(x,u,z=0):
        return (x,.88*width(x)*u,ceiling(x,u)+z)
    def strip(a,b,lo,hi,z,thick,mat):
        sections=[]
        n=22 if hi-lo>.4 else 8
        for i in range(23):
            x=a+(b-a)*i/22
            section=[point(x,lo+(hi-lo)*j/n,z) for j in range(n+1)]
            for j in reversed(range(n+1)):
                section.append(point(x,lo+(hi-lo)*j/n,z+thick))
            sections.append(section)
        f.skin(sections,mat,smooth=False)
    seams=(-11.53,-10.34,-8.78,-7.149,-5.31,-3.39,-1.221,.423,1.418)
    for a,b in zip(seams,seams[1:]):
        strip(a,b,-1,1,.007,.071,'Smoked')
        for lo,hi in ((-.987,-.677),(-.65,-.23),(-.218,.218),(.23,.65),(.677,.987)):
            strip(a+.022,b-.022,lo,hi,-.012,.024,'Headlining')
    for side in (-1,1):
        for u,r,mat,z in ((.986,.033,'Pewter',-.005),(.666,.021,'Bronze',-.015),
                          (.654,.010,'Cove',-.036),(.978,.009,'Cove',-.045),(.221,.017,'Pewter',-.011)):
            f.rod([point(-11.455+i*.141,side*u,z) for i in range(91)],r,mat,sides=10)
    for x in (-9.88,-7.11,-4.45,-1.57):
        path=[point(x,-.95+1.90*i/80,-.037) for i in range(81)]
        f.rod(path,.029,'Smoked',sides=10)
        for k in (2,56):
            f.rod([V(p)-.029*Z for p in path[k:k+23]],.010,'Cove',sides=8)
    for x in (-9.16,-6.68,-4.689,-2.452,-.622):
        for s in (-1,1):
            y=.394*s*width(x)
            z=ceiling(x,.45)
            f.disc((x,y,z-.023),.134,.052,'Pewter',n=40,b=.013)
            f.disc((x,y,z-.05),.102,.017,'Ebony',n=40)
            f.disc((x,y,z-.059),.087,.008,'Light',n=40)
    # Ducted services down the centre, flanked by two bronze-framed luminous wells.
    for x in (-8.076,-5.97,-3.762,-1.536):
        y=0
        z=ceiling(x,0)-.05
        q=rotate('Y',.028*(x+4.09)*180/pi)
        p=V((x,y,z))
        f.panel(p,(1.826,.838,.176),'Headlining',.354,.057,q,steps=10)
        f.panel(p-q@Z*.088,(1.645,.664,.035),'Pewter',.324,.013,q,steps=10)
        f.panel(p-q@Z*.107,(1.572,.584,.025),'Bronze',.281,.008,q,steps=10)
        f.panel(p-q@Z*.12,(1.515,.53,.008),'Light',.258,.003,q,steps=10)
        f.panel(p-q@Z*.126,(1.428,.446,.014),'Ash',.214,.005,q,steps=10)
        for i in range(-5,6):
            f.panel(p+q@V((i*.071,0,-.135)),(.012,.261,.007),'Ebony',.005,.003,q,steps=2)
    f.flush()

    def glow(label,p,size,power,target=None):
        light=bpy.data.lights.new(label,'AREA')
        light.energy=power*2.5
        light.color=(1,.544,.255)
        light.shape='RECTANGLE'
        light.size,light.size_y=size
        lamp=bpy.data.objects.new(label,light)
        group.objects.link(lamp)
        lamp.location=V(p)+Z*DECK
        if target:
            lamp.rotation_euler=(V(target)-V(p)).to_track_quat('-Z','Y').to_euler()
    for x,w in ((-8.1,43),(-5.97,68),(-3.762,73),(-1.536,78)):
        glow('Indirect light',(x,0,ceiling(x,0)-.169),(1.48,.67),w)
    glow('Stove task light',(-.84,2.93,1.462),(1.87,.19),14)
    glow('Sideboard light',(.845,-2.36,1.466),(.223,1.92),14)
    glow('Seat wash',(-2.73,-1.78,2.07),(1.86,.22),33,(-2.26,-2.79,.784))
    glow('Galley task light',(-3.87,2.277,1.972),(1.87,.248),34,(-3.79,2.923,.92))


def build():
    palette()
    main=bpy.context.collection
    def child(label):
        group=bpy.data.collections.new(label)
        main.children.link(group)
        return group
    bridge=child('Bridge')
    salon=child('Salon')
    deck(salon)
    helm(bridge)
    for side in (-1,1):
        flight_seat(bridge,side)
    banquet(salon)
    plant(salon)
    galley(salon)
    bulkhead(salon)
    berth(salon)
    canopy(child('Salon canopy'))


def berth(group):
    # Berth head points forward. Both shoulder-height screens are transverse,
    # leaving the full length open to the weather beyond the port glazing.
    f=Fixture('Port refuge | Sleeping berth',group)
    x,y=-6.812,2.384
    f.panel((x,y,.122),(2.086,.998,.197),'Ebony',.094,.037)
    f.panel((x,y,.227),(2.194,1.108,.028),'Night light',.099,.008)
    f.panel((x,y,.293),(2.209,1.156,.127),'Walnut',.092,.025)
    f.panel((x,y,.356),(2.203,1.154,.028),'Ash',.093,.009)
    f.pillow((x,y,.459),(2.103,1.069,.212),'Linen','Cashmere')
    for s in (-1,1):
        at=x+s*1.103
        f.panel((at,y,.689),(.104,1.177,1.334),'Walnut',.051,.023)
        q=AX if s<0 else FORE
        f.panel((at-s*.059,y,.973),(1.109,.719,.066),'Cognac',.096,.028,q)
        f.panel((at-s*.09,y,1.291),(.864,.019,.015),'Bronze',.008,.005,q)
        f.panel((at-s*.094,y,1.279),(.857,.009,.018),'Light',.004,.002,q)
    for j in range(15):
        # Graded fins turn the end of the bed into a privacy screen towards the sink.
        at=x+1.104
        cy=y-.53+j*.075
        ht=1.466+.331*sin(pi*(j+1)/17)
        f.panel((at,cy,(ht+1.338)*.5),(.083,.048,ht-1.338),'Ash',.02,.014,rotate('Z',13))
    f.pillow((x-.843,y,.725),(.327,.901,.376),'Cashmere','Linen',rotate('Y',-27),2)
    f.pillow((x-.667,y-.033,.640),(.429,.728,.19),'Linen','Linen',rotate('Y',14),6)

    # Sewn cover. The transverse section rounds over the edge of the bed,
    # with a slightly deeper drape on the aisle side and a folded cuff.
    def blanket(t,u):
        theta=max(0,(abs(u)-.868)/.132)*pi/2
        yy=abs(u)*.57 if abs(u)<.868 else .495+.068*sin(theta)
        xx=-7.32+1.545*t+.016*sin(6*u+2*t)
        z=.603-.037*u*u-.122*(1-cos(theta))*(1 if u<0 else .48)
        z+=.012*sin(4.5*u+12*t)+.005*sin(19*u+15*t)+.008*cos(27*t-7*u)
        z+=.037*exp(-((t-.068)/.048)**2)
        z+=.009*sin(7*pi*(u+.5))**2
        return V((xx,y+copysign(yy,u),z))
    def cover(a,b,n,drop,mat):
        rows=[]
        for i in range(n+1):
            t=a+(b-a)*i/n
            top=[blanket(t,1-j/26)+Z*drop for j in range(53)]
            rows.append(top+[point-Z*.032 for point in reversed(top)])
        f.skin(rows,mat)
    cover(0,.999,64,0,'Atlantic')
    cover(.014,.137,14,.024,'Linen')
    for t in (.018,.133,.946):
        f.rod([blanket(t,1-j/26)+Z*(.024 if t<.2 else .0014)
               for j in range(53)],.0027,'Cashmere')
    for j in range(6):
        u=(j-2.5)/3.5
        f.rod([blanket(.144+.8*i/44,u)+Z*.0008 for i in range(45)],.0013,'Smoked',sides=6)
    # A jointed bedside reader aimed across the pillow.
    at=V((x-1.016,y+.391,1.143))
    f.disc(at,.053,.032,'Pewter',AX)
    f.arc(at,at+.112*X,at+.153*X+.078*Z,at+.236*X+.041*Z,.012,'Bronze')
    tip=at+.236*X+.041*Z
    turn=rotate('Y',-31)
    f.disc(tip,.046,.094,'Smoked',turn)
    f.disc(tip-turn@Z*.048,.036,.006,'Light',turn)
    f.flush()
