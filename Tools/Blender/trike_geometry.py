"""Sheet metal, castings, tube and lettering for the cargo trike.

Millimetres on right, up and forward axes. A field maps two drawing coordinates
to a pressed surface, so panels are laid out in elevation like a real drawing.
"""
from math import atan2, cos, hypot, pi, sin, radians, tau

import bpy
import numpy as np
from mathutils import Vector
from mathutils.geometry import delaunay_2d_cdt

right, up, forward = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
verts, faces, slots, solid = [], [], [], []
slack, glowing = 0, ()


def coarse(mm, lamps=()):
    """Draw what follows to within this distance of the real shape, for a mesh seen from further away. Zero is exact.
    Lamps are finishes that shine, and are noticed when they are smaller."""
    global slack, glowing
    slack, glowing = mm, lamps


def unseen(points, mat):
    """Too small to be noticed. A long thin line goes as soon as it is thinner than the slack."""
    less = .35 if mat in glowing else 1
    p = np.array([tuple(q) for q in points])
    p = p - p.mean(0)
    size = sorted(np.ptp(p @ np.linalg.svd(p, full_matrices=False)[2].T, axis=0))[::-1]
    return size[0] < 3 * less * slack or size[1] < 1.5 * less * slack


def straighten(paths, closed, least):
    """Steps to keep on parallel polylines, so none of them strays from its drawing. Paths, then steps, then xyz."""
    n = paths.shape[1]
    keep = {0}

    def split(a, b):
        if b - a < 2:
            return
        start, end = paths[:, a, None], paths[:, b % n, None]
        middle, chord = paths[:, a + 1:b], end - start
        t = np.clip((middle - start) @ chord.transpose(0, 2, 1) / np.maximum((chord ** 2).sum(-1, keepdims=True), 1e-9), 0, 1)
        off = np.linalg.norm(middle - start - t * chord, axis=2).max(0)
        k = int(off.argmax())
        if off[k] > .45 * slack:
            keep.add(a + 1 + k)
            split(a, a + 1 + k)
            split(a + 1 + k, b)
    if closed:
        far = int(np.linalg.norm(paths - paths[:, :1], axis=2).max(0).argmax())
        keep.add(far)
        split(0, far)
        split(far, n)
    else:
        keep.add(n - 1)
        split(0, n - 1)
    if len(keep) < least:
        keep = {round(i * n / least) % n for i in range(least)} if closed else set(range(n))
    return sorted(keep)


def emit(mat, points, polys, closed=False):
    """Append faces wound about their outward normal. Closed solids are oriented on export."""
    first = len(verts)
    verts.extend((p[0] * .001, p[2] * .001, p[1] * .001) for p in points)
    faces.extend(tuple(first + i for i in reversed(poly)) for poly in polys)
    slots.extend([mat] * len(polys))
    solid.extend([closed] * len(polys))


def sweep(mat, rings, closed=False):
    """Join equal sections into one solid, including returns under wheel arches."""
    if slack:
        if unseen((p for ring in rings for p in ring), mat):
            return
        block = np.array([[tuple(p) for p in ring] for ring in rings])
        block = block[:, straighten(block, True, min(4, len(rings[0])))]
        block = block[straighten(block.transpose(1, 0, 2), closed, 3 if closed else 2)]
        rings = [[Vector(p) for p in ring] for ring in block]
    n = len(rings[0])
    assert all(len(ring) == n for ring in rings)
    polys = []
    for j in range(0 if closed else 1, len(rings)):
        a, b = (j - 1) % len(rings) * n, j * n
        polys += [(a + i, a + (i + 1) % n, b + (i + 1) % n, b + i) for i in range(n)]
    if not closed:
        end = len(rings) * n
        polys += [tuple(range(n)), tuple(range(end - n, end))]
    emit(mat, [p for ring in rings for p in ring], polys, True)


def profile(center, u, v, width, height, r, steps=3):
    x, y = width * .5 - r, height * .5 - r
    assert x > 0 and y > 0 and r > 0
    return [center + u * (x * a + r * cos(t)) + v * (y * b + r * sin(t))
            for i, (a, b) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1)))
            for j in range(steps + 1) for t in [(i + j / steps) * pi / 2]]


def panel(mat, center, size, r, bevel, u=right, v=up, steps=None):
    """Rounded block. Small parts get a plain chamfer, larger ones a rolled edge."""
    w, h, d = size
    center = Vector(center)
    steps = steps or (1 if r < 5 else 2 if r < 12 else 3)
    edge = ((0, 1), (.3, .3), (1, 0)) if bevel >= 2 and w * h > 1200 else ((0, 1), (1, 0))
    rings = [(bevel * z - d / 2, bevel * b) for z, b in edge]
    rings += [(-z, b) for z, b in reversed(rings)]
    sweep(mat, [profile(center + u.cross(v) * z, u, v, w - 2 * b, h - 2 * b, r - b, steps) for z, b in rings])


def bar(mat, center, size, u, v, draft=0):
    """Plain fin or prism for repeated detail."""
    w, h, d = (k / 2 for k in size)
    center = Vector(center)
    sweep(mat, [[center + u * a * (w - i) + v * b * (h - i) + u.cross(v) * z
                 for a, b in ((1, 1), (-1, 1), (-1, -1), (1, -1))] for z, i in ((-d, draft), (d, 0))])


def loft(mat, sections, steps=6):
    sweep(mat, [profile(Vector((0, y, z)), right, up, w, h, r, steps) for z, y, w, h, r in sections])


def basis(axis):
    u = forward if abs(axis.z) < .9 else right
    v = axis.cross(u).normalized()
    return v.cross(axis), v


def spin(mat, origin, axis, sections, count=24, closed=False, flats=0, phase=0):
    """Turn a profile. Flats cuts a hexagon or octagon wherever a radius is negative."""
    origin, axis = Vector(origin), Vector(axis)
    u, v = basis(axis)
    rings = []
    for distance, r in sections:
        ring = []
        for i in range(count):
            t = i * tau / count
            reach = abs(r)
            if r < 0:
                reach /= cos((t + pi / flats) % (tau / flats) - pi / flats)
            ring.append(origin + axis * distance + (u * cos(t + phase) + v * sin(t + phase)) * reach)
        rings.append(ring)
    sweep(mat, rings, closed)


def rod(mat, a, b, radius, bevel=1.5, count=16):
    delta = Vector(b) - Vector(a)
    d = delta.length
    assert d > 2 * bevel and radius > bevel
    edge = ((0, 1), (.3, .3), (1, 0)) if radius >= 12 else ((0, 1), (1, 0))
    ends = [(bevel * z, radius - bevel * b) for z, b in edge]
    spin(mat, a, delta.normalized(), ends + [(d - z, q) for z, q in reversed(ends)], count)


def bend(points, radius, step=15):
    """Mandrel-bent path through the corner points."""
    pts = [Vector(p) for p in points]
    path = [pts[0]]
    for a, p, b in zip(pts, pts[1:], pts[2:]):
        i, o = (a - p).normalized(), (b - p).normalized()
        half = i.angle(o) / 2
        if half > 1.55:
            path.append(p)
            continue
        cut = min(radius / abs(sin(half) / cos(half)), (a - p).length * .48, (b - p).length * .48)
        r = cut * sin(half) / cos(half)
        middle = (i + o).normalized()
        center = p + middle * (r / sin(half))
        start, end = p + i * cut - center, p + o * cut - center
        n = max(2, int(start.angle(end) / radians(step)) + 1)
        path += [center + start.normalized().slerp(end.normalized(), j / n) * r for j in range(n + 1)]
    return path + [pts[-1]]


def flex(points, n=5):
    """Relaxed hose or cable path (Catmull-Rom)."""
    p = [Vector(q) for q in points]
    p = [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]
    path = []
    for a, b, c, d in zip(p, p[1:], p[2:], p[3:]):
        for j in range(n):
            t = j / n
            path.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t +
                              (3 * b - a - 3 * c + d) * t ** 3))
    return path + [p[-2]]


def hose(mat, path, radius, count=10):
    pts = list(map(Vector, path))
    radii = radius if isinstance(radius, (list, tuple)) else [radius] * len(pts)
    rings = []
    u = forward if abs((pts[1] - pts[0]).normalized().z) < .9 else right
    for j, p in enumerate(pts):
        axis = (pts[min(j + 1, len(pts) - 1)] - pts[max(0, j - 1)]).normalized()
        v = axis.cross(u).normalized()
        u = v.cross(axis)
        rings.append([p + radii[j] * (u * cos(i * tau / count) + v * sin(i * tau / count))
                      for i in range(count)])
    sweep(mat, rings)


def coil(mat, a, b, radius, wire, turns, count=7, per=14, part=None):
    """Compression spring with closed, ground ends. A sprung part draws its dead "low" and "high" turns with
    the seats and squeezes only the working "middle" at run time, so the ends stay round and still."""
    a, b = Vector(a), Vector(b)
    axis = (b - a).normalized()
    u, v = basis(axis)
    span = (b - a).length - 2 * wire
    total = turns + 2
    dead = seat(wire) - wire

    def run(first, last):
        path = []
        for i in range(round((last - first) * per) + 1):
            turn = first + i / per
            rise = (min(turn, 1) + max(0, turn - total + 1)) * dead
            rise += min(max(turn - 1, 0), turns) * (span - 2 * dead) / turns
            path.append(a + axis * (wire + rise) + radius * (u * cos(turn * tau) + v * sin(turn * tau)))
        hose(mat, path, wire, count)
    run(*{None: (0, total), "low": (0, 1), "middle": (1, total - 1), "high": (total - 1, total)}[part])


def seat(wire):
    """Height of the wire centre where a spring's dead turn ends."""
    return wire * 3.04


def weld(mat, center, axis, radius, size=3.4, count=16):
    """TIG bead. Each dime overlaps the last."""
    if slack > size * .7:
        return
    u, v = basis(Vector(axis).normalized())
    axis = Vector(axis).normalized()
    rings = []
    for i in range(count * 2):
        t = i * pi / count
        r = size * (1.12 if i % 2 else .82)
        d = u * cos(t) + v * sin(t)
        rings.append([Vector(center) + d * (radius + r * .7 * cos(k)) + axis * r * 1.25 * sin(k)
                      for k in (-pi / 2, -.6, .6, pi / 2, pi)])
    sweep(mat, rings, True)


def bolt(mat, p, axis, r, count=12):
    """Flanged hexagon head."""
    p, axis = Vector(p), Vector(axis).normalized()
    spin(mat, p, axis, [(-.6, 1.55 * r), (r * .16, 1.55 * r), (r * .3, 1.2 * r), (r * .3, -.96 * r),
                        (r * .95, -.96 * r), (r * 1.12, .74 * r)], count, flats=6)


def screw(mat, p, axis, r, count=12):
    """Cap or countersunk head with an open hexagon socket."""
    p, axis = Vector(p), Vector(axis).normalized()
    spin(mat, p, axis, [(-3.4, r), (-.3, r - .1), (0, -.52 * r), (-2.6, -.5 * r)], count, flats=6)


def cap(mat, p, axis, r, count=12):
    """Socket head cap screw standing on a hardened washer."""
    p, axis = Vector(p), Vector(axis).normalized()
    spin(mat, p, axis, [(-.4, 1.5 * r), (1.1, 1.4 * r), (1.1, r),
                        (1.9 * r, .9 * r), (1.9 * r, -.5 * r), (1.1 * r, -.48 * r)], count, flats=6)


def line(points):
    """Monotone cubic through drawing points, flat beyond either end."""
    xs, ys = zip(*points)
    slope = [(b - a) / (d - c) for a, b, c, d in zip(ys, ys[1:], xs, xs[1:])]
    m = [slope[0]] + [0 if a * b <= 0 else 2 * a * b / (a + b) for a, b in zip(slope, slope[1:])] + [slope[-1]]

    def at(x):
        if x <= xs[0]:
            return ys[0]
        if x >= xs[-1]:
            return ys[-1]
        i = next(i for i in range(len(xs) - 1) if x <= xs[i + 1])
        h = xs[i + 1] - xs[i]
        t = (x - xs[i]) / h
        return (ys[i] * (1 + 2 * t) * (1 - t) ** 2 + h * m[i] * t * (1 - t) ** 2 +
                ys[i + 1] * t * t * (3 - 2 * t) + h * m[i + 1] * t * t * (t - 1))
    return at


class Field:
    def __init__(self, at, out, ref=(0, 0)):
        self.at, self.sign = at, 1
        self.sign = 1 if self.normal(*ref).dot(Vector(out)) > 0 else -1

    def slopes(self, u, v, e=.25):
        return ((self.at(u + e, v) - self.at(u - e, v)) / (2 * e),
                (self.at(u, v + e) - self.at(u, v - e)) / (2 * e))

    def normal(self, u, v):
        a, b = self.slopes(u, v)
        return a.cross(b).normalized() * self.sign

    def lift(self, u, v, rise):
        return self.at(u, v) + self.normal(u, v) * rise

    def raised(self, rise):
        other = Field.__new__(Field)
        other.at, other.sign = (lambda u, v: self.lift(u, v, rise)), self.sign
        return other


def flat(origin, u, v, out=None):
    origin = Vector(origin)
    return Field(lambda a, b: origin + u * a + v * b, u.cross(v) if out is None else out)


def fillet(points, r, step=None, arc=4):
    """Round the corners of a drawn outline and divide its long edges."""
    pts = [Vector(p).to_2d() for p in points]
    loop = []
    n = len(pts)
    for i, p in enumerate(pts):
        a, b = pts[i - 1] - p, pts[(i + 1) % n] - p
        turn = pi - a.angle(b)
        radius = r[i] if isinstance(r, (list, tuple)) else r
        if turn < .3 or radius <= 0:
            loop.append(p)
            continue
        half = (pi - turn) / 2
        cut = min(radius / (sin(half) / cos(half)), a.length * .49, b.length * .49)
        radius = cut * sin(half) / cos(half)
        a, b = a.normalized(), b.normalized()
        c = p + (a + b).normalized() * radius / sin(half)
        start, end = p + a * cut - c, p + b * cut - c
        t = atan2(start.x * end.y - start.y * end.x, start.dot(end))
        m = max(1, round(arc * turn / (pi / 2)))
        for j in range(m + 1):
            q = t * j / m
            loop.append(c + Vector((start.x * cos(q) - start.y * sin(q), start.x * sin(q) + start.y * cos(q))))
    if step:
        divided = []
        for a, b in zip(loop, loop[1:] + loop[:1]):
            m = max(1, int((b - a).length / step + .7))
            divided += [a.lerp(b, j / m) for j in range(m)]
        loop = divided
    return loop


def box(cx, cy, w, h, r, step=None, arc=4):
    return fillet([(cx - w / 2, cy - h / 2), (cx + w / 2, cy - h / 2), (cx + w / 2, cy + h / 2),
                   (cx - w / 2, cy + h / 2)], r, step, arc)


def round_(cx, cy, r, count=16):
    return [Vector((cx + r * cos(i * tau / count), cy + r * sin(i * tau / count))) for i in range(count)]


def slot(cx, cy, length, width, turn=0, arc=4):
    """Obround punched along the drawing angle in degrees."""
    c, s = cos(radians(turn)), sin(radians(turn))
    r, e = width / 2, (length - width) / 2
    loop = [(e * k + r * cos(t), r * sin(t)) for k, first in ((1, -pi / 2), (-1, pi / 2))
            for j in range(arc + 1) for t in [first + j * pi / arc]]
    return [Vector((cx + x * c - y * s, cy + x * s + y * c)) for x, y in loop]


def inside(p, loop):
    odd = False
    for a, b in zip(loop, loop[1:] + loop[:1]):
        if (a.y > p.y) != (b.y > p.y) and p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x:
            odd = not odd
    return odd


def wound(loop, positive):
    area = sum(a.x * b.y - b.x * a.y for a, b in zip(loop, loop[1:] + loop[:1]))
    return list(loop) if (area > 0) == positive else list(reversed(loop))


def inset(field, loop, distance):
    """Move a loop into the metal by a true distance on the curved surface."""
    if not distance:
        return loop
    moved = []
    for a, p, b in zip(loop[-1:] + loop[:-1], loop, loop[1:] + loop[:1]):
        su, sv = field.slopes(p.x, p.y)
        i, o = ((su * d.x + sv * d.y).normalized() for d in (p - a, b - p))
        along = (i + o).normalized()
        into = su.cross(sv).normalized().cross(along) * (distance / max(.5, (1 + i.dot(o)) / 2) ** .5)
        g, h, k = su.dot(su), sv.dot(sv), su.dot(sv)
        x, y = into.dot(su), into.dot(sv)
        det = g * h - k * k
        moved.append(p + Vector(((x * h - y * k) / det, (y * g - x * k) / det)))
    return moved


def gap(q, a, b, scale):
    """Distance from a drawing point to an edge."""
    (x, y), (u, v) = ((b.x - a.x) * scale.x, (b.y - a.y) * scale.y), ((q.x - a.x) * scale.x, (q.y - a.y) * scale.y)
    t = max(0, min(1, (x * u + y * v) / max(x * x + y * y, 1e-9)))
    return hypot(u - t * x, v - t * y)


def tile(loops, grid, scale):
    """Triangles between an outline and its holes, with a hexagonal interior grid."""
    pts = [p for loop in loops for p in loop]
    edges, first = [], 0
    for loop in loops:
        edges += [(first + i, first + (i + 1) % len(loop)) for i in range(len(loop))]
        first += len(loop)
    rim = len(pts)
    if grid:
        du, dv = grid / scale.x, grid * .866 / scale.y
        lo = Vector((min(p.x for p in loops[0]), min(p.y for p in loops[0])))
        hi = Vector((max(p.x for p in loops[0]), max(p.y for p in loops[0])))
        for j in range(int((hi.y - lo.y) / dv) + 2):
            for i in range(int((hi.x - lo.x) / du) + 2):
                q = lo + Vector(((i + .5 * (j % 2)) * du, j * dv))
                # A coarse outline has long edges with no points of its own to keep the grid away.
                near = min(gap(q, a, b, scale) for loop in loops for a, b in zip(loop, loop[1:] + loop[:1])) if slack else \
                    min(hypot((q.x - p.x) * scale.x, (q.y - p.y) * scale.y) for p in pts[:rim])
                if near > .55 * grid and inside(q, loops[0]) and not any(inside(q, h) for h in loops[1:]):
                    pts.append(q)
    flatpts = [Vector((p.x * scale.x, p.y * scale.y)) for p in pts]
    out, _, tris, origin, _, _ = delaunay_2d_cdt(flatpts, edges, [], 1, 1e-4)
    crossed = [(round(p.x / scale.x), round(p.y / scale.y)) for p, ids in zip(out, origin) if not ids]
    assert not crossed and len(out) == len(pts), ("Crossing outlines", crossed)
    kept = []
    for tri in tris:
        tri = [origin[i][0] for i in tri]
        if all(i < rim for i in tri):
            c = sum((pts[i] for i in tri), Vector((0, 0))) / 3
            if not inside(c, loops[0]) or any(inside(c, h) for h in loops[1:]):
                continue
        kept.append(tri)
    return pts, kept


def skin(mat, field, outline, holes=(), depth=7, roll=1.4, grid=None, thick=None, pockets=(), floor=None):
    """Press a panel with a rolled edge. Thick closes the back, pockets are blind recesses."""
    if slack:
        def drawn(loop):
            shape = np.array([[tuple(field.at(p.x, p.y)) for p in map(Vector, loop)]])
            return [loop[i] for i in straighten(shape, True, min(4, len(loop)))]

        def narrow(loop):
            shape = np.array([tuple(field.at(p.x, p.y)) for p in map(Vector, loop)])
            return min(np.ptp(shape @ np.linalg.svd(shape - shape.mean(0), full_matrices=False)[2].T, axis=0)[:2]) < 2 * slack
        if unseen((field.at(*p) for p in outline), mat):
            return
        outline = drawn(outline)
        holes = [drawn(h) for h in holes if not narrow(h)]
        pockets = [(drawn(h), d) for h, d in pockets if d > slack and not narrow(h)]
        grid = grid and max(grid, (2000 * slack) ** .5)
        roll = roll if roll > slack * .6 else 0
    loops = [wound(outline, True)] + [wound(h, False) for h in holes] + [wound(h, False) for h, _ in pockets]
    m = loops[0][0]
    su, sv = field.slopes(m.x, m.y)
    scale = Vector((su.length, sv.length))
    edge = [(0, roll), (.293 * roll, .293 * roll), (roll, 0)]
    tops = [inset(field, loop, roll) for loop in loops]
    pts, tris = tile(tops, grid, scale)
    points = [field.at(p.x, p.y) for p in pts]
    ccw = field.sign > 0
    polys = [tri if ccw else tri[::-1] for tri in tris]
    if thick:
        back = len(points)
        points += [field.lift(p.x, p.y, -thick) for p in pts]
        polys += [tuple(back + i for i in reversed(poly)) for poly in polys]
    start = 0
    for index, loop in enumerate(loops):
        n = len(loop)
        blind = index > len(holes)
        wall = pockets[index - 1 - len(holes)][1] if blind else thick or depth
        rings = []
        if thick and not blind:
            rings = [(loop, wall - roll)] if roll else []
        elif blind:
            f = min(2.5, (wall - roll) * .6)
            rings = [(inset(field, loop, -f), wall), (inset(field, loop, -.293 * f), wall - .293 * f), (loop, wall - f)]
        else:
            rings = [(loop, wall)]
        # A single chamfer is enough around small punched holes.
        if roll:
            rings += [(inset(field, loop, i), d) for i, d in (edge[:-1] if index == 0 or n > 16 else edge[:1])]
        first = len(points)
        for ring, drop in rings:
            points += [field.lift(p.x, p.y, -drop) for p in ring]
        bands = [first + n * i for i in range(len(rings))] + [start]
        if thick and not blind:
            bands.insert(0, back + start)
        for a, b in zip(bands, bands[1:]):
            for i in range(n):
                k = (i + 1) % n
                quad = (a + i, a + k, b + k, b + i)
                polys.append(quad if ccw else quad[::-1])
        if blind:
            _, bottom = tile([wound(rings[0][0], True)], None, scale)
            order = list(range(first, first + n))[::-1]
            polys += [tuple(order[i] for i in (tri if ccw else tri[::-1])) for tri in bottom]
        start += n
    emit(mat, points, polys)


glyphs = {}


def outline_text(text, detail):
    if (text, detail) not in glyphs:
        curve = bpy.data.curves.new("Lettering", "FONT")
        curve.body, curve.align_x, curve.align_y = text, "CENTER", "CENTER"
        curve.resolution_u, curve.offset = detail, .012
        obj = bpy.data.objects.new("Lettering", curve)
        mesh = bpy.data.meshes.new_from_object(obj)
        glyphs[text, detail] = ([v.co.to_2d() for v in mesh.vertices],
                                [p.vertices[:] if p.normal.z > 0 else p.vertices[::-1] for p in mesh.polygons])
        bpy.data.objects.remove(obj)
        bpy.data.meshes.remove(mesh)
        bpy.data.curves.remove(curve)
    return glyphs[text, detail]


def letter(mat, text, field, u, v, size, rise=.3, turn=0, flip=1, walls=False):
    """Stencil or raised lettering laid onto a surface. Flip mirrors the reading direction."""
    if size < 5 * slack:
        return
    pts, polys = outline_text(text, 2 if size <= 18 or slack else 5)
    c, s = cos(radians(turn)), sin(radians(turn))
    uv = [(u + (p.x * c * flip - p.y * s) * size, v + (p.x * s * flip + p.y * c) * size) for p in pts]
    ccw = (flip > 0) == (field.sign > 0)
    polys = [tuple(poly) if ccw else tuple(reversed(poly)) for poly in polys]
    points = [field.lift(a, b, rise) for a, b in uv]
    if walls:
        n = len(points)
        points += [field.lift(a, b, -.4) for a, b in uv]
        border = {}
        for poly in polys:
            for a, b in zip(poly, poly[1:] + poly[:1]):
                border[a, b] = True
        polys += [(b, a, a + n, b + n) for a, b in border if (b, a) not in border]
    emit(mat, points, polys)
