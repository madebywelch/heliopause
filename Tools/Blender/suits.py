"""Build the everyday clothes, the cabin suit and the deep cold suit for Suits.bytes.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/suits.py -- [--shots DIR]

Metres in the rest pose of the walking suit: X to the right, Y up, Z ahead.
Every part hangs on the pivots of SuitRig, so it reaches a little past its
joints and closes there. SuitModel.cs reads the file and SuitSurface.shader
adds yarn, wear and the fine creases. The field suit stays in Suit.fbx.
"""

import gzip
import sys
from io import BytesIO
from math import pi
from pathlib import Path
from struct import pack

import numpy as np

DEST = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Models/Resources/Suits.bytes"
MAGIC = 0x31545553  # SUT1
SHOULDER, ELBOW, WRIST = np.array([0.224, 1.343, -0.008]), np.array([0.290, 1.063, 0.042]), np.array([0.272, 0.893, 0.256])
HIP, KNEE, ANKLE = np.array([0.114, 0.875, 0.0]), np.array([0.139, 0.486, 0.031]), np.array([0.156, 0.171, 0.012])
# Names of layers in SuitFinish.cs. The band on the upper arm is Wool, which takes the colour of the crew member.
LAYERS = ["SuitShell", "SuitFlex", "Wool", "Rubber", "Black", "Bone", "Orange", "Ivory", "HullDark", "DarkSteel", "Steel", "Gaiter", "Shield", "SuitLamp",
          "Trouser", "Leather", "Shirt", "Canvas", "CabinYoke"]
PARTS = ["Chest", "LeftArm", "LeftForearm", "LeftLeg", "LeftShin", "LeftBoot", "RightArm", "RightForearm", "RightLeg", "RightShin", "RightBoot",
         "SuitHelmet", "NeckRing", "Frame", "Slat", "Hanger"]
rng = np.random.default_rng(617)


def unit(v):
    v = np.asarray(v, float)
    return v / np.maximum(1e-12, np.linalg.norm(v, axis=-1, keepdims=True))


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def keys(rows):
    """Smooth curves through rows of numbers, the first column is the place."""
    rows = np.array(rows, float)
    t, y = rows[:, 0], rows[:, 1:]
    h = np.diff(t)[:, None]
    d = np.diff(y, axis=0) / h
    m = np.zeros_like(y)
    m[0], m[-1] = d[0], d[-1]
    same = d[1:] * d[:-1] > 0
    w = h[1:] + 2 * h[:-1], 2 * h[1:] + h[:-1]
    with np.errstate(all="ignore"):
        m[1:-1] = np.where(same, (w[0] + w[1]) / (w[0] / d[:-1] + w[1] / d[1:]), 0)

    def at(x):
        x = np.clip(np.asarray(x, float), t[0], t[-1])
        i = np.clip(np.searchsorted(t, x, side="right") - 1, 0, len(t) - 2)
        k = h[i, 0]
        s = (x - t[i]) / k
        s, k = s[..., None], k[..., None]
        return (2 * s**3 - 3 * s**2 + 1) * y[i] + (s**3 - 2 * s**2 + s) * k * m[i] + (-2 * s**3 + 3 * s**2) * y[i + 1] + (s**3 - s**2) * k * m[i + 1]

    return at


class Suit:
    def __init__(self):
        self.parts = {name: {} for name in PARTS}
        self.name = ""

    def on(self, name):
        self.name = name

    def add(self, layer, points, normals, faces):
        got = self.parts[self.name].setdefault(layer, [[], [], [], 0])
        got[0].append(points.reshape(-1, 3))
        got[1].append(unit(normals.reshape(-1, 3)))
        got[2].append(np.asarray(faces).reshape(-1, 3) + got[3])
        got[3] += len(got[0][-1])

    def sheet(self, layer, f, nu, nv, u=(0, 1), v=(0, 1), outward=None, inside=False, hole=None):
        """A surface f(u, v). Its normals come from the surface itself, so they have no facets.
        Seen from within when inside. A quad that reaches into the hole is left out."""
        uu, vv = np.meshgrid(np.linspace(*u, nu + 1), np.linspace(*v, nv + 1), indexing="ij")
        p = f(uu, vv)
        e = 2e-4
        lo, hi = min(v) + 1e-3, max(v) - 1e-3
        w = np.clip(vv, lo, hi)
        n = np.cross(f(uu + e, w) - f(uu - e, w), f(uu, w + e) - f(uu, w - e))
        middle = p.mean(axis=0, keepdims=True) if outward is None else np.asarray(outward)
        turn = np.sum(n * (p - middle)) < 0
        if turn != inside:
            n = -n
        i, j = np.meshgrid(np.arange(nu), np.arange(nv), indexing="ij")
        a = (i * (nv + 1) + j).ravel()
        b, c, d = a + 1, a + nv + 1, a + nv + 2
        if hole is not None:
            cut = hole(uu, vv).ravel()
            a, b, c, d = np.stack([a, b, c, d])[:, ~(cut[a] | cut[b] | cut[c] | cut[d])]
        faces = np.concatenate([np.stack([a, c, b], 1), np.stack([b, c, d], 1)])
        # Unity's front faces run clockwise, seen from outside.
        q = p.reshape(-1, 3)
        g = np.cross(q[faces[:, 1]] - q[faces[:, 0]], q[faces[:, 2]] - q[faces[:, 0]])
        if np.sum(g * n.reshape(-1, 3)[faces[:, 0]]) < 0:
            faces = faces[:, ::-1]
        self.add(layer, p, n, faces)

    def box(self, layer, middle, half, r, turn=np.eye(3), n=5):
        """A box with round edges, flat where it is flat."""
        half = np.asarray(half, float)
        r = min(r, *(half * 0.999))
        around, at = [], []
        for k, (sx, sy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
            for a in np.linspace(0, pi / 2, n + 1) + k * pi / 2:
                around.append(a)
                at.append((sx * (half[0] - r), sy * (half[1] - r)))
        a, at = np.array(around), np.array(at)
        polar = [(-pi / 2, -1, 0)] + [(q, -1, 1) for q in np.linspace(-pi / 2, 0, n + 1)] + [(q, 1, 1) for q in np.linspace(0, pi / 2, n + 1)] + [(pi / 2, 1, 0)]
        p, m = [], []
        for q, s, open_ in polar:
            x = open_ * (at[:, 0] + r * np.cos(q) * np.cos(a))
            y = open_ * (at[:, 1] + r * np.cos(q) * np.sin(a))
            p.append(np.stack([x, y, np.full(len(a), s * (half[2] - r) + r * np.sin(q))], 1))
            m.append(np.stack([np.cos(q) * np.cos(a), np.cos(q) * np.sin(a), np.full(len(a), np.sin(q))], 1))
        p, m = np.array(p), np.array(m)
        rows, cols = p.shape[:2]
        faces = []
        for i in range(rows - 1):
            for j in range(cols):
                k = (j + 1) % cols
                a0, a1, b0, b1 = i * cols + j, i * cols + k, (i + 1) * cols + j, (i + 1) * cols + k
                faces += [(a0, a1, b0), (a1, b1, b0)]
        self.add(layer, p @ turn.T + np.asarray(middle), m @ turn.T, faces)

    def lathe(self, layer, base, along, profile, n=28):
        """Turned parts with crisp edges. The profile runs in height and radius."""
        w = unit(along)
        x = unit(np.cross([0, 1, 0] if abs(w[1]) < 0.9 else [1, 0, 0], w))
        y = np.cross(w, x)
        a = np.linspace(0, 2 * pi, n + 1)
        ring = np.cos(a)[:, None] * x + np.sin(a)[:, None] * y
        for (h0, r0), (h1, r1) in zip(profile, profile[1:]):
            p = np.stack([base + w * h0 + ring * r0, base + w * h1 + ring * r1])
            out = ring * (h1 - h0) - w * (r1 - r0)
            faces = []
            for j in range(n):
                faces += [(j, n + 1 + j, j + 1), (j + 1, n + 1 + j, n + 2 + j)]
            q = p.reshape(-1, 3)
            g = np.cross(q[faces[0][1]] - q[faces[0][0]], q[faces[0][2]] - q[faces[0][0]]) + np.cross(
                q[faces[1][1]] - q[faces[1][0]], q[faces[1][2]] - q[faces[1][0]])
            if np.dot(g, out[0]) < 0:
                faces = [f[::-1] for f in faces]
            self.add(layer, p, np.stack([out, out]), faces)

    def hose(self, layer, points, r, n=14, ribs=0.0, pitch=0.007):
        points = np.array(points, float)
        length = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))])
        way = keys(np.column_stack([length / length[-1], points]))
        total = length[-1]
        rows = int(total / (pitch / 4 if ribs else 0.012)) + 2

        def f(u, v):
            c = way(v)
            d = unit(way(np.clip(v + 0.004, 0, 1)) - way(np.clip(v - 0.004, 0, 1)))
            x = unit(np.cross(d, [0.31, 0.2, 0.93]))
            y = np.cross(d, x)
            rr = r + ribs * np.sin(2 * pi * v * total / pitch)
            return c + (np.cos(2 * pi * u) * rr)[..., None] * x + (np.sin(2 * pi * u) * rr)[..., None] * y

        self.sheet(layer, f, n, rows, outward=way(np.linspace(0, 1, rows + 1))[None])

    def mirror(self):
        """The left limbs are the right ones in a mirror."""
        for name in PARTS:
            if not name.startswith("Right"):
                continue
            self.parts["Left" + name[5:]] = {
                layer: [[p * [-1, 1, 1] for p in got[0]], [q * [-1, 1, 1] for q in got[1]], [t[:, ::-1] for t in got[2]], got[3]]
                for layer, got in self.parts[name].items()}


def ring(u, power):
    """A soft rectangle. u = 0 looks ahead, 0.25 to the right."""
    s, c = np.sin(2 * pi * u), np.cos(2 * pi * u)
    k = (np.abs(s) ** power + np.abs(c) ** power) ** (-1 / power)
    return s * k, c * k


def ripples(count, spread):
    """Long soft folds that start and end anywhere."""
    waves = [(rng.uniform(0, 1), rng.uniform(0, 1), rng.uniform(0.10, 0.28), rng.uniform(*spread), rng.uniform(-0.6, 0.6), rng.uniform(0.6, 1)) for _ in range(count)]

    def at(u, t):
        out = 0
        for u0, t0, wide, tall, lean, high in waves:
            du = (u - u0 + 0.5) % 1 - 0.5
            dt = t - t0 - lean * du
            out = out + high * np.exp(-((du / wide) ** 2)) * (np.exp(-((dt / tall) ** 2)) - 0.5 * np.exp(-(((dt - 1.6 * tall) / (1.2 * tall)) ** 2)))
        return out

    return at


def torso(suit, layer, rows, power=2.35, bulge=lambda u, y, girth: 0, v=None, nu=112, nv=150, u=(0, 1)):
    """Rows: height, half width, half depth, middle ahead."""
    at = keys(rows)
    lo, hi = (rows[0][0], rows[-1][0]) if v is None else v

    def f(uu, vv):
        y = lo + (hi - lo) * vv
        k = at(y)
        s, c = ring(uu, power)
        g = bulge(uu, y, k[..., 0])
        return np.stack([s * (k[..., 0] + g), y, k[..., 2] + c * (k[..., 1] + g)], -1)

    suit.sheet(layer, f, nu, nv, u=u, outward=[0, (lo + hi) / 2, 0] if u != (0, 1) else None)


def limb(suit, layer, a, b, rows, power=2.1, bulge=lambda u, s: 0, span=None, nu=56, nv=70, ahead=(0, 0, 1)):
    """From joint a to b. Rows: metres from a, half width, half depth, shift ahead."""
    a, b = np.asarray(a), np.asarray(b)
    d = unit(b - a)
    z = unit(np.asarray(ahead, float) - d * np.dot(ahead, d))
    x = np.cross(z, -d)
    x *= np.sign(x[0]) if x[0] else 1
    at = keys(rows)
    lo, hi = (rows[0][0], rows[-1][0]) if span is None else span

    def f(uu, vv):
        s = lo + (hi - lo) * vv
        k = at(s)
        sx, sz = ring(uu, power)
        g = bulge(uu, s)
        return a + d * s[..., None] + x * (sx * (k[..., 0] + g))[..., None] + z * (k[..., 2] + sz * (k[..., 1] + g))[..., None]

    suit.sheet(layer, f, nu, nv)


def quilt(pitch, high, around=0, first=0.0):
    """Stuffed channels. The cloth gathers where the needle went through."""
    gather = [(int(k), p, a) for k, p, a in zip(rng.integers(11, 26, 7), rng.uniform(0, 1, 7), rng.uniform(0.4, 1, 7))]

    def at(u, s):
        q = (s - first) / pitch
        k = np.floor(q)
        t = q - k
        swell = np.maximum(0, 4 * t * (1 - t)) ** 0.46
        if around:
            w = (u * around + 0.5 * (k % 2)) % 1
            swell = swell * (0.55 + 0.45 * np.maximum(0, 4 * w * (1 - w)) ** 0.30)
        seam = np.exp(-(np.minimum(t, 1 - t) / 0.17) ** 2)
        crimp = sum(a * np.sin(2 * pi * (n * u + p + 0.37 * k)) for n, p, a in gather) / 4
        lazy = 0.16 * np.sin(2 * pi * (2 * u + 0.23 * k)) + 0.10 * np.sin(2 * pi * (5 * u + 0.41 * k))
        return high * (swell * (1 + lazy) + 0.17 * seam * crimp - 0.5)

    return at


def cuff(suit, layer, a, b, s0, s1, wide, deep, shift=0.0, r=0.004, power=2.1, nu=56, ahead=(0, 0, 1), swell=0.0):
    """A band round a limb, with rounded edges and a little belly."""
    rows = [(s0, wide - r, deep - r, shift), (s0 + r * 0.35, wide - r * 0.3, deep - r * 0.3, shift), (s0 + r, wide, deep, shift),
            ((s0 + s1) / 2, wide + swell, deep + swell, shift), (s1 - r, wide, deep, shift), (s1 - r * 0.35, wide - r * 0.3, deep - r * 0.3, shift), (s1, wide - r, deep - r, shift)]
    limb(suit, layer, a, b, rows, power, nu=nu, nv=22, ahead=ahead)


def foot(suit, layer, rows, power=2.6, bulge=lambda u, y: 0, nu=72, nv=60, span=None):
    """Rows: height, half width, half length, middle ahead, middle to the side."""
    at = keys(rows)
    lo, hi = (rows[0][0], rows[-1][0]) if span is None else span

    def f(uu, vv):
        y = lo + (hi - lo) * vv
        k = at(y)
        s, c = ring(uu, power)
        g = bulge(uu, y)
        # The ball of the foot is wider than the heel.
        flare = 1 + 0.10 * np.clip(c, -1, 1) * smooth(y, 0.20, 0.08)
        return np.stack([k[..., 3] + s * (k[..., 0] * flare + g), y, k[..., 2] + c * (k[..., 1] + g)], -1)

    suit.sheet(layer, f, nu, nv)


def cap(suit, layer, middle, x, z, up, high=0.0, n=40):
    """Closes a sole or the end of a sleeve."""
    middle, x, z, up = map(np.asarray, (middle, x, z, up))

    def f(u, v):
        s, c = ring(u, 2.6)
        return middle + (v * s)[..., None] * x + (v * c)[..., None] * z + ((1 - v * v) * high)[..., None] * up

    suit.sheet(layer, f, n, 6, outward=middle - up)


# ------------------------------------------------------------------ cabin suit


def cabin():
    """Thin and close, for whoever sits in it all day. The hood lies rolled in the collar."""
    s = Suit()
    s.on("Chest")
    soft = ripples(26, (0.018, 0.045))
    body = [(0.800, 0.108, 0.080, -0.004), (0.822, 0.146, 0.108, -0.006), (0.870, 0.168, 0.124, -0.010), (0.930, 0.166, 0.120, -0.008), (0.995, 0.148, 0.108, -0.002),
            (1.050, 0.144, 0.106, 0.002), (1.130, 0.156, 0.114, 0.004), (1.215, 0.178, 0.123, 0.003), (1.285, 0.200, 0.119, -0.002), (1.330, 0.224, 0.100, -0.008),
            (1.358, 0.219, 0.084, -0.012), (1.380, 0.182, 0.076, -0.013), (1.398, 0.138, 0.077, -0.010), (1.416, 0.103, 0.082, -0.006), (1.430, 0.092, 0.084, -0.005)]

    def drape(u, y, girth):
        slack = 0.35 + 0.9 * np.exp(-((y - 0.99) / 0.05) ** 2) + 0.8 * np.exp(-((y - 0.86) / 0.05) ** 2) + 0.6 * np.exp(-((y - 1.27) / 0.05) ** 2) * np.abs(np.sin(2 * pi * u)) ** 2
        return 0.0052 * slack * soft(u, (y - 0.80) / 0.6)

    # The orange yoke crosses beneath the harness and meets both sleeve caps.
    torso(s, "SuitShell", body, 2.25, drape, (body[0][0], 1.290), nv=117)
    torso(s, "CabinYoke", body, 2.25, drape, (1.290, body[-1][0]), nv=33)
    # Darker stretch cloth along the flanks and down the back, where the body bends.
    side = lambda u, y, g: drape(u, y, g) + 0.0016
    for k in (0.25, 0.75):
        torso(s, "SuitFlex", body, 2.25, side, (0.85, 1.29), 14, 90, (k - 0.060, k + 0.060))
    torso(s, "SuitFlex", body, 2.25, side, (0.96, 1.33), 16, 80, (0.45, 0.55))

    # A slanting zip from the collar to the hip, under a flap.
    at = keys(body)

    def front(u, y, lift):
        k = at(np.asarray(y, float))
        sx, c = ring(np.asarray(u, float), 2.25)
        g = drape(np.asarray(u, float), np.asarray(y, float), 0) + lift
        return np.stack([sx * (k[..., 0] + g), np.asarray(y, float), k[..., 2] + c * (k[..., 1] + g)], -1)

    line = keys([(0, 1.368, 0.050), (0.4, 1.24, 0.022), (0.75, 1.09, 0.004), (1, 0.985, 0.0)])

    def flap(u, v):
        k = line(v)
        return front(k[..., 1] + (u - 0.5) * 0.034, k[..., 0], 0.0030 + 0.0026 * np.maximum(0, 1 - (2 * u - 1) ** 6))

    s.sheet("SuitFlex", flap, 12, 90, outward=[0, 1.1, 0])
    s.sheet("Black", lambda u, v: front(line(v)[..., 1] + 0.0185 + (u - 0.5) * 0.005, line(v)[..., 0], 0.0034), 3, 90, outward=[0, 1.1, 0])
    s.box("Steel", front(0.050, 1.345, 0.008), (0.005, 0.011, 0.0025), 0.002)
    # A thin harness over both shoulders to a flat belt. It fits under the straps of a seat.
    for q in (1, -1):
        def strap(u, v, q=q):
            y = 0.99 + 0.375 * v
            return front(q * (0.105 - 0.018 * v) + (u - 0.5) * (0.042 - 0.01 * v), y, 0.0042 + 0.0014 * np.maximum(0, 1 - (2 * u - 1) ** 8))
        s.sheet("Bone", strap, 10, 60, outward=[0, 1.1, 0])
        def back(u, v, q=q):
            y = 0.99 + 0.375 * v
            return front(0.5 + q * (0.075 + 0.02 * v) + (u - 0.5) * 0.04, y, 0.0042)
        s.sheet("Bone", back, 10, 60, outward=[0, 1.1, 0])
        m = front(q * 0.096, 1.168, 0.009)
        s.box("DarkSteel", m, (0.021, 0.014, 0.005), 0.003)
        s.box("Black", m + [0, 0, 0.004], (0.013, 0.006, 0.004), 0.002)
    belt = [(0.968, 0.1600, 0.1200, -0.004), (0.971, 0.1622, 0.1222, -0.004), (1.004, 0.1580, 0.1185, -0.002), (1.007, 0.1558, 0.1163, -0.002)]
    torso(s, "Bone", belt, 2.25, nv=12, nu=90)
    s.box("DarkSteel", [0, 0.988, 0.124], (0.030, 0.021, 0.006), 0.005)
    s.box("Orange", [0, 0.988, 0.129], (0.012, 0.011, 0.004), 0.003)
    # Four flat pouches on the belt. That is all there is to put things in.
    for u0 in (0.115, 0.205):
        for q in (1, -1):
            p = front(q * u0, 0.944, 0.018)
            n = unit(p * [1, 0, 1])
            turn = np.stack([np.cross([0, 1, 0], n), [0, 1, 0], n], 1)
            s.box("SuitFlex", p, (0.030, 0.045, 0.017), 0.012, turn)
            s.box("Bone", p + n * 0.012 + [0, 0.026, 0], (0.0305, 0.017, 0.0072), 0.006, turn)
            s.box("DarkSteel", p + n * 0.0195 + [0, 0.014, 0], (0.006, 0.004, 0.0018), 0.0015, turn)
    # The small bottle for four minutes, flat between the shoulder blades, and its regulator.
    s.box("HullDark", [0, 1.205, -0.146], (0.098, 0.112, 0.024), 0.020)
    s.box("Ivory", [0, 1.215, -0.166], (0.078, 0.080, 0.012), 0.010)
    for x in (-0.034, 0.034):
        s.lathe("DarkSteel", np.array([x, 1.312, -0.146]), [0, 1, 0], [(0, 0.014), (0.012, 0.014), (0.012, 0.009), (0.022, 0.009), (0.022, 0)], 20)
    s.hose("Rubber", [(0.034, 1.332, -0.146), (0.050, 1.368, -0.136), (0.086, 1.387, -0.092), (0.098, 1.376, -0.022), (0.092, 1.330, 0.066), (0.084, 1.292, 0.110)], 0.0075, ribs=0.0008)
    s.lathe("DarkSteel", np.array([0.084, 1.286, 0.108]), [0.1, 0, 1], [(-0.004, 0.018), (0.009, 0.018), (0.011, 0.016), (0.011, 0)])
    s.lathe("Orange", np.array([0.085, 1.286, 0.119]), [0.1, 0, 1], [(0, 0.0095), (0.005, 0.0095), (0.0062, 0.008), (0.0062, 0)], 22)

    s.on("NeckRing")
    # A soft collar that holds the hood rolled up. It stands open at the throat.
    lump = ripples(18, (0.05, 0.12))

    def roll(u, v):
        a = 2 * pi * v
        lift = 0.012 * (0.5 - 0.5 * np.cos(2 * pi * u))
        fat = (0.0255 + 0.0055 * (0.5 - 0.5 * np.cos(2 * pi * u))) * (1 + 0.16 * lump(u, v))
        rx, rz = 0.0985, 0.1010
        mx, mz = np.sin(2 * pi * u), np.cos(2 * pi * u)
        r = fat * np.cos(a)
        return np.stack([mx * (rx + r), 1.4420 + lift + 1.15 * fat * np.sin(a), -0.006 + mz * (rz + r)], -1)

    mid = np.linspace(0, 1, 97)
    s.sheet("SuitFlex", roll, 96, 28, outward=np.stack([0.0985 * np.sin(2 * pi * mid), np.full(97, 1.448), -0.006 + 0.101 * np.cos(2 * pi * mid)], -1)[:, None])
    s.sheet("SuitShell", lambda u, v: np.stack([np.sin(2 * pi * u) * (0.098 + 0.012 * v), 1.398 + 0.034 * v, -0.008 + np.cos(2 * pi * u) * (0.092 + 0.018 * v)], -1), 72, 6)
    # Its ring is a flat wire, with the colour of the crew.
    s.sheet("Orange", lambda u, v: np.stack([np.sin(2 * pi * u) * (0.1205 + 0.0035 * np.sin(2 * pi * v)), 1.4260 + 0.012 * (0.5 - 0.5 * np.cos(2 * pi * u)) + 0.0045 * np.cos(2 * pi * v),
                                              -0.006 + np.cos(2 * pi * u) * (0.1235 + 0.0035 * np.sin(2 * pi * v))], -1), 96, 10,
            outward=np.stack([0.1205 * np.sin(2 * pi * mid), 1.4260 + 0.012 * (0.5 - 0.5 * np.cos(2 * pi * mid)), -0.006 + 0.1235 * np.cos(2 * pi * mid)], -1)[:, None])

    s.on("SuitHelmet")
    # The hood blown up: soft cloth with a seam over the crown and a wide window for the whole face.
    # The head of the man has to fit, hair and nose too, see Face in ManModel.cs.
    def bubble(u, v, grow=0.0):
        t = pi * (0.985 - 0.985 * v) * 0.80
        c, r = np.cos(t), np.sin(t)
        x, z = np.sin(2 * pi * u), np.cos(2 * pi * u)
        y = 1.568 + 0.170 * c
        neck = smooth(y, 1.475, 1.425)
        wide = 0.1420 * r * (1 - 0.13 * neck)
        deep = 0.1600 * r * (1 - 0.15 * neck)
        puff = 0.0022 * np.cos(2 * pi * u * 8) * r + grow
        return np.stack([x * (wide + puff), y + grow * c, 0.004 + z * (deep + puff)], -1)

    # The window is a soft rectangle, 1 at its edge. Cloth and lining leave it open.
    wide, low, tall = 0.23, 0.435, 0.285

    def pane(around, out, grow):
        x, y = ring(around, 5)
        return bubble(wide * x * out, low + tall * y * out, grow)

    def window(u, v):
        return (np.abs(((u + 0.5) % 1 - 0.5) / wide) ** 5 + np.abs((v - low) / tall) ** 5) < 1

    middle = [0, 1.568, 0]
    s.sheet("SuitShell", bubble, 128, 88, hole=window)
    s.sheet("SuitFlex", lambda u, v: bubble(u, v, -0.0025), 128, 88, inside=True, hole=window)
    s.sheet("Rubber", lambda u, v: pane(u, 0.97 + 0.15 * v, 0.0008 + 0.0046 * np.sqrt(np.maximum(0, np.sin(pi * v)))), 128, 10, outward=middle)
    s.sheet("Shield", lambda u, v: pane(u, v, 0.0020), 96, 28, outward=middle)
    s.sheet("SuitFlex", lambda u, v: bubble(0.5 + (u - 0.5) * 0.045, 0.06 + 0.92 * v, 0.0016), 6, 60, outward=[0, 1.56, 0])

    # Limbs, the right ones first.
    s.on("RightArm")
    fold = ripples(20, (0.05, 0.12))
    arm = [(-0.036, 0.012, 0.014, -0.004), (-0.030, 0.028, 0.034, -0.004), (-0.012, 0.046, 0.055, -0.002), (0.016, 0.0590, 0.0680, 0.002), (0.050, 0.0630, 0.0710, 0.003), (0.100, 0.0590, 0.0650, 0.003),
           (0.190, 0.0525, 0.0565, 0.001), (0.262, 0.0510, 0.0530, 0), (0.300, 0.0505, 0.0520, 0), (0.330, 0.036, 0.036, 0)]
    give = lambda u, t: 0.0050 * (0.45 + 1.0 * np.exp(-((t - 0.275) / 0.045) ** 2) + 0.7 * np.exp(-((t - 0.02) / 0.05) ** 2)) * fold(u, t / 0.30)
    # Hide the change of cloth under the crew band.
    limb(s, "CabinYoke", SHOULDER, ELBOW, arm, 2.05, give, (arm[0][0], 0.110), nv=34)
    limb(s, "SuitShell", SHOULDER, ELBOW, arm, 2.05, give, (0.110, arm[-1][0]), nv=50)
    cuff(s, "Wool", SHOULDER, ELBOW, 0.098, 0.126, 0.0632, 0.0692, 0.003, 0.003, 2.05)
    limb(s, "SuitFlex", SHOULDER, ELBOW, [(t, a + 0.0018, b + 0.0018, c) for t, a, b, c in arm], 2.05, give, (0.225, 0.312), nv=40)
    s.on("RightForearm")
    fold2 = ripples(20, (0.05, 0.12))
    fore = [(-0.050, 0.030, 0.030, 0), (-0.032, 0.047, 0.048, 0), (0, 0.0520, 0.0535, 0), (0.060, 0.0510, 0.0525, 0), (0.150, 0.0430, 0.0430, 0), (0.215, 0.0375, 0.0365, 0), (0.262, 0.0360, 0.0350, 0)]
    give2 = lambda u, t: 0.0042 * (0.45 + 1.1 * np.exp(-((t - 0.01) / 0.045) ** 2) + 0.7 * np.exp(-((t - 0.22) / 0.03) ** 2)) * fold2(u, t / 0.26)
    limb(s, "SuitShell", ELBOW, WRIST, fore, 2.05, give2, ahead=(0, 1, 0.3))
    cuff(s, "SuitFlex", ELBOW, WRIST, 0.226, 0.268, 0.0400, 0.0390, 0, 0.004, ahead=(0, 1, 0.3), swell=0.0012)
    cuff(s, "Black", ELBOW, WRIST, 0.240, 0.246, 0.0420, 0.0410, 0, 0.0015, ahead=(0, 1, 0.3))
    s.on("RightLeg")
    fold3 = ripples(28, (0.04, 0.09))
    leg = [(-0.055, 0.020, 0.024, 0), (-0.030, 0.062, 0.082, 0), (0.010, 0.082, 0.104, -0.004), (0.080, 0.0835, 0.1015, 0.002), (0.200, 0.0745, 0.0850, 0.006), (0.310, 0.0650, 0.0690, 0.004),
           (0.395, 0.0610, 0.0650, 0.002), (0.425, 0.0600, 0.0620, 0), (0.450, 0.038, 0.040, 0)]
    give3 = lambda u, t: 0.0062 * (0.40 + 1.0 * np.exp(-((t - 0.38) / 0.055) ** 2) + 0.8 * np.exp(-((t - 0.05) / 0.06) ** 2)) * fold3(u, t / 0.40)
    limb(s, "SuitShell", HIP, KNEE, leg, 2.1, give3, nu=64, nv=100)
    limb(s, "SuitFlex", HIP, KNEE, [(t, a + 0.0018, b + 0.0018, c) for t, a, b, c in leg], 2.1, give3, (0.330, 0.432), nu=64, nv=40)
    s.on("RightShin")
    fold4 = ripples(26, (0.04, 0.10))
    shin = [(-0.055, 0.030, 0.032, 0), (-0.034, 0.050, 0.052, 0), (0, 0.0600, 0.0620, 0), (0.070, 0.0610, 0.0680, -0.010), (0.140, 0.0575, 0.0660, -0.014), (0.230, 0.0470, 0.0500, -0.008), (0.262, 0.0420, 0.0440, -0.004), (0.325, 0.036, 0.038, 0)]
    give4 = lambda u, t: 0.0050 * (0.40 + 1.0 * np.exp(-((t - 0.02) / 0.05) ** 2) + 1.0 * np.exp(-((t - 0.26) / 0.04) ** 2)) * fold4(u, t / 0.32)
    limb(s, "SuitShell", KNEE, ANKLE, shin, 2.1, give4, nu=64, nv=84)
    # A knee pad sewn on, thin enough to sit in.
    def pad(u, v):
        a, b = (u - 0.5) * 0.30, 0.004 + 0.092 * v
        lift = 0.0085 + 0.0055 * np.maximum(0, 1 - (2 * u - 1) ** 4) ** 0.5 * np.maximum(0, 1 - (2 * v - 1) ** 4) ** 0.5
        d = unit(ANKLE - KNEE)
        z = unit(np.array([0, 0, 1]) - d * d[2])
        x = np.array([1, 0, 0]) - d * d[0]
        k = keys(shin)(b)
        sx, sz = ring(a, 2.1)
        return KNEE + d * b[..., None] + x * (sx * (k[..., 0] + lift))[..., None] + z * (k[..., 2] + sz * (k[..., 1] + lift))[..., None]
    s.sheet("Rubber", pad, 24, 16, outward=KNEE)
    s.on("RightBoot")
    x = 0.156
    boot = [(0.020, 0.0430, 0.1240, 0.056, x), (0.045, 0.0435, 0.1230, 0.056, x), (0.066, 0.0415, 0.1160, 0.051, x), (0.090, 0.0390, 0.0980, 0.036, x), (0.120, 0.0405, 0.0720, 0.012, x), (0.155, 0.0450, 0.0560, 0.004, x),
            (0.205, 0.0520, 0.0560, 0.004, x), (0.228, 0.0530, 0.0565, 0.004, x)]
    crease = lambda u, y: 0.0018 * np.sin((y - 0.12) * 260 + 2 * np.cos(2 * pi * u)) * np.exp(-((y - 0.125) / 0.026) ** 2)
    foot(s, "SuitFlex", boot, 2.35, crease)
    sole = [(0.0, 0.0455, 0.1265, 0.056, x), (0.004, 0.0475, 0.1290, 0.056, x), (0.022, 0.0470, 0.1285, 0.056, x), (0.026, 0.0445, 0.1255, 0.056, x)]
    foot(s, "Rubber", sole, 2.45, nv=12)
    cap(s, "Rubber", [x, 0, 0.056], [0.046, 0, 0], [0, 0, 0.127], [0, -1, 0])
    foot(s, "Black", [(0.222, 0.0545, 0.0585, 0.004, x), (0.226, 0.0565, 0.0605, 0.004, x), (0.240, 0.0565, 0.0605, 0.004, x), (0.245, 0.0540, 0.0580, 0.004, x)], 2.2, nv=10)
    cap(s, "SuitFlex", [x, 0.236, 0.004], [0.054, 0, 0], [0, 0, 0.058], [0, 1, 0])
    for y, z in ((0.098, 0.072), (0.128, 0.052)):
        s.box("Bone", [x, y + 0.010, z + 0.013], (0.040, 0.0045, 0.013), 0.004, np.array([[1, 0, 0], [0, 0.85, 0.52], [0, -0.52, 0.85]]))
    s.mirror()
    return s


# ------------------------------------------------------------ everyday clothes


def clothes():
    """What a pilot works in where the air is good: a canvas jacket over a knitted shirt, trousers,
    laced boots, a belt and a day pack. The hands, the neck and the head are the man's own (PilotBody.cs),
    so every opening turns in and runs on past the edge that one can see."""
    s = Suit()
    s.on("Chest")
    soft, loose = ripples(26, (0.018, 0.045)), ripples(30, (0.020, 0.050))

    def ride(rows, power, drape):
        """A point on a shell: where round it, how high, how far off the cloth."""
        at = keys(rows)

        def on(u, y, lift=0.0):
            u, y = np.broadcast_arrays(np.asarray(u, float), np.asarray(y, float))
            k = at(y)
            sx, c = ring(u, power(y) if callable(power) else power)
            g = drape(u, y) + lift
            return np.stack([sx * (k[..., 0] + g), y, k[..., 2] + c * (k[..., 1] + g)], -1)

        return on

    def out(on, u, y):
        n = np.cross(on(u + 1e-3, y) - on(u - 1e-3, y), on(u, y + 1e-3) - on(u, y - 1e-3))
        n = unit(n)
        return n if np.dot(n, on(u, y) - [0, y, 0]) > 0 else -n

    def frame(n):
        x = unit(np.cross([0, 1, 0], n))
        return np.stack([x, np.cross(n, x), n], 1)

    def patch(layer, on, u, y, thick=0.0030, sag=0.0, nu=22, nv=22, puff=0.0, curve=0.0, base=0.0):
        """A piece sewn on, with a rolled edge all round."""
        def f(a, b):
            edge = np.minimum(1, 9 * np.minimum(np.minimum(a, 1 - a), np.minimum(b, 1 - b)))
            high = base - 0.0015 + (thick + 0.0015) * np.sqrt(np.maximum(0, 1 - (1 - edge) ** 2)) + puff * 16 * a * (1 - a) * b * (1 - b)
            dip = curve * (1 - (2 * a - 1) ** 2) * (1 - b)
            return on(u[0] + (u[1] - u[0]) * a, y[0] + (y[1] - y[0]) * b - dip + sag * a, high)
        s.sheet(layer, f, nu, nv, outward=[0, sum(y) / 2, 0])

    def stitch(on, points, lift, wide=0.0011):
        """Thread laid along a line of (u, height)."""
        way = keys([(t, *p) for t, p in zip(np.linspace(0, 1, len(points)), points)])
        def f(a, b):
            k = way(b)
            d = way(np.clip(b + 0.01, 0, 1)) - way(np.clip(b - 0.01, 0, 1))
            d = d / np.maximum(1e-9, np.hypot(d[..., 0] * 1.1, d[..., 1]))[..., None]
            off = (a - 0.5) * wide
            return on(k[..., 0] - off * d[..., 1] / 1.1, k[..., 1] + off * d[..., 0] * 1.1, lift + 0.0004 * np.sin(pi * a))
        s.sheet("Bone", f, 2, 44, outward=[0, points[0][1], 0])

    # Trousers up to the waist.
    seat = [(0.800, 0.108, 0.080, -0.004), (0.822, 0.147, 0.110, -0.006), (0.870, 0.170, 0.127, -0.010), (0.930, 0.168, 0.122, -0.008), (0.985, 0.157, 0.114, -0.003), (1.020, 0.150, 0.110, 0)]
    slack = lambda u, y: 0.0050 * (0.35 + 0.9 * np.exp(-((y - 0.865) / 0.035) ** 2)) * soft(u, (y - 0.80) / 0.6)
    hips = ride(seat, 2.25, slack)
    torso(s, "Trouser", seat, 2.25, lambda u, y, g: slack(u, y), nu=72, nv=40)
    stitch(hips, [(0.0, 0.955), (0.0, 0.90), (0.004, 0.845)], 0.0015, 0.0016)
    for q in (1, -1):
        # The mouth of a slanting pocket.
        stitch(hips, [(q * 0.115, 0.952), (q * 0.150, 0.915), (q * 0.195, 0.893)], 0.0016, 0.0030)
        patch("Trouser", hips, (0.5 + q * 0.035, 0.5 + q * 0.125), (0.840, 0.915), 0.0026, curve=0.008)
        stitch(hips, [(0.5 + q * 0.037, 0.909), (0.5 + q * 0.123, 0.909)], 0.0030)

    # A leather belt with a plain steel buckle, in its loops, and what hangs on it.
    belt = [(0.944, 0.1675, 0.1235, -0.006), (0.947, 0.1715, 0.1270, -0.006), (0.965, 0.1705, 0.1262, -0.005), (0.982, 0.1672, 0.1235, -0.003), (0.985, 0.1630, 0.1195, -0.003)]
    torso(s, "Leather", belt, 2.25, nv=14, nu=100)
    strap = ride([(0.940, 0.1715, 0.1270, -0.006), (0.965, 0.1705, 0.1262, -0.005), (0.990, 0.1665, 0.1230, -0.003)], 2.25, lambda u, y: 0 * u)
    m = strap(0.0, 0.9645, 0.0035)
    for dx, dy, hx, hy in ((0, 0.0215, 0.029, 0.0035), (0, -0.0215, 0.029, 0.0035), (0.0265, 0, 0.0035, 0.025), (-0.0265, 0, 0.0035, 0.025)):
        s.box("Steel", m + [dx, dy, 0], (hx, hy, 0.0030), 0.0024)
    s.box("Steel", m + [0.010, 0, 0.0020], (0.018, 0.0022, 0.0020), 0.0015)
    patch("Leather", strap, (0.018, 0.090), (0.9465, 0.9815), 0.0030)
    for k in range(3):
        p = strap(0.040 + 0.014 * k, 0.9645, 0.0030)
        s.lathe("Black", p, out(strap, 0.040 + 0.014 * k, 0.9645), [(0, 0.0022), (0.0005, 0.0016), (0.0005, 0)], 10)
    for u in (0.105, 0.245, 0.395, 0.605, 0.755, 0.895):
        patch("Trouser", strap, (u - 0.008, u + 0.008), (0.938, 0.991), 0.0042, nu=6, nv=18)
    for u, wide, tall in ((0.170, 0.034, 0.040), (0.318, 0.027, 0.034), (0.682, 0.027, 0.034), (0.830, 0.034, 0.040)):
        p, n = strap(u, 0.938, 0.019), out(strap, u, 0.960)
        turn = frame(unit(n * [1, 0, 1]))
        s.box("Leather", p, (wide, tall, 0.0165), 0.011, turn, n=6)
        s.box("Leather", p + turn @ [0, tall * 0.48, 0.0035], (wide + 0.0016, tall * 0.56, 0.0165), 0.010, turn, n=6)
        s.box("Bone", p + turn @ [0, tall * 0.10, 0.0200], (wide * 0.80, 0.0006, 0.0006), 0.0005, turn, n=2)
        s.lathe("Steel", p + turn @ [0, tall * 0.02 + 0.006, 0.0190], turn[:, 2], [(0, 0.0052), (0.0016, 0.0050), (0.0026, 0.0036), (0.0028, 0)], 18)

    # The shirt shows in the open neck. Its band follows the slope of the shoulders.
    inner = [(1.200, 0.170, 0.116, 0.002), (1.285, 0.194, 0.116, -0.002), (1.330, 0.210, 0.097, -0.008), (1.358, 0.200, 0.083, -0.011), (1.380, 0.172, 0.077, -0.010), (1.402, 0.141, 0.074, -0.007),
             (1.425, 0.121, 0.0715, -0.004), (1.440, 0.110, 0.0700, -0.003), (1.455, 0.094, 0.0660, -0.003), (1.468, 0.077, 0.0610, -0.003), (1.484, 0.065, 0.0560, -0.004)]
    shirt = ride(inner, 2.1, lambda u, y: 0.0016 * np.exp(-((y - 1.36) / 0.06) ** 2) * soft(u, (y - 1.0) / 0.5))
    neck = lambda u: 1.458 - 0.022 * np.cos(2 * pi * u)
    s.sheet("Shirt", lambda u, v: shirt(u, 1.200 + (neck(u) - 1.200) * v), 72, 26)

    def band(u, v):
        a = 2 * pi * v
        p = shirt(u, neck(u))
        x = unit(p * [1, 0, 1] + [0, 0, 0.003])
        rib = 1 + 0.07 * np.cos(2 * pi * 84 * u)
        return p + x * (0.0046 * rib * np.cos(a))[..., None] + np.array([0, 1, 0]) * (0.0015 + 0.0100 * np.sin(a))[..., None]

    ringed = np.linspace(0, 1, 337)
    s.sheet("Shirt", band, 336, 10, outward=shirt(ringed, neck(ringed))[:, None] + [0, 0.0015, 0])

    def throat(u, v):
        """From the band down to the skin, so that nobody looks past the neck into the jacket."""
        p = shirt(u, neck(u))
        return p * np.stack([1 - 0.34 * v, 1 + 0 * v, 1 - 0.34 * v], -1) - np.array([0, 1, 0]) * (0.030 * v)[..., None]

    s.sheet("Shirt", throat, 72, 6, outward=[0, -1.0, 0])

    # The jacket: blouson cut, gathered on a band over the belt, open at the throat.
    shell = [(0.984, 0.1660, 0.1240, -0.003), (1.000, 0.1680, 0.1260, -0.001), (1.022, 0.1690, 0.1265, 0.001), (1.046, 0.1740, 0.1315, 0.003), (1.080, 0.1730, 0.1300, 0.004), (1.130, 0.1740, 0.1290, 0.004),
             (1.215, 0.1900, 0.1330, 0.002), (1.285, 0.2080, 0.1280, -0.003), (1.330, 0.2290, 0.1080, -0.008), (1.358, 0.2260, 0.0940, -0.011), (1.380, 0.1970, 0.0880, -0.011), (1.402, 0.1560, 0.0835, -0.008),
             (1.425, 0.1330, 0.0800, -0.005), (1.440, 0.1200, 0.0780, -0.004), (1.455, 0.1060, 0.0755, -0.004), (1.480, 0.0830, 0.0700, -0.004)]

    def folds(u, y):
        gather = np.exp(-((y - 1.046) / 0.018) ** 2)
        give = 0.30 + 1.0 * np.exp(-((y - 1.075) / 0.045) ** 2) + 0.6 * np.exp(-((y - 1.27) / 0.05) ** 2) * np.abs(np.sin(2 * pi * u)) ** 2
        quiet = smooth(y, 1.030, 1.050) * (1 - 0.8 * smooth(y, 1.36, 1.41))
        return quiet * (0.0060 * give * loose(u, (y - 0.98) / 0.45) + 0.0016 * gather * np.sin(2 * pi * 31 * u + 2 * np.sin(2 * pi * 3 * u)))

    # Squarer at the armholes, where it has to be as deep as the sleeve that is set in.
    coat = ride(shell, lambda y: 2.2 + 1.5 * smooth(y, 1.20, 1.30) * (1 - smooth(y, 1.365, 1.42)), folds)
    brim = lambda u: 1.449 - 0.021 * np.cos(2 * pi * u)
    # Half the width of the opening, as a part of the way round.
    gape = lambda y: 0.0035 + 0.120 * smooth(y, 1.300, 1.480) ** 0.9
    low = 0.986

    def cloth(u, v, lift=0.0):
        y = low + (brim(0.5 * u) - low) * v
        w = gape(y)
        return coat(w + (1 - 2 * w) * u, y, lift)

    # Seen from in front the brim is that of the edge, so both fronts end level.
    def body(u, v, lift=0.0):
        y = low + (brim(u) - low) * v
        w = gape(y)
        return coat(w + (1 - 2 * w) * u, y, lift)

    s.sheet("SuitShell", body, 104, 96, outward=[0, 1.2, 0])
    # The facing turns in along both fronts.
    for q in (0, 1):
        def facing(u, v, q=q):
            y = low + (brim(q) - low) * v
            w = gape(y) + 0.030 * u
            return coat(w if q == 0 else 1 - w, y, -0.0050 * np.minimum(1, 4 * u))
        s.sheet("SuitFlex", facing, 8, 90, outward=[0, 1.2, 0.5])
        edge = np.linspace(low, brim(0), 40)
        s.hose("SuitShell", coat(np.abs(q - gape(edge)), edge, -0.0016), 0.0027, 10)
        stitch(coat, [(abs(q - gape(y) - 0.0085), y) for y in np.linspace(1.03, 1.415, 14)], 0.0008)
    # The zip, closed to the breastbone, with its pull.
    s.sheet("Black", lambda u, v: coat((u - 0.5) * 0.016, 0.992 + 0.312 * v, -0.0022), 4, 60, outward=[0, 1.1, 0])
    for i in range(84):
        s.box("DarkSteel", coat(0.0, 0.996 + 0.0038 * i, -0.0010), (0.0024, 0.0011, 0.0012), 0.0005, n=1)
    s.box("DarkSteel", coat(0.0, 1.312, 0.0016), (0.0042, 0.0065, 0.0022), 0.0018)
    s.box("Leather", coat(0.0, 1.292, 0.0030), (0.0036, 0.0150, 0.0014), 0.0012)
    # The waistband, ribbed like the cuffs of the shirt.
    waist = [(0.974, 0.1640, 0.1215, -0.004), (0.977, 0.1695, 0.1270, -0.004), (1.000, 0.1735, 0.1310, -0.001), (1.024, 0.1725, 0.1300, 0.001), (1.029, 0.1670, 0.1245, 0.001)]
    torso(s, "SuitFlex", waist, 2.2, lambda u, y, g: 0.0009 * np.cos(2 * pi * 110 * u), nu=440, nv=8, u=(0.0035, 0.9965))
    # A second layer over the shoulders, with two rows of thread.
    def yoke(u, v):
        a = 0.235 + 0.53 * u
        y0 = 1.292 - 0.016 * np.cos(4 * pi * (a - 0.25))
        return coat(a, y0 + (1.436 - y0) * v, 0.0024 * np.minimum(1, 14 * np.minimum(np.minimum(v, 1 - v), np.minimum(u, 1 - u))) - 0.0004)
    s.sheet("SuitFlex", yoke, 44, 26, outward=[0, 1.3, 0])
    for drop in (0.006, 0.011):
        stitch(coat, [(a, 1.292 - 0.016 * np.cos(4 * pi * (a - 0.25)) + drop) for a in np.linspace(0.25, 0.75, 15)], 0.0024)
    # Chest pockets with a flap and a press stud, clear of the straps of the pack.
    for q in (1, -1):
        u = sorted((q * 0.022, q * 0.088))
        patch("SuitShell", coat, u, (1.118, 1.222), 0.0036, puff=0.0040, curve=0.005)
        stitch(coat, [(u[0] + 0.005, 1.205), (u[0] + 0.005, 1.126), (u[0] + 0.009, 1.1205)], 0.0042)
        stitch(coat, [(u[1] - 0.005, 1.205), (u[1] - 0.005, 1.126), (u[1] - 0.009, 1.1205)], 0.0042)
        patch("SuitFlex", coat, (u[0] - 0.002, u[1] + 0.002), (1.196, 1.231), 0.0030, base=0.0042, curve=0.007)
        p, n = coat(q * 0.055, 1.2010, 0.0076), out(coat, q * 0.055, 1.2010)
        s.lathe("Steel", p, n, [(-0.002, 0.0054), (0.0012, 0.0052), (0.0022, 0.0038), (0.0024, 0)], 20)

    # A turned down collar. It stands round the neck, and its fall lies on the jacket.
    def collar(u, v, lift=0.0):
        w = gape(brim(0.0))
        a = w + (1 - 2 * w) * u
        near = np.exp(-((np.minimum(u, 1 - u)) / 0.12) ** 2)
        y = brim(a) - 0.004
        foot_ = coat(a, y, -0.001)
        x = unit(foot_ * [1, 0, 1] + [0, 0, 0.004])
        up = np.array([0, 1, 0])
        high = (0.031 - 0.011 * near)[..., None]
        end = coat(a + 0.020 * near * np.sign(0.5 - u), y - 0.030 - 0.036 * near, 0.0055)
        stand = np.clip(v / 0.34, 0, 1)[..., None]
        turn = pi * np.clip((v - 0.34) / 0.16, 0, 1)[..., None]
        fall = np.clip((v - 0.50) / 0.50, 0, 1)[..., None]
        top = foot_ + up * high * stand + x * (0.0035 * stand)
        over_ = top + up * (0.0045 * np.sin(turn)) + x * (0.0045 * (1 - np.cos(turn)))
        return over_ + (end - over_) * fall + x * (0.0050 * np.sin(pi * fall)) + (x * 0.8 + up * 0.6) * lift
    s.sheet("SuitFlex", collar, 110, 40, outward=[0, 1.40, 0])

    def flip(layer):
        """The last sheet is looked at from its other side."""
        got = s.parts[s.name][layer]
        got[1][-1] = -got[1][-1]
        got[2][-1] = got[2][-1][:, ::-1]

    s.sheet("SuitFlex", lambda u, v: collar(u, 0.46 + 0.54 * v, -0.0026), 110, 12, outward=[0, 1.40, 0])
    flip("SuitFlex")
    hem_ = np.linspace(0, 1, 60)
    s.hose("SuitFlex", collar(hem_, np.ones(60), -0.0013), 0.0021, 8)
    for q in (0.0, 1.0):
        s.hose("SuitFlex", collar(np.full(24, q), np.linspace(0.02, 1, 24), -0.0013), 0.0021, 8)

    # The day pack: canvas, a lid held by two leather straps, a pocket in front and a flask at the side.
    sack = ripples(22, (0.05, 0.12))
    middle = np.array([0, 1.188, -0.176])

    def bag(a, b, grow=0.0, half=(0.128, 0.158, 0.056), at=middle, power=5.0, sags=0.0045):
        """A stuffed block with round shoulders."""
        t = pi * (b - 0.5)
        sx, c = ring(a, power)
        flat = np.sign(np.sin(t)) * np.abs(np.sin(t)) ** 0.42
        wide = np.maximum(0, np.cos(t)) ** 0.42
        puff = sags * sack(a, b) * wide + grow
        belly = 1 + 0.05 * (1 - flat) * wide
        return np.stack([at[0] + sx * wide * (half[0] * belly + puff), at[1] + flat * (half[1] + grow), at[2] + c * wide * (half[2] * belly + puff)], -1)

    s.sheet("Canvas", bag, 76, 48, v=(0.002, 0.998))
    # The lid runs over the top and down the back.
    def lid(a, b):
        x = (2 * a - 1)
        way = keys([(0, 1.300, -0.126), (0.16, 1.338, -0.130), (0.30, 1.356, -0.150), (0.48, 1.358, -0.196), (0.60, 1.346, -0.226), (0.72, 1.318, -0.2385), (1.0, 1.246, -0.2445)])(b)
        rim = 1 - np.abs(x) ** 7
        rounder = 0.020 * np.abs(x) ** 5
        edge = np.minimum(1, 16 * (1 - b))
        return np.stack([x * 0.1335, way[..., 0] - rounder * (1 - smooth(b, 0.55, 0.75)) + 0.0020 * sack(a, b), way[..., 1] + rounder * smooth(b, 0.5, 0.75) + 0.0035 * (1 - edge) + 0.004 * (1 - rim) * 0], -1)
    s.sheet("Canvas", lid, 36, 40, outward=middle)
    for q in (1, -1):
        s.hose("Canvas", lid(np.full(18, 0.5 + q * 0.5), np.linspace(0.20, 1, 18)) + [0, -0.001, 0.0008], 0.0030, 8)
    s.hose("Leather", lid(np.linspace(0, 1, 16), np.ones(16)), 0.0030, 8)
    pocket = np.array([0, 1.120, -0.232])
    s.sheet("Canvas", lambda a, b: bag(a, b, half=(0.094, 0.066, 0.023), at=pocket, sags=0.003), 60, 32, v=(0.002, 0.998))
    s.box("Canvas", pocket + [0, 0.046, -0.014], (0.096, 0.022, 0.0115), 0.009, n=6)
    s.box("Leather", pocket + [0, 0.026, -0.0265], (0.096, 0.0016, 0.0016), 0.0014, n=3)
    for q in (1, -1):
        x = q * 0.064
        s.hose("Leather", [(x, 1.262, -0.2460), (x, 1.235, -0.2475), (x, 1.205, -0.2440), (x, 1.184, -0.2400)], 0.0026, 8)
        for y, z, tall in ((1.270, -0.2450, 0.034), (1.206, -0.2425, 0.030)):
            s.box("Leather", [x, y, z], (0.0105, tall, 0.0024), 0.0018, np.array([[1, 0, 0], [0, 0.998, -0.05], [0, 0.05, 0.998]]))
        for dx, dy, hx, hy in ((0, 0.0105, 0.0150, 0.0017), (0, -0.0105, 0.0150, 0.0017), (0.0135, 0, 0.0017, 0.012), (-0.0135, 0, 0.0017, 0.012)):
            s.box("Steel", [x + dx, 1.222 + dy, -0.2485], (hx, hy, 0.0017), 0.0013, n=3)
        s.box("Steel", [x, 1.222, -0.2500], (0.0012, 0.0110, 0.0012), 0.0009, n=2)
        # Sleeves for a flask, one of them full.
        s.lathe("Canvas", np.array([q * 0.146, 1.046, -0.184]), [0, 1, 0], [(0, 0), (0, 0.026), (0.006, 0.0325), (0.092, 0.0335), (0.096, 0.0345), (0.100, 0.0335), (0.100, 0.0300), (0.070, 0.0290)], 28)
    flask = np.array([0.146, 1.052, -0.184])
    s.lathe("Steel", flask, [0, 1, 0], [(0, 0.0270), (0.150, 0.0270), (0.160, 0.0255), (0.168, 0.0200), (0.170, 0.0180)], 32)
    s.lathe("Black", flask, [0, 1, 0], [(0.168, 0.0200), (0.170, 0.0212), (0.190, 0.0212), (0.1925, 0.0195), (0.1925, 0)], 28)
    s.hose("Leather", [(-0.030, 1.352, -0.160), (-0.022, 1.378, -0.160), (0.0, 1.386, -0.160), (0.022, 1.378, -0.160), (0.030, 1.352, -0.160)], 0.0052, 10)

    # Padded straps lie over the shoulders at one distance from the middle.
    def over(x, y0, y1, n=240):
        """The line that a strap takes across the jacket, from the chest over to the back."""
        line = []
        for front in (True, False):
            for y in np.linspace(y0 if front else y1, 1.449, n):
                u = np.linspace(0.0, 0.25, 260) if front else np.linspace(0.25, 0.5, 260)
                got = coat(u, np.full(260, y), 0.0)[:, 0]
                if got.max() < x:
                    continue
                k = np.argmin(np.abs(got - x))
                line.append((0 if front else 1, y if front else -y, *coat(u[k], y), *out(coat, u[k], y)))
        line.sort(key=lambda p: (p[0], p[1]))
        p = np.array([q[2:] for q in line])
        # Even steps, and no bumps from the folds below.
        for _ in range(60):
            p[1:-1] = 0.25 * p[:-2] + 0.5 * p[1:-1] + 0.25 * p[2:]
        d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
        t = np.linspace(0, d[-1], 40)
        return np.stack([np.interp(t, d, p[:, k]) for k in range(6)], 1)

    for q in (1, -1):
        line = over(0.128, 1.120, 1.300)
        way, face_ = (keys(np.column_stack([np.linspace(0, 1, len(line)), line[:, k : k + 3]])) for k in (0, 3))
        turned = np.array([q, 1, 1])

        def padded(a, b, wide=0.024, thick=0.0085, lift=0.0040, span=(0.0, 1.0)):
            b = span[0] + (span[1] - span[0]) * b
            d = unit(way(np.clip(b + 0.02, 0, 1)) - way(np.clip(b - 0.02, 0, 1)))
            n = face_(b)
            n = unit(n - d * np.sum(n * d, -1, keepdims=True))
            side = np.cross(n, d)
            sx, c = ring(a, 3.4)
            return (way(b) + side * (sx * wide * 0.5 * 1.7)[..., None] + n * (lift + c * thick * 0.5)[..., None]) * turned

        s.sheet("Canvas", padded, 24, 56, outward=(way(np.linspace(0, 1, 57)) * turned)[None])
        s.sheet("Leather", lambda a, b: padded(a, b, 0.0115, 0.0035, 0.0092), 16, 56, outward=(way(np.linspace(0, 1, 57)) * turned)[None])
        # The webbing below, its buckle, and round under the arm to the foot of the pack.
        n = unit(line[0, 3:] * turned)
        foot_, sit = line[0, :3] * turned + n * 0.0045, frame(n)
        s.box("Canvas", foot_ + sit @ [0, 0.002, 0], (0.0225, 0.009, 0.0060), 0.004, sit)
        s.box("DarkSteel", foot_ + sit @ [0, -0.018, 0.001], (0.0165, 0.0125, 0.0046), 0.003, sit)
        s.box("Black", foot_ + sit @ [0, -0.018, 0.0045], (0.0100, 0.0035, 0.0030), 0.002, sit)
        way_ = np.linspace(0.05, 0.25, 400)
        start = way_[np.argmin(np.abs(coat(way_, np.full(400, foot_[1]))[:, 0] - line[0, 0]))]
        under = keys([(0, start, foot_[1] - 0.030), (0.2, start + 0.020, 1.083), (0.55, 0.230, 1.078), (0.8, 0.300, 1.080), (1, 0.370, 1.084)])
        s.sheet("Bone", lambda a, b, q=q: coat(q * under(b)[..., 0], under(b)[..., 1] + (a - 0.5) * 0.021, 0.0062 + 0.0008 * np.sin(pi * a)), 6, 60, outward=[0, 1.07, 0])

    # Sleeves, the right one first. One has them before one's eyes all day.
    s.on("RightArm")
    fold = ripples(24, (0.05, 0.12))
    arm = [(-0.024, 0.001, 0.001, -0.004), (-0.021, 0.020, 0.025, -0.004), (-0.008, 0.037, 0.047, -0.002), (0.016, 0.0480, 0.0590, 0.001), (0.050, 0.0555, 0.0650, 0.002), (0.100, 0.0585, 0.0655, 0.003),
           (0.190, 0.0570, 0.0610, 0.001), (0.262, 0.0555, 0.0580, 0), (0.300, 0.0550, 0.0565, 0), (0.332, 0.040, 0.040, 0)]
    give = lambda u, t: 0.0062 * (0.40 + 1.1 * np.exp(-((t - 0.265) / 0.050) ** 2) ) * smooth(t, -0.01, 0.07) * fold(u, t / 0.30)
    limb(s, "SuitShell", SHOULDER, ELBOW, arm, 2.05, give, nu=60, nv=60)
    # The seam where the sleeve is set in, and the tab in the colour of the crew.
    cuff(s, "Wool", SHOULDER, ELBOW, 0.104, 0.126, 0.0652, 0.0708, 0.003, 0.003, 2.05, nu=64)
    for t in (0.1015, 0.1285):
        cuff(s, "SuitFlex", SHOULDER, ELBOW, t - 0.0022, t + 0.0022, 0.0654, 0.0712, 0.003, 0.0015, 2.05, nu=64)

    s.on("RightForearm")
    fold2 = ripples(26, (0.045, 0.11))
    fore = [(-0.050, 0.032, 0.032, 0), (-0.032, 0.050, 0.051, 0), (0, 0.0560, 0.0570, 0), (0.060, 0.0545, 0.0555, 0), (0.130, 0.0480, 0.0480, 0), (0.180, 0.0445, 0.0440, 0), (0.203, 0.0435, 0.0428, 0), (0.214, 0.0385, 0.0378, 0), (0.222, 0.0340, 0.0335, 0)]

    def give2(u, t):
        stack = 0.0050 * (0.40 + 1.1 * np.exp(-((t - 0.01) / 0.050) ** 2) + 0.9 * np.exp(-((t - 0.185) / 0.026) ** 2)) * fold2(u, t / 0.24)
        # Small pleats where the cloth is gathered into the cuff.
        return stack + 0.0012 * np.exp(-((t - 0.208) / 0.010) ** 2) * np.sin(2 * pi * 17 * u + np.sin(4 * pi * u))

    level = (0, 1, 0.3)
    limb(s, "SuitShell", ELBOW, WRIST, fore, 2.05, give2, nu=72, nv=88, ahead=level)
    along = unit(WRIST - ELBOW)
    rise = unit(np.asarray(level) - along * np.dot(level, along))
    side = np.cross(rise, -along)
    side = side * np.sign(side[0])

    def sleeve(u, t, lift=0.0):
        k = keys(fore)(t)
        sx, sz = ring(u, 2.05)
        g = give2(u, t) + lift
        return ELBOW + along * t[..., None] + side * (sx * (k[..., 0] + g))[..., None] + rise * (sz * (k[..., 1] + g))[..., None]

    # A patch on the elbow, sewn on with one row of thread.
    def elbow(a, b, lift=0.0030, grow=0.0):
        x, y = 2 * a - 1, 2 * b - 1
        x, y = x * np.sqrt(1 - y * y / 2), y * np.sqrt(1 - x * x / 2)
        rim = np.sqrt(np.clip(1 - (x * x + y * y) ** 4, 0, 1))
        return sleeve(0.5 + 0.17 * (1 + grow) * x, 0.022 + 0.062 * (1 + grow) * y, -0.0015 + (lift + 0.0015) * rim)
    s.sheet("SuitFlex", elbow, 32, 32, outward=ELBOW + along * 0.02)
    # The cuff is a buttoned band. It turns in round the wrist and ends in the dark.
    hem = [(0.202, 0.0375, 0.0370), (0.2055, 0.0415, 0.0410), (0.211, 0.0425, 0.0420), (0.238, 0.0414, 0.0408), (0.2435, 0.0406, 0.0400), (0.2460, 0.0390, 0.0384), (0.2435, 0.0374, 0.0368), (0.226, 0.0378, 0.0372), (0.190, 0.0395, 0.0390)]

    def turnup(rows, u, v, rib=0.0, lap=0.0):
        k = keys([(t, *r) for t, r in zip(np.linspace(0, 1, len(rows)), rows)])(v)
        sx, sz = ring(u, 2.05)
        g = rib * np.cos(2 * pi * 46 * u) + lap * smooth(u % 1, 0.10, 0.115) * (1 - smooth(u % 1, 0.24, 0.50)) * (v < 0.62)
        return ELBOW + along * k[..., 0, None] + side * (sx * (k[..., 1] + g))[..., None] + rise * (sz * (k[..., 2] + g))[..., None]

    def hemmed(layer, rows, nu, nv, **more):
        """Outside and lining of one band each find their own side."""
        turn_ = (len(rows) // 2 + 1) / (len(rows) - 1)
        line_ = ELBOW + along * 0.22
        s.sheet(layer, lambda u, v: turnup(rows, u, v * turn_, **more), nu, nv, outward=line_)
        got = s.parts[s.name][layer]
        s.sheet(layer, lambda u, v: turnup(rows, u, turn_ + (1 - turn_) * v, **more), nu, 8, outward=line_)
        # The lining faces the arm.
        got[1][-1] *= -1
        got[2][-1] = got[2][-1][:, ::-1]

    hemmed("SuitFlex", hem, 72, 30, lap=0.0016)
    stud = turnup(hem, np.array(0.145), np.array(0.36), lap=0.0016)
    away = unit(stud - ELBOW - along * np.dot(stud - ELBOW, along))
    s.lathe("Steel", stud, away, [(-0.002, 0.0060), (0.0012, 0.0058), (0.0024, 0.0044), (0.0020, 0.0030), (0.0020, 0)], 24)
    # A finger of the shirt below.
    hemmed("Shirt", [(0.220, 0.0354, 0.0348), (0.235, 0.0354, 0.0348), (0.250, 0.0350, 0.0342), (0.2530, 0.0344, 0.0336), (0.2545, 0.0332, 0.0324), (0.2530, 0.0321, 0.0313), (0.244, 0.0322, 0.0314), (0.205, 0.0345, 0.0340)], 138, 12, rib=0.0005)

    s.on("RightLeg")
    fold3 = ripples(28, (0.04, 0.09))
    leg = [(-0.055, 0.020, 0.024, 0), (-0.030, 0.063, 0.083, 0), (0.010, 0.0835, 0.1055, -0.004), (0.080, 0.0860, 0.1040, 0.002), (0.200, 0.0785, 0.0885, 0.006), (0.310, 0.0700, 0.0745, 0.004),
           (0.395, 0.0665, 0.0705, 0.002), (0.425, 0.0650, 0.0680, 0), (0.452, 0.042, 0.044, 0)]
    give3 = lambda u, t: 0.0066 * (0.40 + 1.0 * np.exp(-((t - 0.38) / 0.055) ** 2) + 0.8 * np.exp(-((t - 0.05) / 0.06) ** 2)) * fold3(u, t / 0.40)
    limb(s, "Trouser", HIP, KNEE, leg, 2.1, give3, nu=56, nv=72)

    def hull(a, b, rows, drape, power=2.1):
        """The same surface as limb, to sew things on."""
        d = unit(b - a)
        z = unit(np.array([0, 0, 1.0]) - d * d[2])
        x = np.cross(z, -d)
        x = x * np.sign(x[0])
        at = keys(rows)

        def on(u, t, lift=0.0):
            u, t = np.broadcast_arrays(np.asarray(u, float), np.asarray(t, float))
            k = at(t)
            sx, sz = ring(u, power)
            g = drape(u, t) + lift
            return a + d * t[..., None] + x * (sx * (k[..., 0] + g))[..., None] + z * (k[..., 2] + sz * (k[..., 1] + g))[..., None]

        return on, d

    thigh, down = hull(HIP, KNEE, leg, give3)

    def sewn(layer, on, u, t, thick, puff=0.0, base=0.0, nu=24, nv=24, axis=None):
        def f(a, b):
            edge = np.minimum(1, 9 * np.minimum(np.minimum(a, 1 - a), np.minimum(b, 1 - b)))
            return on(u[0] + (u[1] - u[0]) * a, t[0] + (t[1] - t[0]) * b, base - 0.0015 + (thick + 0.0015) * np.sqrt(np.maximum(0, 1 - (1 - edge) ** 2)) + puff * 16 * a * (1 - a) * b * (1 - b))
        s.sheet(layer, f, nu, nv, outward=axis)

    # A pocket on the thigh, its flap and two studs.
    sewn("Trouser", thigh, (0.155, 0.345), (0.165, 0.305), 0.0060, 0.0080, axis=HIP + down * 0.23)
    sewn("Trouser", thigh, (0.150, 0.350), (0.150, 0.196), 0.0034, base=0.0074, axis=HIP + down * 0.17)
    for u in (0.190, 0.310):
        p = thigh(u, 0.184, 0.0112)
        s.lathe("Steel", p, unit(p - HIP - down * 0.184), [(-0.002, 0.0052), (0.0012, 0.0050), (0.0022, 0.0036), (0.0024, 0)], 18)
    s.sheet("Bone", lambda a, b: thigh(0.252 + (a - 0.5) * 0.004, 0.02 + 0.125 * b, 0.0008), 2, 40, outward=HIP + down * 0.1)

    s.on("RightShin")
    fold4 = ripples(28, (0.04, 0.10))
    # Bloused over the top of the boot.
    shin = [(-0.055, 0.034, 0.036, 0), (-0.034, 0.055, 0.057, 0), (0, 0.0655, 0.0675, 0), (0.070, 0.0650, 0.0715, -0.008), (0.130, 0.0635, 0.0705, -0.010), (0.170, 0.0635, 0.0690, -0.006), (0.205, 0.0665, 0.0710, 0), (0.228, 0.0680, 0.0735, 0.002), (0.244, 0.0630, 0.0690, 0.003), (0.251, 0.0560, 0.0620, 0.003), (0.256, 0.046, 0.050, 0.003)]
    give4 = lambda u, t: 0.0056 * (0.40 + 1.0 * np.exp(-((t - 0.02) / 0.05) ** 2) + 1.2 * np.exp(-((t - 0.20) / 0.035) ** 2)) * fold4(u, t / 0.28) + 0.0012 * np.exp(-((t - 0.236) / 0.012) ** 2) * np.sin(2 * pi * 19 * u)
    limb(s, "Trouser", KNEE, ANKLE, shin, 2.1, give4, nu=60, nv=76)
    calf, down2 = hull(KNEE, ANKLE, shin, give4)
    sewn("SuitFlex", calf, (-0.145, 0.145), (-0.012, 0.112), 0.0036, 0.0022, axis=KNEE + down2 * 0.05)

    s.on("RightBoot")
    x = 0.156
    boot = [(0.020, 0.0440, 0.1260, 0.056, x), (0.045, 0.0455, 0.1250, 0.056, x), (0.066, 0.0440, 0.1180, 0.051, x), (0.090, 0.0410, 0.1000, 0.036, x), (0.120, 0.0420, 0.0750, 0.013, x), (0.155, 0.0455, 0.0600, 0.004, x),
            (0.205, 0.0510, 0.0585, 0.004, x), (0.236, 0.0530, 0.0595, 0.004, x)]
    crease = lambda u, y: 0.0016 * np.sin((y - 0.12) * 260 + 2 * np.cos(2 * pi * u)) * np.exp(-((y - 0.125) / 0.026) ** 2)
    foot(s, "Leather", boot, 2.35, crease, nu=60, nv=48)

    def last(u, y, lift=0.0):
        u, y = np.broadcast_arrays(np.asarray(u, float), np.asarray(y, float))
        k = keys(boot)(y)
        sx, c = ring(u, 2.35)
        g = crease(u, y) + lift
        flare = 1 + 0.10 * np.clip(c, -1, 1) * smooth(y, 0.20, 0.08)
        return np.stack([k[..., 3] + sx * (k[..., 0] * flare + g), y, k[..., 2] + c * (k[..., 1] + g)], -1)

    # Cap, heel and the edge of the lacing, each a second skin of leather.
    def second(layer, u, y, thick=0.0024, nu=30, nv=16):
        def f(a, b):
            edge = np.minimum(1, 8 * np.minimum(np.minimum(a, 1 - a), 1 - b))
            return last(u[0] + (u[1] - u[0]) * a, y[0] + (y[1] - y[0]) * b, -0.0012 + (thick + 0.0012) * np.sqrt(np.maximum(0, 1 - (1 - edge) ** 2)))
        s.sheet(layer, f, nu, nv, outward=[x, sum(y) / 2, 0.04])
    second("Leather", (-0.145, 0.145), (0.024, 0.062), 0.0028)
    second("Leather", (0.375, 0.625), (0.024, 0.118))
    second("Leather", (0.045, 0.150), (0.098, 0.228), 0.0026, 14, 40)
    second("Leather", (-0.150, -0.045), (0.098, 0.228), 0.0026, 14, 40)
    for i in range(7):
        y = 0.106 + 0.0185 * i
        for q in (1, -1):
            p = last(q * 0.062, y, 0.0026)
            s.lathe("Steel", p, unit(p - [x, y, 0.0]), [(-0.001, 0.0034), (0.0010, 0.0032), (0.0014, 0.0020), (0.0004, 0.0014), (0.0004, 0)], 12)
            if i < 6:
                across = [last(q * 0.062 * (1 - 2 * k), y + 0.0185 * k, 0.0042 + 0.0022 * np.sin(pi * k)) for k in np.linspace(0, 1, 7)]
                s.hose("Bone", across, 0.0015, 7)
    knot = last(0.0, 0.224, 0.0050)
    s.box("Bone", knot, (0.0045, 0.0032, 0.0030), 0.002, n=3)
    for q in (1, -1):
        s.hose("Bone", [knot, knot + [q * 0.016, 0.005, 0.005], knot + [q * 0.028, -0.006, 0.003], knot + [q * 0.019, -0.013, 0.004], knot + [q * 0.003, -0.002, 0.002]], 0.0014, 7)
        s.hose("Bone", [knot, knot + [q * 0.008, -0.012, 0.005], knot + [q * 0.014, -0.030, 0.006]], 0.0013, 7)
    sole = [(0.0, 0.0465, 0.1285, 0.056, x), (0.003, 0.0490, 0.1315, 0.056, x), (0.021, 0.0488, 0.1312, 0.056, x), (0.024, 0.0465, 0.1290, 0.056, x)]
    lugs = lambda u, y: -0.0018 * (np.cos(2 * pi * 34 * u) > 0.2) * (1 - smooth(y, 0.008, 0.011))
    foot(s, "Rubber", sole, 2.45, lugs, nu=136, nv=10)
    cap(s, "Rubber", [x, 0, 0.056], [0.047, 0, 0], [0, 0, 0.129], [0, -1, 0])
    foot(s, "Bone", [(0.0225, 0.0470, 0.1292, 0.056, x), (0.0240, 0.0486, 0.1308, 0.056, x), (0.0258, 0.0486, 0.1308, 0.056, x), (0.0272, 0.0460, 0.1282, 0.056, x)], 2.45, nv=6)
    # A soft top, and the sock that closes it.
    foot(s, "SuitFlex", [(0.226, 0.0535, 0.0600, 0.004, x), (0.231, 0.0565, 0.0630, 0.004, x), (0.243, 0.0565, 0.0630, 0.004, x), (0.250, 0.0530, 0.0595, 0.004, x)], 2.25, nv=12)
    cap(s, "Trouser", [x, 0.247, 0.004], [0.054, 0, 0], [0, 0, 0.060], [0, 1, 0])
    s.mirror()
    return s


# -------------------------------------------------------------- deep cold suit


def cold():
    """Stuffed channels all round, a hard back that carries twenty minutes, and a collar that keeps the wind off the seal."""
    s = Suit()
    s.on("Chest")
    body = [(0.785, 0.125, 0.098, -0.004), (0.808, 0.182, 0.142, -0.006), (0.870, 0.212, 0.166, -0.008), (0.940, 0.214, 0.166, -0.006), (1.000, 0.202, 0.156, 0),
            (1.080, 0.206, 0.160, 0.004), (1.180, 0.220, 0.168, 0.004), (1.270, 0.226, 0.166, 0), (1.330, 0.214, 0.148, -0.008), (1.362, 0.184, 0.138, -0.010), (1.385, 0.160, 0.140, -0.006)]
    stuffed = quilt(0.066, 0.016, 7, 0.785)
    fade = lambda y: 1 - smooth(y, 1.330, 1.372)
    torso(s, "SuitShell", body, 2.5, lambda u, y, g: stuffed(u, y) * fade(y) - 0.002, nu=126, nv=108)
    at = keys(body)

    def front(u, y, lift):
        k = at(np.asarray(y, float))
        sx, c = ring(np.asarray(u, float), 2.5)
        return np.stack([sx * (k[..., 0] + lift), np.asarray(y, float), k[..., 2] + c * (k[..., 1] + lift)], -1)

    # A storm flap over the zip.
    s.sheet("SuitFlex", lambda u, v: front((u - 0.5) * 0.052, 0.86 + 0.24 * v, 0.010 + 0.0045 * np.maximum(0, 1 - (2 * u - 1) ** 6)), 14, 40, outward=[0, 1.1, 0])
    # The hard collar, open to the front, low enough to look over.
    turnc = np.linspace(0, 1, 121)

    def collar(u, v):
        a = 2 * pi * u
        back = 0.5 - 0.5 * np.cos(a)
        top = 1.392 + 0.012 * back + 0.098 * smooth(back, 0.30, 0.95)
        base = 1.352 - 0.018 * (1 - back)
        t = np.clip(v, 0, 1)
        # Up the outside, over the lip and down the inside.
        prof = keys([(0, 0, 0.004), (0.06, 0.02, 0.010), (0.42, 0.90, 0.010), (0.47, 0.985, 0.0075), (0.50, 1.0, 0.0), (0.53, 0.985, -0.0075), (0.58, 0.90, -0.010), (1, 0.05, -0.010)])(t)
        y = base + (top - base) * prof[..., 0]
        lean = 0.018 * prof[..., 0]
        rx, rz = 0.183 + lean + prof[..., 1], 0.172 + lean + prof[..., 1]
        return np.stack([np.sin(a) * rx, y, -0.004 + np.cos(a) * rz], -1)

    mid = np.stack([0.19 * np.sin(2 * pi * turnc), np.full(121, 1.39), -0.004 + 0.18 * np.cos(2 * pi * turnc)], -1)[:, None]
    s.sheet("Ivory", collar, 120, 40, outward=mid)
    s.sheet("Rubber", lambda u, v: np.stack([np.sin(2 * pi * u) * (0.150 + 0.030 * v), 1.392 - 0.024 * v + 0.006 * np.sin(pi * v), -0.002 + np.cos(2 * pi * u) * (0.152 + 0.018 * v)], -1), 90, 8, outward=[0, 1.0, 0])
    for q in (1, -1):
        p = np.array([q * 0.148, 1.374, 0.136])
        s.lathe("DarkSteel", p, [q * 0.72, 0.10, 0.70], [(-0.02, 0.022), (0.016, 0.022), (0.020, 0.019), (0.020, 0.015), (0.012, 0.014)])
        s.lathe("SuitLamp", p, [q * 0.72, 0.10, 0.70], [(0.012, 0.0145), (0.0145, 0.010), (0.0155, 0)])
    # The hard back: tank house, a ridge of cooling fins and two feet it stands on when it is taken off.
    s.box("Ivory", [0, 1.150, -0.262], (0.196, 0.236, 0.094), 0.052, n=9)
    s.box("Rubber", [0, 1.150, -0.196], (0.186, 0.226, 0.060), 0.030)
    s.box("HullDark", [0, 1.128, -0.337], (0.120, 0.168, 0.026), 0.018, n=7)
    for i in range(9):
        s.box("DarkSteel", [0, 1.018 + 0.0245 * i, -0.360], (0.092, 0.0040, 0.013), 0.003, n=2)
    for q in (1, -1):
        s.box("Ivory", [q * 0.168, 1.150, -0.300], (0.034, 0.190, 0.050), 0.032, n=8)
        s.box("Orange", [q * 0.1995, 1.268, -0.292], (0.0040, 0.026, 0.016), 0.003)
        s.lathe("DarkSteel", np.array([q * 0.092, 1.378, -0.262]), [0, 1, 0], [(0, 0.032), (0.018, 0.032), (0.021, 0.029), (0.021, 0.018), (0.040, 0.018), (0.043, 0.015), (0.043, 0)])
        s.lathe("Orange", np.array([q * 0.092, 1.400, -0.262]), [0, 1, 0], [(0, 0.0195), (0.006, 0.0195), (0.006, 0.017)])
        s.box("Rubber", [q * 0.110, 0.904, -0.262], (0.034, 0.018, 0.060), 0.012)
        s.hose("Rubber", [(q * 0.092, 1.418, -0.262), (q * 0.150, 1.446, -0.236), (q * 0.214, 1.420, -0.150), (q * 0.226, 1.372, -0.040), (q * 0.212, 1.318, 0.080), (q * 0.150, 1.262, 0.160), (q * 0.108, 1.232, 0.176)], 0.0135, 11, 0.0014, 0.0095)
        # Wide webbing carries the back.
        def strap(u, v, q=q):
            y = 1.02 + 0.345 * v
            return front(q * (0.120 - 0.010 * v) + (u - 0.5) * 0.050, y, 0.013 + 0.003 * np.maximum(0, 1 - (2 * u - 1) ** 8))
        s.sheet("Bone", strap, 10, 50, outward=[0, 1.1, 0])
        s.box("DarkSteel", front(q * 0.114, 1.09, 0.021), (0.029, 0.019, 0.006), 0.004)
    # On the chest: a hard box with the mixing valve, a gauge that is a plain dial, and the two hoses.
    s.box("HullDark", [0, 1.222, 0.176], (0.122, 0.062, 0.022), 0.016, n=7)
    s.box("Ivory", [0, 1.230, 0.193], (0.108, 0.046, 0.014), 0.011, n=7)
    for q in (1, -1):
        s.lathe("DarkSteel", np.array([q * 0.090, 1.214, 0.200]), [0, 0, 1], [(0, 0.023), (0.009, 0.023), (0.012, 0.020), (0.012, 0)])
        s.lathe("Orange" if q > 0 else "Black", np.array([q * 0.090, 1.214, 0.211]), [0, 0, 1], [(0, 0.012), (0.012, 0.011), (0.014, 0.009), (0.014, 0)])
    s.lathe("DarkSteel", np.array([0, 1.234, 0.204]), [0, 0.25, 1], [(0, 0.029), (0.010, 0.029), (0.012, 0.026), (0.009, 0.025), (0.009, 0)], 36)
    s.lathe("SuitLamp", np.array([0, 1.234, 0.2125]), [0, 0.25, 1], [(0, 0.024), (0.0012, 0)], 36)
    # Belt, and more pouches than on any other suit.
    torso(s, "Bone", [(0.978, 0.2160, 0.1700, -0.002), (0.983, 0.2200, 0.1740, -0.002), (1.029, 0.2170, 0.1710, 0.001), (1.034, 0.2130, 0.1670, 0.001)], 2.5, nv=14, nu=110)
    s.box("DarkSteel", [0, 1.006, 0.176], (0.040, 0.029, 0.009), 0.007)
    s.box("Orange", [0, 1.006, 0.184], (0.018, 0.015, 0.005), 0.004)
    for u0 in (0.090, 0.165, 0.245):
        for q in (1, -1):
            p = front(q * u0, 0.944, 0.036)
            n = unit((p - [0, 0, 0]) * [1, 0, 1])
            turn = np.stack([np.cross([0, 1, 0], n), [0, 1, 0], n], 1)
            s.box("SuitFlex", p, (0.044, 0.062, 0.030), 0.018, turn, n=6)
            s.box("Bone", p + n * 0.012 + [0, 0.032, 0], (0.0455, 0.026, 0.0215), 0.012, turn, n=6)
            s.box("DarkSteel", p + n * 0.0345 + [0, 0.012, 0], (0.010, 0.006, 0.0022), 0.002, turn)

    s.on("RightArm")
    arm = [(-0.110, 0.020, 0.020, -0.004), (-0.090, 0.064, 0.070, -0.004), (-0.050, 0.092, 0.098, -0.002), (0.010, 0.0960, 0.1030, 0.002), (0.090, 0.0890, 0.0950, 0.003), (0.190, 0.0810, 0.0850, 0.001),
           (0.262, 0.0780, 0.0810, 0), (0.302, 0.0770, 0.0790, 0), (0.336, 0.052, 0.052, 0)]
    q1 = quilt(0.054, 0.0145, 0, -0.106)
    limb(s, "SuitShell", SHOULDER, ELBOW, arm, 2.1, q1, nu=84, nv=84)
    cuff(s, "Wool", SHOULDER, ELBOW, 0.092, 0.132, 0.0980, 0.1040, 0.003, 0.004, 2.1, nu=72)
    cuff(s, "Black", SHOULDER, ELBOW, 0.086, 0.094, 0.0970, 0.1030, 0.003, 0.002, 2.1, nu=72)
    cuff(s, "Black", SHOULDER, ELBOW, 0.130, 0.138, 0.0960, 0.1020, 0.003, 0.002, 2.1, nu=72)
    s.on("RightForearm")
    fore = [(-0.070, 0.045, 0.045, 0), (-0.046, 0.072, 0.073, 0), (0, 0.0790, 0.0800, 0), (0.060, 0.0780, 0.0790, 0), (0.140, 0.0700, 0.0700, 0), (0.186, 0.0610, 0.0600, 0), (0.224, 0.0500, 0.0490, 0)]
    q2a = quilt(0.054, 0.0140, 0, -0.066)
    q2 = lambda u, t: q2a(u, t) * (1 - smooth(t, 0.165, 0.190))
    limb(s, "SuitShell", ELBOW, WRIST, fore, 2.1, q2, nu=80, nv=70, ahead=(0, 1, 0.3))
    # A stiff gauntlet closes over the wrist ring.
    cuff(s, "SuitFlex", ELBOW, WRIST, 0.176, 0.262, 0.0640, 0.0630, 0, 0.007, ahead=(0, 1, 0.3), swell=0.002, nu=72)
    cuff(s, "DarkSteel", ELBOW, WRIST, 0.206, 0.224, 0.0672, 0.0662, 0, 0.003, ahead=(0, 1, 0.3), nu=72)
    cuff(s, "Orange", ELBOW, WRIST, 0.2115, 0.2185, 0.0685, 0.0675, 0, 0.0015, ahead=(0, 1, 0.3), nu=72)
    cuff(s, "Rubber", ELBOW, WRIST, 0.250, 0.268, 0.0560, 0.0550, 0, 0.004, ahead=(0, 1, 0.3), nu=64)
    s.on("RightLeg")
    leg = [(-0.075, 0.030, 0.034, 0), (-0.045, 0.084, 0.108, 0), (0.005, 0.1070, 0.1340, -0.002), (0.080, 0.1080, 0.1300, 0.002), (0.200, 0.1000, 0.1120, 0.006), (0.310, 0.0920, 0.0970, 0.004),
           (0.395, 0.0880, 0.0920, 0.002), (0.430, 0.0860, 0.0890, 0), (0.462, 0.058, 0.060, 0)]
    q3 = quilt(0.062, 0.0160, 0, -0.071)
    limb(s, "SuitShell", HIP, KNEE, leg, 2.2, q3, nu=88, nv=92)
    # Two big pockets on the outside of the thighs.
    p = np.array([0.232, 0.700, 0.012])
    turn = np.stack([[0.0, 0.0, -1.0], [0.05, 0.998, 0], [0.998, -0.05, 0]], 1)
    s.box("SuitFlex", p, (0.062, 0.078, 0.026), 0.018, turn, n=6)
    s.box("Bone", p + [0.006, 0.046, 0], (0.064, 0.030, 0.0235), 0.012, turn, n=6)
    s.box("DarkSteel", p + [0.031, 0.020, 0], (0.012, 0.006, 0.0025), 0.002, turn)
    s.on("RightShin")
    shin = [(-0.070, 0.050, 0.052, 0), (-0.046, 0.082, 0.085, 0), (0, 0.0880, 0.0910, 0), (0.070, 0.0880, 0.0940, -0.006), (0.150, 0.0860, 0.0920, -0.008), (0.200, 0.0800, 0.0840, -0.004), (0.262, 0.066, 0.068, 0)]
    q4a = quilt(0.062, 0.0155, 0, -0.066)
    q4 = lambda u, t: q4a(u, t) * (1 - smooth(t, 0.175, 0.200))
    limb(s, "SuitShell", KNEE, ANKLE, shin, 2.2, q4, nu=84, nv=72)
    s.box("HullDark", KNEE + [0, 0.004, 0.092], (0.058, 0.066, 0.017), 0.015, np.array([[1, 0, 0], [0, 0.995, 0.08], [0, -0.08, 0.995]]), n=7)
    s.box("Ivory", KNEE + [0, 0.004, 0.104], (0.046, 0.050, 0.010), 0.009, np.array([[1, 0, 0], [0, 0.995, 0.08], [0, -0.08, 0.995]]), n=7)
    s.on("RightBoot")
    x = 0.160
    boot = [(0.034, 0.0660, 0.1560, 0.062, x), (0.060, 0.0690, 0.1580, 0.062, x), (0.092, 0.0680, 0.1480, 0.054, x), (0.124, 0.0680, 0.1240, 0.036, x), (0.158, 0.0760, 0.1000, 0.014, x), (0.200, 0.0860, 0.0950, 0.004, x),
            (0.262, 0.0900, 0.0960, 0.002, x), (0.282, 0.0840, 0.0900, 0.002, x)]
    q5 = quilt(0.050, 0.0110, 0, 0.034)
    foot(s, "SuitFlex", boot, 2.5, lambda u, y: q5(u, y) * smooth(y, 0.08, 0.13), nu=80, nv=60)
    # A moulded shoe over the soft boot.
    shoe = [(0.012, 0.0740, 0.1680, 0.062, x), (0.050, 0.0755, 0.1690, 0.062, x), (0.086, 0.0730, 0.1610, 0.056, x), (0.096, 0.0700, 0.1560, 0.053, x)]
    foot(s, "Rubber", shoe, 2.6, nv=24)
    foot(s, "Black", [(0.0, 0.0750, 0.1690, 0.062, x), (0.004, 0.0790, 0.1735, 0.062, x), (0.026, 0.0795, 0.1740, 0.062, x), (0.031, 0.0750, 0.1690, 0.062, x)], 2.6, nv=12)
    cap(s, "Black", [x, 0, 0.062], [0.076, 0, 0], [0, 0, 0.170], [0, -1, 0])
    foot(s, "Bone", [(0.196, 0.0890, 0.0985, 0.004, x), (0.200, 0.0920, 0.1015, 0.004, x), (0.222, 0.0930, 0.1015, 0.004, x), (0.226, 0.0900, 0.0985, 0.004, x)], 2.4, nv=12)
    s.box("DarkSteel", [x + 0.090, 0.211, 0.020], (0.006, 0.014, 0.020), 0.004)
    foot(s, "Black", [(0.272, 0.0880, 0.0945, 0.002, x), (0.277, 0.0910, 0.0975, 0.002, x), (0.290, 0.0905, 0.0970, 0.002, x), (0.295, 0.0870, 0.0935, 0.002, x)], 2.4, nv=12)
    cap(s, "SuitFlex", [x, 0.286, 0.002], [0.087, 0, 0], [0, 0, 0.093], [0, 1, 0])
    s.mirror()
    return s


# ------------------------------------------------------------------- closet

WIDE, DEEP, TALL, HEAD = 1.42, 0.70, 2.04, 1.80


def closet():
    """Origin at the back on the floor, open towards +Z. The door is a curtain of slats that rolls into the head."""
    s = Suit()
    s.on("Frame")
    w, d = WIDE / 2, DEEP / 2
    for q in (1, -1):
        s.box("HullDark", [q * (w - 0.016), TALL / 2, d], (0.016, TALL / 2, d), 0.006, n=3)
        s.box("Ivory", [q * (w - 0.036), 0.96, d - 0.02], (0.005, 0.84, d - 0.05), 0.003, n=2)
        # Guides for the curtain.
        s.box("DarkSteel", [q * (w - 0.040), 0.94, DEEP - 0.012], (0.009, 0.86, 0.006), 0.002, n=2)
        s.box("DarkSteel", [q * (w - 0.040), 0.94, DEEP - 0.052], (0.009, 0.86, 0.006), 0.002, n=2)
    s.box("Ivory", [0, 1.02, 0.014], (w - 0.03, 0.96, 0.010), 0.004, n=2)
    for x in (-0.236, 0.236):
        s.box("HullDark", [x, 0.96, 0.026], (0.010, 0.84, 0.004), 0.003, n=2)
    s.box("HullDark", [0, 0.045, d], (w - 0.02, 0.045, d - 0.004), 0.008, n=3)
    s.box("Rubber", [0, 0.090, d - 0.02], (w - 0.055, 0.006, d - 0.055), 0.004, n=2)
    for i in range(11):
        s.box("Rubber", [0, 0.0975, 0.08 + 0.05 * i], (w - 0.075, 0.0035, 0.009), 0.003, n=2)
    # The head with the rolled curtain, and the light behind its lip.
    s.box("HullDark", [0, (HEAD + TALL) / 2, d], (w - 0.004, (TALL - HEAD) / 2, d - 0.002), 0.010, n=4)
    s.box("DarkSteel", [0, HEAD + 0.012, DEEP - 0.030], (w - 0.03, 0.012, 0.028), 0.004, n=2)
    s.box("SuitLamp", [0, HEAD - 0.006, DEEP - 0.110], (w - 0.12, 0.007, 0.016), 0.005, n=3)
    s.hose("Steel", [(-w + 0.03, 1.735, 0.355), (-0.2, 1.735, 0.355), (0.2, 1.735, 0.355), (w - 0.03, 1.735, 0.355)], 0.0135, 18)
    for q in (1, -1):
        s.lathe("DarkSteel", np.array([q * (w - 0.031), 1.735, 0.355]), [-q, 0, 0], [(0, 0.030), (0.008, 0.030), (0.010, 0.028), (0.026, 0.018), (0.026, 0.013)], 26)
    for x in (-0.55, -0.18, 0.18, 0.55):
        for y in (0.20, 1.70):
            s.lathe("Steel", np.array([x, y, 0.023]), [0, 0, 1], [(0, 0.007), (0.003, 0.006), (0.004, 0.004), (0.004, 0)], 12)

    s.on("Slat")
    # One slat, 0.0855 tall, hinged to the next.
    def face(u, v):
        x = (u - 0.5) * 2 * (w - 0.036)
        y = 0.0855 * v
        return np.stack([x, y, 0.0085 * np.maximum(0, 1 - np.abs(2 * v - 1) ** 3.2)], -1)

    s.sheet("Ivory", face, 2, 14, outward=[0, 0.04, -1])
    s.sheet("HullDark", lambda u, v: face(u, v) * [1, 1, -0.6] - [0, 0, 0.001], 2, 10, outward=[0, 0.04, 1])

    s.on("Hanger")
    # Origin on the rail. A hook, a stem and two padded arms inside the shoulders.
    bow = [(0.020 * np.cos(a), 0.020 * np.sin(a), 0) for a in np.linspace(-0.6, pi + 0.2, 14)]
    s.hose("Steel", [(0, -0.33, 0), (0, -0.20, 0), (0.0, -0.05, 0), (0.017, -0.022, 0)] + bow, 0.0042, 10)
    for q in (1, -1):
        s.hose("HullDark", [(0, -0.30, 0), (q * 0.06, -0.308, 0), (q * 0.14, -0.340, 0), (q * 0.19, -0.392, 0)], 0.016, 14)
    s.lathe("DarkSteel", np.array([0, -0.325, 0]), [0, 1, 0], [(0, 0.022), (0.05, 0.022), (0.055, 0.016), (0.055, 0)], 22)
    return s


def packed(suits):
    out = BytesIO()
    out.write(pack("<IB", MAGIC, len(suits)))
    out.write(pack("<B", len(LAYERS)))
    for name in LAYERS:
        out.write(pack("<B", len(name)) + name.encode())
    for number, suit in suits:
        full = [(n, p) for n, p in suit.parts.items() if p]
        out.write(pack("<BB", number, len(full)))
        for name, layers in full:
            out.write(pack("<B", len(name)) + name.encode() + pack("<B", len(layers)))
            for layer, (p, n, t, count) in layers.items():
                p, n, t = np.concatenate(p), np.concatenate(n), np.concatenate(t)
                assert np.isfinite(p).all() and np.isfinite(n).all() and np.abs(p).max() < 2.047, (name, layer)
                out.write(pack("<BII", LAYERS.index(layer), len(p), t.size))
                out.write(np.round(p * 16000).astype("<i2").tobytes())
                out.write(np.round(n * 127).astype("i1").tobytes())
                out.write(t.astype("<u4").tobytes())
    return gzip.compress(out.getvalue(), 9, mtime=0)


def shots(suits, folder):
    """Stills of the plain shapes, to judge them before the game draws them."""
    import bpy
    from mathutils import Matrix, Vector

    bpy.ops.wm.read_factory_settings(use_empty=True)
    paint = {"SuitShell": ((.60, .30, .11), (.24, .30, .33)), "SuitFlex": ((.07, .08, .09),) * 2, "Wool": ((.08, .5, .48),) * 2, "Rubber": ((.03,) * 3,) * 2, "Black": ((.015,) * 3,) * 2, "Bone": ((.10, .09, .07),) * 2,
             "CabinYoke": ((.80, .11, .015),) * 2,
             "Orange": ((.5, .10, .02),) * 2, "Ivory": ((.55, .52, .45),) * 2, "HullDark": ((.06, .07, .08),) * 2, "DarkSteel": ((.18, .18, .17),) * 2, "Steel": ((.5, .5, .5),) * 2, "Gaiter": ((.1,) * 3,) * 2,
             "Shield": ((.10, .07, .03),) * 2, "SuitLamp": ((.7, .7, .65),) * 2}
    for which, (number, suit) in enumerate(suits):
        if number == 9:
            continue
        for name, layers in suit.parts.items():
            for layer, (p, n, t, count) in layers.items():
                p, n, t = np.concatenate(p), np.concatenate(n), np.concatenate(t)
                p = p + [(which - .5) * .95, 0, 0]
                mesh = bpy.data.meshes.new(name + layer)
                q = np.stack([p[:, 0], p[:, 2], p[:, 1]], 1)
                mesh.from_pydata(q.tolist(), [], t[:, ::-1].tolist())
                mesh.normals_split_custom_set_from_vertices(np.stack([n[:, 0], n[:, 2], n[:, 1]], 1).tolist())
                key = f"{layer}{which}"
                mat = bpy.data.materials.get(key)
                if not mat:
                    mat = bpy.data.materials.new(key)
                    mat.use_nodes = True
                    b = mat.node_tree.nodes["Principled BSDF"]
                    b.inputs["Base Color"].default_value = (*paint[layer][which], 1)
                    b.inputs["Roughness"].default_value = .2 if layer in ("Shield", "Ivory") else .45 if "teel" in layer else .8
                    b.inputs["Metallic"].default_value = 1 if "teel" in layer else 0
                mesh.materials.append(mat)
                bpy.context.collection.objects.link(bpy.data.objects.new(name + layer, mesh))
    world = bpy.data.worlds.new("w")
    bpy.context.scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (.35, .38, .42, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = .5
    for d, e in (((-1, -1.2, -1.1), 3.2), ((1, .6, -.5), 1.2)):
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
        sun.data.energy = e
        sun.data.angle = .05
        sun.rotation_euler = Vector(d).to_track_quat("-Z", "Y").to_euler()
        bpy.context.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    bpy.context.collection.objects.link(cam)
    scene = bpy.context.scene
    scene.camera = cam
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = False
    scene.render.resolution_x, scene.render.resolution_y = 1400, 1500
    Path(folder).mkdir(parents=True, exist_ok=True)
    for name, at, to, lens in (("front", (.7, 4.2, 1.35), (0, 0, .82), 62), ("back", (-1.0, -4.2, 1.5), (0, 0, .82), 62), ("cabin", (-.05, 1.5, 1.5), (-.475, 0, 1.25), 60), ("cold", (.95, 1.5, 1.5), (.475, 0, 1.2), 55),
                               ("own", (.0, -.35, 1.75), (.0, .35, .7), 30)):
        cam.location = at
        cam.data.lens = lens
        cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(Path(folder) / f"{name}.png")
        bpy.ops.render.render(write_still=True)


def main():
    suits = [(1, cabin()), (3, cold()), (9, closet()), (4, clothes())]
    data = packed(suits)
    for (number, suit) in suits:
        print(number, {n: sum(g[3] for g in p.values()) for n, p in suit.parts.items() if p})
    args = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)
    print(f"Suits.bytes {len(data)} bytes")
    if "--shots" in args:
        shots(suits, args[args.index("--shots") + 1])


if __name__ == "__main__":
    main()
