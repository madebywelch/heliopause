"""Build everyday clothes, the cabin suit and the deep cold suit for Suits.bytes.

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
LAYERS = ["SuitShell", "SuitFlex", "Wool", "Rubber", "Black", "Bone", "Orange", "Ivory", "HullDark", "DarkSteel", "Steel", "Gaiter", "Shield", "SuitLamp"]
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

    def sheet(self, layer, f, nu, nv, u=(0, 1), v=(0, 1), outward=None):
        """A surface f(u, v). Its normals come from the surface itself, so they have no facets."""
        uu, vv = np.meshgrid(np.linspace(*u, nu + 1), np.linspace(*v, nv + 1), indexing="ij")
        p = f(uu, vv)
        e = 2e-4
        lo, hi = min(v) + 1e-3, max(v) - 1e-3
        w = np.clip(vv, lo, hi)
        n = np.cross(f(uu + e, w) - f(uu - e, w), f(uu, w + e) - f(uu, w - e))
        middle = p.mean(axis=0, keepdims=True) if outward is None else np.asarray(outward)
        turn = np.sum(n * (p - middle)) < 0
        if turn:
            n = -n
        i, j = np.meshgrid(np.arange(nu), np.arange(nv), indexing="ij")
        a = (i * (nv + 1) + j).ravel()
        b, c, d = a + 1, a + nv + 1, a + nv + 2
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


def cabin(clothes=False):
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

    torso(s, "SuitShell", body, 2.25, drape)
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
    if clothes:
        # Canvas day pack with a smaller outer pocket and two buckle straps.
        s.box("SuitFlex", [0, 1.187, -0.161], (0.136, 0.172, 0.065), 0.038)
        s.box("Bone", [0, 1.147, -0.228], (0.114, 0.089, 0.031), 0.022)
        s.box("SuitFlex", [0, 1.222, -0.256], (0.115, 0.024, 0.009), 0.008)
        for x in (-0.077, 0.077):
            s.box("Bone", [x, 1.282, -0.227], (0.013, 0.052, 0.004), 0.003)
            s.box("Black", [x, 1.268, -0.232], (0.018, 0.019, 0.005), 0.004)
    else:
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
    # The hood blown up: soft cloth with a seam over the crown and a wide clear pane that is dark from outside.
    def bubble(u, v, grow=0.0):
        t = pi * (0.985 - 0.985 * v) * 0.80
        c, r = np.cos(t), np.sin(t)
        x, z = np.sin(2 * pi * u), np.cos(2 * pi * u)
        y = 1.560 + 0.150 * c
        neck = smooth(y, 1.475, 1.425)
        wide = 0.1345 * r * (1 - 0.10 * neck) + 0.0
        deep = 0.150 * r * (1 - 0.12 * neck)
        puff = 0.0022 * np.cos(2 * pi * u * 8) * r + grow
        return np.stack([x * (wide + puff), y + grow * c, -0.002 + z * (deep + puff)], -1)

    s.sheet("SuitShell", bubble, 96, 64)
    pane = lambda grow: (lambda u, v: bubble((u - 0.5) * 0.46 * (1 - 0.28 * (2 * v - 1) ** 6), 0.40 + 0.36 * v, grow))
    s.sheet("Rubber", lambda u, v: bubble((u - 0.5) * 0.50 * (1 - 0.24 * (2 * v - 1) ** 6), 0.375 + 0.41 * v, 0.0022), 64, 40, outward=[0, 1.56, 0])
    s.sheet("Shield", pane(0.0044), 64, 40, outward=[0, 1.56, 0])
    s.sheet("SuitFlex", lambda u, v: bubble(0.5 + (u - 0.5) * 0.045, 0.06 + 0.92 * v, 0.0016), 6, 60, outward=[0, 1.56, 0])

    # Limbs, the right ones first.
    s.on("RightArm")
    fold = ripples(20, (0.05, 0.12))
    arm = [(-0.036, 0.012, 0.014, -0.004), (-0.030, 0.028, 0.034, -0.004), (-0.012, 0.046, 0.055, -0.002), (0.016, 0.0590, 0.0680, 0.002), (0.050, 0.0630, 0.0710, 0.003), (0.100, 0.0590, 0.0650, 0.003),
           (0.190, 0.0525, 0.0565, 0.001), (0.262, 0.0510, 0.0530, 0), (0.300, 0.0505, 0.0520, 0), (0.330, 0.036, 0.036, 0)]
    give = lambda u, t: 0.0050 * (0.45 + 1.0 * np.exp(-((t - 0.275) / 0.045) ** 2) + 0.7 * np.exp(-((t - 0.02) / 0.05) ** 2)) * fold(u, t / 0.30)
    limb(s, "SuitShell", SHOULDER, ELBOW, arm, 2.05, give, nv=84)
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
    if clothes:
        del s.parts["SuitHelmet"]
        for part in ("RightLeg", "RightShin"):
            s.parts[part]["Gaiter"] = s.parts[part].pop("SuitShell")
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
             "Orange": ((.5, .10, .02),) * 2, "Ivory": ((.55, .52, .45),) * 2, "HullDark": ((.06, .07, .08),) * 2, "DarkSteel": ((.18, .18, .17),) * 2, "Steel": ((.5, .5, .5),) * 2, "Gaiter": ((.1,) * 3,) * 2,
             "Shield": ((.10, .07, .03),) * 2, "SuitLamp": ((.7, .7, .65),) * 2}
    for which, (number, suit) in enumerate(suits):
        if number in (4, 9):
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
    suits = [(1, cabin()), (3, cold()), (9, closet()), (4, cabin(clothes=True))]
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
