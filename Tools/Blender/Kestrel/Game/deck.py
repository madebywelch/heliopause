"""Fit the walkable Kestrel sole and coaming to the lower window rabbet."""
import bpy
from bisect import bisect_right
from math import copysign, sin
from pathlib import Path
import runpy
from interior import DECK, Fixture, M, V, width
from mathutils.bvhtree import BVHTree


def ease(a, b, value):
    t = max(0, min(1, (value-a)/(b-a)))
    return t*t*(3-2*t)


def edges():
    # The lower and upper rails follow the same columns on the raked glass.
    # Trace one side from the joinery break to the stem, then come back on port.
    pane = bpy.data.objects['Panoramic quartz / wrap']
    verts = pane.data.vertices
    rows = []
    if len(verts) % 35:
        raise ValueError("Expected 35 vertices per Kestrel glazing section")
    for i in range(0, len(verts), 35):
        a, b = (pane.matrix_world @ verts[j].co - V((0, 0, DECK)) for j in (i, i+34))
        if -a.x < 5.55:
            continue
        rows.append((a, b))
    rows.reverse()
    rows.insert(0, (V((-5.55,-3.8775,.1707)), V((-5.55,-3.7106,2.2395))))
    for p in rows[-1]:
        p.y = 0
    return rows + [(V((a.x,-a.y,a.z)), V((b.x,-b.y,b.z))) for a,b in reversed(rows[:-1])]


def profile(edge, i):
    p = edge[i][0]
    fore = -p.x
    # At the nose, inset along the plan normal. A simple beam reduction makes
    # the two sides cross at the stem, projecting the gutter outside the hull.
    tangent = edge[min(i+1,len(edge)-1)][0] - edge[max(0,i-1)][0]
    normal = V((-tangent.y*ease(5.55,7,fore), tangent.x, 0)).normalized()
    aft = 1-ease(5.55,8,fore)
    bow = ease(11.05,13.50,fore)
    rail = .205 + .3325*aft + .305*bow
    sole = .063 + .296*bow
    return p, normal, rail, sole, aft


def coaming(group, edge):
    f = Fixture('Bridge | Coaming and perimeter drain', group)
    sections = []
    for i in range(len(edge)):
        p, n, rail, sole, aft = profile(edge, i)
        def at(d, h):
            return V((p.x,p.y,h)) - n*(rail-d)
        # The lip is rolled under the gasket. The recessed band is powered
        # by the same deck lighting circuit as the aft joinery.
        rim = rail-.062
        top = .211+.029*aft
        sections.append([
            at(.027,.014), at(.027,.047), at(.022,.055), at(.020,.065),
            at(.020,.104), at(.023,.109), at(.023,.120), at(.012,.122),
            at(.004,.129), at(0,.139), at(0,top-.023), at(.004,top-.012),
            at(.014,top-.004), at(.026,top), at(rim-.029,top),
            at(rim-.018,top-.005), at(rim-.005,p.z+.024), at(rim+.014,p.z+.003)
        ])
    trim = ['Ebony','Ebony','Bronze','Smoked','Ebony','Night light','Ebony',
            'Smoked','Smoked','Smoked','Smoked','Smoked','Smoked','Smoked',
            'Smoked','Ebony','Ebony']
    # The section runs up the *inside* of the rail then out toward the glass.
    for row in sections:
        f.points.extend(row)
    for i in range(len(sections)-1):
        for j, finish in enumerate(trim):
            a = len(sections[i])*i+j
            b = a+len(sections[i])
            f.face((a,b,b+1,a+1),finish,False)
    f.flush()


def canopy(edge):
    # Follow the outer bead of the tensioned headliner. Ahead of its last
    # transverse seam, the strip closes the return under the visor.
    f = Fixture('Bridge | Canopy welt', bpy.data.collections['Salon canopy'])
    for i, (_, p) in enumerate(edge):
        tangent = edge[min(i+1,len(edge)-1)][1] - edge[max(0,i-1)][1]
        outward = V((-tangent.y*ease(5.55,7,-p.x),tangent.x,0)).normalized()
        outer = p - outward*.047 - V((0,0,.0125))
        fore = min(11.52,-p.x)
        beam = .877*width(-fore)
        u = min(1,abs(p.y)/1.845)
        height = 2.1055-.011*(fore-5.35)**2+.55*ease(8.8,13.05,fore)
        inner = V((-fore,copysign(beam*u,p.y),height+.084*(1-u**3)))
        across = (outer-inner).normalized()
        f.points.extend([inner,inner+.026*across-V((0,0,.008)),
                         inner+.043*across-V((0,0,.010)),inner+.049*across-V((0,0,.010)),
                         outer-.036*across-V((0,0,.017)),outer])
        if i:
            for j,mat in enumerate(('Ebony','Smoked','Bronze','Charcoal hide','Ebony')):
                a = (i-1)*6+j
                f.face((a,a+1,a+7,a+6),mat,False)
    # The underside of the welt and the upholstered ceiling follow different
    # curves at the bow. Turn the inboard edge up into the smoked substrate.
    f.flush()
    # Keep the six-vertex end profiles intact. liner.junction takes its
    # splice from both ends of the finished welt.
    seal = Fixture('Bridge | Canopy return',f.collection)
    for i,inner in enumerate(f.points[::6]):
        seal.points.extend((inner,inner+V((0,0,.056))))
        if i:
            a = (i-1)*2
            seal.face((a,a+2,a+3,a+1),'Ebony',False)
    seal.flush()


def floor(edge):
    former = bpy.data.objects['Salon | Quarter-sawn sole']
    group = former.users_collection[0]
    bpy.data.objects.remove(former, do_unlink=True)
    f = Fixture('Salon | Quarter-sawn sole', group)
    # Station the ends under the coaming. Every plank is scribed on both
    # corners, even at the most strongly swept section ahead of the console.
    plan = [(3.94,-1.36),(3.94,3),(3.91,4),(3.86,5)]
    for i in range(len(edge)//2+1):
        p,n,rail,sole,aft = profile(edge,i)
        q = p - n*sole
        plan.append((-q.y,-q.x))
    plan.reverse()
    ys = [u for u,x in plan]
    if ys != sorted(ys):
        raise ValueError("The forward deck outline must taper continuously")
    def length(y):
        y = abs(y)
        i = min(len(plan)-2,max(0,bisect_right(ys,y)-1))
        a,x = plan[i]
        b,v = plan[i+1]
        return x+(v-x)*(y-a)/(b-a)
    for j in range(-22,23):
        y = j*.18
        w = .178
        if abs(j)==22:
            y,w = copysign(3.899,y),.056
        end = 1.359
        start = terminal = -length(y)
        while start < end-.001:
            joint = min(end,start+3.02+.45*sin(21*j+start))
            if end-joint < .43:
                joint = end
            base = len(f.points)
            f.panel(((start+joint)*.5,y,.011), (joint-start-.002,w,.014),
                    'Floor',.003,.0015,steps=2)
            if start == terminal:
                for p in f.points[base:]:
                    if p.x < start+.01:
                        p.x += -length(p.y)-start
            start = joint
    # A dark bedding layer behind the narrow timber joints extends beyond
    # the original sandwich deck, which stops over a metre short of the stem.
    tip = len(f.points)
    f.points.append((-plan[0][1],0,.003))
    for u,x in plan[1:]:
        f.points.extend([(-x,-u,.003),(-x,u,.003)])
        a = len(f.points)-2
        if a==tip+1:
            f.face((tip,a,a+1),'Ebony',False)
        else:
            f.face((a-2,a,a+1,a-1),'Ebony',False)
    for x,y,w,h,mat in ((-9.415,0,2.817,4.43,'Graphite'),(-3.36,-1.58,3.85,2.46,'Wool')):
        f.panel((x,y,.022),(w,h,.009),'Ebony',.36,.003)
        f.panel((x,y,.028),(w-.055,h-.055,.007),mat,.338,.002)
    f.panel((1.4095,0,.012),(.10,1.477,.016),'Smoked',.009,.002)
    for side in (-1,1):
        f.panel((1.4095+side*.036,0,.0205),(.005,1.436,.002),'Bronze',.001,.00045)
    # Probe the actual boards, runner and joint backing. Bounds alone miss
    # the staircase-shaped gaps left by square plank ends on a curved hull.
    tree = BVHTree.FromPolygons(f.points, f.faces)
    for i in range(len(edge)):
        p,n,rail,_,_ = profile(edge,i)
        lip = p - n*(rail-.027)
        lip.z = .05
        for step in range(21):
            origin = V((-5.55,0,.05)).lerp(lip,step/20)
            if tree.ray_cast(origin,(0,0,-1),.05)[0] is None:
                raise ValueError(f"Missing finished floor under {origin}")
    f.flush()


def port_lift():
    # The original tooling chart used the flatter starboard boarding section
    # for both aft cut-outs. Register the port rim to its actual lift stator.
    # Resample only the inner flange. The surrounding port loft stays put.
    for suffix, count, edge in (('006',39,-1),('007',45,0)):
        port = bpy.data.objects['Lift well / aperture.'+suffix].data
        template = bpy.data.objects['Lift well / aperture.'+('002' if edge else '003')].data
        for i in range(0,len(port.vertices),count):
            row = port.vertices[i:i+count]
            rim = template.vertices[i+count-1 if edge else i].co
            old = row[edge].co.y
            dz = rim.z-row[edge].co.z
            shift = -rim.y-old
            for vertex in row:
                co = vertex.co
                u = 1-ease(.025,.69,abs(co.y-old))
                co.y += shift*u
                co.z += dz*u
        port.update()


def retainers():
    # The design scene placed just the open heads of the fasteners. Form
    # the shanks down to the curved shell on the same axes as the sockets.
    for section in ('Upper aeroshell','Lower monocoque'):
        collection = bpy.data.collections[section]
        obj = next(o for o in collection.objects if o.name.startswith('Flush titanium retainers'))
        vertices = obj.data.vertices
        if len(vertices)%30:
            raise ValueError('Expected three ten-sided rings per titanium retainer')
        for i in range(0,len(vertices),30):
            base = vertices[i:i+10]
            a = sum((v.co for v in base),V())/10
            b = sum((v.co for v in vertices[i+20:i+30]),V())/10
            n = (b-a).normalized()
            # Source/detail.py sets the lower row 25 mm above the laminate.
            # The other fixings land either on a hatch or the 8 mm roof seam.
            length = .027 if section=='Lower monocoque' else .023
            for v in base:
                v.co -= n*length
        obj.data.update()


def lift_flange():
    # The aft cut runs on shorter sections than the rest of the keel. Loft
    # a turned return at each splice from the actual ends of the castings.
    group = bpy.data.collections['Lower monocoque']
    backing = Fixture('Lift well / return',group)
    # Match the two lofts to the same waterline at the splice. The split
    # chart has fewer divisions than the continuous keel at both ends.
    keel = {}
    for ob in group.objects:
        if not ob.name.startswith('Lower shell'):
            continue
        for row in (ob.data.vertices[:117],ob.data.vertices[-117:]):
            keel[round(row[0].co.x,2),copysign(1,row[-1].co.y)] = [
                (abs(v.co.y),v.co.z) for v in row]
    for i in range(8):
        name = 'Lift well / aperture'+('.%03d'%i if i else '')
        count = 45 if i%2 else 39
        mesh = bpy.data.objects[name].data
        vertices = mesh.vertices
        for row in (vertices[:count],vertices[-count:]):
            sections = []
            profile = keel[round(row[0].co.x,2),copysign(1,row[-1].co.y)]
            for v in row:
                x,y,z = v.co
                j = max(1,min(len(profile)-1,bisect_right(profile,(abs(y),float('inf')))))
                a,b = profile[j-1]
                c,d = profile[j]
                z = v.co.z = b+(d-b)*(abs(y)-a)/(c-a)
                sections.append([(x+u,y,z-DECK+h) for u,h in (
                    (-.032,.015),(0,-.011),(.032,.015),(.032,.028),(-.032,.028))])
            if row[0].co.y<row[-1].co.y:
                sections.reverse()
            backing.skin(sections,'Smoked')
        mesh.update()
    backing.panel((12.682,0,.988),(.032,.37,.198),'Smoked',.008,.004)
    backing.flush()


def torque_spacers():
    # Each upper torque arm is a fork. The cross sleeve rides with the fork
    # halfway between the shoulder pin and elbow, clear of the lower links.
    gear = bpy.data.collections['Landing gear']
    for link in list(gear.objects):
        if not link.name.startswith('Upper torque link'):
            continue
        arms = list(link.children)
        centers = [arm.matrix_local @ (sum((V(v) for v in arm.bound_box),V())/8)
                   for arm in arms]
        if len(arms)!=2 or abs((centers[1]-centers[0]).length-.170)>.001:
            raise ValueError('Invalid torque fork spacing on '+link.name)
        M['Link titanium'] = arms[0].data.materials[0]
        spacer = Fixture('Torque spacer',gear)
        origin = arms[0].matrix_local.translation
        spacer.rod([p-origin for p in centers],.016,'Link titanium',sides=24)
        ob = spacer.flush()
        ob.parent = link
        ob.location = origin


def prepare():
    port_lift()
    runpy.run_path(str(Path(__file__).with_name('flank.py')))['mirror']()
    torque_spacers()
    lift_flange()
    retainers()
    edge = edges()
    for ob in list(bpy.data.collections['Pressure deck'].objects):
        if ob.name.startswith(('Sill / collection manifold','Coaming / warm light')):
            bpy.data.objects.remove(ob,do_unlink=True)
    floor(edge)
    canopy(edge)
    fascia = bpy.data.objects['Bridge | Swept composite fascia']
    # Keep the chair, steering controls and MFD seats fixed. Sweep back only
    # the ends past the instrument cradle, preserving the rounded end caps.
    mesh = fascia.data
    # The ash moulding runs around the fascia in the opposite direction
    # from the leather and enamel sections in the original loft.
    for face in mesh.polygons:
        if mesh.materials[face.material_index].name == 'Kestrel cabin | Ash':
            face.flip()
    support = set()
    for poly in mesh.polygons:
        if mesh.materials[poly.material_index].name in ('Kestrel cabin | Ebony','Kestrel cabin | Pewter'):
            support.update(poly.vertices)
    for v in mesh.vertices:
        p = v.co
        u = abs(p.y)
        if u <= 1.46:
            continue
        if v.index in support:
            # Translate the outboard bearings as complete parts.
            p.y = copysign(u-.11,p.y)
            p.x -= .127*(1.77**2-1.66**2)
        else:
            # Preserve the original quadratic sweep across the shorter chord.
            y = 1.46 + .52*(u-1.46)
            p.y = copysign(y,p.y)
            p.x -= .127*(u*u-y*y)
            p.z += .027*(max(0,u-2.18)/.18)**2
    if any(abs(v.co.y) > 1.94 for v in mesh.vertices):
        raise ValueError("Fascia exceeds its outboard collider and blocks the bow aisle")
    fascia.data.update()
    coaming(fascia.users_collection[0], edge)
