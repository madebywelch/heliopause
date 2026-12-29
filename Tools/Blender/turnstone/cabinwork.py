"""Joinery of the rooms: lining in panels, floors in plates, ribs with flanges, treads in pans, upholstery. All of it stands on
the sheets and boxes of within.py. A sheet runs on behind every joint, so a joint is a groove with a dark floor and never a hole."""
import facts as F
from shell import *

S = F.SKIN


def sheet(mat):
    """Paint of what lies behind the panels. From some metres off nobody sees a joint, and the bare sheet has to do."""
    return mat if coarse() else "dark2"


def coarse(): return kit.SLACK[0] > .004


def setback():
    """How far a wall stands back, so that its panels end where the wall did and doors, seals and closets keep their clearance."""
    return 0 if coarse() else .006


def cells(patch, splits):
    """Cut along the joints of one direction after the other, one side at a time. That keeps every corner square."""
    if not splits: yield patch; return
    (k, at), *rest = splits; w = max(.005, 1.7 * kit.SLACK[0]); e = [-99.0, *sorted(at), 99.0]
    for a, b in zip(e, e[1:]):
        q = patch.copy(); q.cut(lambda *p: p[k] - a - w); q.cut(lambda *p: b - w - p[k])
        if q.F: yield from cells(q, rest)


def panels(patch, splits, mat, name, proud=.006, room=1, keep=(), sink=.002):
    """Panels in front of a sheet, under its name, because export.py thins the skins it knows by name. room is -1 where the normals of the sheet look out of the room. splits: axis and places of the joints."""
    if coarse(): return
    p = patch.copy(); p.N = p.N * room
    for fn in keep: p.cut(fn)
    for q in cells(p, splits):
        q.P = q.P + q.N * proud; q.emit(mat, "Hull", name); q.rim(proud + sink, mat, "Hull", name + " edge")


def lining(patch, splits, mat, name, keep=()):
    """A curved lining, its normals out of the room. The panels lie where the drawing has the lining, because the game mounts controls
    there, and the sheet stands back. Behind the middle of a panel nothing can be seen, so there the sheet is left out."""
    if coarse(): patch.emit(mat, "Hull", name, True); return
    panels(patch, splits, mat, name, 0, room=-1, keep=keep, sink=.008); q = patch.copy()
    q.cut(lambda *p: hi(*[.07 - np.abs(p[k] - j) for k, at in splits for j in at], *[.07 - fn(*p) for fn in keep])); q.P += q.N * setback(); q.emit("dark2", "Hull", name, True)


def clear_of(opening, shape, d):
    """Keeps a panel d away from an opening, measured along the lining. Where the lining lies nearly flat, d in height would lay bare a wide strip of sheet."""
    def fn(X, Y, Z):
        e = 1e-3; gx, gz = (shape.inside(X + a, Y, Z + b, S) - shape.inside(X - a, Y, Z - b, S) for a, b in ((e, 0), (0, e)))
        return -opening(X, Y, Z) - d * np.maximum(np.abs(gx) / np.maximum(np.hypot(gx, gz), 1e-9), .14)
    return fn


def back_of(patch, axis, at):
    """The other face of a flat wall."""
    q = patch.copy(); q.P[:, "xyz".index(axis)] = at; q.N = -q.N; return q


def rib(p, shape, y, keep, w=.074, h=.014, mat="dark2"):
    """A frame of the hull that shows in the room: a foot flange on the lining and a narrower cap on it, round the section at y."""
    zc, a, up, dn, nu, nd = shape.row(y); x, z = section(a - S, up - S, dn - S, nu, nd, 176 if kit.SLACK[0] < .001 else 100); P = np.stack([x, z + zc], 1); ok = keep(P[:, 0], P[:, 1])
    if ok.all() or not ok.any(): return
    i = int(np.argmin(ok)); P, ok = np.roll(P, -i, 0), np.roll(ok, -i); T = np.roll(P, -1, 0) - np.roll(P, 1, 0); T /= np.linalg.norm(T, axis=1, keepdims=True); N = np.stack([-T[:, 1], T[:, 0]], 1)
    if (N * (P - (0, zc))).sum() > 0: N = -N
    form = ((-w / 2, -.004), (w / 2, -.004), (w / 2, h * .55), (w * .27, h * .62), (w * .22, h), (-w * .22, h), (-w * .27, h * .62), (-w / 2, h * .55))
    if kit.SLACK[0] > .001: form = ((-w / 2, -.004), (w / 2, -.004), (w * .25, h), (-w * .25, h))
    ends = np.flatnonzero(np.diff(np.r_[False, ok, False]))
    for i, j in zip(ends[::2], ends[1::2]):
        if j - i > 3: p.loft([[V((q[0] + n[0] * d, y + e, q[1] + n[1] * d)) for e, d in form] for q, n in zip(P[i:j], N[i:j])], mat)


def cushion(p, o, R, w, d, h, mat="hide", r=.030, n=5):
    """An upholstered pad on o, w along x of R, d along y, h along z. Its sides roll over into the face, as foam under a cover does."""
    r = min(r, w * .45, d * .45); m, n = (4, n) if kit.SLACK[0] < .001 else (2, 2)
    def ring(inset, z):
        a, b, c = w / 2 - inset, d / 2 - inset, max(r - inset * .5, .004); c = min(c, a - .001, b - .001)      # a corner wider than the pad would fold it over
        return [V(o) + R @ V((sx * (a - c) + c * cos(t), sy * (b - c) + c * sin(t), z)) for sx, sy, t0 in ((1, 1, 0), (-1, 1, pi / 2), (-1, -1, pi), (1, -1, 1.5 * pi)) for t in (t0 + k * pi / 2 / m for k in range(m + 1))]
    e = min(.022, h * .5); p.loft(([ring(.004, 0), ring(0, .006)] if m > 2 else [ring(0, 0)]) + [ring(e * (1 - cos(k * pi / 2 / n)), h - e + e * sin(k * pi / 2 / n)) for k in range(n + 1)] + [ring(min(w, d) * .30, h + .003)], mat)


def nosing(p, x0, x1, y, z, ahead=1):
    """Front of a tread: a cast nose, rounded where the boot meets it, with two grip ridges. y is its front, the tread runs ahead."""
    poly = [(0, -.034), (0, -.004), (.002, .001), (.007, .004), (.016, .004), (.0175, .0015), (.0225, .0015), (.024, .004), (.033, .004), (.0345, .0015), (.0395, .0015), (.041, .004), (.050, .004), (.052, -.002), (.012, -.002), (.012, -.034)]
    p.prism([(y + ahead * a, z + b) for a, b in poly], "x", x0, x1, "orange2")


def tread(p, x0, x1, y0, y1, z):
    """Under the wood a folded pan with a lip at its back, and an angle at each end that carries it on the stringer."""
    a, b = y0 + .014, y1 - .004
    p.span(x0 + .001, x1 - .001, a, b, z - .052, z - .038, "dark2"); p.span(x0 + .001, x1 - .001, b - .006, b + .006, z - .088, z - .044, "dark2")
    for x, s in ((x0, 1), (x1, -1)): p.span(x - s * .002, x + s * .010, a + .03, b - .03, z - .105, z - .046, "bright")


def fronts(p, axis, at, n, spans, z0, z1, mat="teal2", t=.014):
    """Doors of a cupboard: one slab each, with a shadow gap all round. at is the face of the carcass, n the way it looks."""
    for a, b in spans:
        d = sorted((at - n * .002, at + n * t))
        p.span(*(d if axis == "x" else (a, b)), *((a, b) if axis == "x" else d), z0, z1, mat)


def field(p, c, s, m, w, z0, z1, d, mat):
    """A pressed field on a door leaf: a flat border and a raised middle. c and s place and size a box as the leaf does."""
    z, h = (z0 + z1) / 2, z1 - z0; p.box(c(m, d + .0005, z), s(w, .005, h), "dark2"); p.box(c(m, d + .002, z), s(w - .012, .012, h - .012), mat)


def edging(p, c, s, u0, u1, z0, z1, d):
    """Steel channel that wraps the two long edges of a leaf, where hands and the seal wear it."""
    for u, n in ((u0, 1), (u1, -1)): p.box(c(u + n * .011, d + .0015, (z0 + z1) / 2), s(.026, .007, z1 - z0 - .02), "dark2")


def shrunk(poly, d):
    """A convex outline with every side moved in by d."""
    n = len(poly); mid = np.mean(poly, 0); lines = []
    for i in range(n):
        a, b = np.array(poly[i], float), np.array(poly[(i + 1) % n], float); m = np.array((a[1] - b[1], b[0] - a[0])) / np.hypot(*(b - a)); m = m if m @ (mid - a) > 0 else -m; lines.append((m, m @ a + d))
    return [tuple(np.linalg.solve(np.stack([lines[i - 1][0], lines[i][0]]), (lines[i - 1][1], lines[i][1]))) for i in range(n)]


def dash_side(b, f, poly, s, x0, x1):
    """One half of the dash. The side the pilot sees is a panel over a plinth, flush with where the carcass would end, because the window at the feet lies between the halves."""
    if coarse(): b.prism(poly, "x", s * x0, s * x1, "teal2"); return
    b.prism(poly, "x", s * (x0 + .012), s * x1, "teal2"); f.prism(shrunk(poly, .003), "x", s * (x0 + .008), s * (x0 + .014), "dark2"); foot = min(z for _, z in poly)
    f.prism(shrunk([(y, max(z, foot + .070)) for y, z in poly], .009), "x", s * x0, s * (x0 + .010), "teal2")


def inlay(p, quad, inset, r, t, mat):
    """A mat let into a top, or a pad glued on it: round corners, soft edge."""
    a, u, v = quad[0], quad[1] - quad[0], quad[3] - quad[0]; w, h = u.length / 2, v.length / 2; m = a + (u + v) / 2; u.normalize(); v.normalize(); n = u.cross(v); n = n if n.z > 0 else -n; e = min(.005, t * .5); m_ = 4 if kit.SLACK[0] < .001 else 2
    def ring(g, z):
        q, c, k = w - inset - g, h - inset - g, r - g
        return [m + u * (sx * (q - k) + k * cos(o)) + v * (sy * (c - k) + k * sin(o)) + n * z for sx, sy, o0 in ((1, 1, 0), (-1, 1, pi / 2), (-1, -1, pi), (1, -1, 1.5 * pi)) for o in (o0 + i * pi / 2 / m_ for i in range(m_ + 1))]
    p.loft([ring(0, -.002), ring(0, t - e), *([ring(e * .35, t - e * .35)] if m_ > 2 else []), ring(e, t)], mat)


def drape(p, x0, x1, y0, y1, z, h, mat, fold=.004, round_=5, n=26):
    """Cloth or a pillow on something flat: it falls off at its edges and lies in shallow folds."""
    fall = lambda t: max(0, 1 - abs(2 * t - 1) ** round_) ** .5; m, n = (14, n) if kit.SLACK[0] < .001 else (8, n // 2); loops = []
    for j in range(n + 1):
        k = .5 - .5 * cos(pi * j / n); y = y0 + (y1 - y0) * k; ring = [V((x1, y, z)), V((x0, y, z))]
        for i in range(m + 1):
            t = .5 - .5 * cos(pi * i / m); x = x0 + (x1 - x0) * t; q = fall(t) * fall(k); ring.append(V((x, y, z + .004 + q * (h - .004 + fold * (sin(9 * y + 4 * x) + .7 * sin(17 * x - 6 * y) - 1.2)))))
        loops.append(ring)
    p.loft(loops, mat)


def bunk(b, f, x0, x1, y0, y1, z):
    """Mattress, blanket with the sheet turned down over it, pillow, and a board that keeps the sleeper in when she banks."""
    q = Bit("Loft linen", 0); m = (x0 + x1) / 2
    cushion(q, (m + .008, (y0 + y1) / 2, z), Matrix.Identity(3), x1 - x0 - .016, y1 - y0, .130, "gaugeface", .05)
    drape(q, x0 + .018, x1 - .004, y0 + .015, 6.10, z + .118, .066, "blanket", .005, 9)
    drape(q, x0 + .017, x1 - .003, 5.94, 6.12, z + .119, .070, "gaugeface", .003, 9, 10)
    drape(q, m - .28, m + .28, 6.18, 6.55, z + .120, .118, "cream", .003, 3, 14)
    f.prism([(y0 - .015, z), (y1 + .015, z), (y1 + .015, z + .150), (y1 - .30, z + .150), (y1 - .40, z + .085), (y0 + .40, z + .085), (y0 + .30, z + .150), (y0 - .015, z + .150)], "x", x0 + .001, x0 + .017, "wood")
    fronts(f, "x", x0, -1, [(y0, (y0 + y1) / 2 - .004), ((y0 + y1) / 2 + .004, y1)], z - .080, z - .012, t=.010)
