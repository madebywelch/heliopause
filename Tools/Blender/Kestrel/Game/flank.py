"""Starboard side of the Kestrel: the curve of her port side, with one door cut from its plates.

The design scene has a flat box round the old folding stairs. `mirror` lays the port
skin over it, `openings` cuts the side door and the lid of the ladder slot out of the
finished plates and gives both to the bodies that boarding.py made for them."""
from functools import lru_cache
import math
from math import cos, pi, sin, sqrt
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector
import boarding as source


CX, DECK = source.CX, source.DECK
HALF, SILL, HEAD = .56, -.014, 2.08     # the opening, height above the deck
GAP = .010                              # joint round the leaf
SLOT = .275, -.188, -.022               # half width, bottom and top of the ladder slot
SPAN = .42, 7.72                        # stations that the old box reached

text = Path(source.__file__).with_name('Kestrel.py').read_text()
chart = dict(V=Vector, lru_cache=lru_cache, math=math, sin=sin, cos=cos, pi=pi, sqrt=sqrt)
exec(text[text.index('def line('):text.index('def shell(')], chart)
W, B, S, T = (chart[k] for k in 'WBST')


def beam(x, z):
    """Half width of the natural hull at a station, z above the ground."""
    w, low, knuckle, cap = W(x), B(x), S(x), T(x)
    if z > knuckle:
        return w*(1-.043*min(1, (z-knuckle)/(cap-knuckle))**1.26)
    c = 1-max(0, (z-low)/(knuckle-low))**(1/1.45)
    return w*sqrt(max(0, 1-c*c))


def skin(x, y, off=0):
    """Point on the hull in the frame of boarding.Parts, x aft of the middle of the
    door and y above the deck, moved out along the normal."""
    def at(x, y):
        return Vector((x, beam(CX+x, DECK+y), DECK+y))
    p, e = at(x, y), .004
    n = (at(x, y+e)-at(x, y-e)).cross(at(x+e, y)-at(x-e, y)).normalized()
    return p+n*(off if n.y > 0 else -off)


def outline(half, low, high, top, foot):
    """Rounded opening as (x, y), counterclockwise. The same number of points for every size."""
    corners = ((half-top, high-top, top, 0), (top-half, high-top, top, 1),
               (foot-half, low+foot, foot, 2), (half-foot, low+foot, foot, 3))
    ring = []
    for k, (x, y, r, turn) in enumerate(corners):
        arc = [(x+r*cos(pi/2*(turn+i/10)), y+r*sin(pi/2*(turn+i/10))) for i in range(11)]
        nx, ny, nr, nt = corners[(k+1) % 4]
        a, b = arc[-1], (nx+nr*cos(pi/2*nt), ny+nr*sin(pi/2*nt))
        n = 24 if k % 2 else 12
        ring += arc+[(a[0]+(b[0]-a[0])*i/n, a[1]+(b[1]-a[1])*i/n) for i in range(1, n)]
    return ring


def mirror():
    """Runs after the port lift rims are fitted and before anything is built on the skin."""
    low, high = SPAN
    for group in ('Upper aeroshell', 'Lower monocoque'):
        col = bpy.data.collections[group]
        port = []
        for ob in list(col.objects):
            if ob.type == 'CURVE':
                points = [p.co for s in ob.data.splines for p in s.points]
            else:
                points = [v.co for v in ob.data.vertices]
            points = [ob.matrix_world @ Vector(p[:3]) for p in points]
            if max(p.x for p in points) < low or min(p.x for p in points) > high:
                continue
            if ob.name.startswith(('Flush titanium retainers', 'Hex sockets')):
                fasteners(ob, 30 if ob.name.startswith('Flush') else 6)
            elif ob.name.startswith('Lift well / aperture'):
                continue
            elif max(p.y for p in points) < .001:
                bpy.data.objects.remove(ob, do_unlink=True)
            # The washroom window is on the port side only.
            elif min(p.y for p in points) > -.001 and not ob.name.startswith(
                    ('Port recess', 'Reflective port', 'Port bridge')):
                port.append(ob)
        for ob in port:
            twin = ob.copy()
            twin.data = reflect(ob.data)
            col.objects.link(twin)
    # The rims of the aft lift are found by name.
    for starboard, twin in (('002', '006'), ('003', '007')):
        bpy.data.objects['Lift well / aperture.'+starboard].data = reflect(
            bpy.data.objects['Lift well / aperture.'+twin].data)


def reflect(data):
    data = data.copy()
    if isinstance(data, bpy.types.Curve):
        for spline in data.splines:
            for p in spline.points:
                p.co.y *= -1
    else:
        for v in data.vertices:
            v.co.y *= -1
        data.flip_normals()
        data.update()
    return data


def fasteners(ob, size):
    """Screw heads of both sides share a mesh, size vertices each."""
    data = ob.data
    faces = [[] for _ in range(len(data.vertices)//size)]
    for face in data.polygons:
        faces[face.vertices[0]//size].append([i % size for i in face.vertices])
    points, polys = [], []

    def add(verts, shape):
        first = len(points)
        points.extend(verts)
        polys.extend([first+i for i in f] for f in shape)
    for k, shape in enumerate(faces):
        verts = [v.co.copy() for v in data.vertices[k*size:(k+1)*size]]
        c = sum(verts, Vector())/size
        inside = SPAN[0] < c.x < SPAN[1]
        if c.y < 0 and inside:
            continue
        add(verts, shape)
        window = 2.3 < c.x < 5.2 and 3.5 < c.z < 4.35
        if inside and not window:
            add([Vector((v.x, -v.y, v.z)) for v in verts], [f[::-1] for f in shape])
    me = bpy.data.meshes.new(data.name)
    me.from_pydata(points, [], polys)
    me.materials.append(data.materials[0])
    ob.data = me


def split(data, ring):
    """bmesh of a mesh cut along the outline, and the faces that lie in it."""
    bm = bmesh.new()
    bm.from_mesh(data)
    lo, hi = (Vector([pick(p[k] for p in ring) for k in (0, 1)]) for pick in (min, max))

    def near(f):
        x, z = [v.co.x-CX for v in f.verts], [v.co.z-DECK for v in f.verts]
        return max(v.co.y for v in f.verts) < -3 and max(x) > lo[0] and min(x) < hi[0] and max(z) > lo[1] and min(z) < hi[1]
    inner = [f for f in bm.faces if near(f)]
    for (ax, ay), (bx, by) in zip(ring, ring[1:]+ring[:1]):
        if not inner:
            break
        co, out = Vector((CX+ax, 0, DECK+ay)), Vector((by-ay, 0, ax-bx)).normalized()
        parts = [*inner, *(e for f in inner for e in f.edges), *(v for f in inner for v in f.verts)]
        parts = bmesh.ops.bisect_plane(bm, geom=list(dict.fromkeys(parts)), dist=1e-6, plane_co=co, plane_no=out)['geom']
        inner = [f for f in parts if isinstance(f, bmesh.types.BMFace) and (f.calc_center_median()-co).dot(out) < 0]
    return bm, inner


def cut(ring, leaf, body, label):
    """Open the hull along ring. What lies in the smaller outline leaf goes to the body."""
    found = 0
    for group in ('Upper aeroshell', 'Lower monocoque'):
        for ob in list(bpy.data.collections[group].objects):
            box = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
            if min(p.y for p in box) > -3 or min(p.x for p in box) > CX+HALF or max(p.x for p in box) < CX-HALF:
                continue
            data = ob.data if ob.type == 'MESH' else bpy.data.meshes.new_from_object(
                ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
            bm, inner = split(data, ring)
            if not inner:
                bm.free()
                continue
            if ob.modifiers or ob.matrix_world != ob.matrix_world.Identity(4):
                raise ValueError(f'{ob.name} crosses the {label} and has a modifier or a frame of its own')
            found += 1
            piece, keep = split(data, leaf)
            keep = set(keep)
            bmesh.ops.delete(piece, geom=[f for f in piece.faces if f not in keep], context='FACES')
            plate = bpy.data.meshes.new('Entry  /  '+label)
            piece.to_mesh(plate)
            for m in data.materials:
                plate.materials.append(m)
            piece.free()
            for v in plate.vertices:
                v.co -= body.location
            made = bpy.data.objects.new(plate.name, plate)
            body.users_collection[0].objects.link(made)
            made.parent = body
            bmesh.ops.delete(bm, geom=inner, context='FACES')
            if ob.type == 'MESH':
                bm.to_mesh(ob.data)
            else:
                bm.to_mesh(data)
                name = ob.name
                bpy.data.objects.remove(ob, do_unlink=True)
                bpy.data.collections[group].objects.link(bpy.data.objects.new(name, data))
            bm.free()
    if not found:
        raise ValueError(f'No hull plate where the {label} should be')


def openings():
    cut(outline(HALF, SILL, HEAD, .24, .07), outline(HALF-GAP, SILL+GAP, HEAD-GAP, .23, .06),
        bpy.data.objects['Side door'], 'Door plating')
    half, low, high = SLOT
    cut(outline(half, low, high, .02, .02), outline(half-.005, low+.005, high-.005, .015, .015),
        bpy.data.objects['Ladder lid'], 'Lid plating')
