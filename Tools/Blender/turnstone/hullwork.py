"""How the outside is put together: plate seams, lap straps, gussets, tank tie-downs and leg fittings."""
import facts as F
from shell import *


def close():
    """Whether the level is one somebody sees from a few steps away. Farther off a small bolt is a dot, and hundreds of them cost more than the plate they hold."""
    return kit.SLACK[0] < .004


# ------------------------------------------------------------------------------------------------ plates
def strake(loft, k):
    """Height above a seam that runs along the ship. It keeps its share k of the section, so it closes in with the hull at both ends. Below 0 it runs in the belly half."""
    o = np.argsort(loft.R[:, 0]); y, zc, _, up, dn = loft.R[o, :5].T; z = zc + k * (up if k > 0 else dn)
    return lambda X, Y, Z: np.asarray(Z) - np.interp(Y, y, z)


def strakes(patch, loft, seams):
    """Splits a ring of plate along its seams, with the same gap as the joints between the rings."""
    w = max(.006, 1.7 * kit.SLACK[0])
    if kit.SLACK[0] > .01: yield patch; return
    fns = [strake(loft, k) for k in sorted(seams)]
    for a, b in zip([None, *fns], [*fns, None]):
        q = patch.copy()
        if a: q.cut(lambda *p: a(*p) - w)
        if b: q.cut(lambda *p: -b(*p) - w)
        if q.F: yield q


def on_strake(loft, seams):
    """Picks the borders that lie along a seam."""
    w = max(.006, 1.7 * kit.SLACK[0]); fns = [strake(loft, k) for k in seams]
    return lambda p, r: any(abs(abs(float(fn(*p))) - w) < 5e-4 and abs(abs(float(fn(*r))) - w) < 5e-4 for fn in fns)


def lap(loft, joints, seams, keep, mat, wide=.075, high=.007):
    """The lap of one ring of plate over the next: a strap along the aft side of each joint, sunk into the skin at its edges. The seams run through it to the joint."""
    if not close(): return
    for y in joints:
        m = loft.surf(-high); m.cut(lambda X, Y, Z: wide / 2 - np.abs(np.asarray(Y) - (y - .012 - wide / 2))); m.cut(keep)
        for q in strakes(m, loft, seams): q.emit(mat, "Hull", "Lap strap"); q.rim(high + .003, mat, "Hull", "Lap strap edge")


def flap_hinges(on_hull, on_flap, bolts, x, s, y0, y1, z):
    """Three hinges carry the lid of a hose locker. Their pin is the line it turns about. The outer lugs sit on the hull above the frame, the middle one on the lid."""
    for y in (y0 + .22, (y0 + y1) / 2, y1 - .22):
        for e in (1, -1):
            on_hull.prism([(x + s * a, z + b) for a, b in ((-.006, .118), (.008, .118), (.044, .024), (.046, -.008), (.036, -.013), (.022, -.008), (.014, .006), (-.006, .070))], "y", y + e * .026, y + e * .058, "dark2")
            on_hull.cyl((x + s * .028, y + e * .0245, z), (x + s * .028, y + e * .030, z), .0085, "bright", 14)      # shoulder of the pin, a millimetre short of the lid's lug
            bolts(on_hull, [(x + s * .028, y + e * .057, z)], Y * e, .012)
        on_flap.prism([(x + s * a, z + b) for a, b in ((.024, .006), (.034, .006), (.044, .002), (.044, -.014), (.010, -.120), (-.008, -.120), (-.008, -.030), (.014, -.014))], "y", y - .023, y + .023, "dark2")


def finer(patch):
    """Every face in four, on the same surface. A groove through a coarse skin has corners you can count."""
    P, N, F, halves = list(patch.P), list(patch.N), [], {}
    def half(a, b):
        k = min(a, b), max(a, b)
        if k not in halves: halves[k] = len(P); P.append((patch.P[a] + patch.P[b]) / 2); n = patch.N[a] + patch.N[b]; N.append(n / np.linalg.norm(n))
        return halves[k]
    for f in patch.F:
        i = list(f); c = len(P); P.append(patch.P[i].mean(0)); n = patch.N[i].sum(0); N.append(n / np.linalg.norm(n))
        F += [(f[k], half(f[k], f[(k + 1) % len(f)]), c, half(f[k - 1], f[k])) for k in range(len(f))]
    return Patch(np.array(P), np.array(N), F)


def dish(patch, s, slope, deep=.007, wide=.012):
    """Presses the part where s is positive into the plate, with a sloped edge. It stays one skin, or slim.py would thin border and floor apart."""
    flat, floor = patch.copy(), patch.copy(); flat.cut(lambda *p: -s(*p)); floor.cut(s); ramp = floor.copy()
    floor.cut(lambda *p: s(*p) - wide); ramp.cut(lambda *p: wide - s(*p))
    down = np.clip(s(*ramp.P.T) / wide, 0, 1)[:, None]; g = np.stack(slope(*ramp.P.T), 1)
    ramp.P = ramp.P - ramp.N * deep * down; floor.P = floor.P - floor.N * deep; ramp.N = ramp.N + g * deep / wide; ramp.N /= np.linalg.norm(ramp.N, axis=1, keepdims=True)
    parts = flat, ramp, floor; first = np.cumsum([0] + [len(q.P) for q in parts]); return Patch(np.concatenate([q.P for q in parts]), np.concatenate([q.N for q in parts]), [[i + k for i in f] for q, k in zip(parts, first) for f in q.F])


def door_plates(skin, door, bolts):
    """The crew door: a welded frame with flush screws, and three plates let into it. The upper and the lower one are pressed.
    Nothing stands proud but the screws, because the folded stair lies close in front of it."""
    if kit.SLACK[0] > .01: skin.emit("door", "Crew door", "Door skin"); return
    skin = finer(finer(skin)) if close() else finer(skin); old = {i for e in skin.border() for i in e}; old = {tuple(p) for p in skin.P[sorted(old)].round(6)}; w = max(.005, 1.7 * kit.SLACK[0]); high, low = 2.872, 1.868
    # The head of the door lies nearly flat, so there the border is measured along the skin
    def inner(q): return lambda *p: door(*p) - .078 * np.sqrt(np.clip(1 - q.N[:, 2] ** 2, .02, 1))
    joint = lambda p, r: tuple(p.round(6)) not in old and tuple(r.round(6)) not in old                 # the borders of the leaf have their own rim
    def off(q): return lambda *p: (lambda a: lo(np.abs(a), hi(-a, lo(np.abs(p[2] - high), np.abs(p[2] - low)))))(inner(q)(*p))
    b = skin.copy(); b.cut(lambda *p: .024 - off(b)(*p)); b.P -= b.N * .012; b.emit("dark2", "Crew door", "Door skin")
    frame = skin.copy(); frame.cut(lambda *p: -inner(frame)(*p) - w); frame.emit("door", "Crew door", "Door skin"); frame.rim(.014, "dark2", "Crew door", "Door skin edge", joint)
    for z0, z1 in ((high, 9.0), (low, high), (0.0, low)):
        q = skin.copy(); q.cut(lambda *p: inner(q)(*p) - w); q.cut(lambda *p: p[2] - z0 - w); q.cut(lambda *p: z1 - w - p[2])
        q.rim(.014, "dark2", "Crew door", "Door skin edge", joint)
        if z0 == low: q.emit("door", "Crew door", "Door skin"); continue
        a, b_ = max(z0, 1.30) + .055, min(z1, 3.235) - .055; field = lambda X, Y, Z: rect(Y, Z, F.OUTER["y"], (a + b_) / 2, F.OUTER["hy"] - .145, (b_ - a) / 2, .05)
        e = 1e-3; slope = lambda X, Y, Z: (np.zeros_like(X), (field(X, Y + e, Z) - field(X, Y - e, Z)) / (2 * e), (field(X, Y, Z + e) - field(X, Y, Z - e)) / (2 * e))
        dish(q, field, slope).emit("door", "Crew door", "Door skin")
    if kit.SLACK[0] > .001: return
    f = Bit("Door screws", 0, 1, "Crew door"); m = skin.copy(); m.cut(lambda *p: inner(m)(*p) * .5 + (door(*p) - .014) * .5)
    for P, N, closed in m.loops():
        t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(np.vstack([P, P[:1]]), axis=0), axis=1))]; n = int(t[-1] / .19)
        if t[-1] < 3: continue
        for u in np.arange(n) * t[-1] / n:
            i = min(int(np.searchsorted(t, u)), len(P) - 1); at, d = V(P[i]), V(N[i]); f.cyl(at - d * .003, at + d * .0018, .0085, "bright", 14)


# ------------------------------------------------------------------------------------------------ lattice
def gussets(p, f, corners, levels, faces, reach, out, thick, mat):
    """Node plates. Each laps the post and the rung on the outer side and carries the end of the diagonal. They stay inside the outline of the posts."""
    mid = sum((V((*c, 0)) for c in corners), V((0, 0, 0))) / len(corners)
    for a, b in faces:
        A, B = V((*corners[a], 0)), V((*corners[b], 0)); n = (B - A).normalized().cross(Z); n = n if n.dot((A + B) / 2 - mid) > 0 else -n
        for c, d in ((A, (B - A).normalized()), (B, (A - B).normalized())):
            for i, z in enumerate(levels):
                lo_, hi_ = (0 if i == 0 else 1), (0 if i == len(levels) - 1 else 1); e = .034
                outline = [(.02, -max(e, reach * lo_)), (.075, -max(e, reach * lo_)), (reach, -e), (reach, e), (.075, max(e, reach * hi_)), (.02, max(e, reach * hi_))]
                p.loft([[c + d * u + Z * (z + v) + n * h for u, v in outline] for h in (out, out + thick)], mat)
                if close(): f.extend((c + d * u + Z * (z + v) + n * (out + thick - .001), n) for u, v in ((reach - .030, 0), (.080, .6 * reach * (hi_ or -1))))


# ------------------------------------------------------------------------------------------------ tanks
def tank_saddle(b, f, bolts, x, y, z, r):
    """One cradle for both tanks: a web cut to their round, a flange along its foot, a pad under each end and the two lugs that draw the strap tight."""
    a0 = np.radians(-32); outer, inner = np.linspace(a0, -np.pi / 2, 9), np.linspace(-np.pi / 2, -np.pi - a0, 9); k = r + .012; c = [(x + k * cos(a), z + k * sin(a)) for a in (*outer, *inner[1:])]
    b.prism([(-1.98, 2.80), (1.98, 2.80), (1.98, 3.26), *c, *[(-u, v) for u, v in c[::-1]], (-1.98, 3.26)], "y", y - .055, y + .055, "dark2")
    for s in (1, -1):
        b.box((s * 1.84, y, 2.89), (.36, .34, .05), "dark2"); b.box((s * 1.965, y, 3.06), (.05, .22, .42), "dark2")
        for e in (1, -1):
            b.slab([(s * 1.50, y + e * .050, 2.90), (s * 1.93, y + e * .050, 2.90), (s * 1.93, y + e * .050, 3.20)], .06 * e, "dark2") if close() else None
            if close(): bolts(f, [(s * v, y + e * .125, 2.914) for v in (1.73, 1.95)], Z, .020)
        u = V((s * cos(a0), 0, sin(a0))); at = V((s * x, y, z)) + u * (r + .055); w = V((-u.z, 0, u.x)); f.beam(at - w * .11, at + w * .11, .11, .055, "dark2", u); f.cyl(at - w * .15 + u * .012, at + w * .15 + u * .012, .016, "bright", 10)


def lid_ribs(p, c, r, z):
    """Pressed stiffeners on the head of a pipe drum, from its hub to the fall of the edge."""
    top = lambda q: z + .12 - .02 * (q - .02) / (r - .12); p.lathe(c, Z, [(.02, top(.02) - .02), (.115, top(.115) - .006), (.105, top(.115) + .016), (.02, top(.02) + .018)], "orange2", 32)
    for i in range(8):
        a = i * tau / 8 + tau / 16; u, w = V((cos(a), sin(a), 0)), V((-sin(a), cos(a), 0))
        p.loft([[c + u * q + w * s + Z * (top(q) + h) for q, s, h in ((.09, v, -.004), (r - .105, v, -.004), (r - .125, v * .6, g), (.10, v * .6, g))] for v, g in ((-.022, .014), (.022, .014))], "orange2")


# ------------------------------------------------------------------------------------------------ mast
def ring_frame(loft, y, f, bolts):
    """A frame round the hull that hands the load of the mast to the keel: a foot on the skin and a capped web on it. It ends under the
    plates of the deck and beside the belly doors, which slide past it."""
    if kit.SLACK[0] > .07: return
    keep = lambda X, Y, Z: hi(np.minimum(np.abs(X) - 1.98, Z - 2.6), np.minimum(np.abs(X) - .98, 2.0 - Z), np.minimum(Z - 1.6, 3.0 - Z))
    for wide, high in ((.36, .020), (.21, .070))[kit.SLACK[0] > .03:]:                                              # from afar only the web shows
        m = loft.surf(-high); m.cut(lambda X, Y, Z: wide / 2 - np.abs(np.asarray(Y) - y)); m.cut(keep); m.emit("dark2", "Hull", "Ring frame"); m.rim(high + .004, "dark2", "Hull", "Ring frame edge")
    if close():
        for s in (1, -1):
            for e in (1, -1): bolts(f, [(s * (loft.half(y + e * .145, z) + .019), y + e * .145, z) for z in np.linspace(1.62, 2.98, 9)], X * s, .017)


def cheek(b, f, n, bolts, s, y, z):
    """One of the two cheeks: an open plate frame with a flange round its edge, ribs across both legs and a split bearing at its head."""
    outer = [(2.06, 3.50), (2.06, 3.72), (y + .27, z - .05), (y + .24, z + .12), (y + .10, z + .26), (y - .10, z + .26), (y - .24, z + .12), (y - .28, z - .05), (.06, 3.72), (.06, 3.50)]
    inner = [(.54, 3.50), (.60, 3.72), (1.29, 5.04), (1.47, 5.04), (1.62, 3.72), (1.64, 3.50)]
    b.prism(outer + inner, "x", s * 1.375, s * 1.425, "teal2"); at = lambda p: V((s * 1.40, *p))
    for ring in (outer, inner) if kit.SLACK[0] < .03 else ():
        for p, q in zip(ring, ring[1:]):
            d = (at(q) - at(p)).normalized(); b.beam(at(p) - d * .008, at(q) + d * .008, .13, .034, "teal2", d.cross(X))
    # A rib across each leg, where the plate would buckle first
    for v in (4.15, 4.65):
        k = (v - 3.72) / (z - .05 - 3.72); a0, a1 = .06 + (y - .28 - .06) * k, .60 + (1.29 - .60) * (v - 3.72) / 1.32; c0, c1 = 1.62 - .15 * (v - 3.72) / 1.32, 2.06 + (y + .27 - 2.06) * k
        for p, q in ((a0, a1), (c0, c1)): b.box((s * 1.40, (p + q) / 2, v), (.12, q - p, .028), "teal2")
    o = V((s * 1.40, y, z)); f.lathe(o, X * s, [(.133, -.085), (.235, -.085), (.235, .080), (.21, .095), (.133, .095)], "cast", 48, True); f.lathe(o + X * s * .088, X * s, [(.02, 0), (.150, 0), (.150, .030), (.11, .048), (.02, .048)], "dark2", 40)
    bolts(n, [o + X * s * .093 + V((0, .188 * cos(a * tau / 8 + pi / 8), .188 * sin(a * tau / 8 + pi / 8))) for a in range(8)], X * s, .018)
    for e in (1, -1): f.box(o + Y * e * .245, (.12, .055, .15), "cast"); bolts(n, [o + V((v, e * .245, .075)) for v in (-.03, .03)], Z, .018)          # the ears that clamp the two halves


def mast_ram(b, r, bolts, base, eye, d, P):
    """Drawn with the mast upright, the rod all the way out. The barrel is hollow, and the rod keeps a hand's breadth of guide in it."""
    side = X.cross(d); b.cyl(base - X * .10, base + X * .10, .128, "cast", 36); b.lathe(base, d, [(.02, .06), (.100, .06), (.100, .155), (.150, .205), (.150, .23), (.02, .23)], "cast", 40)
    b.ring(base, d, .108, P["r"], .225, P["barrel"] - .15, "dark2", 40); b.ring(base, d, P["rod"] + .002, P["gland"], P["barrel"] - .17, P["barrel"], "orange2", 40)
    for q in (.70, 1.30): b.ring(base, d, P["r"] - .004, P["r"] + .016, q - .03, q + .03, "dark2", 40)
    bolts(b, [base + d * P["barrel"] + (X * cos(a * tau / 8) + side * sin(a * tau / 8)) * .140 for a in range(8)], d, .015)
    # Oil goes in at the foot to push and at the gland to pull
    for q in (.30, P["barrel"] - .23): b.cyl(base + d * q - side * .14, base + d * q - side * .182, .026, "bright", 14)
    b.tube([base + d * .30 - side * .178, base + d * .42 - side * .174, base + d * (P["barrel"] - .35) - side * .174, base + d * (P["barrel"] - .23) - side * .178], .011, "bright", 10, 0)
    l = (eye - base).length; r.cyl(eye - X * .10, eye + X * .10, .128, "cast", 36); r.lathe(eye, -d, [(.02, .06), (.10, .06), (.125, .14), (.125, .20), (.02, .20)], "cast", 40); r.lathe(eye, -d, [(.02, .19), (P["rod"], .19), (P["rod"], P["length"]), (.02, P["length"])], "chrome", 40)


def rack(p, x, y, z0, z1, pitch=.055):
    """Teeth of a rail that the drive climbs."""
    if kit.SLACK[0] > .01: return
    for i in range(int((z1 - z0) / pitch)): p.box((x, y, z0 + (i + .5) * pitch), (.05, .026, pitch * .52), "bright")


# ------------------------------------------------------------------------------------------------ legs
def leg_barrel(c, f, bolts, at, d, s, kb, r):
    """Guide keys that keep the foot from turning, the flange where the barrel is bolted together, the collar the knee braces hold, and the gland nut."""
    for e in (1, -1): c.beam(at(.11) + Y * e * (r + .004), at(kb - .02) + Y * e * (r + .004), .080, .034, "dark2", Y)
    split = [(r + .026, -.004), (r + .020, 0), (r + .026, .004)] if kit.SLACK[0] < .001 else []
    c.lathe(at(.10), d, [(r - .004, -.030), (r + .026, -.030), *split, (r + .026, .030), (r - .004, .030)], "dark2", 48, True)
    c.lathe(at(kb - F.BRACE["up"]), d, [(r - .004, -.075), (r + .016, -.075), (r + .030, -.055), (r + .030, .055), (r + .016, .075), (r - .004, .075)], "dark2", 48, True)
    out = X * s - d * d.dot(X * s); out.normalize(); u, w = out, d.cross(out)
    if close(): bolts(f, [at(.10) + d * .029 + (u * cos(a) + w * sin(a)) * (r + .012) for a in (i * tau / 10 + tau / 20 for i in range(10))], d, .013)
    # Gland nut with its spanner slots at the lower end
    for i in range(6):
        a = i * tau / 6; e = u * cos(a) + w * sin(a); f.beam(at(kb + .012) + e * (r + .016), at(kb + .076) + e * (r + .016), .060, .022, "cast", e)


def leg_brace(b, g, f, bolts, skin, n, root, end, face):
    """A knee brace from a frame of the hull to the collar of the barrel. A pin at each end, so it carries push and pull and never bends."""
    r = F.BRACE["r"]
    if kit.SLACK[0] > .03: b.beam(skin - n * .05, end, 1.8 * r, 1.8 * r, "dark2"); return
    e = (end - root).normalized(); m = root.lerp(end, .58); out = F.BRACE["out"]
    b.cyl(root + e * .10, m, r, "dark2", 28); b.cyl(m - e * .03, end - e * .10, r * .74, "chrome", 28)
    b.lathe(m, e, [(r * .72, -.07), (r + .012, -.07), (r + .020, -.055), (r + .020, .045), (r + .004, .07), (r * .72, .07)], "orange2", 28, True)
    # Two lugs stand square on what carries them, on the pad or on the collar, and hold the eye between them
    for p, k, up in ((root, 1, n), (end, -1, face)):
        w = up.cross(e).normalized(); t = w.cross(up)
        b.cyl(p - w * .032, p + w * .032, .070, "cast", 24); b.beam(p, p + e * k * .125, .095, .060, "cast", w)
        for q in (1, -1): b.slab([p + up * h + t * c for c, h in ((-.125, -out - .02), (.125, -out - .02), (.125, -out + .035), (.066, .012), (.044, .050), (0, .066), (-.044, .050), (-.066, .012), (-.125, -out + .035))], .024 * q, "dark2", .037 * q)
        g.cyl(p - w * .072, p + w * .072, .030, "bright", 16)
    # The pad that spreads the load over the plate, bolted through to the frame
    u = (Y - n * Y.dot(n)).normalized(); v = n.cross(u); at = lambda a, c, h: skin + u * a + v * c + n * h
    b.loft([[at(a * k, c * k, h) for a, c in ((-.17, -.09), (-.13, -.13), (.13, -.13), (.17, -.09), (.17, .09), (.13, .13), (-.13, .13), (-.17, .09))] for h, k in ((-.035, 1), (.018, 1), (.026, .95))], "dark2")
    if close(): bolts(f, [at(a, c, .025) for a in (-.125, .125) for c in (-.085, .085)], n, .017)


def spar_strap(c, f, bolts, section, stations, x):
    """A strap round the spar where a bulkhead stands inside it."""
    at = lambda u, g: (lambda q: section(u, q[0], q[1] + g, q[2] + g))([np.interp(u, [r[0] for r in stations], [r[k] for r in stations]) for k in (1, 2, 3)])
    c.loft([at(x + e, g) for e, g in ((-.048, -.003), (-.040, .012), (.040, .012), (.048, -.003))], "dark2"); P = at(x, .0115)
    for i, j, n in ((2, 3, Y), (6, 7, -Y)): bolts(f, [P[i].lerp(P[j], v) for v in (.18, .82)], n, .016)


def spar_cover(f, small, bolts, section, stations, a, b):
    """The cover plate on the fore and the aft side, between two bulkheads, with a shadow gap round it."""
    A, B = (section(u, *[np.interp(u, [r[0] for r in stations], [r[k] for r in stations]) for k in (1, 2, 3)]) for u in (a, b))
    for i, j, n in ((2, 3, Y), (6, 7, -Y)):
        at = lambda u, v: A[i].lerp(A[j], v).lerp(B[i].lerp(B[j], v), u); wide, high = (at(1, .5) - at(0, .5)).length, (at(.5, 1) - at(.5, 0)).length
        def plate(gap, t, deep, mat):
            u, v = gap / wide, .12 + gap / high; q = [at(u, v), at(1 - u, v), at(1 - u, 1 - v), at(u, 1 - v)]; q = q if normal(q).dot(n) > 0 else q[::-1]; f.slab(q, t + deep, mat, -deep); return q
        plate(0, .003, .004, "dark2"); q = plate(.012, .012, .002, "teal2"); m = sum(q, V((0, 0, 0))) / 4
        if close(): bolts(small, [c + normal(q) * .0115 + (m - c).normalized() * .040 for c in q], normal(q), .012)


def foot_toes(p, f, bolts, o):
    """Each rib of the shoe ends in a toe that spreads its load over the plate. It follows the fall of the plate."""
    R = F.LEG["pad"]; top = lambda r: .25 - .08 * (r - .46) / (R - .53)
    for i in range(8):
        a = i * tau / 8 + pi / 8; u, w = V((cos(a), sin(a), 0)), V((-sin(a), cos(a), 0)); at = lambda r, s, h: o + u * r + w * s + Z * (top(r) + h)
        p.loft([[at(r, s * v, h) for r, s in ((.62, .040), (.70, .085), (R - .095, .085), (R - .095, -.085), (.70, -.085), (.62, -.040))] for h, v in (((-.006, 1), (.012, 1), (.016, .93)) if kit.SLACK[0] < .001 else ((-.006, 1), (.016, .96)))], "dark2")
        if close(): bolts(f, [at(R - .165, s * .054, .015) for s in (1, -1)], (u * .136 + Z).normalized(), .018)


# ------------------------------------------------------------------------------------------------ engines
def fan(bolts, o, r, s):
    """Twenty blades with twist and a thin edge, a ring where they root, and bolts round the lip."""
    p = Bit("Engine fan", 0); fine = kit.SLACK[0] < .001; lens = ((-.5, 0), (-.22, .5), (.18, .42), (.5, 0), (.18, -.24), (-.22, -.30)) if fine else ((-.5, 0), (0, .5), (.5, 0), (0, -.27))
    for i in range(20):
        a = i * tau / 20; u, w = V((cos(a), 0, sin(a))), V((-sin(a), 0, cos(a))) * s; loops = []
        for q, c, t, thick in ((.11, .115, 26, .018), (r * .27, .125, 36, .016), (r * .40, .142, 47, .013), (r * .51, .152, 55, .010), (r * .606, .156, 60, .008))[::1 if fine else 2 if close() else 4]:
            t = radians(t); e, n = w * sin(t) + Y * cos(t), w * cos(t) - Y * sin(t); loops.append([o + u * q - Y * .325 + e * c * x + n * thick * y for x, y in lens])
        p.loft(loops, "bright")
    p.ring(o - Y * .42, Y, .15, .206, .026, .062, "dark2", 48)
    if close(): bolts(p, [o + Y * .0605 + (X * cos(i * tau / 20) + Z * sin(i * tau / 20)) * r * .655 for i in range(20)], Y, .010)


def bell_channels(g, o_, R):
    """Cooling channels brazed on the outside of the bell, from the throat to the mouth."""
    n = 36 if kit.SLACK[0] < .001 else 16 if kit.SLACK[0] < .004 else 0
    for i in range(n):
        a = i * tau / n; u = V((cos(a), 0, sin(a)))
        for (h0, r0), (h1, r1) in (((.43, R * .822), (.72, R * .952)), ((.72, R * .952), (.90, R * .991))):
            g.beam(o_ + u * r0 - Y * h0, o_ + u * r1 - Y * h1, .030, .018, "bell", u)
    # The ring at the mouth, where the coolant turns back
    g.lathe(o_, -Y, [(R * .985, .872), (R + .018, .880), (R + .028, .895), (R + .028, .917), (R + .018, .930), (R * .992, .934)], "bell", 72, True)

