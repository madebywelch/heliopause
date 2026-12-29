"""The Heron, base builder. Heron() draws the whole outside once: parked, engines aft, the frame in the jaws, everything shut
and the gangway level. Every piece knows its moving body, and motion.py says how that moves.

Colour says what a thing does: cream is hull, teal is belly and machinery, orange moves the load or is held by a hand, graphite is a joint."""
import hullwork
from shape import *
from size import *

CABK = [(13.0, 3.2, .06, .05, .05, 2, 2), (12.88, 3.2, .80, .55, .55, 2.4, 2.4), (12.2, 3.3, 1.45, 1.10, 1.05, 2.8, 2.8), (10.8, 3.5, 1.80, 1.55, 1.38, 3.2, 3.4), (8.6, 3.6, 1.85, 1.68, 1.48, 3.6, 4.0),
        (6.9, 3.65, 1.82, 1.80, 1.46, 3.6, 4.0), (5.2, 3.68, 1.74, 2.12, 1.42, 3.6, 3.9), (4.2, 3.70, 1.70, 2.26, 1.40, 3.5, 3.9)]         # the roof rises aft and runs into the spine
SPINEK = [(9.6, 4.72, .50, .25, .30, 3, 3), (9.2, 4.92, 1.05, .45, .40, 3.4, 3.4), (7.0, 5.72, 1.20, .70, .60, 4, 4), (4.6, 6.24, 1.25, .84, .68, 4.5, 4.5), (1.2, 6.36, 1.25, .97, .72, 4.5, 4.5), (-2.1, 6.36, 1.25, 1.02, .72, 4.5, 4.5), (-5.6, 6.36, 1.25, .95, .72, 4.5, 4.5),
          (-9.0, 6.26, 1.24, .78, .66, 4.5, 4.5), (-11.2, 6.12, 1.10, .66, .56, 4, 4), (-12.8, 5.94, .76, .47, .39, 3, 3), (-13.3, 5.88, .32, .20, .20, 2.4, 2.4)]
def _nest():
    """The room of the bunk: the spine from within, twelve centimetres of wall all round, open below into the cab."""
    R = spline(SPINEK, 600)[::-1]; out = []
    for y in (8.24, 8.20, 7.8, 7.4, 7.0, 6.4, 5.9, 5.42, 5.38):
        zc, w, up = (float(np.interp(y, R[:, 0], R[:, k])) for k in (1, 2, 3)); e = .02 if y in (8.24, 5.38) else 0; out.append((y, zc, w - .12 - e, up - .12 - e, zc - BUNK["z"] + .065, 4, 3.5))
    return out


NEST = _nest()
WALL = .11
PORT_Z = 5.90                                  # middle of the two round windows of the bunk
AFT_TOP, AFT_LOW = (4.88, 5.32), (6.06, 2.12)         # the sloping rear wall of the cab as (y, z)
SLOPE = (AFT_LOW[0] - AFT_TOP[0]) / (AFT_LOW[1] - AFT_TOP[1])
FRONT = [(10.74, 2.36), (11.42, 4.60), (13.4, 4.60), (13.4, 2.36)]
SIDE = [(6.62, 3.10), (6.18, 4.36), (7.42, 4.36), (7.42, 3.10)]


CIRCUIT = dict(leg="work", tail="work", flood="load", rear="load", frame="load", door="entry", head="head")


class Heron:
    def __init__(self, name="Heron"):
        self.lamps, self.eyes, self.lines = [], [], []
        self.col = into(name)
        self.spine(); self.arms(); self.legs(); self.engines(); self.cab(); self.steps(); self.trolley(); self.head(); self.small()

    # ------------------------------------------------------------ hull
    def spine(self):
        skin("spine", "cream", [(0, .014, -1, -5.86, "teal")], [("y", q) for q in (6.5, 3.3, 0.2, -4.4, -7.5, -10.4, -11.9)])
        o = hull("Spine", SPINEK, "spine", 190, 132)
        slot = prism(rounded([(2.75, 5.0), (2.75, 6.18), (-6.95, 6.18), (-6.95, 5.0)], [.1, .35, .35, .1]), "x", -.93, .93, "teal")
        eyelid = lambda g, mt="graphite": prism(rounded([(6.95 + a, PORT_Z + b) for a, b in ((-.22 - g, -.16 - g), (.22 + g, -.16 - g), (.22 + g, .16 + g), (-.22 - g, .16 + g))], .155 + g), "x", -2, 2, mt)
        holes = [eyelid(.03)]
        for s in (-1, 1):                                               # a straight sleeve through the wall, two centimetres proud of the lining, so the window has a clean rim inside
            f = prism(rounded([(6.95 + a, PORT_Z + b) for a, b in ((-.252, -.192), (.252, -.192), (.252, .192), (-.252, .192))], .187), "x", .60 * s, 1.35 * s, "lining", "Porthole sleeve"); carve(f, [eyelid(0, "lining"), hull("cut", grow(NEST, -.022), "lining", 160, 240, keep=False)]); carve(f, hull("cut", grow(SPINEK, -.030), "lining", 190, 132, keep=False), "INTERSECT")
        for a, b, c, mt in ((.010, -.029, .045, "graphite"), (-.030, -.042, .01, "pane")):          # frame and glass of the bunk's portholes, from the same skin
            f = carve(hull("Porthole", grow(SPINEK, a), mt, 190, 132, keep=False), hull("cut", grow(SPINEK, b), mt, 190, 132, keep=False)); f = carve(f, [eyelid(c)], "INTERSECT")
            if mt == "graphite": carve(f, [eyelid(0)])
        hullwork.doubler(SPINEK, (190, 132), eyelid, .040, .090, -.005, .006, "cream")
        self.backbone = carve(o, [slot] + holes)
        p = part("Spine frames"); q = part("Spine fittings", .004)
        # Ring frames in the bay: the two side walls of the spine carry the load, the rings keep them apart
        for y in (2.3, 1.1, -.5, -2.1, -3.7, -5.3, -6.5):
            p.prism([(-.935, 6.17), (.935, 6.17), (.935, 5.90), (.62, 6.05), (-.62, 6.05), (-.935, 5.90)], "y", y - .05, y + .05, "graphite")
        for s in (-1, 1):
            p.ibeam((s * .98, 2.68, 5.595), (s * .98, -6.88, 5.595), .20, .17, "rail", tw=.022, tf=.026)
            for y in np.arange(2.3, -6.8, -.9): p.box((s * .98, y, 5.70), (.24, .16, .06), "graphite")
            for y in (2.72, -6.92): p.box((s * .98, y, 5.60), (.24, .06, .22), "graphite")
        # Two bands over the hoists, the magazine of building stock under the tail
        for y in (2.05, -6.25): self.band(SPINEK, y, .23, "orange", .008)
        self.top_things(q); self.magazine(q)
        for r in (p, q): r.emit()

    def band(self, K, y, w, mat, t, bay=True):
        R = spline(K, 400); i = int(np.argmin(abs(R[:, 0] - y))); zc, a, up, dn, nu, nd = R[i, 1:]; sl = np.gradient(R[:, 1], R[:, 0])[i]
        x1, z1 = section(a + t, up + t, dn + t, nu, nd, 220); P, F, m = [], [], []
        keep = [j for j in range(220) if not (bay and z1[j] < -dn * .8 and abs(x1[j]) < 1.02)]       # open over the bay
        for yy in (y - w / 2, y + w / 2): P += [(x1[j], yy, z1[j] + zc + sl * (yy - y)) for j in range(220)]
        F = [(j, (j + 1) % 220, 220 + (j + 1) % 220, 220 + j) for j in range(220) if j in keep and (j + 1) % 220 in keep]
        solid("Band", P, F, mat)

    def top(self, x, y, K=SPINEK, lift=0.0):
        """Height of a hull's upper skin at a place."""
        R = spline(K, 500); i = int(np.argmin(abs(R[:, 0] - y))); zc, w, up, dn, nu, nd = R[i, 1:]
        return zc + up * max(0, 1 - (abs(x) / w) ** nu) ** (1 / nu) + lift

    def top_things(self, q):
        # Beacon and antenna
        q.cyl((0, -11.3, self.top(0, -11.3) - .02), (0, -11.3, self.top(0, -11.3) + .10), .05, "graphite", 16); q.lathe((0, -11.3, self.top(0, -11.3) + .10), Z, [(.055, 0), (.055, .06), (.03, .10), (0, .11)], "beacon", 20)
        q.cyl((.45, -.9, self.top(.45, -.9) - .02), (.45, -.9, self.top(.45, -.9) + .05), .06, "graphite", 14); q.cyl((.45, -.9, self.top(.45, -.9) + .05), (.45, -1.0, self.top(.45, -.9) + .62), .013, "graphite", 8)
        self.lamp_at((0, -13.33, 5.88), (0, -1, -.15), .07, 30, 70, q, "tail")

    def magazine(self, q):
        """Twelve hundred kilograms of building stock in a flat magazine under the tail, where the weight balances the cab."""
        K = [(-9.95, 5.62, .30, .10, .16, 4, 4), (-10.1, 5.60, .52, .14, .27, 5, 5), (-10.9, 5.60, .56, .14, .30, 6, 6), (-11.9, 5.62, .50, .14, .24, 5, 5), (-12.05, 5.64, .32, .10, .14, 4, 4)]
        hull("Stock magazine", K, "teal", 60, 72)
        for y in (-10.45, -11.45): self.band(K, y, .045, "graphite", .006, False)
        q.lathe((0, -10.95, 5.312), -Z, [(0, 0), (.13, 0), (.13, .03), (.10, .05), (0, .05)], "orange", 32); q.lathe((0, -10.95, 5.262), -Z, [(0, 0), (.065, 0), (.065, .035), (0, .035)], "graphite", 24)       # the stock hose comes out here

    def arms(self):
        q = part("Arm knuckles", .010, 3)
        L = LEG
        for i, (s, y) in enumerate(CORNERS):
            n = f"arm{i}"; skin(n, "cream", [(0, 0, -1, .13, "teal")], [("y", 1.55)])
            K = [(1.15, .10, .80, .50, .44, 3.6, 3.6), (1.25, .10, .78, .45, .40, 3.6, 3.6), (1.5, .08, .70, .38, .34, 3.6, 3.6), (3.0, .00, .60, .32, .30, 3.6, 3.6), (4.2, -.14, .54, .31, .30, 3.6, 3.6), (4.95, -.28, .50, .32, .32, 3.4, 3.4)]
            # Built along Y, then turned across the ship: Y of the loft points outboard
            M = Matrix.Translation((0, y, 6.22)) @ Matrix(((0, s, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
            hull(f"Arm {i + 1}", K, n, 90, 96, M)
            x = s * L["x"]
            hullwork.saddle(q, s, y, x)
            q.lathe((x, y, 5.38), Z, [(L["r"][0] + .005, 0), (.40, 0), (.45, .05), (.45, .26), (.42, .32), (.42, .74), (.45, .80), (.45, 1.02), (.40, 1.07), (L["r"][0] + .005, 1.07)], "cream", 56, True)
            for z in (5.52, 6.30): q.lathe((x, y, z), Z, [(.452, -.05), (.470, -.045), (.470, .045), (.452, .05)], "graphite", 56, True)
            for k in range(12):
                a = k * tau / 12
                for z in (5.40, 6.445): q.cyl((x + .36 * cos(a), y + .36 * sin(a), z - .03), (x + .36 * cos(a), y + .36 * sin(a), z + .02), .022, "steel", 6)
            # Brace from under the arm to a ring on the leg tube
            a, b = V((s * 2.75, y, 5.96)), V((x - s * .37, y, 4.16)); d = (b - a).normalized()
            q.cyl(a, b, .085, "teal", 24); q.cyl(a + d * .1, a + d * .28, .105, "graphite", 24); q.cyl(b - d * .30, b - d * .1, .105, "graphite", 24)
            for r in (-1, 1): q.box(a + V((0, r * .10, .02)), (.26, .045, .24), "graphite"); q.box(b + V((s * .03, r * .10, 0)), (.24, .045, .20), "graphite")
            q.cyl(a - Y * .15, a + Y * .15, .045, "steel", 16); q.cyl(b - Y * .15, b + Y * .15, .045, "steel", 16)
            q.lathe((x, y, 4.16), Z, [(L["r"][0] - .004, -.19), (.40, -.19), (.40, .19), (L["r"][0] - .004, .19)], "teal", 56, True); q.lathe((x, y, 4.16), Z, [(.396, -.045), (.413, -.04), (.413, .04), (.396, .045)], "orange", 56, True)
        q.emit()

    # ------------------------------------------------------------ legs
    def legs(self):
        """One white sleeve, one dark rod, one foot on a ball. The collar of the brace is the only ring."""
        L = LEG; q = part("Leg sleeves", .006, 3); (r1, r2), t, top = L["r"], L["tube"], L["top"]
        for i, (s, y) in enumerate(CORNERS):
            x, z = s * L["x"], 0.0; at = lambda h: V((x, y, h)); ankle = z + L["ball"]
            q.lathe(at(t), Z, [(r2 + .012, .02), (r1 - .03, .02), (r1, .05), (r1, top - t - .10), (r1 - .06, top - t), (0, top - t)], "cream", 64)
            q.lathe(at(t), Z, [(r2 + .006, -.075), (r1 - .035, -.075), (r1 + .012, -.045), (r1 + .012, .055), (r1 - .02, .075), (r2 + .006, .075)], "graphite", 64, True)      # wiper seal at the end of the sleeve
            with on(LEGS[i]): k = part("Leg rod", .006, 3)
            k.cyl(at(ankle + .10), at(ankle + L["rod"]), r2, "rod", 48); k.lathe(at(ankle), Z, [(0, -.02), (.12, -.02), (.12, .06), (.235, .13), (.235, .27), (r2 + .004, .31), (0, .31)], "graphite", 48); k.emit()
            # The foot of the Turnstone, without its screws: dish, eight ribs, a cup, and the ball of the ankle in plain sight
            with on(LEGS[i] + " foot"): f = part("Leg foot", .008, 3)
            f.lathe(at(z), Z, [(0, 0), (.74, 0), (.80, .03), (.80, .085), (.74, .125), (.34, .20), (.24, .29), (.17, .31), (0, .31)], "graphite", 72); f.lathe(at(z), Z, [(.735, -.004), (.785, 0), (.785, .02), (.735, .02)], "rubber", 72, True)
            f.lathe(at(ankle), Z, [(0, -.10), (.15, -.10), (.19, 0), (.15, .11), (0, .11)], "steel", 48)
            for j in range(8):
                a = j * tau / 8 + tau / 16; u = V((cos(a), sin(a), 0)); f.slab([at(z) + u * g + Z * h for g, h in ((.22, .28), (.36, .195), (.70, .13), (.70, .165), (.36, .29), (.22, .325))], .022, "graphite")
            f.emit()
            # Leg lamp and the eye beside it, both on the knuckle, both looking at the load
            p0 = V((x - s * .33, y - (.28 if y > LOAD_Y else -.28), 5.24)); self.lamp_at(p0, V((0, LOAD_Y, 1.6)) - p0, .095, 150, 70, q, "leg"); q.cyl(p0 + Z * .08, p0 + Z * .22, .03, "graphite", 12)
            e = p0 + V((0, .26 if y > LOAD_Y else -.26, 0)); self.eye(e, V((0, LOAD_Y, 3.0)) - e, q); q.cyl(e, e + Z * .20, .022, "graphite", 12)
            # Side jets sit on top of the leg and only blow outward or up
            c = at(top); q.lathe(c - Z * .01, Z, [(0, 0), (.17, 0), (.17, .14), (.12, .20), (0, .20)], "graphite", 32)
            for d in (V((s, 0, .1)), V((0, 1 if y > LOAD_Y else -1, .1))): q.lathe(c + Z * .09 + d * .14, d, [(.03, 0), (.045, 0), (.065, .10), (.055, .10), (.03, .02)], "bell", 20, True)
        q.emit()

    # ------------------------------------------------------------ engines
    def engine_frame(self, i):
        s, y = CORNERS[i]; return Matrix.Translation((s * ENGINE["x"], y, ENGINE["z"])) @ Matrix.Rotation(radians(-s * ENGINE["cant"]), 4, "Y")

    def engines(self):
        E = ENGINE; r = E["r"]; skin("nacelle", "cream", [(0, 0, -1, .27, "teal")], [("y", .62), ("y", -.52)])
        K = [(1.70, 0, .50, .46, .46, 2.1, 2.1), (1.69, 0, .53, .50, .50, 2.1, 2.1), (1.45, 0, .635, .62, .61, 2.2, 2.3), (.70, 0, .72, .72, .70, 2.4, 2.5), (-.40, 0, .72, .72, .70, 2.4, 2.5), (-1.02, 0, .64, .63, .62, 2.2, 2.2), (-1.24, 0, .58, .57, .57, 2, 2)]
        for i, (s, y) in enumerate(CORNERS):
            M = self.engine_frame(i); RIDE[0] = f"Engine {i + 1}"; k = part("Engine", .005, 2); o = hull("Nacelle", K, "nacelle", 120, 112, keep=False)
            cuts = [solid("cut", *lathe_mesh((0, 1.18, 0), Y, [(0, 0), (.44, 0), (.44, .56), (0, .56)], 64), "throat", None, False)]
            for a in range(10):                                                                     # ten real slots, each leads into the hollow behind the skin
                t = a * tau / 10 + tau / 20; R = Matrix.Rotation(t, 4, "Y"); cuts.append(prism(rounded([(-.085, -.98), (.085, -.98), (.085, -.66), (-.085, -.66)], .06), "z", .50, .90, "throat", "cut", R))
            carve(o, cuts); o.matrix_world = M
            with on(f"Fan {i + 1}"): fan = part("Engine fan", .004, 2)
            fan.lathe((0, 1.19, 0), Y, [(0, 0), (.13, .02), (.12, .10), (.05, .24), (0, .27)], "orange", 32)
            for a in range(15):
                t = a * tau / 15; d, w = V((cos(t), 0, sin(t))), V((-sin(t), 0, cos(t))); fan.loft([[d * h + w * b + Y * (1.22 + c) for b, c in ((-.045, .0), (.045, .085), (.045, .095), (-.045, .012))] for h in (.11, .435)], "steel")
            B = Matrix.Translation((0, -1.20, 0)); fan.emit(M)
            k.lathe((0, -1.05, 0), -Y, [(0, 0), (.50, 0), (.52, .05), (.52, .20), (.46, .24), (0, .24)], "graphite", 48)
            RIDE[0] = f"Bell {i + 1}"; b = part("Bell", .003, 2)
            b.lathe((0, 0, 0), -Y, [(.30, 0), (.40, .02), (.47, .20), (.545, .46), (.60, .75), (.585, .75), (.525, .46), (.45, .22), (.33, .07), (0, .06)], "bell", 64)
            for h, rr in ((.22, .478), (.46, .547), (.70, .593)): b.lathe((0, 0, 0), -Y, [(rr - .012, h - .022), (rr + .018, h - .022), (rr + .018, h + .022), (rr - .008, h + .022)], "graphite", 64, True)
            b.lathe((0, 0, 0), -Y, [(0, .062), (.30, .062), (.10, .12), (0, .13)], "throat", 32)
            b.emit(M @ B); k.emit(M); RIDE[0] = ""
            # The turning mount: a stub out of the leg knuckle that rises ten degrees, so the bell leans away from the load
            q = part("Mount", .006, 2); ax = V((s * cos(radians(E["cant"])), 0, sin(radians(E["cant"])))); c = V((s * E["x"], y, E["z"]))
            q.cyl(c - ax * 1.40, c - ax * .60, .204, "graphite", 40); q.lathe(c - ax * .98, ax, [(.20, 0), (.40, 0), (.43, .03), (.43, .15), (.40, .18), (.20, .18)], "orange", 56, True)
            q.lathe(c - ax * .79, ax, [(.20, 0), (.46, 0), (.48, .02), (.48, .10), (.30, .22), (.20, .22)], "graphite", 56, True)
            for a in range(12): t = a * tau / 12; u, w = frame(ax); q.cyl(c - ax * .99 + (u * cos(t) + w * sin(t)) * .35, c - ax * .965 + (u * cos(t) + w * sin(t)) * .35, .02, "steel", 6)
            # The drum that turns the engine lies along the mount
            q.cyl(c - ax * 1.02 - Z * .33 + Y * .0, c - ax * .74 - Z * .36, .07, "teal", 20); q.emit()

    # ------------------------------------------------------------ cab
    def shell(self, d0, d1, mat):
        """A skin of the cab between two offsets, open at the back."""
        o = hull("Cab", grow(CABK, d0), mat, 170, 150, keep=False); return carve(o, [hull("cut", grow(CABK, d1), "lining", 170, 150, keep=False)] if d1 is not None else [])

    def aft_cut(self, d=0.0):
        """Everything behind the sloping rear wall, moved forward by d."""
        t, l = AFT_TOP, AFT_LOW; k = 1.0; dy, dz = l[0] - t[0], l[1] - t[1]
        a, b = (t[0] - dy * k + d, t[1] - dz * k), (l[0] + dy * k + d, l[1] + dz * k); return [(a[0], a[1]), (b[0], b[1]), (1.0, b[1]), (1.0, a[1])]

    def window(self, k, g=0.0, mat="inner frame"):
        """Cutter of the front panes (0) or the side panes (1), g metres larger all round."""
        p, r = ((FRONT, .24), (SIDE, .16))[k]; return prism(rounded(swell(p, g), r + g), "x", -2.4, 2.4, mat)

    def aft_pane(self, g, d0, d1, mat="inner frame"):
        """The big rear pane, as a slab on the slope from d0 to d1 (ahead is positive)."""
        t, l = V((0, *AFT_TOP)), V((0, *AFT_LOW)); v = (t - l).normalized(); n = V((0, v.z, -v.y)); o = l + v * 1.66                      # n points ahead
        w, h = 1.42 + g, 1.33 + g; pts = rounded([(-w, -h), (w, -h), (w, h), (-w, h)], .34 + g)
        R = Matrix((V((-1, 0, 0)), v, n)).transposed().to_4x4(); R.translation = o
        return prism(pts, "z", d0, d1, mat, "cut", R)

    def cab(self):
        skin("cabskin", "cream", [(0, .035, -1, -2.40, "teal")], [("y", 10.35), ("y", 8.62), ("y", 7.62)])
        D = CAB["door"]; dr = lambda g: rounded([(D[0] - D[1] / 2 - g, D[2] - g), (D[0] + D[1] / 2 + g, D[2] - g), (D[0] + D[1] / 2 + g, D[3] + g), (D[0] - D[1] / 2 - g, D[3] + g)], .17 + g)
        o = hull("Cab", CABK, "cabskin", 170, 150, keep=False)
        # Form one pressure shell before cutting the two rooms. Both cuts stop
        # at the interdeck web. Only the ladder opening goes through it.
        carve(o, prism(self.aft_cut(), "x", -3, 3, "graphite"))
        carve(o, self.backbone, "UNION")
        core = hull("cut", grow(CABK, -WALL), "lining", 170, 150, keep=False)
        carve(core, [prism(self.aft_cut(WALL), "x", -3, 3, "lining"),
                     prism([(5.34, CAB["ceil"] + .018), (13, CAB["ceil"] + .018), (13, 7), (5.34, 7)], "x", -3, 3, "lining")])
        nest = hull("cut", NEST, "bunk lining", 160, 240, keep=False)
        x0, x1, y0, y1 = BUNK["hatch"]
        hatch = prism(rounded([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], .05), "z", 4.5, 5.3, "lining")
        carve(o, [core, nest, hatch, self.aft_pane(0, -.5, .6), self.window(0), self.window(1), prism(dr(0), "x", 1.0, 2.6, "inner frame")])
        self.body = o
        # The leaf shuts against a stop, so no daylight shows round it
        f = carve(hull("Door stop", grow(CABK, -.0735), "inner frame", 170, 150, keep=False), hull("cut", grow(CABK, -.106), "inner frame", 170, 150, keep=False)); f = carve(f, [prism(dr(.006), "x", 1.0, 2.6, "inner frame")], "INTERSECT"); carve(f, [prism(dr(-.032), "x", 1.0, 2.6, "inner frame")])
        # Only the exposed lip wears hull paint. The boolean cutters give
        # the deep returns and inside face their own dry cabin finish.
        for k in (0, 1):
            c = self.window(k, .065); f = carve(hull("Window frame", grow(CABK, .014), "graphite", 170, 150, keep=False), hull("cut", grow(CABK, -WALL - .012), "inner frame", 170, 150, keep=False)); f = carve(f, [c], "INTERSECT"); carve(f, [self.window(k), prism(self.aft_cut(.02), "x", -3, 3, "inner frame")])
            hullwork.doubler(CABK, (170, 150), lambda g, m: self.window(k, g, m),
                              .055, .122, -.006, .009, "cream")
        jamb = lambda g, m: prism(dr(g), "x", 1.0, 2.6, m)
        hullwork.doubler(CABK, (170, 150), jamb, .036, .094, -.006, .008, "cream")
        hullwork.doubler(CABK, (170, 150), jamb, .002, .043, -.009, .015, "graphite")
        self.aft_ring()
        # Glass
        for k in (0, 1):
            c = self.window(k, .02, "graphite"); g = carve(hull("Pane", grow(CABK, -.040), "pane", 170, 150, keep=False), hull("cut", grow(CABK, -.052), "pane", 170, 150, keep=False)); carve(g, [c], "INTERSECT")
        g = self.aft_pane(.02, .035, .047, "pane"); g.name = "Rear pane"; finish(g)
        # Bars of the front pane, cut from the same skin so they follow it
        bars = [prism([(x - .032, 2.2), (x + .032, 2.2), (x + .032, 4.8), (x - .032, 4.8)], "y", 11.0, 13.5, "inner frame") for x in (-.64, .64)]
        for b in bars: f = carve(hull("Window bar", grow(CABK, .010), "graphite", 170, 150, keep=False), hull("cut", grow(CABK, -WALL - .004), "inner frame", 170, 150, keep=False)); f = carve(f, [b], "INTERSECT"); f = carve(f, [self.window(0, .03)], "INTERSECT"); carve(f, [prism([(11.42 - (4.6 - z) * .3036 + 0, z) for z in (2.36, 4.6)] + [(8, 4.6), (8, 2.36)], "x", -3, 3, "inner frame")])
        # Door: its own piece of the same skin, out and forward when it opens
        RIDE[0] = "Door"; f = carve(hull("Door", grow(CABK, .006), "cabskin", 170, 150, keep=False), hull("cut", grow(CABK, -.07), "lining", 170, 150, keep=False)); f = carve(f, [prism(dr(-.012), "x", 1.0, 2.6, "teal")], "INTERSECT")
        def light(g, mat):
            outline = [(9.52 - g, 3.62 - g), (9.88 + g, 3.62 - g), (9.88 + g, 4.10 + g), (9.52 - g, 4.10 + g)]
            return prism(rounded(outline, .12 + g), "x", 1.0, 2.6, mat)
        carve(f, light(0, "graphite"))
        hullwork.doubler(CABK, (170, 150), light, .026, .060, .001, .014, "cream")
        hullwork.doubler(CABK, (170, 150), light, .002, .032, -.002, .020, "graphite")
        gl = carve(hull("Door pane", grow(CABK, -.03), "pane", 170, 150, keep=False), hull("cut", grow(CABK, -.04), "pane", 170, 150, keep=False)); carve(gl, [prism(rounded([(9.50, 3.60), (9.90, 3.60), (9.90, 4.12), (9.50, 4.12)], .13), "x", 1.0, 2.6, "pane")], "INTERSECT")
        xs = self.side(D[0], 3.3) ; h = part("Door handle", .004, 2); h.tube([(xs + .0, 9.36, 3.25), (xs + .045, 9.36, 3.25), (xs + .045, 9.36, 3.62), (xs, 9.36, 3.62)], .016, "orange", 10, 4); h.emit()
        RIDE[0] = ""; q = part("Cab fittings", .005, 2)
        for s in (-1, 1): q.tube([(self.side(z=2.7 + 1.5 * t, y=9.70 + s * .60) + o_, 9.70 + s * .60, 2.7 + 1.5 * t) for t, o_ in ((0, -.02), (0.02, .07), (.5, .07), (.98, .07), (1, -.02))], .017, "orange", 10, 5)
        xr = self.side(9.7, 4.66); q.box((xr + .05, 9.70, 4.68), (.16, 1.15, .03), "graphite", Matrix.Rotation(radians(12), 3, "Y"))
        self.lamp_at((xr + .07, 9.70, 4.62), (.35, 0, -1), .05, 25, 110, q, "door")
        # Power port for the home's cable, right beside the steps. Orange ring, small cover
        x = self.side(8.86, 2.95); q.lathe((x - .02, 8.86, 2.95), X, [(0, 0), (.15, 0), (.15, .035), (.125, .05), (0, .05)], "orange", 36); q.lathe((x + .03, 8.86, 2.95), X, [(0, 0), (.10, 0), (.10, .03), (0, .035)], "graphite", 32)
        # Head lamps under the chin, wipers, sensor
        for s in (-1, 1):
            h = self.hit((s * .74, 12.05, 0), (0, 0, 1)); self.lamp_at(h + V((0, .10, -.15)), (s * .06, 1, -.20), .11, 260, 50, q, "head"); q.box(h + V((0, .02, -.06)), (.07, .10, .20), "graphite")
        h = self.hit((0, 11.6, 0), (0, 0, 1)); q.cyl(h + Z * .03, h - Z * .06, .12, "graphite", 28); q.lathe(h - Z * .06, -Z, [(.115, 0), (.11, .06), (.06, .11), (0, .12)], "eye", 28)
        # Rear work lamps on the frame of the big pane
        for s in (-1, 1): h = self.hit((s * 1.15, 6.35, 0), (0, 0, 1)); q.box(h - Z * .06, (.07, .10, .18), "graphite"); self.lamp_at(h + V((0, -.08, -.15)), (-s * .10, -1, -.45), .085, 170, 70, q, "rear")
        for s in (-1, 1): h = self.hit((s * 3, 10.55, 3.05), (-s, 0, 0)); self.lamp_at(h + X * s * .035, (s, 0, 0), .035, 0, 0, q, "nav", "green" if s > 0 else "red")
        q.emit()

    def aft_ring(self):
        """Frame of the rear pane: a flat ring that shuts the cut end of the cab, with two slim bars."""
        t, l = V((0, *AFT_TOP)), V((0, *AFT_LOW)); v = (t - l).normalized(); n = V((0, v.z, -v.y))
        big = carve(hull("Rear frame", grow(CABK, .016), "graphite", 170, 150, keep=False), [prism(self.aft_cut(-.035), "x", -3, 3, "graphite")])
        near = prism(self.aft_cut(.10), "x", -3, 3, "inner frame"); carve(big, [near], "INTERSECT"); carve(big, [self.aft_pane(0, -.6, .6)])
        if forge.SLACK[0] < .01:
            rim = self.aft_pane(.055, -.053, -.029, "cream")
            rim.name = "Doubler"
            carve(rim, self.aft_pane(.008, -.060, -.020, "cream"))
        o = l + v * 1.66; b = part("Rear bars", .006, 2)
        for x in (-.50, .50): b.beam(o + V((x, 0, 0)) - v * 1.35 + n * .03, o + V((x, 0, 0)) + v * 1.35 + n * .03, .05, .09, "graphite", n)
        b.emit()

    def hit(self, p, d):
        """Where a ray meets the skin of the cab."""
        ok, at, n, _ = self.body.ray_cast(V(p), V(d)); assert ok, (p, d)
        return at

    def side(self, y, z, K=CABK):
        """Half width of the cab at a place."""
        R = spline(K, 600); i = int(np.argmin(abs(R[:, 0] - y))); zc, w, up, dn, nu, nd = R[i, 1:]; h = z - zc; e, k = (up, nu) if h > 0 else (dn, nd)
        return w * max(0, 1 - min(1, abs(h) / e) ** k) ** (1 / k)

    def steps(self):
        """A gangway on a hinge at the sill. Drawn level. Its treads and posts turn against it, so it is a gentle stair when she
        kneels and a steep one when she stands. For flight it stands up against the door, with the treads flat in its plane."""
        q = part("Sill", .004, 2); G = STAIR; y0 = CAB["door"][0]; hw, x0, z0 = G["half"], G["x"], G["z"]; xb = self.side(y0, z0) - .06
        q.box(((xb + x0 - .050) / 2, y0, z0 + .012), (x0 - .050 - xb, .84, .035), "tread"); q.box((x0 - .055, y0, z0 + .014), (.014, .84, .040), "orange")
        for r in (-1, 1): q.beam((xb, y0 + r * .36, z0 - .12), (x0 - .04, y0 + r * .36, z0 - .025), .035, .07, "graphite")
        q.cyl((x0, y0 - hw - .07, z0), (x0, y0 + hw + .07, z0), .020, "steel", 20)
        for r in (-1, 1): q.box((x0 - .03, y0 + r * (hw + .06), z0), (.09, .03, .07), "graphite")
        xs = self.side(y0, 4.63)
        for r in (-1, 1): q.box(((xs + 1.955) / 2 - .01, y0 + r * (hw + .012), 4.635), (1.955 - xs + .02, .045, .07), "graphite")          # it rests on these two for flight
        q.emit()
        o = V((x0, y0, z0)); L = G["long"]; w2 = hw - .037; drop = Z * -G["under"]
        with on("Gangway"):
            g = part("Gangway", .004, 2)
            # Both stringers hinge on one sleeve around the fixed sill pin.
            hinge = part("Gangway hinge", 0)
            end = hw + .016
            hinge.lathe(o, Y, [(.0215, -end), (.028, -end), (.028, end), (.0215, end)], "graphite", 24, True)
            hinge.emit()
            for r in (-1, 1):
                # The post pins run between the lips of a guide on the outside face.
                for start, finish in zip(G["folded"], G["posts"]):
                    track = o + X * ((start + finish) / 2) + Y * r * (hw + .017)
                    for sign in (-1, 1):
                        g.box(track + Z * sign * .016, (finish - start + .039, .009, .011), "rail")
                g.beam(o + X * .022 + Y * r * hw, o + X * L + Y * r * hw, .03, .09, "graphite"); [g.box(o + X * l + Y * r * (hw - .010) - Z * .10, (.034, .026, .20), "graphite") for l in (1.298, L - .10)]          # these carry the second length
            g.emit()
        with on("Gangway end"):
            g = part("Gangway end", .004, 2)
            for r in (-1, 1): g.beam(o + X * (L - G["second"]) + Y * r * w2 + drop, o + X * L + Y * r * w2 + drop, .03, .09, "graphite"); e = o + X * L + Y * r * w2 + drop; g.cyl(e - Y * .022, e + Y * .022, .055, "rubber", 24)
            g.cyl(o + X * (L - .03) - Y * w2 + drop, o + X * (L - .03) + Y * w2 + drop, .012, "graphite", 12); g.emit()
        def step(name, l, w, down):
            with on(name): t = part("Tread", .004, 2)
            c = o + X * l + Z * down; t.box(c, (.20, 2 * w - .024, .026), "tread"); t.box(c + X * .105, (.014, 2 * w - .024, .030), "orange"); t.emit()
        for n, l in enumerate(G["treads"]): step(f"Tread {n + 1}", l, hw, 0)
        for n, l in enumerate(G["treads2"]): step(f"End tread {n + 1}", l, w2, G["hang"])
        # Independent handrails telescope as the three feet on each stringer draw together.
        for r, offset, suffix in RAILS:
            side = Y * r
            for n, l in enumerate(G["posts"]):
                with on(f"Post {n + 1 + offset}"): p = part("Post", 0, 1)
                c = o + X * l + side * (hw + .036); top = c + Z * G["rail"]
                p.cyl(c, top, .012, "graphite", 16)
                p.cyl(c - side * .022, c + side * .016, .010, "steel", 12)
                p.cyl(top - side * .015, top + side * (.025 if n == 2 else .019), .009, "steel", 12)
                p.emit()
            h = o + side * (hw + .072) + Z * G["rail"]
            with on("Handrail" + suffix): p = part("Handrail", 0, 1)
            a, b = G["rail1"]
            p.lathe(h, X, [(.0135, a), (.018, a), (.018, b - .025), (.020, b - .022), (.020, b), (.0135, b)], "orange", 20, True)
            p.emit()
            with on("Handrail end" + suffix): p = part("Handrail", 0, 1)
            a, b = G["rail2"]
            p.cyl(h + X * a, h + X * b, .0115, "orange", 16)
            p.emit()

    # ------------------------------------------------------------ lifting gear
    def hang(self):
        """Places of the moving parts of the hoist."""
        c = V((0, LOAD_Y, 0)); return c, c + V((0, 0, HOIST["head_z"]))

    def roof(self):
        """Matrix of the plane on which the lifting frame stands: the top of the load."""
        return Matrix.Translation((0, LOAD_Y, HOIST["roof"]))

    def trolley(self):
        """Runs on the rails under the spine. Graphite, because it only carries. What moves the load is orange and hangs below it."""
        H = HOIST; c, h = self.hang(); jy = H["jaw_y"]
        with on("Trolley"): t = part("Trolley", .007, 3)
        with on("Cross slide"): q = part("Cross slide", .007, 3); v = part("Sheaves", .004, 2)
        with on("Trolley"): w = part("Winches", .004, 2); wheels = part("Rollers", 0)
        for s in (-1, 1):
            q.box((c.x + s * .74, c.y, 5.295), (.16, 2 * jy + .22, .15), "graphite"); t.box((s * .865, c.y, 5.455), (.05, 4.06, .062), "graphite")          # what slides across hangs below what rolls along
            for e in (-1, 1):
                y = c.y + e * 1.95
                # The saddle carries both stub axles. Wheels run on the lower flange of the spine rail.
                t.box((s * .98, y, 5.445), (.13, .46, .10), "graphite")
                t.box((s * .98, y, 5.40), (.34, .47, .05), "graphite")
                for d in (-.18, .18):
                    axle = V((s * 1.012, y + d, 5.580))
                    t.box((s * 1.115, y + d, 5.513), (.026, .10, .198), "graphite")
                    wheels.cyl(axle, axle + X * s * .124, .014, "graphite", 20)
                    wheels.lathe(axle, X * s, [(.015, .008), (.040, .008), (.044, .012), (.044, .064), (.026, .077), (.015, .077)], "steel", 24, True)
        for e in (-1, 1):
            y = c.y + e * H["fall_y"]
            t.box((c.x, y - e * .119, 5.40), (2.27, .020, .046), "rail")
            q.box((c.x, y, 5.40), (3.30, .22, .16), "graphite")
            for s in (-1, 1):
                p = V((c.x + s * H["fall_x"], y, H["fall_z"]))
                for d in (-.055, .055): q.box(p + V((0, d * 1.7, .03)), (.24, .018, .34), "graphite")
                for d in (-.045, .045): v.lathe(p + V((0, d, 0)), Y, [(.03, -.022), (.115, -.022), (.115, -.016), (.095, 0), (.115, .016), (.115, .022), (.03, .022)], "steel", 32, True)
                v.cyl(p - Y * .12, p + Y * .12, .028, "steel", 16)
        for e in (-1, 1):
            for k in (-1, 1): t.box((c.x, c.y + e * 1.02 + k * .60, 5.468), (1.77, .08, .088), "graphite")
        # Two double winches between the walls of the spine. One drum for each pair of lines, so the four corners can be driven apart
        for e in (-1, 1):
            for s in (-1, 1):
                y, x = c.y + e * 1.02, c.x + s * .34; w.lathe((x, y - .55, 5.80), Y, [(0, 0), (.24, 0), (.24, .03), (.17, .035), (.17, 1.065), (.24, 1.07), (.24, 1.10), (0, 1.10)], "graphite", 40)
                for k in range(20): w.lathe((x, y - .48 + k * .049, 5.80), Y, [(.168, -.024), (.190, -.014), (.190, .014), (.168, .024)], "cable", 32, True)
                w.cyl((x, y + e * .60, 5.80), (x, y + e * .88, 5.80), .12, "teal", 28); w.box((x, y - .60, 5.68), (.10, .05, .34), "graphite"); w.box((x, y + .60, 5.68), (.10, .05, .34), "graphite"); w.cyl((x, y - .64, 5.80), (x, y + .64, 5.80), .035, "steel", 20)
        # Four jaws, one over each end of the frame's long beams. Each swings out to its own side, so they never cross
        B, i = FRAME["beam"], 0
        for e in (-1, 1):
            for s in (-1, 1):
                i += 1
                with on(f"Jaw {i}"): jaws = part("Travel jaw", .006, 2)
                p = V((c.x + s * (B + .20), c.y + e * jy, 5.29)); R = Matrix.Translation(p); f = lambda a, z, y: R @ V((s * a, y, z))
                prof = [(-.05, .07), (.05, .07), (.05, -.97), (-.17, -.97), (-.17, -.885), (-.04, -.87)]
                jaws.loft([[f(a, z, -.075) for a, z in prof], [f(a, z, .075) for a, z in prof]], "graphite"); jaws.cyl(R @ V((0, -.13, 0)), R @ V((0, .13, 0)), .035, "steel", 16); jaws.emit()
        for r in (t, q, w, v, wheels): r.emit()

    def head(self):
        """Hoist block with its four fans, turning ring, and the frame that takes hold of a room."""
        H, F = HOIST, FRAME; c, h = self.hang()
        with on("Hoist block"): q = part("Hoist block", .008, 3)
        X0, Y0 = H["head_x"], H["head_y"]
        out = [(-X0 - .12, -Y0 + .15), (-X0 + .2, -Y0 - .15), (X0 - .2, -Y0 - .15), (X0 + .12, -Y0 + .15), (X0 + .12, Y0 - .15), (X0 - .2, Y0 + .15), (-X0 + .2, Y0 + .15), (-X0 - .12, Y0 - .15)]
        q.prism([(h.x + a, h.y + b) for a, b in out], "z", h.z - .13, h.z + .02, "orange")
        q.prism([(h.x + a * .62, h.y + b * .62) for a, b in out], "z", h.z + .015, h.z + .10, "graphite")
        for sx in (-1, 1):
            for sy in (-1, 1):
                p = h + V((sx * X0, sy * Y0, .06)); q.box(p + V((0, 0, -.02)), (.12, .22, .16), "graphite"); q.lathe(p, X * sx, [(.02, -.10), (.10, -.10), (.10, .10), (.02, .10)], "steel", 28, True)
                t = V((c.x + sx * H["fall_x"], c.y + sy * H["fall_y"], H["fall_z"])); g = h + V((-sx * X0, sy * Y0, .06))
                self.lines += [(t + V((0, .045, -.05)), p + V((0, 0, .06))), (t + V((0, -.045, -.05)), g + V((0, 0, .06)))]
                # A small ducted fan at each corner, turned 45 degrees: together they push any way and turn both ways
                f = h + V((sx * .78, sy * 1.30, -.02)); d = V((sx, sy, 0)).normalized(); q.box(h + V((sx * .76, sy * 1.10, -.03)), (.06, .46, .06), "graphite")
                q.lathe(f - d * .09, d, [(.215, 0), (.235, .0), (.25, .03), (.25, .15), (.235, .18), (.215, .18)], "graphite", 40, True); q.lathe(f - d * .05, d, [(0, 0), (.06, .02), (.06, .10), (0, .12)], "steel", 20)
                for a in range(5): t_ = a * tau / 5; u, v = frame(d); e = u * cos(t_) + v * sin(t_); k = d.cross(e); q.loft([[f + e * r + k * b + d * s_ for b, s_ in ((-.035, -.02), (.035, .02), (.035, .028), (-.035, -.012))] for r in (.05, .212)], "steel")
        q.lathe((h.x, h.y, h.z - .27), Z, [(.30, 0), (.52, 0), (.52, .05), (.56, .05), (.56, .09), (.50, .09), (.50, .146), (.30, .146)], "steel", 72, True)
        q.emit(); self.lifting_frame()

    def lifting_frame(self):
        """In rest it is set for a room of 3 by 6 m. The ends slide out of the long beams, the cross beams out of the ends. For a room
        of 3 by 3 m the four corners run inward along the long beams on their carriages."""
        F, M = FRAME, self.roof(); hw, hl, s0, b = F["wide"][0], F["half"], F["stand"], F["beam"]; self.pins = []
        with on("Lifting frame"): q = part("Lifting frame", .007, 3)
        q.box((0, 0, s0 + .19), (1.52, 1.5, .26), "teal"); q.lathe((0, 0, s0 + .30), Z, [(.0, 0), (.50, 0), (.50, .03), (.0, .03)], "graphite", 60)
        for s in (-1, 1):
            q.box((s * b, 0, s0 + .15), (.20, 2 * hl - .30, .28), "teal")
            for e in (-1, 1): q.box((s * b, e * (hl - .16), s0 + .15), (.25, .10, .33), "graphite")
        for y in (-.4, .4): q.box((0, y, s0 + .33), (1.1, .05, .02), "graphite")
        q.emit(M)
        for e, n in ((-1, "aft"), (1, "fore")):
            with on("Frame end " + n): q = part("Frame end", .007, 3)
            q.box((0, e * hl, s0 + .15), (2.80, .24, .26), "teal")
            for s in (-1, 1): q.box((s * b, e * (hl - .95), s0 + .15), (.14, 1.90, .20), "chrome")
            q.emit(M)
        for i, (s, e) in enumerate(PLACES):
            with on(f"Frame beam {i + 1}"): q = part("Frame beam", .005, 2)
            q.box((s * (hw - 1.04), e * hl, s0 + .15), (1.90, .17, .18), "chrome"); q.emit(M)
            with on(f"Carriage {i + 1}"): q = part("Carriage", .005, 2)
            q.box((s * 1.02, e * hl, s0 + .15), (1.0, .20, .22), "teal"); q.emit(M)
            self.corner(i, s, e, hw, hl, s0, M)

    def corner(self, i, s, e, hw, hl, s0, M):
        """Corner leg: pin, lamp, eye and the guides that find the corner of the roof."""
        with on(f"Corner {i + 1}"): q = part("Corner", .007, 3)
        with on(f"Pin {i + 1}"): k = part("Pin", .003, 2)
        x, y = s * hw, e * hl; q.box((x, y, s0 + .15), (.26, .26, .34), "graphite")
        q.lathe((x, y, 0), Z, [(0, .012), (.115, .012), (.125, .03), (.125, .07), (.085, .11), (.085, s0 + .02), (0, s0 + .02)], "orange", 32); k.lathe((x, y, 0), -Z, [(0, .10), (.022, .095), (.038, .055), (.030, .02), (.030, -.02), (0, -.02)], "steel", 20); k.emit(M)
        self.pins.append(M @ V((x, y, 0)))
        p = V((x - s * .17, y - e * .16, s0 + .02)); q.box(p + Z * .03, (.12, .12, .08), "graphite"); c = V((x + s * .175, y + e * .175, s0 - .14)); q.beam(c + Z * .04, V((x + s * .11, y + e * .11, s0 + .03)), .05, .05, "graphite")
        with on(f"Corner {i + 1}"): self.lamp_at(p, V((s * .25, e * .22, -1)), .045, 14, 95, q, "frame", world=M); self.eye(c, V((s * .7, e * .7, -1)), q, .03, M)          # the corner camera looks along either side
        z0, G = FRAME["slide"], FRAME["guide"]
        for n in (0, 1):
            # A blade in a sleeve. Down it reaches over the gutter and shows the frame the edge of the roof. Up it is clear of any roof beside it
            d, u = (X * s, Y) if n == 0 else (Y * e, X); o = V((x, y, 0))
            q.beam(o + d * .10 + Z * (s0 + .15), o + d * (G - .025) + Z * (s0 + .15), .10, .10, "graphite")
            for t in (-1, 1): q.box(o + d * G + u * t * .092 + Z * (s0 + .15), (.075, .022, .26) if n == 0 else (.022, .075, .26), "graphite")
            q.box(o + d * (G - .0215) + Z * (s0 + .15), (.022, .20, .26) if n == 0 else (.20, .022, .26), "graphite"); q.box(o + d * (G + .0235) + Z * (s0 + .15), (.022, .20, .07) if n == 0 else (.20, .022, .07), "graphite")
            with on(f"Guide {2 * i + n + 1}"): g = part("Guide", .003, 2)
            pt = lambda a, z, t: o + d * (G + a) + Z * (z + z0) + u * t; b = -FRAME["reach"]
            for pr, m in (([(-.011, .86), (-.011, b + .30), (.013, b + .30), (.013, .86)], "graphite"), ([(-.011, b + .30), (-.011, b + .22), (.075, b), (.099, b + .008), (.013, b + .225), (.013, b + .30)], "orange")): g.loft([[pt(a, z, t) for a, z in pr] for t in (-.075, .075)], m)
            g.beam(pt(.004, .80, 0), pt(.004, .80, 0) + Z * .10, .17, .045, "graphite", d); g.emit(M)
        q.emit(M)

    # ------------------------------------------------------------ lamps, eyes, floods
    def lamp_at(self, p, d, r, kw, cone, q, kind, mat=None, world=None):
        circuit = CIRCUIT.get(kind, mat); lens(q, p, d, r, mat or "lamp " + circuit); P, D = V(p), V(d).normalized()
        if world is not None: P, D = world @ P, (world.to_3x3() @ D).normalized()
        if kw: self.lamps.append(dict(name=kind, circuit=circuit, at=P + D * r * .4, d=D, r=r, power=kw, cone=cone, body=RIDE[0]))

    def eye(self, p, d, q, r=.05, world=None):
        p, d = V(p), V(d).normalized(); q.lathe(p - d * r * 1.6, d, [(0, 0), (r * 1.1, 0), (r * 1.1, r * 1.8), (r * .85, r * 2.0), (r * .8, r * 1.7), (0, r * 1.7)], "graphite", 20); q.lathe(p - d * r * .02, d, [(0, 0), (r * .78, 0), (0, r * .3)], "eye", 20)
        self.eyes.append(dict(at=world @ p if world is not None else p, d=d, body=RIDE[0]))

    def small(self):
        """Four floods on the belly of the spine that light the load and the ground beside it."""
        q = part("Floods", .004, 2)
        for y, t in ((3.25, -.35), (-7.45, .35)):
            for s in (-1, 1): z = 5.49 if y > 0 else 5.50; q.box((s * .62, y, z + .11), (.16, .16, .28), "graphite"); self.lamp_at((s * .62, y, z - .10), (s * .22, t, -1), .12, 200, 95, q, "flood")
        q.emit()


def lathe_mesh(o, axis, prof, seg):
    o, a = V(o), V(axis).normalized(); u, w = frame(a); n = len(prof); P, ix = [], []
    for r, h in prof:
        if r < 1e-6: ix.append([len(P)] * seg); P.append(tuple(o + a * h))
        else: ix.append(list(range(len(P), len(P) + seg))); P += [tuple(o + a * h + (u * cos(t * tau / seg) + w * sin(t * tau / seg)) * r) for t in range(seg)]
    F = []
    for i in range(n - 1):
        for t in range(seg):
            q = [ix[i][t], ix[i][(t + 1) % seg], ix[i + 1][(t + 1) % seg], ix[i + 1][t]]; q = [x for k, x in enumerate(q) if x != q[k - 1]]
            if len(q) > 2: F.append(tuple(q))
    return P, F
