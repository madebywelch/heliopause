"""Single pilot station for the flight-ready Kestrel."""
import bpy
import bmesh
from interior import DECK, Fixture, M, V, AX, AY, Z, rotate


def fit_shells(ob, select, offset=None):
    # Each machined part is a closed connected shell. Keep the original
    # upholstery, cantilevers and curved fascia intact in the game export.
    mesh = bmesh.new()
    mesh.from_mesh(ob.data)
    removed = []
    shells = 0
    for seed in mesh.verts:
        if seed.tag:
            continue
        seed.tag = True
        island = [seed]
        for vertex in island:
            for edge in vertex.link_edges:
                other = edge.other_vert(vertex)
                if not other.tag:
                    other.tag = True
                    island.append(other)
        lo = V(tuple(min(v.co[i] for v in island) for i in range(3)))
        hi = V(tuple(max(v.co[i] for v in island) for i in range(3)))
        if select((lo + hi) * .5, hi - lo):
            if offset is not None:
                for vertex in island:
                    vertex.co += offset
            else:
                removed.extend(island)
            shells += 1
    bmesh.ops.delete(mesh, geom=removed, context='VERTS')
    mesh.to_mesh(ob.data)
    mesh.free()
    return shells


def displays(bridge):
    # Mirror KestrelHelm.PanelPose. The live glass sits 1.5 mm proud of
    # the black ceramic inserts, with clear space even at the rail corners.
    rack = Fixture('Bridge | Instrument cradle', bridge)
    for i in (-1, 0, 1):
        yaw = rotate('Z', i * 19.8)
        pivot = V((-8.92, -.91, 0))
        p = pivot + yaw @ V((-1.051, 0, 1.037))
        screen = yaw @ rotate('Y', -18) @ AX
        keys = yaw @ rotate('Y', -40) @ AX
        k = pivot + yaw @ V((-.995, 0, .895))
        base = pivot + yaw @ V((-1.067, 0, .736))
        rack.panel(base, (.189, .284, .018), 'Ebony', .044, .005, yaw)
        rack.panel(base + Z*.011, (.162, .244, .011), 'Pewter', .037, .003, yaw)
        rack.panel(base + Z*.107, (.095, .193, .204), 'Smoked', .034, .012, yaw)
        for center, q, w, h, depth in ((p, screen, .346, .221, .054), (k, keys, .315, .046, .042)):
            rack.panel(center - q@Z*(depth*.5+.009), (w,h,depth), 'Pewter', .018, .006, q)
            rack.panel(center - q@Z*.008, (w-.006,h-.006,.013), 'Ebony', .015, .003, q)
            for side in (-1,1):
                rack.disc(center+q@V((side*(w*.5-.009),0,-.001)), .0026,.0018,'Aluminium',q,16,.0004)
    rack.flush()


def controls(bridge):
    fixed = Fixture('Bridge | Control bearings', bridge)
    for s, name in ((1, 'Stick'), (-1, 'Throttle')):
        p = V((-9.107, -.91 + s*.351, .705))
        hand = Fixture('Bridge | ' + name, bridge)
        fixed.panel(p-Z*.005,(.126,.091,.015),'Ebony',.029,.006)
        fixed.disc(p,.039,.019,'Pewter')
        fixed.disc(p+Z*.009,.033,.007,'Graphite')
        if s == 1:
            hand.rod([p, p+V((-.007,0,.057)),p+V((-.029,0,.115)),p+V((-.022,0,.147))],
                     [.019,.018,.022,.027],'Charcoal hide',sides=24)
            hand.disc(p+V((-.022,0,.147)),.025,.012,'Ebony')
        else:
            hand.rod([p,p+V((.021,0,.073))],.012,'Aluminium',sides=20)
            hand.disc(p+V((.021,0,.073)),.0235,.111,'Charcoal hide',AY,b=.007)
            hand.disc(p+V((.021,-.056,.073)),.018,.006,'Bronze',AY)
        hand.flush()
    fixed.flush()


def fair(objects):
    """Raise the forward crown into the existing cabin roof, keeping the sill fixed."""
    def lift(point, offset):
        x = -point.co.x - offset.x
        z = point.co.z + offset.z
        if x <= 8.8 or z <= 2.62:
            return
        u = min(1, (x - 8.8) / 4.25)
        v = min(1, (z - 2.62) / 1.16)
        point.co.z += .55 * (u*u*(3-2*u)) * (v*v*(3-2*v))

    for ob in objects:
        if ob.type not in ('MESH', 'CURVE') or all(p[0] + ob.location.x >= -8.8 for p in ob.bound_box):
            continue
        if ob.type == 'MESH':
            for vertex in ob.data.vertices:
                lift(vertex, ob.location)
            ob.data.update()
        else:
            for spline in ob.data.splines:
                for point in spline.points:
                    lift(point, ob.location)


def windscreen():
    # Move the glazing, seals, fittings and liner on the same contour.
    for name in ('Upper aeroshell', 'Observation glazing', 'Salon canopy'):
        fair(bpy.data.collections[name].objects)


def visor():
    # Use the actual paired crown laminates as patterns for the dark lining
    # between the headliner and the forward seal. An inset on all three axes
    # keeps the fabric inside the shell even on the vertical turns.
    liner = Fixture('Bridge | Visor lining', bpy.data.collections['Salon canopy'])
    for ob in bpy.data.collections['Upper aeroshell'].objects:
        if not ob.name.startswith('Crown fairing') or all(p[0] >= -9 for p in ob.bound_box):
            continue
        mesh = bmesh.new()
        mesh.from_mesh(ob.data)
        bmesh.ops.bisect_plane(mesh, geom=list(mesh.verts)+list(mesh.edges)+list(mesh.faces),
                               plane_co=(-9,0,0), plane_no=(1,0,0), clear_outer=True)
        mesh.verts.index_update()
        base = len(liner.points)
        for vertex in mesh.verts:
            x,y,z = vertex.co
            liner.points.append((x+.009, y*.994, z-DECK-.018))
        for face in mesh.faces:
            liner.face(tuple(base+v.index for v in reversed(list(face.verts))), 'Charcoal hide')
        mesh.free()
    liner.flush()


def prepare():
    windscreen()
    fascia = bpy.data.objects['Bridge | Swept composite fascia']
    bridge = fascia.users_collection[0]
    # Remove both pedal boxes, six inert displays and the fixed compass.
    fit_shells(fascia, lambda p, d: d.y < 4 and (p.z > .61 or .15 < abs(p.y) < 1.60))
    bpy.data.objects.remove(bpy.data.objects['Bridge | Port suspension chair'], do_unlink=True)
    chair = bpy.data.objects['Bridge | Starboard suspension chair']
    fit_shells(chair, lambda p, d: p.x < -9.02 and p.z > .68)
    # Set the loose throw cushions into the seat upholstery, piping included.
    fit_shells(bpy.data.objects['Salon | Sectional seating'],
               lambda p, d: .62 < p.z < .71 and d.z > .21 and d.x < .65 and d.y < .65,
               offset=V((0, 0, -.034)))
    # The planter is solid. Strip its three false drawer fronts, trims and pulls.
    planter = bpy.data.objects['Salon | Atrium planter']
    removed = fit_shells(planter, lambda p, d: p.x > -5.46 and .20 < p.z < .70 and d.x < .05)
    if removed != 9:
        raise ValueError(f"Expected nine pieces on the planter face, found {removed}")
    # Leaf blades were open sheets and disappeared when seen from below.
    # Give only those sheets a thin underside, leaving the stems untouched.
    mesh = bmesh.new()
    mesh.from_mesh(planter.data)
    blades = [face for face in mesh.faces if any(edge.is_boundary for edge in face.edges)]
    if blades:
        bmesh.ops.solidify(mesh, geom=blades, thickness=.00045)
        # Solidify visits open edges in allocation order. Pack identical
        # leaf faces in the same order across fresh Blender processes.
        ordered = sorted(mesh.faces, key=lambda face: tuple(tuple(v.co) for v in face.verts))
        rank = {face:i for i, face in enumerate(ordered)}
        mesh.faces.sort(key=rank.get)
        mesh.to_mesh(planter.data)
    mesh.free()
    for mat in bpy.data.materials:
        if mat.name.startswith('Kestrel cabin | '):
            M[mat.name.split(' | ',1)[1]] = mat
    visor()
    displays(bridge)
    controls(bridge)
