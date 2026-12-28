"""Solids for the Dray. Every solid is finished on its own and becomes plain triangles with normals.

An edge gets one chamfer whose corners keep the normals of the flat faces beside it. That shades as a rounded
casting for 44 triangles a box, and the hull shader finds the edge by that curve and chips the paint there.
"""
from contextlib import contextmanager
from math import cos, sin, pi, tau, radians, hypot, ceil
import random
import bmesh
import numpy as np
from mathutils import Vector as V, Matrix
from mathutils.geometry import delaunay_2d_cdt

X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
KEEP = 34                                       # degrees below which an edge stays smooth


def _box_template():
    v, n, key = [], [], {}
    for s in ((a, b, c) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)):
        for a in range(3):
            key[s, a] = len(v); v.append((s, [0 if i == a else 1 for i in range(3)])); n.append([s[i] if i == a else 0 for i in range(3)])
    t = []
    def face(ids):
        p = [V(v[i][0]) * 1.0 - V([0.1 * v[i][0][k] * v[i][1][k] for k in range(3)]) for i in ids]
        c = sum(p, V()) / len(p)
        if (p[1] - p[0]).cross(p[2] - p[0]).dot(c) < 0:
            ids = ids[::-1]
        t.extend((ids[0], ids[i], ids[i + 1]) for i in range(1, len(ids) - 1))
    for a in range(3):
        b, c = (a + 1) % 3, (a + 2) % 3
        for q in (-1, 1):
            def s(i, j):
                w = [0, 0, 0]; w[a], w[b], w[c] = q, i, j; return tuple(w)
            face([key[s(i, j), a] for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
        for i in (-1, 1):                       # edge along a between the b and c faces
            for j in (-1, 1):
                def e(q):
                    w = [0, 0, 0]; w[a], w[b], w[c] = q, i, j; return tuple(w)
                face([key[e(-1), b], key[e(1), b], key[e(1), c], key[e(-1), c]])
    for s in {k[0] for k in key}:
        face([key[s, a] for a in range(3)])
    return np.array([p[0] for p in v], float), np.array([p[1] for p in v], float), np.array(n, float), np.array(t)


BOX = _box_template()
CUBE = np.array([(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)])


def _hexhead():
    """Bolt head with a washer face. Unit radius, height one, sits on Z = 0."""
    r = lambda q, z, k=0: [(q * cos(a), q * sin(a), z) for a in [(i + k) * tau / 6 for i in range(6)]]
    a, b, c = r(1, 0), r(1, .72), r(.80, 1)
    p, n = [], []
    for i in range(6):
        j = (i + 1) % 6
        m = (a[i][0] + a[j][0], a[i][1] + a[j][1], 0); l = hypot(*m[:2]); m = (m[0] / l, m[1] / l, 0)
        for q in ((a[i], a[j], b[j]), (a[i], b[j], b[i])):
            p += q; n += [m] * 3
        s = (m[0] * .6, m[1] * .6, .8)
        for q in ((b[i], b[j], c[j]), (b[i], c[j], c[i])):
            p += q; n += [m if v[2] < .9 else (0, 0, 1) for v in q]
    for i in range(1, 5):
        p += [c[0], c[i], c[i + 1]]; n += [(0, 0, 1)] * 3
    return np.array(p, float), np.array(n, float)


HEAD = _hexhead()


def frame(d):
    d = V(d).normalized()
    u = (X if abs(d.x) < 0.8 else Y).cross(d).normalized()
    return u, d.cross(u)


def basis(u, v):
    """Columns u, v and their cross product."""
    u, v = V(u).normalized(), V(v).normalized()
    w = u.cross(v).normalized()
    return Matrix((u, w.cross(u), w)).transposed()


def normal(poly):
    n = V((0, 0, 0))
    for i, p in enumerate(poly):
        n += V(p).cross(V(poly[(i + 1) % len(poly)]))
    return n.normalized()


def lerp(a, b, t):
    return V(a) + (V(b) - V(a)) * t


def curve(p, k):
    """Catmull-Rom through the points."""
    if k < 2 or len(p) < 3:
        return p
    out = []
    for i in range(len(p) - 1):
        a, b, c, d = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        out += [0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3) for t in [j / k for j in range(k)]]
    return out + [p[-1]]


def bends(p, r, k):
    """A pipe a fitter would bend: straight runs joined by true arcs of radius r."""
    out = [p[0]]
    for a, b, c in zip(p, p[1:], p[2:]):
        u, v = (a - b), (c - b)
        lu, lv = u.length, v.length
        u, v = u / lu, v / lv
        half = u.angle(v) / 2
        if half > 1.53:                         # straight on
            out.append(b); continue
        d = min(r / max(1e-4, math_tan(half)), lu * .49, lv * .49)
        s, e = b + u * d, b + v * d
        m = (u + v).normalized(); rr = d * math_tan(half); c0 = b + m * hypot(d, rr)
        a0, a1 = (s - c0), (e - c0)
        w = a0.angle(a1)
        for i in range(k + 1):
            t = i / k
            out.append(c0 + (a0 * sin((1 - t) * w) + a1 * sin(t * w)) / sin(w) if w > 1e-3 else lerp(s, e, t))
    return out + [p[-1]]


def math_tan(x):
    return sin(x) / cos(x)


def miter(P, i, d):
    """Corner i of an open line in a plane, moved by d to the left of its run. Both edges beside it move alike."""
    n = [V((-(b[1] - a[1]), b[0] - a[0])).normalized() for a, b in zip(P, P[1:])]
    a, b = n[max(0, i - 1)], n[min(len(n) - 1, i)]; m = (a + b) / (1 + a.dot(b)) * d
    return P[i][0] + m.x, P[i][1] + m.y


def octo(cx, cz, h, c):
    return [(cx - h + c, cz - h), (cx + h - c, cz - h), (cx + h, cz - h + c), (cx + h, cz + h - c), (cx + h - c, cz + h), (cx - h + c, cz + h), (cx - h, cz + h - c), (cx - h, cz - h + c)]


def seams(a, b, n):
    return [a + (b - a) * i / n for i in range(n + 1)]


# Strokes on a 4 by 6 grid, cut corners, for paint through a stencil. Coordinates are column and row.
GLYPH = {k: [[tuple(map(float, p.split(","))) for p in s.split()] for s in v.split("|")] for k, v in {
    "A": "0,0 0,4 2,6 4,4 4,0|0,2.4 4,2.4", "B": "0,0 0,6 3,6 4,5 4,4 3,3.1 0,3.1|3,3.1 4,2.2 4,1 3,0 0,0", "C": "4,1 3,0 1,0 0,1 0,5 1,6 3,6 4,5", "D": "0,0 0,6 2.6,6 4,4.6 4,1.4 2.6,0 0,0",
    "E": "4,0 0,0 0,6 4,6|0,3.1 3,3.1", "F": "0,0 0,6 4,6|0,3.1 3,3.1", "G": "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2.8 2.2,2.8", "H": "0,0 0,6|4,0 4,6|0,3 4,3", "I": "2,0 2,6", "J": "4,6 4,1 3,0 1,0 0,1",
    "K": "0,0 0,6|4,6 0,2.6|1.3,3.7 4,0", "L": "0,6 0,0 4,0", "M": "0,0 0,6 2,3.4 4,6 4,0", "N": "0,0 0,6 4,0 4,6", "O": "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0", "P": "0,0 0,6 3,6 4,5 4,3.6 3,2.6 0,2.6",
    "R": "0,0 0,6 3,6 4,5 4,3.8 3,2.8 0,2.8|2,2.8 4,0", "S": "0,1 1,0 3,0 4,1 4,2.2 3,3.1 1,3.1 0,4 0,5 1,6 3,6 4,5", "T": "2,0 2,6|0,6 4,6", "U": "0,6 0,1 1,0 3,0 4,1 4,6", "V": "0,6 2,0 4,6",
    "W": "0,6 1,0 2,3 3,0 4,6", "X": "0,0 4,6|0,6 4,0", "Y": "2,0 2,2.8 0,6|2,2.8 4,6", "Z": "0,6 4,6 0,0 4,0", "0": "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0", "1": "0.8,4.8 2,6 2,0|0.8,0 3.2,0",
    "2": "0,5 1,6 3,6 4,5 4,4 0,0 4,0", "3": "0,5 1,6 3,6 4,5 4,4 3,3.1 4,2.2 4,1 3,0 1,0 0,1|1.4,3.1 3,3.1", "4": "3,0 3,6 0,2 4,2", "5": "4,6 0,6 0,3.4 3,3.4 4,2.4 4,1 3,0 0,0", "6": "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2.4 3,3.4 0,3.4",
    "7": "0,6 4,6 1.4,0", "8": "1,3.1 0,4 0,5 1,6 3,6 4,5 4,4 3,3.1 1,3.1 0,2.2 0,1 1,0 3,0 4,1 4,2.2 3,3.1", "9": "0,1 1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,3.6 1,2.6 4,2.6", "-": "0.8,3 3.2,3", ".": "2,0 2,0.7", "/": "0,0 4,6"}.items()}


class Kit:
    """Collects triangles by assembly, moving body and finish for one level of detail."""
    def __init__(self, lod=0):
        self.lod, self.group, self.body, self.tier, self.r = lod, "Structure", "", 1, 0.006
        self.out, self.pivots, self.rub, self.fasteners = {}, {}, [], "Fasteners"

    @contextmanager
    def on(self, group=None, body=None, tier=None, r=None):
        """tier is the last level of detail that still shows the part: 0 close, 1 near, 2 far, 3 very far."""
        old = self.group, self.body, self.tier, self.r
        self.group, self.body = group or self.group, self.body if body is None else body
        self.tier, self.r = self.tier if tier is None else tier, self.r if r is None else r
        try:
            yield self
        finally:
            self.group, self.body, self.tier, self.r = old

    def seen(self, tier=None):
        return (self.tier if tier is None else tier) >= self.lod

    def seg(self, n):
        return max((6, 6, 5, 4)[self.lod], int(round(n * (1, .56, .30, .17)[self.lod] / 2)) * 2)

    def wear(self, kind, a, b=None, r=0.1, s=1.0, body=None):
        """Something touches, heats or stains here: a capsule from a to b with a soft edge at r. A run is a stain that hangs r metres down from a line."""
        self.rub.append((kind, tuple(a), tuple(a if b is None else b), r, s, self.body if body is None else body))

    def raw(self, p, n, mat):
        if self.seen() and len(p):
            self.out.setdefault((self.group, self.body, mat), []).append((np.asarray(p, "f4").reshape(-1, 3), np.asarray(n, "f4").reshape(-1, 3)))

    def chamfer(self, r):
        r = self.r if r is None else r
        return r if self.lod == 0 or self.lod == 1 and r >= 0.010 else 0.0

    # ------------------------------------------------------------ boxes
    def box(self, p, size, mat, rot=None, r=None):
        if not self.seen():
            return
        h = np.abs(np.array(size, float)) / 2
        r = min(self.chamfer(r), h.min() * .45)
        m = np.eye(3) if rot is None else np.array(rot.to_3x3() if len(rot) == 4 else rot)
        if r > 0:
            s, inset, n, t = BOX
            v = (s * h - s * inset * r) @ m.T + np.array(p, float)
            self.raw(v[t], (n @ m.T)[t], mat)
        else:
            s = np.array([(a, b, c) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)], float) * h
            q = s[CUBE]                          # six quads
            n = np.repeat(np.array([(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)], float)[:, None], 6, 1)
            f = q[:, [0, 1, 2, 0, 2, 3]]
            flip = np.einsum("ij,ij->i", np.cross(f[:, 1] - f[:, 0], f[:, 2] - f[:, 0]), n[:, 0]) < 0
            f[flip] = f[flip][:, ::-1]
            self.raw(f.reshape(-1, 3) @ m.T + np.array(p, float), n.reshape(-1, 3) @ m.T, mat)

    def span(self, x1, x2, y1, y2, z1, z2, mat, r=None):
        self.box(((x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2), (x2 - x1, y2 - y1, z2 - z1), mat, None, r)

    def beam(self, a, b, w, h, mat, up=Z, r=None):
        """Box member. h lies along up as far as the axis allows."""
        a, b = V(a), V(b)
        d = (b - a).normalized()
        up = V(up)
        if abs(d.dot(up)) > 0.98:
            up = Y if abs(d.y) < 0.9 else X
        s = d.cross(up).normalized()
        self.box((a + b) / 2, (w, (b - a).length, h), mat, Matrix((s, d, s.cross(d))).transposed(), r)

    def ibeam(self, a, b, w, h, mat, up=Z, tw=0.03, tf=0.04):
        a, b = V(a), V(b)
        d = (b - a).normalized(); t = d.cross(V(up)).normalized().cross(d)
        if self.lod > 1:
            return self.beam(a, b, w, h, mat, up)
        for k in (-1, 1):
            self.beam(a + t * k * (h - tf) / 2, b + t * k * (h - tf) / 2, w, tf, mat, up)
        self.beam(a, b, tw, h - 2 * tf, mat, up, 0)

    # ------------------------------------------------------------ general solids
    def solid(self, pts, faces, mat, r=None, keep=KEEP):
        if not self.seen():
            return
        r = self.chamfer(r)
        bm = bmesh.new()
        vs = [bm.verts.new(p) for p in pts]
        for f in faces:
            bm.faces.new([vs[i] for i in f])
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        soft = set()
        if r:
            e = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > radians(keep)]
            if e:
                soft = set(bmesh.ops.bevel(bm, geom=e, offset=r, segments=1, affect="EDGES", clamp_overlap=True, profile=.5)["faces"])
        bm.normal_update()
        self.bm(bm, mat, soft, keep)

    def bm(self, bm, mat, soft=(), keep=KEEP):
        c = cos(radians(keep))
        n = {}
        hard = [f for f in bm.faces if f not in soft]
        for f in hard:
            for v in f.verts:
                s = V((0, 0, 0))
                for g in v.link_faces:
                    if g not in soft and g.normal.dot(f.normal) >= c:
                        s += g.normal * g.calc_area()
                n[f, v] = s.normalized() if s.length > 1e-12 else f.normal
        for f in soft:
            for v in f.verts:
                s = V((0, 0, 0))
                for g in v.link_faces:
                    if g not in soft:
                        s += g.normal * g.calc_area()
                n[f, v] = s.normalized() if s.length > 1e-12 else v.normal
        p, q = [], []
        for t in bm.calc_loop_triangles():
            for l in t:
                p.append(tuple(l.vert.co)); q.append(tuple(n[l.face, l.vert]))
        bm.free()
        self.raw(p, q, mat)

    def loft(self, loops, mat, cap=True, closed=False, r=None):
        n, q = len(loops[0]), len(loops)
        faces = []
        for i in range(q if closed else q - 1):
            a, b = i * n, ((i + 1) % q) * n
            faces += [(a + j, a + (j + 1) % n, b + (j + 1) % n, b + j) for j in range(n)]
        if cap and not closed:
            faces += [tuple(reversed(range(n))), tuple(range(n * (q - 1), n * q))]
        self.solid([p for l in loops for p in l], faces, mat, r)

    def slab(self, poly, t, mat, lift=0.0, r=None):
        """Plate on a 3D polygon. t points along the polygon normal."""
        poly = [V(p) for p in poly]
        n = normal(poly)
        self.loft([[p + n * lift for p in poly], [p + n * (lift + t) for p in poly]], mat, r=r)

    def prism(self, poly, axis, a, b, mat, r=None):
        """Extrude 2D points. Axis x takes (y, z), y takes (x, z), z takes (x, y)."""
        at = {"x": lambda p, d: V((d, p[0], p[1])), "y": lambda p, d: V((p[0], d, p[1])), "z": lambda p, d: V((p[0], p[1], d))}[axis]
        self.loft([[at(p, a) for p in poly], [at(p, b) for p in poly]], mat, r=r)

    def web(self, poly, holes, axis, a, b, mat, seg=28):
        """Flat plate with round holes (u, v, radius). The bore walls are left to a sleeve."""
        if not self.seen():
            return
        at = {"x": lambda p, d: (d, p[0], p[1]), "y": lambda p, d: (p[0], d, p[1]), "z": lambda p, d: (p[0], p[1], d)}[axis]
        holes = holes if self.lod < 2 else []
        v, f, k = [V(p) for p in poly], [list(range(len(poly)))], self.seg(seg)
        for u, w, r in holes:
            o = len(v); v += [V((u + r * cos(i * tau / k), w + r * sin(i * tau / k))) for i in range(k)]
        edges = [(o + i, o + (i + 1) % k) for o in range(len(poly), len(v), k) for i in range(k)]
        co, _, tri, *_ = delaunay_2d_cdt(v, edges, f, 1, 1e-6)
        keep = [t for t in tri if not any(hypot((co[t[0]].x + co[t[1]].x + co[t[2]].x) / 3 - u, (co[t[0]].y + co[t[1]].y + co[t[2]].y) / 3 - w) < r * .995 for u, w, r in holes)]
        sg = 1 if (V(at((1, 0), 0)).cross(V(at((0, 1), 0))))[" xyz".index(axis) - 1] > 0 else -1
        ax = {"x": (1, 0, 0), "y": (0, 1, 0), "z": (0, 0, 1)}[axis]
        p, n = [], []
        for d, s in ((min(a, b), -1), (max(a, b), 1)):
            for t in keep:
                p += [at(co[i], d) for i in (t if s * sg > 0 else t[::-1])]; n += [tuple(s * q for q in ax)] * 3
        self.raw(p, n, mat)
        c = sum((V(q) for q in poly), V((0, 0))) / len(poly)
        for i, q in enumerate(poly):
            w = poly[(i + 1) % len(poly)]
            e = V((w[1] - q[1], q[0] - w[0])).normalized()
            if e.dot((V(q) + V(w)) / 2 - c) < 0:
                e = -e
            quad = [V(at(q, a)), V(at(w, a)), V(at(w, b)), V(at(q, b))]
            nn = V(at(e, 0)) - V(at((0, 0), 0))
            if normal(quad).dot(nn) < 0:
                quad.reverse()
            self.raw([quad[j] for j in (0, 1, 2, 0, 2, 3)], [nn] * 6, mat)

    # ------------------------------------------------------------ round things
    def lathe(self, o, axis, prof, mat, seg=32, closed=False, r=None, arc=None, u=None):
        """Turn (radius, height) points about an axis. Sharp corners get their own chamfer."""
        if not self.seen():
            return
        o, axis = V(o), V(axis).normalized()
        k = self.seg(seg)
        r = self.chamfer(r)
        prof = [(max(0.0, a), b) for a, b in prof]
        m = len(prof)
        ang = [None] * m                         # direction of each segment
        segs = m if closed else m - 1
        for i in range(segs):
            a, b = prof[i], prof[(i + 1) % m]
            ang[i] = V((b[0] - a[0], b[1] - a[1]))
        ends = {}                                # per segment: its two ends after chamfering, with a normal each
        turn = 0.5 * sum(prof[i][0] * prof[(i + 1) % m][1] - prof[(i + 1) % m][0] * prof[i][1] for i in range(m))
        side = 1.0 if turn > -1e-12 else -1.0           # a disc has two points and no turn: it faces along the axis
        nrm = [V((d.y, -d.x)).normalized() * side if d is not None and d.length > 1e-9 else V((1, 0)) for d in ang]
        rows = []                                # quads between consecutive (r, h, nr, nh)
        starts, stops = [], []
        for i in range(segs):
            a, b = V(prof[i]), V(prof[(i + 1) % m])
            d = ang[i]; L = d.length
            if L < 1e-9:
                starts.append(None); stops.append(None); continue
            na = nb = nrm[i]
            for q, first in ((i - 1, True), ((i + 1), False)):
                q = q % m if closed else q
                if q < 0 or q >= segs or ang[q].length < 1e-9:
                    continue
                c = nrm[q].dot(nrm[i])
                if c >= cos(radians(KEEP)):
                    s = (nrm[q] + nrm[i]).normalized()
                    if first: na = s
                    else: nb = s
                elif r:
                    cut = min(r, L * .3, ang[q].length * .3)
                    if first: a = a + d / L * cut
                    else: b = b - d / L * cut
            starts.append((a, na)); stops.append((b, nb))
            rows.append(((a, na), (b, nb)))
        for i in range(segs):
            j = (i + 1) % m if closed else i + 1
            if j < segs and stops[i] and starts[j % segs] and (stops[i][0] - starts[j % segs][0]).length > 1e-7:
                rows.append((stops[i], starts[j % segs]))
        if u is None:
            u, w = frame(axis)
        else:
            u = V(u).normalized(); w = axis.cross(u)
        full = arc is None
        t = np.linspace(0, tau, k + 1) if full else np.linspace(arc[0], arc[1], max(2, int(k * abs(arc[1] - arc[0]) / tau) + 1) + 1)
        ring = np.outer(np.cos(t), np.array(u)) + np.outer(np.sin(t), np.array(w))
        ax, oo = np.array(axis), np.array(o)
        for (a, na), (b, nb) in rows:
            pa, pb = oo + ax * a[1] + ring * a[0], oo + ax * b[1] + ring * b[0]
            qa, qb = ring * na[0] + ax * na[1], ring * nb[0] + ax * nb[1]
            P = np.stack([pa[:-1], pa[1:], pb[1:], pa[:-1], pb[1:], pb[:-1]], 1)
            N = np.stack([qa[:-1], qa[1:], qb[1:], qa[:-1], qb[1:], qb[:-1]], 1)
            if a[0] < 1e-6: P, N = P[:, 3:], N[:, 3:]
            elif b[0] < 1e-6: P, N = P[:, :3], N[:, :3]
            self.raw(*wind(P.reshape(-1, 3), N.reshape(-1, 3)), mat)

    def cyl(self, a, b, r, mat, seg=20, rb=None, bev=None):
        a, b = V(a), V(b)
        rb = r if rb is None else rb
        self.lathe(a, b - a, [(0, 0), (r, 0), (rb, (b - a).length), (0, (b - a).length)], mat, seg, r=min(self.r, r * .3) if bev is None else bev)

    def ring(self, o, axis, ro, ri, t, mat, seg=36, r=None):
        """Flat hoop centred on o."""
        self.lathe(o, axis, [(ri, -t / 2), (ro, -t / 2), (ro, t / 2), (ri, t / 2)], mat, seg, True, r)

    def tube(self, pts, r, mat, seg=10, smooth=6, bend=None, cap=True):
        """Sweep. bend gives true pipe bends, smooth gives a hanging hose."""
        if not self.seen():
            return
        pts = [V(p) for p in pts]
        if bend and self.lod < 2 and len(pts) > 2:
            pts = bends(pts, bend, (5, 3)[self.lod])
        elif not bend and len(pts) > 2:
            pts = curve(pts, max(1, int(smooth * (1, .5, .34, .2)[self.lod])))
        k = max((5, 4, 3, 3)[self.lod], int(seg * (1, .6, .4, .3)[self.lod]))
        P = np.array([tuple(p) for p in pts])
        D = np.gradient(P, axis=0) if len(P) > 2 else np.repeat((P[1] - P[0])[None], 2, 0)
        D /= np.maximum(1e-9, np.linalg.norm(D, axis=1, keepdims=True))
        u = np.array(frame(D[0])[0])
        t = np.arange(k + 1) * tau / k
        R, N = [], []
        rr = r if hasattr(r, "__len__") else [r] * len(P)
        for p, d, q in zip(P, D, rr):
            u = u - d * u.dot(d); u /= np.linalg.norm(u)
            w = np.cross(d, u)
            n = np.outer(np.cos(t), u) + np.outer(np.sin(t), w)
            N.append(n); R.append(p + n * q)
        R, N = np.array(R), np.array(N)
        a, b, c, e = R[:-1, :-1], R[:-1, 1:], R[1:, 1:], R[1:, :-1]
        na, nb, nc, ne = N[:-1, :-1], N[:-1, 1:], N[1:, 1:], N[1:, :-1]
        self.raw(*wind(np.stack([a, b, c, a, c, e], 2).reshape(-1, 3), np.stack([na, nb, nc, na, nc, ne], 2).reshape(-1, 3)), mat)
        if cap and self.lod < 2:
            for i, s in ((0, -1), (-1, 1)):
                m = np.broadcast_to(P[i], (k, 3)); f = np.stack([m, R[i][:-1], R[i][1:]], 1).reshape(-1, 3)
                self.raw(*wind(f, np.broadcast_to(D[i] * s, f.shape)), mat)

    def torus(self, o, axis, R, r, mat, seg=36, tube=10, arc=None, u=None):
        k = max(3, int(tube * (1, .7, .4, .3)[self.lod]))
        self.lathe(o, axis, [(R + r * cos(i * tau / k), r * sin(i * tau / k)) for i in range(k)], mat, seg, True, 0, arc, u)

    def coil(self, a, b, R, r, turns, mat):
        a, b = V(a), V(b)
        u, w = frame(b - a)
        n = int(turns * (18, 10, 6, 4)[self.lod])
        self.tube([a + (b - a) * i / n + (u * cos(i * turns * tau / n) + w * sin(i * turns * tau / n)) * R for i in range(n + 1)], r, mat, 8, 1)

    # ------------------------------------------------------------ hardware
    def bolts(self, pts, n, r=0.016, mat="fastener", h=None, tier=0):
        """Hexagon heads. They vanish first with distance."""
        if self.lod > tier or not len(pts):
            return
        n = V(n).normalized()
        u, w = frame(n)
        h = r * .7 if h is None else h
        P, N = HEAD
        m = np.array((u * r, w * r, n * h))
        q, c = P @ m, N @ np.array((u, w, n))
        o = np.array([tuple(p) for p in pts], float)
        with self.on(tier=9, group=self.group if self.body else self.fasteners):       # one batch the game can drop early
            self.raw((o[:, None] + q[None]).reshape(-1, 3), np.broadcast_to(c, (len(o), *c.shape)).reshape(-1, 3), mat)

    def weld(self, pts, r=0.011):
        """A bead laid along a joint, thick and thin with the hand that laid it."""
        if self.lod or not self.seen():
            return
        p = [V(q) for q in pts]
        out, rnd = [], random.Random(int(sum(abs(c) for q in p for c in q) * 1000))
        for a, b in zip(p, p[1:]):
            n = max(1, int((b - a).length / 0.075)); out += [lerp(a, b, i / n) for i in range(n)]
        out.append(p[-1])
        self.tube(out, [r * rnd.uniform(.82, 1.18) for _ in out], "weld", 5, 1, cap=False)

    def plates(self, o, u, v, us, vs, t, mat, gap=0.010, bolt=0.0, skip=(), cut=0.0, pitch=0.42, back=0.0):
        """Separate plates on a plane. us and vs are the seam positions along u and v."""
        o, u, v = V(o), V(u), V(v)
        n = u.cross(v).normalized()
        for i in range(len(us) - 1):
            for j in range(len(vs) - 1):
                if (i, j) in skip:
                    continue
                a, b, c, d = us[i] + gap / 2, us[i + 1] - gap / 2, vs[j] + gap / 2, vs[j + 1] - gap / 2
                m = mat[(i * 2 + j) % len(mat)] if isinstance(mat, (list, tuple)) else mat
                k = cut if self.lod < 2 else 0
                q = [(a + k, c), (b - k, c), (b, c + k), (b, d - k), (b - k, d), (a + k, d), (a, d - k), (a, c + k)] if k else [(a, c), (b, c), (b, d), (a, d)]
                self.slab([o + u * x + v * y for x, y in q], t, m, back)
                if bolt:
                    e = max(bolt * 2.4, 0.028)
                    nu, nv = max(1, round((b - a - 2 * e) / pitch)), max(1, round((d - c - 2 * e) / pitch))
                    f = [(a + e + (b - a - 2 * e) * x / nu, y) for x in range(nu + 1) for y in (c + e, d - e)] + [(x, c + e + (d - c - 2 * e) * y / nv) for y in range(1, nv) for x in (a + e, b - e)]
                    if k: f = [(x + (k * .5 if x < a + 2 * e else -k * .5 if x > b - 2 * e else 0) * (y < c + 2 * e or y > d - 2 * e), y) for x, y in f]
                    self.bolts([o + u * x + v * y + n * (t + back) for x, y in f], n, bolt)

    def rect(self, p, u, v, w, h, mat, lift=0.002):
        p, u, v = V(p), V(u), V(v)
        n = u.cross(v).normalized()
        q = [p + n * lift + u * a * w / 2 + v * b * h / 2 for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        self.raw([q[i] for i in (0, 1, 2, 0, 2, 3)], [n] * 6, mat)

    def poly(self, pts, mat, lift=0.0):
        """Flat painted patch or lens."""
        if not self.seen():
            return
        pts = [V(p) for p in pts]
        n = normal(pts)
        q = []
        for i in range(1, len(pts) - 1):
            q += [pts[0] + n * lift, pts[i] + n * lift, pts[i + 1] + n * lift]
        self.raw(q, [n] * len(q), mat)

    def disc(self, p, d, r, mat, seg=24, dome=0.0):
        self.lathe(p, d, [(r, 0), (r * .7, dome * .75), (0, dome)] if dome else [(r, 0), (0, 1e-5)], mat, seg, r=0)

    # ------------------------------------------------------------ soft goods
    def soft(self, p, size, mat, r=0.03, rot=None, seg=4, belly=0.0):
        """Upholstery: a box rolled over at every edge. belly swells the two large faces."""
        if not self.seen():
            return
        h = np.array(size, float) / 2; r = min(r, h.min() * .98); s = max(1, (seg, 2, 1, 1)[self.lod])
        m = np.eye(3) if rot is None else np.array(rot.to_3x3())
        def ring(n):                             # angles of a circle whose quarters part to leave the flat faces between them
            return [(q * pi / 2 + i * pi / 2 / s, q) for q in range(4) for i in range(s + 1)][:n]
        A = ring(99); B = [(-pi / 2 + i * pi / 2 / s, -1) for i in range(s + 1)] + [(i * pi / 2 / s, 1) for i in range(s + 1)]
        d = np.array([[(cos(b) * cos(a), cos(b) * sin(a), sin(b)) for a, _ in A] for b, _ in B])
        c = np.array([[((1, -1, -1, 1)[q], (1, 1, -1, -1)[q], e) for _, q in A] for _, e in B], float)
        P = c * (h - r) + d * r
        P, N = np.concatenate([P, P[:, :1]], 1), np.concatenate([d, d[:, :1]], 1)
        a, b, e, f = [(P[i, j], N[i, j]) for i, j in ((slice(None, -1), slice(None, -1)), (slice(None, -1), slice(1, None)), (slice(1, None), slice(1, None)), (slice(1, None), slice(None, -1)))]
        q = [np.stack([w[k] for w in (a, b, e, a, e, f)], 2).reshape(-1, 3) for k in (0, 1)]
        cap = []
        for i, z in ((0, -1), (-1, 1)):          # the flat top and bottom, with a raised middle when stuffed
            loop = P[i][:-1]; mid = np.array((0, 0, z * (h[2] + belly)))
            cap.append((np.stack([np.broadcast_to(mid, loop.shape), loop, np.roll(loop, -1, 0)], 1).reshape(-1, 3), np.broadcast_to((0, 0, z), (len(loop) * 3, 3))))
        P, N = np.concatenate([q[0]] + [c[0] for c in cap]), np.concatenate([q[1]] + [c[1] for c in cap])
        self.raw(*wind(P @ m.T + np.array(p, float), N @ m.T), mat)

    def sheet(self, f, nu, nv, mat, t=0.0):
        """Cloth over a function of two parameters from 0 to 1, drawn on both faces, t apart."""
        if not self.seen():
            return
        nu, nv = [max(1, int(round(n * (1, .5, .25, .2)[self.lod]))) for n in (nu, nv)]
        P = np.array([[tuple(f(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)], float)
        U = np.gradient(P, axis=0) if nu > 1 else np.repeat((P[1] - P[0])[None], 2, 0); W = np.gradient(P, axis=1) if nv > 1 else np.repeat((P[:, 1] - P[:, 0])[:, None], 2, 1)
        N = np.cross(U, W); N /= np.maximum(1e-9, np.linalg.norm(N, axis=2, keepdims=True))
        for s in (1, -1):
            Q, M = P + N * s * t / 2, N * s
            q = [np.stack([w[:-1, :-1], w[1:, :-1], w[1:, 1:], w[:-1, :-1], w[1:, 1:], w[:-1, 1:]], 2).reshape(-1, 3) for w in (Q, M)]
            self.raw(*wind(*q), mat)
        if t and self.lod < 2:                                                   # the cut edge, or one looks in between the two faces
            for p, n, o in ((P[0], N[0], -U[0]), (P[-1], N[-1], U[-1]), (P[:, 0], N[:, 0], -W[:, 0]), (P[:, -1], N[:, -1], W[:, -1])):
                a, b = p + n * t / 2, p - n * t / 2; o = o / np.maximum(1e-9, np.linalg.norm(o, axis=1, keepdims=True))
                self.raw(*wind(np.stack([a[:-1], a[1:], b[1:], a[:-1], b[1:], b[:-1]], 1).reshape(-1, 3), np.stack([o[:-1], o[1:], o[1:], o[:-1], o[1:], o[:-1]], 1).reshape(-1, 3)), mat)

    def chequer(self, x1, x2, y1, y2, z, mat, pitch=0.070, l=0.034, w=0.011, h=0.0022, skip=None):
        """Raised bars of a chequer plate, turned a quarter from one to the next. Boots and tyres polish their tops."""
        if self.lod or not self.seen():
            return
        nx, ny = int((x2 - x1) / pitch), int((y2 - y1) / pitch)
        P = []
        for i in range(nx):
            for j in range(ny):
                c = (x1 + (x2 - x1) * (i + .5) / nx, y1 + (y2 - y1) * (j + .5) / ny)
                if skip and skip(*c): continue
                u = (.7071, .7071) if (i + j) % 2 else (-.7071, .7071); v = (-u[1], u[0])
                a = lambda e, g, q: (c[0] + u[0] * e + v[0] * g, c[1] + u[1] * e + v[1] * g, z + q)
                A, B, C, D, E, F = a(-l / 2, 0, 0), a(0, -w / 2, 0), a(l / 2, 0, 0), a(0, w / 2, 0), a(-l * .27, 0, h), a(l * .27, 0, h)
                P += [A, B, E, E, B, F, B, C, F, C, D, F, F, D, E, D, A, E]
        if not P: return
        P = np.array(P); T = P.reshape(-1, 3, 3); n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); n /= np.linalg.norm(n, axis=1, keepdims=True); n[n[:, 2] < 0] *= -1
        n = n * .75 + np.array((0, 0, .25)); n /= np.linalg.norm(n, axis=1, keepdims=True)
        self.raw(*wind(P, np.repeat(n, 3, 0)), mat)

    def text(self, s, p, u, v, size, mat, lift=0.002, align=0.5, weight=0.17, bridge=True):
        """Stencil paint. The loops stay open where a real stencil needs bridges."""
        if not self.seen():
            return
        p, u, v = V(p), V(u).normalized(), V(v).normalized()
        n = u.cross(v).normalized()
        k, pitch = size / 6.0, 5.6
        for row, line in enumerate(s.split("\n")):
            width = (len(line) * pitch - 1.6) * k
            for i, ch in enumerate(line):
                for st in GLYPH.get(ch, ()):
                    q = [V(a) for a in st]
                    w = 6 * weight / 2
                    loop = (q[0] - q[-1]).length < 1e-6
                    # Mitred ribbon
                    L, R = [], []
                    for j, a in enumerate(q):
                        d0 = (a - q[j - 1]).normalized() if j else (a - q[-2]).normalized() if loop else None
                        d1 = (q[j + 1] - a).normalized() if j < len(q) - 1 else (q[1] - a).normalized() if loop else None
                        d0, d1 = d0 or d1, d1 or d0
                        m = V((-(d0 + d1).y, (d0 + d1).x)); m = m.normalized() if m.length > 1e-6 else V((-d0.y, d0.x))
                        e = w / max(.5, m.dot(V((-d0.y, d0.x))))
                        L.append(a + m * e); R.append(a - m * e)
                    for j in range(len(q) - 1):
                        f = [R[j], R[j + 1], L[j + 1], L[j]]
                        if bridge and size > .2 and (q[j + 1] - q[j]).length > 3.8 and ch in "ABDOPRQ0689" and abs(q[j + 1].x - q[j].x) < .1:
                            c = (q[j] + q[j + 1]) / 2; d = (q[j + 1] - q[j]).normalized() * .30
                            cuts = [[R[j], V((R[j].x, (c - d).y)), V((L[j].x, (c - d).y)), L[j]], [V((R[j].x, (c + d).y)), R[j + 1], L[j + 1], V((L[j].x, (c + d).y))]]
                        else:
                            cuts = [f]
                        for g in cuts:
                            h = [p + u * ((a.x + i * pitch) * k - width * align) + v * ((a.y - 3 - row * 8.4) * k) + n * lift for a in g]
                            self.raw(*wind(np.array([tuple(h[t]) for t in (0, 1, 2, 0, 2, 3)]), np.array([tuple(n)] * 6)), mat)


def wind(p, n):
    """Counter clockwise seen from the side the normals point to."""
    p, n = np.array(p, float).reshape(-1, 3, 3), np.array(n, float).reshape(-1, 3, 3)
    c = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
    f = np.einsum("ij,ij->i", c, n.sum(1)) < 0
    p[f], n[f] = p[f][:, ::-1], n[f][:, ::-1]
    ok = np.linalg.norm(c, axis=1) > 1e-12
    return p[ok].reshape(-1, 3), n[ok].reshape(-1, 3)
