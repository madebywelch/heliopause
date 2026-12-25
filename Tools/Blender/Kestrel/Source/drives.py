"""Kestrel fixed propulsion. Metres, +X aft, +Y port, +Z up."""
from math import atan2, cos, pi, sin, sqrt, tau
import bmesh
import bpy
from mathutils import Vector as V


X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))


def stock(name, code, metal, rough):
    def linear(x):
        x /= 255
        return x / 12.92 if x < .04045 else ((x + .055) / 1.055) ** 2.4

    rgb = [linear(int(code[i:i+2], 16)) for i in range(0, 6, 2)]
    m = bpy.data.materials.new("Kestrel  /  Drive  /  " + name)
    m.diffuse_color = (*rgb, 1)
    m.roughness, m.metallic = rough, metal
    m.use_nodes = True
    tree = m.node_tree
    surface = tree.nodes.get("Principled BSDF")
    surface.inputs["Base Color"].default_value = m.diffuse_color
    surface.inputs["Roughness"].default_value = rough
    surface.inputs["Metallic"].default_value = metal
    if metal > .5:
        # Millimetre scale peening, in real space irrespective of part bounds.
        texture = tree.nodes.new("ShaderNodeTexCoord")
        noise = tree.nodes.new("ShaderNodeTexNoise")
        bump = tree.nodes.new("ShaderNodeBump")
        texture.location, noise.location, bump.location = (-950, 0), (-725, 0), (-430, 0)
        noise.inputs["Scale"].default_value = 380
        noise.inputs["Detail"].default_value = 1.5
        bump.inputs["Strength"].default_value = .16
        bump.inputs["Distance"].default_value = .00011
        tree.links.new(texture.outputs["Object"], noise.inputs["Vector"])
        tree.links.new(noise.outputs["Fac"], bump.inputs["Height"])
        tree.links.new(bump.outputs["Normal"], surface.inputs["Normal"])
    return m


def palette():
    return {
        "shell": stock("Pearl ceramic", "E3DDD1", .19, .285),
        "edge": stock("Smoked pearl", "ACA99F", .49, .33),
        "seal": stock("Woven graphite", "181C1E", .13, .47),
        "carbon": stock("Carbon composite", "343639", .41, .35),
        "liner": stock("Carbon throat", "111419", .19, .59),
        "teal": stock("Deep petrol", "143B43", .39, .27),
        "alloy": stock("Satin titanium", "ADAAA5", .82, .265),
        "nickel": stock("Nickel superalloy", "777573", .81, .31),
        "oxide": stock("Thermal oxide", "575560", .74, .366),
        "gold": stock("Heat bluing", "9C7656", .77, .32),
        "steel": stock("Polished fasteners", "C6C5C0", .92, .19),
    }


class Skin:
    """Lofts share the actual shoulder edges and inlet cut lines."""
    def __init__(self):
        self.points, self.faces, self.tags = [], [], []

    def strip(self, loops, tags, cap=False, skip=None):
        size = len(loops[0])
        base = len(self.points)
        for loop in loops:
            assert len(loop) == size
            self.points.extend(loop)
        for row, tag in enumerate(tags):
            a, b = base + row * size, base + (row + 1) * size
            for j in range(size):
                if skip and skip(row,j):
                    continue
                k = (j + 1) % size
                self.faces.append((a + j, a + k, b + k, b + j))
                self.tags.append(tag)
        if cap:
            self.faces.extend([tuple(reversed(range(base,base+size))),
                               tuple(range(len(self.points)-size,len(self.points)))])
            self.tags.extend([tags[0],tags[-1]])

    def finish(self, name, collection, mats):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.points, [], self.faces)
        variants = list(dict.fromkeys(self.tags))
        for key in variants:
            me.materials.append(mats[key])
        me.polygons.foreach_set("material_index", [variants.index(tag) for tag in self.tags])
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=.000002)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        for f in bm.faces:
            f.smooth = True
        for edge in bm.edges:
            edge.smooth = edge.calc_face_angle(0) < .58
        bm.to_mesh(me)
        bm.free()
        me.update()
        obj = bpy.data.objects.new(name, me)
        collection.objects.link(obj)
        return obj


class Axis:
    def __init__(self, origin, u, v):
        self.p, self.u, self.v, self.w = V(origin), u, v, u.cross(v)

    def circle(self, depth, radius, angles):
        base = self.p + depth * self.w
        return [base + radius * (cos(a)*self.u + sin(a)*self.v) for a in angles]

    def turn(self, skin, profile, count=96):
        angles = [tau*i/count for i in range(count)]
        loops = [self.circle(x, r, angles) for x,r,tag in profile]
        skin.strip(loops, [row[2] for row in profile[1:]], cap=profile[0][:2] != profile[-1][:2])

    def petals(self, skin, stations, count, gap, trim, body, twist=0):
        # Each shield has a return edge, not a paper surface. The narrow
        # slots between adjacent sectors open onto the continuous hot liner.
        step = tau / count
        for i in range(count):
            loops = []
            for depth, inner, outer, offset in stations:
                centre = i * step + twist*offset
                sweep = .5 * (step - gap/outer)
                angles = [centre + sweep*(j/3-1) for j in range(7)]
                loops.append(self.circle(depth,outer,angles) + self.circle(depth,inner,reversed(angles)))
            skin.strip(loops, [trim]+[body]*(len(loops)-3)+[trim], cap=True)


def retainer(skin, axis, count, depth, radius, size):
    """Countersunk washer with an internal hex drive."""
    for i in range(count):
        angle = tau*(i+.5)/count
        hub = axis.p + axis.w*depth + radius*(axis.u*cos(angle)+axis.v*sin(angle))
        bolt = Axis(hub,axis.u,axis.v)
        phase = .083*(i%11)
        angles = [phase+tau*j/18 for j in range(18)]
        hexagon = []
        for j in range(6):
            a = phase+j*tau/6
            b = a+tau/6
            for k in range(3):
                hexagon.append((axis.u*((3-k)*cos(a)+k*cos(b))+
                                axis.v*((3-k)*sin(a)+k*sin(b)))*(size*.43/3))
        loops = [bolt.circle(d*size,r*size,angles)
                 for d,r in [(-.16,1),(.04,1),(.19,.87),(.22,.75)]]
        for d in (.22,-.10):
            loops.append([hub+direction+axis.w*(d*size) for direction in hexagon])
        skin.strip(loops,["seal","nickel","alloy","steel","seal"],cap=True)


def throat(skin, axis):
    # The chamber terminates at the injector, 59 cm inboard of the lip.
    # Vanes turn about the central plug and seat in the outer shroud.
    axis.turn(skin,[
        (-.595,.268,None),(-.589,.273,"liner"),(-.554,.273,"carbon"),
        (-.551,.270,"oxide"),(-.551,.238,"nickel"),(-.554,.228,"gold"),
        (-.568,.224,"oxide"),(-.572,.216,"carbon"),(-.572,.111,"liner"),
        (-.542,.107,"oxide"),(-.528,.088,"nickel"),(-.468,.052,"carbon"),
        (-.444,.025,"oxide"),(-.442,.015,"alloy"),(-.444,.012,"liner")])
    axis.petals(skin,[(-.572,.109,.225,0),(-.567,.110,.225,.12),
                      (-.546,.113,.224,.92),(-.543,.117,.221,1)],
                24,.025,"oxide","nickel",.069)
    axis.turn(skin,[
        (-.571,.287,None),(-.550,.295,"carbon"),(-.490,.303,"oxide"),
        (-.380,.329,"carbon"),(-.200,.395,"carbon"),(-.108,.429,"oxide"),
        (-.072,.436,"alloy"),(-.061,.433,"oxide"),(-.057,.425,"carbon"),
        (-.062,.416,"nickel"),(-.095,.411,"oxide"),(-.225,.365,"carbon"),
        (-.344,.305,"oxide"),(-.398,.277,"carbon"),(-.439,.261,"gold"),
        (-.463,.258,"oxide"),(-.484,.260,"liner"),(-.517,.269,"carbon"),
        (-.554,.271,"nickel"),(-.571,.274,"liner"),(-.571,.287,"liner")])
    axis.petals(skin,[(-.422,.269,.282,0),(-.405,.274,.286,.08),
                      (-.350,.298,.309,.25),(-.230,.357,.372,.58),
                      (-.088,.406,.416,.90),(-.067,.414,.422,1)],
                32,.005,"oxide","carbon",.017)
    # Two offset rows keep the seals behind the expansion tiles shielded.
    axis.petals(skin,[(-.145,.420,.445,0),(-.118,.421,.448,.42),
                      (-.047,.427,.451,.81),(-.017,.430,.454,.98),
                      (-.012,.433,.451,1)],24,.004,"nickel","oxide",.021)
    axis.petals(skin,[(-.119,.451,.466,0),(-.098,.452,.468,.22),
                      (-.035,.441,.465,.76),(-.004,.435,.457,.96),
                      (0,.438,.452,1)],24,.012,"alloy","nickel",.025)


# Fairing stations: axial coordinate, half width, keel, crown. The root
# passes through the wing deck under the lower shoulder, as a welded flange.
STATIONS = (
    (8.10,.876,3.672,4.382),(8.22,.953,3.625,4.470),
    (8.57,1.020,3.588,4.565),(9.32,1.087,3.507,4.635),
    (10.45,1.112,3.405,4.607),(11.61,1.103,3.282,4.499),
    (12.49,1.089,3.153,4.389),(12.86,1.081,3.116,4.338),
    (13.19,1.072,3.118,4.294),(13.330,1.067,3.122,4.278),
)


def section(x):
    stations = STATIONS
    i = next((n for n in range(len(stations)-1) if x <= stations[n+1][0]),len(stations)-2)
    p,q = stations[i],stations[i+1]
    a,b = stations[max(0,i-1)],stations[min(i+2,len(stations)-1)]
    span = q[0]-p[0]
    t = (x-p[0])/span
    def value(k):
        m = (q[k]-a[k])*span/(q[0]-a[0])
        n = (b[k]-p[k])*span/(b[0]-p[0])
        return p[k]+t*(m+t*((3-2*t)*(q[k]-p[k])-(2-t)*m-(1-t)*n))
    return value(1),value(2),value(3)


def half_outline():
    # Common contour at the termination of the cowl. Splitting on the
    # centre web allows two circular openings without a planar boolean.
    f = .505/1.067
    chain = [(f*i/16,-1.) for i in range(16)]
    for j in range(65):
        angle = pi*(j/64-.5)
        chain.append((f+(1-f)*cos(angle),sin(angle)))
    return chain+[(f*i/16,1.) for i in range(15,-1,-1)]


def surface(x,u,v,inset=0):
    width,lower,upper = section(x)
    a = max(0,1-(x-8.10)/1.84)
    rake = (.29*u*u + .238*(1+v))*a*a
    crown = max(0,1-(x-8.10)/5.23)
    y = (width-inset)*u
    z = .5*(lower+upper)+v*(.5*(upper-lower)-inset)
    z -= crown * (.123*u*u)*max(0,v)
    return V((x+rake,y,z))


def intake(skin, outline):
    # A swept inlet duct opens through the leading cheek above the deck.
    def lip(q, half, rise):
        return [V((q+.273*u*u+.106*v, half*u, 4.112+rise*v-.028*u*u)) for u,v in outline]
    rings = [[surface(8.10,u,v) for u,v in outline]]
    for pos,w,h in [(8.375,.861,.210),(8.367,.838,.197),(8.367,.809,.177),
                    (8.375,.791,.162),(8.386,.784,.159),(8.410,.776,.155),
                    (8.451,.768,.149),(8.627,.737,.133)]:
        rings.append(lip(pos,w,h))
    # Join the compound curvature of the wing fairing to the throat with
    # continuous tangents. The lead edge turns more tightly at the tips.
    bends = []
    for (u,v),p,q,r in zip(outline,*rings[:3]):
        size = min(.064,(p-q).length*.38)
        a = p+(p-surface(8.11,u,v)).normalized()*size
        b = q+(q-r).normalized()*size
        bends.append((p,a,b,q))
    crown = []
    for j in range(1,9):
        t = j/9
        u = 1-t
        crown.append([p*(u**3)+a*(3*t*u*u)+b*(3*t*t*u)+q*(t**3) for p,a,b,q in bends])
    skin.strip(rings[:1]+crown+rings[1:],
               ["shell"]*(3+len(crown))+["edge","nickel","teal","seal","carbon"])
    skin.faces.append(tuple(range(len(skin.points)-len(outline),len(skin.points))))
    skin.tags.append("liner")

    # Depth and ends follow the duct instead of protruding through its rim.
    for i in range(-23,24):
        y = i*.0302
        u = abs(y)/.74
        edge = max(0,(u-.473)/.527)
        h = .135*sqrt(max(0,1-edge*edge))
        rings = []
        for d,t in [(-.95,.50),(-.90,1),(.91,1),(.97,.5)]:
            row = []
            for k in range(10):
                phi = tau*k/10
                q = .054*cos(phi)
                row.append(V((8.585+.274*u*u+.105*d*h/.135+q,
                              y+.0037*t*sin(phi)+q*.088,4.112-.028*u*u+h*d)))
            rings.append(row)
        skin.strip(rings,["nickel","carbon","nickel"],cap=True)
    spine = []
    for j in range(55):
        y = (j-27)/27
        x0 = 8.469+.27*y*y
        spine.append([V((x0+.060*cos(tau*k/14),y*.769,4.112-.028*y*y+.009*sin(tau*k/14))) for k in range(14)])
    skin.strip(spine,["alloy"]*(len(spine)-1),cap=True)


def twin_outlet(skin, half):
    # The cap midpoint is a real shared web between the two exhaust bores.
    profile = half + [(0,1-j/18) for j in range(1,36)]
    for side in (-1,1):
        centre = V((13.47,side*.505,3.70))
        axis = Axis(centre,Y,Z)
        border = [surface(13.330,side*u,v) for u,v in profile]
        angles = [atan2((p.z-centre.z),(p.y-centre.y)) for p in border]
        loops = [border]
        core = axis.circle(-.109,.493,angles)
        loops.extend([[a.lerp(b,t)+X*bulge for a,b in zip(border,core)]
                      for t,bulge in [(.098,.013),(.23,.019),(.39,.018),(.56,.008)]])
        for d,r in [(-.109,.493),(-.100,.482),(-.094,.478),(-.089,.472),
                    (-.093,.468),(-.127,.462),(-.164,.451),(-.324,.424),(-.585,.350)]:
            loops.append(axis.circle(d,r,angles))
        skin.strip(loops,["edge","edge","edge","seal","carbon","carbon","alloy",
                          "nickel","seal","carbon","liner","liner","liner"])
        skin.faces.append(tuple(range(len(skin.points)-len(angles),len(skin.points))))
        skin.tags.append("liner")
        throat(skin,axis)


def radiator(skin, rows, samples):
    # Make the service door, its seal and the vent one continuous part of
    # the fairing. The edge of the deleted lattice is the first section.
    a = next(i for i,s in enumerate(samples) if s[0]>=10.25)
    b = next(i for i,s in enumerate(samples) if s[0]>=11.79)
    l,r = 83,109
    skin.strip(rows,[mat for _,_,mat in samples[1:]],
               skip=lambda i,j:a<=i<b and l<=j<r)
    border = [(i,l) for i in range(a,b)]+[(b,j) for j in range(l,r)]
    border += [(i,r) for i in range(b,a,-1)]+[(a,j) for j in range(r,l,-1)]
    edges = [[rows[i][j] for i,j in border]]
    tags = []
    parameters = [(2*(i-a)/(b-a)-1,1-2*(j-l)/(r-l)) for i,j in border]

    def line(centre,length,width,depth,material):
        loop = []
        for t,u in parameters:
            scale = (abs(t)**7+abs(u)**7)**(-1/7)
            x = centre + scale*t*length
            y = scale*u*width
            loop.append(surface(x,y/section(x)[0],1)-Z*depth)
        edges.append(loop)
        tags.append(material)

    cx = 11.026
    line(cx,.696,.351,0,"shell")
    line(cx,.690,.345,.002,"shell")
    line(cx,.688,.343,.010,"edge")
    line(cx,.680,.335,.010,"seal")
    line(cx,.678,.333,.002,"edge")
    line(cx,.670,.325,0,"shell")
    # The air passage heads aft. Curved shoulders turn from the door
    # surface to the walls of the slot without a sharp cut edge.
    for i in range(1,10):
        t=i/9
        line(cx+.303*t,.670-.419*t,.325-.105*t,0,"shell")
    line(cx+.303,.243,.212,.002,"shell")
    line(cx+.303,.235,.204,.009,"edge")
    line(cx+.303,.232,.201,.015,"nickel")
    line(cx+.303,.228,.197,.022,"teal")
    line(cx+.303,.226,.195,.092,"carbon")
    line(cx+.303,.212,.181,.109,"liner")
    skin.strip(edges,tags)
    skin.faces.append(tuple(range(len(skin.points)-len(border),len(skin.points))))
    skin.tags.append("liner")

    # Blades overlap in plan without touching. The shortest blades meet
    # the two rounded corners rather than crossing the return of the lip.
    for k in range(-3,4):
        fins = []
        for j in range(17):
            t = (j-8)/8
            profile = []
            for i in range(16):
                phase = tau*i/16
                d = k*.060 + .031*cos(phase)
                x = cx+.303+d
                y = t*.198*max(.001,1-(abs(d)/.230)**7)**(1/7)
                h = .048-.027*cos(phase)+.004*sin(phase)
                profile.append(surface(x,y/section(x)[0],1)-Z*h)
            fins.append(profile)
        skin.strip(fins,["nickel"]*(len(fins)-1),cap=True)

    for x in (cx-.529,cx+.528):
        for y in (-.264,.264):
            here = surface(x,y/section(x)[0],1)
            u = (surface(x+.02,y/section(x+.02)[0],1)-here).normalized()
            retainer(skin,Axis(here,u,Y),1,.0008,0,.012)


def catches(skin):
    # Captive fasteners straddle each removable shoulder section.
    for x in (8.80,10.06,10.18,11.87,11.99,12.935):
        for side in (-1,1):
            for angle in (pi/7,pi/2.8):
                v = sin(angle)
                u = side*(.505+.562*cos(angle))/1.067
                here = surface(x,u,v)
                tangent = (surface(x+.01,u,v)-surface(x-.01,u,v)).normalized()
                normal = side*cos(angle)*Y+v*Z
                across = normal.cross(tangent).normalized()
                retainer(skin,Axis(here,tangent,across),1,.0013,0,.014)


def nacelle(y,label,collection,mats):
    skin = Skin()
    half = half_outline()
    outline = half[:-1]+[(-u,-v) for u,v in half[:-1]]
    samples = []
    # Rolled edges and a recessed expansion joint between removable cowls.
    breaks = [8.10,8.74,10.12,11.93,12.99,13.330]
    for j,(a,b) in enumerate(zip(breaks,breaks[1:])):
        material = "shell" if j<4 else "nickel"
        lo,hi = a + (.019 if j else 0), b - (.019 if b<13.33 else 0)
        n = max(3,round((hi-lo)/.064))
        for k in range(n+1):
            samples.append((lo+(hi-lo)*k/n,0,material))
        if b<13.33:
            samples.extend((b+dx,inset,mat) for dx,inset,mat in
                           [(-.010,.001,material),(-.006,.004,material),(-.005,.012,"edge"),
                            (.005,.012,"seal"),(.006,.004,"edge"),(.010,.001,material)])
    rows = [[surface(x,u,v,sink) for u,v in outline] for x,sink,_ in samples]
    radiator(skin,rows,samples)
    catches(skin)
    intake(skin,outline)
    twin_outlet(skin,half)
    obj = skin.finish(label + "  /  Twin fixed thrust", collection, mats)
    obj.location.y = y


def lift(x,y,z,label,collection,mats):
    # Discharge is along -Z. The visible lip turns back into a sleeve that
    # follows the aperture through the skin. All hardware lies above it.
    skin = Skin()
    axis = Axis((x,y,z),X,-Y)
    axis.turn(skin,[
        (-.032,.648,None),(.002,.651,"shell"),(.009,.650,"shell"),
        (.016,.642,"shell"),(.034,.600,"shell"),(.037,.593,"shell"),
        (.037,.589,"edge"),(.032,.583,"seal"),(.032,.576,"seal"),
        (.039,.572,"alloy"),(.042,.563,"alloy"),(.042,.552,"teal"),
        (.041,.529,"carbon"),(.036,.521,"nickel"),(.025,.517,"alloy"),
        (.012,.516,"oxide"),(-.017,.508,"carbon"),(-.065,.506,"carbon"),
        (-.152,.488,"oxide"),(-.197,.460,"nickel"),(-.234,.415,"carbon"),
        (-.254,.402,"gold"),(-.263,.397,"seal"),(-.281,.400,"liner"),
        (-.281,.523,"liner"),(-.084,.557,"liner"),(-.036,.560,"carbon"),
        (-.032,.648,"seal")],128)
    retainer(skin,axis,16,.041,.541,.0078)
    axis.turn(skin,[
        (-.289,.422,None),(-.281,.422,"liner"),(-.275,.414,"liner"),
        (-.274,.392,"carbon"),(-.261,.388,"nickel"),(-.255,.381,"oxide"),
        (-.255,.369,"carbon"),(-.274,.356,"liner"),(-.273,.170,"liner"),
        (-.247,.166,"oxide"),(-.212,.127,"carbon"),(-.210,.109,"oxide")])
    axis.petals(skin,[(-.268,.164,.368,0),(-.264,.166,.367,.05),
                      (-.241,.173,.373,.82),(-.237,.175,.370,1)],
                 28,.045,"oxide","nickel",.086)
    # Slightly cambered guide vanes, with their ends cut to the diameter
    # of the circular guide bearing. Seen from below they leave clear slots.
    for i in range(-5,6):
        loops = []
        for step in range(25):
            row = []
            t = (step-12)/12
            for j in range(24):
                a = tau*j/24
                chord = .061*cos(a)
                lateral = .011*sin(a)+.087*chord+.004*cos(2*a)
                xx = i*.087 + lateral
                depth = -.074 + chord
                radius = .508 + .18*(depth+.065)
                yy = sqrt(radius*radius-xx*xx)*t
                row.append(V((x+xx,y+yy,z-depth)))
            loops.append(row)
        skin.strip(loops,["oxide"]+["nickel"]*22+["oxide"],cap=True)
    return skin.finish(label+"  /  Recessed lift",collection,mats)


def build():
    c = bpy.data.collections.new("Engine cowls")
    bpy.context.collection.children.link(c)
    mats = palette()
    for side,label in [(-1,"Starboard"),(1,"Port")]:
        nacelle(side*3.66,label,c,mats)
        lift(-5.20,side*2,1.28,label+" forward",c,mats)
        lift(7.10,side*2.20,1.46,label+" aft",c,mats)
    return c
