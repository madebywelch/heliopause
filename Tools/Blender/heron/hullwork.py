"""Folded lap joints, opening doublers and the fittings that carry each arm."""
import numpy as np
import slim
from shape import V, Y, carve, forge, grow, hull, prism, rounded, section, solid, spline


def lap(P, N, n, at):
    """Fold the forward plate up to a lip and turn it down onto the next plate.
    Split at the crest first so the two slopes share exactly the same edge."""
    high, low = slim.cleave(P, N, n, at + .008)
    ahead, shoulder = slim.cleave(*high, n, at + .056)
    face, aft = slim.cleave(*low, n, at - .008)
    # Where the strip ends on a cutout or another skin, leave its boundary
    # on that surface. Only vertices surrounded by the strip can rise.
    vertices, triangles = slim.welded(np.concatenate((shoulder[0], face[0])), 7)
    edges = np.stack((triangles, np.roll(triangles, 1, axis=1)), axis=2).reshape(-1, 2)
    edges, counts = np.unique(np.sort(edges, axis=1), axis=0, return_counts=True)
    free = np.ones(len(vertices), bool)
    free[edges[counts == 1]] = False
    split = len(shoulder[0])
    for (p, q), ids, width, sign in ((shoulder, triangles[:split], .048, 1), (face, triangles[split:], .016, -1)):
        t = 1 - sign * (p @ n - at - .008) / width
        p += q * (.013 * free[ids] * np.clip(t, 0, 1))[..., None]
        # Keep the crease hard, but follow the changing normal round the hull.
        tangent = n - (q @ n)[..., None] * q
        q += sign * (.013 / width) * tangent
    return ahead, aft, shoulder, face


def doubler(K, grid, cut, inner, outer, base, top, mat):
    """A strip cut from the same curved shell as the opening."""
    if forge.SLACK[0] > .01: return
    def layer(d):
        return hull("Doubler", grow(K, d), mat, *grid, keep=False)
    strip = carve(layer(top), layer(base))
    carve(strip, cut(outer, mat), "INTERSECT")
    carve(strip, cut(inner, mat))


def flank(K, z0):
    """The starboard side of a hull as a sheet one can draw on: at(y, h) is the place h metres along
    the skin above the height z0, and the way it faces. rise(y, z) is the h of a height."""
    R = spline(K, 600); R = R[np.argsort(R[:, 0])]
    def rib(y):
        zc, w, up, dn, nu, nd = (np.interp(y, R[:, 0], R[:, k]) for k in range(1, 7))
        x, z = section(w, up, dn, nu, nd, 1440); k = x > 0; k = np.flatnonzero(k)[np.argsort(np.arctan2(z[k], x[k]))]
        x, z = x[k], z[k] + zc; h = np.r_[0, np.cumsum(np.hypot(np.diff(x), np.diff(z)))]
        return x, z, h - np.interp(z0, z, h)
    def spot(y, h):
        x, z, l = rib(y); return np.array((np.interp(h, l, x), y, np.interp(h, l, z)))
    def at(y, h):
        n = np.cross(spot(y + .01, h) - spot(y - .01, h), spot(y, h + .01) - spot(y, h - .01))
        return spot(y, h), n / np.linalg.norm(n)
    def rise(y, z):
        _, up, l = rib(y); return float(np.interp(min(z, up[-1] - .02), up, l))
    return at, rise


def pad(K, root, y, q):
    """What spreads two arm roots into the spine: a bolted flange round the arm and a raised rim
    round the flange, both laid out on the curve of the spine, so no edge can stand clear of it."""
    e = forge.SLACK[0]
    if e > .02: return
    m = 96 if e < .001 else 64 if e < .01 else 40
    at, rise = flank(K, 6.22 + root[1]); w, up, dn, nu, nd = root[2:]
    a, b = section(w, up, dn, nu, nd, 240)
    P = np.array([(y + u, rise(y + u, 6.22 + root[1] + v)) for u, v in zip(a, b)])
    def even(P, n):
        d = np.r_[0, np.cumsum(np.linalg.norm(np.roll(P, -1, 0) - P, axis=1))]; t = np.arange(n) / n * d[-1]
        return np.stack([np.interp(t, d, np.r_[P[:, k], P[0, k]]) for k in (0, 1)], 1)
    P = even(P, m); t = np.roll(P, -1, 0) - np.roll(P, 1, 0); N = np.stack([t[:, 1], -t[:, 0]], 1); N /= np.linalg.norm(N, axis=1)[:, None]
    if ((P - P.mean(0)) * N).sum() < 0: N = -N
    def ring(profile, mat):
        """A closed profile of (distance from the arm, height over the skin) carried round the arm."""
        rows = [[(lambda p, n: p + n * d)(*at(*(c + u * g))) for c, u in zip(P, N)] for g, d in profile]; k = len(profile)
        F = [(i * m + j, i * m + (j + 1) % m, (i + 1) % k * m + (j + 1) % m, (i + 1) % k * m + j) for i in range(k) for j in range(m)]
        for s in (-1, 1): solid("Doubler", np.array(rows).reshape(-1, 3) * (s, 1, 1), F, mat)
    ring([(-.07, -.006), (-.07, .016), (.110, .016), (.110, -.006)], "graphite")
    ring([(.100, -.010), (.100, .030), (.106, .036), (.158, .036), (.170, .024), (.170, -.010)], "pad")
    if e < .01:
        for c in even(P + N * .068, 18):
            p, n = at(*c)
            for s in (-1, 1): q.cyl(V(p + n * .010) * V((s, 1, 1)), V(p + n * .032) * V((s, 1, 1)), .024, "steel", 6)


def seat(o, K, M):
    """End a part of the arm six centimetres under the skin of the spine. The wall is twelve
    thick, so nothing shows in the bunk. M takes the arm's own axes to those of the ship."""
    core = hull("cut", grow(K, -.06), o.data.materials[0].name, 190, 132, keep=False)
    core.data.transform(M.inverted())
    if M.determinant() < 0: core.data.flip_normals()
    carve(o, core); o.matrix_world = M


def collar(K, spine, n, M):
    """The fitting on the arm root: a sleeve cut from the arm's own shell. It runs out in one
    finger on each face, so the load leaves it little by little."""
    if forge.SLACK[0] > .02: return
    o = carve(hull("Doubler", grow(K, .030), n, 90, 96, keep=False), hull("cut", grow(K, -.006), n, 90, 96, keep=False))
    plan = rounded([(-1.3, .9), (1.3, .9), (1.3, 1.66), (.52, 1.72), (.17, 2.42), (-.17, 2.42), (-.52, 1.72), (-1.3, 1.66)], [.02, .02, .02, .16, .10, .10, .16, .02])
    side = rounded([(1.0, -.9), (1.0, .9), (1.66, .9), (1.72, .22), (2.42, .13), (2.42, -.09), (1.72, -.18), (1.66, -.9)], [.02, .02, .02, .10, .08, .08, .10, .02])
    carve(o, carve(prism(plan, "z", -1.5, 1.5, n), prism(side, "x", -1.5, 1.5, n), "UNION"), "INTERSECT")
    seat(o, spine, M)


def saddle(q, s, y, x):
    """A fork at the outboard end takes the load into both bands of the leg socket."""
    for side in (-1, 1):
        def web(points, offset, thickness, mat):
            c = y + side * offset
            q.prism([(s * u, z) for u, z in points], "y", c - thickness / 2, c + thickness / 2, mat)

        web([(3.68, 6.07), (3.68, 6.28), (4.85, 6.37), (5.15, 6.27),
             (5.15, 5.59), (4.83, 5.505)], .395, .105, "graphite")
        q.beam((s * 3.69, y + side * .395, 6.065), (x - s * .21, y + side * .395, 5.50),
               .16, .065, "cream")
        # Carry the fixed thrust stub back to the socket, stopping short
        # of the orange flange and its circle of bolt heads.
        web([(5.34, 5.54), (5.34, 6.29), (5.49, 6.10), (5.49, 5.73)],
            .155, .065, "graphite")
        if forge.SLACK[0] < .01:
            for u, z, reach in ((4.88, 6.22, .46), (4.88, 5.67, .46)):
                p = V((s * u, y + side * reach, z))
                q.cyl(p - Y * side * .035, p + Y * side * .018, .049, "steel", 6)
