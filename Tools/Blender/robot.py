"""Build the building robot. Run blender -b -t 4 -P Tools/Blender/robot.py.
Append -- FOLDER for studio pictures in a few poses.

Metres. X starboard, Y ahead, Z up, level ground is Z = 0. Links are drawn about their own joints and hang together
in RobotPose.cs, which reads every hard point from the file, so it has no numbers of its own.
"""
import gzip
import io
import sys
from math import acos, atan2, ceil, cos, hypot, pi, radians, sin, sqrt, tan, tau
from pathlib import Path
from struct import pack

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector as V

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[1] / "Assets/Heliopause/Models/Resources/Robot.bytes"
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))

FINISH = ("gum", "iron", "alloy", "ochre", "ochre2", "hot", "steel", "ink", "copper", "cast", "ceramic", "ring", "lamp", "galv", "grip")
LOOK = dict(gum="1b1b1c", iron="2c3033", alloy="565b5c", ochre="a87d1f", ochre2="8a6820", hot="c05414", steel="b4b2aa", ink="0a0d10",
            copper="a4592c", cast="807d76", ceramic="b9a68c", ring="fff0d8", lamp="ffe6c0", galv="85867f", grip="7d7b74")
SLACK = (0, .003, .008, .018)               # How far a surface may stray at each level of detail, metres
FOLD = dict(copper="alloy", ceramic="alloy", ochre2="ochre", cast="alloy", steel="alloy", ink="gum", iron="gum", hot="ochre")

# Running gear: height of the axle and radius to the running face
TX, TW = .365, .185
IDLER, SPROCKET, ROAD = (.52, .185, .115), (-.52, .195, .125), [(.33, .093, .073), (.115, .093, .073), (-.10, .093, .073), (-.315, .093, .073)]
ROCKERS, PIN = ((.33, .115), (-.10, -.315)), .150
SHOES, THICK = 50, .013                     # Shoes on a belt, and the middle of one above the running face
ROLLERS, TOP = (.16, -.20), .262
# Arm
TURRET, SHOULDER = V((0, .385, .468)), .185
L1, L2, ROLL = .72, .66, .425               # Upper arm, forearm, and where the turning part of the forearm begins
FACE, TIP, OTHER = .128, .176, 115          # Magnet and torch from the wrist, and degrees between the two
LIFT_T, LIFT_U = V((0, .062, .098)), V((0, .255, -.040))     # Lifting ram: on the turret, on the upper arm
BEND_U, BEND_F = V((0, .125, .080)), V((0, .100, .068))      # Elbow ram: on the upper arm, on the forearm
HINGE = V((0, .345, .185))                  # The blade swings about this
PUSH_B, PUSH_K = V((.12, .590, .300)), V((.12, .708, .150))  # Its rams: on the hull, on the blade
RACK, PLATE, DEEP = V((0, -.57, .600)), 1.5, .08


# ---------------------------------------------------------------- drawing
level = [0]


def frame(d):
    d = V(d).normalized()
    u = (X if abs(d.x) < .8 else Y).cross(d).normalized()
    return u, d.cross(u)


def curve(p, k):
    out = []
    for i in range(len(p) - 1):
        a, b, c, d = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        for j in range(k):
            t = j / k
            out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-1]]


def rounded(pts, r, k=3):
    """Corners of an outline turned into arcs."""
    out, n = [], len(pts)
    if level[0] >= 2:
        return pts
    k = k if level[0] == 0 else 1
    for i in range(n):
        p, a, b = (V((*pts[(i + j) % n], 0)) for j in (0, -1, 1))
        u, w = (a - p).normalized(), (b - p).normalized()
        g = u.angle(w)
        q = min(r, .45 * min((a - p).length, (b - p).length) * tan(g / 2))
        l_ = q / tan(g / 2)
        c = p + (u + w).normalized() * q / sin(g / 2)
        s, e = p + u * l_ - c, p + w * l_ - c
        t = s.angle(e, 0)
        for j in range(k + 1):
            f = j / k
            v = (s * sin((1 - f) * t) + e * sin(f * t)) / sin(t) if t > 1e-5 else s
            out.append(((c + v).x, (c + v).y))
    return out


def thin(path, closed=False):
    """Steps of a polyline that it needs to stay within the slack."""
    e = max(.0003, .4 * SLACK[level[0]])
    p = [np.array(tuple(q), float) for q in path]
    keep = {0, len(p) - 1}

    def split(a, b):
        if b - a < 2:
            return
        ch = p[b] - p[a]
        far, at = 0, a
        for i in range(a + 1, b):
            t = np.clip(np.dot(p[i] - p[a], ch) / max(np.dot(ch, ch), 1e-12), 0, 1)
            d = np.linalg.norm(p[i] - p[a] - t * ch)
            if d > far:
                far, at = d, i
        if far > e:
            keep.add(at)
            split(a, at)
            split(at, b)
    split(0, len(p) - 1)
    return [path[i] for i in sorted(keep)]


class Part:
    """Collects solids and writes them out as one mesh. Bevels are cut only where they are seen."""
    def __init__(self, bevel=.003):
        self.bevel, self.used = bevel, (0, 0, 0, 0)
        self.v, self.f, self.m, self.u = [], [], [], []

    def seen(self, pts):
        """Too small to be noticed at this level of detail."""
        slack = SLACK[level[0]]
        if not slack:
            return True
        p = np.array([tuple(q) for q in pts])
        p = p - p.mean(0)
        size = sorted(np.ptp(p @ np.linalg.svd(p, full_matrices=False)[2].T, axis=0))[::-1]
        return size[0] >= 3 * slack and size[1] >= 1.5 * slack

    def add(self, pts, faces, mat, bevel=0):
        pts = [V(p) for p in pts]
        shines = mat in ("ring", "lamp")
        if not shines and not self.seen(pts):
            return
        if level[0] >= 2:
            mat = FOLD.get(mat, mat)
        if bevel and level[0] == 0:
            b = bmesh.new()
            vs = [b.verts.new(p) for p in pts]
            for f in faces:
                b.faces.new([vs[i] for i in f])
            bmesh.ops.recalc_face_normals(b, faces=b.faces)
            edges = [e for e in b.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > radians(38)]
            bmesh.ops.bevel(b, geom=edges, offset=bevel, segments=1, profile=.5, affect="EDGES", clamp_overlap=True)
            b.verts.index_update()
            pts, faces = [v.co.copy() for v in b.verts], [[v.index for v in f.verts] for f in b.faces]
            b.free()
        o = len(self.v)
        self.v += pts
        self.f += [tuple(o + i for i in f) for f in faces]
        self.m += [FINISH.index(mat)] * len(faces)
        self.u += [self.used(p) if callable(self.used) else self.used for p in pts]

    def box(self, p, size, mat, rot=None, bevel=None):
        p, h = V(p), V(size) * .5
        q = [V((a * h.x, b * h.y, c * h.z)) for c in (-1, 1) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        if rot is not None:
            q = [rot @ c for c in q]
        least = min(size)
        bevel = (self.bevel if least > 3.2 * self.bevel else 0) if bevel is None else bevel
        self.add([p + c for c in q], [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat, bevel)

    def span(self, x1, x2, y1, y2, z1, z2, mat, bevel=None):
        self.box(((x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2), (abs(x2 - x1), abs(y2 - y1), abs(z2 - z1)), mat, None, bevel)

    def loft(self, loops, mat, cap=True, closed=False, bevel=0):
        n, q = len(loops[0]), len(loops)
        pts = [p for one in loops for p in one]
        faces = []
        for i in range(q if closed else q - 1):
            a, b = i * n, ((i + 1) % q) * n
            faces += [(a + j, a + (j + 1) % n, b + (j + 1) % n, b + j) for j in range(n)]
        if cap and not closed:
            faces += [tuple(reversed(range(n))), tuple(range(n * (q - 1), n * q))]
        self.add(pts, faces, mat, bevel)

    def slab(self, poly, t, mat, bevel=None):
        poly = [V(p) for p in poly]
        n = (poly[1] - poly[0]).cross(poly[2] - poly[1]).normalized()
        self.loft([poly, [p + n * t for p in poly]], mat, bevel=self.bevel if bevel is None else bevel)

    def prism(self, poly, axis, a, b, mat, bevel=None):
        def at(p, d):
            return V((d, p[0], p[1])) if axis == "x" else V((p[0], d, p[1])) if axis == "y" else V((p[0], p[1], d))
        self.loft([[at(p, a) for p in poly], [at(p, b) for p in poly]], mat, bevel=self.bevel if bevel is None else bevel)

    def lathe(self, o, axis, prof, mat, seg=24, closed=False):
        o, axis = V(o), V(axis).normalized()
        u, w = frame(axis)
        prof = thin([(max(r, 0), h) for r, h in prof] + ([prof[0]] if closed else []))
        if closed:
            prof = prof[:-1]
        big = max(r for r, _ in prof)
        e = max(.0004, .45 * SLACK[level[0]])
        n = max(5 if level[0] else 6, min(seg, ceil(pi / acos(max(-1, 1 - e / max(big, e * 1.01))))))
        ring = [u * cos(t * tau / n) + w * sin(t * tau / n) for t in range(n)]
        pts, faces, at = [], [], []
        if not self.seen([o + axis * h + d * r for r, h in prof for d in ring]) and mat not in ("ring", "lamp"):
            return
        for r, h in prof:                   # A ring that closes to a point is one vertex
            at.append((len(pts), r < 1e-5))
            pts += [o + axis * h] if r < 1e-5 else [o + axis * h + d * r for d in ring]
        for i in range(len(prof) if closed else len(prof) - 1):
            (a, pa), (b, pb) = at[i], at[(i + 1) % len(prof)]
            for j in range(n):
                k = (j + 1) % n
                if pa and pb:
                    continue
                faces.append((a, b + k, b + j) if pa else (a + j, a + k, b) if pb else (a + j, a + k, b + k, b + j))
        self.add(pts, faces, mat)

    def cyl(self, a, b, r, mat, seg=16):
        a, b = V(a), V(b)
        n = (b - a).length
        c = min(.0025, r * .25, n * .25) if level[0] == 0 else 0
        self.lathe(a, b - a, [(0, 0), (r - c, 0), (r, c), (r, n - c), (r - c, n), (0, n)] if c else [(0, 0), (r, 0), (r, n), (0, n)], mat, seg)

    def tube(self, pts, r, mat, seg=10, smooth=4):
        pts = [V(p) for p in pts]
        if smooth and len(pts) > 2:
            pts = curve(pts, smooth)
        pts = thin(pts)
        if level[0]:
            seg = max(4, seg // (level[0] + 1))
        loops, u = [], None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if u is None:
                u, w = frame(d)
            u = (u - d * u.dot(d)).normalized()
            w = d.cross(u)
            loops.append([p + (u * cos(t * tau / seg) + w * sin(t * tau / seg)) * r for t in range(seg)])
        self.loft(loops, mat)

    def beam(self, a, b, w, h, mat, up=Z):
        a, b = V(a), V(b)
        d = (b - a).normalized()
        if abs(d.dot(up)) > .98:
            up = Y if abs(d.y) < .9 else X
        s = d.cross(up).normalized()
        t = s.cross(d)
        q = [s * (x * w / 2) + t * (y * h / 2) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        self.loft([[a + c for c in q], [b + c for c in q]], mat, bevel=self.bevel)

    def bolts(self, pts, n, r, mat, h=.005):
        """Six flats and a flat top."""
        if level[0]:
            return
        for p in pts:
            self.lathe(V(p) - V(n) * .001, n, [(r, 0), (r * .92, h + .001), (0, h + .001)], mat, 6)


def disc(c, a, r, n, k=0.):
    u, w = frame(V(a))
    return [V(c) + (u * cos(i * tau / n + k) + w * sin(i * tau / n + k)) * r for i in range(n)]


def barrel(p, c, half, r, mat, cap="iron", bolts=5, seg=22):
    """A joint motor: ribbed can, two caps and bolts."""
    c, b = V(c), r * .10
    p.lathe(c - X * half, X, [(r * .84, 0), (r - b, 0), (r, b), (r, half * .56), (r * .93, half * .62), (r * .93, half * .74), (r, half * .80),
                              (r, half * 1.20), (r * .93, half * 1.26), (r * .93, half * 1.38), (r, half * 1.44), (r, 2 * half - b), (r - b, 2 * half), (r * .84, 2 * half)], mat, seg)
    for s in (-1, 1):
        q = c + X * s * half
        p.lathe(q - X * s * .001, X * s, [(r * .86, 0), (r * .86, .007), (r * .80, .010), (0, .010)], cap, seg)
        p.bolts([v + X * s * .009 for v in disc(q, X, r * .63, bolts, .3)], X * s, r * .085, "steel", .006)


def ramp(a, b, x):
    t = max(0., min(1., (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- the machine
def shoe():
    """One link of a belt about its own middle: Y the way it runs, Z away from the wheels."""
    p = Part(0)
    pitch = PITCH
    p.used = (0, 0, 0, .5)
    p.box((0, 0, 0), (TW, pitch * .80, .014), "gum")
    p.prism([(-pitch * .16, .006), (pitch * .16, .006), (pitch * .10, .022), (-pitch * .10, .022)], "x", -TW * .48, TW * .48, "gum")
    if level[0] < 2:
        p.box((0, -pitch * .46, 0), (TW * 1.03, pitch * .20, .010), "cast")
        p.prism([(-pitch * .22, -.007), (pitch * .22, -.007), (pitch * .10, -.030), (-pitch * .10, -.030)], "x", -.014, .014, "iron")
    return p


def road(r=ROAD[0][2], seg=14):
    """Two discs on one axle with rubber tyres. The guide teeth of the belt run between them. Its face looks to starboard."""
    p = Part(0)
    p.used = (.25, 0, 0, .45)
    if level[0] == 3:
        p.lathe(-X * .075, X, [(0, 0), (r, 0), (r, .150), (0, .150)], "gum", 10)
        return p
    for k in (-1, 1):
        o = X * k * .017
        p.lathe(o, X * k, [(r * .92, 0), (r, .005), (r, .052), (r * .92, .058)] + ([(r * .80, .058)] if k > 0 else [(r * .30, .058)]), "gum", seg)
        p.lathe(o, X * k, [(r * .93, 0), (r * .30, 0)], "alloy", seg)
    p.lathe(X * .017, X, [(r * .80, .057), (r * .74, .044), (r * .40, .041), (r * .32, .063), (0, .063)], "alloy", seg)
    p.bolts(disc(X * .058, X, r * .57, 5), X, r * .075, "steel", .006)
    p.lathe(X * .079, X, [(r * .22, 0), (r * .22, .010), (r * .13, .017), (0, .017)], "hot", 12)
    p.lathe(-X * .02, X, [(r * .30, 0), (r * .30, .04)], "iron", 8)
    return p


def idler():
    return road(IDLER[2], 26)


def sprocket():
    """Drives the belt. Its face looks to starboard too."""
    p = Part(.0015)
    r = SPROCKET[2]
    p.used = (.35, 0, .2, .3)
    p.lathe(-X * .078, X, [(r * .30, 0), (r * .64, 0), (r * .70, .008), (r * .70, .148), (r * .64, .156)], "cast", 24)
    for k in range(TEETH if level[0] < 2 else 0):
        a = k * tau / TEETH
        q = V((0, cos(a), sin(a)))
        t = X.cross(q)
        for e in (-.052, .052):
            c = X * e
            at = lambda x, h, w: c + X * x + q * r * h + t * w  # noqa: E731
            p.loft([[at(-.008, .62, -.013), at(.008, .62, -.013), at(.008, .62, .013), at(-.008, .62, .013)],
                    [at(-.007, .99, -.007), at(.007, .99, -.007), at(.007, .99, .007), at(-.007, .99, .007)]], "cast")
    p.lathe(X * .077, X, [(r * .62, 0), (r * .60, .014), (r * .44, .022), (r * .30, .022), (r * .27, .034), (0, .034)], "iron", 22)
    p.bolts(disc(X * .098, X, r * .42, 8), X, .008, "steel", .006)
    return p


def rocker():
    """Carries two wheels about its middle, on the pin of the track frame."""
    p = Part(.002)
    h, m = (ROCKERS[0][0] - ROCKERS[0][1]) / 2, PIN
    p.used = (.2, 0, .2, .7)
    arm = [(h + .024, .093 - m), (h + .010, .116 - m), (.030, .172 - m), (-.030, .172 - m), (-h - .010, .116 - m), (-h - .024, .093 - m), (-h, .074 - m), (0, .122 - m), (h, .074 - m)]
    p.prism(rounded(arm, .008, 2), "x", -.0135, .0135, "alloy")
    p.cyl((-.030, 0, 0), (.030, 0, 0), .019, "steel", 14)
    return p


def hull():
    b, d = Part(.004), Part(.002)
    paint = lambda q: (.35 + .25 * ramp(.30, .52, abs(q.y) / 1.2), 0, .25 * ramp(.46, .36, q.z), .35 + .5 * ramp(.42, .34, q.z))  # noqa: E731
    b.used, d.used = (0, 0, .2, .8), paint
    b.prism([(-.52, .15), (-.57, .22), (-.57, .37), (.50, .37), (.575, .30), (.575, .20), (.50, .13)], "x", -.243, .243, "iron")
    b.used = paint
    b.prism(rounded([(-.575, .352), (-.585, .47), (-.555, .515), (.10, .515), (.20, .485), (.575, .475), (.625, .435), (.625, .36), (.59, .335)], .022), "x", -.262, .262, "ochre")
    for s in (-1, 1):
        # Mudguards in three plates
        b.used = lambda q: (.30, 0, .2, .55)
        for y0, y1, m in ((-.60, -.205, "ochre"), (-.195, .215, "ochre2"), (.225, .56, "ochre")):
            b.span(s * .258, s * .475, y0, y1, .358, .370, m, .0025)
            b.span(s * .465, s * .475, y0, y1, .318, .360, m, .002)
            d.bolts([(s * x, y, .370) for x in (.285, .452) for y in (y0 + .03, y1 - .03)], Z, .007, "steel", .005)
        for y0, y1, z1 in ((.56, .67, .300), (-.60, -.70, .295)):
            b.slab([V((s * .262, y0, .358)), V((s * .475, y0, .358)), V((s * .475, y1, z1)), V((s * .262, y1, z1))], .011 if (y1 - y0) * s > 0 else -.011, "ochre", .0025)
        for y in (.67, -.70):
            b.box((s * .368, y + (.004 if y > 0 else -.004), .235), (.205, .008, .13), "gum", None, 0)
        # Side above the guards: louvres and a bolted panel
        d.used = (.2, 0, .3, .6)
        for i in range(7):
            d.box((s * .264, -.47 + i * .030, .440), (.012, .017, .072), "iron", Matrix.Rotation(radians(24 * s), 3, "Z"), 0)
        d.used = (.15, 0, .3, .3)
        d.span(s * .260, s * .268, -.20, .055, .385, .500, "ochre2")
        d.bolts([(s * .268, y, z) for y in (-.185, .040) for z in (.398, .487)], X * s, .006, "steel", .004)
        # Handles to lift or right it by
        d.used = (.1, 0, 0, 0)
        d.tube([(s * .280, .235, .482), (s * .305, .236, .515), (s * .328, .242, .547), (s * .336, .264, .562), (s * .336, .401, .562), (s * .328, .423, .547), (s * .305, .429, .515), (s * .280, .43, .482)], .0115, "hot", 9, 2)
        for y in (.235, .43):
            d.lathe(V((s * .272, y, .473)), V((s, 0, 1)), [(.022, 0), (.022, .014), (.014, .020), (0, .020)], "iron", 14)
        # Rails of the rack: channel, rubber, two holding magnets each
        b.used = (.30, 0, 0, .45)
        b.span(s * .225, s * .275, -.60, .14, .548, .580, "iron", .0025)
        d.used = (0, 0, 0, .4)
        d.span(s * .232, s * .268, -.595, .135, .580, .592, "gum")
        d.used = (.3, 0, 0, .3)
        for y in (-.52, -.24, .06):
            d.span(s * .235, s * .265, y - .025, y + .025, .505, .550, "alloy")
        for y in (-.42, -.08):
            d.box((s * .25, y, .589), (.062, .085, .014), "alloy")
            d.box((s * .25, y, .5975), (.044, .066, .005), "steel", None, 0)
            d.box((s * .25, y, .598), (.012, .068, .006), "copper", None, 0)
        d.used = (.7, 0, 0, .1)
        d.box((s * .25, -.612, .572), (.058, .018, .052), "hot")
        # Frame between the runs of the belt
        x = s * TX
        b.used = (.15, 0, .5, .95)
        b.prism(rounded([(.45, .160), (.47, .205), (.40, .235), (-.38, .235), (-.45, .205), (-.43, .165)], .02, 2), "x", x - .036, x - .0145, "ochre2")
        b.prism(rounded([(.45, .160), (.47, .205), (.40, .235), (-.38, .235), (-.45, .205), (-.43, .165)], .02, 2), "x", x + .0145, x + .036, "ochre2")
        for y in (.225, -.225):
            b.beam((s * .24, y, .19), (x, y, .19), .05, .045, "iron")
        for y0 in ROLLERS:
            d.lathe(V((x - .05, y0, TOP)), X, [(0, 0), (.026, 0), (.026, .034), (.014, .036), (.014, .064), (.026, .066), (.026, .10), (0, .10)], "alloy", 14)
            d.box((x, y0, .240), (.026, .022, .040), "iron", None, 0)
        d.cyl((x + s * .026, .36, .185), (x + s * .026, .50, .185), .010, "steel", 10)
        d.cyl((x - s * .026, .36, .185), (x - s * .026, .50, .185), .010, "steel", 10)
        # Eyes that the blade swings on
        d.box((s * .225, .345, .185), (.030, .070, .070), "iron")
    # Deck: the lid over the cell, cooling fins, tie points
    d.used = (.4, 0, 0, .8)
    b.used = (.2, 0, 0, .9)
    b.span(-.195, .195, -.555, -.255, .512, .532, "alloy", .002)
    d.box((0, -.405, .536), (.355, .265, .010), "ochre2")
    d.bolts([(x, y, .541) for x in (-.16, .16) for y in (-.51, -.30)], Z, .008, "steel", .005)
    for i in range(11):
        d.box((-.165 + i * .033, -.105, .530), (.006, .215, .034), "iron", None, 0)
    d.span(-.185, .185, -.222, -.214, .512, .552, "alloy", 0)
    d.span(-.185, .185, .002, .010, .512, .552, "alloy", 0)
    # Back: two copper shoes for the charger
    d.used = (.3, 0, .2, .6)
    b.prism([(-.20, .20), (.20, .20), (.20, .345), (-.20, .345)], "y", -.588, -.566, "alloy")
    for x in (-.105, .105):                 # Where the rails of the charger are
        d.box((x, -.592, .265), (.060, .016, .100), "gum")
        d.box((x, -.602, .265), (.036, .014, .078), "copper", None, .002)
    # Nose: one lamp off the middle, and a dark window for the eye between the rams
    d.used = (.2, 0, 0, .1)
    d.box((.185, .626, .398), (.108, .014, .044), "iron", None, .002)
    d.box((.185, .6325, .398), (.090, .006, .026), "lamp", None, .001)
    d.box((-.115, .626, .398), (.205, .012, .044), "iron", None, .002)
    d.box((-.115, .6315, .398), (.190, .005, .030), "ink", None, .001)
    for s in (-1, 1):
        d.beam(PUSH_B * 1 if s > 0 else V((-PUSH_B.x, PUSH_B.y, PUSH_B.z)), V((s * PUSH_B.x, .55, .300)), .050, .044, "iron")
    # The seat of the arm
    d.lathe(TURRET - Z * .006, Z, [(.140, 0), (.140, .010), (.132, .016), (.128, .016), (0, .016)], "iron", 36)
    return [b, d]


def blade():
    """Levels the bed. Set down, it is the foot that keeps the robot from tipping."""
    b, d = Part(.003), Part(.002)
    worn = lambda q: (1.0 * ramp(.150, .035, q.z) + .35, 0, 0, .15)  # noqa: E731
    steps = 9 if level[0] == 0 else 5 if level[0] == 1 else 3
    prof = [(.735 + .055 * ((z - .100) / .09) ** 2, z) for z in np.linspace(.010, .190, steps)]
    back = [(y - .013, z) for y, z in reversed(prof)]
    b.used = worn
    for x0, x1 in ((-.49, -.1655), (-.1625, .1625), (.1655, .49)):
        b.prism(prof + back, "x", x0, x1, "ochre", .002)
    b.used = (1, 0, 0, .1)
    b.prism([(.786, .003), (.800, .003), (.776, .058), (.764, .055)], "x", -.495, .495, "cast", .0015)
    d.bolts([(x, .779, .036) for x in np.linspace(-.44, .44, 9)], V((0, .92, .38)).normalized(), .009, "cast", .007)
    b.used = d.used = (.2, 0, .3, .7)
    for x in (-.30, -.05, .05, .30):
        b.slab([V((x - .006, .737, .03)), V((x - .006, .737, .175)), V((x - .006, .690, .135)), V((x - .006, .690, .07))], .012, "alloy", 0)
    b.beam((-.40, .695, .100), (.40, .695, .100), .035, .055, "iron")
    for s in (-1, 1):
        b.beam((s * .2525, .335, .186), (s * .2525, .700, .100), .018, .050, "alloy")
        d.cyl((s * .2525 - s * .046, HINGE.y, HINGE.z), (s * .2525 + s * .013, HINGE.y, HINGE.z), .019, "steel", 14)
        d.cyl((s * PUSH_K.x - .024, PUSH_K.y, PUSH_K.z), (s * PUSH_K.x + .024, PUSH_K.y, PUSH_K.z), .013, "steel", 12)
        d.box((s * PUSH_K.x, .716, .140), (.034, .036, .034), "alloy")
    return [b, d]


def ram(r, length):
    """A cylinder along +Y from its eye, open at the far end."""
    p = Part(0)
    p.used = (.3, 0, .3, .3)
    p.lathe(-Y * r * .9, Y, [(0, 0), (r * .8, 0), (r, r * .4), (r, length), (r * 1.18, length + r * .1), (r * 1.18, length + r * .9), (r * .62, length + r * .9), (r * .55, length)], "alloy", 18)
    p.cyl((-r * 1.15, 0, 0), (r * 1.15, 0, 0), r * .55, "steel", 10)
    return p


def rod(r, length):
    """Its rod along +Y from the eye at the other end."""
    p = Part(0)
    p.used = (0, 0, 0, 0)
    p.lathe(Y * r * .5, Y, [(r * .48, 0), (r * .48, length - r * .5), (0, length - r * .5)], "steel", 14)
    p.lathe(-Y * r * .8, Y, [(0, 0), (r * .7, 0), (r * .92, r * .5), (r * .92, r * 1.5), (r * .55, r * 1.9), (r * .45, r * 1.9)], "iron", 14)
    return p


def turret():
    b, d = Part(.0025), Part(.0015)
    wear = (.18, 0, .1, .3)
    b.used = d.used = wear
    b.lathe(V((0, 0, 0)), Z, [(.128, 0), (.128, .012), (.118, .018), (.118, .022), (0, .022)], "iron", 40)
    b.bolts(disc((0, 0, .011), Z, .1225, 10), Z, .005, "steel", .004)
    d.lathe(V((0, 0, .021)), Z, [(.106, 0), (.1155, .001), (.1165, .013), (.1155, .026), (.106, .027)], "ring", 44)
    b.lathe(V((0, 0, .046)), Z, [(0, 0), (.119, 0), (.119, .010), (.108, .020), (.100, .045), (0, .045)], "ochre", 40)
    for s in (-1, 1):
        b.prism(rounded([(-.075, .085), (.075, .085), (.062, .175), (.035, .222), (-.035, .222), (-.062, .175)], .03), "x", s * .062, s * .088, "ochre", .0025)
        d.bolts([(s * .088, y, .108) for y in (-.05, .05)], X * s, .007, "steel", .005)
    barrel(b, (0, 0, SHOULDER), .115, .054, "alloy")
    # The reel of welding wire with its guard
    c = V((-.130, -.012, SHOULDER))
    d.used = (.3, 0, 0, .1)
    d.lathe(c, -X, [(0, 0), (.082, 0), (.082, .004), (.036, .006)], "iron", 22)
    d.lathe(c - X * .046, -X, [(.036, 0), (.082, .002), (.082, .006), (.02, .006), (.02, .014), (0, .014)], "iron", 22)
    turns = [(.052, 0)] + [(q, h) for k in range(5) for q, h in ((.0645 + .0012 * (k % 2), .0004 + k * .0075), (.0678 + .0012 * (k % 2), .0037 + k * .0075))] + [(.052, .0378)]
    d.lathe(c - X * .0065, -X, turns, "copper", 20)
    d.tube([c + V((-.066, 0, .080)), c + V((-.066, .055, .066)), c + V((-.066, .086, 0)), c + V((-.066, .055, -.066))], .005, "hot", 8, 4)
    d.box((0, -.093, .118), (.09, .022, .055), "alloy")
    # Where the hoses leave the turret
    for y, r in ((-.085, .020), (-.050, .014)):
        d.lathe(V((.086, y, .046)), Z, [(r, 0), (r, .018), (r * .8, .024), (0, .024)], "alloy", 14)
    d.box((LIFT_T.x, LIFT_T.y + .004, .086), (.052, .036, .030), "iron")
    return [b, d]


def upper():
    b, d, l_ = Part(.003), Part(.0015), L1
    b.used = d.used = (.18, 0, .15, .25)
    b.prism(rounded([(-.010, -.040), (.07, -.050), (l_ * .55, -.034), (l_ - .03, -.030), (l_ + .005, -.012), (l_ + .005, .022), (l_ - .04, .034), (l_ * .50, .048), (.08, .058), (-.010, .044)], .018), "x", -.040, .040, "ochre")
    for s in (-1, 1):
        b.prism(rounded([(.085, -.024), (l_ * .52, -.012), (l_ * .52, .022), (.085, .036)], .012, 2), "x", s * .039, s * .046, "ochre2", .002)
        b.prism(rounded([(l_ * .60, -.012), (l_ - .085, -.010), (l_ - .085, .014), (l_ * .60, .020)], .010, 2), "x", s * .039, s * .046, "ochre2", .002)
        d.bolts([(s * .046, y, z) for y, z in ((.105, -.006), (.105, .020), (l_ * .49, 0), (l_ * .49, .014))], X * s, .0052, "steel", .004)
        # The fork that holds the elbow
        b.prism(rounded([(l_ - .11, -.026), (l_ + .012, -.036), (l_ + .036, 0), (l_ + .012, .036), (l_ - .11, .028)], .016, 2), "x", s * .094, s * .104, "ochre", .002)
        b.box((s * .066, l_ - .105, 0), (.066, .040, .044), "ochre")
    b.lathe(V((-.105, l_, 0)), X, [(0, 0), (.024, 0), (.024, .210), (0, .210)], "steel", 16)
    d.box((0, BEND_U.y, .058), (.05, .040, .026), "alloy")
    d.cyl((-.034, BEND_U.y, BEND_U.z), (.034, BEND_U.y, BEND_U.z), .010, "steel", 12)
    d.box((0, LIFT_U.y, -.036), (.044, .036, .020), "alloy")
    d.cyl((-.030, LIFT_U.y, LIFT_U.z), (.030, LIFT_U.y, LIFT_U.z), .010, "steel", 12)
    for y in (.20, .42):                    # Clips of the hoses
        d.box((.056, y, .012), (.026, .022, .052), "iron")
    return [b, d]


def fore():
    b, d = Part(.0025), Part(.0015)
    b.used = d.used = (.18, 0, .15, .25)
    barrel(b, (0, 0, 0), .090, .050, "alloy")
    b.prism(rounded([(-.042, -.030), (.045, -.036), (.12, -.030), (.12, .030), (.045, .042), (-.042, .030)], .014), "x", -.034, .034, "ochre")
    b.lathe(V((0, .10, 0)), Y, [(.036, 0), (.036, .020), (.0295, .030), (.0295, ROLL - .132), (.037, ROLL - .124), (.037, ROLL - .106), (0, ROLL - .106)], "ochre", 24)
    for y in (.20, .33):
        d.lathe(V((0, y, 0)), Y, [(.029, 0), (.0345, 0), (.0345, .018), (.029, .018)], "iron", 20)
        d.box((.043, y + .009, 0), (.028, .016, .026), "iron")
    d.box((-.046, .17, .004), (.036, .100, .056), "alloy")
    d.box((-.066, .17, .004), (.006, .080, .040), "ochre2")
    d.lathe(V((-.046, .218, .004)), Y, [(.014, 0), (.014, .026), (.008, .034), (0, .034)], "copper", 14)
    d.box((0, BEND_F.y, .044), (.040, .036, .030), "alloy")
    d.cyl((-.028, BEND_F.y, BEND_F.z), (.028, BEND_F.y, BEND_F.z), .009, "steel", 12)
    # Rotary union: the hoses end here, before the part that turns
    d.used = (.3, 0, .1, .2)
    d.lathe(V((0, ROLL - .040, 0)), Y, [(.030, 0), (.040, .002), (.040, .030), (.033, .034), (0, .034)], "alloy", 24)
    d.box((.046, ROLL - .025, .004), (.030, .026, .046), "alloy")
    return [b, d]


def wrist():
    """The part of the forearm that turns about its length, and the fork of the head. Origin at the head's axle."""
    b, d = Part(.002), Part(.0015)
    g = ROLL - L2
    b.used = d.used = (.18, 0, .1, .15)
    b.lathe(V((0, g, 0)), Y, [(0, 0), (.037, 0), (.037, .012), (.031, .018), (.031, -g - .092), (.035, -g - .086), (.035, -g - .070), (0, -g - .070)], "ochre", 24)
    d.lathe(V((0, g + .012, 0)), Y, [(.031, 0), (.0385, .003), (.0385, .009), (.031, .012)], "hot", 24, True)
    b.box((0, -.062, 0), (.146, .026, .050), "ochre")
    for s in (-1, 1):
        b.prism(rounded([(-.075, -.025), (.010, -.029), (.028, 0), (.010, .029), (-.075, .025)], .010, 2), "x", s * .060, s * .073, "ochre", .002)
        d.lathe(V((s * .072, 0, 0)), X * s, [(.021, 0), (.021, .006), (.014, .010), (0, .010)], "steel", 14)
    return [b, d]


def head():
    """Magnet along +Y, torch OTHER degrees from it on the drum. The magnet's cross turns on its own, see pads."""
    b, d = Part(.002), Part(.0012)
    b.used = d.used = (.3, 0, .1, .1)
    barrel(b, (0, 0, 0), .058, .044, "alloy", bolts=4, seg=18)
    b.lathe(V((0, .036, 0)), Y, [(.024, 0), (.024, .034), (.030, .038), (.030, .046), (0, .046)], "alloy", 20)
    m = Matrix.Rotation(radians(OTHER), 3, "X")
    ax, o = m @ Y, lambda x, y, z: m @ V((x, y, z))  # noqa: E731
    b.lathe(o(0, .036, 0), ax, [(.027, 0), (.027, .030), (.021, .040), (.021, .078), (.017, .084), (0, .084)], "alloy", 18)
    if level[0] == 0:
        for i in range(3):
            d.lathe(o(0, .048 + i * .0085, 0), ax, [(.025, 0), (.031, .001), (.031, .004), (.025, .005)], "iron", 14)
    d.used = (0, .62, 0, 0)
    d.lathe(o(0, .100, 0), ax, [(.0165, 0), (.0225, .002), (.0225, .014), (.0165, .016)], "copper", 18, True)
    d.used = (.3, .5, .5, 0)
    d.lathe(o(0, .115, 0), ax, [(.0165, 0), (.0165, .022), (.0105, .046), (.0085, .046), (.0085, .034), (0, .034)], "ceramic", 18)
    d.cyl(o(0, .145, 0), o(0, TIP, 0), .003, "copper", 7)
    # Two glands for the wire and the gas
    d.used = (.2, 0, .1, 0)
    d.lathe(o(-.024, .030, .034), m @ V((0, -.3, 1)), [(.010, 0), (.010, .016), (.006, .020), (0, .020)], "steel", 10)
    return [b, d]


def pads():
    """Four magnets on a cross, origin at the wrist, turning about +Y."""
    b, d = Part(.002), Part(0)
    b.used = d.used = (.6, 0, .1, .1)
    b.box((0, .086, 0), (.254, .015, .046), "iron")
    b.box((0, .0865, 0), (.046, .0152, .254), "iron")
    b.box((0, .080, 0), (.096, .016, .096), "ochre")
    for x, z in ((-.106, 0), (.106, 0), (0, -.106), (0, .106)):
        d.lathe(V((x, .092, z)), Y, [(.026, 0), (.031, .005), (.031, .024), (.027, .028), (.022, .028), (.022, FACE - .092)], "alloy", 16)
        d.lathe(V((x, .100, z)), Y, [(.030, 0), (.0332, .001), (.0332, .008), (.030, .009)], "copper", 16)
        d.lathe(V((x, FACE - .002, z)), Y, [(.0245, 0), (.0245, .002), (0, .002)], "steel", 16)
    return [b, d]


def plate():
    """1.5 m square, 8 cm deep, 30 kg: a tray of steel, open below. Upper face at the origin."""
    b, d = Part(.003), Part(0)
    h, t = PLATE / 2 - .006, DEEP
    b.used = lambda q: (.45 + .4 * ramp(.60, .74, max(abs(q.x), abs(q.y))), 0, 0, .25)
    n = 1 if level[0] > 1 else 6
    step = 2 * (h - .040) / n
    b.v += [V((-h + .040 + i * step, -h + .040 + j * step, -.001)) for j in range(n + 1) for i in range(n + 1)]
    b.u += [b.used(q) for q in b.v]
    b.f += [(j * (n + 1) + i, j * (n + 1) + i + 1, (j + 1) * (n + 1) + i + 1, (j + 1) * (n + 1) + i) for j in range(n) for i in range(n)]
    b.m += [FINISH.index("grip")] * (n * n)
    for s in (-1, 1):
        b.span(s * (h - .042), s * h, -h, h, -t, 0, "galv")
        b.span(-h + .042, h - .042, s * (h - .042), s * h, -t, 0, "galv")
    d.used = (.1, 0, .3, .6)
    if level[0] < 2:
        for i in range(-2, 3):
            d.span(i * .245 - .003, i * .245 + .003, -h + .04, h - .04, -t + .004, -.006, "galv", 0)
            d.span(-h + .04, h - .04, i * .245 - .003, i * .245 + .003, -t + .004, -.006, "galv", 0)
    d.span(-h + .04, h - .04, -h + .04, h - .04, -.010, -.004, "galv", 0)
    d.used = (.5, 0, .3, .2)
    for x in (-1, 1):
        for y in (-1, 1):
            c = V((x * (h - .085), y * (h - .085), -.0045))
            if level[0] > 1:
                continue
            d.lathe(c, Z, [(.044, 0), (.044, .005), (.040, .0062), (.022, .0062), (.020, .004), (0, .004)], "cast" if level[0] == 0 else "galv", 22)
            d.lathe(c + Z * .003, Z, [(.013, 0), (.013, .0035), (0, .0035)], "steel" if level[0] == 0 else "galv", 6)
    return [b, d]


# ---------------------------------------------------------------- belt
def outline(circles, off=THICK, n=220):
    """The belt round its wheels as a closed polyline, with the length so far."""
    pts = sorted({(round(y + (r + off) * cos(a), 6), round(z + (r + off) * sin(a), 6)) for y, z, r in circles for a in np.linspace(0, tau, n, endpoint=False)})
    cr = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])  # noqa: E731
    lo, hi = [], []
    for q in pts:
        while len(lo) > 1 and cr(lo[-2], lo[-1], q) <= 0:
            lo.pop()
        lo.append(q)
    for q in reversed(pts):
        while len(hi) > 1 and cr(hi[-2], hi[-1], q) <= 0:
            hi.pop()
        hi.append(q)
    h = np.array(lo[:-1] + hi[:-1])
    h = np.vstack([h, h[:1]])
    return h, np.r_[0, np.cumsum(np.hypot(*np.diff(h, axis=0).T))]


BELT = outline([IDLER, SPROCKET] + ROAD)
PITCH = BELT[1][-1] / SHOES
TEETH = round(tau * (SPROCKET[2] + THICK) / PITCH)

PARTS = dict(Hull=hull, Blade=blade, Turret=turret, Upper=upper, Fore=fore, Wrist=wrist, Head=head, Pads=pads, Plate=plate,
             Shoe=shoe, Road=road, Idler=idler, Sprocket=sprocket, Rocker=rocker,
             Lift=lambda: ram(.021, .150), LiftRod=lambda: rod(.021, .175), Bend=lambda: ram(.018, .250), BendRod=lambda: rod(.018, .290),
             Push=lambda: ram(.019, .105), PushRod=lambda: rod(.019, .115))


# ---------------------------------------------------------------- writing
def materials():
    for name in FINISH:
        m = bpy.data.materials.new(name)
        c = [(int(LOOK[name][i:i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)] + [1]
        s = m.node_tree.nodes["Principled BSDF"].inputs
        s["Base Color"].default_value = c
        s["Metallic"].default_value = .8 if name in ("alloy", "steel", "copper", "cast", "galv", "grip") else 0
        s["Roughness"].default_value = .7 if name == "gum" else .42
        if name in ("ring", "lamp"):
            s["Emission Color"].default_value, s["Emission Strength"].default_value = c, 3


def bake(name, drawn):
    drawn = drawn if isinstance(drawn, list) else [drawn]
    v, f, m, u = [], [], [], []
    for p in drawn:
        o = len(v)
        v += p.v
        u += p.u
        m += p.m
        f += [tuple(o + i for i in q) for q in p.f]
    if not f:
        return None
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(p) for p in v], [], f)
    for k in FINISH:
        mesh.materials.append(bpy.data.materials[k])
    mesh.polygons.foreach_set("material_index", m)
    mark = mesh.attributes.new("used", "FLOAT_COLOR", "POINT")
    mark.data.foreach_set("color", [min(1., max(0., c)) for q in u for c in q])
    b = bmesh.new()
    b.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(b, faces=[x for x in b.faces if not name.startswith("Plate") or x.material_index != FINISH.index("grip")])
    crease = radians(50 if level[0] == 0 else 40 if level[0] == 1 else 62)
    for x in b.faces:
        x.smooth = True
    for e in b.edges:
        e.smooth = e.calc_face_angle(0) < crease
    b.to_mesh(mesh)
    b.free()
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    w = obj.modifiers.new("Area", "WEIGHTED_NORMAL")
    w.keep_sharp, w.weight = True, 80
    done = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    obj.modifiers.clear()
    obj.data = done
    return obj


def write(stream, obj):
    """Position, normal and four bytes of wear for a vertex. Each finish owns a run of vertices and an index list."""
    if not obj:
        stream.write(pack("<II", 0, 0))
        return 0
    mesh, runs, count = obj.data, {}, 0
    normals, used, loops, pts = mesh.corner_normals, mesh.attributes["used"].data, mesh.loops, mesh.vertices
    for tri in mesh.loop_triangles:
        if tri.area < 1e-10:
            continue
        unique, indices = runs.setdefault(tri.material_index, ({}, []))
        count += 1
        for li in reversed(tri.loops):      # Z up to Y up changes handedness
            i = loops[li].vertex_index
            (x, z, y), (nx, nz, ny) = pts[i].co, normals[li].vector
            key = pack("<6f4B", x, y, z, nx, ny, nz, *(round(255 * c) for c in used[i].color))
            indices.append(unique.setdefault(key, len(unique)))
    stream.write(pack("<II", sum(len(q) for q, _ in runs.values()), len(runs)))
    for k in sorted(runs):
        assert len(runs[k][0]) < 65536
        stream.write(b"".join(runs[k][0]))
    first = 0
    for k in sorted(runs):
        unique, indices = runs[k]
        stream.write(pack("<III", k, len(indices), first) + pack(f"<{len(indices)}H", *indices))
        first += len(unique)
    return count


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    materials()
    out, kept, table = io.BytesIO(), {}, {}
    out.write(b"RBT1")
    point = lambda q: out.write(pack("<3f", q[0], q[2], q[1]))  # noqa: E731
    # RobotKit reads these in the same order.
    for q in (TURRET, LIFT_T, LIFT_U, BEND_U, BEND_F, HINGE, PUSH_B, PUSH_K, RACK):
        point(q)
    out.write(pack("<10f", SHOULDER, L1, L2, ROLL, FACE, TIP, OTHER, PITCH, THICK, TX))
    for y, z, r in [IDLER, SPROCKET] + ROAD:
        out.write(pack("<3f", y, z, r))
    out.write(pack("<5f", *ROLLERS, TOP, PIN, 0))
    out.write(pack(f"<II{len(SLACK)}f", SHOES, TEETH, *SLACK))
    for name, draw in PARTS.items():
        table[name] = []
        for k in range(len(SLACK)):
            level[0] = k
            obj = bake(f"{name} {k}", draw())
            table[name].append(write(out, obj))
            if obj:
                obj.hide_render = True
                kept[name, k] = obj
    level[0] = 0
    many = dict(Shoe=2 * SHOES, Road=8, Idler=2, Sprocket=2, Rocker=4, Push=2, PushRod=2, Plate=0)
    for name, counts in table.items():
        print(f"{name:<10}", *(f"{n:>7}" for n in counts), " x", many.get(name, 1))
    print("ROBOT     ", *(f"{sum(c[k] * many.get(n, 1) for n, c in table.items()):>7}" for k in range(len(SLACK))))
    data = gzip.compress(out.getvalue(), mtime=0)
    print(len(data), "bytes, pitch", round(PITCH, 5), "teeth", TEETH)
    if "--" in sys.argv:
        studio(kept, Path(sys.argv[sys.argv.index("--") + 1]))
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)


# ---------------------------------------------------------------- pictures
def reach(w, tilt, roll):
    """Yaw, upper arm, forearm and wrist for a wrist at w in the frame of the turret, tool at tilt in the arm's plane."""
    yaw, r, h = atan2(-w.x, w.y), hypot(w.x, w.y), w.z - SHOULDER
    q = min(hypot(r, h), L1 + L2 - .003)
    a = acos((L1 * L1 + q * q - L2 * L2) / (2 * L1 * q))
    g = acos((L1 * L1 + L2 * L2 - q * q) / (2 * L1 * L2))
    up = atan2(h, r) + a
    return yaw, up, up - (pi - g), tilt


def studio(kept, folder):
    scene = bpy.context.scene
    scene.render.engine, scene.cycles.device, scene.cycles.samples, scene.cycles.use_denoising = "CYCLES", "CPU", 24, True
    scene.render.resolution_x, scene.render.resolution_y = 1500, 950
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.35, .38, .42)
    bpy.ops.mesh.primitive_plane_add(size=35)
    for at, power in (((3, 2.5, 4), 330), ((-3, 2, 3), 300), ((0, -3, 5), 200)):
        bpy.ops.object.light_add(type="AREA", location=at)
        o = bpy.context.object
        o.data.energy, o.data.size = power, 3
        o.rotation_euler = (V((0, 0, .4)) - o.location).to_track_quat("-Z", "Y").to_euler()
    bpy.ops.object.camera_add()
    scene.camera = eye = bpy.context.object
    drawn = []

    def put(name, m, k=0):
        if (name, k) not in kept:
            return
        o = kept[name, k].copy()
        o.hide_render = False
        scene.collection.objects.link(o)
        o.matrix_world = m
        drawn.append(o)

    def aim(a, b):
        y = (b - a).normalized()
        x = y.cross(Z).normalized()
        return Matrix.Translation(a) @ Matrix((x, y, x.cross(y))).transposed().to_4x4()

    def robot(at, wrist_at, tilt, roll, tool, k=0, load=False, swing=0):
        """Wrist in the robot's frame. Tilt in degrees above level, of the tool in use."""
        put("Hull", at, k)
        turn = Matrix.Translation(HINGE) @ Matrix.Rotation(radians(swing), 4, "X") @ Matrix.Translation(-HINGE)
        put("Blade", at @ turn, k)
        for s in (-1, 1):
            a, b = V((s * PUSH_B.x, *PUSH_B[1:])), turn @ V((s * PUSH_K.x, *PUSH_K[1:]))
            put("Push", at @ aim(a, b), k)
            put("PushRod", at @ aim(b, a), k)
            side = at @ Matrix.Translation(X * s * TX)
            h, l_ = BELT
            for i in range(SHOES):
                u = (i + .3) * PITCH
                p, q = [V((0, *(np.interp((u + e) % l_[-1], l_, h[:, c]) for c in (0, 1)))) for e in (-.004, .004)]
                y = (q - p).normalized()
                put("Shoe", side @ Matrix.Translation((p + q) / 2) @ Matrix((X, y, X.cross(y))).transposed().to_4x4() @ Matrix.Rotation(pi if X.cross(y).dot((p + q) / 2 - V((0, 0, .19))) < 0 else 0, 4, "Y"), k)
            face = Matrix.Rotation(0 if s > 0 else pi, 4, "Z")
            put("Idler", side @ Matrix.Translation((0, *IDLER[:2])) @ face, k)
            put("Sprocket", side @ Matrix.Translation((0, *SPROCKET[:2])) @ face, k)
            for y, z, r in ROAD:
                put("Road", side @ Matrix.Translation((0, y, z)) @ face, k)
            for a, b in ROCKERS:
                put("Rocker", side @ Matrix.Translation((0, (a + b) / 2, PIN)), k)
        yaw, u, f, t = reach(wrist_at - TURRET, radians(tilt), roll)
        rx = lambda a: Matrix.Rotation(a, 4, "X")  # noqa: E731
        mt = at @ Matrix.Translation(TURRET) @ Matrix.Rotation(yaw, 4, "Z")
        mu = mt @ Matrix.Translation(Z * SHOULDER) @ rx(u)
        mf = mu @ Matrix.Translation(Y * L1) @ rx(f - u)
        spin = Matrix.Rotation(pi * tool, 4, "Y")
        mw = mf @ Matrix.Translation(Y * L2) @ spin
        lean = (t - f) * (1 - 2 * tool) - tool * radians(OTHER)
        mh = mw @ rx(lean)
        for name, m in (("Turret", mt), ("Upper", mu), ("Fore", mf), ("Wrist", mw), ("Head", mh), ("Pads", mh)):
            put(name, m, k)
        for one, two, a, b in (("Lift", "LiftRod", mt @ LIFT_T, mu @ LIFT_U), ("Bend", "BendRod", mu @ BEND_U, mf @ BEND_F)):
            put(one, aim(a, b), k)
            put(two, aim(b, a), k)
        if load:
            put("Plate", at @ Matrix.Translation(RACK + Z * DEEP), k)

    def shoot(name, at, to, lens=50):
        eye.location, eye.data.lens = at, lens
        eye.rotation_euler = (V(to) - V(at)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / f"{name}.png")
        bpy.ops.render.render(write_still=True)
        for o in drawn:
            bpy.data.objects.remove(o)
        drawn.clear()
    one = Matrix()
    robot(one, V((.05, .95, .62)), -84, 0, 0)
    shoot("rest", (2.3, 3.0, 1.45), (0, .1, .58))
    robot(one, V((0, 1.64, .08 + FACE)), -90, 0, 0)
    put("Plate", Matrix.Translation((0, 1.64, .08)))
    shoot("lay", (3.6, 2.0, 1.5), (0, .75, .4), 45)
    robot(one, V((0, -.57, .68 + FACE)), -90, 0, 0, load=True, swing=12)
    shoot("laden", (2.4, 2.6, 1.7), (0, -.1, .5), 42)
    robot(one, V((.10, 1.25, TIP + .02)), -78, 0, 1)
    shoot("weld", (2.2, 2.3, .9), (0, .7, .35), 50)
    robot(one, V((.05, .95, .62)), -84, 0, 0)
    shoot("back", (-2.1, -2.0, 1.3), (0, 0, .4), 50)
    robot(one, V((.05, .95, .62)), -84, 0, 0)
    shoot("track", (1.7, .35, .35), (.3, 0, .25), 50)
    robot(one, V((.05, .95, .62)), -84, 0, 0)
    shoot("head", (.75, 1.75, .85), (.03, .80, .62), 50)
    for k in range(1, 4):
        robot(Matrix.Translation(((k - 2) * 1.6, 0, 0)), V((.05, .95, .62)), -84, 0, 0, k)
    shoot("levels", (3.0, 4.6, 2.0), (0, 0, .4), 50)


if __name__ == "__main__":
    build()
