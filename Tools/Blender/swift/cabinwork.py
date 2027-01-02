"""Joiner's work of the rooms: skins split into plates with real joints, ribs with a foot, and the edges a hand or a boot meets.
A plate keeps its place. Only the joint goes back from it, so nothing one bumps into or reads from moves."""
from math import atan2
from shell import *
from hullwork import bolt, sheet

FLOOR = 1.00                                                          # as in ship.py
HALF, FOLD, SEAT = .007, .003, .009                                   # half a joint at the face, its folded edge, how far back its floor lies


def close(): return kit.SLACK[0] < .004


def outer(hull, skin, fn):
    """An opening is drawn on the hull. Ask it for a point of the lining."""
    def at(X, Y, Z, *a):
        zc, w, up, dn, _, _ = hull.row(Y); h = np.where(Z >= zc, up, dn)
        return fn(X * w / np.maximum(w - skin, .01), Y, zc + (Z - zc) * h / np.maximum(h - skin, .01), *a)
    return at


def grain(fn, p, n):
    """Along the skin, across the joint."""
    d = 1e-3; g = np.array([(float(fn(*[np.array([v]) for v in p + e])[0]) - float(fn(*[np.array([v]) for v in p - e])[0])) for e in np.eye(3) * d]); g -= n * (g @ n)
    return g / max(1e-9, np.linalg.norm(g))


def folds(piece, sides_, side, mat):
    """The return of a plate: a folded edge that catches the light, then down past the floor of the joint."""
    P, N, edges, lean = piece.P, piece.N, [], {}
    for a, b in piece.border():
        m = (P[a] + P[b]) / 2
        for k, (fn, s) in enumerate(sides_):
            if max(abs(float(fn(*[np.array([v]) for v in q])[0]) * s - HALF) for q in (P[a], P[b], m)) < .003:
                edges.append((a, b))
                for v in (a, b): lean.setdefault(v, {}).setdefault(k, -s * grain(fn, P[v], N[v]))
                break
    if not edges: return
    at, Q = {}, []
    for v, t in lean.items():
        d, n = sum(t.values()), -side * N[v]; at[v] = len(Q); Q += [P[v], P[v] + d * FOLD + n * FOLD, P[v] + d * FOLD + n * (SEAT + .002)]
    F = []
    for a, b in edges:
        look = sum(lean[a].values()) + side * N[a]
        for j in (0, 1):
            f = (at[a] + j, at[b] + j, at[b] + j + 1, at[a] + j + 1); w = np.cross(Q[f[1]] - Q[f[0]], Q[f[3]] - Q[f[0]]); F.append(f if w @ look > 0 else f[::-1])
    me = bpy.data.meshes.new("Fold"); me.from_pydata([tuple(q) for q in Q], [], F); me.materials.append(kit.MAT[mat]); me.shade_flat(); put(me, "Fold", "Hull")


def plates(skin, frames, joints, mat, name, side=1, paint=None, ends=()):
    """Split a skin along lines, each the zero of a distance in metres: first the frames round its openings, which stay whole,
    then the field between them. side is 1 where the normals look into the room. paint may give a plate another finish.
    ends are lines where the plates stop short of another skin, which runs on into the joint and closes its far side."""
    if not close() or not frames + joints: skin.emit(mat, "Hull", name, side < 0); return
    fine = kit.SLACK[0] < .001                                        # from two metres off a joint is a dark line, its folded edge is under a pixel
    points = lambda p: p.P[np.unique([i for f in p.F for i in f])]; field = skin.copy(); [field.cut(lambda *a, fn=fn: fn(*a) - HALF) for fn in ends]; parts = [(field, [(fn, 1) for fn in ends], False)]
    for fn in frames + joints:
        out = []
        for p, s, whole in parts:
            d = fn(*points(p).T)
            if whole or d.min() > -HALF or d.max() < HALF: out.append((p, s, whole)); continue
            for k in (1, -1):
                q = p.copy(); q.cut(lambda *a, k=k: k * fn(*a) - HALF)
                if q.F: out.append((q, s + [(fn, k)], fn in frames and k > 0))
        parts = out
    for p, s, whole in parts:
        m = paint and paint(points(p), whole) or mat; p.emit(mat if name == "Lining" else m, "Hull", name, side < 0); fine and folds(p, s, side, m)
    seat = skin.copy(); seat.cut(lambda *a: hi(*[.034 - np.abs(fn(*a)) for fn in [*frames, *joints, *ends]])); seat.P -= side * seat.N * (SEAT if fine else .005); seat.emit("black", "Hull", "Rib", side < 0)


def bulkhead(axis, a, b, u, v, keep, before, after, hole=None, ends=()):
    """A wall of plates on both faces, and a door frame that is a casting of its own."""
    p = plane(axis, b, u, v, .025 if kit.SLACK[0] < .001 else .05); p.cut(keep); q = p.copy(); q.P[:, "xyz".index(axis)] = a; q.N = -q.N
    p.rim(b - a, "dark2", "Hull", "Bulkhead edge")
    for face, cuts, stops in ((q, before, ()), (p, after, ends)): plates(face, [lambda *c: hole(*c) + .050] if hole and cuts else [], cuts, "panel", "Bulkhead", 1, lambda c, whole: whole and "leaf", stops)


def rib(skin, half, y, keep):
    """A channel section: a foot riveted flat to the lining and two flanges with the web between them."""
    def run(y0, y1, up):
        r = skin(up); r.cut(lambda X, Y, Z: Y - y0); r.cut(lambda X, Y, Z: y1 - Y); [r.cut(k) for k in keep]
        r.emit("leaf", "Hull", "Rib", True); r.rim(-up - .002, "leaf", "Hull", "Rib edge")
    if close(): run(y - half - .026, y + half + .026, .006)
    if kit.SLACK[0] > .001: run(y - half, y + half, .020); return
    run(y - half, y - half + .016, .020); run(y + half - .016, y + half, .020); run(y - half + .015, y + half - .015, .010)


def front(b, k, face, y0, y1, z0, z1, grip):
    """A drawer front with a rail all round a sunk field, and a slot behind a rolled pull that takes the fingers."""
    if close() and kit.SLACK[0] > .001: b.bevel = 0
    b.span(face - .022, face - .008, y0, y1, z0, z1, "cab"); c = (y0 + y1) / 2
    if not close(): b.span(face - .010, face, y0, y1, z0, z1, "cab")
    else:
        for a, e, f, g in ((y0, y1, z0, z0 + .030), (y0, y0 + .030, z0 + .028, z1 - .062), (y1 - .030, y1, z0 + .028, z1 - .062), (y0, c - grip / 2 - .006, z1 - .064, z1), (c + grip / 2 + .006, y1, z1 - .064, z1), (c - grip / 2 - .008, c + grip / 2 + .008, z1 - .016, z1)): b.span(face - .010, face, a, e, f, g, "cab")
        k.span(face - .010, face - .006, c - grip / 2 - .004, c + grip / 2 + .004, z1 - .062, z1 - .014, "black")
    k.prism([(c_, z1 + d) for c_, d in ((face - .009, -.018), (face + .003, -.018), (face + .007, -.022), (face + .007, -.032), (face + .003, -.036), (face + .001, -.034), (face + .001, -.026), (face - .009, -.026))], "y", c - grip / 2, c + grip / 2, "bright") if close() else k.box((face + .002, c, z1 - .022), (.010, grip, .008), "bright")


def leaf(b, outline, axis, at, thick):
    """A sliding leaf: a stiff frame round the rim that bears on the seal, and two boards sunk between it."""
    h = thick / 2; ring = outline(0)
    if kit.SLACK[0] > .01: b.prism(ring, axis, at - h, at + h, "ply"); return          # SwiftMid keeps the frame: it is a hand wide and seen through the windscreen
    b.prism(outline(.004), axis, at - h + .006, at + h - .006, "black"); inner = outline(.085); mid = 1.878
    place = lambda p, d: V((p[0], d, p[1])) if axis == "y" else V((d, p[0], p[1]))
    b.loft([[place(p, at + d) for p in o] for o, d in ((ring, -h), (ring, h), (inner, h), (inner, -h))], "leaf", closed=True)
    field = outline(.093); c = sum(p[0] for p in field) / len(field)
    low = [p for p in field if p[1] < mid]; top = [p for p in field if p[1] > mid]; w = max(p[0] for p in field) - c
    for o in ([*low, (c + w, mid - .004), (c - w, mid - .004)], [*top, (c - w, mid + .004), (c + w, mid + .004)]):
        o = sorted(o, key=lambda p, m=sum(q[1] for q in o) / len(o): atan2(p[1] - m, p[0] - c))
        for s in (1, -1): b.prism(o, axis, *sorted((at + s * (h - .007), at + s * (h - .002))), "ply")


def glazed(b, glass, outline, axis, at, thick):
    """A sliding leaf round one tall pane: the frame that bears on the seal, a smooth surround set into it, a rubber bead and reeded glass.
    glass is a part of its own without a bevel, or the edge of every reed would be rounded off."""
    h = thick / 2; ring = outline(0); place = lambda p, d: V((p[0], d, p[1])) if axis == "y" else V((d, p[0], p[1]))
    if kit.SLACK[0] > .01: b.prism(ring, axis, at - h, at + h, "ply"); return
    def band(a, e, d, mat): b.loft([[place(p, at + t) for p in o] for o, t in ((a, -d), (a, d), (e, d), (e, -d))], mat, closed=True)
    edge = outline(.160); x0, x1 = min(p[0] for p in edge), max(p[0] for p in edge); z0, z1 = min(p[1] for p in edge), max(p[1] for p in edge)
    def pane(d, r=.085):                                              # corners in the order of the jamb, so that a band between the two does not twist
        return [(x + i * (d - r) + r * cos(t), z + j * (d - r) + r * sin(t)) for k, (x, z, i, j) in enumerate(((x1, z1, 1, 1), (x0, z1, -1, 1), (x0, z0, -1, -1), (x1, z0, 1, -1)))
                for t in np.linspace(k * pi / 2, (k + 1) * pi / 2, 13 if k < 2 else 7)]
    band(outline(.004), pane(.004), h - .006, "black"); band(ring, outline(.078), h, "leaf"); band(outline(.084), pane(.010), h - .002, "panel"); band(pane(.012), pane(-.002), h - .0045, "rubber")
    # Reeds 28 mm wide and 4 mm deep on both faces, each a lens with a sharp valley beside it
    lo_, hi_, r = x0 - .004, x1 + .004, .089; n = round((hi_ - lo_) / .028); m = 8 if kit.SLACK[0] < .001 else 6; wide = (hi_ - lo_) / n
    pts, faces = [], []
    for k in range(n * m + 1):
        u = lo_ + k * wide / m; c = max(0, r - min(u - lo_, hi_ - u)); cut = r - (max(0, r * r - c * c)) ** .5; d = .0045 + .004 * (1 - (2 * (k % m) / m - 1) ** 2)
        pts += [place(q, at + t) for q, t in (((u, z0 - .004 + cut), -d), ((u, z1 + .004 - cut), -d), ((u, z1 + .004 - cut), d), ((u, z0 - .004 + cut), d))]
        if k: o = 4 * k; faces += [(o - 4 + j, o - 4 + (j + 1) % 4, o + (j + 1) % 4, o + j) for j in range(4)]
    glass.add(pts, [(3, 2, 1, 0), *faces, tuple(range(len(pts) - 4, len(pts)))], "reeded")


def alcove(a, wall):
    """A lit recess in a bulkhead: an oak box with one board in it, a cast frame round its mouth, and behind the wall a pressed
    cover with a foot flange. A light strip lies behind a lip under the top and under the board, a low rail keeps things in."""
    (x0, x1), (z0, z1), r, back, t = a["x"], a["z"], a["r"], a["back"], a["lining"]; face, rear = wall
    def ring(g, y):
        """The outline of the opening, g metres outside it."""
        n = 7 if close() else 4; return [V((cx + (r + g) * cos(q), y, cz + (r + g) * sin(q))) for k, (cx, cz) in enumerate(((x1 - r, z1 - r), (x0 + r, z1 - r), (x0 + r, z0 + r), (x1 - r, z0 + r))) for q in np.linspace(k * pi / 2, (k + 1) * pi / 2, n)]
    o = Bit("Alcove", .0025, 1); w = Bit("Furniture", 0)
    # The oak passes the cut edge of the wall, and its back closes it
    o.loft([ring(-.002, face - .003), ring(-.002, back), ring(-t, back), ring(-t, face - .003)], "oak", closed=True); o.loft([ring(-.004, back - .003), ring(-.004, back + .008)], "oak")
    for top, lip in ((a["shelf"], True), (z0 + t, False)):
        if lip: o.span(x0 + t - .003, x1 - t + .003, face + .012, back - .001, top - a["board"], top, "oak")
        if close(): i = 0 if lip else r - t; o.span(x0 + t + i - .003, x1 - t - i + .003, face + .012, face + .022, top - .003, top + .012, "oak")
    for under in (z1 - t, a["shelf"] - a["board"]):
        i = r - t + .006; o.span(x0 + t + i, x1 - t - i, face + .012, face + .021, under - .020, under + .003, "oak"); o.span(x0 + t + i + .010, x1 - t - i - .010, face + .025, face + .043, under - .009, under + .003, "lamp cabin")
    o.loft([ring(-.009, face + .002), ring(-.009, face - .008), ring(-.006, face - .011), ring(.017, face - .011), ring(.021, face - .007), ring(.021, face + .002)], "leaf", closed=True)
    # Over the bench of the porch
    w.loft([ring(-.005, back + .010), ring(-.005, rear - .004), ring(.014, rear - .004), ring(.014, back + .014), ring(.010, back + .021), ring(.002, back + .024)], "panel")
    if close(): w.loft([ring(.011, rear - .003), ring(.011, rear + .009), ring(.033, rear + .009), ring(.036, rear + .006), ring(.036, rear - .003)], "leaf", closed=True)


def skirting(skin, keep, walls):
    """A rubbing strip where boots meet the wall, one run round each room."""
    if not close(): return
    b = Bit("Furniture", .003, 1); r = skin(.006); [r.cut(k) for k in keep]; r.cut(lambda X, Y, Z: FLOOR + .085 - Z); r.emit("dark2", "Hull", "Rib", True); edge = r.rim(-.008, "dark2", "Hull", "Rib")
    if edge: edge.data.flip_normals()                                 # rim() winds it to look into the strip
    for axis, at, s, c, d in walls:
        a = sorted((at - s * .003, at + s * .006)); b.span(*((c, d, *a) if axis == "y" else (*a, c, d)), FLOOR - .003, FLOOR + .085, "dark2")


def lamp_case(x, y0, y1, z, half):
    """The rim of a ceiling lamp hangs lower than its glass, so nobody looks into the light from the side."""
    if not close(): return
    b = Bit("Furniture", .003, 1)
    for s in (1, -1): b.span(*sorted((x + s * (half - .024), x + s * (half + .004))), y0 - .004, y1 + .004, z - .046, z - .024, "leaf")
    for y in (y0 - .004, y1 - .022): b.span(x - half + .020, x + half - .020, y, y + .026, z - .046, z - .024, "leaf")


def helm_housing(at, left, right, half):
    """One cast body with a narrow edge that the glass of the helm lies in. at(x, y, d) is a point on it: across, up, and out of the plane
    the glass stands on. Returns how far inside the outer edge the sheet of glass ends, a millimetre under the rim."""
    b = Bit("Small things", 0); n = 5 if kit.SLACK[0] < .001 else 3 if close() else 2; edge = .010; mid = (left + right) / 2; wide = (right - left) / 2
    def ring(inset, R, d): return [at(mid + i * (wide - inset - R) + R * cos(a), j * (half - inset - R) + R * sin(a), d) for k, (i, j) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))) for a in np.linspace(k * pi / 2, (k + 1) * pi / 2, n)]
    def rim(inset, d): return ring(inset, .014 - min(inset, .008), d)
    def well(grow, d): return ring(edge - grow, .005 + grow, d)
    if not close(): b.loft([rim(0, -.044), rim(0, -.001)], "dark2"); return edge - .001          # the recess is shallower than this level may stray
    # The cast side, a rolled front edge, then down past the edge of the glass
    b.loft([rim(.012, -.044), rim(0, -.030), *[rim(.004 * (1 - cos(a)), .002 + .004 * sin(a)) for a in np.linspace(0, pi / 2, 4)], well(.001, .006), well(0, .005), well(0, .0005)], "dark2")
    # The cover behind, seen through the windscreen
    cover = lambda inset, d: [at(x, y, d) for x, y in ((right - inset, half - inset), (left + inset, half - inset), (left + inset, inset - half), (right - inset, inset - half))]
    b.loft([cover(.027, -.048), cover(.024, -.046), cover(.024, -.042)], "dark2")
    return edge - .001


def cast_arm(path, side):
    """A cast arm with a flange above and below and a pocket in each flank, which closes towards both ends.
    Each point of the path: place, half width, half depth. side says where its flanks look."""
    b = Bit("Small things", 0); side = V(side).normalized(); m = (5 if kit.SLACK[0] < .001 else 3) if close() else 1; rows = []
    at = kit.curve([V(p) for p, _, _ in path], m); size = [V((w, h, 0)) for _, w, h in path]; size = kit.curve(size, m)
    for i, (o, q) in enumerate(zip(at, size)):
        d = (at[min(i + 1, len(at) - 1)] - at[max(i - 1, 0)]).normalized(); s = (side - d * side.dot(d)).normalized(); u = s.cross(d)
        w, h = q.x, q.y; c = .004; deep = .0006 + .0075 * max(0, sin(pi * i / (len(at) - 1))); f = h * .50
        flank = [(w - c, h), (w, h - c), (w, f), (w - deep, f - deep * .5), (w - deep, -f + deep * .5), (w, -f), (w, -h + c), (w - c, -h)] if close() else [(w, h), (w, -h)]
        rows.append([o + s * x + u * y for x, y in flank + [(-x, -y) for x, y in flank]])
    b.loft(rows, "dark2")


def seat_frame(b, k, x, y, z, back, R):
    """What carries a chair: slides on the pedestal, a pan with a rolled front, and a shell with two stiffeners behind the cushions."""
    for s in (1, -1):
        b.span(x + s * .150 - .022, x + s * .150 + .022, y - .235, y + .235, z - .176, z - .150, "dark2"); k.span(x + s * .150 - .012, x + s * .150 + .012, y - .222, y + .222, z - .152, z - .134, "bright")
    b.box((x, y, z - .163), (.30, .17, .038), "dark2")
    def outline(w, h, r, d): return [back(i * (w - r) + r * cos(t), d, .34 + j * (h - r) + r * sin(t)) for n, (i, j) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))) for t in np.linspace(n * pi / 2, (n + 1) * pi / 2, 7)]
    b.loft([outline(w, h, r, d) for w, h, r, d in ((.205, .330, .050, -.080), (.232, .357, .062, -.071), (.245, .370, .070, -.056), (.245, .370, .070, -.0375))], "dark2")
    for s in (1, -1): b.box(back(s * .12, -.083, .32), (.034, .014, .56), "dark2", R)
    b.box(back(0, -.083, .05), (.30, .014, .050), "dark2", R)


def cord(b, pts, r, mat):
    """The welt sewn into a cushion, a closed run."""
    P = np.array(pts); d = np.roll(P, -1, 0) - np.roll(P, 1, 0); d /= np.linalg.norm(d, axis=1, keepdims=True); up = np.cross(P[len(P) // 4] - P[0], P[len(P) // 2] - P[0]); up /= np.linalg.norm(up); s = np.cross(d, up)
    b.loft([[V(p + e * r * cos(t) + up * r * sin(t)) for t in np.linspace(0, tau, 6, endpoint=False)] for p, e in zip(P, s)], mat, closed=True)


def welt(b, c, size, r, mat, R=None, rad=.0045):
    """Runs round a pad() of the same measures, where its soft face turns down into its sides."""
    if kit.SLACK[0] > .001: return
    h = np.array(size) / 2; r = min(r, h.min() * .98); e = r * cos(pi / 4); x, y = h[0] - r, h[1] - r; M = np.array(R if R is not None else Matrix.Identity(3))
    flat = [(i * x + e * cos(t), j * y + e * sin(t), h[2] - r + e) for n, (i, j) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))) for t in np.linspace(n * pi / 2, (n + 1) * pi / 2, 5)]
    cord(b, [M @ np.array(q) + np.array(c) for q in flat], rad, mat)


def door_lining(hull, door, window):
    """The inner face of the side door: a boot strip, a pressed field and a plate round the glass, dark joints between them."""
    if not close(): return
    b = Bit("Furniture", .003, 1, "Door"); fine = piece(hull, -.60, .60, 34, 400)
    for proud, mat, z0, z1, d in ((.0045, "black", 1.180, 1.216, .003), (.0045, "black", 1.748, 1.784, .003), (.008, "dark2", 1.05, 1.192, 0), (.009, "panel", 1.204, 1.760, 0), (.009, "panel", 1.772, 3.11, 0)):
        g = fine.surf(-.002); [g.cut(fn) for fn in (lambda X, Y, Z: where(X > .8, rect(Y, Z, 0, 2.08, .540 - d, 1.03, .12)), lambda X, Y, Z: Z - z0, lambda X, Y, Z: z1 - Z, lambda *p: -window(*p) - .030)]; g.P -= g.N * (.065 + proud); g.N = -g.N; sheet(b, g, proud, mat, .008 - d * .7)          # deep enough that no underside comes level with the skin or with the one beside it


def door_seal(skin, door):
    """What closes the joint between the lining and the frame of the side door: a rubber lip that lies over both edges of the joint,
    held by a screwed strip of sheet on the frame. Both run from the floor up, over the door and down again."""
    if not close(): return
    b = Bit("Small things", 0)
    def run(out):
        """Points along the opening, out metres outside it, with the way into the room and the way away from the door."""
        r = skin.copy(); r.cut(lambda X, Y, Z: Z - FLOOR + .010); r.cut(lambda *p: door(*p) + out); i = np.unique(r.new); P, N = r.P[i], r.N[i]
        o = np.argsort(np.arctan2(P[:, 1], P[:, 2] - 2.085)); P, N = P[o], -N[o]; t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; u = np.linspace(0, t[-1], int(t[-1] / .02) + 1)
        P, N = (np.stack([np.interp(u, t, q[:, k]) for k in range(3)], 1) for q in (P, N)); N /= np.linalg.norm(N, axis=1, keepdims=True); T = np.gradient(P, axis=0); S = np.cross(T, N); S /= np.linalg.norm(S, axis=1, keepdims=True)
        return P, N, S if S[0, 1] < 0 else -S
    def strip(out, shape, mat): b.loft([[V(p + s * x + n * y) for x, y in shape] for p, n, s in zip(*run(out))], mat)
    strip(.0455, ((-.0085, -.006), (-.0085, .0065), (-.007, .008), (.007, .008), (.0085, .0065), (.0085, -.006)), "leaf")
    strip(.0650, ((-.009, -.006), (-.009, .0015), (-.0065, .0045), (-.002, .006), (.002, .006), (.0065, .0045), (.009, .0015), (.009, -.006)), "rubber")
    if kit.SLACK[0] > .001: return
    P, N, _ = run(.0455)
    for i in np.linspace(8, len(P) - 9, 24).astype(int): bolt(b, V(P[i] + N[i] * .007), V(P[i] + N[i] * .0100), .0045)


def edging(b, x, y0, y1, z0, z1, out=.006):
    """A bumper let into the edge of a board that faces +X."""
    if not close(): return
    c = out * .5; b.prism([(x - .004, z0), (x + out - c, z0), (x + out, z0 + c), (x + out, z1 - c), (x + out - c, z1), (x - .004, z1)], "y", y0, y1, "dark2")


def framed(b, face, s, u0, u1, z0, z1, at, wide=.045, deep=.008, mullions=(), mat="cab"):
    """A raised rail round the sunk fields of a front. at(d, u, z) is a point, d out of the face; s how far it is let in."""
    if not close(): return
    b = Bit("Furniture", .003, 1, b.ride)
    def bar(a, c, e, f): p, q = at(face - s, a, e), at(face + deep, c, f); b.span(p[0], q[0], p[1], q[1], p[2], q[2], mat)
    bar(u0, u1, z0, z0 + wide); bar(u0, u1, z1 - wide, z1)
    for m in (u0 + wide / 2, *mullions, u1 - wide / 2): bar(m - wide / 2, m + wide / 2, z0 + wide - .004, z1 - wide + .004)


def housing(k, disc, drum, s, x, y, z, r, floor):
    """The cover of an engine is bolted together: a flange round its cheek, two lift-off plates inside it, and straps over the drum."""
    if not close(): return
    b = Bit("Engine housing", .003, 1); C = lambda R: lambda X, Y, Z: circ(Y, Z, y, z, R)
    for proud, *cuts in ((.009, C(r - .012), lambda *p: -C(r - .088)(*p)), (.006, C(r - .102), lambda X, Y, Z: Z - floor - .10, lambda X, Y, Z: Y - y - .006), (.006, C(r - .102), lambda X, Y, Z: Z - floor - .10, lambda X, Y, Z: y - .006 - Y)):
        g = disc.copy(); [g.cut(fn) for fn in cuts]; g.P += g.N * proud; sheet(b, g, proud, "housing")
    for at in (x + .070, x + .190): g = drum.copy(); g.cut(lambda X, Y, Z: .022 - np.abs(np.abs(X) - at)); g.P += g.N * .008; sheet(b, g, .008, "housing")
    for t in np.radians(np.arange(12, 170, 13)): o = V((s * x, y + (r - .050) * cos(t), z + (r - .050) * sin(t))); bolt(k, o - X * s * .006, o - X * s * .0125, .0085)
