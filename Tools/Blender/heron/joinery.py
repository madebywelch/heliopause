"""How the walls, deck and doors of the rooms are built: panels with a joint between them, rings round sunk fields, frames of the hull.
rooms.py says where. A face keeps the plane it had, because the game mounts its controls there, and what lies behind a joint stands back.

Not called cabinwork: the Dray's cockpit.py imports a module of that name, and this folder comes first in the path."""
from fitout import *
from kit import wind
from outside import CABK, FRONT, WALL
from shape import grow, section, spline

GAP, DEEP = .004, .009                          # half a joint, and how far behind the face its dark floor lies
LINING = spline(grow(CABK, -WALL), 600)[::-1]
LEAF = spline(grow(CABK, -.07), 600)[::-1]      # inner face of the outside door


def grid(us, vs): return [(a, b, c, d) for a, b in zip(us, us[1:]) for c, d in zip(vs, vs[1:])]


def panels(at, rects, mat, screws=True):
    """Panels whose faces lie in the plane of the frame. Each keeps half a joint away from the lines given."""
    for a, b, c, d in rects:
        a, b, c, d = a + GAP, b - GAP, c + GAP, d - GAP
        with at.k.on(tier=2, r=.003): at.box(a, b, c, d, -DEEP - .001, 0, mat)
        if screws and min(b - a, d - c) > .12: at.bolts([(x, y) for x in (a + .022, b - .022) for y in (c + .022, d - .022)], 0, .0045, "csteel")


def ring(at, a1, a2, b1, b2, hole, c1, c2, mat, tier=1, r=.003):
    """A frame in one piece, without a line across its corners. hole is the opening as (a1, a2, b1, b2)."""
    o, i = ([(p, s), (q, s), (q, t), (p, t)] for p, q, s, t in ((a1, a2, b1, b2), hole))
    with at.k.on(tier=tier, r=r): at.k.loft([[at(*p, c) for p in e] for e, c in ((o, c1), (o, c2), (i, c2), (i, c1))], mat, closed=True)


def pressed(at, a1, a2, b1, b2, mat, w=.050, deep=.006, back=.014, field=None):
    """The front of a cupboard: a rail all round a sunk field."""
    with at.k.on(tier=2, r=.002): at.box(a1 + .002, a2 - .002, b1 + .002, b2 - .002, -back, -deep, field or mat)
    ring(at, a1, a2, b1, b2, (a1 + w, a2 - w, b1 + w, b2 - w), -back - .001, 0, mat)


def portal(k, x0, x1, y0, y1, z, top, w, mat):
    """The frame of a doorway, one casting from the floor on one side to the floor on the other."""
    path = ((y0 - w, y0, z, z), (y0 - w, y0, top + w, top), (y1 + w, y1, top + w, top), (y1 + w, y1, z, z))
    with k.on(tier=2, r=.006): k.loft([[(x0, a, c), (x0, b, d), (x1, b, d), (x1, a, c)] for a, b, c, d in path], mat)


def half(rows, y, z):
    zc, w, up, dn, nu, nd = (np.interp(y, rows[:, 0], rows[:, i]) for i in range(1, 7)); h = z - zc
    return w * max(0.0, 1 - min(1, abs(h) / (up if h > 0 else dn)) ** (nu if h > 0 else nd)) ** (1 / (nu if h > 0 else nd))


def curved(k, rows, s, ya, yb, z0, z1, mat, h=.012, n=(6, 26), sink=.004):
    """A panel that follows the hull. It runs from ya to yb, which may depend on the height, and stands h out of the lining."""
    if not k.seen(2): return
    if k.lod: n = (3, 12)
    e = min(.004, h / 2); us = [0, None, *np.linspace(0, 1, n[0] + 1)[1:-1], None, 1]; zs = [z0, z0 + e, *np.linspace(z0, z1, n[1] + 1)[1:-1], z1 - e, z1]
    P, N = np.zeros((len(us), len(zs), 3)), np.zeros((len(us), len(zs), 3)); d = 2e-3
    for j, z in enumerate(zs):
        a, b = ya(z), yb(z)
        for i, u in enumerate(us):
            y = a + e if i == 1 else b - e if i == len(us) - 2 else a + (b - a) * u
            m = V((1, -(half(rows, y + d, z) - half(rows, y - d, z)) / 2 / d, -(half(rows, y, z + d) - half(rows, y, z - d)) / 2 / d)).normalized()
            edge = i in (0, len(us) - 1) or j in (0, len(zs) - 1); m = V((-s * m.x, -m.y, -m.z))
            P[i, j] = V((s * half(rows, y, z), y, z)) + m * (h - e if edge else h); N[i, j] = m
    tri, nor = [], []
    def quad(p, q):
        for t in ((0, 1, 2), (0, 2, 3)): tri.extend(p[i] for i in t); nor.extend(q[i] for i in t)
    for i in range(len(us) - 1):
        for j in range(len(zs) - 1): c = ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)); quad([P[q] for q in c], [N[q] for q in c])
    way = lambda v: np.array(v, float) / max(1e-9, np.linalg.norm(v))
    I, J = len(us) - 1, len(zs) - 1
    for line, out in (([(0, j) for j in range(J + 1)], lambda q: P[0, q[1]] - P[1, q[1]]), ([(I, j) for j in range(J + 1)], lambda q: P[I, q[1]] - P[I - 1, q[1]]),
                      ([(i, 0) for i in range(I + 1)], lambda q: P[q[0], 0] - P[q[0], 1]), ([(i, J) for i in range(I + 1)], lambda q: P[q[0], J] - P[q[0], J - 1])):
        for a, b in zip(line, line[1:]): quad([P[a], P[b], P[b] - N[b] * (h - e + sink), P[a] - N[a] * (h - e + sink)], [way(out(a)), way(out(b)), way(out(b)), way(out(a))])
    with k.on(tier=2): k.raw(*wind(np.array(tri), np.array(nor)), mat)


def brow(z):
    """Where the lining ends at the frame of the front pane."""
    (y0, z0), (y1, z1) = FRONT[:2]; return min(11.24, y0 + (z - z0) * (y1 - y0) / (z1 - z0) - .090)


def hoop(k, y, z0, z1, mat, w=.074, h=.016):
    """A frame of the hull as it shows in a room: a foot flange on the lining, a cap on it, and a beam under the ceiling."""
    zc, a, up, dn, nu, nd = (np.interp(y, LINING[:, 0], LINING[:, i]) for i in range(1, 7)); x, q = section(a, up, dn, nu, nd, 220 if not k.lod else 90); q = q + zc
    keep = (x > 0) & (q > z0) & (q < z1); o = np.argsort(q[keep]); X_ = [half(LINING, y, z0), *x[keep][o], half(LINING, y, z1)]; Z_ = [z0, *q[keep][o], z1]
    form = ((-w / 2, -.004), (w / 2, -.004), (w / 2, h * .5), (w * .28, h * .56), (w * .22, h), (-w * .22, h), (-w * .28, h * .56), (-w / 2, h * .5))
    if k.lod: form = ((-w / 2, -.004), (w / 2, -.004), (w * .3, h), (-w * .3, h))
    for s in (-1, 1):
        loops = []
        for i in range(len(X_)):
            t = V((X_[min(i + 1, len(X_) - 1)] - X_[max(i - 1, 0)], 0, Z_[min(i + 1, len(X_) - 1)] - Z_[max(i - 1, 0)])).normalized(); m = V((-t.z, 0, t.x))
            loops.append([V((s * (X_[i] + m.x * d), y + e, Z_[i] + m.z * d)) for e, d in form])
        with k.on(tier=2, r=0): k.loft(loops, mat)
    with k.on(tier=2, r=.004): k.span(-X_[-1] - .01, X_[-1] + .01, y - w / 2, y + w / 2, z1 - h * .75, z1 + .015, mat); k.span(-X_[-1], X_[-1], y - w * .22, y + w * .22, z1 - h * 1.5, z1, mat)
