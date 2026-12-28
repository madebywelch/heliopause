"""Triangles on their way to a file: what an object looks like as drawn, cuts along planes, fewer triangles where a skin is flat.
The Turnstone's slim.py without her own paints. meshoptimizer 0.25 does the reducing, see heron/README.md."""
import ctypes
import os
from math import cos, radians
import numpy as np

if "MESHOPT" not in os.environ: raise SystemExit("Set MESHOPT to the meshoptimizer library, see heron/README.md")
mo = ctypes.CDLL(os.environ["MESHOPT"]).meshopt_simplifyWithAttributes
mo.restype = ctypes.c_size_t
mo.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_float, ctypes.c_uint, ctypes.c_void_p]
LOCK, ABSOLUTE, PRUNE, PERMISSIVE = 1, 4, 8, 32

def corners(o, dg):
    """Triangles of one object as drawn, with the normal of every corner: P (n,3,3), N (n,3,3), material names (n)."""
    e = o.evaluated_get(dg); me = e.to_mesh(); me.calc_loop_triangles(); t = len(me.loop_triangles)
    co = np.empty(len(me.vertices) * 3, "f4"); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3); no = np.empty(len(me.loops) * 3, "f4"); me.corner_normals.foreach_get("vector", no); no = no.reshape(-1, 3)
    v, l, m = np.empty(t * 3, "i4"), np.empty(t * 3, "i4"), np.empty(t, "i4"); me.loop_triangles.foreach_get("vertices", v); me.loop_triangles.foreach_get("loops", l); me.loop_triangles.foreach_get("material_index", m)
    out = co[v].reshape(-1, 3, 3).astype("f8"), no[l].reshape(-1, 3, 3).astype("f8"), np.array([k.name.split(".")[0] for k in o.data.materials])[m]
    e.to_mesh_clear(); return out


def welded(P, digits=5):
    q = np.round(P.reshape(-1, 3), digits) + 0.0; _, first, ix = np.unique(q, axis=0, return_index=True, return_inverse=True); return q[first], ix.reshape(-1, 3)


def soften(P, angle=32):
    """Normals for flat shaded strips: smooth along the curve, sharp at the corner."""
    _, ix = welded(P, 4); n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); a = np.linalg.norm(n, axis=1, keepdims=True); u = n / np.maximum(a, 1e-12); by = {}
    for t, row in enumerate(ix):
        for k in row: by.setdefault(k, []).append(t)
    N = np.empty_like(P); c = cos(radians(angle))
    for t, row in enumerate(ix):
        for j, k in enumerate(row): near = [q for q in by[k] if u[q] @ u[t] > c]; s = n[near].sum(0); l = np.linalg.norm(s); N[t, j] = s / l if l > 1e-12 else u[t]
    return N


def islands(P):
    """Which solid each triangle belongs to."""
    V, T = welded(P); lab = np.arange(len(V))
    while True:
        m = lab[T].min(1); new = lab.copy(); np.minimum.at(new, T.ravel(), np.repeat(m, 3)); new = new[new]
        if (new == lab).all(): return np.unique(lab[T[:, 0]], return_inverse=True)[1]
        lab = new


def simplify(P, N, error, turn, options=0, keep=1):
    """Fewer triangles, none of them further than `error` metres off. turn is what one unit of a wrong normal costs, in metres."""
    a = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) > 1e-9; P, N = P[a], N[a]
    if len(P) < 9: return P, N
    v = np.concatenate([np.round(P.reshape(-1, 3), 5), np.round(N.reshape(-1, 3), 3)], 1).astype("<f4") + 0.0; u, ix = np.unique(v, axis=0, return_inverse=True); ix = ix.ravel().astype("u4"); u = np.ascontiguousarray(u, "<f4"); out = np.empty(len(ix), "u4"); w = np.full(3, turn, "<f4"); r = ctypes.c_float()
    n = mo(out.ctypes.data, ix.ctypes.data, len(ix), u.ctypes.data, len(u), 24, u.ctypes.data + 12, 24, w.ctypes.data, 3, None, keep * 3, error, options | ABSOLUTE, ctypes.byref(r)); T = out[:n].reshape(-1, 3)
    return u[T, :3].astype("f8"), u[T, 3:].astype("f8")


def simplify_painted(P, N, paint, error, turn, options=0):
    """The same for an object of several paints at once, so no crack opens where two of them meet. paint is a number for each triangle."""
    a = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) > 1e-9; P, N, paint = P[a], N[a], paint[a]
    if len(P) < 9: return P, N, paint
    v = np.concatenate([np.round(P.reshape(-1, 3), 5), np.round(N.reshape(-1, 3), 3), np.repeat(paint, 3)[:, None]], 1).astype("<f4") + 0.0; u, ix = np.unique(v, axis=0, return_inverse=True); ix = ix.ravel().astype("u4"); u = np.ascontiguousarray(u, "<f4"); out = np.empty(len(ix), "u4"); w = np.array([turn] * 3 + [1.0], "<f4"); r = ctypes.c_float()
    n = mo(out.ctypes.data, ix.ctypes.data, len(ix), u.ctypes.data, len(u), 28, u.ctypes.data + 12, 28, w.ctypes.data, 4, None, 3, error, options | ABSOLUTE, ctypes.byref(r)); T = out[:n].reshape(-1, 3)
    return u[T, :3].astype("f8"), u[T, 3:6].astype("f8"), np.round(u[T[:, 0], 6]).astype(int)


def cleave(P, N, n, d):
    """Cuts triangles along the plane n . p = d. Returns the side where n . p > d and the other one."""
    n = np.asarray(n, float); h = P @ n - d; h[np.abs(h) < 1e-7] = 1e-7; up = (h > 0).sum(1); out = {True: [], False: []}
    for side, full, one in ((True, 3, 1), (False, 0, 2)):
        out[side].append((P[up == full], N[up == full]))
    for odd, k in ((True, 1), (False, 2)):                                            # one corner alone on the upper, or on the lower side
        m = up == k
        if not m.any(): continue
        p, q, e = P[m], N[m], h[m]; first = np.argmax((e > 0) == odd, 1); r = (np.arange(3)[None] + first[:, None]) % 3; i = np.arange(len(p))[:, None]; p, q, e = p[i, r], q[i, r], e[i, r]
        s, t = (e[:, 0] / (e[:, 0] - e[:, 1]))[:, None], (e[:, 0] / (e[:, 0] - e[:, 2]))[:, None]
        a, b = p[:, 0] + (p[:, 1] - p[:, 0]) * s, p[:, 0] + (p[:, 2] - p[:, 0]) * t; na, nb = q[:, 0] + (q[:, 1] - q[:, 0]) * s, q[:, 0] + (q[:, 2] - q[:, 0]) * t
        out[odd].append((np.stack([p[:, 0], a, b], 1), np.stack([q[:, 0], na, nb], 1)))
        out[not odd] += [(np.stack([a, p[:, 1], p[:, 2]], 1), np.stack([na, q[:, 1], q[:, 2]], 1)), (np.stack([a, p[:, 2], b], 1), np.stack([na, q[:, 2], nb], 1))]
    return [tuple(np.concatenate(c) for c in zip(*out[side])) for side in (True, False)]
