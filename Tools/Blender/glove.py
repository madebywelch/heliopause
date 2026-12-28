"""Build the pressure glove and its poses for Glove.bytes.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/glove.py

One right hand in millimetres. The origin is the wrist pivot of the suit, X
points out of the back of the hand, Y to the thumb and Z along the fingers.
The left hand is its mirror image in X. ToolGrip.cs reads the file.
"""

import gzip
import sys
from io import BytesIO
from math import acos, cos, pi, radians, sin, sqrt
from pathlib import Path
from struct import pack

import numpy as np

DEST = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Models/Resources/Glove.bytes"
MAGIC = 0x31564C47  # GLV1

# The names of the suit's own layers, see SuitFinish.cs.
SHELL, FLEX, PAD, BLACK, WEB, METAL, TAB = range(7)
LAYERS = ["SuitShell", "SuitFlex", "GlovePad", "Black", "Bone", "DarkSteel", "Orange"]

# Knuckle, spread in degrees, length of each phalanx and radius at the joints.
FINGERS = [
    ((1, 34.5, 91), 4.0, (44, 26, 23), (12.0, 11.4, 10.6, 9.4)),
    ((3, 11.5, 95), 1.0, (48, 30, 24), (12.2, 11.6, 10.8, 9.6)),
    ((1, -11.5, 91), -2.5, (45, 28, 24), (12.0, 11.4, 10.6, 9.4)),
    ((-3, -33.5, 82), -7.0, (36, 21, 22), (11.4, 10.6, 9.8, 8.8)),
]
THUMB = [(-6, 19, 27), (-23, 46, 53), (-30, 63, 80), (-33, 74, 107)]
THUMB_RADII = (17.5, 14.2, 12.6, 10.2)
# Which way the pad of the thumb faces at rest.
THUMB_PAD = np.array([-0.45, -0.85, 0.25])
WRIST = np.array([0.0, 0.0, 13.0])


def unit(v):
    v = np.asarray(v, float)
    return v / np.linalg.norm(v)


def axis_angle(axis, degrees):
    """The same components in Unity's quaternion as in this matrix."""
    x, y, z = unit(axis)
    a = radians(degrees)
    c, s, k = cos(a), sin(a), 1 - cos(a)
    return np.array(
        [
            [c + x * x * k, x * y * k - z * s, x * z * k + y * s],
            [y * x * k + z * s, c + y * y * k, y * z * k - x * s],
            [z * x * k - y * s, z * y * k + x * s, c + z * z * k],
        ]
    )


def frame(along, volar):
    """Columns: out of the nail, sideways, along the bone."""
    z = unit(along)
    x = unit(-np.asarray(volar, float) - z * np.dot(-np.asarray(volar, float), z))
    return np.column_stack([x, np.cross(z, x), z])


def quaternion(m):
    t = np.trace(m)
    if t > 0:
        s = 2 * sqrt(t + 1)
        q = [(m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s, s / 4]
    else:
        i = int(np.argmax(np.diag(m)))
        j, k = (i + 1) % 3, (i + 2) % 3
        s = 2 * sqrt(max(0, 1 + m[i, i] - m[j, j] - m[k, k]))
        q = [0, 0, 0, (m[k, j] - m[j, k]) / s]
        q[i], q[j], q[k] = s / 4, (m[j, i] + m[i, j]) / s, (m[k, i] + m[i, k]) / s
    q = np.array(q)
    return q / np.linalg.norm(q)


def rotation(q):
    x, y, z, w = q
    return np.array(
        [
            [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
            [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
            [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)],
        ]
    )


def halfway(m):
    q = quaternion(m)
    q = q if q[3] >= 0 else -q
    q = q + np.array([0, 0, 0, 1.0])
    return rotation(q / np.linalg.norm(q))


class Digit:
    """Joints and frames of one finger at rest. The bones run along Z."""

    def __init__(self, joints, volar, radii):
        self.joints = [np.asarray(j, float) for j in joints]
        self.radii = radii
        self.frames = [frame(b - a, volar) for a, b in zip(self.joints, self.joints[1:])]
        self.lengths = [np.linalg.norm(b - a) for a, b in zip(self.joints, self.joints[1:])]


def digits():
    out = []
    for knuckle, spread, lengths, radii in FINGERS:
        way = axis_angle((1, 0, 0), -spread) @ np.array([0, 0, 1.0])
        joints = [np.array(knuckle, float)]
        for length in lengths:
            joints.append(joints[-1] + way * length)
        out.append(Digit(joints, (-1, 0, 0), radii))
    out.append(Digit(THUMB, THUMB_PAD, THUMB_RADII))
    return out


DIGITS = digits()
# Bone 0 is the cuff, 1 halfway to the palm, 2 the palm. Then for every digit
# three pairs, first the half turn that keeps a bent finger round, then the bone.
PALM, FIRST = 2, 3
BONES = FIRST + 6 * len(DIGITS)


def bone(digit, joint):
    return FIRST + 6 * digit + 2 * joint + 1


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def bump(x, centre, half):
    t = np.clip(np.abs(x - centre) / half, 0, 1)
    return (1 - t * t) ** 2


class Hand:
    def __init__(self):
        self.points, self.normals, self.weights = [], [], []
        self.faces = [[] for _ in LAYERS]
        self.count = 0

    def add(self, points, weights, quads, layers):
        """A patch with one normal per vertex. Weights are [(bone, value)...]."""
        p = np.asarray(points, float)
        normal = np.zeros_like(p)
        q = np.asarray(quads)
        for a, b, c in ((0, 1, 2), (0, 2, 3)):
            n = np.cross(p[q[:, b]] - p[q[:, a]], p[q[:, c]] - p[q[:, a]])
            for k in (a, b, c):
                np.add.at(normal, q[:, k], n)
        length = np.linalg.norm(normal, axis=1, keepdims=True)
        normal /= np.maximum(length, 1e-9)
        self.points.append(p)
        self.normals.append(normal)
        self.weights += weights
        for quad, layer in zip(q, layers):
            a, b, c, d = (int(k) + self.count for k in quad)
            for face in ((a, b, c), (a, c, d)):
                # A pole repeats a vertex.
                v = [self.whole(k) for k in face]
                if np.linalg.norm(np.cross(v[1] - v[0], v[2] - v[0])) > 1e-7:
                    self.faces[layer].append(face)
        self.count += len(p)

    def whole(self, index):
        for block in self.points:
            if index < len(block):
                return block[index]
            index -= len(block)

    def tube(self, centre, side, up, shape, weight, layer, columns, low, high):
        """Rings along a path. shape(s, angle) is the offset in mm from the axis,
        with angle 0 out of the nail, and layer(s, angle) the finish of a face."""
        points, weights = [], []
        for s in self.rings:
            for j in range(columns):
                a = 2 * pi * j / columns
                x, y = shape(s, a)
                points.append(centre(s) + up(s) * x + side(s) * y)
                weights.append(weight(s, points[-1]))
        quads, layers = [], []
        for i in range(len(self.rings) - 1):
            mid = 0.5 * (self.rings[i] + self.rings[i + 1])
            for j in range(columns):
                k = (j + 1) % columns
                quads.append((i * columns + j, i * columns + k, (i + 1) * columns + k, (i + 1) * columns + j))
                layers.append(layer(mid, 2 * pi * (j + 0.5) / columns))
        self.add(points, weights, quads, layers)


def joint_weights(s, joints, bones, spans):
    """Follow the last joint passed. Each joint hands over through its half turn."""
    parent = bones[0]
    for at, half, child, span in zip(joints, bones[1::2], bones[2::2], spans):
        t = (s - at) / (2 * span) + 0.5
        if t <= 0:
            return [(parent, 1.0)]
        if t < 0.5:
            return [(parent, 1 - 2 * t), (half, 2 * t)]
        if t < 1:
            return [(half, 2 - 2 * t), (child, 2 * t - 1)]
        parent = child
    return [(parent, 1.0)]


def turned(angle):
    """0 at the nail, pi at the pad."""
    return abs((angle + pi) % (2 * pi) - pi)


def finger(hand, index, fine):
    d = DIGITS[index]
    thumb = index == 4
    way = d.frames
    ends = np.concatenate([[0], np.cumsum(d.lengths)])
    whole = ends[-1]
    back = 24 if thumb else 20
    cap = d.radii[3]
    step = 2.0 if fine else 5.0
    body = np.linspace(-back, whole - cap * 0.55, max(8, int((whole + back) / step)))
    # The last rings close the tip in a quarter circle.
    tip = [whole - cap * 0.55 + 1.55 * cap * sin(a) for a in np.linspace(0, pi / 2, 7 if fine else 4)[1:]]
    hand.rings = np.concatenate([body, tip])
    knots = [-back, 0, ends[1], ends[2], whole]
    sizes = [d.radii[0] * (0.98 if thumb else 0.94), *d.radii]

    def radius(s):
        r = np.interp(s, knots, sizes)
        if thumb:
            # The root of the thumb rounds off inside the ball of the palm.
            r *= sqrt(max(0.04, 1 - smooth(-s, 2, back) ** 2))
        over = (s - (whole - cap * 0.55)) / (1.55 * cap)
        return r * sqrt(max(0.0, 1 - over * over)) if over > 0 else r

    def at(s):
        k = 0 if s < ends[1] else 1 if s < ends[2] else 2
        return d.joints[k] + way[k][:, 2] * (s - ends[k])

    def axes(s, column):
        # Round the slight bends of the thumb at rest.
        k = 0 if s < ends[1] else 1 if s < ends[2] else 2
        v = way[k][:, column].copy()
        for j in (1, 2):
            t = smooth(s, ends[j] - 9, ends[j] + 9)
            if 0 < t < 1:
                v = way[j - 1][:, column] * (1 - t) + way[j][:, column] * t
        return unit(v)

    folds = [(ends[1], 11.5), (ends[2], 9.0)] + ([] if thumb else [(0, 13.0)])

    def pad(s, t):
        """1 on the moulded pads, one for each bone, clear of the folds."""
        if t < 1.75:
            return 0.0
        worn = 0.0
        for k in range(3):
            low = ends[k] + (15 if k == 0 and not thumb else 6 if k else 9)
            high = ends[k + 1] - (6.5 if k < 2 else -5)
            worn = max(worn, min(smooth(s, low - 1.2, low + 1.2), 1 - smooth(s, high - 1.2, high + 1.2)))
        return worn * smooth(t, 1.75, 1.95)

    def guard(s, t):
        """The stiff cloth over the back of the first two bones."""
        if t > 1.25:
            return 0.0
        worn = 0.0
        for k in range(2):
            low, high = ends[k] + (13 if k == 0 else 9.5), ends[k + 1] - (11 if k == 0 else 8.5)
            worn = max(worn, min(smooth(s, low - 1.5, low + 1.5), 1 - smooth(s, high - 1.5, high + 1.5)))
        return worn * (1 - smooth(t, 0.95, 1.2)) * (0 if thumb and s < ends[1] else 1)

    def shape(s, a):
        t = turned(a)
        r = radius(s)
        full = min(1, r / cap)
        ribs = 0.28 * sin(2 * pi * s / 3.4) if fine else 0
        grow = (1.5 + ribs) * pad(s, t) + 1.5 * guard(s, t)
        for centre, half in folds:
            w = bump(s, centre, half)
            # Pleats over the knuckle open as it bends, and the crook is pinched.
            grow += w * (1 - smooth(t, 1.0, 1.9)) * (0.6 + (1.0 * cos(2 * pi * (s - centre) / 5.2) if fine else 0))
            grow -= w * smooth(t, 2.0, 2.9) * 1.5
        # A seam down either side of the finger.
        grow += 0.55 * bump(t, 1.5, 0.14) * smooth(s, 4, 10) * (1 - smooth(s, whole - 12, whole - 6))
        # The nail end is flatter than the pad.
        flat = 1 - 0.10 * smooth(s, ends[2], whole) * (1 - smooth(t, 0.6, 1.5))
        r = (r + grow * full) * flat
        return r * cos(a), 1.02 * r * sin(a)

    def layer(s, a):
        t = turned(a)
        if s > whole - 11:
            return PAD
        if pad(s, t) > 0.5:
            return PAD
        if guard(s, t) > 0.5:
            return SHELL
        return FLEX

    bones = [PALM]
    for j in range(3):
        bones += [bone(index, j) - 1, bone(index, j)]
    spans = [11, 10, 8.5]

    def weight(s, p):
        return joint_weights(s, ends[:3], bones, spans)

    hand.tube(at, lambda s: axes(s, 1), lambda s: axes(s, 0), shape, weight, layer, 24 if fine else 12, 0, 0)


def palm(hand, fine):
    # z, middle x and y, half thickness and half breadth.
    rows = np.array(
        [
            (-44, 0, 0, 10, 10),
            (-40, 0, 0, 27, 29),
            (-32, 0, 0, 34, 36),
            (-14, 0, 0, 36, 39),
            (0, 0, 0, 35, 38),
            (8, 0, 0, 34, 39),
            (20, 0, 0, 31, 40),
            (32, 0, 1, 25.5, 42),
            (46, 0, 1, 20.5, 43.5),
            (62, 0, 0.5, 18.5, 46),
            (78, 1, 0.3, 16.5, 46.5),
            (88, 1.5, 0.5, 14.5, 45),
            (96, 2, 1.5, 11.5, 41),
            (101, 2, 2.5, 7.5, 35),
            (104, 2, 3, 1, 28),
        ],
        float,
    )
    step = 2.0 if fine else 5.5
    hand.rings = np.concatenate([[-44], np.arange(-41.5, 98, step), [100, 102, 103.4, 104]])

    def read(s, k):
        # A monotone cubic through the table.
        z, v = rows[:, 0], rows[:, k]
        i = min(len(z) - 2, max(0, int(np.searchsorted(z, s, "right")) - 1))
        slope = np.gradient(v, z)
        h = z[i + 1] - z[i]
        t = np.clip((s - z[i]) / h, 0, 1)
        return (
            (2 * t**3 - 3 * t**2 + 1) * v[i]
            + (t**3 - 2 * t**2 + t) * h * slope[i]
            + (3 * t**2 - 2 * t**3) * v[i + 1]
            + (t**3 - t**2) * h * slope[i + 1]
        )

    def lean(s, y):
        """The knuckles lie on an arc, so the little finger's side ends sooner."""
        return s - smooth(s, 60, 104) * 9.5 * smooth(-y, 5, 46) - smooth(s, 60, 104) * 3 * smooth(y, 22, 46)

    def strap(s):
        return min(smooth(s, 51, 52.5), 1 - smooth(s, 66, 67.5))

    def section(s, a):
        t = 2 / (2.0 + 0.7 * smooth(s, 20, 50))
        c, n = cos(a), sin(a)
        x = read(s, 3) * np.sign(c) * abs(c) ** t
        y = read(s, 4) * np.sign(n) * abs(n) ** t
        return x, y

    def shape(s, a, lift=0.0):
        x, y = section(s, a)
        t = turned(a)
        out = np.array([x / max(1, read(s, 3)) ** 2, y / max(1, read(s, 4)) ** 2])
        out /= max(1e-6, np.linalg.norm(out))
        grow = 0.0
        # Bellows about the wrist and a flat hem where the glove meets its ring.
        if 3 < s < 27:
            grow += 2.4 * bump(s, 15, 12) ** 0.5 * (cos(2 * pi * (s - 15) / 7.4) if fine else 0.4)
        if -13 < s < 3:
            grow += 2.2 * min(smooth(s, -12, -10.5), 1 - smooth(s, 1, 2.5))
        back, face = 1 - smooth(t, 1.0, 1.45), smooth(t, 1.75, 2.1)
        if s > 27:
            # The ball of the thumb and the outer heel stand proud of the hollow.
            grow += face * (4.5 * bump(y, 22, 24) * bump(s, 48, 30) + 1.2 * bump(y, -28, 22) * bump(s, 44, 26))
            grow += 2.4 * strap(s) * (1 - smooth(t, 1.75, 1.9)) * (1 if y < 34 or t < 1.2 else 0.6)
            # Tendons raise the cloth a little behind each knuckle.
            for k, (knuckle, *_rest) in enumerate(FINGERS):
                grow += back * 2.2 * bump(y, knuckle[1], 10) * bump(s, knuckle[2] - 6, 17)
        grow += lift
        return x + out[0] * grow, y + out[1] * grow

    def layer(s, a):
        t = turned(a)
        if s < 3:
            return BLACK
        if s < 27:
            return FLEX
        if strap(s) > 0.5 and t < 1.8:
            return WEB
        return FLEX

    bones = [0, 1, 2]

    def weight(s, p):
        return joint_weights(s, [WRIST[2]], bones, [13])

    def centre(s):
        return np.array([read(s, 1), read(s, 2), s])

    # Lean the front after the shape is known: it depends on where across it is.
    start = hand.count
    hand.tube(
        centre,
        lambda s: np.array([0, 1.0, 0]),
        lambda s: np.array([1.0, 0, 0]),
        shape,
        weight,
        layer,
        48 if fine else 20,
        0,
        0,
    )
    block = hand.points[-1]
    block[:, 2] = [lean(p[2], p[1]) for p in block]
    renormal(hand, start, len(hand.points) - 1)

    def panel(volar, middle, half, height, finish, power, sewn=False):
        """A moulding or a sewn patch that follows the palm, in rings about its middle."""
        around = 48 if fine else 16
        steps = [0.0, 0.18, 0.36, 0.54, 0.70, 0.80, 0.86, 0.90, 0.955, 1.0, 1.02] if fine else [0, 0.5, 0.9, 1, 1.02]
        points, weights, quads, layers = [], [], [], []
        for i, q in enumerate(steps):
            edge = height * (1 - smooth(q, 0.93, 1.0)) - (1.5 if q > 1 else 0)
            for j in range(around):
                a = 2 * pi * j / around
                c, n = cos(a), sin(a)
                y = middle[0] + q * half[0] * np.sign(n) * abs(n) ** (2 / power)
                s = middle[1] + q * half[1] * np.sign(c) * abs(c) ** (2 / power)
                lift = edge
                if fine and not sewn:
                    # A groove inside the rim lets the pad fold.
                    lift -= 0.8 * bump(q, 0.7, 0.12)
                if sewn:
                    lift += 0.5 * bump(q, 0.88, 0.05) - 3.5 * strap(s)
                half_breadth = read(s, 4)
                k = np.clip((y - 0) / half_breadth, -0.995, 0.995)
                t = 2 / (2.0 + 0.7 * smooth(s, 20, 50))
                angle = np.arcsin(np.sign(k) * abs(k) ** (1 / t))
                x, across = shape(s, pi - angle if volar else angle, lift)
                points.append(centre(s) + np.array([x, across, 0]))
                points[-1][2] = lean(s, points[-1][1])
                weights.append(weight(s, None))
            for j in range(around if i else 0):
                k = (j + 1) % around
                quad = ((i - 1) * around + j, (i - 1) * around + k, i * around + k, i * around + j)
                quads.append(quad[::-1] if volar else quad)
                layers.append(WEB if sewn and 0.86 <= 0.5 * (q + steps[i - 1]) < 0.9 else finish)
        hand.add(points, weights, quads, layers)

    panel(False, (0.5, 62), (36, 25), 1.5, SHELL, 3.6, True)
    panel(True, (-1, 84.5), (39, 8.5), 2.0, PAD, 3.2)
    panel(True, (-25, 45), (15.5, 17), 1.4, PAD, 2.8)
    panel(True, (17, 47), (15, 21), 2.0, PAD, 2.6)


def renormal(hand, start, block):
    p = hand.points[block]
    normal = np.zeros_like(p)
    for faces in hand.faces:
        f = np.array([t for t in faces if start <= t[0] < start + len(p)], int)
        if not len(f):
            continue
        f -= start
        n = np.cross(p[f[:, 1]] - p[f[:, 0]], p[f[:, 2]] - p[f[:, 0]])
        for k in range(3):
            np.add.at(normal, f[:, k], n)
    hand.normals[block] = normal / np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-9)


def slab(hand, at, x, y, size, layer, round_=1.5, weights=None):
    """A small moulding with broken edges, laid on the back of the hand."""
    x, y = unit(x), unit(y)
    z = np.cross(x, y)
    w, l, h = (0.5 * v for v in size)
    rings = [(w, l, -h), (w, l, h - round_), (w - round_, l - round_, h)]
    points, quads = [], []
    for a, b, c in rings:
        r = min(a, b) * 0.35
        for cx, cy, start in ((a - r, b - r, 0), (-a + r, b - r, 1), (-a + r, -b + r, 2), (a - r, -b + r, 3)):
            for k in range(3):
                t = pi / 2 * (start + k / 2)
                points.append(at + x * (cx + r * cos(t)) + y * (cy + r * sin(t)) + z * c)
    n = 12
    for i in range(2):
        quads += [(i * n + j, i * n + (j + 1) % n, (i + 1) * n + (j + 1) % n, (i + 1) * n + j) for j in range(n)]
    points.append(at + z * h)
    quads += [(2 * n + j, 2 * n + (j + 1) % n, 3 * n, 3 * n) for j in range(n)]
    hand.add(points, [weights or [(PALM, 1.0)]] * len(points), quads, [layer] * len(quads))


def fittings(hand):
    """The buckle of the palm strap and its tab."""
    up, along = np.array([0, 1.0, 0]), np.array([0, 0, 1.0])
    slab(hand, np.array([23.0, 17, 59.3]), up, along, (17, 19, 4.4), METAL)
    slab(hand, np.array([25.0, 17, 59.3]), up, along, (10, 12.5, 3.4), BLACK, 1.0)
    slab(hand, np.array([22.9, -3, 59.3]), up, along, (13, 11, 3.6), TAB, 1.2)


def build(fine=True):
    hand = Hand()
    palm(hand, fine)
    for i in range(5):
        finger(hand, i, fine)
    fittings(hand)
    return hand


# Poses ---------------------------------------------------------------------


def curl(index, bends, spread=0.0):
    """Turns of the three joints of a finger, as matrices in its parent."""
    d = DIGITS[index]
    side = d.frames[0][:, 1]
    turns = [axis_angle(side, -b) for b in bends]
    turns[0] = axis_angle((1, 0, 0), -spread) @ turns[0]
    return turns


def thumb_to(points, pad):
    """Turns that put the joints of the thumb along these points."""
    d = DIGITS[4]
    turns, parent = [], np.eye(3)
    at = np.array(d.joints[0])
    for k in range(3):
        aim = unit(np.asarray(points[k], float) - at)
        want = frame(aim, pad[k]) @ d.frames[k].T
        turns.append(parent.T @ want)
        parent = want
        at = at + aim * d.lengths[k]
    return turns


class Pose:
    def __init__(self, name, fingers, thumb, grip=((0, 0, 0), np.eye(3))):
        self.name = name
        self.turns = [*fingers, thumb]
        self.grip = grip

    def bones(self, wrist=None):
        """World matrix and origin of every bone, as (rotation, moved pivot)."""
        wrist = np.eye(3) if wrist is None else wrist
        out = [(np.eye(3), np.zeros(3), np.zeros(3))] * BONES
        out[0] = (wrist, WRIST, WRIST)
        out[1] = (halfway(wrist), WRIST, WRIST)
        out[2] = (np.eye(3), WRIST, WRIST)
        for i, d in enumerate(DIGITS):
            parent, moved = np.eye(3), d.joints[0]
            for j in range(3):
                turn = self.turns[i][j]
                out[bone(i, j) - 1] = (parent @ halfway(turn), d.joints[j], moved)
                parent = parent @ turn
                out[bone(i, j)] = (parent, d.joints[j], moved)
                moved = moved + parent @ (d.joints[j + 1] - d.joints[j])
        return out

    def joints(self, index):
        d = DIGITS[index]
        parent, at, out = np.eye(3), d.joints[0], [d.joints[0]]
        for j in range(3):
            parent = parent @ self.turns[index][j]
            at = at + parent @ (d.joints[j + 1] - d.joints[j])
            out.append(at)
        return out


def skin(hand, pose, wrist=None):
    bones = pose.bones(wrist)
    p, n = np.concatenate(hand.points), np.concatenate(hand.normals)
    at, normal = np.zeros_like(p), np.zeros_like(n)
    for i, weights in enumerate(hand.weights):
        for b, w in weights:
            m, pivot, moved = bones[b]
            at[i] += w * (m @ (p[i] - pivot) + moved)
            normal[i] += w * (m @ n[i])
    return at, normal / np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-9)


# How deep the pads give under a firm hold.
GIVE = 1.2


def rope_gap(radius):
    def gap(p):
        return sqrt(p[0] ** 2 + p[2] ** 2) - radius

    return gap


def handle_gap(p):
    """34 by 43 mm with corners of 13 mm."""
    x, z = abs(p[0]) - (17 - 13), abs(p[2]) - (21.5 - 13)
    return sqrt(max(x, 0) ** 2 + max(z, 0) ** 2) + min(max(x, z), 0) - 13


def closing(index, gap, grip, start, limit):
    """Bend a finger until every bone rests on what is held."""
    origin, turn = np.array(grip[0], float), grip[1]
    d = DIGITS[index]

    def cost(bends):
        turns = curl(index, bends)
        parent, at, total = np.eye(3), d.joints[0], 0.0
        for j in range(3):
            parent = parent @ turns[j]
            way = parent @ (d.joints[j + 1] - d.joints[j])
            near = 1e9
            for t in np.linspace(0.25 if j == 0 else 0.1, 0.95, 8):
                p = at + way * t
                r = d.radii[j] * (1 - t) + d.radii[j + 1] * t + 1.4 - GIVE
                near = min(near, gap(turn.T @ (p - origin)) - r)
                # The palm is in the way as well.
                if j == 2 and p[2] < 100:
                    sunk = (-17.5 - 0.0) - (p[0] + r)
                    total += 3 * min(0, sunk) ** 2
            at = at + way
            total += (12 if near < 0 else (0.5, 1.6, 0.8)[j]) * near * near
        a, b, c = bends
        total += 0.004 * (c - 0.62 * b) ** 2
        for v, top in zip(bends, limit):
            total += 0.5 * max(0, v - top) ** 2 + 0.5 * max(0, -v) ** 2
        return total

    best, size = np.array(start, float), 16.0
    value = cost(best)
    while size > 0.05:
        moved = False
        for step in np.array([(1, 0, 0), (0, 1, 0), (0, 0, 1), (1, -1, 0), (0, 1, -1), (1, -1, 1)], float):
            for s in (size, -size):
                c = cost(best + step * s)
                if c < value - 1e-9:
                    best, value, moved = best + step * s, c, True
        if not moved:
            size *= 0.6
    return best, value


# The rope lies across the palm from the crook of the first finger to the heel,
# so that a bent wrist brings it into line with the forearm.
ROPE = 6.5
ROPE_LEAN = 18


def poses():
    lean = axis_angle((1, 0, 0), ROPE_LEAN)
    rope = (np.array([-27.0, 0, 66]), lean)
    handle = (np.array([-34, 9, 100.0]), np.eye(3))
    out = []
    out.append(
        Pose(
            "Relaxed",
            [curl(0, (22, 30, 18), 1), curl(1, (27, 34, 20)), curl(2, (31, 37, 22)), curl(3, (34, 38, 22), -1)],
            thumb_to([(-25, 43, 55), (-36, 52, 84), (-41, 50, 113)], [(-0.3, -0.9, 0.1)] * 3),
        )
    )
    out.append(
        Pose(
            "Flat",
            [curl(0, (4, 9, 6), 2), curl(1, (3, 8, 6)), curl(2, (4, 9, 6), -1), curl(3, (6, 11, 7), -3)],
            thumb_to([(-14, 47, 56), (-17, 66, 80), (-17, 77, 106)], [(-0.75, -0.6, 0.2)] * 3),
        )
    )
    fingers = [closing(i, handle_gap, handle, (30, 70, 45), (95, 112, 80))[0] for i in range(4)]
    out.append(
        Pose(
            "Handle",
            [curl(i, b) for i, b in enumerate(fingers)],
            thumb_to([(-30, 41, 57), (-57, 42, 76), (-70, 35, 101)], [(0.2, -0.9, 0.3), (0.45, -0.8, 0.2), (0.6, -0.7, 0.1)]),
            handle,
        )
    )
    held = [closing(i, rope_gap(ROPE), rope, (88, 88, 45), (102, 112, 80))[0] for i in range(4)]
    out.append(
        Pose(
            "Rope",
            [curl(i, b) for i, b in enumerate(held)],
            thumb_to([(-31, 46, 44), (-59, 46, 62), (-70, 12, 77)], [(0.5, -0.8, 0.2), (0.8, -0.5, 0.2), (0.95, -0.25, 0.2)]),
            rope,
        )
    )
    out.append(
        Pose(
            "Reach",
            [curl(0, (30, 34, 18), 3), curl(1, (34, 38, 20)), curl(2, (38, 42, 22), -1), curl(3, (40, 44, 24), -3)],
            thumb_to([(-34, 40, 54), (-61, 44, 73), (-84, 38, 88)], [(0.3, -0.9, 0.2), (0.4, -0.85, 0.2), (0.5, -0.8, 0.2)]),
            rope,
        )
    )
    return out


def packed(hand, shapes):
    out = BytesIO()

    def put(form, *values):
        out.write(pack("<" + form, *values))

    points, normals = np.concatenate(hand.points) * 0.001, np.concatenate(hand.normals)
    put("4i", MAGIC, len(points), BONES, len(shapes))
    for p, n, w in zip(points, normals, hand.weights):
        w = (w + [(0, 0.0)] * 2)[:2]
        put("6f2Bf", *p, *n, w[0][0], w[1][0], w[0][1])
    for faces in hand.faces:
        # Unity winds the other way round.
        flat = [k for a, b, c in faces for k in (a, b, c)]
        put("i", len(flat))
        put(f"{len(flat)}H", *flat)
    for d in DIGITS:
        for j in range(3):
            put("3f", *(d.joints[j] * 0.001))
    put("3f", *(WRIST * 0.001))
    for shape in shapes:
        origin, turn = shape.grip
        put("7f", *(np.asarray(origin, float) * 0.001), *quaternion(turn))
        for turns in shape.turns:
            for m in turns:
                put("4f", *quaternion(m))
    return gzip.compress(out.getvalue(), 9, mtime=0)


def main():
    hand, shapes = build(), poses()
    data = packed(hand, shapes)
    print(f"Glove.bytes {len(data)} bytes, {hand.count} vertices, {sum(map(len, hand.faces))} triangles")
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)


if __name__ == "__main__":
    main()
