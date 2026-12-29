"""Smooth hulls and clean cuts of the Heron. Metres: X starboard, Y ahead, Z up. Level parked ground is Z = 0."""
import sys
from contextlib import contextmanager
from pathlib import Path
from math import cos, sin, tan, pi, tau, radians, degrees, hypot, atan2, sqrt
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "parts"))
import bpy, bmesh
import numpy as np
from mathutils import Vector as V, Matrix
import forge
from forge import Part, MAT, X, Y, Z, frame, curve

INTO, RIDE = [None], [""]                   # the collection everything goes to, and the moving body it rides on
SKINS = {}                                  # paints that change colour along a plane and have joints, in the axes of their object


def into(name):
    c = bpy.data.collections.new(name); bpy.context.scene.collection.children.link(c); INTO[0] = c
    return c


@contextmanager
def on(body):
    old = RIDE[0]; RIDE[0] = body
    try: yield
    finally: RIDE[0] = old


def link(o):
    o["body"] = RIDE[0]; INTO[0].objects.link(o)
    return o


class Bit(Part):
    """A part that knows which moving body it rides on."""
    def __init__(self, *a): super().__init__(*a); self.ride = RIDE[0]

    def emit(self, M=None):
        o = super().emit()
        if o is None: return None
        o["body"] = self.ride
        if M is not None: o.matrix_world = M
        return o


def skin(name, upper, bands=(), seams=()):
    """Bands are (nx, ny, nz, d, paint): the paint where n . p > d. Seams are (axis, place)."""
    SKINS[name] = dict(upper=upper, bands=list(bands), seams=list(seams))


# ---------------------------------------------------------------- hulls
def spline(K, n):
    K = np.asarray(K, float); A = np.vstack([2 * K[0] - K[1], K, 2 * K[-1] - K[-2]])
    d = np.maximum(np.linalg.norm(np.diff(A[:, :3], axis=0), axis=1), 1e-4) ** .5; out = []
    for i in range(1, len(A) - 2):
        t0, t1 = 0, d[i - 1]; t2 = t1 + d[i]; t3 = t2 + d[i + 1]
        for t in np.linspace(t1, t2, 24, endpoint=False):
            a1 = (t1 - t) / (t1 - t0) * A[i - 1] + (t - t0) / (t1 - t0) * A[i]; a2 = (t2 - t) / (t2 - t1) * A[i] + (t - t1) / (t2 - t1) * A[i + 1]; a3 = (t3 - t) / (t3 - t2) * A[i + 1] + (t - t2) / (t3 - t2) * A[i + 2]
            b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2; b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3; out.append((t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2)
    out = np.array(out + [A[-2]]); s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(out[:, :3], axis=0), axis=1))]; u = np.linspace(0, s[-1], n)
    return np.stack([np.interp(u, s, out[:, k]) for k in range(out.shape[1])], 1)


def section(w, up, dn, nu, nd, m):
    t = np.linspace(0, tau, 720, endpoint=False); c, s = np.cos(t), np.sin(t); n = np.where(s >= 0, nu, nd)
    x = w * np.sign(c) * np.abs(c) ** (2 / n); y = np.where(s >= 0, up, dn) * np.sign(s) * np.abs(s) ** (2 / n)
    q = np.r_[0, np.cumsum(np.hypot(np.diff(np.r_[x, x[0]]), np.diff(np.r_[y, y[0]])))]; u = np.linspace(0, q[-1], m, endpoint=False)
    return np.interp(u, q, np.r_[x, x[0]]), np.interp(u, q, np.r_[y, y[0]])


def grow(K, d, ends=True):
    """The same hull d metres further out, or further in when d is negative."""
    K = [list(r) for r in K]; s = 1 if K[0][0] > K[-1][0] else -1
    for r in K: r[2] = max(.02, r[2] + d); r[3] = max(.02, r[3] + d); r[4] = max(.02, r[4] + d)
    if ends: K[0][0] += s * d; K[-1][0] -= s * d
    return K


def hull(name, K, mat, n=150, m=132, M=None, keep=True, sharp=34):
    """Closed loft. Rows: place along Y, centre height, half width, height above, height below, squareness above and below."""
    R = spline(K, n); R[:, 2:5] = np.maximum(R[:, 2:5], .004); R[:, 5:] = np.maximum(R[:, 5:], 1.2)
    P = np.zeros((n, m, 3))
    for i, (y, zc, w, up, dn, nu, nd) in enumerate(R):
        a, b = section(w, up, dn, nu, nd, m); P[i] = np.stack([a, np.full(m, y), b + zc], 1)
    F = [(i * m + j, i * m + (j + 1) % m, (i + 1) * m + (j + 1) % m, (i + 1) * m + j) for i in range(n - 1) for j in range(m)] + [tuple(range(m)), tuple((n - 1) * m + j for j in range(m))]
    return solid(name, P.reshape(-1, 3), F, mat, M, keep, sharp)


def solid(name, P, F, mat, M=None, keep=True, sharp=34):
    me = bpy.data.meshes.new(name); me.from_pydata(np.asarray(P, float).tolist(), [], F); me.materials.append(MAT[mat])
    b = bmesh.new(); b.from_mesh(me); bmesh.ops.recalc_face_normals(b, faces=b.faces); b.to_mesh(me); b.free()
    o = bpy.data.objects.new(name, me)
    if M is not None: o.matrix_world = M
    if keep: finish(o, sharp)
    return link(o)


def finish(o, sharp=34):
    o.data.shade_smooth(); o.data.set_sharp_from_angle(angle=radians(sharp))
    return o


def rounded(pts, r, k=7):
    """Corners of a 2D outline turned into arcs."""
    out = []; n = len(pts)
    for i in range(n):
        p, a, b = (V((*pts[(i + j) % n], 0)) for j in (0, -1, 1)); u, w = (a - p).normalized(), (b - p).normalized(); g = u.angle(w); q = min(r[i] if isinstance(r, (list, tuple)) else r, .45 * min((a - p).length, (b - p).length) * tan(g / 2)); l = q / tan(g / 2)
        c = p + (u + w).normalized() * q / sin(g / 2); s, e = p + u * l - c, p + w * l - c; t = s.angle(e, 0)
        for j in range(k + 1):
            f = j / k; v = (s * sin((1 - f) * t) + e * sin(f * t)) / sin(t) if t > 1e-5 else s; out.append(((c + v).x, (c + v).y))
    return out


def prism(pts, axis, a, b, mat="dark", name="cut", M=None):
    """2D outline pushed along an axis. x takes (y, z), y takes (x, z), z takes (x, y)."""
    at = {"x": lambda p, d: (d, p[0], p[1]), "y": lambda p, d: (p[0], d, p[1]), "z": lambda p, d: (p[0], p[1], d)}[axis]; n = len(pts)
    P = [at(p, d) for d in (a, b) for p in pts]; F = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    return solid(name, P, F, mat, M, False)


def swell(pts, d):
    """An outline d wider all round."""
    c = [V((*p, 0)) for p in pts]; n = len(c); s = sum(c[i].x * c[(i + 1) % n].y - c[(i + 1) % n].x * c[i].y for i in range(n)); out = []
    for i in range(n):
        a, b = (c[i] - c[i - 1]), (c[(i + 1) % n] - c[i]); a = a if a.length > 1e-6 else b; q = (a.normalized() + b.normalized()); q = q.normalized() if q.length > 1e-6 else b.normalized(); k = V((q.y, -q.x, 0)) * (1 if s > 0 else -1); f = max(.5, k.dot(V((b.y, -b.x, 0)).normalized() * (1 if s > 0 else -1))) if b.length > 1e-6 else 1
        p = c[i] + k * d / f; out.append((p.x, p.y))
    return out


def carve(o, cuts, op="DIFFERENCE", drop=True, sharp=34, solver="MANIFOLD"):
    """Cut, join or meet, then bake the result into a plain mesh."""
    for c in cuts if isinstance(cuts, (list, tuple)) else [cuts]:
        b = o.modifiers.new("b", "BOOLEAN"); b.operation, b.object, b.solver = op, c, solver
        if hasattr(b, "material_mode"): b.material_mode = "TRANSFER"
    bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(o.evaluated_get(dg)); o.modifiers.clear(); old = o.data; o.data = me; bpy.data.meshes.remove(old)
    if drop:
        for c in cuts if isinstance(cuts, (list, tuple)) else [cuts]: bpy.data.objects.remove(c)
    if len(o.data.polygons) == 0: print("EMPTY after boolean:", o.name)
    return finish(o, sharp)


def move(objs, M):
    for o in objs: o.matrix_world = M @ o.matrix_world


def part(name, bevel=.006, seg=2): return Bit(name, bevel, seg, INTO[0])


def lens(p, at, d, r, mat, hood="graphite"):
    """A lamp: hood, bezel and lens."""
    at, d = V(at), V(d).normalized()
    p.lathe(at - d * r * 1.5, d, [(0, 0), (r * .7, 0), (r * 1.25, r * .7), (r * 1.25, r * 1.7), (r * 1.06, r * 1.7), (r * 1.02, r * 1.35), (0, r * 1.35)], hood, 28)
    p.lathe(at - d * r * .12, d, [(0, 0), (r * .99, 0), (r * .85, r * .10), (0, r * .16)], mat, 28)
