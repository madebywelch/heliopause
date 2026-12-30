"""Turnstone from the outside: skins, legs, engines, tower, pipe, tanks. Drawn in the working pose, posed by pose.py."""
import facts as F
from shell import *
import screens
import hullwork as W
import solids as S

LAMPS = []


CIRCUIT = dict(Brow="head", Nose="head", Tower="tower", Tank="site", Locker="site", Door="site")


def lamp(p, at, d, r=.09, name="lamp", power=120, size=70, col=(1, .84, .62)):
    """Housing, lens and the light it gives. d is the direction it shines. The lens is painted with its circuit, so the game can switch it."""
    mat = "lamp " + CIRCUIT.get(name.split()[0], "site")
    d = V(d).normalized(); p.lathe(V(at) - d * .10, d, [(.02, 0), (r * .9, .01), (r * 1.25, .05), (r * 1.25, .115), (r * 1.05, .125), (r * 1.05, .10), (.004, .10)], "dark2", 24); p.lathe(V(at) + d * .002, d, [(r * 1.04, 0), (r * .7, .012), (.002, .018)], mat, 24)
    LAMPS.append(dict(name=name, body=p.ride, at=V(at) + d * .05, d=d, power=power, size=size, r=r, col=col))


# ------------------------------------------------------------------------------------------------ skins
hull, house = Loft(F.HULL, 340, 300), Loft(F.HOUSE, 300, 280)
# The lower liner runs up to the deck, closer to the skin at the shoulder.
lower_room = Loft([(y, zc, w, up + .12, *q) for y, zc, w, up, *q in F.HULL], 340, 300)
can = lambda X, Y, Z: lo(Y - 9.0 - .30 * (Z - 3.1), Z - 2.86, 4.60 - Z)
o = F.OUTER
door = lambda X, Y, Z, g=0.0: where(X > 1, rect(Y, Z, o["y"], o["z"], o["hy"] + g, o["hz"] + g, .16))
ports = lambda X, Y, Z: where(X < 0, circ(Y, Z, 4.98, 2.42, .26))
belly = lambda X, Y, Z: where(Z < 1.5, rect(X, Y, 0, F.YW, F.POOL["half"], F.POOL["half"], .06))
hatch = lambda X, Y, Z: where(Z > 2.7, rect(X, Y, 0, sum(F.HATCH["y"]) / 2, F.HATCH["x"], (F.HATCH["y"][1] - F.HATCH["y"][0]) / 2, .10))
q_ = F.LOCKER
locker = lambda X, Y, Z, g=0.0: lo(rect(Y, Z, q_["y"], q_["z"], q_["hy"] + g, q_["hz"] + g, .10), np.abs(X) - 1.6)
OPEN = (door, ports, belly, hatch, locker)
chin = lambda X, Y, Z, g=0.0: where(Y > 10.7, rect(X, Z, 0, 2.655, .56 + g, .150 + g, .07))                                      # window at the pilot's feet
side = lambda X, Y, Z, g=0.0: where(np.abs(X) > 1.2, hi(rect(Y, Z, 8.28, 4.12, .50 + g, .36 + g, .15), rect(Y, Z, 5.75, 4.22, .46 + g, .22 + g, .12)))
rear = lambda X, Y, Z, g=0.0: where(Y < 4.8, rect(X, Z, 0, 4.14, .80 + g, .56 + g, .12))
# Plate seams along the ship, as shares of the section above and below its middle
HULL_SEAMS, HOUSE_SEAMS, POD_SEAMS = (.56, -.60), (.79,), (.58, -.58)


def skins():
    b, t = Bit("Trims", .003, 1), Bit("Trims rubber", .002, 1)
    h = hull.surf(); rings = []
    for fn in OPEN: h.cut(lambda *p, fn=fn: -fn(*p)); rings.append(h.loops())
    h.cut(lambda *p: -(house.inside(*p) + .012)); seat = h.loops()
    along = W.on_strake(hull, HULL_SEAMS)
    def plate_joint(p, r):
        # The straight crew jambs have constant Y too. Their own return
        # below closes the full thickness without a second metal edge.
        if abs(p[1] - r[1]) < 1e-6: return abs(door(*p)) > 1e-6
        if along(p, r): return True
        return abs(house.inside(*[np.array([(p[k] + r[k]) / 2]) for k in range(3)])[0] + .012) < .003
    for ring in strip(h, (8.95, 6.86, 4.20, 1.30, -1.88, -3.92, -6.45, -8.7)):
        for q in W.strakes(ring, hull, HULL_SEAMS):
            q.emit("hull", "Hull", "Hull plate"); q.rim(.022, "dark2", "Hull", "Plate edge", plate_joint)
    W.lap(hull, (8.95, 6.86, -3.92, -6.45, -8.7), HULL_SEAMS, lambda *p: -(house.inside(*p) + .055), "hull")
    W.lap(hull, (1.30,), HULL_SEAMS, lambda X, Y, Z: lo(3.28 - Z, np.abs(X) - 1.0), "hull")            # on the sides only: the deck and the rails of the belly doors lie flat on it
    back = hull.surf(.018)
    for fn in OPEN: back.cut(lambda *p, fn=fn: -(fn(*p) + .02))
    back.cut(lambda *p: -(house.inside(*p) + .012)); back.emit("black", "Hull", "Hull backing")
    # Of the reveals of crew door and portholes the inner part belongs to the room
    def of(p, r): m = [np.array([(p[k] + r[k]) / 2]) for k in range(3)]; return int(np.argmin([abs(float(fn(*m)[0])) for fn in OPEN])) if house.inside(*m)[0] < -.03 else -1
    h.rim(F.SKIN + .03, "dark2", "Hull", "Hull return", lambda p, r: of(p, r) in (2, 4), fns=OPEN)
    for front, d in ((False, .075), (True, .045)): h.rim(d, "dark2", "Hull", "Hull return", lambda p, r: of(p, r) == 3 and (p[1] > 4.12) == front, fns=OPEN)      # over the lock the ceiling lies right below
    slant = lambda P: np.where(P[:, 2:] > 2, .80, .62)              # at its foot the reveal has the longer way to the lining, at its head the ceiling is near
    # The lock liner meets the exterior trim ahead of the leaf, which
    # sits four millimetres in from the shoulder when closed.
    for i, cut, room in ((0, .003, "Lock return"), (1, .050, "Workshop return")):
        def opening(p, r): return of(p, r) == i
        h.rim(cut, "dark2", "Hull", "Hull return", opening, fns=OPEN, steep=slant, level=True)
        h.rim(F.SKIN + .008, "liner", "Hull", room, opening, fns=OPEN, start=cut, steep=slant,
              lining=lambda x, y, z: lower_room.inside(x, y, z, F.SKIN))
    # Set the trim back on the shoulder so the curved head of the plug
    # can lift through its first few millimetres without touching the lip.
    for L in rings[0]: b.band(L, door, -.05, -.009, -.004, .022, "orange2", .008, step=.015)
    for L in rings[1]: b.trim(L, .07, .030, "dark2")
    for L in rings[2]: b.trim(L, .06, .020, "orange2")
    for L in rings[3]: b.band(L, hatch, -.045, .045, -.02, .055, "orange2", .013, keep=lambda P: P[:, 1] < 4.13)     # none beside the slope before the loft
    for L in rings[4]: b.trim(L, .05, .018, "dark2")
    # Lid of the hose locker: the piece the hole left, hinged at the top, a small roof when it is open
    lid = piece(hull, F.LOCKER["y"] - F.LOCKER["hy"] - .05, F.LOCKER["y"] + F.LOCKER["hy"] + .05)
    for n, s in (("starboard", 1), ("port", -1)):
        d = lid.surf(.004); d.cut(lambda *q, s=s: lo(locker(*q, -.032), q[0] * s)); d.emit("hull", "Hose flap " + n, "Flap skin"); d.rim(.04, "dark2", "Hose flap " + n, "Flap edge"); i = d.copy(); i.P -= i.N * .04; i.emit("liner", "Hose flap " + n, "Flap inside", True)
        # Bed the seal into the curved sill on the hull side. The lip under
        # the moving flap and the hinge clearance stay at the same depth.
        for L in rings[4]:
            if L[0][:, 0].mean() * s > 0: t.band(L, locker, -.040, .078, -.064, -.0465, "rubber")
        e = Bit("Flap fittings", .004, 2, "Hose flap " + n); yy = F.LOCKER["y"]
        W.flap_hinges(b, e, kit_bolts, s * hull.half(yy, 2.102), s, yy - F.LOCKER["hy"], yy + F.LOCKER["hy"], F.LOCKER["z"] + F.LOCKER["hz"] - .018)
        lamp(e, (s * (hull.half(yy, 1.9) - .075), yy, 1.92), (-s, 0, -.15), .05, "Locker " + n, 90, 130)
    # The house sinks into the hull. Between the two lies a strip of rubber, held under the edge of the plates
    for L in seat: t.band(L, house.inside, -.050, .055, -.055, -.012, "rubber", keep=lambda P: P[:, 1] > 6.75); t.band(L, house.inside, -.050, .055, -.018, -.012, "rubber", keep=lambda P: P[:, 1] < 6.80)      # flat over the rooms, whose ceiling lies right below
    p = hull.surf(.05); p.cut(lambda *q: ports(*q) + .015); p.emit("pane", "Hull", "Porthole glass")
    # The crew door is the piece the hole left
    d = hull.surf(.004); d.cut(lambda *q: door(*q) - .014 * np.sqrt(np.clip(1 - d.N[:, 2] ** 2, .02, 1)))      # its head lies nearly flat, and there the gap is measured along the skin
    # A jamb-mounted stop bears on the back of the plug. It stays inside
    # the reveal as the plug unseats and clears the outer coaming.
    seal = Bit("Lock door seal", 0, 1)
    for L in d.loops():
        seal.band(L, lambda *q: -door(*q), -.016, .012, -.094, -.0745, "rubber", .003, step=.015)
        # At the shoulder the back of the curved plug sits well below
        # the opening. Return the seat all the way to the rounded jamb.
        P, N, closed = L
        seat_back = P - N * .089
        uv = P[:, 1:] - (o["y"], o["z"])
        corner = np.array([o["hy"], o["hz"]]) - .16
        edge = uv - np.clip(uv, -corner, corner)
        jamb = P.copy()
        jamb[:, 1:] += edge * ((door(*P.T) + .004) / np.linalg.norm(edge, axis=1))[:, None]
        jamb[:, 0] = np.minimum(seat_back[:, 0] - .005, [hull.half(y, z) - .025 for y, z in jamb[:, 1:]])
        seal.loft(list(zip(seat_back, jamb, jamb - (.016, 0, 0), seat_back - N * .016)), "rubber", closed=closed)
    # The inspection light goes through the pressure leaf. The two frames clamp
    # a common pane, which stays with the door through both parts of its stroke.
    d.cut(lambda x, y, z: -circ(y, z, o["y"], 2.62, .162))
    d.rim(.075, "dark2", "Crew door", "Door edge")
    i = d.copy(); i.P -= i.N * .075; i.emit("liner", "Crew door", "Door inside", True)
    # The folding stair sweeps close to the door. Recess the outer grip
    # into a drawn cup, leaving the inner pressure liner unbroken.
    grip = V((hull.half(o["y"], 2.16) - .004, o["y"] + .298, 2.16))
    d.cut(lambda x, y, z: -rect(y, z, grip.y, grip.z, .087, .22, .048))
    W.door_plates(d, door, kit_bolts)
    door_hardware(grip)

    # House
    s = house.surf(); rings = []; join = lambda X, Y, Z: lo(np.where((Y < 4.9) & (np.abs(X) < 1.30), Z - 3.57, 9.0), np.interp(Y, (6.70, 6.80), (.018, .045)) - hull.inside(X, Y, Z))      # the plate seats in the rubber, clear of the rooms below
    s.cut(join)
    for fn in (can, side, rear, chin): s.cut(lambda *p, fn=fn: -fn(*p)); rings.append(s.loops())
    along_house = W.on_strake(house, HOUSE_SEAMS)
    for ring in strip(s, (6.84, 5.06)):
        for q in W.strakes(ring, house, HOUSE_SEAMS):
            q.emit("house", "Hull", "House plate"); q.rim(.022, "dark2", "Hull", "Plate edge", lambda p, r: abs(p[1] - r[1]) < 1e-6 and min(abs(p[1] - 6.84), abs(p[1] - 5.06)) < .02 or along_house(p, r))
    W.lap(house, (6.84, 5.06), HOUSE_SEAMS, lambda *p: lo(join(*p) - .03, *(-fn(*p) - .10 for fn in (side, rear))), "house")
    # Only the window cuts carry a reveal. The lower edge seats in rubber on the deck.
    def glazing(p, r):
        m = (p + r) * .5
        return min(abs(fn(*m)) for fn in (can, side, rear, chin)) < abs(join(*m))
    def lining(x, y, z):
        # At the starboard jamb the washroom liner crosses the reveal. Seat it behind the liner.
        hidden = (x > 1.2) & (y > F.WC["y"][0]) & (y < F.WC["y"][1])
        return house.inside(x, y, z, F.SKIN - np.where(hidden, .005, 0))
    # The inner reveal overlaps the glass so the outer trim stays outside on steep facets.
    for a, b_, n in ((0, .020, "House return"), (.020, F.SKIN + .008, "Cab return")):
        s.rim(b_, "dark2", "Hull", n, glazing, fns=(can, side, rear, chin), start=a, level=a == 0,
              lining=lining if a else None)
    k = house.surf(.018); k.cut(lambda *q: join(*q) - .02)
    for fn in (can, side, rear, chin): k.cut(lambda *p, fn=fn: -(fn(*p) + .02))
    k.emit("black", "Hull", "House backing")
    for L in rings[0]:
        # Independent glazing shoe and rain gutter, following the actual
        # curve of the cabin. Do not reduce the transparent aperture.
        b.band(L, can, -.045, .010, -.009, .020, "rubber", .005, step=.045)
        b.band(L, can, -.118, -.028, -.012, .032, "dark2", .009, step=.055)
        b.band(L, can, -.099, -.081, .022, .037, "bright", step=.055)
        b.band(L, can, -.162, -.076, -.010, .065, "teal2", .018,
               keep=lambda P: (P[:, 2] > 4.59) & (P[:, 1] < 10.46), step=.045)
    for L in rings[1]:
        b.trim(L, .060, .021, "rubber")
        b.band(L, side, -.079, -.020, -.012, .034, "dark2", .009)
        b.band(L, side, -.062, -.049, .026, .039, "bright")
    for L in rings[2]: b.trim(L, .07, .030, "orange2")
    for L in rings[3]: b.trim(L, .045, .016, "dark2")
    # Offset along the surface normal. Reducing the width and height of
    # each station leaves almost no glazing recess near a vertical nose.
    for aperture, lap, panel in ((chin, .034, "Chin"), (can, .050, "Canopy"), (side, .015, "Side")):
        g = house.surf()
        g.P -= g.N * .035
        g.cut(lambda *p: aperture(*p) + lap)
        g.emit("canopy", "Hull", panel + " glass")
    Bit("Rear glass", .003, 1).box((0, 4.665, 4.14), (1.62, .024, 1.14), "pane")
    # Canopy posts are strips of the same skin. The glass runs through them, and the cab sees their inner half
    def post(m):
        m.emit("dark2", "Hull", "Canopy post"); m.rim(.020, "dark2", "Hull", "Canopy post edge"); m.rim(.070, "dark2", "Hull", "Cab post edge", start=.020); i = m.copy(); i.P -= i.N * .070; i.emit("dark2", "Hull", "Cab post", True)
    for at in (1.12,):                           # one left and one right of the pilot's view, none in the middle
        for sg in (1, -1):
            m = house.surf(.006); m.cut(lambda X, Y, Z: lo(can(X, Y, Z) + .03, .038 - np.abs(X * sg - at), Y - 9.6)); post(m)
    m = house.surf(.006); m.cut(lambda X, Y, Z: lo(can(X, Y, Z) + .03, .038 - np.abs(Y - 10.02 - .10 * (Z - 3.1)))); post(m)


def door_hardware(grip):
    p = Bit("Door fittings", .004, 2, "Crew door")
    f = Bit("Door fasteners", .001, 1, "Crew door")
    y = o["y"]; at = V((hull.half(y, 2.62) - .004, y, 2.62))
    p.cyl(at - X * .046, at - X * .030, .153, "canopy", 64)
    p.ring(at, X, .130, .168, -.069, -.045, "rubber", 64)
    p.ring(at, X, .130, .168, -.031, .012, "rubber", 64)
    for face, n in ((at, X), (at - X * .075, -X)):
        p.lathe(face, n, [(.155, -.025), (.214, -.025), (.214, .008), (.199, .024), (.162, .024), (.151, .031), (.132, .031), (.132, .012), (.155, .012)], "dark2", 64, True)
        p.ring(face, n, .143, .156, .024, .035, "bright", 64)
        kit_bolts(f, [face + n * .023 + .18 * (Y * cos(i * pi / 4) + Z * sin(i * pi / 4)) for i in range(8)], n, .010)
    # A gloved hand can hook round either grip. Keep the inner one inside
    # the offset available as the leaf travels over the shoulder.
    corners = [(-.58, -1), (.58, -1), (1, -.80), (1, .80), (.58, 1), (-.58, 1), (-1, .80), (-1, -.80)]
    p.loft([[grip + X * d + Y * (a * w) + Z * (b * h) for a, b in corners]
            for d, w, h in ((-.060, .072, .188), (-.009, .100, .235), (.010, .108, .241),
                            (.010, .087, .214), (-.044, .064, .182))], "dark2")
    for q, n, u in ((grip - X * .050, X, Z), (grip - X * .075, -X, Y)):
        L = .145 if n.x > 0 else .114
        if n.x < 0: p.beam(q - u * (L + .055), q + u * (L + .055), .108, .048, "dark2", n)
        else: kit_bolts(f, [grip + X * .009 + Z * (a * .228) for a in (-1, 1)], X, .010)
        for s in (1, -1):
            a = q + s * L * u
            p.cyl(a + n * .003, a + n * .047, .035, "bright", 24)
            p.cyl(a + n * .042, a + n * .069, .026, "dark2", 24)
        height = .084
        p.tube([q + v * u + h * n for v, h in ((-L, .057), (-L, height - .014), (-L + .023, height), (-L + .055, height),
                                                   (L - .055, height), (L - .023, height), (L, height - .014), (L, .057))], .017, "orange2", 14, 4)
        p.cyl(q - u * .076 + n * height, q + u * .076 + n * height, .021, "rubber", 20)


# ------------------------------------------------------------------------------------------------ deck, stern, roof
def deck():
    b, f, r = Bit("Deck fittings", .012, 3), Bit("Deck small", .004, 1), Bit("Deck marks", 0)
    # Slope under the drill seat's window: the driller looks over it, straight into the well
    x = F.HATCH["x"] + .045
    (y0, z0), (y1, z1) = F.SLOPE; b.slab([(-x, y0, z0), (-x, y1, z1), (x, y1, z1), (x, y0, z0)], .022, "teal2")
    for s in (1, -1): b.prism([(y0, 3.43), (4.62, 3.43), (4.62, z1 + .012), (y1, z1 + .012), (y0, z0 + .012)], "x", s * 1.327, s * 1.352, "teal2")
    # Firm deck beside the tower and round the drums. Only the way of the arms stays open
    D = F.DRUM; keep = lambda X, Y, Z: lo(rect(X, Y, 0, 1.72, 1.29, 1.51, .08), -lo(1.0 - np.abs(X) - .09, Y - .98), -circ(np.abs(X), Y, D["x"], D["y"], .565), -rect(X, Y, 0, F.YW, .885, 1.0, .05))
    wall("z", 3.435, 3.465, (-1.32, 1.32), (.15, 3.30), [keep], ("dark2", "deckgrip"), name="Drum deck", step=.035)
    for s in (1, -1):
        b.box((s * 1.72, 2.55, 3.447), (.60, 2.7, .05), "deckgrip")
        for y, z in ((-.50, 3.275), (-.92, 3.085)): b.box((s * 1.79, y, z), (.52, .32, .035), "deckgrip"); b.box((s * 1.79, y, z - .10), (.40, .22, .18), "dark2"); f.box((s * 1.79, y - .155, z + .004), (.50, .02, .04), "orange2")
    # Taper the lamp nacelle into the crown of the cabin. The two spread
    # beams sit in a common dark reflector tray, below the top rain lip.
    z = house.top(7.6)
    profile = [(6.89, -.045), (8.29, -.068), (8.34, .182), (8.16, .247), (7.36, .236), (6.94, .095)]
    b.prism([(y, z + h) for y, h in profile], "x", -.715, .715, "dark2")
    b.prism([(6.8, z - .015), (6.8, z + .068), (7.34, z + .256), (8.3, z + .269), (8.39, z + .238), (8.39, z + .212), (7.34, z + .218)], "x", -.742, .742, "teal2")
    for s in (1, -1):
        lamp(f, (s * .48, 8.40, z + .11), (0, 1, -.14), .10, "Brow", 260, 60)
        b.prism([(6.88, z - .050), (6.88, z + .067), (7.34, z + .217), (8.31, z + .216), (8.25, z - .067)], "x", s * .696, s * .763, "cream")
        for i in range(6):
            y = 7.42 + .119 * i
            f.beam((s * .766, y, z + .016), (s * .766, y + .066, z + .16), .045, .032, "dark2", X)
    nose = max(q for q in np.linspace(9.5, 10.6, 500) if hull.inside(np.array([1.05]), np.array([q]), np.array([1.90]))[0] > 0)
    for s in (1, -1): lamp(f, (s * 1.05, nose + .045, 1.90), (s * .12, 1, -.06), .11, "Nose", 320, 55)


def hood_arch(d, n=7):
    """The arch of the hood in x and z, port foot to starboard foot. d goes inward from its outer edge."""
    H = F.HOOD; r, x = H["r"] - d, H["x"] - H["r"]; k = 3 if kit.SLACK[0] > .01 else n
    side = [(x + r * cos(a), H["shoulder"] + r * sin(a)) for a in np.linspace(0, radians(84), k)]
    right = [(H["x"] - d, H["foot"])] + side; return [(-u, v) for u, v in right] + [(0, H["crown"] - d)] + right[::-1]


def hood():
    """Bellows over the well: coated cloth in pleats on steel hoops, open below and towards the drums. It runs on a coaming round the hatch and ends in a collar on the house."""
    H = F.HOOD; (y0, y1), n, e = H["y"], H["pleats"], kit.SLACK[0]
    band = lambda y, a, b: [V((x, y, z)) for x, z in hood_arch(a) + hood_arch(b)[::-1]]
    c, h, l = Bit("Hood cloth", 0, 1, "Hood"), Bit("Hood hoops", .003, 1, "Hood"), Bit("Hood bow", .006, 2, "Hood"); at = lambda i: y0 + .03 + (y1 - y0 - .03) * i / (2 * n)
    fold = [H["fold"] * (i % 2) for i in range(2 * n + 1)] if e < .02 else [.02, .02]; m = len(fold) - 1
    c.loft([band(at(i * 2 * n / m), .010 + d, .024 + d) for i, d in enumerate(fold)], "rubber")
    if e > .06: return                                                       # from so far only the cloth counts
    if e < .02:
        for i in range(2, 2 * n, 2): h.loft([band(at(i) + v, 0, .034) for v in (-.011, .011)], "bright")
    l.loft([band(y, -.004, .055) for y in (y0, y0 + .05)], "orange2")                                         # the bow that leads
    b, f, a = Bit("Hood collar", .006, 2), Bit("Hood runners", .002, 1), hood_arch(-.018)
    b.loft([band(y, -.018, .110) for y in (y1 + .004, 4.666)], "teal2")
    # The crown of the collar runs out on the roof of the house, so that water from there goes over the hood. It lies proud of the roof all the way:
    # where it dived under the skin the two met at so flat an angle that the edge looked torn
    X_ = np.linspace(-1.2, 1.2, 25 if e < .01 else 9); top = [float(np.interp(x, [p[0] for p in a[1:-1]], [p[1] for p in a[1:-1]])) for x in X_]; loops = []
    for y in np.linspace(4.660, 5.16, 13 if e < .01 else 5):
        k = (y - 4.660) / .5; roof = [house.top(y, x) for x in X_]
        loops.append([V((x, y, max(t + (r + .014 - t) * k, r + .014))) for x, t, r in zip(X_, top, roof)] + [V((x, y, r - .045)) for x, r in list(zip(X_, roof))[::-1]])
    b.loft(loops, "teal2")
    for s in (1, -1): b.box((s * (H["x"] - .025), (y0 + 4.62) / 2, 3.552), (.05, 4.62 - y0, .224), "dark2"); f.box((s * (H["x"] - .027), (y0 + y1) / 2, 3.667), (.030, y1 - y0 - .02, .012), "bright")


def skin_at(y, z, s=1): return V((s * hull.half(y, z), y, z))
def under(y, x=0.0): zc, w, up, dn, nu, nd = hull.row(y); return float(zc - dn * max(0, 1 - (abs(x) / w) ** nd) ** (1 / nd))


def stern():
    b, f = Bit("Stern", .03, 3), Bit("Boom", .010, 2, "Boom"); r_, a = V(F.BOOM["root"]), V(F.BOOM["axis"]).normalized(); up = X.cross(a) * -1; up = up if up.z > 0 else -up
    b.beam(r_ + a * -.9, r_ + a * .62, .50, .34, "dark2", up); b.beam(r_ + a * .55, r_ + a * .72, .58, .42, "orange2", up)
    m = Bit("Boom middle", .008, 2, "Boom middle"); m.beam(r_ + a * -.40, r_ + a * .80, .34, .20, "bright", up); m.beam(r_ + a * .74, r_ + a * .84, .38, .24, "dark2", up); f.beam(r_ + a * -.30, r_ + a * 1.10, .26, .13, "bright", up); f.beam(r_ + a * 1.02, r_ + a * 1.16, .34, .22, "dark2", up); h = r_ + a * 1.24
    f.cyl(h - X * .62, h + X * .62, .13, "orange2", 40)                              # the scanner bar, four listeners under it
    for x in (-.45, -.15, .15, .45): f.lathe(h + X * x, -up, [(.075, .08), (.075, .17), (.055, .19), (.002, .19)], "dark2", 24)
    p, k = Bit("Stern fittings", .004, 1), Bit("Stern marks", 0); yb = lambda x, z: next((q for q in np.linspace(-10.0, -8.4, 400) if hull.inside(np.array([x]), np.array([q]), np.array([z]))[0] > 0), -9.4)
    for s in (1, -1):
        y = yb(s * 1.25, 2.30); p.lathe((s * 1.25, y + .02, 2.30), -Y, [(.02, 0), (.085, 0), (.085, .045), (.07, .055), (.07, .04), (.02, .04)], "dark2", 32); k.lathe((s * 1.25, y - .022, 2.30), -Y, [(.068, 0), (.002, .006)], "scr red", 28)
    for s in (1, -1): f.lathe(h + X * s * .622, X * s, [(.13, 0), (.10, .03), (.002, .035)], "dark2", 32)


# ------------------------------------------------------------------------------------------------ legs
def outrigger(b, c, f, g, n, s, y, hip, axis, grow):
    """Closed tapered spar with split flanges. On the front pair, thrust
    goes through the lift fan casing, leaving the intake and bell open."""
    # Sweep the shoulder forward to clear the door on its slide.
    front = y > 0
    stations = ([F.SHOULDER["fore"], (2.80, .22, .588, .35), (2.975, .15, .341, .282)],
                [(3.723, .15, .341, .282), (4.155, .03, .344, .302), (4.43, 0, .268, .24)]) if front else (
                [F.SHOULDER["aft"], (2.97, -.12, .642, .356), (3.89, -.025, .35, .257), (4.38, 0, .26, .235)],)
    for stations_ in stations:
        # The upper and lower load paths widen at each bulkhead.
        def section(x, sweep, w, h):
            return [V((s * x, y + sweep + u * w, 2.35 + v * h)) for u, v in
                    ((-.78, -1), (.66, -1), (1, -.45), (1, .50), (.70, 1), (-.87, 1), (-1, .65), (-1, -.55))]
        b.loft([section(*q) for q in stations_], "teal2")
        for sign in (-1, 1):
            c.loft([[V((s * x, y + sweep + u * w, 2.35 + sign * (h + v))) for u, v in
                     ((-.694, -.029), (.552, -.029), (.552, .011), (.435, .046), (-.576, .046), (-.694, .011))]
                    for x, sweep, w, h in stations_], "dark2")
        x, sweep, w, h = stations_[0]
        if x < 3:
            # Hull socket. Keep clear of the hose locker and the swept hatch.
            c.loft([section(x + d, sweep, w + .034, h + .042) for d in (-.008, .166)], "dark2")
            kit_bolts(f, [(s * (x + .12), y + sweep + u * w, 2.35 + h + .040) for u in (-.60, 0, .60)], Z, .022)
        # Bulkhead straps and the covers over what runs through the spar
        for q in ((4.03,) if front and x > 3 else () if front else (2.97, 3.89)): W.spar_strap(g, n, kit_bolts, section, stations_, q)
        if not front: W.spar_cover(g, n, kit_bolts, section, stations_, 3.05, 3.80)
    # Opposed split clamp, with an accessible bolt pair on each joint. It is drawn for a barrel of .29 and grows with it.
    c.lathe(hip, axis, [(r + grow, h) for r, h in ((.275, -.35), (.382, -.35), (.409, -.295), (.409, .295), (.382, .35), (.275, .35))], "teal2", 48, True)
    for a in (-1, 1) if kit.SLACK[0] < .08 else ():                     # bands of 5 cm are less than a pixel from there
        c.ring(hip, a * axis, .269 + grow, .354 + grow, .346, .385, "dark2", 48)
        c.ring(hip, a * axis, .27 + grow, .313 + grow, .381, .401, "bright", 48)
        c.ring(hip, a * axis, .404 + grow, .424 + grow, .205, .254, "orange2", 48)
        joint = hip + a * Y * (.41 + grow)
        c.beam(joint - axis * .24, joint + axis * .24, .164, .080, "dark2", Y)
        for v in (-.166, .166):
            p = joint + v * axis + a * Y * .039
            f.cyl(p, p + a * Y * .012, .048, "cast", 24)
            kit_bolts(f, [p + a * Y * .010], a * Y, .030)
    # External rib at the centreline of each attachment.
    if kit.SLACK[0] < .08: c.ring(hip, axis, .402 + grow, .427 + grow, -.050, .050, "dark2", 48)


def legs():
    beams, c, f, m = Bit("Leg beams", .085, 4), Bit("Leg collars", .010, 2), Bit("Leg fittings", .004, 1), Bit("Leg marks", 0)
    g_, n_ = Bit("Leg glands", .003, 1), Bit("Leg bolts", .001, 1)
    k_ = Bit("Leg braces", .006, 1); G = F.LEG; fx, fz = G["foot"]; r, pr, R = G["r"], G["piston"], G["pad"]
    for L in F.LEGS:
        hx, hz = L["hip"]; s, y, n = L["s"], L["y"], L["name"]; H, A = V((s * hx, y, hz)), V((s * fx, y, fz)); d = (A - H).normalized(); at = lambda q: H + d * q
        k, kb, e = (hz - 2.36) / -d.z, (hz - F.LEG["barrel"]) / -d.z, (A - H).length
        outrigger(beams, c, f, g_, n_, s, y, at(k), d, r - .29)
        far = kit.SLACK[0] > .08                                        # the farthest level has few triangles left, so a barrel is one tube there
        if far: c.cyl(at(-.06), at(kb + .09), r, "cream", 56)
        else:
            c.lathe(at(-.06), d, [(.02, 0), (r - .09, 0), (r, .06), (r, .14), (.02, .14)], "cream", 56); c.lathe(at(0), d, [(pr + .02, .078), (r, .078), (r, kb), (pr + .02, kb)], "cream", 56, True); c.lathe(at(kb), d, [(pr + .0035, -.04), (r + .018, -.04), (r + .018, .09), (pr + .0035, .09)], "dark2", 48, True)
            W.leg_barrel(g_, n_, kit_bolts, at, d, s, kb, r)
        for q in S.braces(L): W.leg_brace(k_, g_, n_, kit_bolts, *(V(v) for v in q))
        p = Bit(n + " piston", .008, 2, n); q0 = e - G["rod"]; p.lathe(at(q0), d, [(.02, 0), (pr, 0), (pr, G["rod"] - .07), (.02, G["rod"] - .07)], "chrome", 48)
        for i in range(5): p.lathe(at(kb + .20 + i * .09), d, [(pr + .0005, 0), (pr + .0017, 0), (pr + .0017, .004), (pr + .0005, .004)], "dark2", 48, True)
        # Ankle ball and shoe; the shoe tilts on its own
        if not far: p.lathe(A, d, [(.02, -.24), (.26, -.24), (.26, -.175), (.15, -.09), (.15, .0), (.02, .0)], "dark2", 40)
        g, fs = Bit(n + " foot", .010, 2, n + " foot"), Bit(n + " screws", .004, 1, n + " screws"); o = V((A.x, y, 0))
        g.lathe(o, Z, [(.02, .0), (R - .08, .0), (R, .045), (R, .12), (R - .07, .17), (.46, .25), (.32, .31), (.22, .33), (.02, .33)], "dark2", 72); g.lathe(o, Z, [(R - .075, -.004), (R - .018, .0), (R - .018, .02), (R - .075, .02)], "rubber", 72, True)
        g.lathe(A, Z, [(.02, -.09), (.15, -.09), (.185, 0), (.15, .10), (.02, .10)], "chrome", 40)
        for i in range(8): w = i * tau / 8 + pi / 8; u = V((cos(w), sin(w), 0)); g.slab([o + u * a_ + Z * z_ for a_, z_ in ((.24, .30), (.46, .24), (R - .12, .166), (R - .12, .205), (.46, .345), (.24, .365))], .030, "dark2", -.015)
        W.foot_toes(Bit(n + " foot toes", .003, 1, n + " foot"), Bit(n + " foot bolts", .001, 1, n + " foot"), kit_bolts, o)
        for i in range(4):                                              # between the ribs. The one inboard rises between the two braces
            w = i * tau / 4; o_ = o + V((cos(w), sin(w), 0)) * G["screws"]
            if kit.SLACK[0] > .03: g.cyl(o_ + Z * .14, o_ + Z * .42, .13, "orange2", 32); continue
            g.lathe(o_, Z, [(.05, .10), (.13, .10), (.13, .37), (.095, .42), (.05, .42)], "orange2", 32, True); g.lathe(o_, Z, [(.036, .40), (.080, .41), (.068, .47), (.036, .48)], "dark2", 24, True)
            fs.cyl(o_ + Z * -.30, o_ + Z * .52, .040, "bright", 14); fs.cyl(o_ + Z * .52, o_ + Z * .575, .066, "bright", 6); fs.cyl(o_ + Z * -.42, o_ + Z * -.30, .003, "bright", 14, .040)
            screw(fs, o_, -.33, -.09, .105, "bright")
        if n == "Fore starboard":                                       # a weight that knocks on the ground: the echo draws the layers
            o_ = o + V((*F.THUMPER["at"], 0)); g.lathe(o_, Z, [(.02, .07), (.115, .07), (.115, .245), (.02, .245)], "bright", 32); [g.cyl(o_ + V((0, v * .085, .22)), o_ + V((0, v * .085, .84)), .014, "bright", 12) for v in (1, -1)]; g.box(o_ + Z * .85, (.06, .24, .035), "dark2")
            w = Bit("Thumper", .006, 2, "Thumper"); [w.ring(o_ + V((0, v * .085, 0)), Z, .0155, .034, .255, .46, "orange2", 20) for v in (1, -1)]; w.box(o_ + Z * .357, (.13, .105, .20), "orange2")
        lamp(f, (s * 4.31, y + .52, 2.02), (s * .55, .10, -1), .07, n + " leg", 60, 100)
        # The worklight hangs from the underside of the tapered spar.
        # Run its bracket back into the web, above the swept foot.
        c.prism([(y + .130, 2.114), (y + .484, 2.088), (y + .552, 2.173),
                 (y + .216, 2.410), (y + .123, 2.385)], "x", s * 4.217, s * 4.383, "teal2")


def screw(p, at, z0, z1, r, mat, turns=2.6, a0=0.0):
    x, y = at[0], at[1]; k = max(6, kit.sides(r, 26)); n = int(turns * k); grow = 14 * k / 26
    for t in range(n):
        a, b = a0 + t / n * tau * turns, a0 + (t + 1) / n * tau * turns; h, g = z0 + (z1 - z0) * t / n, z0 + (z1 - z0) * (t + 1) / n; k = r * min(1, .45 + t / grow)
        P = [(x + .02 * cos(a), y + .02 * sin(a), h), (x + k * cos(a), y + k * sin(a), h), (x + k * cos(b), y + k * sin(b), g), (x + .02 * cos(b), y + .02 * sin(b), g)]
        p.add(P + [(u, v, w + .010) for u, v, w in P], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], mat)


# ------------------------------------------------------------------------------------------------ engines
def engines():
    P = F.POD; r, z, (y0, y1) = P["r"], P["z"], P["y"]; L = y1 - y0
    K = [(y1 - .01, z, r * .70, r * .66, r * .66, 2.2, 2.2), (y1, z, r * .74, r * .70, r * .70, 2.2, 2.2), (y1 - .10, z, r * .80, r * .77, r * .76, 2.2, 2.3), (y1 - .12 * L * .5, z, r * .87, r * .85, r * .83, 2.3, 2.4), (y1 - .3 * L, z, r, r, r * .96, 2.5, 2.7), (y1 - .62 * L, z, r * .99, r, r * .94, 2.5, 2.7), (y0 + .1 * L, z, r * .88, r * .88, r * .86, 2.2, 2.2), (y0, z, r * .8, r * .8, r * .8, 2, 2)]
    beams, c, f = Bit("Pylons", .085, 4), Bit("Engine rings", .010, 2), Bit("Engine small", .004, 1)
    for s in (1, -1):
        x = s * P["x"]; l = Loft(K, 170, 160, x, 1)
        skin = l.surf(); skin.cut(lambda X, Y, Z: lo(Y - y0 - .006, hi(np.hypot(X - x, Z - z) - r * .66, y1 - .3 - Y)))
        nozzle = lambda X, Y, Z: where(Z < 3.2, circ(X, Y, x, F.LIFT[2]["y"], .50)); skin.cut(lambda *p: -nozzle(*p)); ring = skin.loops()
        k_ = l.surf(.018); k_.cut(lambda X, Y, Z: lo(Y - y0 - .06, y1 - .10 - Y)); k_.cut(lambda *p: -(nozzle(*p) + .02)); k_.emit("black", "Hull", "Engine backing")
        for cowl in strip(skin, (y1 - .14, y1 - .3 * L, y1 - .66 * L, y0 + .1 * L)):       # the lip is one ring: ahead of it the backing ends, so no seam runs through
            for q in [cowl] if cowl.P[:, 1].max() > y1 - .10 else W.strakes(cowl, l, POD_SEAMS): q.emit("pod", "Hull", "Engine skin"); q.rim(.02, "dark2", "Hull", "Engine edge")
        for R_ in ring: c.trim(R_, .06, .03, "dark2")
        c.lathe((x, y0 + .02, z), -Y, [(r * .50, -.05), (r * .84, -.05), (r * .84, .08), (r * .50, .08)], "dark2", 72, True)
        beams.loft([[V((s * a, -6.25 + u * w, h + v)) for u, v in
                     ((-.93, -.20), (.92, -.20), (1, -.060), (.88, .104), (.52, .18), (-.72, .18), (-1, .036))]
                    for a, h, w in ((2.22, 2.93, 1.25), (2.85, 3.00, 1.18), (3.57, 3.25, .95), (3.88, 3.29, .91))], "teal2")
        # Rail below the bearings, clear of both thrust outlets.
        c.prism([(s * a, h) for a, h in ((2.36, 2.58), (3.28, 2.77), (3.87, 2.96),
                 (3.87, 3.18), (2.87, 2.93), (2.36, 2.91))], "y", -6.78, -5.78, "dark2")
        # Removable compression hoops retain the inlet, hot end and casing.
        for y in (y1 - .3 * L, y1 - .66 * L, y0 + .1 * L):
            count = kit.sides(r, 72)
            belts = []
            for v, lift in ((-.066, -.022), (-.066, .012), (-.053, .028), (.053, .028), (.066, .012), (.066, -.022)):
                zc, w, up, dn, nu, nd = l.row(y + v)
                belt = []
                for i in range(count):
                    a = tau * i / count; co, si = cos(a), sin(a)
                    h, e = (up, nu) if si > 0 else (dn, nd)
                    scale = 1 / (abs(co) ** e + abs(si) ** e) ** (1 / e)
                    belt.append(V((x + co * scale * (w + lift), y + v, zc + si * scale * (h + lift))))
                belts.append(belt)
            f.loft(belts, "dark2", closed=True)
            c.box((x + s * (l.row(y)[1] + .038), y, z), (.038, .178, .206), "cast")
            kit_bolts(f, [(x + s * (l.row(y)[1] + .056), y, z + v) for v in (-.060, .060)], X * s, .022)
        # Intake: lip, a ring of vanes, hub, dark duct behind
        c.lathe((x, y1, z), Y, [(r * .60, -.06), (r * .72, -.02), (r * .68, .05), (r * .61, .03), (r * .58, -.50), (r * .62, -.50)], "dark2", 72, True); c.lathe((x, y1 - .39, z), Y, [(r * .62, 0), (.002, .0)], "black", 48)      # right behind the blades, or the space between is a hollow one looks into
        f.ring((x, y1, z), Y, r * .627, r * .682, .031, .061, "bright", 72)
        c.lathe((x, y1 - .42, z), Y, [(.20, 0), (.19, .12), (.13, .27), (.05, .36), (.002, .38)], "orange2", 48)
        W.fan(kit_bolts, V((x, y1, z)), r, s)
        # Bell on a ball: it steers and carries the push through the centre of mass
        n = "Bell starboard" if s > 0 else "Bell port"; o_ = V((x, F.BELL["pivot"], z)); g = Bit(n, .004, 1, n); R = F.BELL["r"]
        g.lathe(o_, -Y, [(.02, -.16), (.30, -.16), (.36, 0), (.40, .20), (R * .82, .42), (R * .95, .72), (R, .94), (R * .965, .94), (R * .91, .72), (R * .78, .44), (.33, .22), (.20, .10), (.02, .10)], "bell", 72)
        for q, w in ((.42, R * .82), (.60, R * .905), (.76, R * .96)): g.lathe(o_, -Y, [(w - .02, q - .02), (w + .025, q - .02), (w + .025, q + .02), (w - .02, q + .02)], "dark2", 72, True)
        W.bell_channels(Bit(n + " channels", .0015, 1, n), o_, R)
        for i in range(3):
            a = i * tau / 3 + pi / 2; u = V((cos(a), 0, sin(a))); g.beam(o_ + u * (R * .87) - Y * .52, o_ + u * (R * .60) + Y * .02, .05, .05, "chrome", u)
        # The retaining flange seats in the wall of the sleeve, beside the moving bell.
        seat = r * .77
        c.lathe(o_ + Y * .05, -Y, [(r * .45, 0), (seat, 0), (seat, .06), (r * .45, .06)], "dark2", 56, True)
        c.lathe(o_ + Y * .14, Y, [(r * .80, 0), (.002, .001)], "black", 40); c.lathe(o_, Y, [(r * .70, -.14), (r * .80, -.14), (r * .80, .15), (seat, .15), (seat, -.10), (r * .70, -.10)], "dark2", 56, True)      # the sleeve that holds them
    for e in F.LIFT:
        x, y = e["x"], e["y"]; n = "Lift " + e["name"]; g = Bit(n, .004, 1, n); R = e["r"]
        g.lathe((x, y, e["top"] + .10), -Z, [(.02, -.10), (.20, -.10), (.24, .02), (R * .74, .16), (R * .92, .32), (R, e["top"] + .10 - e["exit"]), (R * .95, e["top"] + .10 - e["exit"]), (R * .84, .30), (.16, .12), (.02, .12)], "bell", 56)
        for q in (.24, .38): g.lathe((x, y, e["top"] + .10), -Z, [(R * .84, q - .015), (R * (.86 + q * .3), q - .015), (R * (.86 + q * .3), q + .015), (R * .84, q + .015)], "dark2", 48, True)
        if y > 0:
            c.lathe((x, y, 0), Z, [(.40, 1.98), (.48, 1.98), (.52, 2.04), (.52, 2.72), (.46, 2.80), (.34, 2.80), (.32, 2.74), (.32, 2.40), (.40, 2.40)], "cream", 64, True); c.lathe((x, y, 2.212), Z, [(.42, 0), (.002, .001)], "black", 32)
            c.lathe((x, y, 0), Z, [(.515, 2.30), (.535, 2.30), (.535, 2.38), (.515, 2.38)], "orange2", 64, True)
            f.ring((x, y, 0), Z, .333, .462, 2.773, 2.820, "dark2", 56)
            f.ring((x, y, 0), Z, .326, .357, 2.793, 2.828, "bright", 56)
            kit_bolts(f, [(x + .409 * cos(i * pi / 6), y + .409 * sin(i * pi / 6), 2.819) for i in range(12)], Z, .019)
            f.ring((x, y, 0), Z, .486, .530, 2.038, 2.146, "dark2", 56)
            for i in range(-4, 5): w = sqrt_(.34 ** 2 - (i * .072) ** 2); f.box((x + i * .072, y, 2.765), (.016, 2 * w, .05), "dark2")
        else: c.lathe((x, y, 0), Z, [(.36, 2.70), (.47, 2.70), (.47, 2.84), (.36, 2.84)], "dark2", 56, True); c.lathe((x, y, 2.83), Z, [(.46, 0), (.002, .001)], "black", 32)


def sqrt_(x): return max(0, x) ** .5


# ------------------------------------------------------------------------------------------------ tanks, separator, pumps
def tanks():
    """Two lagged vessels side by side in four saddles. The bridge between them feeds both from above, the pump draws from their fore heads."""
    b, f, r, n = Bit("Tanks", .012, 3), Bit("Tank fittings", .005, 2), Bit("Tank marks", 0), Bit("Tank bolts", .001, 1); T = F.TANKS; R, z, (y1, y0), (g0, g1) = T["r"], T["z"], T["y"], T["glass"]
    for i, s in enumerate((1, -1)):
        x = s * T["x"]; c = V((x, y1, z)); b.lathe(c, -Y, F.head(R), "cream", 96)
        for q in T["saddles"]:
            f.lathe(c, -Y, [(R - .02, q - .07), (R + .030, q - .07), (R + .030, q + .07), (R - .02, q + .07)], "dark2", 96, True)
        # Manhole amidships, and on each head the lid that a mechanic takes off
        o = V((x, -3.92, z + R - .03)); f.lathe(o, Z, [(.02, 0), (.24, 0), (.24, .075), (.27, .075), (.27, .10), (.02, .10)], "dark2", 40); kit_bolts(n, [o + V((.245 * cos(a * tau / 12), .245 * sin(a * tau / 12), .099)) for a in range(12)], Z, .015)
        for y, e in ((y1, 1), (y0, -1)): o = V((x, y - e * .02, z)); f.lathe(o, Y * e, [(.02, 0), (.19, 0), (.19, .035), (.02, .035)], "dark2", 36); kit_bolts(n, [o + Y * e * .034 + X * .155 * cos(a * tau / 8) + Z * .155 * sin(a * tau / 8) for a in range(8)], Y * e, .014)
        # The glass: seven cubic metres from aft to fore, with a pointer above and below at each of them
        w = x + s * (R + .015); m = (g0 + g1) / 2; L = g1 - g0; u = z + .10; f.box((w, m, u), (.09, L + .12, .24), "dark2"); q = w + s * .045
        for q_ in T["saddles"]: f.box((x + s * (R - .01), y1 - q_, u), (.12, .20, .32), "dark2")
        r.box((q, m, u), (.008, L + .02, .13), "empty")
        Bit(f"Tank level {i}", 0, 1, f"Tank {i + 1} level").box((q + s * .009, m, u), (.006, L, .12), "brine"); Bit(f"Tank mark {i}", .003, 1, f"Tank {i + 1} mark").box((q + s * .016, g0, u), (.016, .022, .15), "orange2")      # drawn full, its mark at the aft end
        for k in range(8):
            for e in (1, -1): f.box((q + s * .004, g0 + L * k / 7, u + e * .098), (.012, .016, .036), "bright")
        # Out of the foot of the fore head into the pump
        p = V((s * .90, 0, 3.42)); f.cyl((p.x, y1 - .12, p.z), (p.x, -.98, p.z), .065, "bright", 24)
        for v in (y1 + .06, -1.045): f.lathe((p.x, v, p.z), Y, [(.05, -.022), (.115, -.022), (.115, .022), (.05, .022)], "dark2", 28, True)
        kit_bolts(n, [p + V((.092 * cos(a * tau / 6), y1 + .081, .092 * sin(a * tau / 6))) for a in range(6)], Y, .012)
    for q in T["saddles"]: W.tank_saddle(b, n, kit_bolts, T["x"], y1 - q, z, R)


def kit_bolts(p, pts, n, r=.016):
    for q in pts: p.cyl(q, V(q) + V(n) * r * .7, r, "bright", 6)


def separator():
    b, f, r = Bit("Separator", .012, 3), Bit("Separator fittings", .005, 2), Bit("Separator marks", 0); (y1, y0), R, z = F.SEP["y"], F.SEP["r"], F.SEP["z"]; L = y1 - y0
    b.lathe((0, y1, z), -Y, [(.02, 0), (.34, .02), (.60, .11), (.73, .26), (R, .42), (R, L - .42), (.73, L - .26), (.60, L - .11), (.34, L - .02), (.02, L)], "bright", 96)
    for q, m in ((.42, "orange2"), (1.08, "dark2"), (1.75, "dark2"), (L - .42, "orange2")): f.lathe((0, y1 - q, z), -Y, [(R - .02, -.06), (R + .04, -.06), (R + .04, .06), (R - .02, .06)], m, 96, True)
    for q in (.75, L - .75): b.prism([(-.80, 2.80), (.80, 2.80), (.80, 3.10), (.68, 3.52), (.55, 3.41), (.38, 3.28), (.18, 3.18), (0, 3.155), (-.18, 3.18), (-.38, 3.28), (-.55, 3.41), (-.68, 3.52), (-.80, 3.10)], "y", y1 - q - .10, y1 - q + .10, "dark2")
    # Gas leaves by a small flare, water by a drain, liquid goes ahead to the tanks
    x = .42; f.tube([(x, y0 + .9, z + .62), (x, y0 + .9, z + 1.0), (x, y0 + .55, z + 1.18)], .06, "bright", 14, 5); f.lathe((x, y0 + .56, z + 1.17), (0, -.6, .8), [(.06, 0), (.10, .02), (.14, .30), (.12, .30), (.07, .05), (.05, .02)], "dark2", 28, True)
    f.cyl((-.42, y1 - .35, 2.80), (-.42, y1 - .35, 3.32), .05, "bright", 16)
    f.lathe((0, y0 + .02, z), -Y, [(.02, 0), (.30, 0), (.30, .06), (.02, .06)], "dark2", 40); kit_bolts(f, [(.24 * cos(a * tau / 10), y0 - .04, z + .24 * sin(a * tau / 10)) for a in range(10)], -Y, .017)


def pumps():
    """The pump that lifts the liquid hangs at the foot of the string. This one pushes it on, to the tanks and to a Dray."""
    b, f, r = Bit("Pumps", .03, 3), Bit("Pump fittings", .005, 2), Bit("Tank line flow", 0)
    b.box((0, -.55, 3.72), (2.30, .92, 1.10), "dark2"); b.box((0, -.55, 3.18), (2.5, 1.02, .14), "dark2"); b.box((0, -.55, 3.02), (2.1, .80, .30), "dark2")
    for s in (1, -1):
        c = V((s * 1.15, -.55, 3.80)); n = X * s
        b.lathe(c, n, [(.01, -.034), (.36, -.034), (.438, .058), (.475, .08), (.475, .179), (.434, .240), (.238, .240), (.156, .27), (.02, .27)], "cast", 64)
        f.ring(c, n, .44, .485, .120, .178, "orange2", 64)
        f.ring(c, n, .331, .413, .232, .264, "dark2", 64)
        f.lathe(c, n, [(.02, .232), (.148, .232), (.157, .266), (.123, .304), (.02, .304)], "teal2", 36)
        f.cyl(c + n * .298, c + n * .312, .070, "bright", 6)
        for i in range(10):
            a = i * tau / 10; u = V((0, cos(a), sin(a)))
            f.beam(c + u * .137 + n * .245, c + u * .335 + n * .238, .024, .041, "dark2", n)
            kit_bolts(f, [c + n * .262 + u * .376], n, .026)
        for i in range(5): f.box((s * (.24 + i * .16), -.075, 3.72), (.07, .05, .86), "dark2")
    # The bridge: one line up from the pump, over both tanks, back to the separator. Between the valves it is glass, low enough for the mast to lie over it
    z, zl = F.BRIDGE, F.BRIDGE + .20; b.box((0, -3.92, z), (.34, 6.1, .13), "dark2")
    f.tube([(-.13, -.62, 4.24), (-.13, -.62, z + .14), (-.13, -1.0, z + .14), (-.13, -7.0, z + .14), (-.13, -7.35, z + .02), (-.13, -7.35, 4.60)], .045, "orange2", 16, 0)
    f.tube([(.09, -.62, 4.24), (.09, -.62, zl), (.09, -1.16, zl)], .055, "bright", 16, 0); f.tube([(.09, -6.34, zl), (.09, -7.35, zl), (.09, -7.35, 4.60)], .055, "bright", 16, 0)
    for y0, y1 in ((-1.16, -2.36), (-2.88, -4.96), (-5.48, -6.34)): sight(f, r, (.09, y0, zl), (.09, y1, zl))
    T = F.TANKS; top = T["z"] + T["r"]
    for y in T["valves"]:
        f.cyl((.09, y + .28, zl), (.09, y - .28, zl), .062, "bright", 20); h = zl + .065; f.lathe((.09, y, zl), Z, [(.02, 0), (.078, 0), (.078, .12), (.02, .12)], "bright", 24)
        # From the tee one branch goes over each tank, through a valve and down into its nozzle
        for s in (1, -1):
            x = s * T["x"]; f.tube([(.09, y, h), (x - s * .13, y, h), (x - s * .04, y, h - .04), (x, y, h - .13), (x, y, top - .04)], .042, "bright", 18, 0)
            f.lathe((x, y, top - .03), Z, [(.03, 0), (.16, 0), (.16, .03), (.105, .045), (.105, .10), (.03, .10)], "dark2", 32)
            v = V((s * .56, y, h)); f.lathe(v, X, [(.03, -.13), (.085, -.13), (.085, -.10), (.058, -.09), (.072, 0), (.058, .09), (.085, .10), (.085, .13), (.03, .13)], "dark2", 28)
            f.cyl(v, v + Y * .15, .022, "bright", 14); f.ring(v + Y * .15, Y, .075, .098, -.012, .012, "orange2", 28); [f.beam(v + Y * .15 - V((cos(a), 0, sin(a))) * .08, v + Y * .15 + V((cos(a), 0, sin(a))) * .08, .018, .014, "orange2", Y) for a in (.4, .4 + pi / 2)]
    for q in T["saddles"]: b.box((0, T["y"][0] - q, (3.30 + z - .05) / 2), (.13, .10, z - .05 - 3.30), "dark2")              # the bridge stands on the saddles
    b.beam((0, -1.05, z - .02), (0, -.62, 4.28), .30, .12, "dark2", Y); b.beam((0, -6.90, z - .02), (0, -7.35, 4.68), .30, .12, "dark2", Y)
    for s in (1, -1): lamp(f, (s * .38, -6.1, z + .16), (s * .85, .75, -.42), .07, "Tank", 70, 110); f.box((s * .26, -6.1, z + .02), (.26, .06, .05), "dark2"); f.box((s * .36, -6.1, z + .06), (.05, .06, .10), "dark2")


def sight(f, r, a, b, R=.108):
    """Thick glass between two flanges, liquid inside, a light strip behind it. This is where you see it slurp."""
    a, b = V(a), V(b); d = (b - a).normalized(); L = (b - a).length
    g = Bit("Sight glass", 0)
    for q, e in ((a, d), (b, -d)):
        # The pipe opens into a tapered socket. Its seal grips the glass radially,
        # leaving the end face clear of the shoulder even when the line is full.
        f.lathe(q, e, [(.047, -.03), (.145, -.03), (.145, .03), (.122, .05), (R + .004, .05),
                       (R + .004, .034), (R - .018, .034), (.047, .009)], "dark2", 40, True)
        f.lathe(q, e, [(.145, -.012), (.152, -.012), (.152, .012), (.145, .012)], "orange2", 40, True)
        g.lathe(q, e, [(R - .001, .033), (R + .005, .033), (R + .005, .05),
                       (R + .002, .053), (R - .001, .053)], "rubber", 48, True)
    g.cyl(a + d * .040, b - d * .040, R, "gauge", 48)
    r.lathe(a, d, [(.044, -.022), (.044, .012), (R - .022, .037),
                   (R - .022, L - .037), (.044, L - .012), (.044, L + .022)], "flow", 40)
    k = V((0, 0, -1)) if abs(d.y) > .5 else V((-.55, .83, 0))
    # Seat the lamp rail in the shoulders, clear of the sealing lips.
    f.beam(a + d * .038 + k * .138, b - d * .038 + k * .138, .045, .022, "dark2", k)
    r.beam(a + d * .06 + k * .122, b - d * .06 + k * .122, .026, .010, "strip", k)


# ------------------------------------------------------------------------------------------------ tower
def lattice(p, corners, z0, z1, n, t, mat, faces, first=0):
    """Rungs and zigzags between corner posts. faces are pairs of corners."""
    for a, b in faces:
        A, B = V((*corners[a], 0)), V((*corners[b], 0)); d = (B - A).normalized(); up = d.cross(Z)
        for i in range(n + 1): z = z0 + (z1 - z0) * i / n; p.beam(A + Z * z, B + Z * z, t * .8, t, mat, Z)
        for i in range(n):
            c, e = (A, B) if (i + first) % 2 else (B, A); p.beam(c + Z * (z0 + (z1 - z0) * i / n), e + Z * (z0 + (z1 - z0) * (i + 1) / n), t * .8, t * .8, mat, up)


def mast_frame():
    """What stays on the ship under the mast: the aft legs the seal slides on, deck beams, pads for the fore posts, the lower rails of the drive and the post its hose hangs on."""
    FP = F.FP; w, f, k = Bit("Tower foot", .010, 2), Bit("Tower foot fittings", .004, 1), Bit("Rack teeth", 0); h, t, top = F.LOWER["half"], F.LOWER["tube"], F.LOWER["top"]; y = F.YW
    small = Bit("Tower foot bolts", 0); py, pz = F.MAST["pad"]
    w.beam((h, y + h, 3.42), (-h, y + h, 3.42), .09, .13, "orange2")
    for s in (1, -1):
        w.box((s * h, y - h, (FP + top) / 2), (t, t, top - FP), "orange2"); f.box((s * h, y - h, FP + .02), (.22, .22, .04), "dark2")
        kit_bolts(small, [(s * h + a * .085, y - h + b * .085, FP + .04) for a in (1, -1) for b in (1, -1)], Z, .014)
        w.beam((s * h, y + h, 3.36), (s * 1.34, y + h, 3.36), .12, .15, "orange2"); w.beam((s * h, y - h, 3.37), (s * 1.34, y - h, 3.37), .10, .12, "orange2")
        w.beam((s * h, y + h, 3.33), (s * h, 4.12, 3.33), .08, .10, "orange2"); w.beam((s * h, y - h, 3.37), (s * h, y + h, 3.37), .08, .10, "orange2")
        # A fore post comes down on this block when the mast stands up. A bronze plate takes the wear
        w.box((s * 1.0, py, 3.52), (.62, .21, .18), "dark2"); f.box((s * F.MAST["half"], py, (3.605 + pz) / 2), (.25, .18, pz - 3.605), "cast")
        for e in (1, -1): f.prism([(py - .10, 3.42), (py - .10, 3.60), (py + .10, 3.60), (py + .10, 3.42)], "x", s * 1.0 + e * .27, s * 1.0 + e * .295, "dark2")
        kit_bolts(small, [(s * v, py + e * .07, 3.61) for v in (1.04, 1.24) for e in (1, -1)], Z, .016)
        # Lower rails for the drive. They stand free at the edge of the pool and are held once more at the deck
        r = F.RAIL; q = y + r["low"]; w.box((s * r["x"], q, (FP + .10 + r["low_top"]) / 2), (.05, .085, r["low_top"] - FP - .10), "dark2"); w.box((s * .70, q, FP + .05), (.34, .16, .10), "dark2"); W.rack(k, s * r["x"], q - .05, FP + .16, r["low_top"] - .03)
        w.box((s * .69, q, 3.37), (.17, .075, .10), "orange2")
    x, yh, z = F.HOSE; p = Bit("Drive hose post", .003, 1); p.beam((x, y + h, 3.42), (x, 2.975, 3.42), .10, .10, "dark2"); p.box((x, 2.975, (3.38 + z + .06) / 2), (.06, .06, z + .06 - 3.38), "dark2"); p.box((x, yh, z), (.09, .11, .07), "dark2")


def hinge():
    """The cheeks that carry the mast, the girders and ring frames that take its load round the hull, the foot of each ram, and the rest at the stern where the mast lies in flight."""
    b, f, n = Bit("Mast cheeks", .010, 2), Bit("Mast cheek fittings", .004, 1), Bit("Mast cheek bolts", .001, 1); (py, pz), P = F.MAST["pivot"], F.RAMS; (by, bz) = P["base"]
    W.ring_frame(hull, .28, n, kit_bolts); W.ring_frame(hull, 3.31, n, kit_bolts)
    for s in (1, -1):
        W.cheek(b, f, n, kit_bolts, s, py, pz)
        b.box((s * 1.40, 1.77, 3.462), (.15, 3.24, .076), "dark2")                                                  # girder beside the hatch, from ring to ring. The rails fold down over it
        for y in (.28, 3.31): b.box((s * 1.71, y, 3.455), (.74, .30, .064), "dark2")
        # Foot of the ram: two lugs on a plate, the pin through them
        c = V((s * P["x"], by, bz)); b.box((c.x, by, 3.462), (.44, .60, .050), "dark2")
        for e in (1, -1):
            b.prism([(by - .25, 3.47), (by + .25, 3.47), (by + .13, bz)] + [(by + .13 * cos(a), bz + .13 * sin(a)) for a in np.linspace(0, pi, 9)[1:]], "x", c.x + e * .118, c.x + e * .160, "dark2")
            f.lathe(c + X * e * .160, X * e, [(.02, -.004), (.085, -.004), (.085, .016), (.055, .026), (.02, .026)], "cast", 28)
        f.cyl(c - X * .165, c + X * .165, .055, "chrome", 28); kit_bolts(n, [(c.x + a * .17, by + d * .27, 3.487) for a in (1, -1) for d in (1, 0, -1)], Z, .018)
    # The rest. Rubber takes the crown, horns keep it from sliding sideways
    y, z = F.MAST["rest"]; r, h = Bit("Mast rest", .012, 2), F.MAST["half"]
    r.box((0, y, z - .194), (2.30, .20, .18), "dark2")
    for s in (1, -1):
        r.beam((s * 1.55, y, 2.88), (s * 1.02, y, z - .24), .18, .18, "dark2", Y); r.box((s * 1.55, y, 2.915), (.42, .26, .05), "dark2"); kit_bolts(n, [(s * 1.55 + a * .16, y + e * .09, 2.94) for a in (1, -1) for e in (1, -1)], Z, .018)
        for e in (1, -1): r.slab([(s * 1.11, y + e * .088, z - .54), (s * .60, y + e * .088, z - .28), (s * .60, y + e * .088, z - .12), (s * 1.13, y + e * .088, z - .12)], .010 * e * s, "dark2")
        r.box((s * h, y, z - .050), (.34, .10, .10), "rubber"); r.box((s * h, y, z - .098), (.42, .16, .030), "dark2")
        r.prism([(s * 1.00, z - .11), (s * 1.10, z - .11), (s * 1.10, z + .10), (s * 1.06, z + .14), (s * 1.00, z + .02)], "y", y - .05, y + .05, "dark2")


def tower():
    """The mast, drawn upright. Two lengths of lattice bolted at the splice. Its aft side is open up to the fifth rung, so that it passes the arms and the drive when it lies down."""
    mast_frame(); hinge()
    M, y = F.MAST, F.YW; h, z0, z1, n = M["half"], M["foot"], M["top"], M["bays"]; (py, pz) = M["pivot"]
    u, g, k, small = Bit("Tower", .008, 2, "Tower"), Bit("Tower fittings", .004, 1, "Tower"), Bit("Upper rack teeth", 0, 1, "Tower"), Bit("Tower bolts", 0, 1, "Tower")
    C = [(h, y + h), (-h, y + h), (-h, y - h), (h, y - h)]; Z_ = [z0 + .06 + (z1 - z0 - .12) * i / n for i in range(n + 1)]; splice = (Z_[4] + Z_[5]) / 2
    sides, aft = ((3, 0), (2, 1), (0, 1)), ((3, 2),); near = kit.SLACK[0] < .06                                    # in the last level only the outline counts
    for i, c in enumerate(C):
        u.box((*c, (z0 + z1) / 2), (M["post"], M["post"], z1 - z0), "orange2")
        g.box((*c, splice), (.205, .205, .064), "dark2"); kit_bolts(small, [(c[0] + a * .088, c[1] + b * .088, splice + .032) for a in (1, -1) for b in (1, -1)], Z, .016)
    for i, face in enumerate(sides): lattice(u, C, Z_[0], Z_[-1], n, .078, "orange2", (face,), i)
    if near: lattice(u, C, Z_[5], Z_[-1], n - 5, .078, "orange2", aft)
    ends = []
    if kit.SLACK[0] < .03: W.gussets(u, ends, C, Z_, sides, .26, .063, .014, "orange2"); W.gussets(u, ends, C, Z_[5:], aft, .26, .063, .014, "orange2")
    for at, d in ends: kit_bolts(small, [at], d, .014)
    for s in (1, -1):
        # The aft posts carry the hinge and the push of the rams: doubled over their lower half, tapered where the doubler ends
        u.loft([[(s * h + a * q, y - h - .02 + b * v, z) for a, b in ((1, 1), (-1, 1), (-1, -1), (1, -1))] for z, q, v in ((3.70, .084, .084), (3.92, .12, .10), (7.98, .12, .10), (8.24, .084, .084))], "orange2")
        u.box((s * h, y + h, 3.70), (.30, .30, .12), "dark2")                                             # shoe of a fore post, over its pad
        if near: u.cyl((s * .72, py, pz), (s * 1.315, py, pz), .13, "chrome", 40); g.ring((s * .94, py, pz), X * s, .125, .235, -.01, .075, "dark2", 40); kit_bolts(small, [(s * 1.014, py + .185 * cos(a * tau / 8), pz + .185 * sin(a * tau / 8)) for a in range(8)], X * s, .020)
        # Eye of the ram, out on a box bracket beside the post
        ey, ez = F.RAMS["eye"]; x = F.RAMS["x"]
        for e in (1, -1): u.prism([(s * .90, ez - .42), (s * .90, ez + .42), (s * 1.63, ez + .095), (s * 1.63, ez - .095)], "y", ey + e * .052, ey + e * .078, "orange2")
        for e in (1, -1) if near else (): u.beam((s * .92, ey, ez + e * .405), (s * 1.62, ey, ez + e * .085), .16, .022, "orange2", Z)
        g.cyl((s * .72, ey, ez), (s * 1.70, ey, ez), .085, "dark2", 32); g.cyl((s * 1.69, ey, ez), (s * 1.965, ey, ez), .055, "chrome", 28); g.lathe((s * (x + .115), ey, ez), X * s, [(.05, 0), (.095, 0), (.095, .022), (.07, .034), (.02, .034)], "cast", 28)
        r = F.RAIL
        for e, v in ((r["up"], .05), (r["low"], -.05)) if near else ():
            u.box((s * r["x"], y + e, (r["mast"] + z1 - .10) / 2), (.05, .085, z1 - .10 - r["mast"]), "dark2"); W.rack(k, s * r["x"], y + e + v, r["mast"] + .01, r["teeth"])
            for z in Z_[1:-1]: u.box((s * .70, y + e, z), (.19, .070, .062), "orange2")
        v = V((s * .55, y - .5, z1 - .30)); g.box(v + V((s * .13, 0, .10)), (.34, .05, .05), "dark2"); g.box(v + V((s * .275, 0, .21)), (.05, .05, .26), "dark2"); lamp(g, v, (s * -.10, .1, -1), .10, "Tower", 420, 80)
        v = V((s * .98, y + .60, 9.40)); g.box(v + V((s * -.07, .09, .09)), (.14, .20, .05), "dark2"); lamp(g, v, (s * .5, .5, -1), .08, "Tower", 200, 90)
    crown(u, g, small, z1, h, y)
    # The rams: a barrel that turns about its foot, and a rod that slides out of it with its eye on the mast
    b, e = V((0, *F.RAMS["base"])), V((0, *F.RAMS["eye"])); d = (e - b).normalized()
    for name, s in (("starboard", 1), ("port", -1)):
        x = X * s * F.RAMS["x"]; W.mast_ram(Bit("Mast ram " + name, .004, 2, "Ram " + name), Bit("Mast rod " + name, .004, 1, "Ram rod " + name), kit_bolts, b + x, e + x, d, F.RAMS)


def crown(u, g, small, z, h, y):
    """Frame at the head, three wheels on one shaft in deep cheeks, the falls of rope down to the hoist block and the winch that pulls them."""
    o = h + .035; m = z + .06
    for s in (1, -1): u.box((s * o, y, m), (.17, 2 * o + .17, .14), "dark2"); u.box((0, y + s * o, m), (2 * o - .16, .17, .14), "dark2"); u.box((s * .40, y, m), (.10, 2 * o - .16, .13), "dark2")
    top = z + .56
    for s in (1, -1):
        u.prism([(y - .78, z + .10), (y + .78, z + .10), (y + .40, z + .80), (y + .30, z + .86), (y - .30, z + .86), (y - .40, z + .80)], "x", s * .375, s * .420, "orange2")
        for e in (1, -1): u.beam((s * .405, y + e * .76, z + .13), (s * .405, y + e * .37, z + .80), .11, .030, "orange2", X.cross(V((0, e * -.39, .67))))
        g.lathe((s * .418, y, top), X * s, [(.02, 0), (.17, 0), (.17, .038), (.158, .050), (.098, .050), (.098, .078), (.088, .088), (.02, .088)], "cast", 40); kit_bolts(small, [(s * .467, y + .13 * cos(a * tau / 6), top + .13 * sin(a * tau / 6)) for a in range(6)], X * s, .014)
    g.cyl((-.40, y, top), (.40, y, top), .06, "chrome", 28)
    wheel = [(.058, -.045), (.345, -.045), (.352, -.034), (.325, 0), (.352, .034), (.345, .045), (.058, .045)]           # solid discs: a web with a rim makes a hollow between two of them
    block = 8.96; q = Bit("Hoist lines", 0, 1, "Tower"); R = .338
    for x in (-.2, 0, .2):
        for c in (top, block): g.lathe((x, y, c), X, wheel, "cast", 48, True)
        for c in (top, block): g.cyl((x * .22, y, c), (x * .78, y, c), .15, "dark2", 32) if x else None
        for e in (1, -1):
            if x < .1 or e < 0: q.cyl((x, y + e * R, block), (x, y + e * R, top), .012, "bright", 8)
    g.cyl((.62, y + .70, z + .12), (.62, y + .70, z + .27), .07, "dark2", 24); g.lathe((.62, y + .70, z + .265), Z, [(.06, 0), (.06, .04), (.045, .05), (.045, .087), (.002, .103)], "red", 20)
    LAMPS.append(dict(name="Beacon", body="Tower", at=V((.62, y + .70, z + .40)), d=V((0, 0, 1)), power=8, size=170, r=.05, col=(1, .15, .06)))
    if kit.SLACK[0] > .06: return                                         # from so far nobody sees into the lattice
    # The hoist block runs between the rails of the drive and hangs parked above it
    for s in (1, -1):
        u.prism([(y - .30, block - .20), (y + .30, block - .20), (y + .30, block + .16), (y + .16, block + .30), (y - .16, block + .30), (y - .30, block + .16)], "x", s * .275, s * .315, "orange2")
        for e in (F.RAIL["up"], F.RAIL["low"]): g.box((s * .43, y + e * .93, block - .10), (.25, .10, .16), "dark2")
        g.cyl((s * .31, y, block), (s * .345, y, block), .085, "bright", 6)
    u.box((0, y, block - .235 - .16), (.66, .34, .09), "dark2"); g.cyl((-.30, y, block), (.30, y, block), .056, "chrome", 24)
    for s in (1, -1): u.box((s * .295, y, block - .27), (.045, .32, .18), "dark2")
    # Winch between the fore posts. The last fall runs onto its drum
    wy, wz = y + .585, 7.90; g.cyl((-.42, wy, wz), (.42, wy, wz), .10, "bright", 32)
    for s in (1, -1): g.cyl((s * .40, wy, wz), (s * .435, wy, wz), .165, "dark2", 40); u.box((s * .468, y + .66, wz + .03), (.076, .30, .30), "dark2"); u.beam((s * .47, y + h, wz + .30), (s * .47, y + h - .10, wz + .02), .06, .14, "dark2")
    for i in range(9): g.lathe((-.02 + i * .042, wy, wz), X, [(.095, -.019), (.119, -.012), (.119, .012), (.095, .019)], "bright", 32, True)
    g.cyl((-.50, wy, wz), (-.68, wy, wz), .115, "orange2", 32); g.cyl((-.68, wy, wz), (-.70, wy, wz), .085, "dark2", 32); u.beam((-.75, y + h, wz + .32), (.75, y + h, wz + .32), .078, .09, "orange2")
    q.cyl((.2, y + R, top), (.2, wy + .10, wz), .012, "bright", 8)


def drive():
    """Drawn with the lower tip of the quill at DRIVE.low, moved by the pose."""
    b, f, pn = Bit("Drive", .018, 3, "Drive"), Bit("Drive fittings", .004, 1, "Drive"), Bit("Pinions", .003, 1, "Drive"); q, y = F.DRIVE["low"], F.YW; z0, z1 = q + .28, q + 1.10
    b.box((0, y, (z0 + z1) / 2 + .08), (.62, .50, .58), "dark2"); b.box((0, y, z0 + .10), (.96, .30, .16), "dark2"); b.box((0, y, z1 - .09), (.96, .30, .14), "dark2")
    for s in (1, -1):
        b.box((s * .455, y, (z0 + z1) / 2), (.09, .30, z1 - z0), "dark2"); f.lathe((s * .31, y, (z0 + z1) / 2 + .10), X * s, [(.02, 0), (.15, 0), (.15, .05), (.12, .07), (.02, .07)], "orange2", 36)
        for e, m in ((F.RAIL["up"], 1), (F.RAIL["low"], -1)):                    # pinions and shoes, one set for each rail
            for z in (z0 + .10, z1 - .09): b.box((s * .505, y + e * .62, z), (.045, .28, .13), "dark2"); pn.cyl((s * .510, y + e + m * .098, z), (s * .606, y + e + m * .098, z), .036, "orange2", 18); b.box((s * .513, y + e + m * .055, z), (.03, .16, .12), "dark2")
    f.lathe((0, y, 0), Z, [(.02, q), (.043, q), (.050, q + .07), (.062, q + .08), (.062, q + .20), (.10, q + .22), (.10, q + .30), (.02, q + .30)], "bright", 36)
    # Split bearing carrier and collet on the moving quill, clear of
    # both string clamps even with the drive at its bottom stop.
    f.ring((0, y, q), Z, .061, .077, .119, .161, "dark2", 36)
    f.ring((0, y, q), Z, .074, .152, .269, .310, "orange2", 40)
    kit_bolts(f, [(.126 * cos(a * pi / 3), y + .126 * sin(a * pi / 3), q + .270) for a in range(6)], -Z, .016)
    for s in (-1, 1):
        n = s * Y; face = V((0, y + .248 * s, (z0 + z1) / 2 + .080))
        f.lathe(face, n, [(.035, -.016), (.195, -.016), (.195, .009), (.171, .026), (.126, .026), (.11, .042), (.01, .042)], "cast", 40)
        f.ring(face, n, .121, .134, .020, .032, "orange2", 40)
        kit_bolts(f, [face + n * .025 + .152 * (X * cos(i * pi / 4) + Z * sin(i * pi / 4)) for i in range(8)], n, .013)
    f.lathe((0, y, 0), Z, [(.02, z1 - .02), (.12, z1 - .02), (.12, z1 + .04), (.07, z1 + .07), (.07, z1 + .12), (.02, z1 + .12)], "bright", 32); f.tube([(0, y, z1 + .06), (0, y, z1 + .15), (-.12, y + .08, z1 + .21), (-.32, y + .32, z1 + .20)], .040, "bright", 14, 5)
    f.lathe((-.31, y + .31, z1 + .20), (-.55, .75, -.25), [(.052, 0), (.052, .05), (.03, .05), (.03, 0)], "orange2", 20, True)


def pipe(p, x, y, z, seg=20):
    """One length. Flush all the way: nothing stands out at the joints, so the seal and the clamp close on it anywhere."""
    R, l = F.PIPE["r"], F.PIPE["l"]
    if kit.SLACK[0] > .03: p.cyl((x, y, z), (x, y, z + l), R, "pipe", seg); return
    p.cyl((x, y, z + .17), (x, y, z + l - .17), R, "pipe", seg)
    for a, b in ((z, z + .17), (z + l - .17, z + l)): p.lathe((x, y, a), Z, [(F.PIPE["bore"], .0), (R - .003, 0), (R, .004), (R, b - a - .004), (R - .003, b - a), (F.PIPE["bore"], b - a)], "bright", seg, True)


def cutter(q, o_, a, u, w):
    """110 mm across, the one size this ship uses. It passes the seal, the clamp and the tong."""
    n, r = F.PIPE["r"], F.HEAD["r"]
    q.lathe(o_, a, [(.004, 0), (.030, .008), (.040, .045), (r - .004, .10), (r - .004, .19), (n, .215), (n, .24)], "cast", 40)
    for k in range(5):
        an = k * tau / 5; d = u * cos(an) + w * sin(an); t = a.cross(d) * .0075
        q.loft([[o_ + d * e + a * h - t for e, h in ((.008, -.004), (.036, .000), (r - .003, .085), (r, .10), (r, .185), (.03, .19), (.02, .03))], [o_ + d * e + a * h + t for e, h in ((.008, -.004), (.036, .000), (r - .003, .085), (r, .10), (r, .185), (.03, .19), (.02, .03))]], "orange2")
        for e, h in ((.020, .000), (.033, .012), (.044, .050), (r - .002, .10), (r - .001, .14)): q.cyl(o_ + d * e + a * h - t * 1.35, o_ + d * e + a * h - t * .2, .006, "chrome", 10)


def bit(at): cutter(Bit("Cutter", .002, 1), V(at), Z, X, Y)


def head(at, body="Hull", axis=Z, name="Drill head", l=None):
    """Cutter, screen, pump and motor in one piece as long as a pipe. The motor sits right above the cutter, so the pipe only
    holds the head and carries its power. The necks are where an arm takes it."""
    l = l or F.PIPE["l"]; p, q = Bit(name, .002, 1, body), Bit(name + " cutter", .002, 1, body); o_, a = V(at), V(axis).normalized(); u, w = kit.frame(a); n, r = F.PIPE["r"], F.HEAD["r"]
    cutter(q, o_ + a * .008, a, u, w)
    p.lathe(o_, a, [(.02, .24), (.040, .24), (.040, .39), (n, .40), (n, .74), (.052, .75), (.052, 1.18), (n, 1.19), (n, 1.42), (.053, 1.43), (.053, 2.47), (n, 2.49), (n, 2.83), (.052, 2.84), (.052, 3.05), (n, 3.07), (n, l), (.02, l)], "bright", 40)
    for i in range(14): an = i * tau / 14; d = u * cos(an) + w * sin(an); p.beam(o_ + d * .044 + a * .25, o_ + d * .044 + a * .39, .008, .012, "dark2", d)                  # the screen where the liquid goes in
    for h in (.245, .39): p.ring(o_, a, .040, .0525, h - .010, h + .010, "dark2", 40)
    for h, g in ((.80, .06), (1.52, .10), (2.40, .10)): p.ring(o_, a, .050, .0545, h - g / 2, h + g / 2, "orange2", 40)
    for i in range(8): p.ring(o_, a, .050, .0538, 1.66 + i * .085, 1.69 + i * .085, "dark2", 40)


def star(s, w=.0476, seg=8):
    """Outline of a drum plate: 26 places open outward, every second one reaches in to the inner ring."""
    P = []; Ro = .490; g = F.gate(s); (R0, n), (R1, _) = F.DRUM["rings"]; cx, cy = s * F.DRUM["x"], F.DRUM["y"]
    for k in range(n):
        a = g + tau * k / n; u, t = V((cos(a), sin(a), 0)), V((-sin(a), cos(a), 0)); r = R1 if k % 2 == 0 else R0; e = (Ro ** 2 - w ** 2) ** .5
        L = [u * e - t * w] + [u * (r - w * sin(pi * i / seg)) - t * w * cos(pi * i / seg) for i in range(seg + 1)] + [u * e + t * w]
        P += [(cx + q.x, cy + q.y) for q in L]
    return P


def drums(left=F.PIPES):
    """Two round magazines. left is how many lengths have not gone down the hole yet; spare: the working head is home too."""
    D = F.DRUM; z0, z1 = D["z"]; what = F.contents(left)
    for s in (1, -1):
        nm = "Drum starboard" if s > 0 else "Drum port"; w, f, p, q_ = Bit(nm + " cage", .008, 2), Bit(nm + " hoops", .003, 1), Bit(nm + " pipe", 0, 1, nm), Bit(nm, 0, 1, nm); c = V((s * D["x"], D["y"], 0)); g = F.gate(s)
        w.lathe(c, Z, [(.02, z0 - .10), (D["r"] - .02, z0 - .10), (D["r"], z0 - .08), (D["r"], z0 + .065), (.502, z0 + .065), (.502, z0), (.02, z0)], "orange2", 72)            # pan with a lip: a pipe has to be lifted over it
        q_.lathe(c, Z, [(.02, z0 + .003), (.488, z0 + .003), (.488, z0 + .021), (.02, z0 + .021)], "dark2", 72); q_.cyl(c + Z * (z0 + .02), c + Z * (z1 - .023), .070, "dark2", 28)
        for z, t in ((z0 + .021, .026), (z0 + 1.34, .040), (z0 + 3.40, .040)): q_.prism(star(s), "z", z, z + t, "cast")                       # it stands in the lowest plate and leans in the two above
        w.lathe(c, Z, [(.02, z1 - .02), (D["r"], z1 - .02), (D["r"], z1 + .05), (D["r"] - .10, z1 + .10), (.02, z1 + .12)], "orange2", 72)
        W.lid_ribs(Bit("Drum lid ribs", .003, 1), c, D["r"], z1)
        for z in (z0 + .45, z0 + 1.70, z0 + 2.62):                                     # hoops with a gap at the gate
            a0, k = g + .30, 60; f.tube([c + V((cos(a0 + i * (tau - .60) / k), sin(a0 + i * (tau - .60) / k), 0)) * (D["r"] - .012) + Z * z for i in range(k + 1)], .015, "orange2", 8, 0)
        if kit.SLACK[0] > .06: w.cyl(c + Z * z0, c + Z * z1, .45, "pipe", 12)                                     # from so far one sees a bundle, not pipes
        for a in range(6): u = V((cos(g + (a + .5) * tau / 6), sin(g + (a + .5) * tau / 6), 0)); w.cyl(c + u * (D["r"] - .012) + Z * z0, c + u * (D["r"] - .012) + Z * z1, .015, "orange2", 12)
        for ring, k, hd in what[s]:
            x, y = F.slot(s, ring, k)
            if hd: head((x, y, F.SIT), nm, name="Spare drill head")
            else: pipe(p, x, y, F.SIT)
    b = Bit("Drum feet", .008, 2)
    for s in (1, -1): b.box((s * D["x"], D["y"], F.FP + .051), (.66, .30, .102), "dark2"); b.beam((0, .30, z1 + .035), (s * .34, .52, z1 + .035), .12, .08, "orange2")
    b.box((0, .30, (F.FP + z1 + .10) / 2), (.13, .13, z1 + .10 - F.FP), "orange2"); b.box((0, .30, F.FP + .02), (.24, .20, .04), "dark2"); b.box((0, .20, 3.38), (.13, .16, .12), "orange2")     # one post between the drums carries their heads and both arms
    b.prism([(-.42, .34), (.42, .34), (.34, 1.20), (.40, 1.38), (-.40, 1.38), (-.34, 1.20)], "z", z1 + .055, z1 + .085, "orange2")   # roof between the two heads, out over the end of the hood


def arms():
    """One arm for each drum. While one hands a pipe to the well, the other fetches the next. Drawn pointing ahead, drawn in.
    Each arm is a bar that slides beside its mast; the two work at different heights, so they pass each other."""
    A = F.ARM; y, H = A["y"], A["hold"]; f = Bit("Arm masts", .006, 2); f.box((0, .98, 3.30), (.10, 1.28, .11), "orange2")
    for i, s in enumerate((1, -1)):
        n = "starboard" if s > 0 else "port"; x = s * A["x"]; f.cyl((x, y, F.FP), (x, y, A["top"]), .044, "dark2", 28); f.box((x, y, F.FP + .025), (.17, .17, .05), "dark2"); f.beam((0, 1.56, 3.30), (x, y, 3.30), .07, .09, "orange2")
        b, h = Bit("Arm " + n, .006, 2, "Arm " + n), Bit("Arm hand " + n, .003, 1, "Arm hand " + n); o_ = x + s * .087
        for z in A["z"][i]:
            b.ring((x, y, z), Z, .046, .080, -.09, .09, "orange2", 32)
            for e in (1, -1): b.box((o_ + e * .034, y + .085, z), (.018, .37, .100), "orange2"); b.box((o_, y + .085, z + e * .043), (.055, .37, .014), "orange2")          # sleeve with a real slot
            h.box((o_, y + .04, z), (.044, .48, .066), "bright"); h.box((x + s * .026, y + H - .078, z), (.165, .030, .080), "dark2")
            for q in (1, -1): h.box((x + q * .0512, y + H - .022, z), (.0085, .10, .066), "orange2"); h.box((x + q * .046, y + H + .032, z), (.016, .010, .066), "dark2")
        b.box((o_ + s * .054, y + .16, sum(A["z"][i]) / 2), (.026, .06, A["z"][i][1] - A["z"][i][0] + .10), "orange2")


def well():
    """Seal, two shut-off valves, clamp and tong in one stack. It slides on the aft tower legs and presses itself to the ground.
    Everything is bored for the 110 mm drill head; three jaws close on the pipe."""
    b, f = Bit("Well stack", .012, 3, "Well"), Bit("Well fittings", .004, 1, "Well"); y, B = F.YW, F.WELL["bore"]; o_ = V((0, y, 0))
    b.lathe(o_, Z, [(.10, .06), (.50, .06), (F.WELL["skirt"], .02), (F.WELL["skirt"], .10), (.50, .16), (.24, .26), (.24, .34), (.10, .34)], "orange2", 72, True); b.lathe(o_, Z, [(.44, -.05), (.52, -.05), (.545, .0), (.545, .04), (.42, .07)], "rubber", 72, True)
    b.lathe(o_, Z, [(.09, .30), (.155, .30), (.155, 1.30), (.09, 1.30)], "bright", 40, True)
    for z in (.36, .56, .92, 1.12): f.lathe((0, y, z), Z, [(.15, -.025), (.235, -.025), (.235, .025), (.15, .025)], "dark2", 40, True); kit_bolts(f, [(.20 * cos(a * tau / 10), y + .20 * sin(a * tau / 10), z + .025) for a in range(10)], Z, .016)
    for k, z in ((0, .465), (1, 1.02)):                                                 # shut-off valves, one below and one above the outlets
        a = V((.7071, -.7071 if k else .7071, 0)); g = V((-a.y, a.x, 0)); R = Matrix((a, g, Z)).transposed()
        b.box((0, y, z), (.44, .26, .15), "teal2", R)
        for s in (1, -1): f.lathe(V((0, y, z)) + a * s * .22, a * s, [(.02, 0), (.075, 0), (.075, .13), (.055, .15), (.02, .15)], "dark2", 32)
    f.lathe((0, y + .15, .74), Y, [(.02, 0), (.06, 0), (.06, .08), (.10, .08), (.10, .12), (.02, .12)], "orange2", 28)          # where the liquid leaves
    f.lathe((.14, y, F.CHUTE["z"]), X, [(.02, 0), (.085, 0), (.085, .07), (.115, .07), (.115, .10), (.02, .10)], "orange2", 32)       # where the broken rock leaves
    # Clamp and tong at the driller's knee
    b.lathe(o_, Z, [(B + .004, 1.22), (.27, 1.22), (.29, 1.25), (.29, 1.35), (.26, 1.38), (B + .004, 1.38)], "dark2", 56, True); b.lathe(o_, Z, [(B, 1.38), (.20, 1.38), (.20, 1.46), (.18, 1.48), (B, 1.48)], "orange2", 56, True)
    for i in range(3):
        a = i * tau / 3 + pi / 2; u = V((cos(a), sin(a), 0)); R = Matrix.Rotation(a, 3, "Z"); j = Bit("Jaws", .003, 1, f"Jaw {i + 1}"); f.box(o_ + Z * 1.485 + u * .150, (.09, .085, .02), "dark2", R)
        j.box(o_ + Z * 1.525 + u * (F.PIPE["r"] + .002 + .0375), (.075, .052, .055), "bright", R); j.box(o_ + Z * 1.525 + u * .155, (.09, .040, .040), "dark2", R)
    h = F.LOWER["half"]; q = y - h
    for s in (1, -1):                                                                   # four plates round each aft leg of the tower
        for e in (1, -1): b.box((s * h + e * .078, q, 1.60), (.030, .186, .26), "orange2"); b.box((s * h, q + e * .078, 1.60), (.126, .030, .26), "orange2")
        P = [(s * (h - .08), q, 1.56), (s * .50, q, 1.56), (s * .40, 1.82, 1.56), (s * .15, 2.165, 1.33)]         # in through the open aft side: the lowered tower passes it
        for a, c_ in zip(P, P[1:]): b.beam(a, c_, .065, .10, "orange2")
    Bit("Well hose", 0, 1, "Well hose").tube([(0, y + .27, .74), (.05, y + .38, .76), (.32, y + .48, .98), (.60, y + .42, 1.44), (.80, y + .27, 1.72), (.96, y + .05, 1.77), (GLASS.x, GLASS.y + .05, 1.68), (GLASS.x, GLASS.y, 1.55)], .058, "rubber", 18, 10)
    # The riser: glass at eye height, seen from the driller's stand and from the drill seat
    f, r = Bit("Riser", .004, 1), Bit("Riser flow", 0); x, y_ = GLASS.x, GLASS.y; f.box((x, y_, F.FP + .02), (.26, .26, .04), "dark2"); f.lathe((x, y_, F.FP + .04), Z, [(.02, 0), (.085, 0), (.085, .16), (.06, .19), (.06, .34), (.02, .34)], "orange2", 32)
    sight(f, r, (x, y_, 1.80), (x, y_, 2.92)); f.tube([(x, y_, 2.94), (x, y_, 3.10), (x + .10, y_ - .06, 3.22), (1.29, y_ - .20, 3.25), (1.37, y_ - .36, 3.25), (1.37, .16, 3.25)], .058, "bright", 16, 0)
    for q in (.7, 1.55): f.box((1.37, q, 3.31), (.05, .05, .05), "dark2"); f.ring((1.37, q, 3.25), Y, .056, .074, -.03, .03, "dark2", 24)


GLASS = V((1.045, 2.03, 0))


def stowed_hose():
    """For flight the hose comes off the well and hangs on the wall. The game shows this one or the other."""
    k = Bit("Well hose stowed", 0, 1, "Well hose stowed"); [k.lathe((1.86, .245 + .045 * i, 2.35), Y, [(.27 + .02 * (i % 2) + .055 * cos(w * tau / 10), .055 * sin(w * tau / 10)) for w in range(10)], "rubber", 48, True) for i in range(3)]; k.cyl((1.86, .19, 2.57), (1.86, .42, 2.57), .035, "dark2", 14)


def chute():
    """The broken rock comes up round the pipe and leaves the seal here. It lands on a heap that grows while the drill runs."""
    C = F.CHUTE; y, z = F.YW, C["z"]; b = Bit("Chute", .004, 2, "Chute"); x0, x1 = C["x"]; f = Bit("Chute brackets", .005, 1)
    b.ring((0, y, z), X, .074, .085, x0, x1 - .28, "orange2", 40); b.ring((0, y, z), X, .074, .115, x0, x0 + .035, "dark2", 40)
    b.tube([(x1 - .29, y, z), (x1 - .16, y, z - .01), (x1 - .05, y, z - .09), (x1 - .02, y, z - .22)], .090, "orange2", 28, 6); b.lathe((x1 - .02, y, z - .20), -Z, [(.02, 0), (.10, 0), (.11, .05), (.10, .05), (.085, .02), (.02, .02)], "dark2", 36)
    for i, x in enumerate(C["links"]):
        l = Bit(f"Chute link {i + 1}", .004, 2, f"Chute link {i + 1}"); b.ring((x, y, z), X, .084, .100, -.035, .035, "dark2", 36); f.box((x, y, C["pivot"] + .043), (.10, .30, .066), "dark2")
        for e in (1, -1): l.beam((x, y + e * .118, z), (x, y + e * .118, C["pivot"]), .05, .022, "bright", Y); b.cyl((x, y + e * .09, z), (x, y + e * .135, z), .018, "dark2", 14); f.cyl((x, y + e * .10, C["pivot"]), (x, y + e * .145, C["pivot"]), .018, "dark2", 14); f.box((x, y + e * .143, C["pivot"] + .02), (.06, .018, .07), "dark2")


def belly_doors():
    f = Bit("Hatch rails", .006, 2); z = F.BELLY["z"]; y, h = F.YW, F.POOL["half"]
    for s, n in ((1, "Hatch fore"), (-1, "Hatch aft")):
        b = Bit(n, .010, 2, n); b.box((0, y + s * (h / 2 + .015), z - .025), (2 * h + .14, h + .025, .04), "dark2")
        for q in (-.45, 0, .45): b.box((q, y + s * (h / 2 + .015), z - .052), (.06, h - .10, .024), "orange2")
    # Two lamps on feet beside the rails: the port one shines on the hole, the starboard one on the heap under the chute
    for s in (1, -1):
        at = V((s * 1.22, y + s * 1.18, 1.10)); f.box((at.x, at.y, z + .012), (.20, .20, .03), "dark2"); f.beam(at + V((0, 0, .03)), (at.x, at.y, z + .01), .05, .05, "dark2", Y); lamp(f, at, (.75, .72, -1.0) if s < 0 else (.62, -1.05, -.90), .075, "Bore", 130, 115)
    for s in (1, -1): x = s * (h + .125); f.box((x, y, z + .008), (.05, 3.18, .05), "bright"); f.box((x + s * .018, y, z - .025), (.02, 3.18, .08), "dark2"); f.box((x - s * .012, y, z - .062), (.055, 3.18, .014), "dark2")


def lockers():
    """A hose on its reel and two couplings in each side, at the height of a hand."""
    K = F.LOCKER; y0, y1, z0, z1 = K["y"] - K["hy"], K["y"] + K["hy"], K["z"] - K["hz"], K["z"] + K["hz"]; ins = lambda X, Y, Z: hull.inside(X, Y, Z, .022)
    for s in (1, -1):
        a = ((K["back"], 2.70), (-2.70, -K["back"]))[s < 0]; m = ("liner2", "liner2"); nm = "Hose locker"
        # Two millimetres clear of the rim of the opening, or both fight for the same plane
        for z in (z0 - .032, z1 + .002): wall("z", z, z + .03, a, (y0 - .032, y1 + .032), [ins], m, name=nm)
        for y in (y0 - .032, y1 + .002): wall("y", y, y + .03, a, (z0 - .032, z1 + .032), [ins], m, name=nm)
        wall("x", s * K["back"] - .015, s * K["back"] + .015, (y0 - .032, y1 + .032), (z0 - .032, z1 + .032), [ins], m, name=nm)
        b, f, r, h = Bit("Hose reel", .006, 2), Bit("Hose fittings", .004, 1), Bit("Hose marks", 0), Bit("Delivery hose", 0)
        c = V((s * 1.96, -1.33, 1.63)); b.cyl(c - X * .25, c + X * .25, .16, "dark2", 32)
        for q in (-.23, .23): b.ring(c + X * q, X, .10, .40, -.012, .012, "orange2", 64)
        for a_ in range(6): u = V((0, cos(a_ * tau / 6), sin(a_ * tau / 6))); f.beam(c + X * s * .245 + u * .10, c + X * s * .245 + u * .37, .05, .016, "dark2", X)
        for k in range(4):
            for q in range(2): h.lathe(c + X * (-.162 + .108 * k), X, [(.212 + .108 * q + .054 * cos(w * tau / 12), .054 * sin(w * tau / 12)) for w in range(12)], "hoseblack", 56, True)
        for q in (-.31, .31): f.beam(c + X * q + V((0, -.26, z0 - c.z)), c + X * q, .05, .03, "dark2", X); f.beam(c + X * q + V((0, .26, z0 - c.z)), c + X * q, .05, .03, "dark2", X); f.cyl(c + X * q - X * .02, c + X * q + X * .02, .06, "dark2", 24)
        zc = K["couple"]; b.box((s * 2.13, -.50, 1.40), (.05, .62, .52), "dark2"); b.box((s * 1.86, -.50, 1.40), (.50, .50, .30), "dark2")
        for y, m in ((-.66, "orange2"), (-.34, "bright")):
            g = V((s * 2.155, y, zc)); f.lathe(g, X * s, [(.02, 0), (.115, 0), (.115, .025), (.075, .035), (.075, .10), (.102, .10), (.102, .17), (.060, .17), (.060, .13), (.02, .13)], m, 40)
            w = V((s * 2.185, y, zc + .21)); f.cyl(w - X * s * .03, w + X * s * .035, .014, "bright", 14); f.lathe(w + X * s * .03, X * s, [(.066 + .010 * cos(q * tau / 8), .010 * sin(q * tau / 8)) for q in range(8)], m, 36, True); [f.beam(w + X * s * .03 - V((0, cos(q), sin(q))) * .062, w + X * s * .03 + V((0, cos(q), sin(q))) * .062, .010, .010, "bright") for q in (0, pi / 2)]
        e = V((s * 2.23, -.66, zc)); h.tube([c + V((s * .16, .20, -.27)), c + V((s * .26, .34, -.33)), e + V((s * .10, -.20, -.14)), e + V((s * .17, -.02, -.03)), e + V((s * .09, 0, 0))], .054, "hoseblack", 16, 10); f.cyl(e + X * s * .02, e + X * s * .11, .072, "orange2", 28)


def ladder():
    """Rungs beside the well, a lower piece that slides down, hoops to pull yourself up by, and a rail that folds flat for flight."""
    K = F.LADDER; y, hw = K["y"], K["half"]
    for nm, s in (("starboard", 1), ("port", -1)):
        f, b = Bit("Rungs", .003, 1), Bit("Ladder " + nm, .003, 1, "Ladder " + nm); xl = s * (2.64 + .175)
        for z in K["rungs"]:
            for e in (1, -1):
                foot = (s * hull.half(y + e * hw, z), y + e * hw, z)
                f.lathe(foot, s * X, [(.013, -.024), (.043, -.024), (.043, .008), (.023, .023), (.013, .023)], "dark2", 18, True)
            x = s * hull.half(y, z); f.tube([(x - s * .03, y - hw, z), (x + s * .115, y - hw, z), (x + s * .130, y - hw + .02, z), (x + s * .130, y + hw - .02, z), (x + s * .115, y + hw, z), (x - s * .03, y + hw, z)], .014, "bright", 12, 0)
        for e in (1, -1):
            b.cyl((xl, y + e * .235, .24), (xl, y + e * .235, 1.98), .017, "bright", 16); b.cyl((xl, y + e * .235, .20), (xl, y + e * .235, .25), .026, "rubber", 16)
            for z in (1.66, 1.90): x = s * hull.half(y, z); f.box(((x - s * .02 + xl - s * .0185) / 2, y + e * .235, z), (abs(xl - x) + .0015, .018, .05), "dark2")
            f.tube([(s * 2.36, y + e * .32, 3.33), (s * 2.36, y + e * .32, 4.10), (s * 2.32, y + e * .32, 4.18), (s * 2.18, y + e * .32, 4.18), (s * 2.12, y + e * .32, 4.10), (s * 2.12, y + e * .32, 3.38)], .018, "bright", 12, 4)
        for z in K["drop"]: b.cyl((xl, y - .235, z), (xl, y + .235, z), .013, "bright", 14)
        x, z, a, c, zf = 2.14, 3.53, 2.15, 3.45, 3.38; g = Bit("Rail " + nm, .003, 1, "Rail " + nm); k = 3
        for i in range(k): yy = a + (c - a) * i / (k - 1); g.cyl((s * x, yy, z), (s * x, yy, z + .75), .016, "bright", 14); f.box((s * (x + .035), yy, (zf + z + .02) / 2), (.035, .07, z + .02 - zf), "dark2"); f.cyl((s * (x + .055), yy, z), (s * (x - .010), yy, z), .010, "bright", 12)
        for h in (.40, .75): g.tube([(s * x, a, z + h), (s * x, c, z + h)], .016 if h > .5 else .010, "bright", 14, 0)


def stair():
    """Folds up against the hull and over the door. Drawn down."""
    b, f = Bit("Stair", .006, 2, "Stair"), Bit("Stair small", .003, 1, "Stair"); A = F.AIRSTAIR; y, h = F.OUTER["y"], A["half"]; x0, z0 = A["x"] + .02, A["top"] - .04; n = 5; x1 = x0 + A["run"]
    for s in (1, -1):
        q = y + s * h; b.beam((x0, q, z0 - .02), (x1, q, .10), .045, .15, "dark2"); b.beam((x1 - .05, q, .17), (x1 + .10, q, .035), .045, .07, "dark2")
    for i in range(n): k = (i + .55) / n; x, z = x0 + (x1 - x0) * k, z0 + (.10 - z0) * k; b.box((x, y, z + .015), (.28, 2 * h - .04, .035), "deckgrip"); f.box((x + .138, y, z + .022), (.012, 2 * h - .04, .045), "orange2")
    c = Bit("Stair hinge", .006, 2); c.cyl((x0 - .02, y - h - .05, z0), (x0 - .02, y + h + .05, z0), .030, "bright", 18); c.box((x0 - .33, y, z0 - .045), (.70, .84, .05), "dark2")
    for s in (-1, 1):
        hub = V((x0 - .02, y + h * s, z0))
        c.ring(hub, Y * s, .031, .067, -.035, .037, "dark2", 28)
        c.cyl(hub + Y * s * .036, hub + Y * s * .058, .044, "bright", 6)
        c.prism([(x0 - .21, z0 - .063), (x0 - .21, z0 - .031), (x0 - .08, z0 + .037),
                 (x0 - .03, z0 + .044), (x0 - .014, z0 - .069)], "y", hub.y - .025, hub.y + .025, "dark2")
    for q in (y - .64,): xx = hull.half(q, 1.9) + .05; f3 = Bit("Grab rail", .003, 1); f3.tube([(xx - .05, q, 1.45), (xx + .02, q, 1.47), (xx + .02, q, 2.45), (xx - .05, q, 2.47)], .016, "orange2", 10, 3)
    f2 = Bit("Door lamp", .004, 1); lamp(f2, (hull.half(4.40, 2.95) + .03, 4.40, 2.95), (.75, .55, -1), .06, "Door", 45, 110)


def all_of():
    """Everything outside. The drums hold no pipe, the hole has none, and the hose of the drive is missing: the game draws those as the work goes on."""
    skins(); deck(); hood(); stern(); legs(); engines(); tanks(); separator(); pumps(); tower(); drive(); drums(0); arms(); well(); stowed_hose(); chute(); belly_doors(); lockers(); ladder(); stair()
