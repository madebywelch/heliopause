"""How the walls, deck and doors of the rooms are built: panels with a joint between them, rings round sunk fields, frames of the hull.
rooms.py says where. A face keeps the plane it had, because the game mounts its controls there, and what lies behind a joint stands back.

Not called cabinwork: the Dray's cockpit.py imports a module of that name, and this folder comes first in the path."""
from functools import lru_cache
from fitout import *
from kit import wind
from outside import CABK, FRONT, NEST, PORT_Z, WALL
from shape import grow, rounded, section, spline
from size import BUNK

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


def meet(y, x):
    """The height at which the lining, leaning in, comes in front of a flat wall that stands x from the middle."""
    a, b = 3.6, 4.8
    for _ in range(30): m = (a + b) / 2; a, b = (m, b) if half(LINING, y, m) > x else (a, m)
    return a


def capstrip(k, s, x, y0, y1, mat, w=.027, h=.008):
    """The strip over the line where a flat wall runs out under the lining. One leg lies on the wall and takes the screws, the other follows the lining."""
    n = (24, 12, 8, 4)[k.lod]; loops = []; bolts = []
    def at(y, d, e):
        """d along the strip's section, down the wall or up the lining, and e out of it into the room."""
        z = meet(y, x); g = (meet(y + .01, x) - meet(y - .01, x)) / .02; z += d * hypot(1, g)
        if d < 0: return V((s * (x - e), y, z))
        t = (half(LINING, y, z + 1e-3) - half(LINING, y, z - 1e-3)) / 2e-3; m = V((-1, 0, t)).normalized() if d else V((-1, 0, t / 2)).normalized()
        return V((s * (half(LINING, y, z) + m.x * e), y, z + m.z * e))
    form = ((-w, -.012), (-w, h - .003), (.003 - w, h), (0, h), (w - .003, h), (w, h - .003), (w, -.006), (0, -.012)) if k.lod < 2 else ((-w, -.012), (-w, h), (0, h), (w, h), (w, -.006), (0, -.012))
    for y in np.linspace(y0, y1, n + 1): loops.append([at(y, *q) for q in form])
    with k.on(tier=2, r=0): k.loft(loops, mat)
    for y in np.linspace(y0 + .03, y1 - .03, max(2, round((y1 - y0) / .3) + 1)): bolts.append(at(y, -w / 2, h))
    k.bolts(bolts, V((-s, 0, 0)), .0045, "csteel")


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


# ---------------------------------------------------------------- the bunk, a vault that narrows and sinks towards the cab
# A place on its lining is (y, u): along the ship, and round the section from the floor to starboard (0) over the roof to the floor to port (1).
VAULT = spline(NEST, 600)[::-1]


@lru_cache(None)
def arc(y):
    """The section at y as (u, x, z, length), from 2 cm under the floor on one side to the same on the other."""
    zc, w, up, dn, nu, nd = (np.interp(y, VAULT[:, 0], VAULT[:, i]) for i in range(1, 7)); t0 = np.arcsin(min(1, ((zc - BUNK["z"] + .02) / dn) ** (nd / 2)))
    t = np.linspace(-t0, np.pi + t0, 2401); c, q = np.cos(t), np.sin(t); n = np.where(q > 0, nu, nd)
    x, z = w * np.sign(c) * np.abs(c) ** (2 / n), zc + np.where(q > 0, up, dn) * np.sign(q) * np.abs(q) ** (2 / n)
    l = np.r_[0, np.cumsum(np.hypot(np.diff(x), np.diff(z)))]; return l / l[-1], x, z, l[-1]


def spot(y, u): a, x, z, _ = arc(round(float(y), 5)); return np.array((np.interp(u, a, x), y, np.interp(u, a, z)))
def level(y, z): a, _, h, _ = arc(round(float(y), 5)); return float(np.interp(z, h[:1201], a[:1201]))          # u of a height on the starboard side


def lean(y, u):
    """The way into the room."""
    a, b = spot(y + 2e-3, u) - spot(y - 2e-3, u), spot(y, min(1, u + 1e-3)) - spot(y, max(0, u - 1e-3)); n = np.cross(a, b); n /= np.linalg.norm(n)
    return n if n @ (np.array((0, y, 5.7)) - spot(y, u)) > 0 else -n


def steps(k, y, a, b):
    """Places between a and b on the section, closer together where it bends."""
    u = np.linspace(a, b, 160); P = np.array([spot(y, q) for q in u])[:, [0, 2]]; d = np.diff(P, axis=0); g = np.unwrap(np.arctan2(d[:, 1], d[:, 0]))
    w = np.linalg.norm(d, axis=1) / .30 + np.abs(np.diff(g, prepend=g[0])) / .11; c = np.r_[0, np.cumsum(w)]; return np.interp(np.linspace(0, c[-1], max(2, int(np.ceil(c[-1] / (1, 2, 3, 3)[k.lod]))) + 1), c, u)


def sheet(k, Q, mat, h, edge=.003, sink=.004, ring=False):
    """A plate h over the lining with its edge folded down to it. Q is a grid of places, its second row and column being the fold. A ring closes in the second direction."""
    I, J = len(Q), len(Q[0]); rim = lambda i, j: i in (0, I - 1) or not ring and j in (0, J - 1)
    N = np.array([[lean(*q) for q in r] for r in Q]); P = np.array([[spot(*q) for q in r] for r in Q]) + N * np.array([[h - edge if rim(i, j) else h for j in range(J)] for i in range(I)])[..., None]; tri, nor = [], []
    def quad(p, n):
        for t in ((0, 1, 2), (0, 2, 3)): tri.extend(p[i] for i in t); nor.extend(n[i] for i in t)
    for i in range(I - 1):
        for j in range(J if ring else J - 1): c = [(i, j), (i + 1, j), (i + 1, (j + 1) % J), (i, (j + 1) % J)]; quad([P[q] for q in c], [N[q] for q in c])
    def fold(a, b, inner):
        o = P[a] - P[inner]; o /= max(1e-9, np.linalg.norm(o)); quad([P[a], P[b], P[b] - N[b] * (h - edge + sink), P[a] - N[a] * (h - edge + sink)], [o] * 4)
    for j in range(J if ring else J - 1):
        for i, n in ((0, 1), (I - 1, I - 2)): fold((i, j), (i, (j + 1) % J), (n, j))
    if not ring:
        for i in range(I - 1):
            for j, n in ((0, 1), (J - 1, J - 2)): fold((i, j), (i + 1, j), (i, n))
    with k.on(tier=2): k.raw(*wind(np.array(tri), np.array(nor)), mat)


def lining(k, y0, y1, a, b, mat, h=.012, gap=GAP, screws=True):
    """A panel of the vault between two frames. a and b say for each y where it begins and ends."""
    if not k.seen(2): return
    y0, y1 = y0 + gap, y1 - gap; e = .003; m = (y0 + y1) / 2; t = (steps(k, m, a(m), b(m)) - a(m)) / (b(m) - a(m)); L = arc(round(m, 5))[3] * (b(m) - a(m)); g, f = gap / L, (gap + e) / L; t = [g, f, *t[1:-1], 1 - f, 1 - g]
    ys = [y0, y0 + e, *np.linspace(y0, y1, (4, 2, 1, 1)[k.lod] + 1)[1:-1], y1 - e, y1]; at = lambda y, q: (y, a(y) + (b(y) - a(y)) * q); sheet(k, [[at(y, q) for q in t] for y in ys], mat, h, e)
    if screws:
        for y in (y0 + .026, y1 - .026):
            for q in (.026 / L + g, 1 - .026 / L - g): u = at(y, q); k.bolts([spot(*u) + lean(*u) * h], lean(*u), .0045, "csteel")


def bow(k, y, mat, h=.020):
    """A frame of the hull all round the vault: its foot lies under the edges of the panels on both sides, between them stands the web with its cap."""
    form = ((-.050, -.004), (.050, -.004), (.050, .004), (.029, .005), (.024, h), (-.024, h), (-.029, .005), (-.050, .004)); a = level(y, BUNK["z"] - .012); loops = []
    for u in steps(k, y, a, 1 - a): loops.append([V(spot(y + e, u) + lean(y + e, u) * d) for e, d in form])                 # each edge on the lining where it is, for the roof falls 2 cm under one foot
    with k.on(tier=2, r=0): k.loft(loops, mat)


def window(k, s, y0, y1, a, b, mat):
    """The panel round a round window, and the frame that is screwed over its inner edge. The sleeve of the window stands 2 mm out of that frame."""
    if not k.seen(2): return
    c = 6.95; m = level(c, PORT_Z); L = arc(c)[3]; side = lambda y, u: (y, u if s > 0 else 1 - u)
    def oval(w, h, r):
        P = rounded([(c + p, PORT_Z + q) for p, q in ((-w, -h), (w, -h), (w, h), (-w, h))], r, 14); P = np.array([(x0 + (x1 - x0) * f, z0 + (z1 - z0) * f) for (x0, z0), (x1, z1) in zip(P, P[1:] + P[:1]) for f in (0, .25, .5, .75)])
        d = np.array([(y - c, (level(y, z) - m) * L) for y, z in P]); g, l = np.arctan2(d[:, 1], d[:, 0]), np.hypot(d[:, 0], d[:, 1]); o = np.argsort(g); return lambda w_: np.interp(w_, g[o], l[o], period=2 * pi)
    y0, y1, d0, d1 = y0 + GAP - c, y1 - GAP - c, (a - m) * L + GAP, (b - m) * L - GAP
    ways = np.unique(np.round(np.r_[np.linspace(-pi, pi, (72, 36, 20, 20)[k.lod], endpoint=False), [atan2(q, p) for p in (y0, y1) for q in (d0, d1)]], 6))
    box_ = lambda w_: min((y1 if cos(w_) > 0 else y0) / cos(w_) if abs(cos(w_)) > 1e-9 else 9, (d1 if sin(w_) > 0 else d0) / sin(w_) if abs(sin(w_)) > 1e-9 else 9)
    place = lambda r, w_: side(c + r * cos(w_), m + r * sin(w_) / L)
    def between(lo, hi, n, h, paint):
        F = [0, None, *np.linspace(0, 1, n + 1)[1:-1], -1, 1]; rows = [[place(l + .003 if f is None else o - .003 if f == -1 else l + (o - l) * f, w_) for w_ in ways for l, o in ((float(lo(w_)), float(hi(w_))),)] for f in F]; sheet(k, rows, paint, h, .003, ring=True)
    out = oval(.300, .240, .235); between(oval(.290, .230, .225), box_, (5, 3, 2, 2)[k.lod], .012, mat); between(oval(.244, .184, .179), out, 1, .020, "trim"); mid = oval(.274, .214, .209)
    for i in range(12): w_ = 2 * pi * (i + .5) / 12; q = place(float(mid(w_)), w_); k.bolts([spot(*q) + lean(*q) * .020], lean(*q), .0055, "csteel")
