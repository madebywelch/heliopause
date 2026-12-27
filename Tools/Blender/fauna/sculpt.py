"""Signed distance field sculpting for animals.

A body is an ordered list of additions and cuts in rest-pose metres, x right,
y up, z forward. Shapes are written for the right half and mirrored. The field
is sampled on a rectilinear grid whose cells are finer where the axes ask for
it, so the head and hooves get dense topology from one uniform remesh in index
space.
"""
import numpy as np

SOFT = .008  # Rounds the crease where a shape meets its mirror image


def vec(*p):
    return np.array(p, np.float32)


def unit(v):
    v = np.asarray(v, np.float32)
    return v / np.linalg.norm(v)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def bump(x, c, w):
    return np.exp(-((x - c) / w) ** 2)


class Frame:
    """Origin with a forward axis in the sagittal plane, for heads and necks."""

    def __init__(self, origin, pitch):
        a = np.radians(pitch)
        self.o = vec(*origin)
        self.f = vec(0, np.sin(a), np.cos(a))
        self.u = vec(0, np.cos(a), -np.sin(a))

    def __call__(self, x, h, u):
        return self.o + vec(x, 0, 0) + self.f * h + self.u * u

    def local(self, p):
        y, z = p[1] - self.o[1], p[2] - self.o[2]
        return p[0], y * self.f[1] + z * self.f[2], y * self.u[1] + z * self.u[2]


def _length(*q):
    return np.sqrt(sum(c * c for c in q))


class Shape:
    def __init__(self, f, lo, hi):
        self.f, self.lo, self.hi = f, np.asarray(lo), np.asarray(hi)


def capsule(a, b, ra, rb, bulge=0, flat=None, squash=1):
    """Bone, tendon or muscle belly from origin to insertion.

    bulge swells the middle. flat names a direction and squash its scale.
    """
    a, b = vec(*a), vec(*b)
    ab, rr = b - a, max(ra, rb) + max(0, bulge)
    span = max(1e-9, float(ab @ ab))
    s = None if flat is None else unit(flat)

    def f(p):
        q = [p[i] - a[i] for i in range(3)]
        t = np.clip(sum(q[i] * ab[i] for i in range(3)) / span, 0, 1)
        q = [q[i] - t * ab[i] for i in range(3)]
        if s is not None:
            d = sum(q[i] * s[i] for i in range(3)) * (1 / squash - 1)
            q = [q[i] + d * s[i] for i in range(3)]
        d = _length(*q) - (ra + (rb - ra) * t + bulge * 4 * t * (1 - t))
        return d * min(1, squash)
    return Shape(f, np.minimum(a, b) - rr, np.maximum(a, b) + rr)


def path(points, radii, flat=None, squash=1, fine=5):
    """A tapering tube through points, for veins, lips, tails and long muscles."""
    points = np.asarray(points, np.float64)
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))])
    if len(points) > 2:
        n = fine * (len(points) - 1) + 1
        rows = np.column_stack([along, points, radii])
        _, dense = spline(rows, n, smooth=True)
        points, radii = dense[:, :3], dense[:, 3]
    parts = [capsule(points[i], points[i + 1], radii[i], radii[i + 1], 0, flat, squash)
             for i in range(len(points) - 1)]

    def f(p):
        d = parts[0].f(p)
        for part in parts[1:]:
            d = np.minimum(d, part.f(p))
        return d
    return Shape(f, np.min([s.lo for s in parts], 0), np.max([s.hi for s in parts], 0))


def ellipsoid(c, r, axes=None):
    """axes are three unit rows when the ellipsoid is not aligned with the world."""
    c, r = vec(*c), vec(*r)
    m = np.eye(3, dtype=np.float32) if axes is None else np.array([unit(a) for a in axes], np.float32)

    def f(p):
        q = [p[i] - c[i] for i in range(3)]
        q = [sum(m[j][i] * q[i] for i in range(3)) / r[j] for j in range(3)]
        k0 = _length(*q)
        k1 = _length(*(q[j] / r[j] for j in range(3)))
        return k0 * (k0 - 1) / np.maximum(k1, 1e-6)
    reach = np.sqrt((m.T ** 2) @ (r * r))
    return Shape(f, c - reach, c + reach)


def spline(stations, n=512, smooth=False):
    """Cubic through rows keyed by their first column.

    By default no overshoot between rows. smooth rounds the corners of a path.
    """
    s = np.asarray(stations, np.float64)
    x, y = s[:, 0], s[:, 1:]
    h = np.diff(x)[:, None]
    d = np.diff(y, axis=0) / h
    m = np.zeros_like(y)
    m[0], m[-1] = d[0], d[-1]
    if smooth:
        m[1:-1] = (d[:-1] * h[1:] + d[1:] * h[:-1]) / (h[1:] + h[:-1])
        m[0], m[-1] = 1.5 * d[0] - .5 * m[1], 1.5 * d[-1] - .5 * m[-2]
    same = d[:-1] * d[1:] > 0
    w1, w2 = 2 * h[1:] + h[:-1], h[1:] + 2 * h[:-1]
    if not smooth:
        with np.errstate(divide='ignore', invalid='ignore'):
            m[1:-1] = np.where(same, (w1 + w2) / (w1 / d[:-1] + w2 / d[1:]), 0)
    t = np.linspace(x[0], x[-1], n)
    i = np.clip(np.searchsorted(x, t, 'right') - 1, 0, len(x) - 2)
    u = ((t - x[i]) / np.diff(x)[i])[:, None]
    hi = h[i]
    out = ((2 * u ** 3 - 3 * u ** 2 + 1) * y[i] + (u ** 3 - 2 * u ** 2 + u) * hi * m[i]
           + (3 * u ** 2 - 2 * u ** 3) * y[i + 1] + (u ** 3 - u ** 2) * hi * m[i + 1])
    return t, out


def loft(stations, frame=None):
    """Cross-sections along the forward axis of a frame.

    Rows are (forward, centre, half width, height above, height below, power).
    A power of 2 is an ellipse. Higher powers square off the section.
    """
    t, rows = spline(stations)
    frame = frame or Frame((0, 0, 0), 0)

    def f(p):
        x, h, u = frame.local(p)
        c, w, top, low, power = (np.interp(h, t, rows[:, i]).astype(np.float32) for i in range(5))
        v = u - c
        tall = np.where(v > 0, top, low)
        a, b = np.abs(x) / w, np.abs(v) / tall
        rho = (a ** power + b ** power) ** (1 / power)
        # Radius in this direction keeps the field close to metres.
        r = np.sqrt(x * x + v * v) / np.maximum(rho, 1e-4)
        d = np.where(rho > 1e-3, (rho - 1) * r, -np.minimum(w, tall))
        beyond = np.maximum(np.maximum(t[0] - h, h - t[-1]), 0)
        return np.where(beyond > 0, np.sqrt(np.maximum(d, 0) ** 2 + beyond ** 2), d)
    r = rows[:, 1:4].max()
    ends = np.array([frame(0, a, b) for a in (t[0], t[-1]) for b in rows[[0, -1], 0]])
    mid = np.array([frame(0, a, b) for a, b in zip(t, rows[:, 0])])
    lo, hi = np.minimum(ends.min(0), mid.min(0)) - r, np.maximum(ends.max(0), mid.max(0)) + r
    return Shape(f, lo, hi)


def blend(a, b, k):
    if k <= 0:
        return np.minimum(a, b)
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * k / 4


class Sculpt:
    """Ordered additions and cuts. Each names the body part it belongs to."""

    def __init__(self):
        self.steps = []

    def add(self, part, shape, k=.02):
        self.steps.append((part, shape, k, 1))

    def cut(self, shape, k=.004):
        self.steps.append((None, shape, k, -1))

    def _apply(self, value, shape, p, k, sign):
        d = shape.f(p)
        return blend(value, d, k) if sign > 0 else -blend(-value, d, k)

    def without(self, *parts):
        out = Sculpt()
        out.steps = [s for s in self.steps if s[0] not in parts]
        return out

    def grid(self, axes):
        """Sample the right half, then mirror. The first x sample is zero."""
        far = 1.0
        x, y, z = (a.astype(np.float32) for a in axes)
        out = np.full((len(x), len(y), len(z)), far, np.float32)
        px = np.sqrt(x * x + SOFT * SOFT)
        for _, shape, k, sign in self.steps:
            pad = k + .012
            s = []
            for axis, lo, hi in zip((px, y, z), shape.lo, shape.hi):
                i = np.nonzero((axis >= lo - pad) & (axis <= hi + pad))[0]
                s.append(slice(i[0], i[-1] + 1) if len(i) else slice(0, 0))
            if any(q.stop == q.start for q in s):
                continue
            s = tuple(s)
            p = (px[s[0]][:, None, None], y[s[1]][None, :, None], z[s[2]][None, None, :])
            out[s] = self._apply(out[s], shape, p, k, sign)
        return np.concatenate([out[:0:-1], out])

    def at(self, points, parts=None):
        """Evaluate at points, optionally only the additions of some parts."""
        p = np.asarray(points, np.float32)
        q = np.array([np.sqrt(p[:, 0] ** 2 + SOFT * SOFT), p[:, 1], p[:, 2]])
        out = np.full(len(p), 1, np.float32)
        for part, shape, k, sign in self.steps:
            if parts is not None and part not in parts:
                continue
            pad = max(k + .012, .03)
            i = np.nonzero(np.all((q.T >= shape.lo - pad) & (q.T <= shape.hi + pad), 1))[0]
            if len(i):
                out[i] = self._apply(out[i], shape, q[:, i], k, sign)
        return out


class Volume:
    """The sampled field, with skin drawn over it."""

    def __init__(self, sculpt, axes):
        self.half = axes
        self.axes = (np.concatenate([-axes[0][:0:-1], axes[0]]), axes[1], axes[2])
        self.field = sculpt.grid(axes)

    def skin(self, sigma, slack):
        """Skin bridges hollows between muscles and hides their ends.

        slack(x, y, z) runs from 0, where it is bound to bone, to 1 over muscle.
        """
        soft = self.field
        for i, a in enumerate(self.axes):
            w = np.exp(-((a[:, None] - a[None, :]) / sigma) ** 2 / 2) * np.gradient(a)[None, :]
            w = (w / w.sum(1, keepdims=True)).astype(np.float32)
            soft = np.moveaxis(np.tensordot(w, soft, (1, i)), 0, i)
        x, y, z = self.axes
        w = slack(np.abs(x)[:, None, None], y[None, :, None], z[None, None, :]).astype(np.float32)
        self.field = self.field + w * (soft - self.field)

    def at(self, points):
        i, t = [], []
        for c, a in enumerate(self.axes):
            u = np.interp(points[:, c], a, np.arange(len(a)))
            k = np.clip(u.astype(int), 0, len(a) - 2)
            i.append(k)
            t.append((u - k).astype(np.float32))
        out = 0
        for corner in range(8):
            o = [corner >> c & 1 for c in range(3)]
            w = np.prod([t[c] if o[c] else 1 - t[c] for c in range(3)], 0)
            out = out + w * self.field[i[0] + o[0], i[1] + o[1], i[2] + o[2]]
        return out

    def normal(self, points, e=.0016):
        g = np.empty_like(points, np.float32)
        for i in range(3):
            d = np.zeros(3, np.float32)
            d[i] = e
            g[:, i] = self.at(points + d) - self.at(points - d)
        return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)

    def settle(self, points, steps=3):
        """Newton steps onto the surface."""
        points = np.array(points, np.float32)
        for _ in range(steps):
            points -= np.clip(self.at(points), -.004, .004)[:, None] * self.normal(points)
        return points

    def surface(self):
        """Quads of the zero level set in index space, where cells are cubes."""
        import openvdb
        grid = openvdb.FloatGrid(4.0)
        # Index units keep the narrow band about as wide everywhere.
        grid.copyFromArray(np.clip(self.field / .003, -4, 4).astype(np.float32))
        return grid.convertToQuads(0.0)

    def metres(self, points):
        return np.stack([np.interp(points[:, i], np.arange(len(a)), a) for i, a in enumerate(self.axes)], 1).astype(np.float32)


def axis(lo, hi, spacing):
    """Samples from lo to hi whose spacing follows a function of position."""
    out = [lo]
    while out[-1] < hi:
        out.append(out[-1] + spacing(out[-1]))
    return np.array(out)


def focus(lo, hi, base, slope, *spots):
    """Samples that crowd together near (centre, half width, cell) and relax away from it."""
    def spacing(v):
        return min([base] + [cell + slope * max(0, abs(v - at) - half) for at, half, cell in spots])
    return axis(lo, hi, spacing)
