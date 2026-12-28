"""Geometry kit. Metres, +X starboard, +Y forward, +Z up, parked ground at Z = 0. slim.py makes it draw coarser."""
from math import acos, ceil, cos, sin, pi, tau, radians
import bpy
from mathutils import Vector as V, Matrix

X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))


class Names(dict):
    """The export only needs the name of a paint. finish.py says what it is in the game."""
    def __missing__(self, name):
        self[name] = bpy.data.materials.new(name)
        return self[name]


MAT = Names()

# How far a level may stray from the drawing, in metres. Everything below asks it: round parts take fewer sides, edges
# lose their bevel, and what is smaller than a pixel at the distance of that level is not drawn at all.
SLACK = [.0004]


def crease():
    """Fewest sides of anything round, and the angle from which an edge is sharp. A pipe has to stay smooth with the sides it
    has left. Otherwise a flat side catches the sun, and the pipe flares up when the level changes."""
    e = SLACK[0]; return (12, 32) if e < .001 else (8, 47) if e < .004 else (6, 62) if e < .03 else (5, 74)


def sides(r, n):
    """As many sides as a circle needs at this level, and never more than the drawing gives it."""
    e = SLACK[0]; return n if r <= 0 else min(n, max(crease()[0], ceil(pi / acos(max(.2, 1 - e / r)))))


def seen(pts):
    e = SLACK[0]; a, b, _ = sorted((max(p[i] for p in pts) - min(p[i] for p in pts) for i in range(3)), reverse=True)
    return not (a < 3 * e or b < 1.3 * e and a < 12 * e or b < .5 * e)


class Part:
    """Collects solids, then becomes one object with real machined edges."""
    def __init__(self, name, bevel=0.006, segments=2, col=None):
        # A bevel shows until its chamfer is finer than the level
        self.name, self.bevel, self.segments, self.col = name, bevel if bevel > 1.5 * SLACK[0] else 0, segments if bevel > 5 * SLACK[0] else 1, col
        self.v, self.f, self.m, self.mats = [], [], [], []

    def add(self, pts, faces, mat):
        pts = [tuple(p) for p in pts]
        if not seen(pts): return
        if mat not in self.mats:
            self.mats.append(mat)
        # Every solid turns its faces out. Its volume says whether they do, also where it is bent or mirrored
        edges = {}
        for f in faces:
            for a, b in zip(f, f[1:] + f[:1]): edges[(a, b)] = edges.get((a, b), 0) + 1
        if all(edges.get((b, a), 0) == n for (a, b), n in edges.items()):
            x, y, z = pts[0]; q = [(p[0] - x, p[1] - y, p[2] - z) for p in pts]; vol = 0.0
            for f in faces:
                a = q[f[0]]
                for i, j in zip(f[1:], f[2:]): b, c = q[i], q[j]; vol += a[0] * (b[1] * c[2] - b[2] * c[1]) + a[1] * (b[2] * c[0] - b[0] * c[2]) + a[2] * (b[0] * c[1] - b[1] * c[0])
            if vol < 0: faces = [tuple(reversed(f)) for f in faces]
        k, o = self.mats.index(mat), len(self.v)
        self.v += pts
        self.f += [tuple(o + i for i in f) for f in faces]
        self.m += [k] * len(faces)

    def box(self, p, size, mat, rot=None):
        p, h = V(p), V(size) * 0.5
        q = [V((a * h.x, b * h.y, c * h.z)) for c in (-1, 1) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        if rot is not None:
            q = [rot @ c for c in q]
        self.add([p + c for c in q], [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat)

    def span(self, x1, x2, y1, y2, z1, z2, mat):
        self.box(((x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2), (abs(x2 - x1), abs(y2 - y1), abs(z2 - z1)), mat)

    def loft(self, loops, mat, cap=True, closed=False):
        n, q = len(loops[0]), len(loops)
        pts = [p for l in loops for p in l]
        faces = []
        for i in range(q if closed else q - 1):
            a, b = i * n, ((i + 1) % q) * n
            faces += [(a + j, a + (j + 1) % n, b + (j + 1) % n, b + j) for j in range(n)]
        if cap and not closed:
            faces += [tuple(reversed(range(n))), tuple(range(n * (q - 1), n * q))]
        self.add(pts, faces, mat)

    def slab(self, poly, t, mat, lift=0.0):
        """Plate on a 3D polygon. t points along the polygon normal."""
        poly = [V(p) for p in poly]
        n = normal(poly)
        self.loft([[p + n * lift for p in poly], [p + n * (lift + t) for p in poly]], mat)

    def prism(self, poly, axis, a, b, mat):
        """Extrude 2D points. axis x takes (y,z), y takes (x,z), z takes (x,y)."""
        def at(p, d):
            return V((d, p[0], p[1])) if axis == "x" else V((p[0], d, p[1])) if axis == "y" else V((p[0], p[1], d))
        self.loft([[at(p, a) for p in poly], [at(p, b) for p in poly]], mat)

    def cyl(self, a, b, r, mat, seg=20, rb=None):
        a, b = V(a), V(b); seg = sides(max(r, rb or 0), seg)
        u, w = frame(b - a)
        ring = [u * cos(t * tau / seg) + w * sin(t * tau / seg) for t in range(seg)]
        self.loft([[a + r * p for p in ring], [b + (r if rb is None else rb) * p for p in ring]], mat)

    def lathe(self, o, axis, prof, mat, seg=48, closed=False):
        o, axis = V(o), V(axis).normalized(); seg = sides(max(r for r, _ in prof), seg)
        u, w = frame(axis)
        self.loft([[o + axis * h + (u * cos(t * tau / seg) + w * sin(t * tau / seg)) * max(r, 1e-4) for t in range(seg)] for r, h in prof], mat, not closed, closed)

    def tube(self, pts, r, mat, seg=10, smooth=6):
        pts = [V(p) for p in pts]; seg = sides(r, seg); smooth = smooth and max(2, int(smooth * min(1, .003 / SLACK[0])))
        if smooth and len(pts) > 2:
            pts = curve(pts, smooth)
        loops, u = [], None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if u is None:
                u, w = frame(d)
            u = (u - d * u.dot(d)).normalized()
            w = d.cross(u)
            loops.append([p + (u * cos(t * tau / seg) + w * sin(t * tau / seg)) * r for t in range(seg)])
        self.loft(loops, mat)

    def beam(self, a, b, w, h, mat, up=Z):
        """Box member. h lies along up as far as the axis allows."""
        a, b = V(a), V(b)
        d = (b - a).normalized()
        up = V(up)
        if abs(d.dot(up)) > 0.98:
            up = Y if abs(d.y) < 0.9 else X
        s = d.cross(up).normalized()
        t = s.cross(d)
        q = [s * (x * w / 2) + t * (y * h / 2) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        self.loft([[a + c for c in q], [b + c for c in q]], mat)

    def emit(self, col=None):
        if not self.f:
            return None
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.v, [], self.f)
        for m in self.mats:
            me.materials.append(MAT[m])
        me.polygons.foreach_set("material_index", self.m)
        me.shade_smooth()
        me.set_sharp_from_angle(angle=radians(crease()[1]))
        o = bpy.data.objects.new(self.name, me)
        (col or self.col or bpy.context.scene.collection).objects.link(o)
        if self.bevel:
            b = o.modifiers.new("Machined edge", "BEVEL")
            b.limit_method, b.angle_limit, b.width, b.segments, b.use_clamp_overlap, b.harden_normals = "ANGLE", radians(40), self.bevel, self.segments, True, False
            w = o.modifiers.new("Weighted", "WEIGHTED_NORMAL")
            w.keep_sharp = True
        return o


def normal(poly):
    n = V((0, 0, 0))
    for i, p in enumerate(poly):
        q = poly[(i + 1) % len(poly)]
        n += p.cross(q)
    return n.normalized()


def frame(d):
    d = V(d).normalized()
    u = (X if abs(d.x) < 0.8 else Y).cross(d).normalized()
    return u, d.cross(u)


def curve(p, k):
    out = []
    for i in range(len(p) - 1):
        a, b, c, d = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        for j in range(k):
            t = j / k
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-1]]
