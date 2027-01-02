"""Shipbuilder's work on her outside: raised plate edges along the joints that livery.py paints, doublers and screws round the openings,
the pressings of the door and its rail, the treads and arms of the steps, the fittings of the legs. ship.py says where, this draws it."""
from shell import *


def sheet(b, g, proud, mat, sunk=.003):
    """A plate that lies on the skin. g is the patch of its upper face, `proud` over the skin; its underside sinks into it."""
    if not g.F: return
    used = np.unique([i for f in g.F for i in f]); r = np.full(len(g.P), -1); n = len(used); r[used] = np.arange(n)
    F = [tuple(int(r[i]) for i in f) for f in g.F]; P = g.P[used]; Q = P - g.N[used] * (proud + sunk); a, c, d = P[list(F[0][:3])]
    if np.cross(c - a, d - a) @ g.N[used][F[0][0]] < 0: F = [f[::-1] for f in F]
    rim = [(i, k) for f in F for i, k in zip(f, f[1:] + f[:1])]; inner = {*rim}
    under = [tuple(i + n for i in f[::-1]) for f in F] if kit.SLACK[0] < .001 else []          # it lies in the skin, only the closest level pays for it
    b.add([*P, *Q], F + under + [(k, i, i + n, k + n) for i, k in rim if (k, i) not in inner], mat)


def bolt(b, a, c, r):
    """A hexagon head, a in the metal, c on top. From two metres off nobody sees its sides, so only the face is left."""
    if kit.SLACK[0] < .001: b.cyl(a, c, r, "bright", 6); return
    c = V(c); u, w = kit.frame(c - V(a)); b.add([c + (u * cos(t) + w * sin(t)) * r for t in np.arange(6) * tau / 6], [range(6)], "bright")


def along(hull, a, y):
    """The skin at an angle from the top: a point, the way out and the way up along the skin."""
    u = np.array((sin(a), 0, cos(a))); lo_, hi_ = .2, 3.0
    for _ in range(40): m = (lo_ + hi_) / 2; q = (0, y, 1.75) + u * m; lo_, hi_ = (m, hi_) if hull.inside(*[np.array([v]) for v in q])[0] > 0 else (lo_, m)
    q = np.array((0, y, 1.75)) + u * lo_; n = np.array([float((hull.inside(*[np.array([v]) for v in q - e]) - hull.inside(*[np.array([v]) for v in q + e]))[0]) for e in np.eye(3) * 1e-3]); n /= np.linalg.norm(n)
    t = np.cross(n, (0, 1, 0)) * (1 if a > 0 else -1); return q, n, t / np.linalg.norm(t)


def stations(n):
    """How often a pressing is measured along its way at this level."""
    return max(8, int(n * (1 if kit.SLACK[0] < .001 else .7 if kit.SLACK[0] < .003 else .6 if kit.SLACK[0] < .01 else .42)))


def strake(b, hull, a, y0, y1, profile, run=.10):
    """A pressed rail that runs along her and dies into the skin at both ends. The profile is (up along the skin, out of it)."""
    out = []
    for y in np.r_[y0, y0 + run * .4, np.linspace(y0 + run, y1 - run, stations(34)), y1 - run * .4, y1]:
        p, n, t = along(hull, a, y); k = min(1, min(y - y0, y1 - y) / run); k *= 2 - k; out.append([V(p + t * s + n * ((h + .014) * k - .014 if h > 0 else h)) for s, h in profile])
    b.loft(out, "hull")


def frame_path(seat, crown, count):
    """Side stations by height, then shoulder and roof by angle from the horizontal."""
    for z, aft, fore in seat:
        yield z, None, aft, fore
    for angle in np.linspace(.36, pi / 2, count):
        # Narrow the aft frame between the escape pane and reactor cover.
        t = np.clip((angle - .86) / .36, 0, 1)
        aft, fore = [u + (v - u) * t for u, v in zip(seat[-1][1:], crown)]
        yield None, angle, aft, fore


def frame_point(hull, station, fraction, height):
    """Fit each edge separately to the taper of the stern."""
    z, angle, aft, fore = station
    y = aft + (fore - aft) * fraction
    if angle is None:
        return V((hull.half(y, z, -height), y, z))
    zc, w, up, _, n, _ = hull.row(y)
    r = (cos(angle) ** n + sin(angle) ** n) ** (-1 / n)
    return V(((w + height) * r * cos(angle), y, zc + (up + height) * r * sin(angle)))


def frame_profile(depth, sunk):
    """Half of it from the edge to the middle of the cap: foot flange, web, rolled shoulder, then the cap, pressed in by `sunk` between its two rims."""
    if kit.SLACK[0] >= .03: half = [(0, -.018), (.10, depth)]
    elif kit.SLACK[0] >= .013: half = [(0, -.018), (.10, depth), (.25, depth), (.29, depth - sunk)]
    else: half = [(0, -.018), (0, .025), (.09, .025), (.09, depth - .018), (.16, depth), (.25, depth), (.28, depth - sunk)]
    return half + [(1 - f, h) for f, h in reversed(half)]


def engine_frame(hull, seat, crown, depth):
    """Boxed seat and continuous pressed cap. The returns bury in the shell on both sides. The cap is stiffened by a pressed channel,
    spliced where two lengths meet, and its foot is screwed down along both edges."""
    b = Bit("Pressings", .004, 1)
    path = list(frame_path(seat, crown, stations(36)))
    middle = np.array([frame_point(hull, q, .5, depth) for q in path]); run = np.r_[0, np.cumsum(np.linalg.norm(np.diff(middle, axis=0), axis=1))]
    # Flat where the leg web and the engine arm run into the foot
    loops = [[frame_point(hull, q, f, h) for f, h in frame_profile(depth, .018 * min(1, max(0, d - .10) / .16))] for q, d in zip(path, run)]
    b.loft(loops + [[V((-p.x, p.y, p.z)) for p in row] for row in reversed(loops[:-1])], "hull")
    if kit.SLACK[0] > .01: return
    def at(d, f, h):
        rail = np.array([frame_point(hull, q, f, h) for q in path]); return V([np.interp(d, run, rail[:, k]) for k in range(3)])
    screws = Bit("Frame screws", 0)
    def screw(side, d, f, h):
        if kit.SLACK[0] > .003: return
        a, c = at(d, f, h - .004), at(d, f, h + .007); bolt(screws, V((side * a.x, a.y, a.z)), V((side * c.x, c.y, c.z)), .0095)
    joints = [run[-1] * k for k in (.40, .78)]
    for side in (1, -1):
        for d in joints:
            rows = [[at(d + m, f, h) for f, h in ((.12, depth - .030), (.12, depth - .003), (.17, depth + .008), (.83, depth + .008), (.88, depth - .003), (.88, depth - .030))] for m in (-.055, .055)]
            b.loft([[V((side * p.x, p.y, p.z)) for p in row] for row in rows], "hull")
            for m in (-.033, .033):
                for f in (.22, .5, .78): screw(side, d + m, f, depth + .008)
        count = round((run[-1] - .16) / .15)
        for d in .10 + (np.arange(count) + .5) * (run[-1] - .10) / count:
            for f in (.045, .955): screw(side, d, f, .025)


def side_beams(hull, belly, aft, fore, stair, channel, neck, clearance):
    """Flanged titanium channels. Fill the web at each arch and lift the starboard lower flange over the folding treads.
    On its way from the flank to the belly each corner keeps its own depth over the curve of the hull: a straight piece
    from one to the other cuts through the plating."""
    beam = Bit("Yoke", .003, 1)
    limit, run = clearance
    ease = lambda t: t * t * (3 - 2 * t)

    def corner(y, k, flank, under, out):
        """A point `out` over the skin, k of the way round from the height on the flank to the place under the belly."""
        zc, w, _, down, _, n = hull.row(y)
        a = np.arctan2((zc - flank) / down, hull.half(y, flank) / w)
        b = np.arctan2((zc - belly(under, y)) / down, under / w)
        t = a + (b - a) * k
        r = (cos(t) ** n + sin(t) ** n) ** (-1 / n)
        return w * r * cos(t) + out * cos(k * pi / 2), zc - down * r * sin(t) - out * sin(k * pi / 2)

    # Clear of the swept jet it lies under the belly, and beside the stair it is all on the flank
    bends = (aft + run, -stair - .26), (fore - run, stair + .02)
    count = 1 + (16 if kit.SLACK[0] < .001 else 10 if kit.SLACK[0] < .004 else 7 if kit.SLACK[0] < .03 else 4)
    rows = [aft, aft + .19, aft + .34, *np.linspace(*bends[0], count), -stair - .23, -stair, 0, stair, *np.linspace(*bends[1][::-1], count), fore - .34, fore - .19, fore]
    for side in (1, -1):
        loops = []
        for y in rows:
            distance = min(y - aft, fore - y)
            node = distance < .20
            low, high, depth = channel
            if side > 0:
                share = ease(min(1, max(0, (abs(y) - stair) / .23)))
                low, high, depth = [u + (v - u) * share for u, v in zip(neck, channel)]
            under, flank = bends[int(y > 0)]
            k = ease(min(1, max(0, (flank - y) / (flank - under))))
            web = depth if node else depth * .55
            back = -.095 if node else -.018
            wide = .22 if node else .18
            loops.append([V((side * x, y, z)) for x, z in (corner(y, k, low + t * (high - low), limit - (1 - t) * wide, out)
                for t, out in ((0, back), (0, depth), (.17, depth), (.24, web), (.76, web), (.83, depth), (1, depth), (1, back)))])
        beam.loft(loops, "bare")


def drive_joint(hull, aft, wall):
    """Dark seat behind the pressure wall. The return covers the step without opening the skin."""
    ring = []
    for y, h in ((aft, -.018), (aft, .012), (wall - .018, .012),
                 (wall - .006, .040), (wall + .004, -.006), (wall - .012, -.018)):
        zc, w, up, dn, nu, nd = hull.row(y)
        x, z = section(w + h, up + h, dn + h, nu, nd, stations(144))
        ring.append([V((a, y, b + zc)) for a, b in zip(x, z)])
    Bit("Pressings", 0).loft(list(zip(*ring)), "dark2", closed=True)


def stern_cowl(hull, o, size, webs):
    """The deep frame round the fixed drive: a skin from the shoulder of the stern to a rolled rim beyond the lip of the bell,
    a dark wall inside with two ring frames, and four pressed ribs that carry the rim back into the shoulder.
    Depths run aft from the end plate. Skin and ribs wear the baked paint of the hull, livery.py has their joints and heat."""
    count = max(28, stations(112)); ways = np.linspace(0, tau, count, endpoint=False); end = size["end"]
    def oval(t, half, exponent=2.3):
        w, up, dn = half; c, s = abs(cos(t)), abs(sin(t)); r = ((c / w) ** exponent + (s / (up if sin(t) > 0 else dn)) ** exponent) ** (-1 / exponent)
        return V((o.x + r * cos(t), 0, o.z + r * sin(t)))
    def root(t):
        side, rise = size["root"]; y = side + rise * sin(t) ** 2; zc, w, up, dn, nu, nd = hull.row(y); n, h = (nu, up) if sin(t) > 0 else (nd, dn)
        r = ((abs(cos(t)) / w) ** n + (abs(sin(t)) / h) ** n) ** (-1 / n); return V((r * cos(t), y, zc + r * sin(t)))
    rim_y = o.y - end + .075                                         # here the skin runs under the rolled rim
    def skin(t, k, out=0.0):
        """A point of the outer skin, k from the root to the rim. It leaves the shoulder and swells a little on its way."""
        a, b = root(t), oval(t, size["outer"]); m = k ** 1.2; p = V((a.x + (b.x - a.x) * m, a.y + (rim_y - a.y) * k, a.z + (b.z - a.z) * m))
        return p + V((cos(t), 0, sin(t))) * out
    # The root starts inside the hull, so that the two skins cross and leave no slit
    rows = np.linspace(0, 1, stations(20)); P = np.array([[skin(t, k) for t in ways] for k in rows]); P = np.concatenate([(P[0] + (0, .05, 0))[None], P])
    N = np.cross(np.roll(P, -1, 1) - np.roll(P, 1, 1), np.gradient(P, axis=0)); N /= np.linalg.norm(N, axis=2, keepdims=True)
    if N[3, 0, 0] < 0: N = -N
    i = np.arange(P.shape[0] * count).reshape(-1, count); F = np.stack([i[:-1], np.roll(i, -1, 1)[:-1], np.roll(i, -1, 1)[1:], i[1:]], -1).reshape(-1, 4)
    Patch(P.reshape(-1, 3), N.reshape(-1, 3), F).emit("hull", "Hull", "Stern bell")

    b = Bit("Stern bell", 0)
    def hoop(profile, mat):
        """A closed ring. Each place of the profile gives a point for an angle."""
        b.loft([[place(t) for place in profile] for t in ways], mat, closed=True)
    def wall(depth, inward=0.0):
        k = depth / end; half = [f + (m - f) * k - inward for f, m in zip(size["floor"], size["mouth"])]
        return lambda t: oval(t, half) + Y * (o.y - depth)
    def lip(grow, depth): return lambda t: oval(t, [h + grow for h in size["outer"]]) + Y * (o.y - depth)
    # The rim is rolled: a proud band over the edge of the skin that turns round the mouth
    # Its corners are drawn, because a bevel by angle comes and goes along the oval
    hoop([lip(-.030, end - .100), lip(.008, end - .100), lip(.012, end - .096), lip(.012, end - .022), lip(.007, end - .008), lip(-.006, end), wall(end, -.010), wall(end - .005, .006), wall(end - .016, .014), wall(end - .085, .014), wall(end - .085, -.020)], "bare")
    hoop([wall(-.060), wall(end - .060), wall(end - .060, -.022), wall(-.060, -.022)], "dark2")
    for depth in (.185, .375): hoop([wall(depth - .008, -.006), wall(depth - .008, .040), wall(depth - .026, .040), wall(depth - .026, .050), wall(depth + .026, .050), wall(depth + .026, .040), wall(depth + .008, .040), wall(depth + .008, -.006)], "bare")
    for t in (np.arange(16) + .5) * tau / 16:                         # stringers between the ring frames, so that the wall reads as deep as it is
        if min(abs(t - radians(a)) for a in webs) < .09: continue      # here a web of the bell stiffens the wall
        b.loft([[wall(depth, inward)(t + e * .014) for e, inward in ((-1, -.006), (-1, .026), (1, .026), (1, -.006))] for depth in (.02, end - .070)], "bare")
    if kit.SLACK[0] < .013:                                          # the sealed joint where the skin meets the shoulder
        hoop([lambda t, k=k, h=h: skin(t, k, h) for k, h in ((.0, -.012), (.0, .012), (.028, .012), (.028, -.012))], "dark2")
    for angle in webs:
        t, loops = radians(angle), []
        for k in np.linspace(.008, .97, stations(16)):                # 5 mm behind the front of the joint and flush with its top, or the two ends share a plane
            h = .040 * min(1, .25 + k / .16, .10 + (.97 - k) / .22); w = .085 - .020 * k
            loops.append([skin(t + e * w, k, r) for e, r in ((-1, -.014), (-1, .008), (-.66, .008), (-.50, h), (.50, h), (.66, .008), (1, .008), (1, -.014))])
        b.loft(loops, "hull")


def stern_pocket(o, webs):
    """What fills the pocket between the bell and its cowl: shields over the seat, each a casting with a raised plate screwed on it, and the
    ring that feeds coolant into the wall of the bell. Distances run aft from the end plate. Everything stays outside the bore and clear of the webs."""
    if kit.SLACK[0] > .03: return
    far = kit.SLACK[0] >= .013; b, small = Bit("Stern bell", .003, 1), Bit("Stern bell", 0)
    at = lambda t, r, depth: o + V((cos(t) * r, -depth, sin(t) * r))
    def sector(t0, t1, gap, profile, mat):
        """A piece of a ring. Its ends stand square to the joint, so that the joint is as wide outside as inside."""
        n = max(2, round((t1 - t0) / radians(14 if far else 7))); ends = lambda r: (t0 + gap / r, t1 - gap / r)
        b.loft([[at(e0 + (e1 - e0) * k, r, d) for r, d in profile for e0, e1 in (ends(r),)] for k in np.linspace(0, 1, n + 1)], mat)
    turns = [radians(a) for a in webs]
    for t0, t1 in zip(turns, turns[1:] + [turns[0] + tau]):
        t0, t1 = t0 + .050 / .47, t1 - .050 / .47; count = 1 if far else round((t1 - t0) / radians(30))
        for i in range(count):
            a, c = (t0 + (t1 - t0) * k / count for k in (i, i + 1))
            sector(a, c, .005, [(.668, .025), (.668, .060), (.655, .105), (.600, .135), (.500, .165), (.462, .155), (.462, .005)], "blade")
            sector(a, c, .024, [(.618, .115), (.610, .142), (.508, .176), (.498, .155)], "yoke web")          # a matt coat: bare metal in there mirrors the dark
            if kit.SLACK[0] > .003: continue
            for r, d in ((.590, .1485), (.528, .1695)):
                for t in (a + .046 / r, c - .046 / r): bolt(small, at(t, r, d - .008), at(t, r + .002, d + .006), .009)
    ring, depth, r = .474, .318, .020
    n = kit.sides(r, 14); small.loft([[at(t, ring + r * cos(q), depth + r * sin(q)) for q in np.arange(n) * tau / n] for t in np.arange(stations(72)) * tau / stations(72)], "bright", closed=True)
    if far: return
    for t in turns: small.beam(at(t, .458, .255), at(t, .472, .322), .034, .020, "dark2", V((cos(t), 0, sin(t))))          # saddles on the webs
    for t in (np.arange(20) + .5) * tau / 20: small.cyl(at(t, .466, .322), at(t, .411, .332), .009, "bright", 10)
    for t in (radians(a) for a in (78, 192, 258, 12)):
        small.tube([at(t, .585, .11), at(t, .585, .20), at(t, .570, .275), at(t, .530, .312), at(t, ring, depth)], .015, "bright", 12, 5)
        small.cyl(at(t, .585, .125), at(t, .585, .166), .030, "dark2", 20); small.cyl(at(t, .505, depth - .001), at(t, .495, depth), .024, "dark2", 16)


def pod_shell(l, name, side, joints):
    """What holds the skin of an engine together: a clamp ring round each joint, drawn tight by a bolt, and two hinged doors to its works on the side
    away from the hull, where the bush of the yoke leaves room. side says where outboard is."""
    if kit.SLACK[0] > .03: return
    b, small = Bit("Pod plates", .002, 1, name), Bit("Pod plates", 0, 1, name)
    def skin(y, t, proud):
        """A point of the skin at an angle up from outboard, and the way out."""
        zc, w, up, dn, nu, nd = l.row(y); c, s = cos(t), sin(t); r = ((abs(c) / w) ** nu + (abs(s) / up) ** nu) ** (-1 / nu)
        p = V((side * r * c, y, zc + r * s)); n = V((side * np.sign(c) * abs(r * c / w) ** (nu - 1) / w, 0, np.sign(s) * abs(r * s / up) ** (nu - 1) / up)).normalized(); return p + n * proud, n
    for y in joints:
        profile = ((-.022, -.005), (-.022, .006), (-.011, .007), (-.007, .012), (.007, .012), (.011, .007), (.022, .006), (.022, -.005)) if kit.SLACK[0] < .003 else ((-.022, -.005), (-.020, .009), (.020, .009), (.022, -.005))
        b.loft([[skin(y + m, t, h)[0] for m, h in profile] for t in np.arange(stations(96)) * tau / stations(96)], "bare", closed=True)
        if kit.SLACK[0] > .003: continue
        t = radians(-40); lugs = [skin(y, t + e * .050, .016) for e in (1, -1)]
        for p, n in lugs: small.beam(p - n * .012, p + n * .012, .030, .012, "bare", lugs[0][0] - lugs[1][0])
        d = (lugs[0][0] - lugs[1][0]).normalized(); small.cyl(lugs[1][0] - d * .016, lugs[0][0] + d * .016, .006, "bright", 8)
    if kit.SLACK[0] > .01: return
    lid = Loft(l.K, 48, 110, 0, 1); ym, hy, hu = (joints[0] + joints[1]) / 2, abs(joints[0] - joints[1]) / 2 - .060, .145
    for t in (radians(52), radians(-52)):
        door = lambda X, Y, Z, t=t: where(X * side > 0, rect((np.arctan2(Z, X * side) - t) * POD_R, Y, 0, ym, hu, hy, .045))
        g = lid.surf(-.0015); g.cut(lambda *p: door(*p) + .007); g.cut(lambda *p: .010 - door(*p)); sheet(b, g, .0015, "black", .002)          # not as deep as the door, or their undersides share a plane
        g = lid.surf(-.007); g.cut(door); sheet(b, g, .007, "pod")
        if kit.SLACK[0] > .003: continue
        up = 1 if t > 0 else -1                                      # hinged on the edge by the bush, opened at the far one
        for y in (ym - hy * .55, ym + hy * .55):
            p, _ = skin(y, t - up * hu / POD_R, .006); small.cyl(p - Y * .032, p + Y * .032, .008, "bare", 10)
            p, n = skin(y, t + up * (hu - .024) / POD_R, .0); bolt(small, p + n * .003, p + n * .0095, .011)


POD_R = .415                                                         # the doors are measured along the skin


def silhouette(hull, arches, hoop, ends, sill):
    """The deep pressings that one still reads from thirty metres: a drip rail along the edge of the roof, a sill rail above the belly, a keel,
    a stiffening ring before the stern and a flare over every wheel arch. arches are (loop, middle y), ends the reach of the drip rails, sill that of the sill rails."""
    if kit.SLACK[0] > .03: return
    b = Bit("Pressings", .003, 1)
    for s in (1, -1):
        strake(b, hull, s * .68, ends[0], ends[1], [(-.030, -.014), (-.030, .020), (-.022, .032), (-.010, .034), (-.004, .028), (.004, .012), (.024, .010), (.032, -.014)])
        strake(b, hull, s * 2.12, *sill, [(-.036, -.014), (-.036, .018), (-.024, .032), (.004, .032), (.040, .008), (.046, -.014)])
    for y0, y1 in ((1.52, 2.80), (ends[0], -1.82)) if kit.SLACK[0] < .01 else (): strake(b, hull, pi, y0, y1, [(-.042, -.014), (-.034, .030), (-.026, .038), (.026, .038), (.034, .030), (.042, -.014)], .20)          # between the wells of the feet
    ring = []
    for y, h in ((hoop - .001, -.014), (hoop - .001, .018), (hoop + .009, .030), (hoop + .046, .030), (hoop + .066, .010), (hoop + .066, -.014)):
        zc, w, up, dn, nu, nd = hull.row(y); q = []
        for x, z in zip(*section(w, up, dn, nu, nd, stations(112))): p = np.array((x, y, z + zc)); _, n, _ = along(hull, np.arctan2(p[0], p[2] - 1.75), y); q.append(V(p + n * h))
        ring.append(q)
    b.loft([list(q) for q in zip(*ring)], "hull", closed=True)
    for (P, N, _), y in arches:
        g = P - (0, y, 1.05); g[:, 0] = 0; keep = P[:, 2] > .90; k = int(np.argmax(keep & ~np.roll(keep, 1))); P, N, g, keep = (np.roll(q, -k, 0) for q in (P, N, g, keep)); P, N, g = P[keep], N[keep], g[keep]
        g -= N * (g * N).sum(1, keepdims=True); g /= np.linalg.norm(g, axis=1, keepdims=True); d = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; u = np.linspace(0, d[-1], stations(44)); P, N, g = (np.stack([np.interp(u, d, q[:, i]) for i in range(3)], 1) for q in (P, N, g))
        rise = np.minimum(1, np.minimum(u, d[-1] - u) / .16); rise = rise * (2 - rise)
        b.loft([[V(p + o * e + n * ((h + .014) * k - .014)) for e, h in ((.032, -.014), (.032, .034), (.044, .042), (.056, .040), (.104, .008), (.114, -.014))] for p, n, o, k in zip(P, N, g, rise)], "hull")


def plating(hull, hoops, runs, clear):
    """Each joint lies between two joggled plate edges, a groove between them. The hoops run through, the edges along her butt against them.
    runs are (angle from the top, from y, to y, sides). They wear the paint of the hull, so the line of cream and rescue orange goes on over them."""
    if kit.SLACK[0] > .01: return
    b = Bit("Plate edges", .0025, 1); hull = type(hull)(hull.K, 170, 132)          # half her grid strays a millimetre, less than a plate sinks in
    def lay(proud, *cuts):
        g = hull.surf(-proud)
        for fn in cuts: g.cut(fn)
        for fn in clear: g.cut(lambda *p: -fn(*p))
        sheet(b, g, proud, "hull")
    for y in hoops:
        for s in (1, -1): lay(.013, lambda X, Y, Z: s * (Y - y) - .007, lambda X, Y, Z: .035 - s * (Y - y))
    for a, y0, y1, xs in runs:
        off = lambda X, Y, Z: (np.arctan2(np.abs(X), Z - 1.75) - a) * 1.75
        ends = [lambda X, Y, Z: lo(Y - y0, y1 - Y)] + [lambda X, Y, Z, y=y: np.abs(Y - y) - .039 for y in hoops if y0 < y < y1]
        for x in xs:
            for s in (1, -1): lay(.010, lambda X, Y, Z: X * x, lambda *p: s * off(*p) - .007, lambda *p: .030 - s * off(*p), *ends)


def windscreen_path(loop, count, depth):
    """Follow the glass from port to starboard so tangent cross normal always points into the cabin sheet."""
    P, N, _ = loop
    start = P[:, 2].argmin()
    P, N = (np.roll(a, -start, 0) for a in (P, N))
    keep = P[:, 2] > 1.14
    P, N = P[keep], N[keep]
    if P[0, 0] > 0: P, N = P[::-1], N[::-1]
    d = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]
    u = np.linspace(0, d[-1], count)
    P, N = (np.stack([np.interp(u, d, a[:, i]) for i in range(3)], 1) for a in (P, N))
    aft = np.cross(np.gradient(P, axis=0), N)
    aft /= np.linalg.norm(aft, axis=1, keepdims=True)
    # Bury the feet in the lower nose before reaching the lamps.
    rise = np.minimum(1, np.minimum(u, d[-1] - u) / .34)
    return zip(P, N, aft, (depth + .012) * rise - .012)


def windscreen(loop, depth):
    if kit.SLACK[0] >= depth: return
    b = Bit("Pressings", .003, 1)
    rows = []
    for p, n, aft, h in windscreen_path(loop, stations(200), depth):
        # Sloped face against the retainer, square return against the cabin.
        profile = ((.034, -.024), (.034, .35 * (h + .012) - .012), (.073, h), (.162, h), (.162, -.024))
        rows.append([V(p + aft * x + n * y) for x, y in profile])
    b.loft(rows, "hull")


def surrounds(hull, frames, clear):
    """The skin is doubled round every opening, and the frame is screwed down through it. frames are (opening, how far the doubler reaches,
    how proud the frame stands on its middle line, or None where nothing is screwed)."""
    if kit.SLACK[0] > .01: return
    b, screws = Bit("Doublers", .0025, 1), Bit("Frame screws", 0)
    for fn, reach, top in frames:
        g = hull.surf(-.010); g.cut(lambda *p: -fn(*p) - .012); g.cut(lambda *p: reach + fn(*p))
        for other in clear: g.cut(lambda *p: -other(*p))
        sheet(b, g, .010, "hull")
        if top is None or kit.SLACK[0] > .003: continue
        g = hull.surf(); g.cut(lambda *p: -fn(*p) - .012)
        for P, N, closed in g.loops():
            t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; n = max(8, round(t[-1] / .14))
            for u in (np.arange(n) + .5) * t[-1] / n:
                o, d = (V([np.interp(u, t, q[:, k]) for k in range(3)]) for q in (P, N)); d.normalize(); bolt(screws, o + d * (top - .004), o + d * (top + .003), .0075)


def door_leaf(hull, door, window):
    """The leaf is stiffened by a pressed panel under its window and a doubler round the glass."""
    if kit.SLACK[0] > .01: return
    b = Bit("Door pressings", .003, 2, "Door")
    for proud, *cuts in ((.008, lambda X, Y, Z: where(X > .8, rect(Y, Z, 0, 1.475, .515, .345, .11))), (.005, lambda *p: -window(*p) - .012, lambda *p: .070 + window(*p))):
        g = hull.surf(-proud)
        for fn in cuts: g.cut(fn)
        sheet(b, g, proud, "hull")


def rail(skin, y, z, half):
    """The lower rail is a channel: a lip above and below the roller of the door, and a stop bolted across the end."""
    if kit.SLACK[0] > .01: return
    b = Bit("Rail lips", .003, 1); track = lambda h, l: lambda X, Y, Z: where(X > .8, rect(Y, Z, y, z, l, h, .015))
    g = skin.surf(-.022); g.cut(track(.046, half)); g.cut(lambda *p: -track(.029, half - .020)(*p)); sheet(b, g, .022, "bright")


def tread(b, x, z, d, w):
    """One step: a closed pan with cheeks, planks with a grip on each, and a rolled nosing. Stays inside the plain board it is made from."""
    front, back, n, p = x + d / 2 - .019, x - d / 2, int((d - .08) / .052), Bit("Steps", .003, 1, b.ride)
    b.span(back, front, -w / 2, w / 2, z - .040, z - .034, "bare")
    for s in (1, -1): b.span(back, front, s * w / 2, s * (w / 2 - .024), z - .036, z - .001, "dark2")
    b.span(back, back + .022, -w / 2 + .022, w / 2 - .022, z - .036, z - .003, "dark2")
    for i in range(n):
        m = back + .050 + i * .052
        p.span(m - .021, m + .021, -w / 2 + .022, w / 2 - .022, z - .036, z - .006, "bare"); p.box((m, 0, z - .004), (.018, w - .10, .010), "rubber")
    last = back + .050 + (n - 1) * .052 + .031
    if front - last > .02: b.span(last, front + .002, -w / 2 + .022, w / 2 - .022, z - .036, z - .006, "bare")
    # The nosing turns down over the front, with a grip let into the edge the boot finds
    h = w / 2 + .003; b.prism([(front - .002, z - .044), (front + .024, z - .044), (front + .030, z - .036), (front + .030, z - .009), (front + .022, z), (front - .010, z), (front - .010, z - .006), (front - .002, z - .006)], "y", -h, h, "orange2")
    b.box((front + .006, 0, z), (.012, w - .10, .004), "rubber")


def link(b, a, c, w, h, mat):
    """An arm of the steps: a channel between two eyes."""
    p = Bit("Steps", .003, 1, b.ride); a, c = V(a), V(c); d = (c - a).normalized(); up = Y.cross(d); p.beam(a, c, w * .45, h * .80, mat, up)          # its flanges are too thin for the edge of b
    for s in (1, -1): p.beam(a + up * s * (h * .5 - .005) + d * .02, c + up * s * (h * .5 - .005) - d * .02, w, .010, mat, up)
    for o in (a, c): p.cyl(o - Y * (w / 2 + .003), o + Y * (w / 2 + .003), h * .5 + .004, mat, 24)


def leg_node(belly, P, d, clear, reach):
    """The casting that holds a leg: a cheek either side of its way with a boss round the pin, closed by a wall behind the strut.
    Open inboard, where the leg lies when it is drawn in. clear says where the turning pod and its
    jet leave room, reach how far the inboard cheek runs: forward it ends under the headlight. Everything hangs by its depth
    under the skin right above it and thins out where the belly climbs, or its end stands off the curve as a plate.
    Enamel like the leg: bare metal mirrors the ground and is lost under the belly from thirty metres."""
    b, side = Bit("Leg nodes", .006, 2), d.cross(Z).normalized()
    along_ = ((-.20, .030), (-.12, .085), (.0, .100), (.12, .095), (.20, .090), (.28, .080), (.34, .055), (.385, .030))          # out from the pin, depth under the skin
    for e in (1, -1):
        loops = []; out = e * side.x * P.x > 0; ends = along_ if out or reach > .3 else [(t, deep) for t, deep in along_ if t < .1] + [(reach, .040)]
        for t, deep in ends:
            w = .205 if t < .25 else .165
            while not clear(P + d * t + side * e * w): w -= .005
            rows = [P + d * t + side * e * k for k in (NODE, w)]; top = [belly(q.x, q.y) for q in rows]
            loops.append([V((rows[0].x, rows[0].y, top[0] + .03)), V((rows[0].x, rows[0].y, top[0] - deep)), V((rows[1].x, rows[1].y, top[1] - deep)), V((rows[1].x, rows[1].y, top[1] + .03))])
        b.loft(loops, "teal2"); b.cyl(P + side * e * (NODE - .008), P + side * e * .185, .082, "teal2", 32); b.cyl(P + side * e * .10, P + side * e * .196, .030, "bright", 20)
    wall = []
    far = NODE + .032; out = 1 if side.x * P.x > 0 else -1
    for k in np.linspace(out * far, -out * (far if reach > .3 else .03), 5):
        a, c = P + d * .325 + side * k, P + d * .380 + side * k; top = [belly(q.x, q.y) for q in (a, c)]
        wall.append([V((a.x, a.y, top[0] + .03)), V((a.x, a.y, top[0] - .060)), V((c.x, c.y, top[1] - .030)), V((c.x, c.y, top[1] + .03))])
    b.loft(wall, "teal2")


NODE = .125                                                          # inner face of a cheek: the pins and the strut's fittings end at .115


def bow(loops, bend):
    """The line each corner of an arm follows through its sections, as a function of corner and section, and the sections to draw it
    with. Round every inner section the corner is a curve that takes `bend` of the way to its neighbours. Without bend it stays sharp."""
    last = len(loops) - 1
    def at(j, s):
        k = min(last - 1, max(1, round(s)))
        if bend and abs(s - k) < bend:
            u = (s - k + bend) / (2 * bend); a, c = loops[k][j].lerp(loops[k - 1][j], bend), loops[k][j].lerp(loops[k + 1][j], bend)
            return a.lerp(loops[k][j], u).lerp(loops[k][j].lerp(c, u), u)
        k = min(last - 1, max(0, int(s))); return loops[k][j].lerp(loops[k + 1][j], s - k)
    steps = 6 if kit.SLACK[0] < .001 else 4 if kit.SLACK[0] < .01 else 2
    inner = np.linspace(-bend, bend, steps + 1) if bend and kit.SLACK[0] < .03 else [0]
    return at, [[at(j, s) if bend and kit.SLACK[0] < .03 else loops[int(s)][j] for j in range(len(loops[0]))] for s in (0, *(k + m for k in range(1, last) for m in inner), last)]


def casting(loops, mat, web, screw, joints, bend=0):
    """What the two arms of an engine are built from: cover plates on both cheeks, a screwed strap round each joint and
    stiffeners across the recess. Everything stays inside the old outline: the body gives way by the thickness of the sheet.
    loops are the twelve points of each section as yoke() lays them, and are changed here. bend rounds the corners, see bow()."""
    T, CHEEKS = .009, ((1, 2, 3, 4), (10, 9, 8, 7))                  # from the back edge of a cheek over its chamfer to the lip of the recess
    cover, strap, small = Bit("Yoke", .0035, 1), Bit("Yoke", .0035, 1), Bit("Yoke", 0)
    last = max(joints); E = 1e-3; rail = bow([list(l) for l in loops], bend)[0]

    def out(s, p, q):
        """Away from the arm, off the face between the corners p and q."""
        a, b = (s, s + E) if s + E <= len(loops) - 1 else (s - E, s)
        u, v = rail(p, s), rail(q, s); n = (rail(p, b) - rail(p, a)).cross(v - u).normalized()
        return n if n.dot((u + v) / 2 - sum((rail(j, s) for j in range(12)), V((0, 0, 0))) / 12) > 0 else -n

    def lean(s, way, h):
        """How the corners of a section move when its faces move by h."""
        n = [out(s, p, q) for p, q in zip(way, way[1:])]; r = [n[0] * h]
        for a, b in zip(n, n[1:]): m = (a + b).normalized(); r.append(m * h / max(.5, m.dot(a)))
        return r + [n[-1] * h]

    give = {(k, j): d for k in range(last + 1) for way in CHEEKS for j, d in zip(way, lean(k, way, -T))}
    for (k, j), d in give.items():
        if not k: d.x = 0                                            # the root ends where the flight boxes end
        loops[k][j] = loops[k][j] + d
    rail = bow([list(l) for l in loops], bend)[0]

    def along(k, j, m):
        """The corner j, m metres down the arm from section k."""
        return rail(j, k + m / (loops[k + (1 if m > 0 else -1)][j] - loops[k][j]).length)

    for way in CHEEKS:
        for k in joints:
            rows = []; face = lambda m: lean(k + m / (loops[k + (1 if m > 0 else -1)][way[0]] - loops[k][way[0]]).length if bend else k, way, 1.0)
            for m in (-.034, -.017, 0, .017, .034) if bend else (-.034, 0, .034):
                edge = [along(k, j, m) if m else rail(j, k) for j in way]
                edge[0], edge[-1] = edge[0].lerp(edge[1], .06), edge[-1].lerp(edge[-2], .12)
                up = face(m); rows.append([p + n * T for p, n in zip(edge, up)] + [p - n * .004 for p, n in reversed(list(zip(edge, up)))])
            strap.loft(rows, mat)
            for m in (-.019, .019):
                n = face(m)[0]
                for t in (.20, .80): p = along(k, way[0], m).lerp(along(k, way[1], m), t) + n * T; small.cyl(p - n * .004, p + n * .006, .0088, screw, 6)
            n = out(k, way[1], way[2]); a, c = rail(way[1], k), rail(way[2], k)
            if (c - a).length > .045:                                # and where one sees it from outside, on the slope
                for t in (.27, .73): p = a.lerp(c, t) + n * T; small.cyl(p - n * .004, p + n * .006, .0088, screw, 6)
        for k in range(last):
            gap = [.046 if q in joints else .004 for q in (k, k + 1)]; ends = []
            for j in way[:2]: long = (loops[k + 1][j] - loops[k][j]).length; ends.append((k + gap[0] / long, k + 1 - gap[1] / long))
            place = lambda s, j: ends[j][0] + (ends[j][1] - ends[j][0]) * s
            at = lambda s, t: rail(way[0], place(s, 0)).lerp(rail(way[1], place(s, 1)), t)
            n = [lean(q, way, 1.0)[0] for q in (k, k + 1)]; n = [n[0], ((n[0] + n[1]) / 2).normalized(), n[1]]
            up = lambda s: out(place(s, 0), *way[:2]) if bend else n[0].lerp(n[2], s).normalized()
            if (at(1, .5) - at(0, .5)).length < .09: continue
            wide = (at(.5, 1) - at(.5, 0)).length; e = .012 / wide
            cover.loft([[at(s, e) + m * (T - .002), at(s, 1 - e) + m * (T - .002), at(s, 1 - e) - m * .004, at(s, e) - m * .004] for s, m in ((s, up(s)) for s in np.linspace(0, 1, 9 if bend else 3))], mat)
            long = (at(1, .5) - at(0, .5)).length; count = max(2, round(long / .13) + 1); edge = .022 / long
            for c in range(count):
                s = edge + (1 - 2 * edge) * c / (count - 1); m = up(s)
                for t in (.030 / wide, 1 - .030 / wide): p = at(s, t) + m * (T - .002); small.cyl(p - m * .004, p + m * .005, .0075, screw, 6)

    ribs = Bit("Yoke", .003, 1)
    for k in range(last):
        long = (loops[k + 1][5] - loops[k][5]).length
        for s in ((.5,) if long > .16 else ()) + ((1,) if k + 1 in joints and k + 1 < last else ()):
            d = .008 / long; rows = []
            for t in (s - d, s + d):
                q = [rail(j, k + t) for j in (4, 5, 6, 7)]; f, g = q[1].lerp(q[0], .72), q[2].lerp(q[3], .72)          # lower than the lip, so the recess stays a recess
                rows.append([f, q[1], q[2], g])
            ribs.loft(rows, web)


def arm_link(belly, P, d, arm):
    """Forward the engine arm roots beside the leg. A short web makes arm and leg one node. arm is the line of its middle."""
    b, side = Bit("Leg nodes", .006, 2), d.cross(Z).normalized(); e = 1 if side.x * P.x > 0 else -1; a = P + d * .10 + side * e * .16; a.z = belly(a.x, a.y) - .035; loops = []
    for o, w, h in ((a, .075, .060), (V(arm[0]), .080, .100), (V(arm[1]), .068, .095)):
        loops.append([o + Y * i * w + Z * j * h for i, j in ((-1, -.7), (-.7, -1), (.7, -1), (1, -.7), (1, .7), (.7, 1), (-.7, 1), (-1, .7))])
    b.loft(loops, "bare")


def leg_web(hull, s, seat, depth):
    """Aft a boxed web carries the leg up behind the wheel arch into the foot of the engine frame, in the same pressing."""
    b = Bit("Pressings", .004, 1); profile = [(0, -.018), (0, .025), (.09, .025), (.09, depth - .018), (.16, depth), (.84, depth), (.91, depth - .018), (.91, .025), (1, .025), (1, -.018)]
    if kit.SLACK[0] >= .013: profile = [(0, -.018), (.10, depth), (.90, depth), (1, -.018)]
    b.loft([[V((s * p.x, p.y, p.z)) for p in (frame_point(hull, (z, None, aft, fore), f, h) for f, h in profile)] for z, aft, fore in seat], "hull")


def leg_fittings(nm, P, B, Q, m, d, tops):
    """What makes a leg a machine: flanges along the forging, the pressure pipe of its shock strut, and the bolts of brackets and sole."""
    if kit.SLACK[0] > .003: return
    side = d.cross(Z).normalized(); up = side.cross((B - P).normalized()); arm, bar = Bit("Legs", .002, 1, "Leg " + nm), Bit("Legs", .002, 1, "Strut " + nm); g, ft = Bit("Legs", 0), Bit("Legs", 0, 1, "Foot " + nm)
    at = lambda t, e, k: P.lerp(B, t) + side * e * ((.150 - .050 * t) / 2 * .94 - .001) + up * k * (.185 - .065 * t) * .27
    for e in (1, -1):                                                 # each face of the lower arm is a pocket between raised flanges
        for k in (1, -1): arm.beam(at(.82, e, k), at(.93, e, k), .014, .014, "teal2", up)
        for t in (.82, .93): arm.beam(at(t, e, -1), at(t, e, 1), .014, .014, "teal2", side)
    ax = (m - Q).normalized(); a, c = Q + ax * .095, m - ax * .045          # a rigid pipe from the port under the bracket to the gland, held by two bands
    v = ax.cross(side); v = v if v.dot(B - P) < 0 else -v          # on the face toward the arm, out of the gaps of the fork
    bar.tube([a + v * .028, a + v * .046, c + v * .046, c + v * .028], .007, "bright", 12, 0)
    for o in (a, c): bar.cyl(o - ax * .014, o + ax * .014, .041, "dark2", 28); bar.cyl(o + v * .038, o + v * .056, .011, "bright", 6)
    for q, top, u, v in ((P, tops[0], .122, .094), (Q, tops[1], .062, .062)):
        for i in (u, -u):
            for j in (v, -v): o = V((q.x, q.y, top)) + d * i + side * j; g.cyl(o - Z * .009, o - Z * .021, .012 if q is P else .009, "bright", 6)
    for i in range(16): t = (i + .5) * tau / 16; o = B + V((cos(t) * .275, sin(t) * .275, 0)); bolt(ft, o - Z * .066, o - Z * .055, .010)
