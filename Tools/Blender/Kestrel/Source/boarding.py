"""Kestrel starboard entry. Dimensions are metres, with run measured outboard."""
from collections import defaultdict
from math import cos, sin, pi
import bpy
from mathutils import Vector


CX = 4.10
DECK = 2.25
LANDING = 3.795
RUN = .289
RISE = DECK / 12
TOE = LANDING + 11 * RUN
PIN = (0, LANDING - .038, DECK - .135)


def point(v):
    return Vector((CX + v[0], -v[1], v[2]))


def finish(name, color, metal, rough, grain=0, emission=0):
    mat = bpy.data.materials.new('Entry  /  ' + name)
    mat.use_nodes = True
    rgb = tuple(((int(color[i:i+2], 16)/255 + .055)/1.055)**2.4 for i in (0,2,4))
    mat.diffuse_color = (*rgb, 1)
    tree = mat.node_tree
    shader = tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = mat.diffuse_color
    shader.inputs['Metallic'].default_value = metal
    shader.inputs['Roughness'].default_value = rough
    if emission:
        shader.inputs['Emission Color'].default_value = mat.diffuse_color
        shader.inputs['Emission Strength'].default_value = emission
    if grain:
        uv = tree.nodes.new('ShaderNodeTexCoord')
        noise = tree.nodes.new('ShaderNodeTexNoise')
        noise.inputs['Scale'].default_value = grain
        noise.inputs['Detail'].default_value = 2.5
        bump = tree.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = .23
        bump.inputs['Distance'].default_value = .0016 if grain < 200 else .00022
        tree.links.new(uv.outputs['Object'], noise.inputs['Vector'])
        tree.links.new(noise.outputs['Fac'], bump.inputs['Height'])
        tree.links.new(bump.outputs['Normal'], shader.inputs['Normal'])
    return mat


def palette():
    return dict(
        pearl=finish('Pearlescent ceramic', 'E3DDD1', .27,.265,385),
        petrol=finish('Enamel', '143B43', .31,.237),
        liner=finish('Titanium lining', '6E706D', .66,.315,428),
        edge=finish('Nickel edge guard', 'C9C4B7', .82,.233,635),
        rail=finish('Brushed rail', 'DFD9CB', .89,.197,645),
        graphite=finish('Anodized frame', '3F4548', .71,.31,360),
        grip=finish('Carborundum tread', '484A49', .15,.59,142),
        rubber=finish('Weather seal', '181D20', .12,.48,168),
        brass=finish('Bronze bearing', 'AF8153', .83,.25),
        lamp=finish('Diffused tread marker', 'FFD49C', .08,.27,emission=5),
        flood=finish('Vestibule lens', 'FFDCAC', .08,.24,emission=12),
    )


def rounded(left, right, bottom, top, radius, count=12):
    profile = []
    for q, (x,z) in enumerate(((right-radius,top-radius),(left+radius,top-radius),
                               (left+radius,bottom+radius),(right-radius,bottom+radius))):
        for i in range(count+1):
            a = pi*.5*(q+i/count)
            profile.append((x+radius*cos(a), z+radius*sin(a)))
    return profile


class Parts:
    # Local axes are x across the stair, y down the run, z up.
    # World y points the opposite way, so reverse winding once on export.
    def __init__(self, col, mats, name, pivot=(0,0,0)):
        self.col, self.mats = col, mats
        self.items = defaultdict(lambda: ([],[],[]))
        self.parent = bpy.data.objects.new(name, None)
        self.parent.empty_display_size = .055
        self.parent.location = point(pivot)
        col.objects.link(self.parent)

    def add(self, key, points, faces, smooth=0):
        verts, polys, normals = self.items[key]
        n = len(verts)
        verts.extend(point(v)-self.parent.location for v in points)
        polys.extend(tuple(i+n for i in reversed(face)) for face in faces)
        normals.extend(i<smooth for i in range(len(faces)))

    def link(self):
        for (name, material, bevel), (verts, faces, normals) in self.items.items():
            mesh = bpy.data.meshes.new('Entry  /  '+name)
            mesh.from_pydata(verts, [], faces)
            mesh.update()
            mesh.materials.append(self.mats[material])
            mesh.polygons.foreach_set('use_smooth',normals)
            obj = bpy.data.objects.new(mesh.name, mesh)
            self.col.objects.link(obj)
            obj.parent = self.parent
            if bevel:
                fillet = obj.modifiers.new('Machined radii', 'BEVEL')
                fillet.width, fillet.segments = bevel, 4 if bevel > .004 else 2
                fillet.limit_method = 'ANGLE'
                fillet.angle_limit = .39
                fillet.harden_normals = True
                obj.modifiers.new('Face weighting', 'WEIGHTED_NORMAL')

    def prism(self, name, mat, xy, lo, hi, axis=2, bevel=0):
        assert hi>lo and len(xy)>2
        n = len(xy)
        if sum(xy[j-1][0]*xy[j][1]-xy[j][0]*xy[j-1][1] for j in range(n)) < 0:
            xy = list(reversed(xy))
        def v(a,b,d):
            return ((d,a,b), (b,d,a), (a,b,d))[axis]
        vertices = [v(a,b,d) for d in (lo,hi) for a,b in xy]
        faces = [(i-1 if i else n-1,i,i+n,(i-1)%n+n) for i in range(n)]
        faces.extend((tuple(reversed(range(n))), tuple(range(n,n*2))))
        self.add((name,mat,bevel),vertices,faces)

    def box(self, name, mat, l,r,s,t,z,h, b=0):
        self.prism(name,mat,[(l,s),(r,s),(r,t),(l,t)],z,h,bevel=b)

    def portal(self, name, mat, w, z, h, radius, thickness, a,b, bevel):
        outer = rounded(-w,w,z,h,radius)
        inner = rounded(-w+thickness,w-thickness,z+thickness,h-thickness,radius-thickness)
        n = len(outer)
        vertices = [(x,d,y) for d in (a,b) for profile in (outer,inner) for x,y in profile]
        faces = []
        for i in range(n):
            j = (i+1)%n
            faces.extend(((i,j,j+n,i+n),(i+2*n,i+3*n,j+3*n,j+2*n),
                          (i,i+2*n,j+2*n,j),(i+n,j+n,j+3*n,i+3*n)))
        self.add((name,mat,bevel),vertices,faces)

    def rod(self,name,mat,a,b,r,n=24,bevel=0):
        p,q=Vector(a),Vector(b)
        axis=(q-p).normalized()
        u=axis.orthogonal().normalized()*r
        v=axis.cross(u)
        ring=[u*cos(2*pi*i/n)+v*sin(2*pi*i/n) for i in range(n)]
        verts=[base+t for base in (p,q) for t in ring]
        faces=[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
        faces.extend((tuple(reversed(range(n))),tuple(range(n,2*n))))
        self.add((name,mat,bevel),verts,faces,n if n>8 else 0)

    def bent_rail(self,name,mat,x,profile,r,bend):
        # Circular elbows tangent to both adjoining legs, one uninterrupted tube.
        path=[Vector(profile[0])]
        for j in range(1,len(profile)-1):
            p = Vector(profile[j])
            u,v = (Vector(profile[j-1])-p).normalized(),(Vector(profile[j+1])-p).normalized()
            turn = u.angle(v)*.5
            mid = p + (u+v).normalized()*bend/sin(turn)
            tangent = bend*cos(turn)/sin(turn)
            a,b = p+u*tangent-mid,p+v*tangent-mid
            path.extend(mid+a.lerp(b,i/16).normalized()*bend for i in range(17))
        path.append(Vector(profile[-1]))
        points,faces=[],[]
        count=24
        for j,p in enumerate(path):
            prev=(p-path[j-1]).normalized() if j else Vector((0,0))
            nex=(path[j+1]-p).normalized() if j+1<len(path) else Vector((0,0))
            u=(prev+nex).normalized()
            for k in range(count):
                a=2*pi*k/count
                points.append((x+r*cos(a),p.x+r*u.y*sin(a),p.y-r*u.x*sin(a)))
                if j:
                    i=(j-1)*count+k
                    m=(j-1)*count+(k+1)%count
                    faces.append((i,m,m+count,i+count))
        smooth=len(faces)
        faces.extend((tuple(reversed(range(count))),tuple(range(len(points)-count,len(points)))))
        self.add((name,mat,0),points,faces,smooth)


def vestibule(p):
    # The pressure bulkhead seals against the two concentric gaskets.
    p.portal('Pressure collar','graphite',1.043,2.106,4.435,.273,.146,2.578,2.738,.009)
    p.portal('Seating flange','edge',.979,2.172,4.371,.209,.049,2.738,2.753,.003)
    p.portal('Seal lip','rubber',.924,2.227,4.316,.154,.014,2.738,2.749,.002)
    p.portal('Guide fillet','liner',.897,2.254,4.289,.127,.012,2.606,2.737,.002)
    # Fixed floor pan over the stair cassette, drained outboard.
    p.box('Deck cassette','graphite',-1.19,1.19,2.60,3.625,1.185,2.202,.024)
    p.box('Inner sill','edge',-.91,.91,2.572,2.904,2.218,2.249,.006)
    p.box('Landing bed','liner',-1.085,1.085,2.768,LANDING,2.202,2.228,.004)
    p.box('Landing grip','grip',-.848,.848,2.907,LANDING-.05,2.228,2.25,.005)
    for k in range(3):
        s=2.780+.041*k
        p.box('Draught breaks','rubber',-.801,.801,s,s+.012,2.249,2.251,.0008)
    for side in (-1,1):
        def span(u,v):
            return (u,v) if side>0 else (-v,-u)
        # Splayed reveals taper into the exterior. The outer ends are flush
        # against the matching cut returns in the continuous shell.
        outline=[(side*1.20,2.60),(side*1.20,4.35),(side*1.087,4.35),
                 (side*1.024,4.196),(side*.963,3.61),(side*.957,2.60)]
        p.prism('Door reveal','petrol',outline,1.03,4.44,bevel=.019)
        # Continue the wet exterior around the hatch in a single eased
        # aperture. The wide head radius and narrow sill radius are deliberate.
        edge=[(1.03,side*1.2),(4.44,side*1.2),(4.44,side*.67)]
        edge.extend((4.01+.373*cos(pi*i/52),side*(.67+.42*sin(pi*i/52)))
                    for i in range(27))
        edge.extend((1.323-.19*sin(pi*i/36),side*(.90+.19*cos(pi*i/36)))
                    for i in range(19))
        edge.append((1.03,side*.90))
        p.prism('Cast reveal','pearl',edge,4.349,4.381,axis=1,bevel=.009)
        for z in (1.225,2.255,3.54,4.30):
            x=side*1.154
            p.rod('Rim seats','liner',(x,4.381,z),(x,4.382,z),.012,24,.0004)
            p.rod('Rim fixings','graphite',(x,4.382,z),(x,4.383,z),.006,6)
        # Exposed leading stiles of the two retracted pressure leaves.
        p.box('Pocket return','rubber',*span(.833,.951),2.603,2.73,2.255,4.287,.009)
        p.box('Door stile','liner',*span(.826,.901),2.622,2.739,2.273,4.27,.009)
        p.box('Bulb seal','rubber',*span(.816,.826),2.637,2.710,2.288,4.255,.004)
        p.box('Light jamb','graphite',*span(.919,.957),2.78,3.53,2.25,4.295,.016)
        p.box('Jamb insert','liner',*span(.913,.919),2.815,3.49,2.32,4.246,.002)
        p.box('Vertical diffuser','lamp',*span(.909,.913),2.863,2.883,2.36,4.192,.001)
        p.box('Side tread','graphite',*span(.851,.948),2.906,3.724,2.228,2.247,.005)
        for k in range(13):
            s=3.02+.052*k
            p.box('Scuppers','rubber',*span(.869,.931),s,s+.018,2.247,2.249,.0007)
        for z in (2.48,3.98):
            p.rod('Cover fixings','edge',(side*.902,3.415,z),(side*.913,3.415,z),.012,24,.001)
        for z in (2.898,3.347):
            p.rod('Assist lugs','graphite',(side*.888,3.254,z),(side*.913,3.254,z),.042,32,.004)
            p.rod('Assist necks','edge',(side*.824,3.254,z),(side*.888,3.254,z),.023,24,.002)
        p.bent_rail('Door grip','rail',side*.824,[(3.254,2.898),(3.136,2.898),
                     (3.136,3.347),(3.254,3.347)],.019,.047)
        p.rod('Grip ferrules','liner',(side*.824,3.23,2.898),(side*.824,3.275,2.898),.025,28,.002)
        p.rod('Grip ferrules','liner',(side*.824,3.23,3.347),(side*.824,3.275,3.347),.025,28,.002)
        # The empty wedge below the tread is protected by a faceted bumper.
        p.prism('Shoulder fairing','pearl',[(2.61,1.035),(4.346,1.035),(4.346,1.594),
                (3.79,1.996),(3.61,2.204),(2.61,2.204)],*span(.962,1.123),axis=0,bevel=.023)
    p.box('Keel plate','pearl',-1.185,1.185,2.593,4.35,1.03,1.146,.025)
    p.box('Lower rim','pearl',-.90,.90,4.349,4.381,1.03,1.133,.008)
    p.box('Cassette plinth','graphite',-1.164,1.164,2.61,4.31,1.146,1.185,.011)
    p.prism('Stowed stair well','graphite',[(3.625,1.185),(4.308,1.185),(4.308,1.465),
            (3.625,1.927)],-.961,.961,axis=0,bevel=.014)
    p.box('Drip throat','rubber',-1.058,1.058,4.308,4.345,1.16,1.207,.006)
    p.box('Threshold nosing','edge',-.848,.848,LANDING-.05,LANDING,2.228,2.25,.005)
    p.box('Threshold guide','lamp',-.793,.793,LANDING,LANDING+.004,2.23,2.239,.001)


def ceiling(p):
    p.box('Weather head','graphite',-1.116,1.116,2.704,4.35,4.369,4.44,.012)
    p.box('Fascia','pearl',-.670,.670,4.349,4.381,4.383,4.44,.009)
    p.box('Condensate break','rubber',-.778,.778,4.303,4.348,4.364,4.369,.002)
    p.box('Ceiling tray','liner',-.936,.936,2.76,4.263,4.344,4.369,.008)
    for s in (2.919,4.095):
        p.box('Glare baffle','graphite',-.765,.765,s-.052,s+.052,4.33,4.344,.006)
        p.box('Recess lighting','flood',-.71,.71,s-.022,s+.022,4.326,4.33,.0015)
    for side in (-1,1):
        cove=[(4.01,side*1.108),(4.384,side*1.108),(4.384,side*.67)]
        cove.extend((4.01+.338*cos(pi*i/52),side*(.67+.396*sin(pi*i/52)))
                    for i in range(27))
        p.prism('Coved head','petrol',cove,3.54,4.349,axis=1,bevel=.009)


def stair(p):
    # Twelve equal rises include the landing. A stainless turned edge
    # retains the replaceable grip mat and shades the guide beneath it.
    half=.800
    for j in range(1,12):
        z=DECK-j*RISE
        s=LANDING+(j-1)*RUN
        t=s+RUN
        p.box('Step trays','graphite',-half,half,s,t,z-.067,z-.016,.004)
        p.box('Tread inserts','grip',-.756,.756,s+.031,t-.039,z-.016,z,.004)
        p.box('Closed risers','liner',-half,half,s,s+.023,z-.016,z+RISE-.067,.002)
        p.box('Return flange','rubber',-.784,.784,s+.023,s+.031,z-.016,z+.006,.002)
        for side in (-1,1):
            l,r=sorted((side*.757,side*.800))
            p.box('Perimeter rebate','edge',l,r,s+.023,t-.038,z-.016,z+.001,.003)
            for d in (s+.055,t-.065):
                p.rod('Tray rivets','graphite',(side*.779,d,z+.001),(side*.779,d,z+.002),.006,12)
        # Slip grooves stop short of the end caps. The inserts sit recessed
        # into the tray and below the rolled nose, never under a light lens.
        for d in (.059,.077,.168,.186):
            p.box('Traction ribs','rubber',-.718,.718,s+d,s+d+.009,z,z+.0025,.001)
        p.box('Rolled nose','edge',-half,half,t-.038,t+.015,z-.016,z+.0015,.004)
        p.box('Return guard','liner',-half,half,t,t+.007,z-.066,z-.042,.0024)
        p.box('Lamp holder','rubber',-.762,.762,t,t+.006,z-.042,z-.016,.002)
        p.box('Progress lights','lamp',-.701,.701,t+.006,t+.008,z-.033,z-.022,.0009)
        for side in (-1,1):
            l,r=sorted((side*.705,side*.761))
            p.box('Lens clamps','brass',l,r,t+.006,t+.010,z-.036,z-.020,.0015)
            p.rod('Retainers','graphite',(side*.732,t+.010,z-.028),(side*.732,t+.012,z-.028),.0045,6)

    s0=LANDING
    def line(y):
        return DECK-(y-s0)*RISE/RUN
    # Continuous backing plate, folded under the treads to protect
    # the underside of the stair in the deployed position.
    p.prism('Rear shield','petrol',[(s0,1.962),(6.607,line(6.607)-.288),
        (6.607,line(6.607)-.259),(s0,DECK-.259)],-half,half,axis=0,bevel=.008)
    for side in (-1,1):
        def span(u,v):
            return (u,v) if side>0 else (-v,-u)
        def pin(name,mat,u,v,s,z,r,b=.0015,n=40):
            p.rod(name,mat,(side*u,s,z),(side*v,s,z),r,n,b)

        beam=[(3.657,1.998),(3.657,2.165),(3.731,2.232),(3.826,2.224),
              (6.949,.194),(7.028,.122),(7.028,.072),(6.496,.072)]
        p.prism('Box stringers','liner',beam,*span(.8,.914),axis=0,bevel=.012)
        sidewall=[(3.808,2.137),(6.852,.158),(6.559,.128),(3.795,1.929)]
        p.prism('Stringer enamel','pearl',sidewall,*span(.913,.928),axis=0,bevel=.006)
        sidewall=[(4.031,1.910),(6.618,.231),(6.546,.222),(4.031,1.851)]
        p.prism('Spine reveal','graphite',sidewall,*span(.928,.931),axis=0,bevel=.001)
        # Through-pins and concentric bearing races at the pressure threshold.
        _,s,z=PIN
        pin('Root bearing','graphite',.759,.937,s,z,.125,.004,56)
        pin('Lock ring','edge',.937,.948,s,z,.104,.002,56)
        pin('Bronze bush','brass',.948,.953,s,z,.080,.002,56)
        pin('Clevis','graphite',.953,.961,s,z,.057,.002,40)
        pin('Hinge socket','rubber',.961,.962,s,z,.031,0,6)
        for q in range(6):
            pin('Flange screws','graphite',.948,.951,s+.092*sin(q*pi/3),
                z+.092*cos(q*pi/3),.006,.0006,12)
        for k in range(1,11):
            s=s0+RUN*k
            pin('Stair bolts','edge',.931,.937,s,line(s)-.163,.014,.0013,20)
            pin('Socket recesses','graphite',.937,.938,s,line(s)-.163,.007,0,6)

        # Handrails are drawn from a single bent tube, ending at bolted
        # pivots. The uprights can fold inboard without a splice in the grip.
        u=side*.856
        first,last=4.042,6.779
        rail=[(first,line(first)-.027),(first,line(first)+.922),
              (last,line(last)+.922),(last,line(last)-.028)]
        p.bent_rail('Grab rails','rail',u,rail,.022,.105)
        for s in (first,last):
            z=line(s)
            p.rod('Rail boots','graphite',(u,s,z-.072),(u,s,z+.021),.043,32,.0035)
            p.rod('Rail collars','edge',(u,s,z+.021),(u,s,z+.048),.032,32,.0035)
            p.rod('Weather cuffs','rubber',(u,s,z+.048),(u,s,z+.063),.027,32,.002)
            pin('Socket pin','graphite',.923,.942,s,z-.081,.041,.003,32)
            pin('Pivot cap','brass',.942,.948,s,z-.081,.026,.0015,32)
            pin('Rail key','rubber',.948,.950,s,z-.081,.013,0,6)
        # Embedded tie and cylinder in the shadow beneath each stringer.
        upper=Vector((side*.713,4.396,1.289))
        lower=Vector((side*.713,5.241,.907))
        rod=lower-upper
        p.rod('Strut cylinder','graphite',upper,upper+rod*.59,.045,28,.004)
        p.rod('Gland','brass',upper+rod*.59,upper+rod*.615,.051,28,.002)
        p.rod('Polished ram','rail',upper+rod*.615,lower,.026,28,.001)
        for end in (upper,lower):
            _,s,z=end
            pin('Lift lug','graphite',.674,.752,s,z,.071,.003)
            pin('Lift pin','edge',.645,.787,s,z,.033,.002)
            pin('Ram pin head','brass',.787,.794,s,z,.047,.002)
        for pair in ((.637,.672),(.754,.789)):
            p.prism('Upper anchor','graphite',[(4.308,1.215),(4.434,1.235),(4.463,1.291),
                    (4.418,1.346),(4.308,1.383)],*span(*pair),axis=0,bevel=.005)
            p.prism('Lower anchor','graphite',[(5.126,line(5.126)-.282),(5.363,line(5.363)-.282),
                    (5.298,.876),(5.219,.850),(5.170,.892)],*span(*pair),axis=0,bevel=.005)

    # Compliant touchdown shoe. Floor contact remains exactly z = 0.
    p.box('Landing shoe','liner',-.928,.928,6.594,7.142,.052,.114,.014)
    p.box('Toe plate','edge',-.918,.918,7.031,7.14,.114,.131,.005)
    p.box('Front riser','graphite',-.799,.799,6.959,7.012,.114,.1205,.002)
    for x in (-.699,0,.699):
        p.box('Sole mounting','graphite',x-.187,x+.187,6.704,7.091,.029,.052,.007)
        for k in range(4):
            s=6.711+k*.096
            p.box('Nitrile tread','rubber',x-.18,x+.18,s,s+.085,0,.029,.006)
    for x in (-.871,-.638,.638,.871):
        p.rod('Shoe studs','graphite',(x,7.08,.131),(x,7.08,.133),.011,12,.0008)


def build():
    col=bpy.context.collection
    roof=bpy.data.collections.new('Entry roof')
    col.children.link(roof)
    mats=palette()
    for target,name,pivot,make in ((col,'Entry  /  pressure threshold',(0,2.6,DECK),vestibule),
                                   (col,'Entry  /  boarding stair pivot',PIN,stair),
                                   (roof,'Entry  /  removable head',(0,2.6,4.44),ceiling)):
        section=Parts(target,mats,name,pivot)
        make(section)
        section.link()
    # Two warm downward floods inside the shadow of the wing.
    for i,s in enumerate((2.919,4.095)):
        light=bpy.data.lights.new('Entry  /  warm indirect','AREA')
        light.color=(1,.623,.348)
        light.shape='RECTANGLE'
        light.size=1.32
        light.size_y=.085
        light.energy=37 if i else 48
        obj=bpy.data.objects.new(light.name,light)
        roof.objects.link(obj)
        obj.location=point((0,s,4.312))
