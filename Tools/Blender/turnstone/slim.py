"""Takes the drawing at one level of detail and makes it light: strips instead of the whole black backing, two paints where a
skin changes colour at its belt, flat parts of skins in few triangles. meshoptimizer 0.25 does the reducing, see README.md."""
import ctypes
import os
from math import cos, radians
import bpy
import numpy as np
from mathutils.kdtree import KDTree
import facts as F
import kit, shell

BELT = dict(hull=(2.12, "belly"), house=(2.74, "hull"), pod=(F.POD["z"] - .34 * F.POD["r"], "hull"))
if "MESHOPT" not in os.environ: raise SystemExit("Set MESHOPT to the meshoptimizer library, see README.md")
mo = ctypes.CDLL(os.environ["MESHOPT"]).meshopt_simplifyWithAttributes
mo.restype = ctypes.c_size_t
mo.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_float, ctypes.c_uint, ctypes.c_void_p]
LOCK, ABSOLUTE, PRUNE, PERMISSIVE = 1, 4, 8, 32

_emit = shell.Patch.emit


def emit(s, mat, body, name="Skin", back=False):
    """A skin with a belt becomes two, cut along the line."""
    if mat not in BELT or name in ("Flap skin", "Service hatch"): return _emit(s, "belly" if mat == "hull" else mat, body, name, back)
    z, low = BELT[mat]; q = s.copy(); q.cut(lambda X, Y, Z: z - Z); _emit(q, low, body, name, back); q = s.copy(); q.cut(lambda X, Y, Z: Z - z); _emit(q, mat, body, name, back)


shell.Patch.emit = emit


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


def backing(P, N, edges, reach=.045):
    """The black sheet behind the skin only shows through its joints, so only strips along them stay."""
    tree = KDTree(len(edges)); [tree.insert(p, i) for i, p in enumerate(edges.tolist())]; tree.balance(); near = np.array([tree.find(p)[2] < reach for p in P.reshape(-1, 3).tolist()]).reshape(-1, 3).any(1); return P[near], N[near]


def border(P):
    """Points along the open edges of a skin."""
    V, T = welded(P); e = np.sort(np.concatenate([T[:, (0, 1)], T[:, (1, 2)], T[:, (2, 0)]]), 1); k, n = np.unique(e, axis=0, return_counts=True); return V[np.unique(k[n == 1])]
