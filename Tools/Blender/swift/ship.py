"""The Swift, a small van that flies: her shape, from the drawing. Metres, +X starboard, +Y forward, +Z up, parked ground at Z = 0.
Every measure stands in this first block. Everything is drawn shut, engines level, legs standing on level ground, steps out.
What the game draws by itself is only noted here: touch plates, door controls, screens and lamps."""
import sys
from math import atan2, degrees
from pathlib import Path
HERE = Path(__file__).resolve().parent; sys.path.insert(0, str(HERE)); sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent / "parts"))
from shell import *
from livery import HOOPS, LONGS, NEWPLATE
import forge as kit
import cabinwork as joiner
import hullwork

DENT = dict(at=(1.850, 1.27, 1.83), s=.095, deep=.075)               # the one real dent

FLOOR, SKIN, HEAD, BASE = 1.00, .14, 2.15, .05                       # floor over the ground, hull with lining, head room, floor plate
#        y     middle  half   up    down   squareness above, below
HULL = [(-4.47, 2.02, .60, .60, .60, 2.0, 2.0), (-4.42, 2.01, .92, .87, .78, 2.4, 2.4), (-4.20, 1.95, 1.36, 1.19, .97, 3.0, 2.9), (-3.72, 1.86, 1.67, 1.54, 1.05, 3.2, 3.1),
        (-2.90, 1.77, 1.81, 1.68, 1.17, 3.3, 3.2), (-1.40, 1.75, 1.86, 1.79, 1.21, 3.3, 3.3), (.40, 1.75, 1.86, 1.81, 1.21, 3.3, 3.3), (1.90, 1.75, 1.83, 1.73, 1.20, 3.2, 3.2),
        (2.85, 1.75, 1.73, 1.62, 1.16, 2.9, 3.0), (3.58, 1.74, 1.52, 1.29, 1.06, 2.6, 2.8), (4.08, 1.72, 1.20, .94, .89, 2.4, 2.5), (4.34, 1.70, .74, .55, .56, 2.2, 2.2), (4.43, 1.69, .39, .29, .29, 2.05, 2.05), (4.465, 1.69, .14, .10, .10, 2, 2), (4.47, 1.69, .012, .01, .01, 2, 2)]
ARCH = dict(y=(2.52, -3.03), z=1.05, r=.66, x=1.28)
# Upper yoke seats (height, aft edge, forward edge), then the narrower span over the roof.
# The forward knee passes above the repair and below the quarterlight.
ENGINE_FRAMES = (
    ([(1.54, 1.58, 2.01), (1.69, 1.51, 2.04), (1.87, 1.49, 1.85),
      (1.965, 1.39, 1.61), (2.035, 1.14, 1.50), (2.15, .985, 1.34), (2.28, .96, 1.24)], (.96, 1.22)),
    ([(1.54, -3.92, -3.55), (1.70, -3.96, -3.50), (1.92, -3.91, -3.45),
      (2.10, -3.81, -3.43), (2.28, -3.79, -3.44)], (-3.565, -3.39)))
FRAME_DEPTH = .110
SCREEN_DEPTH = .082
AFT_CASE = ARCH["x"] - .062
POD = dict(r=.415, x=1.77, fore=.50, aft=.50, bell=.10)              # from the pivot to the lip and to the end of the nozzle
YOKE_X = 2.37                                                        # outboard face of the pivot bush
DOOR = dict(y=0.0, z=2.085, hy=.65, hz=1.085, slide=1.40, out=.135)
BEAM = (ARCH["y"][1] + ARCH["r"] - .025, ARCH["y"][0] - ARCH["r"] + .025)
STAIR_CLEAR = DOOR["hy"] + .04
# Stay inboard of the swept jet for the first 1.25 m from each pivot.
JET_CLEAR = (POD["x"] - POD["r"] * .66 - .016, 1.31 - ARCH["r"])
CHANNEL, BRIDGE = (.755, .955, .110), (.842, .935, .046)
SILL = (-1.20, .92)                                                  # the sill rail ends under the side beam, where that leaves the flank
LIP = dict(y=(-2.10, .82), z=3.225, out=.20)
FORE, AFT, STERN = (1.10, 1.16), (-1.16, -1.10), (-3.84, -3.78)      # bulkheads
BAY_INSET = .100
BAY_JOINT = STERN[0] - .075
COVER = (-4.15, BAY_JOINT - .035)
HOLE = dict(x=-.10, half=.48, r=.22)                                 # the door in both bulkheads
INNER_TRAVEL = dict(helm=-.86, cabin=.955, washroom=-.93)
JAMB_HEIGHT = 2.115                                                  # sweep the curved cabin roof at full opening
LEAF_BOTTOM, LEAF_TOP = FLOOR + .003, FLOOR + JAMB_HEIGHT + .020
WET = dict(x=(.40, .44), y=(-2.66, -1.16), wall=(-2.70, -2.66), door=(-2.25, -1.35))
# One connected pull-out bin for the ship's stores. X spans the face,
# front lies on its handle, and the drawer comes forward into the room.
STORE = dict(name="Stores drawer", x=(.484, 1.212), front=-2.173, back=-2.615, z=(1.116, 1.923), travel=.205)
BUNK = dict(x=(-1.62, -.74), y=(-3.76, -1.84), z=1.795)
BAY = dict(y=-1.95, x=-.72)                                          # woven wall round the window by the bunk: aft of the middle of this rib, up to this joint in the ceiling
# The lit alcove over the head of the bunk, cut into the cabin bulkhead. Its back stands out over the bench of the porch.
# x and z are its opening, shelf the top of its one board. spots are where things stand, side by side on each level
ALCOVE = dict(x=(-1.44, -.76), z=(2.34, 2.94), r=.07, back=-.935, shelf=2.650, board=.018, lining=.012, spots=(-.145, .145))
SEAT = dict(x=.74, y=2.05, z=1.49)
STICK = dict(y=.41, d=(0, -.12, 1), mid=.115)                        # before the hip, lean, where the fist closes
BENCH = dict(x=(-1.69, -1.02), z=1.90)
LEGS = [(s, n, (s * 1.08, y0), (s * 1.56, y1)) for s in (1, -1) for n, y0, y1 in (("fore", 3.22, 3.70), ("aft", -3.62, -4.10))]
# From the node of a rear leg up behind the wheel arch into the foot of the engine frame: height, aft edge, forward edge
LEG_WEB = ((1.09, -3.96, -3.80), (1.18, -3.97, -3.81), (1.30, -3.96, -3.78), (1.42, -3.94, -3.71), (1.555, -3.92, -3.56))
FORK = (.068, .096)                                                  # inner and outer face of a blade of the leg, off the middle of its slot
FOOT, BALL = .33, .13                                                # radius of a foot, height of its ball joint over the sole
WELLS = []
STEPS = ((1.95, .67, .36, 1.30), (2.36, .34, .28, 1.04))              # middle x, top z, depth, width: 0.34, 0.33 and 0.33 up to the floor
EDGE = 3.30                                                          # here the floor of the helm ends and the glass goes on down under the nose
NET = dict(x=.955, ym=-.15, eyes=(-1.05, -.45, .15, .75), long=.42)       # slings across at these y, two along at +-x
TRAY = dict(x=.90, y=(-1.66, 1.36), deep=.16)                        # shallow bay in the belly that takes the upper half of the load
BELL = dict(y=-4.47, z=2.02, r=.445, long=.92)
# The cowl grows out of the shoulder of the stern and ends beyond the lip of the bell, so the drive sits in a pocket.
# Half width, height above and below the axis: of its outer face at the rim, of the pocket at the rim and at its floor.
COWL = dict(root=(-4.385, .085), end=.585, outer=(.80, .765, .745), mouth=(.725, .69, .67), floor=(.80, .765, .745))
WEBS = (36, 144, 216, 324)                                           # the four that carry the collar of the bell, degrees up from starboard
SOCKET = dict(y=-1.50, z=1.25)
EYE = dict(y=3.13)


class Hull(Loft):
    def __init__(s, *args):
        super().__init__(*args)
        # Step the sampled loft, so the spline cannot round the shoulder or move the bunk.
        # Blend back to the original seat before the bell and shields meet the end plate.
        wall = STERN[0]
        rows = [[y, *s.row(y)] for y in (BAY_JOINT, wall - .018, wall - .012, wall, wall + .006)]
        s.R = np.vstack((s.R[s.R[:, 0] < BAY_JOINT - .004], rows, s.R[s.R[:, 0] > wall + .010]))
        y = s.R[:, 0]
        inset = np.interp(y, [-4.34, -4.20, wall - .012, wall], [0, BAY_INSET, BAY_INSET, 0])
        s.R[:, 2:5] -= inset[:, None]

    def surf(s, off=0.0):
        g = Loft.surf(s, off)
        if off < .05:                                                # one real dent, with the light bending in it
            c = np.array(DENT["at"]); q = g.P - c; q[:, 1] *= .75; k = DENT["deep"] * np.exp(-(q ** 2).sum(1) / (2 * DENT["s"] ** 2)); grad = (k / DENT["s"] ** 2)[:, None] * q; t = grad - g.N * (grad * g.N).sum(1, keepdims=True); g.P = g.P - g.N * k[:, None]; g.N = g.N - t; g.N /= np.linalg.norm(g.N, axis=1, keepdims=True)
        return g


hull = Hull(HULL, 320, 300)
def belly(x, y): zc, w, up, dn, nu, nd = hull.row(y); return float(zc - dn * max(0, 1 - (abs(x) / w) ** nd) ** (1 / nd))
arch = lambda X, Y, Z, g=0.0: lo(hi(*[circ(Y, Z, y, ARCH["z"], ARCH["r"] + g) for y in ARCH["y"]]), np.abs(X) - ARCH["x"] + g)
door = lambda X, Y, Z, g=0.0: where(X > .8, rect(Y, Z, DOOR["y"], DOOR["z"], DOOR["hy"] + g, DOOR["hz"] + g, .20))
def can(X, Y, Z, g=0.0):
    """The glass from under the nose, before the pilot's feet, up and over the head. Its rear edge leans back."""
    t = np.clip((np.abs(X) - .42) / .80, 0, 1); low = .93 + .30 * np.clip(np.abs(X) / 1.25, 0, 1.3) ** 2 - .55 * (1 - t * t * (3 - 2 * t)); m, h = (low + 4.4) / 2, (4.4 - low) / 2; q = Y + .34 * (Z - 2.0) + .10 * (Z - 2.0) ** 2
    return rect(q, Z, 3.22 + 5, m, 5 + g, h + g, .42)
quarter = lambda X, Y, Z, g=0.0: where(np.abs(X) > 1, rect(Y + .30 * (Z - 2.4), Z, 2.05, 2.45, .60 + g, .41 + g, .20))
galley = lambda X, Y, Z, g=0.0: where(X < -1, rect(Y, Z, -.41, 2.52, .60 + g, .33 + g, .16))
berth = lambda X, Y, Z, g=0.0: where(X < -1, rect(Y, Z, -2.74, 2.36, .56 + g, .27 + g, .16))
ROOF_SWING = 96    # Fold into the cabin so the pane can open under a pair of boots.
sky_ = lambda X, Y, Z, g=0.0: where(Z > 2.7, rect(X, Y, -.72, -2.72, .36 + g, .56 + g, .14))
PANES = (can, quarter, galley, berth, sky_); OPEN = (arch, door) + PANES


# Wells in the belly: each a region seen from below and a depth. The load, the steps, the four feet and their legs lie in them
def seg(X, Y, a, b, w): d = np.array(b) - np.array(a); t = np.clip(((X - a[0]) * d[0] + (Y - a[1]) * d[1]) / (d @ d), 0, 1); return w - np.hypot(X - a[0] - t * d[0], Y - a[1] - t * d[1])
def wells():
    low = lambda f: lambda X, Y, Z, g=0.0: where(Z < 1.35, f(X, Y, g)); out = [(low(lambda X, Y, g: rect(X, Y, 0, sum(TRAY["y"]) / 2, TRAY["x"] + g, (TRAY["y"][1] - TRAY["y"][0]) / 2 + g, .10)), TRAY["deep"], None), (low(lambda X, Y, g: rect(X, Y, 1.235, 0, .205 + g, .67 + g, .04)), .125, None)]
    for l in LEGS:
        P, B, _, _ = leg_at(l, 1); foot = low(lambda X, Y, g, B=B: FOOT + .022 + g - np.hypot(X - B.x, Y - B.y)); a = P.lerp(B, .24)
        slot = low(lambda X, Y, g, a=(a.x, a.y), b=(B.x, B.y): seg(X, Y, a, b, .105 + g)); out += [(foot, .215, (slot, .135)), (slot, .135, foot)]
    return out


# ------------------------------------------------------------------------------------------------ helpers
def pad(b, c, size, mat, r=.05, R=None, bulge=.02, grooves=(), axis=0, n=(26, 26, 7), wave=0.0, seed=0, under=False):
    """A cushion: a box with round edges that swells in the middle and draws in at its seams. Local +Z is the soft side."""
    n = tuple(fine(k, 4) for k in n); h = np.array(size) / 2; r = min(r, h.min() * .98); P, F = [], []; rg = np.random.default_rng(seed); ph = rg.uniform(0, 6.28, (6, 3)); fr = rg.uniform(1.5, 7, (6, 2))
    for ax in range(3):
        for s in (-1, 1):
            u, v = [k for k in range(3) if k != ax]; nu, nv = n[u], n[v]; ease = lambda m: np.sin(np.linspace(-1, 1, m) * pi / 2) * .35 + np.linspace(-1, 1, m) * .65
            A, B = np.meshgrid(ease(nu), ease(nv), indexing="ij"); q = np.zeros((nu * nv, 3)); q[:, u], q[:, v], q[:, ax] = A.ravel(), B.ravel(), s; o = len(P) and sum(len(p) for p in P); P.append(q); i = np.arange(nu * nv).reshape(nu, nv) + o; f = np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[:-1, 1:]], -1).reshape(-1, 4); F.append(f if (s > 0) == (ax != 1) else f[:, ::-1])
    q = np.vstack(P); p = q * h; k = np.clip(p, -(h - r), h - r); d = p - k; l = np.linalg.norm(d, axis=1, keepdims=True); p = k + d / np.maximum(l, 1e-9) * np.minimum(l, r) if r else p; d2 = np.where(l > 1e-9, d / np.maximum(l, 1e-9), 0); p = k + d2 * r
    soft = np.clip((1 - np.abs(q[:, 0]) ** 2.5) * (1 - np.abs(q[:, 1]) ** 2.5), 0, 1); up = np.clip(q[:, 2] if not under else np.abs(q[:, 2]), 0, 1) * np.sign(q[:, 2] + 1e-9); p[:, 2] += up * soft * bulge
    for g in grooves: p[:, 2] -= np.clip(q[:, 2], 0, 1) * .020 * np.exp(-((p[:, axis] - g) / .011) ** 2)
    if wave: w = sum(np.sin(fr[j, 0] * p[:, 0] / .3 + fr[j, 1] * p[:, 1] / .3 + ph[j, 0]) / (1 + j * .4) for j in range(6)); p[:, 2] += np.clip(q[:, 2] + .6, 0, 1) * w * wave
    M_ = np.array(R if R is not None else Matrix.Identity(3)); p = p @ M_.T + np.array(c)
    key = np.round(p, 5); _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); inv = inv.ravel(); f = inv[np.vstack(F)]; b.add([tuple(v) for v in p[first]], [tuple(dict.fromkeys(map(int, g))) for g in f if len(set(g)) > 2], mat)


def limb(b, a, c, wa, ha, wc, hc, mat, up=Z, seg=20, sq=3.0):
    """A cast arm: a rounded section that grows or tapers from a to c."""
    a, c = V(a), V(c); d = (c - a).normalized(); s = d.cross(V(up)).normalized(); t = s.cross(d); out = []
    for k, e in ((0, .75), (.02, 1), (.5, 1), (.98, 1), (1, .75)):
        w, h = (wa + (wc - wa) * k) / 2 * e, (ha + (hc - ha) * k) / 2 * e; o = a.lerp(c, k); out.append([o + s * w * np.sign(cos(q)) * abs(cos(q)) ** (2 / sq) + t * h * np.sign(sin(q)) * abs(sin(q)) ** (2 / sq) for q in np.linspace(0, tau, seg, endpoint=False)])
    b.loft(out, mat)


def torus(b, o, axis, R_, r, mat, seg=40, s2=10):
    u, w = kit.frame(V(axis)); a = V(axis).normalized(); b.loft([[V(o) + (u * cos(t) + w * sin(t)) * (R_ + r * cos(q)) + a * r * sin(q) for q in np.linspace(0, tau, s2, endpoint=False)] for t in np.linspace(0, tau, seg, endpoint=False)], mat, closed=True)


def facing(x, y, z):
    e, g = 1e-3, []
    for k in range(3): a, b = np.array([x, y, z]), np.array([x, y, z]); a[k] += e; b[k] -= e; g.append(hull.inside(*[np.array([v]) for v in b])[0] - hull.inside(*[np.array([v]) for v in a])[0])
    return V(g).normalized()


PLATES, PANELS, SCREENS, LAMPS = [], [], [], []


def plate(o, n, up, fields, door=None, body="", pane=False):
    """The game mounts the switches. Here is where: the plate of a door for itself, everything else of that place on one plate beside it.
    pane: the glass is there already, drawn with the ship, and the game only lights the fields on it."""
    o, n = V(o), V(n).normalized(); up = (V(up) - n * V(up).dot(n)).normalized(); u = up.cross(n); w = .092 + .072 * (len(fields) - 1)
    if door: PANELS.append((door, tuple(o - u * ((w + .012) / 2 if fields else 0)), tuple(n)))
    if fields: PLATES.append(dict(name=" ".join(fields), body=body, center=tuple(o + u * (.052 if door else 0)), normal=tuple(n), up=tuple(up), fields=list(fields), pane=pane))


def lamp(name, circuit, at, d, cone, r, power): LAMPS.append(dict(name=name, circuit=circuit, at=tuple(at), d=tuple(V(d).normalized()), cone=cone, r=r, power=power))


# How fine cushions are drawn. The export sets it for each level
GRID = [1.0]
def fine(n, least=6): return max(least, int(round(n * GRID[0])))
def set_level(slack):
    global hull
    kit.SLACK[0] = slack; GRID[0] = 1.0 if slack < .001 else .75 if slack < .004 else .5 if slack < .01 else .36 if slack < .03 else .24; hull = Hull(HULL, 320, 300)          # never coarser, or a frame of four centimetres falls between two of its lines


# ------------------------------------------------------------------------------------------------ outside
def frame_inset():
    return .004 if kit.SLACK[0] < .001 else min(.034, .008 + 4 * kit.SLACK[0])


def panes(roof=0.0):
    close = kit.SLACK[0] < .004
    t = Bit("Trims", .003, 2)
    for fn, w, h in ((can, .085, .028), (quarter, .06, .022), (galley, .055, .020), (berth, .055, .020), (sky_, .06, .022)):
        q = hull.surf(); outside = -fn(*q.P.T); q.cut(lambda *p: outside)
        for L in q.loops(): t.trim(L, w, h, "dark2"); t.trim(L, w * .30, h + .002, "rubber", .004, inset=-w * .42 if fn is not sky_ else 0)
        if fn is can:
            loop, = q.loops()
            hullwork.windscreen(loop, SCREEN_DEPTH)
        if fn in (can, sky_):
            # The inner lip follows the loft cross sections. Extruding along face
            # normals misses the lip near the tapered nose, exposing the reveal.
            inner = hull.surf(SKIN + frame_inset()); inner.cut(lambda *p: outside)
            q.N = q.P - inner.P
            q.rim(1., "dark2", "Hull", "Reveal", lambda a, b: abs(fn(*((a + b) / 2))) < .01)
        if fn in (sky_, quarter) or (fn is can and close):
            # The quarterlights meet the lining square, unlike the lofted hatch.
            # Capture the edge of the reveal with the same inboard retaining bead.
            if fn is quarter:
                inner = hull.surf(SKIN + frame_inset())
                inner.cut(lambda *p: -fn(*p))
            bead = Bit("Small things", 0)
            for points, normals, closed in inner.loops():
                bead.trim((points, -normals, closed), .028, .007, "rubber", step=.032 if fn is can else .015)
            if fn is can:
                # Clamp the other side of the seal against the existing 55 mm return.
                # Use the same stations as the opening, including the turn under the nose.
                land = hull.surf(SKIN + frame_inset())
                land.cut(lambda *p: outside - .032)
                for points, normals, closed in land.loops():
                    bead.trim((points, -normals, closed), .034, .014, "leaf", step=.032)
        g = hull.surf(.030); g.cut(lambda *p: fn(*p) + .015); g.emit("glass", "Roof window" if fn is sky_ else "Hull", "Canopy" if fn in (can, quarter) else "Glass")
        if fn is sky_: f_ = hull.surf(.004); f_.cut(lambda *p: fn(*p) - .004); f_.cut(lambda *p: .052 - fn(*p)); f_.emit("dark2", "Roof window", "Sash"); f_.rim(.045, "dark2", "Roof window", "Sash edge"); f_.P -= f_.N * .045; f_.emit("dark2", "Roof window", "Sash back", True)
    # Keep the 52 mm sightline. A narrower inside clamp bears on the rubber
    # shoulder of the post and follows it through the bend over the nose.
    m = hull.surf(.004)
    m.cut(lambda X, Y, Z: lo(can(X, Y, Z) + .03, .026 - np.abs(X), Y - 1.5))
    m.emit("dark2", "Hull", "Post")
    depth = .063 if close else .075
    m.rim(depth, "dark2", "Hull", "Post edge")
    m.P -= m.N * depth
    if close:
        m.emit("rubber", "Hull", "Post back", True)
        m.P[:, 0] *= .018 / .026
        m.rim(.012, "dark2", "Hull", "Post edge")
        m.P -= m.N * .012
    m.emit("leaf" if close else "dark2", "Hull", "Post back", True)
    # The roof window over the bunk is also the second way out: two hinges and a catch one pulls from inside
    for y in (-2.98, -2.46): o = V((-.72 - .40, y, hull.top(y, -1.12))); d = facing(*o); t.cyl(o + d * .022 - Y * .06, o + d * .022 + Y * .06, .016, "bright", 16)
    yh = -2.72; o = V((-1.12, yh, hull.top(yh, -1.12))) + facing(-1.12, yh, hull.top(yh, -1.12)) * .022; a = V((-1.12, -2.46, hull.top(-2.46, -1.12))); c = V((-1.12, -2.98, hull.top(-2.98, -1.12))); body("Roof window").matrix_local = Matrix.Translation(o) @ Matrix.Rotation(radians(ROOF_SWING) * roof, 4, (a - c).normalized()) @ Matrix.Translation(-o)
    # The lining between the forward seal and cabin rib stays clear of the ceiling light.
    xk, yk = -.37, -2.065
    normal = -facing(xk, yk, hull.top(yk, xk))
    plate(V((xk, yk, hull.top(yk, xk, SKIN))) + normal * .002, normal, Y, [], "Roof window")
    if roof: ro = body("Roof window").matrix_local; [t.cyl(V((-.98, y, hull.top(y, -.98) - .05)), ro @ V((-.62, y, hull.top(y, -.62) - .045)), .011, "bright", 14) for y in (-3.22, -2.22)]


def skins(slid=1.0, roof=0.0):
    global WELLS; WELLS = wells()
    t = Bit("Fenders", .004, 2); h = hull.surf(); rings = {}
    for fn in OPEN: h.cut(lambda *p, fn=fn: -fn(*p)); rings[fn] = h.loops()
    mid = lambda fn, p, q: fn(*((p + q) / 2)); lap = .060                # walls and roof of a well run a little into each other
    # The foot recess and the slot above it share a plan outline. A normal
    # extrusion offsets the slot sideways where the belly curves.
    # End both below the deck, with the walls extending through their roof.
    vertical = lambda depth: lambda p, n: np.array((0., 0., -max(0., min(1., (FLOOR - .006 - p[2]) / depth))))
    for fn, deep, by in WELLS:
        h.cut(lambda *p: -fn(*p)); a, c = hull.surf(), hull.surf(deep); a.cut(fn); c.cut(lambda *p: fn(*p, lap))
        if isinstance(by, tuple):                                    # the round well of a foot: where the slot of its leg comes in, the wall begins at the roof of the slot
            a.cut(lambda *p: .008 - by[0](*p))
            a.rim(deep + lap, "arch", "Hull", "Well", lambda p, q: abs(mid(fn, p, q)) < .003, way=vertical(deep + lap))
            m = hull.surf(by[1] - lap); m.cut(fn); reach = deep - by[1] + 2 * lap
            m.rim(reach, "arch", "Hull", "Well", lambda p, q: mid(by[0], p, q) >= -.016, way=vertical(reach))
        elif by:
            a.cut(lambda *p: .008 - by(*p)); c.cut(lambda *p: lap - by(*p))
            a.rim(deep + lap, "arch", "Hull", "Well", lambda p, q: abs(mid(fn, p, q)) < .003, way=vertical(deep + lap))
        else: a.rim(deep + lap, "arch", "Hull", "Well")
        if by: c.P[:, 2] = np.minimum(c.P[:, 2], FLOOR - .015)
        c.emit("arch", "Hull", "Well roof")
    # The cabin lining and the shell use the same door cut in Y and Z.
    # Meet the inner frame at each station. A fixed extrusion falls short
    # where the shoulder curves away under the upper corners of the door.
    def reveal(p, n):
        x, y, z = p
        if x > .8 and abs(y) <= DOOR["hy"] + .001:
            landing = hull.half(y, z, SKIN + frame_inset()) - .002
            return np.array((x - landing, 0., max(0., FLOOR + .003 - z))) / (SKIN + .01)
        return n
    h.cut(lambda X, Y, Z: np.maximum(Y - BELL["y"] - .12, np.hypot(X, Z - BELL["z"]) - .236))
    h.emit("hull", "Hull", "Hull plate"); at_arch = lambda p, q: abs(arch(*((p + q) / 2))) < .004; at_well = lambda p, q: any(abs(mid(w[0], p, q)) < .004 for w in WELLS); h.rim(SKIN + .01, "dark2", "Hull", "Reveal", lambda p, q: any(abs(mid(fn, p, q)) < .006 for fn in (door, quarter, galley, berth)), way=reveal, fns=OPEN)
    low = lambda f: lambda X, Y, Z: where(Z < 1.35, f(X, Y))
    fittings = [low(lambda X, Y, o=o, r=r: r - np.hypot(X - o[0], Y - o[1])) for o, r in [(l[2], .20) for l in LEGS] + [((0, EYE["y"]), .25)] + [(o, .06) for o in eyes()]]
    fittings += [lambda X, Y, Z: where(Z > 2.6, rect(X, Y, 0, sum(COVER) / 2, .44, (COVER[1] - COVER[0]) / 2 + .04, .09)), lambda X, Y, Z: where(X > .8, rect(Y, Z, -1.40, 1.19, .72, .06, .02))]
    windows = [(can, .095, .028), (quarter, .080, .022), (galley, .078, .020), (berth, .078, .020), (sky_, .080, .022)]
    hullwork.surrounds(hull, windows + [(door, .058, None)], [lambda *p: arch(*p, .055)] + [lambda *p, fn=w[0]: fn(*p, .03) for w in WELLS] + fittings)
    hullwork.plating(hull, HOOPS, [(a, HOOPS[-2], HOOPS[0], (1, -1)) for a in LONGS] + [(NEWPLATE["a"][1], *NEWPLATE["y"], (1,))],
                     [lambda *p: arch(*p, .055), lambda *p: door(*p, .070)] + [lambda *p, fn=fn, r=r: r + .012 + fn(*p) for fn, r, _ in windows] + [lambda *p, fn=w[0]: fn(*p, .03) for w in WELLS] + fittings)
    top = lambda s, y: V(hullwork.along(hull, s * .68, y)[0]); bow = min(y for y in np.linspace(2.2, 3.2, 101) if any(can(*[np.array([v]) for v in top(s, y)])[0] > -.10 for s in (1, -1)))
    for seat, crown in ENGINE_FRAMES:
        hullwork.engine_frame(hull, seat, crown, FRAME_DEPTH)
    hullwork.drive_joint(hull, BAY_JOINT, STERN[0])
    hullwork.silhouette(hull, [(L, min(ARCH["y"], key=lambda y: abs(y - L[0][:, 1].mean()))) for L in rings[arch]], -4.234, (STERN[0] + .025, bow), SILL)
    hullwork.side_beams(hull, belly, *BEAM, STAIR_CLEAR, CHANNEL, BRIDGE, JET_CLEAR)
    for L in rings[arch]: t.trim(L, .085, .040, "rubber"); t.trim(L, .018, .042, "dark2", .004, inset=.03)
    for L in rings[door]: t.trim(L, .060, .016, "orange2"); t.trim(L, .016, .018, "rubber", .004, inset=-.026)
    for y in ARCH["y"]:                                               # the arch is the circle in which the engine turns
        for s in (1, -1):
            a, x = np.linspace(0, tau, 121), np.linspace(ARCH["x"], 1.92, 16); A, B = np.meshgrid(a, x, indexing="ij"); r = ARCH["r"]
            P = np.stack([s * B, y + r * np.cos(A), ARCH["z"] + r * np.sin(A)], -1).reshape(-1, 3); N = np.stack([0 * B, -np.cos(A), -np.sin(A)], -1).reshape(-1, 3); i = np.arange(A.size).reshape(A.shape)
            c = Patch(P, N, np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[:-1, 1:]], -1).reshape(-1, 4)); c.cut(lambda *p: hull.inside(*p) + .004); c.emit("arch", "Hull", "Arch")
            d = plane("x", s * ARCH["x"], (y - r, y + r), (.3, 1.9), .04); d.cut(lambda X, Y, Z: lo(circ(Y, Z, y, ARCH["z"], r + .006), hull.inside(X, Y, Z))); d.N *= s; d.emit("arch", "Hull", "Arch back")
            for a in np.arange(radians(25), radians(160), radians(27)): o = V((0, y + (r - .012) * cos(a), ARCH["z"] + (r - .012) * sin(a))); q = max(v for v in np.linspace(1.3, 1.95, 200) if hull.inside(np.array([v]), np.array([o.y]), np.array([o.z]))[0] > .05) if hull.inside(np.array([1.36]), np.array([o.y]), np.array([o.z]))[0] > .05 else None; q and t.beam((s * 1.29, o.y, o.z), (s * q, o.y, o.z), .030, .024, "arch", (0, cos(a), sin(a)))
    # The door is the piece the hole left. It moves out and slides aft on two rails
    p = lambda *q: door(*q, -.012); dw = lambda X, Y, Z, g=0.0: where(X > .8, rect(Y, Z, DOOR["y"], 2.44, .43 + g, .38 + g, .17))
    d = hull.surf(-.002); d.cut(p); edge = d.loops(); d.cut(lambda *q: -dw(*q)); r = d.loops(); d.emit("hull", "Door", "Door skin"); d.rim(.065, "dark2", "Door", "Door edge"); i = d.copy(); i.P -= i.N * .065; i.emit("panel", "Door", "Door inside", True)
    e = Bit("Door trims", .003, 2, "Door"); [e.trim(L, .055, .020, "dark2") for L in r]; [e.trim(L, .017, .022, "rubber", .004, inset=-.023) for L in r]; [e.trim(L, .022, .006, "orange2", inset=-.02) for L in edge]; g = hull.surf(.026); g.cut(lambda *q: dw(*q) + .015); g.emit("glass", "Door", "Door glass")
    for y in (-.45, .45): x = hull.half(y, 3.13); e.box((x - .005, y, 3.165), (.05, .09, .05), "bright"); e.cyl((x + .0, y, 3.18), (x + .0, y, 3.215), .012, "bright", 12)
    x = hull.half(-.60, 1.19); e.box((x - .02, -.60, 1.19), (.10, .12, .035), "bright"); body("Door").location = (DOOR["out"] * slid, -DOOR["slide"] * slid, .0)
    track = piece(hull, -2.20, -.60, 40, 600)
    r = track.surf(-.010); r.cut(lambda X, Y, Z: where(X > .8, rect(Y, Z, -1.40, 1.19, .69, .034, .02))); r.emit("bright", "Hull", "Rail"); r.rim(.02, "dark2", "Hull", "Rail edge"); r = track.surf(-.012); r.cut(lambda X, Y, Z: where(X > .8, rect(Y, Z, -1.40, 1.19, .68, .013, .01))); r.emit("black", "Hull", "Rail slot")
    hullwork.door_leaf(hull, door, dw); joiner.door_lining(hull, door, dw); hullwork.rail(track, -1.40, 1.19, .705)
    # Rain lip: carries the upper rail and the porch lamp
    l, z0 = Bit("Rain lip", .004, 2), LIP["z"]; ys = np.linspace(*LIP["y"], 60); sec = []
    for y in ys:
        x = hull.half(y, z0); x2 = hull.half(y, z0 + .085); k = min(1, .15 + min(y - ys[0], ys[-1] - y) / .10); w = LIP["out"] * k ** .5; sec.append([V((x - .03, y, z0 - .004)), V((x + w, y, z0 - .010)), V((x + w + .006, y, z0 + .016)), V((x + w * .55, y, z0 + .050)), V((x2 - .02, y, z0 + .090)), V((x - .06, y, z0 + .06))])
    l.loft(sec, "teal2"); xm = hull.half(0, z0); l.box((xm + .055, .02, z0 - .012), (.055, .72, .014), "dark2"); l.box((xm + .055, .02, z0 - .018), (.038, .69, .008), "lamp porch"); [lamp(f"Porch {k + 1}", "porch", (xm + .055, .02 + y, z0 - .03), (.35, 0, -1), 130, .03, 40) for k, y in enumerate((-.22, .22))]; l.loft([[V((hull.half(y, z0) + LIP["out"] - .022 + a, y, z0 - .016 + c)) for a, c in ((-.011, -.009), (.011, -.009), (.011, .009), (-.011, .009))] for y in np.linspace(ys[0] + .13, ys[-1] - .13, 30)], "bright")
    panes(roof)


def pod_loft(): r, f, a = POD["r"], POD["fore"], -POD["aft"] + POD["bell"]; return Loft([(y, 0, r * k, r * k, r * k, 2.15, 2.15) for y, k in ((a, .80), (a + .05, .86), (a + .22, .97), (0, 1.0), (f - .26, 1.0), (f - .11, .945), (f - .03, .87), (f, .80))], 110, 132, 0, 1)


def band(l, at, name): b = l.surf(.006); b.cut(lambda X, Y, Z: .024 - np.abs(Y - at)); b.emit("black", name, "Pod joint")          # what one sees in the joint between two plates


def collar(b, l, at, inner):
    """Closes the end of an engine between its skin and the ring in its mouth."""
    zc, w, up, dn, nu, nd = l.row(at); x, z = section(w - .0015, up - .0015, dn - .0015, nu, nd, 96); q = np.hypot(x, z); out = lambda y: [V((a, y, zc + c)) for a, c in zip(x, z)]; into = lambda y: [V((a / d * inner, y, zc + c / d * inner)) for a, c, d in zip(x, z, q)]
    b.loft([out(at - .004), out(at + .004), into(at + .004), into(at - .004)], "black", closed=True)


def yoke(s, y, engine):
    """Support both ends of the pod shaft. The two castings pass either side of the swept jet."""
    x = X * s
    o = V((0, y, ARCH["z"]))
    cradle = Bit("Yoke", .010, 2)
    bearing = Bit("Yoke", 0)
    # The pod turns with its journal and the end nut inside the fixed bush.
    pin = Bit("Trunnion", 0, 1, engine)
    local = -x * POD["x"]
    pin.lathe(local, x, [(.105, 2.14), (.126, 2.176), (.121, 2.20),
                         (.077, 2.20), (.077, 2.327), (.063, 2.33)], "dark2", 44)
    pin.lathe(local, x, [(.071, 2.32), (.071, 2.357), (.063, 2.364)], "bright", 6)
    bearing.ring(o, x, .085, .111, 2.218, YOKE_X, "bright", 48)
    bearing.lathe(o, x, [(.108, 2.217), (.159, 2.217), (.181, 2.241), (.181, 2.322),
                         (.165, 2.344), (.128, 2.344), (.124, 2.331), (.108, 2.331)], "dark2", 52, True)

    # Each row runs from the inside to the outside face. Flanges either side of a recessed web
    # carry bending loads round the elbow. The root stops short of the lining and the bunk.
    def arm(rows, mat, joints, fit_side=False, web=None, bend=0):
        loops = []
        for a, b, w in rows:
            a, b = V(a), V(b)
            loop = []
            for t, u in ((0, -.75), (.15, -1), (.81, -1), (1, -.79), (1, -.56),
                         (.80, -.42), (.80, .42), (1, .56), (1, .79), (.81, 1), (.15, 1), (0, .75)):
                r, f, z = a.lerp(b, t)
                f, z = f + u * w, z + u * w
                if fit_side and not loops:
                    r = max(1.645, hull.half(y + f, ARCH["z"] + z) - .030)
                loop.append(o + x * r + Y * f + Z * z)
            loops.append(loop)
        if kit.SLACK[0] < .01: hullwork.casting(loops, mat, web or mat, "bright" if web else "dark2", joints, bend)
        if not web:
            cradle.loft(hullwork.bow(loops, bend)[1], mat)
            return
        # The recess runs out into the seat of the bush, which wears its finish all round. Bare metal there mirrors the
        # ground and looks black.
        loops.insert(-2, [p.lerp(q, .82) for p, q in zip(loops[-3], loops[-2])])
        start, sides, spans = len(cradle.f), len(loops[0]), len(loops) - 1
        cradle.loft(loops, mat)
        cradle.mats.append(web)
        for i in range(start, len(cradle.f)):
            span, side = divmod(i - start, sides)
            root = i == start + spans * sides
            if not root and (span >= spans - 2 or side in (4, 5, 6)): cradle.m[i] = cradle.mats.index(web)

    arm([((0, -.60, .62), (0, -.99 if y > 0 else -.79, .805), .123),
         ((1.94, -.586, .567), (1.98, -.855, .769), .125),
         ((2.115, -.514, .45), (2.265, -.797, .664), .136),
         ((2.214, -.381, .173), (2.335, -.652, .327), .143),
         ((2.222, -.140, .043), (2.338, -.188, .097), .105),
         ((2.224, -.093, .028), (2.330, -.099, .039), .074)], "yoke", (1, 2, 3), fit_side=True, web="yoke web")
    # The aft floor extends farther outboard. Land below it, while the nose root sits above the leg pin.
    depth = .065 if y > 0 else .195
    arm([((1.355, .702, -depth), (1.355, .774, -depth - .113), .054),
         ((1.51, .557, -.413), (1.51, .706, -.527), .053),
         ((1.74, .536, -.501), (1.74, .658, -.571), .036),
         ((2.047, .514, -.486), (2.110, .664, -.556), .044),
         ((2.211, .350, -.355), (2.328, .522, -.521), .062),
         ((2.224, .067, -.259), (2.331, .122, -.350), .070),
         ((2.224, .022, -.108), (2.337, .048, -.110), .065)], "bare", (1, 3, 4), bend=.42)


def engines():
    c = Bit("Shafts", .006, 2); r, F, A_ = POD["r"], POD["fore"], POD["aft"] - POD["bell"]; l = pod_loft()
    for k, y in enumerate(ARCH["y"]):
        for s in (1, -1):
            n = f"Engine {('fore', 'aft')[k]} {'starboard' if s > 0 else 'port'}"; fan = "Fan" + n[6:]; q = l.surf(); q.cut(lambda X, Y, Z: lo(Y + A_ - .004, F - .004 - Y))
            yoke(s, y, n)
            for g in strip(q, (F - .17, -A_ + .15), w=.004): g.emit("pod", n, "Pod skin"); g.rim(.012, "dark2", n, "Pod edge")
            hullwork.pod_shell(l, n, s, (F - .17, -A_ + .15))
            [band(l, j, n) for j in (F - .17, -A_ + .15)]; p, f, b_ = Bit("Engine rings", .005, 2, n), Bit("Engine small", .002, 1, n), Bit("Fan", .002, 1, fan)
            p.lathe((0, F, 0), Y, [(r * .66, -.05), (r * .815, -.035), (r * .795, .018), (r * .72, .032), (r * .655, .004), (r * .635, -.08), (r * .63, -.30), (r * .66, -.30)], "bright", 72, True); p.lathe((0, F - .30, 0), Y, [(.002, -.012), (r * .66, -.012), (r * .66, .0), (.002, .0)], "black", 72); collar(p, l, F - .020, r * .70); collar(p, l, -A_ + .022, r * .60); p.lathe((0, -A_ + .10, 0), Y, [(.002, 0), (r * .60, 0), (r * .60, .010), (.002, .010)], "throat", 72); b_.lathe((0, F - .20, 0), Y, [(.088, -.10), (.086, .0), (.070, .07), (.036, .12), (.002, .135)], "orange2", 48)
            for i in range(17):
                a = i * tau / 17; pts = []
                for q_, tw, ch in ((.08, .95, .055), (r * .34, .75, .065), (r * .625, .42, .080)): e = a + (q_ - .08) * .55; u, w = V((cos(e), 0, sin(e))), V((-sin(e), 0, cos(e))); d = (Y * sin(tw) + w * cos(tw)) * ch / 2; t = (Y * cos(tw) - w * sin(tw)) * .0035; o = u * q_ + Y * (F - .165); pts.append([o - d - t * .3, o - t, o + d - t * .3, o + d + t * .3, o + t, o - d + t * .3])
                b_.loft(pts, "blade")
            p.lathe((0, -A_, 0), -Y, [(r * .55, -.10), (r * .80, -.05), (r * .785, .02), (r * .72, .07), (r * .665, POD["bell"]), (r * .635, POD["bell"]), (r * .60, .0), (r * .58, -.10)], "bell", 72, True); p.lathe((0, -A_ + .05, 0), -Y, [(r * .62, 0), (r * .30, 0), (r * .22, .06), (.002, .125)], "bell", 48)
            for i in range(9): a = i * tau / 9; u = V((cos(a), 0, sin(a))); f.beam(u * r * .28 - Y * (A_ - .02), u * r * .62 - Y * (A_ - .02), .006, .07, "bell", Y)
            p.lathe((-s * (r * .97), 0, 0), X * -s, [(.03, -.05), (.115, -.05), (.115, .02), (.095, .032), (.03, .032)], "dark2", 40)
            body(n).location = (s * POD["x"], y, ARCH["z"]); body(fan).location = body(n).location; c.lathe((s * ARCH["x"], y, ARCH["z"]), X * s, [(.02, -.02), (.20, -.02), (.20, .018), (.15, .034), (.085, .04), (.085, .16), (.02, .16)], "bright", 48); [c.cyl((s * (ARCH["x"] + .016), y + .175 * cos(a), ARCH["z"] + .175 * sin(a)), (s * (ARCH["x"] + .032), y + .175 * cos(a), ARCH["z"] + .175 * sin(a)), .011, "dark2", 6) for a in np.arange(0, tau, tau / 10)]
    stern_bell()


def stern_bell():
    """Distances along the drive are positive aft from the skin. The lip stays on the flight plan's exit plane."""
    o = V((0, BELL["y"], BELL["z"]))
    end, r = BELL["long"] * .52, BELL["r"]
    c = Bit("Stern bell", .004, 2)
    # Carbon lining runs through the end plate to the chamber. The flared wall and its folded rim
    # are hollow all the way to this liner. Keep the hot face free of the outer collar.
    c.lathe(o, -Y, [(.202, -.145), (.212, .025), (.17, .049), (.137, .012), (.134, -.108)], "throat", 64)
    c.lathe(o, -Y, [(.184, -.028), (.246, -.028), (.295, .072), (.345, .152),
                    (.394, .25), (.429, .36), (r, end - .025), (r, end), (r - .022, end),
                    (.408, .365), (.37, .25), (.313, .146), (.219, .06), (.178, .042)], "bell", 96, True)
    c.ring(o, -Y, r - .009, r + .009, end - .041, end - .003, "blade", 96)
    c.lathe(o, -Y, [(.35, .177), (.411, .177), (.432, .20), (.432, .251),
                    (.418, .265), (.392, .265)], "blade", 84, True)

    # Annular seat wraps over the cut edge of the hull. Four deep webs take the collar load
    # through that seat to the aft bulkhead, clear of the reactor cylinder, and out into the wall of the cowl.
    c.lathe(o, -Y, [(.221, -.072), (.83, -.135), (.83, -.034), (.786, .021), (.708, .045),
                    (.64, .045), (.588, .018), (.235, .018)], "dark2", 96, True)
    c.ring(o, -Y, .593, .623, .008, .035, "blade", 84)
    for angle in WEBS:
        a = radians(angle)
        u, v = V((cos(a), 0, sin(a))), V((-sin(a), 0, cos(a)))
        def web(profile, half, mat):
            c.loft([[o + u * radius - Y * depth + v * w for radius, depth in profile] for w in (-half, half)], mat)
        web([(.484, -.57), (.588, -.57), (.701, -.06), (.564, -.06)], .05, "dark2")
        # Past the coolant ring the web climbs to the rolled rim, so that from across the pad one sees what the bell hangs on.
        # The flange thins to an edge on the collar. Matt coat, because bare metal in there mirrors the dark.
        web([(.546, .006), (.80, .006), (.775, .520), (.515, .246), (.415, .256), (.415, .178)], .030, "yoke web")
        web([(.775, .505), (.775, .540), (.515, .266), (.424, .266), (.530, .243)], .070, "yoke web")

    hullwork.stern_pocket(o, WEBS)
    hullwork.stern_cowl(hull, o, COWL, WEBS)


def lamps():
    f = Bit("Lamps", .003, 2); nose = lambda x, z: max(q for q in np.linspace(3.1, 4.6, 800) if hull.inside(np.array([x]), np.array([q]), np.array([z]))[0] > 0); tail = lambda x, z: min(q for q in np.linspace(-4.6, -3.6, 800) if hull.inside(np.array([x]), np.array([q]), np.array([z]))[0] > 0)
    for s in (1, -1):
        x, z = s * 1.16, .91; y = nose(x, z); d = (facing(x, y - .002, z) + Y * .10).normalized(); o = V((x, y, z)); f.lathe(o - d * .030, d, [(.002, .0), (.118, .0), (.118, .058), (.108, .070), (.090, .060), (.088, .036), (.002, .034)], "dark2", 56); f.lathe(o + d * .008, d, [(.088, 0), (.084, .003), (.045, .008), (.002, .010)], "lamp head", 40); lamp("Head " + ("starboard" if s > 0 else "port"), "head", o + d * .06, (s * .10, 1, -.13), 62, .085, 420)
        def cap(w, h, m, a, b):
            """An upright lens with round ends, laid on the curve of the hull."""
            zz = (a + b) / 2 - (b - a) / 2 * np.cos(np.linspace(0, pi, 24)); out = []
            for z in zz: p = V((s * 1.17, tail(1.17, z), z)); n = facing(p.x, p.y + .002, p.z); u = n.cross(Z).normalized() * s; d = min(z - a, b - z); e = w * (max(0, 1 - max(0, 1 - d / w) ** 2)) ** .5 + .002; out.append([p - u * e - n * .02, p - u * e + n * h * .5, p - u * e * .7 + n * h, p + u * e * .7 + n * h, p + u * e + n * h * .5, p + u * e - n * .02])
            f.loft(out, m)
        cap(.080, .022, "dark2", 1.64, 2.12); cap(.050, .030, "lamp red", 1.67, 2.09); lamp("Stern " + ("starboard" if s > 0 else "port"), "red", (s * 1.17, tail(1.17, 1.88) - .06, 1.88), (0, -1, 0), 120, .05, 14)
    # Her eye under the nose. It finds ore: two lenses look to the sides, 10 km each
    y = EYE["y"]; z = belly(0, y); f.lathe((0, y, z + .05), -Z, [(.15, -.03), (.225, -.03), (.225, .062), (.205, .078), (.168, .070), (.15, .0)], "dark2", 64, True); f.lathe((0, y, z + .02), -Z, [(.165, 0), (.160, .05), (.142, .10), (.110, .142), (.062, .170), (.002, .180)], "screenglass", 64)
    for s in (1, -1): d = V((s * .80, .10, -.60)).normalized(); o = V((0, y, z + .02)) + d * .158; f.lathe(o, d, [(.030, -.01), (.058, -.01), (.058, .014), (.047, .020), (.036, .012), (.030, .0)], "bright", 40, True); f.lathe(o, d, [(.038, .0), (.022, .008), (.002, .010)], "screenglass", 32)
    y, z = SOCKET["y"], SOCKET["z"]; o = V((-hull.half(y, z), y, z)); d = facing(*o); f.lathe(o, d, [(.03, -.05), (.115, -.05), (.115, .010), (.100, .018), (.082, .010), (.082, -.035), (.03, -.035)], "orange2", 48, True); f.lathe(o - d * .036, d, [(.082, 0), (.002, .001)], "black", 40); u = d.cross(Z).normalized(); w = u.cross(d); [f.cyl(o - d * .036 + (u * cos(a) + w * sin(a)) * .042, o - d * .008 + (u * cos(a) + w * sin(a)) * .042, .013, "bright", 16) for a in (pi / 2, pi / 2 + tau / 3, pi / 2 + 2 * tau / 3)]      # the cable of a home, 90 kW
    x = hull.half(.80, 1.30); plate((x + .002, .80, 1.30), facing(x, .80, 1.30), Z, [], "Door")
    g = Bit("Grip", .003, 2); top = [V((hull.half(.80, z), .80, z)) for z in (1.62, 2.55)]; n = [facing(*p) for p in top]; mid = [V((hull.half(.80, z), .80, z)) + facing(hull.half(.80, z), .80, z) * .085 for z in np.linspace(1.68, 2.49, 7)]; g.tube([top[0] - n[0] * .01, top[0] + n[0] * .06] + mid + [top[1] + n[1] * .06, top[1] - n[1] * .01], .017, "orange2", 16, 5); [g.lathe(p, q, [(.02, -.005), (.040, -.005), (.040, .008), (.024, .016), (.02, .016)], "dark2", 28) for p, q in zip(top, n)]


def service():
    """What one opens or looks at from outside: the cover of the reactor, the slots its coolers breathe through."""
    f = Bit("Service", .003, 2)
    for s in (1, -1):
        for i in range(7):                                           # each slot a dark gap with a lip over it that turns the rain away
            z = 2.38 + i * .085; ys = np.linspace(-4.13, BAY_JOINT - .015, 12); lp, gp = [], []
            for y in ys: p = V((s * hull.half(y, z), y, z)); d = facing(*p); v = d.cross(Y).normalized(); v = v if v.z > 0 else -v; lp.append([p + v * .020 - d * .01, p + v * .020 + d * .006, p - v * .004 + d * .026, p - v * .008 + d * .022, p + v * .008 - d * .01]); gp.append([p + v * .014 - d * .01, p + v * .014 + d * .0025, p - v * .026 + d * .0025, p - v * .026 - d * .01])
            f.loft(gp, "black"); f.loft(lp, "cream")
    y0, y1 = COVER; xw = .40; c = hull.surf(.0); c.cut(lambda X, Y, Z: where(Z > 2.6, rect(X, Y, 0, (y0 + y1) / 2, xw, (y1 - y0) / 2, .09))); L = c.loops(); c.P += c.N * .008; c.emit("cream", "Hull", "Reactor cover"); c.rim(.02, "dark2", "Hull", "Reactor cover edge"); [f.trim(l, .012, .003, "black", 0, .010) for l in L]
    for x in (-.35, -.12, .12, .35):
        for y in (y0 + .045, y1 - .045): o = V((x, y, hull.top(y, x))); d = facing(*o); f.cyl(o, o + d * .013, .012, "bright", 6)
    for x in (-.35, .35): o = V((x, (y0 + y1) / 2, hull.top((y0 + y1) / 2, x))); d = facing(*o); f.cyl(o, o + d * .013, .012, "bright", 6)


def leg_at(leg, gear):
    """Pivot, ball of the foot and the ends of the shock strut. gear 0 stands, 1 is drawn in under the belly."""
    s, n, (px, py), (fx, fy) = leg; P = V((px, py, belly(px, py) - .055)); F = V((fx, fy, BALL)); L = (F - P).length; d = V((fx - px, fy - py, 0)).normalized()
    lo_, hi_ = .3, 1.2                                               # drawn in: turned past straight down until the sole closes its well in the belly
    for _ in range(40):
        m = (lo_ + hi_) / 2; q = P - d * (m * .9); zt = belly(q.x, q.y) - .004 + BALL; lo_, hi_ = (m, hi_) if (V((q.x, q.y, zt)) - P).length < L else (lo_, m)
    B = V((q.x, q.y, zt)) if gear else F; Q = P + d * .26; Q.z = belly(Q.x, Q.y) - .015; return P, B, Q, d




def swing(leg):
    """The leg as a pendulum: axis, and how far it turns from standing, through straight down, to where it lies in the belly."""
    P, F, _, d = leg_at(leg, 0); _, B, _, _ = leg_at(leg, 1); ang = lambda q: degrees(atan2((q - P).dot(d), P.z - q.z)); ax = d.cross(Z).normalized(); a, b = ang(F), ang(B)
    if (Matrix.Rotation(radians(10), 3, ax) @ (F - P)).dot(d) > (F - P).dot(d): ax = -ax
    return ax, a, b, a - b                                           # degrees outward from straight down: standing, drawn in, and between them


def fork(arm, P, B, up, side):
    """Two blades from the pivot to the pin of the shock, one solid arm below it. From behind and outboard one looks along the
    plane the leg swings in, so only room beside the shock shows the triangle. The blades fill the slot in the belly when drawn in."""
    mid = (FORK[0] + FORK[1]) / 2; thick = FORK[1] - FORK[0]; at = P.lerp
    for e in (1, -1):
        o = side * e * mid; limb(arm, P + o, at(B, .60) + o, thick, .140, thick, .140, "teal2", up, fine(12, 8)); arm.cyl(P + side * e * FORK[0], P + side * e * FORK[1], .086, "teal2", 32)
    limb(arm, at(B, .575), at(B, .72), 2 * FORK[1], .140, .118, .142, "teal2", up, fine(16, 10)); limb(arm, at(B, .70), B, .116, .140, .100, .120, "teal2", up)


def legs():
    gear = 0
    for leg in LEGS:
        nm = leg[1] + (" starboard" if leg[0] > 0 else " port"); g, arm, ft, bar, rod = [Bit("Legs", .006, 3, q + nm) if q else Bit("Legs", .006, 3) for q in ("", "Leg ", "Foot ", "Strut ", "Rod ")]
        P, B, Q, d = leg_at(leg, gear); side = d.cross(Z).normalized(); k = P.lerp(B, .52)
        for q, w in ((P, .102), (Q, .042)):                            # brackets on the hull: a plate, two lugs and a pin
            top = belly(q.x, q.y); g.box((q.x, q.y, top + .004), (.30 if q is P else .16, .24 if q is P else .16, .030), "dark2", Matrix.Rotation(atan2(d.y, d.x), 3, "Z")); [g.slab([q + side * e * w + d * a + Z * c for a, c in ((-.07, top - q.z), (-.045, -.05), (.045, -.05), (.07, top - q.z))][::e], .020, "teal2") for e in (1, -1)]; g.cyl(q - side * (w + .03), q + side * (w + .03), .024 if q is P else .017, "bright", 20)
        up = side.cross((B - P).normalized()); far = kit.SLACK[0] >= .05; m = Q.lerp(k, .55)
        if far: limb(arm, P, B, .150, .185, .100, .120, "teal2", up); arm.cyl(P - side * .074, P + side * .074, .092, "teal2", 32)          # thinner than the error there, blades would vanish
        else: fork(arm, P, B, up, side)
        arm.cyl(k - side * .102, k + side * .102, .030, "bright", 20); bar.cyl(Q, m, .034, "dark2", 28); bar.cyl(m, m + (m - Q).normalized() * -.022, .040, "bright", 28); rod.cyl(m, k, .024, "chrome", 24); bar.cyl(Q - side * .038, Q + side * .038, .036, "dark2", 24)
        limb(arm, P.lerp(B, .74), P.lerp(B, .80), .127, .150, .123, .146, "dark2", up, fine(20, 12))          # the gland of the lower joint
        hullwork.leg_fittings(nm, P, B, Q, m, d, (belly(P.x, P.y), belly(Q.x, Q.y)))
        hullwork.leg_node(belly, P, d, lambda q: abs(q.x) < POD["x"] - POD["r"] - .02 or abs(q.x) < JET_CLEAR[0] - .02 and abs(q.y - ARCH["y"][P.y < 0]) > ARCH["r"], .15 if P.y > 0 else .385)
        if P.y > 0: hullwork.arm_link(belly, P, d, [(leg[0] * x, ARCH["y"][0] + f, ARCH["z"] + z) for x, f, z in ((1.37, .735, -.150), (1.44, .690, -.295))])
        else: hullwork.leg_web(hull, leg[0], LEG_WEB, FRAME_DEPTH)
        o = V((B.x, B.y, B.z - BALL)); ft.lathe(B, Z, [(.02, -.060), (.052, -.040), (.066, 0), (.052, .040), (.02, .060)], "chrome", 36); ft.lathe(o, Z, [(.02, .012), (FOOT - .015, .012), (FOOT, .024), (FOOT, .044), (FOOT - .03, .062), (.17, .088), (.105, .100), (.090, .132), (.070, .132), (.066, .09), (.02, .08)], "dark2", 72); ft.lathe(o, Z, [(FOOT - .05, -.004), (FOOT + .006, .0), (FOOT + .006, .024), (FOOT - .05, .02)], "rubber", 72, True); [ft.beam(o + V((cos(a) * .10, sin(a) * .10, .092)), o + V((cos(a) * (FOOT - .03), sin(a) * (FOOT - .03), .056)), .014, .030, "dark2") for a in np.arange(0, tau, tau / 8)]


def steps():
    """Two treads on two pairs of arms. The upper one is the rest for the feet of whoever sits in the door. motion.py folds them into the well."""
    for (x, z, d, w), n in zip(STEPS, ("Step upper", "Step lower")):
        s = Bit("Steps", .006, 3, n); hullwork.tread(s, x, z, d, w)
    (x1, z1, d1, w1), (x2, z2, d2, w2) = STEPS; s, l, h_ = Bit("Steps", .006, 3, "Step rails"), Bit("Steps", .006, 3, "Step arms"), Bit("Steps", .006, 3)
    # The cross pins keep the paired arms together under each tread.
    s.cyl((x1 + .10, -.475, z1 - .065), (x1 + .10, .475, z1 - .065), .015, "bright", 18)
    l.cyl((x2, -.51, z2 - .06), (x2, .51, z2 - .06), .021, "bright", 18)
    for k in (1, -1): y = k * .54; zb = belly(1.40, y); h_.beam((1.40, y, zb + .14), (1.40, y, zb - .035), .05, .035, "dark2", X); hullwork.link(s, (1.40, y, zb - .02), (x1 + .10, y, z1 - .065), .034, .055, "dark2"); hullwork.link(l, (x1 + .10, y * .90, z1 - .065), (x2, y * .90, z2 - .06), .030, .048, "dark2"); s.cyl((x1 + .10, y - k * .09, z1 - .065), (x1 + .10, y + k * .03, z1 - .065), .024, "bright", 18); s.cyl((1.40, y - .045, zb - .02), (1.40, y + .045, zb - .02), .022, "bright", 18)


def roof_hinge():
    """Axis and place of the hinge of the roof window."""
    o = V((-1.12, -2.72, hull.top(-2.72, -1.12))) + facing(-1.12, -2.72, hull.top(-2.72, -1.12)) * .022; return (V((-1.12, -2.46, hull.top(-2.46, -1.12))) - V((-1.12, -2.98, hull.top(-2.98, -1.12)))).normalized(), o


def sticks(): return [V((-SEAT["x"] + s * .29, SEAT["y"] + STICK["y"], SEAT["z"] + .24)) for s in (-1, 1)]          # where they turn: left, right


def eyes():
    """Where the slings of the load hook on: four a side for those across, two at each end for those along."""
    out = [V((s * NET["x"], y, belly(NET["x"], y))) for y in NET["eyes"] for s in (1, -1)]
    return out + [V((s * NET["long"], y, belly(NET["long"], y))) for y in (TRAY["y"][0] - .055, TRAY["y"][1] + .055) for s in (1, -1)]


def net_eyes():
    b = Bit("Belly eyes", .003, 2)
    for i, o in enumerate(eyes()): b.lathe(o, -Z, [(.02, -.03), (.042, -.03), (.042, .006), (.034, .011), (.02, .011)], "dark2", 32); torus(b, o - Z * .030, Y if i < 8 else X, .024, .0075, "orange2", 28)


# ------------------------------------------------------------------------------------------------ rooms
room = lambda *p, g=0.0: hull.inside(*p, SKIN - g)
# Seat the washroom partition ten millimetres into the housing return.
# The engine rotates behind the 30 mm casing.
clear = lambda X, Y, Z: -arch(X, Y, Z, .020)
def rib(): return lambda X, Y, Z: lo(room(X, Y, Z, g=.02), Z - FLOOR, -rect(X, Z, HOLE["x"], FLOOR + (JAMB_HEIGHT - .05) / 2, HOLE["half"], (JAMB_HEIGHT + .05) / 2, HOLE["r"]), 9.0)
def nook(X, Z): a = ALCOVE; return rect(X, Z, sum(a["x"]) / 2, sum(a["z"]) / 2, (a["x"][1] - a["x"][0]) / 2, (a["z"][1] - a["z"][0]) / 2, a["r"])
def aftwall(): return lambda X, Y, Z: lo(rib()(X, Y, Z), -nook(X, Z))
wetwall = lambda X, Y, Z: lo(room(X, Y, Z, g=.02), clear(X, Y, Z), Z - FLOOR, -rect(Y, Z, sum(WET["door"]) / 2, FLOOR + (JAMB_HEIGHT - .05) / 2, .45, (JAMB_HEIGHT + .05) / 2, HOLE["r"]))
WALLS = [lambda X, Y, Z: lo(rib()(X, Y, Z), Y - FORE[0], FORE[1] - Y), lambda X, Y, Z: lo(aftwall()(X, Y, Z), Y - AFT[0], AFT[1] - Y), lambda X, Y, Z: lo(room(X, Y, Z, g=.02), Z - FLOOR, Y - STERN[0], STERN[1] - Y),
         lambda X, Y, Z: lo(wetwall(X, Y, Z), X - WET["x"][0], WET["x"][1] - X, Y - WET["wall"][0], AFT[0] - Y), lambda X, Y, Z: lo(room(X, Y, Z, g=.02), clear(X, Y, Z), Z - FLOOR, X - WET["x"][0], Y - WET["wall"][0], WET["wall"][1] - Y)]
space = lambda X, Y, Z: lo(room(X, Y, Z), hi(Z - FLOOR, Y - EDGE - .03), Y - STERN[1], -arch(X, Y, Z, .03))
FRAMES = (-2.42, -1.13, 0.0, 1.13, 2.2, EDGE)
well = lambda X, Y, Z, g=0.0: hi(*[lo(fn(X, Y, Z, g), -hull.inside(X, Y, Z, deep + g)) for fn, deep, _ in WELLS])
under = lambda X, Y, Z: lo(hull.inside(X, Y, Z, .09), FLOOR - BASE - Z, Y - STERN[1], EDGE - Y, -arch(X, Y, Z, .03), -well(X, Y, Z, .03), *[np.abs(Y - q) - .018 for q in FRAMES])
bay = lambda X, Y, Z: lo(hull.inside(X, Y, Z, .09), STERN[0] - Y)
solid = lambda X, Y, Z: lo(hi(lo(hull.inside(X, Y, Z), -space(X, Y, Z), -under(X, Y, Z), -bay(X, Y, Z)), *[w(X, Y, Z) for w in WALLS]), -hi(*[fn(X, Y, Z) for fn in OPEN]), -well(X, Y, Z))


def jamb(c, half, top, bottom, radius):
    """A rounded crown and short returns at the sill. The seal and leaf share the same bend centres."""
    corners = ((1, top, radius), (-1, top, radius), (-1, bottom, radius - .18), (1, bottom, radius - .18))
    return [(c + side * (half - r) + r * cos(t), z + (-r if k < 2 else r) + r * sin(t))
            for k, (side, z, r) in enumerate(corners) for t in np.linspace(k * pi / 2, (k + 1) * pi / 2, 13 if k < 2 else 7)]


def pressure_door(axis, at, c, half, label):
    """An unbroken bulb seal in the jamb bears against the flat back of the leaf."""
    sign = 1 if axis == "y" else -1
    face = at[1] if sign == 1 else at[0]
    point = lambda u, z, v: (u, v, z) if axis == "y" else (v, u, z)
    rim = Bit("Small things", 0)
    # Seat the rubber in the frame and sill. The crown stands 1.5 mm proud
    # of the seated leaf and clears it as soon as the carriage withdraws.
    rings = []
    for off, depth in ((-.009, -.004), (.009, -.004), (.009, .011), (.007, .017), (.004, .0195), (-.004, .0195), (-.007, .017), (-.009, .011)):
        outline = jamb(c, half + off, FLOOR + JAMB_HEIGHT + off, FLOOR + .012 - off, HOLE["r"] + off)
        rings.append([point(u, z, face + sign * depth) for u, z in outline])
    rim.loft(rings, "rubber", closed=True)
    lip = jamb(c, half, FLOOR + JAMB_HEIGHT, FLOOR + .012, HOLE["r"])
    rim.tube([point(u, z, at[0] if sign == 1 else at[1]) for u, z in [(c + half, FLOOR), *lip[:26], (c - half, FLOOR)]], .010, "dark2", 12, 0)
    at_leaf = face + sign * .034
    leaf = Bit("Leaves", .003, 3, "Door " + label)
    outline = lambda d: jamb(c, half + .020 - d, LEAF_TOP - d, LEAF_BOTTOM + d, HOLE["r"] + .020 - d * .3)
    if label == "cabin": joiner.glazed(leaf, Bit("Leaves", 0, 1, "Door " + label), outline, axis, at_leaf, .032)          # beside the bunk, light of the porch comes through
    else: joiner.leaf(leaf, outline, axis, at_leaf, .032)
    # A recessed channel holds two carriages across the full stroke, including
    # the initial nine millimetres normal to the wall.
    travel = INNER_TRAVEL[label]
    lo_, hi_ = sorted((c, c + travel))
    track = Bit("Small things", .0015, 2)
    for a, b, low, high in ((-.004, .073, .023, .032), (-.004, .025, .005, .026), (.052, .073, .005, .026)):
        track.box(point((lo_ + hi_) / 2, LEAF_TOP + (low + high) / 2, face + sign * (a + b) / 2),
                  point(hi_ - lo_ + .50, high - low, b - a), "dark2")
    hanger = Bit("Leaves", .001, 2, "Door " + label)
    for side in (-1, 1):
        hanger.box(point(c + side * .19, LEAF_TOP + .008, at_leaf), point(.060, .022, .008), "bare")


def chair(x, pilot):
    b, q, k = Bit("Furniture", .008, 3), Bit("Soft", 0), Bit("Small things", .003, 2); y, z = SEAT["y"], SEAT["z"]; R = Matrix.Rotation(radians(12), 3, "X"); back = lambda *a: V((x, y - .275, z + .04)) + R @ V(a)
    b.lathe((x, y, FLOOR - .002), Z, [(.02, -.03), (.10, -.03), (.10, 0), (.215, 0), (.215, .016), (.18, .030), (.075, .045), (.062, .10), (.062, z - FLOOR - .165), (.02, z - FLOOR - .165)], "dark2", 48); joiner.seat_frame(b, k, x, y, z, back, R); b.box((x, y, z - .115), (.50, .50, .045), "dark2")
    centre = "charcoal" if pilot else "fabric"
    pad(q, (x, y + .01, z - .050), (.40, .53, .105), centre, .045, None, .012, (-.09, .09), 0, (40, 40, 7))
    [pad(q, (x + s * .228, y - .01, z - .040), (.095, .50, .135), "fabric", .044, Matrix.Rotation(radians(s * -14), 3, "Y"), .01, (), 0, (12, 30, 8)) for s in (1, -1)]
    [joiner.welt(q, (x + s * .228, y - .01, z - .040), (.095, .50, .135), .044, "fabric", Matrix.Rotation(radians(s * -14), 3, "Y")) for s in (1, -1)]
    Rb = R @ Matrix.Rotation(radians(-90), 3, "X"); fr = Matrix((X, -(R @ Y).cross(X) * -1, R @ Y)).transposed(); Rb = Matrix((X, R @ Z, -(R @ Y))).transposed(); Rb = Matrix((-X, R @ Z, R @ Y)).transposed()
    pad(q, back(0, 0, .335), (.36, .66, .085), centre, .040, Rb, .014, (-.16, 0, .16), 1, (34, 44, 7))
    [pad(q, back(s * .215, .012, .32), (.095, .62, .115), "fabric", .042, Rb @ Matrix.Rotation(radians(s * 16), 3, "Y"), .008, (), 0, (12, 34, 8)) for s in (1, -1)]
    [joiner.welt(q, back(s * .215, .012, .32), (.095, .62, .115), .042, "fabric", Rb @ Matrix.Rotation(radians(s * 16), 3, "Y")) for s in (1, -1)]
    pad(q, back(0, .008, .80), (.27, .185, .095), centre, .044, Rb, .012, (), 0, (26, 20, 8))
    joiner.welt(q, back(0, .008, .80), (.27, .185, .095), .044, centre, Rb)
    [k.cyl(back(s * .07, -.04, .64), back(s * .07, -.02, .80), .010, "bright", 14) for s in (1, -1)]
    for s in (1, -1):
        a = x + s * .29; b.beam((a, y - .27, z - .02), (a, y - .27, z + .20), .030, .065, "dark2", Y); b.beam((x + s * .25, y - .27, z - .02), (a, y - .27, z - .02), .05, .04, "dark2"); b.box((a, y + (.09 if pilot else .04), z + .205), (.050, .78 if pilot else .68, .028), "dark2"); pad(q, (a, y - .03, z + .236), (.072, .46, .042), "fabric", .020, None, .004, (), 0, (12, 30, 6))
        if pilot:                                                    # a real stick for each hand and a small screen before it
            o = V((a, y + STICK["y"], z + .22)); d = V(STICK["d"]).normalized(); k.lathe(o, d, [(.02, 0), (.034, 0), (.030, .012), (.022, .030), (.016, .040)], "rubber", 28); Bit("Grips", .003, 2, "Stick" if s > 0 else "Throttle").lathe(o, d, [(.010, .03), (.014, .05), (.022, .060), (.0235, .080), (.0205, .098), (.0235, .116), (.0205, .134), (.0235, .152), (.0215, .166), (.0235, .180), (.0215, .194), (.012, .201), (.002, .202)], "rubber", 32)
            t = V((a + s * .02, y + .78, z + .325)); eye = V((x, y + .10, 2.30)); n = V((0, eye.y - t.y, eye.z - t.z)).normalized(); u = (Z - n * n.z).normalized(); r = u.cross(n)
            w, h = .105, .0677; lift = n * .0025                     # the glass of a screen stands this far over the floor of its recess, its ink 4 mm higher
            at = lambda x_, y_, d_, t=t, r=r, u=u, n=n: t + r * x_ + u * y_ + n * d_
            half = .107 if s < 0 else h + .016; left, right = -w - .016, w + .016
            if s < 0:                                                # what the pilot switches, at his left hand and in his view: two rows of four fields on the same glass as the screen
                m = -(.1125 + .012 + .157); c = at(m, 0, 0); left = m - .1705
                plate(at(m, .049, .0036), n, u, ["gear", "engines", "drive", "head lamps"], pane=True); plate(at(m, -.049, .0036), n, u, ["reactor", "lamps cab", "fan", "heat"], pane=True)
                zw = c.z - .05; wall = V((-hull.half(c.y + .03, zw, SKIN), c.y + .03, zw)); q_ = -facing(wall.x, wall.y, wall.z)
                joiner.cast_arm([(at(m - .140, -.01, -.022), .016, .034), (at(m - .185, -.02, -.026), .015, .026), (wall - q_ * .006, .015, .030)], n); k.lathe(wall, q_, [(.01, -.012), (.044, -.012), (.044, .006), (.038, .010), (.01, .010)], "dark2", 32)
            edge = joiner.helm_housing(at, left, right, half)
            # From inside the armrest, under the housing and up into its back. Broad where it takes the housing
            joiner.cast_arm([((a, y + .47, z + .205), .0235, .0125), ((a + s * .003, y + .55, z + .196), .0245, .017), ((a + s * .010, y + .66, z + .176), .026, .022), ((a + s * .016, y + .75, z + .176), .030, .021), (at(0, -.085, -.064), .042, .018), (at(0, -.055, -.028), .050, .010)], X)
            k.add([at(x_, y_, .0031) for x_, y_ in ((left + edge, edge - half), (right - edge, edge - half), (right - edge, half - edge), (left + edge, half - edge))], [(0, 1, 2, 3)], "screen");  # one sheet, its edge under the rim
            SCREENS.append(dict(name="Screen " + ("port" if s < 0 else "starboard"), page="flight" if s < 0 else "ground", center=tuple(t + lift + n * .0008), right=tuple(r), up=tuple(u), width=2 * w, height=2 * h))


def chest(b, x0, x1, y0, y1, z0, z1, ys, zs, mat="cab"):
    """The empty body of a chest: back, sides, and a board between every two drawers."""
    b.span(x0, x0 + .018, y0, y1, z0, z1, mat); [b.span(x0, x1, y - .009, y + .009, z0, z1, mat) for y in (y0 + .009, *ys, y1 - .009)]; [b.span(x0, x1, y0, y1, z - .007, z + .007, mat) for z in (z0 + .007, *zs, z1 - .007)]


def drawer(name, x1, yc, w, z0, z1, deep, grip=.20, low=.75):
    """Front, grip and the box behind it, open above."""
    b, k = Bit("Furniture", .008, 3, name), Bit("Small things", .0035, 2, name); joiner.front(b, k, x1 - .001, yc - w / 2, yc + w / 2, z0, z1, grip)
    xa, xb, h, za, zb = x1 - .022 - deep, x1 - .022, w / 2 - .022, z0 + .012, z0 + .012 + (z1 - z0) * low; q = Bit("Drawer box", .002, 1, name); q.span(xa, xb, yc - h, yc + h, za, za + .010, "ply"); q.span(xa, xa + .012, yc - h, yc + h, za, zb, "ply"); [q.span(xa, xb, yc + e * h - .006, yc + e * h + .006, za, zb, "ply") for e in (1, -1)]; TOUCH.append((name, (x1 + .01, yc, z1 - .03)))


TOUCH = []


def ring_(k, x, y):
    """Tie-down ring, flush in the floor."""
    o = V((x, y, FLOOR)); k.lathe(o, Z, [(.056, -.006), (.068, -.006), (.068, .0025), (.056, .0025)], "bare", 36, True); k.lathe(o, Z, [(.002, -.004), (.057, -.004), (.057, .0008), (.002, .0008)], "black", 32); torus(k, o + V((0, 0, .002)), Z, .037, .0062, "bright", 32, 8); k.box(o + V((0, .040, .002)), (.034, .018, .006), "bare")


def aft_return():
    """Sweep a rolled engine cover between the bulkheads, following the rising stern at the deck."""
    x, top, r = AFT_CASE, BUNK["z"], .105
    y = np.linspace(STERN[1] - .006, WET["wall"][0] + .006, 52)
    rows, finishes = [], []
    def row(u, z, mat):
        wall = np.array([hull.half(v, z, SKIN) for v in y])
        if u is None:
            face = wall + .010
        else:
            # Blend into the bilge before the lining can cross the shoe.
            limit = wall - .024
            face = .5 * (u + limit - np.hypot(u - limit, .035))
        if rows: finishes.append(mat)
        rows.append(np.stack((face, y, np.full_like(y, z)), axis=-1))

    # Carry the studded deck round the turn, with a recessed kick strip above it.
    for z in (-.005, .012, .027, .043, .060, .080, .101):
        row(x + .008, FLOOR + z, "floor")
    for z in (.121, .147, .169): row(x + .008, FLOOR + z, "dark2")
    for z in (.180, .210, .255, .315, .42, .56): row(x, FLOOR + z, "panel")
    row(x + .006, top - r - .024, "panel")
    row(x + .006, top - r - .015, "dark2")
    row(x, top - r, "cab")
    for a in np.linspace(0, pi / 2, 12)[1:]:
        row(x + r * (1 - cos(a)), top - r + r * sin(a), "cab")
    row(None, top, "cab")

    p = np.array(rows)
    n = np.cross(np.gradient(p, axis=0), np.gradient(p, axis=1))
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    i = np.arange(p.shape[0] * len(y)).reshape(p.shape[:2])
    faces = np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[:-1, 1:]], -1)
    for mat in dict.fromkeys(finishes):
        f = faces[np.array(finishes) == mat].reshape(-1, 4)
        Patch(p.reshape(-1, 3), n.reshape(-1, 3), f).emit(mat, "Hull", "Engine housing")


def stores(b, k):
    """Fit the case around the starboard wheel arch without opening the rear lining."""
    s = STORE
    x0, x1 = s["x"]
    y0, y1 = s["back"], s["front"]
    z0, z1 = s["z"]
    aft, left = WET["wall"][1] + .004, WET["x"][1] + .004
    cheek = AFT_CASE + .024
    edge = y1 - .045
    # The engine remains outboard of the cheek. Only the narrow forward
    # return and the worktop run to the hull. The top follows its plan curve.
    b.span(left, cheek, aft, aft + .025, FLOOR, z1 + .012, "panel")
    b.span(left, x0 - .010, aft + .025, edge, FLOOR, z1 + .012, "cab")
    b.span(x1 + .010, cheek, aft + .025, edge - .032, FLOOR, z1 + .012, "cab")
    # House the plinth four millimetres into both gables and the back.
    b.span(x0 - .014, x1 + .014, aft + .021, edge - .024, FLOOR - .004, z0 - .012, "dark2")
    b.prism([(x1 + .010, FLOOR)] + [(hull.half(edge, z, SKIN) + .009, z) for z in np.linspace(FLOOR, z1 + .012, 20)]
            + [(x1 + .010, z1 + .012)], "y", edge - .032, edge, "cab")
    cap = [(left, aft)] + [(hull.half(y, z1 + .03, SKIN) + .009, y) for y in np.linspace(aft, y1 - .008, 10)]
    cap += [(left + .055, y1 - .008), (left, y1 - .063)]
    b.prism(cap, "z", z1 + .012, z1 + .050, "wood")
    # Stationary channels, then the matching inner runners on the moving bin.
    for a, d in ((x0 - .010, 1), (x1 + .010, -1)):
        k.span(a - d * .002, a + d * .019, y0, edge - .012, z0 + .045, z0 + .096, "dark2")
    face = Bit("Furniture", .008, 4, s["name"])
    tub = Bit("Drawer box", .003, 2, s["name"])
    pull = Bit("Small things", .002, 2, s["name"])
    # An actual recess opening below a rolled titanium pull. The front skin
    # steps back into the drawer at the top, leaving a finger's depth behind it.
    face.span(x0, x1, y1 - .040, y1 - .012, z0, z1 - .102, "cab")
    face.span(x0, x1, y1 - .072, y1 - .040, z1 - .125, z1, "dark2")
    joiner.framed(face, y1 - .012, .004, x0 + .001, x1 - .001, z0 + .001, z1 - .103, lambda d, u, z: (u, d, z), .055, .009, ((x0 + x1) / 2,))
    profile = [(y1 - .040, z1 - .025), (y1 - .012, z1 - .025),
               (y1 - .012, z1 - .043), (y1 - .004, z1 - .043),
               (y1, z1 - .039), (y1, z1 - .010), (y1 - .008, z1 - .002),
               (y1 - .040, z1 - .002)]
    pull.prism(profile, "x", x0 + .010, x1 - .010, "bright")
    bottom = z0 + .015
    tub.span(x0 + .021, x1 - .021, y0, y1 - .041, bottom, bottom + .014, "ply")
    tub.span(x0 + .021, x1 - .021, y0, y0 + .014, bottom + .014, z1 - .155, "ply")
    for a, d in ((x0, 1), (x1, -1)):
        # Fold the outer skin round each end so a diagonal view across the
        # closed front cannot look through the runner slot into the tub.
        tub.span(a, a + d * .017, y1 - .112, y1 - .040, z0 + .099, z1 - .125, "cab")
        tub.span(a + d * .021, a + d * .034, y0 + .014, y1 - .041, bottom + .014, z1 - .155, "ply")
        pull.span(a + d * .010, a + d * .021, y0 + .007, y1 - .060, z0 + .048, z0 + .093, "bright")
    TOUCH.append((s["name"], ((x0 + x1) / 2, y1, z1 - .025)))


# Lift-out plates of the deck. Each joint stays clear of the tie-down rings, the feet of the chairs and the sills
DECK_JOINTS = [lambda X, Y, Z: X + .34, lambda X, Y, Z: X - .46] + [lambda X, Y, Z, y=y: Y - y for y in (-3.15, -2.44, -1.72, -.44, .44, 1.52, 2.62)]


def lining_joints():
    """Where one plate of the lining ends: round every opening, along the wall over bunk and bench, and across at the middle of a window."""
    o = lambda fn, w: lambda X, Y, Z: joiner.outer(hull, SKIN, fn)(X, Y, Z) + w
    frames = [o(can, .085), o(quarter, .07), o(galley, .07), o(berth, .07), o(sky_, .046), lambda X, Y, Z: door(X, Y, Z) + .065]
    return frames, [lambda X, Y, Z: Z - 1.878, lambda X, Y, Z: Z - 2.860, lambda X, Y, Z: where(Z > 2, X, 9.) - .52, lambda X, Y, Z: where(Z > 2, X, 9.) + .72,
                    *[lambda X, Y, Z, y=y: Y - y for y in (-3.1, -2.42, -.45, .45, 1.9, 2.6)]]          # on the lines where export.py changes from board to cloth


def inside():
    i = hull.surf(SKIN); o = hull.surf(); i.cut(lambda *p: lo(-can(*o.P.T) - .020, -sky_(*o.P.T) - .016))
    for fn in (arch, door, quarter, galley, berth): i.cut(lambda *p, fn=fn: -(fn(*p) + (.016 if fn is not arch else .03)))
    for fn in (door,) + PANES: r = hull.surf(SKIN + frame_inset()); at = o.P.T if fn in (can, sky_) else None; r.cut(lambda *p, fn=fn, at=at: lo(fn(*(p if at is None else at)) + (.055 if fn is can else .036), .004 - fn(*(p if at is None else at)), hi(p[2] - FLOOR, p[1] - EDGE))); r.emit("dark2", "Hull", "Window frame", True)
    i.cut(lambda X, Y, Z: lo(hi(Z - FLOOR, Y - EDGE), Y - STERN[1] + joiner.SEAT + .005)); joiner.plates(i, *lining_joints(), "liner", "Lining", -1, lambda c, _: c[:, 2].mean() < 1.878 and "cloth")
    joiner.door_seal(hull.surf(SKIN), door)
    f = plane("z", FLOOR, (-1.8, 1.8), (-4.1, 4.5), .05); f.cut(lambda *p: lo(hull.inside(*p, .10), -arch(*p, .03), p[1] - STERN[1] + joiner.SEAT + .005, EDGE - p[1], hi(np.abs(p[1]) - DOOR["hy"] + .198, 1.530 - p[0]))); joiner.plates(f, [], DECK_JOINTS, "floor", "Floor")
    v = plane("y", EDGE, (-1.7, 1.7), (.5, FLOOR), .03); v.cut(lambda *p: room(*p, g=.02)); v.emit("leaf", "Hull", "Floor front"); xe = max(q for q in np.linspace(.8, 1.7, 200) if hull.inside(np.array([q]), np.array([EDGE]), np.array([FLOOR]), .15)[0] > 0); e_ = Bit("Floor edge", .003, 2); e_.box((0, EDGE - .010, FLOOR + .014), (2 * xe, .045, .030), "bare")
    for y in (-1.95, -.93, .93):                                      # ribs that carry the hull show inside
        joiner.rib(lambda up: hull.surf(SKIN + up), .028, y, [lambda X, Y, Z: Z - FLOOR] + [lambda *p, fn=fn: -(fn(*p) + .02) for fn in OPEN])
    w = lambda ax, a, b, u, v, k: wall(ax, a, b, u, v, k, ("panel", "panel"), "Hull", "Bulkhead", "dark2", .05); full = lambda *p: lo(room(*p, g=.02), clear(*p))
    hole = lambda X, Y, Z: rect(X, Z, HOLE["x"], FLOOR + (JAMB_HEIGHT - .05) / 2, HOLE["half"], (JAMB_HEIGHT + .05) / 2, HOLE["r"])
    across = [lambda X, Y, Z: Z - 1.878, lambda X, Y, Z: X + 1.02, lambda X, Y, Z: X - .745]
    joiner.bulkhead("y", *FORE, (-1.7, 1.7), (1.0, 3.4), rib(), across, across, hole)
    # Above the basin the lining bows past 1.70 m. Let rib() cut the
    # starboard jamb to the actual wall instead of leaving a straight gap.
    joiner.bulkhead("y", *AFT, (-1.7, 1.76), (1.0, 3.4), aftwall(), across, across, hole)
    # The plates of the stern wall stop 24 mm short of the lining. Lining and deck run on past the floor of that joint.
    # Wider than the other joints: from the door the edge of the plate hides a third of it beside the window.
    stern = lambda X, Y, Z: hull.inside(X, Y, Z, SKIN + .024) + joiner.HALF
    joiner.bulkhead("y", *STERN, (-1.7, 1.7), (1.0, 3.4), full, [], [lambda X, Y, Z: Z - 1.878, lambda X, Y, Z: Z - 2.860, lambda X, Y, Z: X + .72, lambda X, Y, Z: X - .52], ends=[stern])
    joiner.bulkhead("x", *WET["x"], (WET["wall"][0] - .005, AFT[0] + .02), (1.0, 3.4), wetwall, *[[lambda X, Y, Z: Z - 1.878, lambda X, Y, Z: Y + 2.44]] * 2, lambda X, Y, Z: rect(Y, Z, sum(WET["door"]) / 2, FLOOR + (JAMB_HEIGHT - .05) / 2, .45, (JAMB_HEIGHT + .05) / 2, HOLE["r"])); w("y", *WET["wall"], (WET["x"][1] - .01, 1.7), (1.0, 3.4), full)
    b, k, q = Bit("Furniture", .008, 3), Bit("Small things", .0035, 2), Bit("Soft", 0)
    pressure_door("y", FORE, HOLE["x"], HOLE["half"], "helm")
    pressure_door("y", AFT, HOLE["x"], HOLE["half"], "cabin")
    pressure_door("x", WET["x"], sum(WET["door"]) / 2, .45, "washroom")
    joiner.skirting(lambda up: hull.surf(SKIN + up), [lambda X, Y, Z: Z - FLOOR, lambda X, Y, Z: 2.0 - Y, lambda X, Y, Z: Y + 2.3] + [lambda X, Y, Z, y=y, s=s: hi(s * (Y - y) - .054, -s * (Y - y)) for y in (-1.95, -.93, .93) for s in (1, -1)] + [lambda *p, fn=fn: -(fn(*p) + .036) for fn in OPEN],
                    [("x", WET["x"][0], -1, WET["wall"][0], WET["door"][0] - .052), ("x", WET["x"][0], -1, WET["door"][1] + .052, AFT[0])]
                    + [("y", y, s, x0, x1) for y, s in ((FORE[0], -1), (FORE[1], 1), (AFT[1], 1), (AFT[0], -1)) for x0, x1 in ((-hull.half(y, FLOOR + .085, SKIN) - .010, HOLE["x"] - HOLE["half"] - .052), (HOLE["x"] + HOLE["half"] + .052, hull.half(y, FLOOR + .085, SKIN) + .010))])
    [b.box((HOLE["x"], sum(a) / 2, FLOOR + .003), (.95, .075, .008), "bare") for a in (FORE, AFT)]; b.box((sum(WET["x"]) / 2, sum(WET["door"]) / 2, FLOOR + .003), (.055, .89, .008), "bare")

    aft_return()
    for ax in ARCH["y"]:                                              # what the engines take from the rooms
        for s in (1, -1):
            r = ARCH["r"] + .03; a, x = np.linspace(-.1, pi + .1, 80), np.linspace(ARCH["x"] - .03, 1.80, 16); A, B = np.meshgrid(a, x, indexing="ij"); N = np.stack([0 * B, np.cos(A), np.sin(A)], -1).reshape(-1, 3); n = np.arange(A.size).reshape(A.shape); c = Patch(np.stack([s * B, ax + r * np.cos(A), ARCH["z"] + r * np.sin(A)], -1).reshape(-1, 3), N, np.stack([n[:-1, :-1], n[1:, :-1], n[1:, 1:], n[:-1, 1:]], -1).reshape(-1, 4))
            e = plane("x", s * (ARCH["x"] - .03), (ax - r, ax + r), (FLOOR, 1.9), .03); e.cut(lambda X, Y, Z: circ(Y, Z, ax, ARCH["z"], r)); e.N *= -s
            if ax < 0 and s > 0:
                for q_ in (c, e): q_.cut(lambda X, Y, Z: Y - WET["wall"][0] - .010)
            for q_ in (c, e): q_.cut(lambda X, Y, Z: lo(room(X, Y, Z, g=.02), Z - FLOOR)); q_.emit("housing", "Hull", "Engine housing")
            if ax > 0: joiner.housing(k, e, c, s, ARCH["x"] - .03, ax, ARCH["z"], r, FLOOR); k.tube([(s * (ARCH["x"] - .032), ax + r * cos(t), ARCH["z"] + r * sin(t)) for t in np.linspace(0, pi, 30)], .009, "dark2", 10, 0)
    # Helm: two chairs side by side, nothing between the pilot and the glass. Eight lit fields beside his left screen, on the same glass
    chair(-SEAT["x"], True); chair(SEAT["x"], False);
    # Porch: a bench with the printer on it and drawers under it, the rest is free floor
    x0, x1 = BENCH["x"]; y0, y1 = AFT[1] + .012, FORE[0] - .012; zt = BENCH["z"]; b.span(x0 + .10, x1 - .06, y0, y1, FLOOR, FLOOR + .09, "dark2"); b.span(x0, x1, y0, y1, zt - .042, zt, "wood"); b.span(x0 - .0, x0 + .025, y0, .25, zt, zt + .055, "wood"); joiner.edging(b, x1, y0, y1, zt - .034, zt - .008); n = 3; L = (y1 - y0 - .012) / n
    chest(b, x0, x1 - .024, y0, y1, FLOOR + .09, zt - .042, [y0 + .006 + L * i for i in (1, 2)], [FLOOR + .381, FLOOR + .651])
    for i in range(n):
        for j, (z0, z1) in enumerate(((FLOOR + .105, FLOOR + .375), (FLOOR + .387, FLOOR + .645), (FLOOR + .657, zt - .052))): drawer(f"Drawer {i + 1} {j + 1}", x1, y0 + .006 + L * (i + .5), L - .012, z0, z1, .50)
    [ring_(k, x, y) for x in (-.78, .10, .82, 1.42) for y in ((-.88, 0.0, .88) if -.5 < x < 1.4 else (-.52, .52))]
    s_ = Bit("Sill", .003, 2); xs = hull.half(0, 1.02); s_.span(1.51, xs - .003, -.45, .45, FLOOR - .004, FLOOR + .011, "bare"); [s_.box((xs - .135 + i * .036, 0, FLOOR + .013), (.012, .84, .005), "rubber") for i in range(4)]
    s_.prism([(1.487, FLOOR - .003), (1.512, FLOOR + .0105), (1.512, FLOOR - .003)], "y", -.449, .449, "bare"); [s_.cyl((1.560, y, FLOOR + .008), (1.560, y, FLOOR + .0125), .011, "bright", 6) for y in (-.39, -.13, .13, .39)]
    y, z = -.785, 2.20; x = hull.half(y, z) - SKIN; d_ = -facing(hull.half(y, z), y, z); plate(V((x, y, z)) + d_ * .002, d_, Z, [], "Door"); plate((.60, FORE[0] - .001, 2.20), (0, -1, 0), Z, ["lamps lock", "porch"], "Door helm"); plate((.50, FORE[1] + .001, 2.20), (0, 1, 0), Z, [], "Door helm")
    plate((-.70, AFT[1] + .001, 2.20), (0, 1, 0), Z, [], "Door cabin"); plate((-.70, AFT[0] - .001, 2.20), (0, -1, 0), Z, ["lamps"], "Door cabin"); plate((WET["x"][0] - .001, -1.245, 2.20), (-1, 0, 0), Z, [], "Door washroom")
    g = Bit("Grip in", .003, 2); p = [V((hull.half(-.785, z) - SKIN, -.785, z)) for z in (1.45, 2.02)]; g.tube([p[0], p[0] - X * .07, p[1] - X * .07, p[1]], .016, "orange2", 14, 5)
    # Cabin: the bunk over the engine housing, the head away from the reactor. A step pulls out under it
    x0, x1 = BUNK["x"]; y0, y1 = BUNK["y"]; z = BUNK["z"]; L = y1 - y0; b.prism([(-1.20, y0), (-1.20, y1)] + [(-hull.half(q, z - .06, SKIN) - .02, q) for q in np.linspace(y1, y0, 9)], "z", z - .080, z - .056, "wood"); b.span(-1.235, x1, y0, y1, z - .085, z - .052, "wood"); b.span(x1 - .028, x1 + .002, y0, y1, z - .13, z + .045, "wood"); joiner.edging(b, x1 + .002, y0, y1 + .004, z + .008, z + .036); b.span(x1 - .35, x1 - .06, y0, y1, FLOOR, FLOOR + .04, "dark2"); chest(b, x1 - .40, x1 - .020, y0, y1, FLOOR + .04, z - .085, [(y0 + y1) / 2], [FLOOR + .340]); b.span(x1 - .40, x1 - .020, y0, y1, z - .140, z - .085, "cab"); b.span(-1.235, x1 + .002, y1 - .001, y1 + .026, FLOOR, z + .045, "leaf"); b.prism([(-1.22, FLOOR), (-1.22, z + .045)] + [(-hull.half(y1, q, SKIN) - .02, q) for q in np.linspace(z + .045, FLOOR, 12)], "y", y1 + .002, y1 + .023, "leaf")
    for j in range(2):
        yc = y0 + L * (.25 + .5 * j); drawer(f"Bunk drawer {j + 1}", x1 + .006, yc, L / 2 - .012, FLOOR + .345, z - .140, .34, .26)
        if not j: drawer("Bunk drawer 3", x1 + .006, yc, L / 2 - .012, FLOOR + .045, FLOOR + .335, .34, .26); continue
        n_, z0, z1 = "Bunk step", FLOOR + .045, FLOOR + .335; fb, fk = Bit("Furniture", .008, 3, n_), Bit("Small things", .0035, 2, n_); h = L / 4 - .006; joiner.front(fb, fk, x1 + .005, yc - h, yc + h, z0, z1, .26); fb.span(x1 - .33, x1 - .017, yc - h + .02, yc + h - .02, z1 - .028, z1 - .003, "wood"); [fb.span(x1 - .33, x1 - .017, yc + e * (h - .03) - .009, yc + e * (h - .03) + .009, z0, z1 - .028, "leaf") for e in (1, -1)]; [fk.box((x1 - .24 + i * .045, yc, z1 - .001), (.014, .70, .004), "rubber") for i in range(5)]; TOUCH.append((n_, (x1 + .016, yc, z1 - .03)))
    xm = (x0 + x1) / 2 - .01; ym = (y0 + y1) / 2; pad(q, (xm, ym, z), (x1 - x0 - .06, L - .04, .098), "wool", .045, None, .012, (), 0, (40, 80, 7)); joiner.welt(q, (xm, ym, z), (x1 - x0 - .06, L - .04, .098), .045, "wool"); pad(q, (xm, y1 - .25, z + .095), (.60, .36, .115), "pillow", .055, None, .035, (), 0, (40, 30, 9), .0035, 2, True); pad(q, (xm + .018, ym - .27, z + .052), (x1 - x0 - .03, 1.30, .075), "quilt", .035, None, .012, (), 0, (50, 90, 7), .0042, 7); pad(q, (xm + .018, y1 - .62, z + .082), (x1 - x0 - .03, .17, .067), "pillow", .026, None, .010, (), 0, (50, 20, 6), .003, 9)
    b.span(x0 + .06, x1 - .02, y1 - .001, y1 + .024, z + .045, z + .36, "woodx"); pad(q, (xm + .02, y1 - .022, z + .22), (.70, .24, .05), "fabric", .024, Matrix((X, Z, -Y)).transposed(), .012, (-.18, 0, .18), 0, (50, 30, 6))
    # Recess the diffuser behind the wood lip. The reading switch stays beside the pillow.
    k.span(x0 + .09, x1 - .05, y1 + .024, y1 + .039, z + .346, z + .359, "lamp reading")
    lamp("Reading", "reading", (xm + .03, y1 + .032, z + .359), Z, 0, .02, 6)
    yp, zp = -2.065, 1.94; dp = -facing(-hull.half(yp, zp), yp, zp); plate(V((-hull.half(yp, zp) + SKIN, yp, zp)) + dp * .002, dp, Z, ["reading"])
    joiner.alcove(ALCOVE, AFT)
    # The utility room retains the only working basin in Swift.
    stores(b, k)
    side = lambda y, z0, z1: [(hull.half(y, z) - SKIN + .02, z) for z in np.linspace(z0, z1, 9)]
    xo = hull.half(-1.47, 1.835) - SKIN + .02; xb = 1.475; b.span(1.29, xo, -1.77, -1.17, 1.815, 1.855, "wood"); b.prism([(1.40, FLOOR)] + side(-1.72, FLOOR, 1.815) + [(1.40, 1.815)], "y", -1.72, -1.17, "cab"); joiner.framed(b, 0, .004, -1.716, -1.174, FLOOR + .10, 1.805, lambda d, u, z: (1.40 - d, u, z)); b.span(1.391, 1.402, -1.712, -1.178, FLOOR - .002, FLOOR + .085, "dark2"); k.lathe((xb, -1.47, 1.855), Z, [(.02, -.008), (.10, .000), (.145, .045), (.164, .095), (.168, .105), (.162, .108), (.152, .100), (.130, .056), (.09, .014), (.02, .006)], "china", 56); k.lathe((xb, -1.47, 1.864), Z, [(.002, .0), (.022, .0), (.022, .004), (.002, .004)], "bright", 24)
    xt = xb + .185; k.lathe((xt, -1.47, 1.855), Z, [(.01, 0), (.024, 0), (.024, .008), (.014, .014), (.01, .014)], "bright", 28); k.tube([(xt, -1.47, 1.86), (xt, -1.47, 2.08), (xt - .045, -1.47, 2.135), (xt - .12, -1.47, 2.135), (xt - .145, -1.47, 2.085)], .0115, "bright", 16, 7); plate((.92, AFT[0] - .001, 2.20), (0, -1, 0), Z, ["basin", "lamps toilet"], "Door washroom")
    st = Bit("Strips", .002, 1)
    # Lamps in the ceiling: a shallow trough with a soft strip in it
    for y0_, y1_, x, c in ((1.40, 2.55, .0, "helm"), (-.72, .72, -.05, "hold"), (-3.55, -1.35, -.10, "cabin")): z = min(hull.top(y0_, x), hull.top(y1_, x)) - SKIN; b.box((x, (y0_ + y1_) / 2, z - .010), (.16, y1_ - y0_, .040), "leaf"); joiner.lamp_case(x, y0_, y1_, z, .08); st.box((x, (y0_ + y1_) / 2, z - .032), (.060, y1_ - y0_ - .08, .010), "lamp " + c); m = max(2, round((y1_ - y0_) / .6)); [lamp(f"{c.capitalize()} {i + 1}", c, (x, y0_ + (y1_ - y0_) * (i + .5) / m, z - .06), (0, 0, -1), 0, 0, 22 * (y1_ - y0_) / m) for i in range(m)]
    z = hull.top(-1.9, 1.05) - SKIN; b.box((1.0, -1.9, z - .02), (.12, .60, .04), "leaf"); joiner.lamp_case(1.0, -2.2, -1.6, z - .010, .06); st.box((1.0, -1.9, z - .042), (.05, .52, .010), "lamp toilet"); lamp("Toilet", "toilet", (1.0, -1.9, z - .07), (0, 0, -1), 0, 0, 16)
    for n, z in (("upper", ALCOVE["z"][1] - ALCOVE["lining"]), ("lower", ALCOVE["shelf"] - ALCOVE["board"])): lamp(f"Alcove {n}", "cabin", (sum(ALCOVE["x"]) / 2, AFT[0] + .035, z - .012), (0, 0, -1), 0, 0, 1.8)


def below():
    """Under the floor and behind the stern wall: what a torn plate shows. The shield keeps the reactor off the bunk."""
    b = Bit("Machines", 0)
    for a, c, x, m in ((-2.36, -1.74, .80, "leaf"), (-1.62, -1.20, .88, "leaf"), (-1.06, -.07, .92, "teal2"), (.07, 1.06, .92, "teal2"), (1.20, 2.12, .88, "leaf")): b.span(-x, x, a, c, max(belly(x, a), belly(x, c), belly(0, 0)) + (TRAY["deep"] + .045 if a > -1.7 else .115), FLOOR - joiner.SEAT - .001, m)
    b.box((0, STERN[0] - .034, BELL["z"]), (1.30, .070, 1.10), "dark2"); b.lathe((0, STERN[0] - .068, BELL["z"]), -Y, [(.02, 0), (.40, 0), (.44, .03), (.44, .20), (.40, .23), (.24, .26), (.24, .44), (.02, .44)], "bright", 32); [b.cyl((s * .70, STERN[0] - .16, 1.65), (s * .70, STERN[0] - .16, 2.45), .13, "orange2", 16) for s in (1, -1)]


def build():
    c = bpy.data.collections.new("Swift"); bpy.context.scene.collection.children.link(c); begin(c); [l.clear() for l in (PLATES, PANELS, SCREENS, LAMPS, TOUCH)]
    skins(0.0, 0.0); engines(); lamps(); service(); legs(); steps(); net_eyes(); inside(); below(); finish_all(); bpy.context.view_layer.update(); return c
