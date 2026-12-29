"""Folded lap joints, opening doublers and the fittings that carry each arm."""
import numpy as np
import slim
from shape import V, Y, carve, forge, grow, hull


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


def saddle(q, s, y, x):
    """Flanged knees spread the arm root into the spine. A fork at the
    outboard end takes the load into both bands of the leg socket."""
    for side in (-1, 1):
        def web(points, offset, thickness, mat):
            c = y + side * offset
            q.prism([(s * u, z) for u, z in points], "y", c - thickness / 2, c + thickness / 2, mat)

        web([(1.24, 5.92), (1.24, 6.86), (1.37, 6.854), (2.34, 6.46),
             (2.34, 6.15), (1.46, 5.90)], .65, .12, "graphite")
        q.box((s * 1.27, y + side * .65, 6.39), (.16, .32, 1.02), "cream")
        q.beam((s * 1.28, y + side * .65, 6.89), (s * 2.39, y + side * .65, 6.44),
               .20, .068, "cream")
        web([(3.68, 6.07), (3.68, 6.28), (4.85, 6.37), (5.15, 6.27),
             (5.15, 5.59), (4.83, 5.505)], .395, .105, "graphite")
        q.beam((s * 3.69, y + side * .395, 6.065), (x - s * .21, y + side * .395, 5.50),
               .16, .065, "cream")
        # Carry the fixed thrust stub back to the socket, stopping short
        # of the orange flange and its circle of bolt heads.
        web([(5.34, 5.54), (5.34, 6.29), (5.49, 6.10), (5.49, 5.73)],
            .155, .065, "graphite")
        if forge.SLACK[0] < .01:
            for u, z, reach in ((1.46, 6.69, .72), (4.88, 6.22, .46), (4.88, 5.67, .46)):
                p = V((s * u, y + side * reach, z))
                q.cyl(p - Y * side * .035, p + Y * side * .018, .049, "steel", 6)
