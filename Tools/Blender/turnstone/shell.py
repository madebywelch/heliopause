"""Skins with real openings. A loft is a grid of points with normals; openings are cut along the zero line of a signed
distance, so borders are sharp, a door leaf is the very piece the door hole leaves, and glass follows the hull."""
import numpy as np
import bpy
from math import pi, tau, radians, cos, sin
from mathutils import Vector as V, Matrix
from kit import *
import kit


def spline(K, n):
    K = np.asarray(K, float)
    A = np.vstack([2 * K[0] - K[1], K, 2 * K[-1] - K[-2]])
    d = np.maximum(np.linalg.norm(np.diff(A[:, :3], axis=0), axis=1), 1e-4) ** .5
    out = []
    for i in range(1, len(A) - 2):
        t0, t1 = 0, d[i - 1]; t2, t3 = t1 + d[i], t1 + d[i] + d[i + 1]
        for t in np.linspace(t1, t2, 40, endpoint=False):
            a1 = (t1 - t) / (t1 - t0) * A[i - 1] + (t - t0) / (t1 - t0) * A[i]; a2 = (t2 - t) / (t2 - t1) * A[i] + (t - t1) / (t2 - t1) * A[i + 1]
            a3 = (t3 - t) / (t3 - t2) * A[i + 1] + (t - t2) / (t3 - t2) * A[i + 2]
            b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2; b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3
            out.append((t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2)
    out = np.array(out + [A[-2]])
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(out[:, :3], axis=0), axis=1))]
    u = np.linspace(0, s[-1], n)
    return np.stack([np.interp(u, s, out[:, k]) for k in range(out.shape[1])], 1)


def section(w, up, dn, nu, nd, m):
    t = np.linspace(0, tau, 1440, endpoint=False); c, s = np.cos(t), np.sin(t); n = np.where(s >= 0, nu, nd)
    x = w * np.sign(c) * np.abs(c) ** (2 / n); y = np.where(s >= 0, up, dn) * np.sign(s) * np.abs(s) ** (2 / n)
    q = np.r_[0, np.cumsum(np.hypot(np.diff(np.r_[x, x[0]]), np.diff(np.r_[y, y[0]])))]
    u = np.linspace(0, q[-1], m, endpoint=False)
    return np.interp(u, q, np.r_[x, x[0]]), np.interp(u, q, np.r_[y, y[0]])


def rect(a, b, ca, cb, ha, hb, r=.12):
    """Signed distance to a rounded rectangle, positive inside."""
    qa, qb = np.abs(a - ca) - ha + r, np.abs(b - cb) - hb + r
    return -(np.hypot(np.maximum(qa, 0), np.maximum(qb, 0)) + np.minimum(np.maximum(qa, qb), 0) - r)


def circ(a, b, ca, cb, r): return r - np.hypot(a - ca, b - cb)
def lo(*a): return np.minimum.reduce(np.broadcast_arrays(*a))
def hi(*a): return np.maximum.reduce(np.broadcast_arrays(*a))
def where(c, a, b=-9.0): return np.where(c, a, b)


class Loft:
    """Rows: y, middle height, half width, height above and below, squareness above and below. x moves it sideways."""
    def __init__(s, K, n=300, m=260, x=0.0, caps=14):
        s.K, s.m, s.x, s.caps = K, m, x, caps
        R = spline(K, n); R[:, 2:5] = np.maximum(R[:, 2:5], .004); R[:, 5:] = np.maximum(R[:, 5:], 1.6); s.R = R
        s.y0, s.y1 = R[:, 0].min(), R[:, 0].max()

    def row(s, y):
        o = np.argsort(s.R[:, 0]); return [np.interp(y, s.R[o, 0], s.R[o, k]) for k in range(1, 7)]

    def inside(s, X, Y, Z, off=0.0):
        """Positive inside, about metres near the skin."""
        zc, w, up, dn, nu, nd = s.row(Y); u = Z >= zc
        w, h, n = np.maximum(w - off, .01), np.maximum(np.where(u, up, dn) - off, .01), np.where(u, nu, nd)
        a, b = np.abs(X - s.x) / w, np.abs(Z - zc) / h; k = np.maximum((a ** n + b ** n) ** (1 / n), 1e-6)
        d = (1 - k) * np.minimum(w, h)
        return np.minimum(d, np.minimum(Y - s.y0 - off, s.y1 - off - Y))

    def half(s, y, z, off=0.0):
        zc, w, up, dn, nu, nd = s.row(y); h, n = (up, nu) if z >= zc else (dn, nd)
        return float((w - off) * max(0, 1 - (abs(z - zc) / (h - off)) ** n) ** (1 / n))

    def top(s, y, x=0.0, off=0.0):
        zc, w, up, dn, nu, nd = s.row(y); return float(zc + (up - off) * max(0, 1 - (abs(x) / (w - off)) ** nu) ** (1 / nu))

    def surf(s, off=0.0):
        P = []
        for y, zc, w, up, dn, nu, nd in s.R:
            a, b = section(max(w - off, .003), max(up - off, .003), max(dn - off, .003), nu, nd, s.m)
            P.append(np.stack([a + s.x, np.full(s.m, min(max(y, s.y0 + off), s.y1 - off)), b + zc], 1))
        c0, c1 = P[0].mean(0), P[-1].mean(0); f = np.r_[.0004, np.linspace(.03, 1, s.caps, endpoint=False)]
        P = np.array([c0 + (P[0] - c0) * k for k in f] + P + [c1 + (P[-1] - c1) * k for k in f[::-1]]); n, m = P.shape[:2]
        du = np.roll(P, -1, 1) - np.roll(P, 1, 1); dv = np.gradient(P, axis=0); N = np.cross(du, dv)
        l = np.linalg.norm(N, axis=2, keepdims=True); N /= np.maximum(l, 1e-12); N[l[..., 0] < 1e-12] = (0, 0, 1)
        i = np.arange(n * m).reshape(n, m); F = np.stack([i[:-1], np.roll(i, -1, 1)[:-1], np.roll(i, -1, 1)[1:], i[1:]], -1).reshape(-1, 4)
        g = Patch(P.reshape(-1, 3), N.reshape(-1, 3), F)
        # normals point out of the solid
        mid = P[n // 2]; k = np.argmax(mid[:, 0]); 
        if N[n // 2, k, 0] < 0: g.N = -g.N
        return g


def piece(l, y0, y1, n=260, m=900):
    """The same skin with a much finer grid between two places, for lids you look at closely."""
    q = Loft.__new__(Loft); q.K, q.m, q.x, q.caps = l.K, m, l.x, 2; q.R = np.array([[y] + l.row(y) for y in np.linspace(y0, y1, n)]); q.y0, q.y1 = l.y0, l.y1; return q


class Patch:
    def __init__(s, P, N, F, loops=None): s.P, s.N, s.F, s.new = np.asarray(P, float), np.asarray(N, float), [tuple(map(int, f)) for f in F], []
    def copy(s): q = Patch.__new__(Patch); q.P, q.N, q.F, q.new = s.P.copy(), s.N.copy(), list(s.F), []; return q

    def cut(s, fn):
        """Keep where fn(X, Y, Z) is positive. The edges it leaves are in .new"""
        d = np.asarray(fn(*s.P.T), float); d = np.where(np.abs(d) < 1e-7, 1e-7, d)
        pos = d > 0; made, P, N, out, new = {}, [], [], [], []; base = len(s.P)
        def mid(a, b):
            k = (a, b) if a < b else (b, a)
            if k not in made:
                t = d[k[0]] / (d[k[0]] - d[k[1]]); made[k] = base + len(P)
                P.append(s.P[k[0]] * (1 - t) + s.P[k[1]] * t); v = s.N[k[0]] * (1 - t) + s.N[k[1]] * t; N.append(v / max(1e-9, np.linalg.norm(v)))
            return made[k]
        for f in s.F:
            c = [pos[i] for i in f]
            if all(c): out.append(f); continue
            if not any(c): continue
            q, e = [], []
            for i in range(len(f)):
                a, b = f[i], f[(i + 1) % len(f)]
                if pos[a]: q.append(a)
                if pos[a] != pos[b]: m = mid(a, b); q.append(m); e.append(m)
            if len(q) > 2: out.append(tuple(q))
            if len(e) == 2: new.append((e[0], e[1]) if pos[f[0]] or True else e)
        s.F = out; s.new = new
        if P: s.P, s.N = np.vstack([s.P, P]), np.vstack([s.N, N])
        return s

    def border(s):
        seen = {}
        for f in s.F:
            for i in range(len(f)):
                a, b = f[i], f[(i + 1) % len(f)]; k = (min(a, b), max(a, b)); seen.setdefault(k, []).append((a, b))
        return [v[0] for v in seen.values() if len(v) == 1]

    def loops(s, edges=None):
        """Closed rings of points and normals along the last cut."""
        nxt = {}
        for a, b in edges if edges is not None else s.new: nxt.setdefault(a, []).append(b); nxt.setdefault(b, []).append(a)
        out, done = [], set()
        for a in nxt:
            if a in done: continue
            r = [a]; done.add(a)
            for _ in range(2):                  # an open edge is found somewhere in its middle, so it is followed both ways
                while True:
                    n = [b for b in nxt[r[-1]] if b not in done]
                    if not n: break
                    r.append(n[0]); done.add(n[0])
                if r[0] in nxt[r[-1]]: break
                r.reverse()
            if len(r) > 8: out.append((s.P[r], s.N[r], r[0] in nxt[r[-1]]))
        return out

    def rim(s, depth, mat, body, name="Rim", pick=None, fns=None, start=0.0, steep=.62, level=False, lining=None):
        """The thickness of the skin at its borders. With fns, the functions that cut the openings, the reveal runs straight in
        along each opening and reaches the lining, however steep the skin is there. start leaves out what lies before that depth: what one
        sees from a room belongs to the room. level: depth counts straight into the skin, as start does. Its face looks into the opening."""
        e = [(a, b) for a, b in s.border() if pick is None or pick(s.P[a], s.P[b])]
        if not e: return
        if fns:
            i = np.unique(e); p, n = s.P[i], s.N[i]; near = np.argmin([np.abs(fn(*p.T)) for fn in fns], 0); W = np.zeros((len(s.P), 3))
            for k, fn in enumerate(fns):
                m = near == k
                if not m.any(): continue
                q, d = p[m], 2e-3; g = np.stack([np.asarray(fn(*(q + d * np.eye(3)[c]).T), float) - fn(*(q - d * np.eye(3)[c]).T) for c in range(3)], 1); g /= np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)
                w = n[m] - g * (g * n[m]).sum(1, keepdims=True); w /= np.maximum(np.linalg.norm(w, axis=1, keepdims=True), 1e-9); W[i[m]] = w / np.maximum((w * n[m]).sum(1, keepdims=True), steep(p[m]) if callable(steep) else steep) ** 2.3
            s_N, s.N = s.N, W
        P, F = [], []; straight = (W * s_N).sum(1) if fns else np.ones(len(s.P)); straight = np.maximum(straight, .2)
        end = depth / straight if level else np.full(len(s.P), depth)
        if lining is not None:
            # Clip the jamb to the curved liner. An overlong straight reveal
            # projects into the room and shows its back at grazing angles.
            ids = np.unique(e)
            p, direction = s.P[ids], s.N[ids]
            low, high = np.zeros((len(ids), 1)), end[ids, None]
            for _ in range(12):
                mid = (low + high) * .5
                seated = lining(*(p - mid * direction).T)[:, None] >= .001
                low, high = np.where(seated, low, mid), np.where(seated, mid, high)
            end[ids] = high[:, 0]
        for a, b in e:
            o = len(P); u, v = s.N[a], s.N[b]; (a0, a1), (b0, b1) = ((start / straight[i], end[i]) for i in (a, b)); P += [s.P[a] - u * a0, s.P[b] - v * b0, s.P[b] - v * max(b0, b1), s.P[a] - u * max(a0, a1)]; F.append((o, o + 1, o + 2, o + 3))
        if fns: s.N = s_N
        if s.wound() > 0: F = [f[::-1] for f in F]
        me = bpy.data.meshes.new(name); me.from_pydata(np.array(P).tolist(), [], F); me.materials.append(kit.MAT[mat]); me.shade_flat()
        return put(me, name, body)

    def wound(s):
        """Positive when the corners of the faces run round the normals counterclockwise."""
        return sum(float(np.dot(np.cross(s.P[f[1]] - s.P[f[0]], s.P[f[2]] - s.P[f[0]]), s.N[f[0]])) for f in s.F[:: max(1, len(s.F) // 60)])

    def emit(s, mat, body, name="Skin", back=False):
        used = np.unique([i for f in s.F for i in f]) if s.F else []
        if not len(used): return None
        r = np.full(len(s.P), -1); r[used] = np.arange(len(used)); F = [tuple(int(r[i]) for i in f) for f in s.F]
        P, N = s.P[used], s.N[used]
        if (s.wound() < 0) != back: F = [f[::-1] for f in F]
        me = bpy.data.meshes.new(name); me.from_pydata(P.tolist(), [], F); me.materials.append(kit.MAT[mat]); me.shade_smooth()
        me.normals_split_custom_set_from_vertices((N if not back else -N).tolist())
        return put(me, name, body)


def plane(axis, at, u, v, step=.07):
    """Flat grid. axis x spans (y, z), y spans (x, z), z spans (x, y)."""
    a = np.linspace(u[0], u[1], max(2, int((u[1] - u[0]) / step) + 1)); b = np.linspace(v[0], v[1], max(2, int((v[1] - v[0]) / step) + 1))
    A, B = np.meshgrid(a, b, indexing="ij"); C = np.full(A.shape, at); k = "xyz".index(axis)
    P = np.stack({"x": (C, A, B), "y": (A, C, B), "z": (A, B, C)}[axis], -1).reshape(-1, 3); N = np.zeros_like(P); N[:, k] = 1
    i = np.arange(A.size).reshape(A.shape); return Patch(P, N, np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[:-1, 1:]], -1).reshape(-1, 4))


def wall(axis, a, b, u, v, keep, mats, body="Hull", name="Wall", rim=None, step=.07):
    """Flat wall from a to b with openings. mats: the face at a, the face at b."""
    p = plane(axis, b, u, v, step)
    for k in keep if isinstance(keep, (list, tuple)) else [keep]: p.cut(k)
    q = p.copy(); q.P[:, "xyz".index(axis)] = a
    p.emit(mats[1], body, name); q.N = -q.N; q.emit(mats[0], body, name); p.rim(b - a, rim or mats[1], body, name + " edge")
    return p


BODY, COL, LOOSE = {}, [None], []


def begin(col):
    BODY.clear(); COL[0] = col; LOOSE.clear()


def body(name):
    if name not in BODY:
        e = bpy.data.objects.new("T " + name, None); e.empty_display_size = .2; COL[0].objects.link(e); BODY[name] = e
        if name != "Root": e.parent = body("Root")
    return BODY[name]


def put(me, name, b):
    o = bpy.data.objects.new(name, me); COL[0].objects.link(o); o.parent = body(b); return o


class Bit(Part):
    """A part that knows which moving body it rides on."""
    def __init__(s, name, bevel=.006, seg=2, body="Hull"): super().__init__(name, bevel, seg, COL[0]); s.ride = body; LOOSE.append(s)

    def text(s, t, p, u, v, size, mat, depth=.002, align="CENTER", font=None):
        """As in the kit, with curves fine enough to look at from arm's length. Coarser levels lift it clear of the skin."""
        e = kit.SLACK[0]
        if size < 6 * e: return
        if e > .001: depth += e
        f = bpy.data.curves.new("t", "FONT"); f.body, f.size, f.align_x, f.align_y, f.resolution_u = t, size, align, "CENTER", 14 if size > .2 and e < .001 else 4 if e < .004 else 2
        o = bpy.data.objects.new("t", f); bpy.context.scene.collection.objects.link(o); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); n = V(u).cross(V(v)).normalized()
        s.add([V(p) + V(u) * q.co.x + V(v) * q.co.y + n * depth for q in me.vertices], [tuple(g.vertices) for g in me.polygons], mat); bpy.data.objects.remove(o); bpy.data.meshes.remove(me); bpy.data.curves.remove(f)

    def ring(s, o, axis, r0, r1, a, b, mat, seg=48):
        """A sleeve with a real hole, from a to b along the axis."""
        c = min(.006, (r1 - r0) * .3, abs(b - a) * .2); s.lathe(o, axis, [(r0, a), (r1 - c, a), (r1, a + c), (r1, b - c), (r1 - c, b), (r0, b)], mat, seg, True)

    def trim(s, loop, w, h, mat, lift=0.0, inset=0.0, step=.035):
        """A frame along a cut: w wide, h proud of the skin."""
        P, N, closed = loop
        if not closed: return
        d = np.linalg.norm(np.diff(np.vstack([P, P[:1]]), axis=0), axis=1); t = np.r_[0, np.cumsum(d)]; n = max(24, int(t[-1] / step)); u = np.linspace(0, t[-1], n, endpoint=False)
        Q = np.stack([np.interp(u, t, np.r_[P[:, k], P[:1, k]]) for k in range(3)], 1); M = np.stack([np.interp(u, t, np.r_[N[:, k], N[:1, k]]) for k in range(3)], 1)
        for _ in range(2): Q = .5 * Q + .25 * (np.roll(Q, 1, 0) + np.roll(Q, -1, 0))
        M /= np.linalg.norm(M, axis=1, keepdims=True); T = np.roll(Q, -1, 0) - np.roll(Q, 1, 0); T /= np.linalg.norm(T, axis=1, keepdims=True); B = np.cross(T, M)
        c = min(w, h) * .3
        s.loft([[V(q + b * x + m * y) for x, y in ((-w / 2 + inset, lift - .02), (w / 2 + inset, lift - .02), (w / 2 + inset, lift + h - c), (w / 2 - c + inset, lift + h), (-w / 2 + c + inset, lift + h), (-w / 2 + inset, lift + h - c))] for q, b, m in zip(Q, B, M)], mat, closed=True)


    def band(s, loop, fn, a, b, lo, hi, mat, c=0.0, keep=None, step=.035):
        """A strip along a cut, open or closed. It lies from a to b into the opening that fn describes, and from lo to hi out of the skin."""
        P, N, closed = loop
        if keep is not None and not (k := np.asarray(keep(P))).all():
            if closed: i = int(np.argmin(k)); P, N, k = np.roll(P, -i, 0), np.roll(N, -i, 0), np.roll(k, -i, 0)
            ends = np.flatnonzero(np.diff(np.r_[False, k, False]))
            for i, j in zip(ends[::2], ends[1::2]):
                if j - i > 3: s.band((P[i:j], N[i:j], False), fn, a, b, lo, hi, mat, c, None, step)
            return
        q = np.vstack([P, P[:1]]) if closed else P; M = np.vstack([N, N[:1]]) if closed else N; t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]; n = max(12, int(t[-1] / step)); u = np.linspace(0, t[-1], n, endpoint=not closed)
        Q = np.stack([np.interp(u, t, q[:, k]) for k in range(3)], 1); M = np.stack([np.interp(u, t, M[:, k]) for k in range(3)], 1); M /= np.linalg.norm(M, axis=1, keepdims=True)
        T = np.roll(Q, -1, 0) - np.roll(Q, 1, 0) if closed else np.gradient(Q, axis=0); T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9); B = np.cross(T, M); B /= np.maximum(np.linalg.norm(B, axis=1, keepdims=True), 1e-9)
        if np.median(fn(*(Q + B * .02).T)) < np.median(fn(*(Q - B * .02).T)): B = -B
        form = ((a, lo), (b, lo), (b, hi - c), (b - c, hi), (a + c, hi), (a, hi - c)) if c else ((a, lo), (b, lo), (b, hi), (a, hi))
        s.loft([[V(p + e * x + m * y) for x, y in form] for p, e, m in zip(Q, B, M)], mat, closed=closed)


def finish_all():
    for p in LOOSE:
        o = p.emit(COL[0])
        if o: o.parent = body(p.ride)
    LOOSE.clear()


def strip(patch, gaps, axis=1):
    """Cut a skin into separate plates with real gaps between them. Coarser levels get wider ones, because a gap thinner than
    a pixel breaks up into dashes. From 20 m one sheet does."""
    w = max(.006, 1.7 * kit.SLACK[0])
    if kit.SLACK[0] > .01: yield patch; return
    e = [-99.0] + sorted(gaps) + [99.0]
    for a, b in zip(e, e[1:]):
        q = patch.copy()
        if a > -90: q.cut(lambda *p, a=a: p[axis] - a - w)
        if b < 90: q.cut(lambda *p, b=b: b - w - p[axis])
        if q.F: yield q
