"""Turnstone in numbers. No Blender here: model, checks and note all read this one file.
Metres, +X starboard, +Y ahead, +Z up, level parked ground at Z = 0. `python3 facts.py` prints the balance."""
from math import atan2, ceil, cos, degrees, hypot, pi, radians, sin, sqrt

YW = 2.35                                   # the well: middle of the four feet and close to the centre of mass
F1, FP, F2, F3 = 1.22, 1.40, 2.50, 3.50     # lower floor, drill room floor (the waist lifts it one step), cab floor, loft floor
CEIL, DECK = 3.40, 3.46                     # ceiling of the lower rooms, deck above them. Under the doors of the lower rooms 2.15 m stay free, so there is no room for more than a plate between the two
AFTDECK = 2.90
SKIN = .13                                  # hull skin to room lining

# y, middle height, half width, height above and below it, squareness above and below. The belly rises between the legs
HULL = [(10.45, 2.05, .45, .30, .30, 3, 3), (10.25, 2.05, 1.75, .62, .62, 3.4, 3.4), (9.2, 2.08, 2.25, .92, .92, 4, 4), (7.6, 2.12, 2.50, 1.13, 1.09, 5, 5),
        (6.6, 2.15, 2.60, 1.29, 1.13, 6, 6), (5.0, 2.15, 2.64, 1.31, 1.12, 6.5, 6.5), (4.55, 2.15, 2.64, 1.31, 1.07, 6.5, 6.5), (3.98, 2.15, 2.64, 1.31, .92, 6.5, 6.5), (3.6, 2.15, 2.64, 1.31, .92, 6.5, 6.5), (2.35, 2.15, 2.64, 1.31, .92, 6.5, 6.5), (1.1, 2.15, 2.64, 1.31, .92, 6.5, 6.5), (.72, 2.15, 2.64, 1.31, .92, 6.5, 6.5), (.15, 2.15, 2.64, 1.31, 1.08, 6.5, 6.5), (-.3, 2.15, 2.64, 1.26, 1.17, 6.5, 6.5),
        (-1.2, 2.13, 2.64, .90, 1.21, 6, 6), (-2.0, 2.12, 2.64, .78, 1.21, 5.5, 6), (-5.4, 2.11, 2.62, .78, 1.19, 5, 6), (-7.5, 2.10, 2.60, .78, 1.05, 5, 5), (-9.4, 2.18, 2.2, .64, .80, 4, 4), (-10.0, 2.22, .5, .38, .42, 3, 3)]
HOUSE = [(11.3, 3.0, .5, .3, .5, 3, 3), (11.15, 3.0, 1.35, .75, .75, 3.4, 3.4), (10.5, 3.1, 1.85, 1.35, .90, 3.6, 4), (9.6, 3.15, 2.0, 1.85, .95, 3.8, 4), (7.6, 3.15, 2.05, 1.98, .95, 4, 4),
         (5.6, 3.12, 2.03, 1.97, .95, 4.4, 4.4), (4.86, 3.10, 1.99, 1.90, .90, 5, 5), (4.67, 3.10, 1.88, 1.78, .80, 5, 5), (4.62, 3.10, 1.70, 1.60, .60, 5, 5)]

# Rooms: x and y limits
POOLROOM = dict(y=(.20, 4.10))
POOL = dict(half=.74, belly=1.23)                                          # square opening through the floor
HATCH = dict(x=1.30, y=(.18, 4.62))                                        # opening in the deck above it
SLOPE = ((4.10, 3.44), (4.60, 3.60))                                       # roof from the front of the hatch up to the window of the loft
# Bellows over the well for flight and rain, from the house aft to the pipe drums. Drawn shut. Before the mast stands up it packs against
# the house: there it stays out of the arc of the mast's foot, and the driller looks through its arch. Under the crown the hose post needs
# 4.91, above it the mast lies at 5.81. foot: lower edge, on the coaming. packed: share of its length
HOOD = dict(y=(1.33, 4.54), x=1.28, foot=3.675, shoulder=4.66, r=.30, crown=5.07, fold=.07, pleats=13, packed=.075)
LOCK = dict(x=(.33, 2.51), y=(4.18, 6.66))
SHOP = dict(x=(-2.51, .27), y=(4.18, 6.66))
STAIRS = dict(x=(-1.86, -1.02), y=5.70, run=.25, n=6)
LOFT = dict(x=(-.98, 1.95), y=(4.75, 6.70))
STEPS = dict(x=(-.62, .24), y=(5.98, 6.70), n=4)
WC = dict(x=(.72, 1.95), y=(6.70, 7.84))
OUTER = dict(y=5.05, z=2.3035, hy=.50, hz=1.0715, out=.21, rise=.05, slide=1.14)         # crew door, plug type: out and up, then ahead. Its head lies in the shoulder of the hull, so it has to rise to come free
POOLDOOR = dict(x=(1.24, 2.02), top=3.375, slide=-.84)                     # beside the hatch, where the ceiling is high. Its leaf hangs in the lock
LANDING = dict(x=(1.18, 2.10), y=(3.56, 4.10), z=1.27)                     # the floor of the drill room is low before it, for head room
SHOPDOOR = dict(y=(4.52, 5.32), top=3.375, slide=.86)
WCDOOR = dict(x=(.76, 1.42), top=4.68)
# A short transverse pull keeps the whole 660 mm doorway and a standing pilot clear.
STORE = dict(name="Stores drawer", front=1.612, back=1.864, y=(6.845, 7.704),
             z=(F2 + .51, F2 + 1.05), travel=.176, ends=(6.797, 7.752), top=F2 + 1.108)
BASIN = dict(x=(.74, 1.18), y=(6.765, 7.13), top=.86, bowl=(.96, 6.955), spout=.985)          # ahead of whoever comes in
AIRSTAIR = dict(half=.40, top=F1, x=2.86, run=1.32)                        # hinged at the sill, folds up over the door
LADDER = dict(y=3.86, half=.19, up=.86, rungs=(1.55, 1.85, 2.15, 2.45, 2.75, 3.03), drop=(.35, .65, .95, 1.25))
LOCKER = dict(y=-.95, z=1.62, hy=.80, hz=.50, back=1.58, couple=1.32)      # hose locker in each side, a hand's height above the ground
SEAT, EYE = (0.0, 9.30), (0.0, 9.45, F2 + 1.24)
SCREENS = dict(side=(10.30, F2 + .92), middle=(10.33, F2 + .90), lean=(-.86, .51))   # middles of the three pages, and the way they face: to the eye, in the lower part of the view ahead
STICK = (.60, 9.40, F2 + .612)                                             # foot of the right one. The left one is its mirror
DRILLSEAT, DRILLEYE = (0.0, 5.62), (0.0, 5.50, F3 + 1.17)                  # at work. At rest the seat stands aside and faces the steps
SEATREST = dict(x=.47, turn=-65.0)
STAND = (-1.53, 2.80)                                                      # where the driller stands

# The mast stands on a hinge above the deck and lies aft over the tanks in flight. LOWER is the frame under it, which stays: the
# seal slides on its aft legs. Drawn upright. pivot, base, eye and rest are (y, z)
LOWER = dict(half=.80, tube=.11, top=3.50)
MAST = dict(half=.82, post=.15, foot=3.66, top=13.90, bays=9, pivot=(1.50, 5.90), pad=(3.11, 3.634), rest=(-6.56, 5.804))      # its aft side stays open for the arms and the drive, up to the fifth rung
RAIL = dict(x=.585, up=.28, low=-.28, low_top=4.12, mast=4.15, teeth=7.0)  # the drive climbs from the rails of the frame onto those of the mast
RAMS = dict(x=1.82, base=(.70, 3.83), eye=(1.53, 7.70), r=.15, rod=.099, gland=.177, barrel=2.06, length=2.08, steps=24)      # barrel and length are measured from the pin at the foot and from the eye
HOSE = (-.17, YW + .59, 4.85)                                              # clamp of the drive's hose, on a post of the frame
DRIVE = dict(low=1.62, high=5.46, stow=2.95, body=(.28, 1.10), top=1.22, x=.50, y=.30)   # travel of the lower tip of the quill
PIPE = dict(l=3.60, r=.0445, bore=.0375, kg=5.5)                           # flush joints: 89 mm outside, 75 mm clear inside
HEAD = dict(r=.055, kg=160)                                                # drill head: cutter, pump and motor in one piece, as long as a pipe
DRUM = dict(x=.72, y=.78, z=(1.60, 5.36), rings=((.435, 26), (.29, 13)), r=.53)
SIT = DRUM["z"][0] + .022                                                  # foot of a pipe in its drum
ARM = dict(x=.14, y=1.62, z=((2.25, 4.36), (2.09, 4.20)), hold=.36, lift=.10, top=4.47)   # two arms, one for each drum. hold: mast to pipe, drawn in
WELL = dict(up=1.32, skirt=.55, top=1.58, bore=.064, push=45e3)
JAW = dict(open=.020)
CHUTE = dict(z=.70, x=(.244, 2.20), links=(1.02, 1.74), pivot=1.165, turn=70.0)
BELLY = dict(z=1.205, slide=.80)

# Legs lean outward. hip and foot are (x, z), y is the same for both. The aft hips are lower: they must not stand before the intakes
LEGS = [dict(name=f"{'Fore' if y > 0 else 'Aft'} {'starboard' if s > 0 else 'port'}", s=s, y=y, hip=(4.55, 3.30) if y > 0 else (4.612, 2.92)) for y in (7.25, -2.75) for s in (1, -1)]
# Inboard end of the spar: x, sweep, half span and half height.
SHOULDER = {"fore": (2.46, .37, .78, .46), "aft": (2.53, -.18, .806, .419)}
LEG = dict(foot=(5.04, .24), up=.80, reach=.35, pad=1.12, tilt=14.0, screw=.45, rod=1.75, barrel=1.38, r=.36, piston=.215, screws=.82)   # rod: length of the piston, barrel: height of its lower end, r: outside of the barrel, screws: their circle on the shoe
# Two knee braces hold the lower end of each barrel against the hull. roots are (y, z) on the skin, y counted from the leg and ahead. The
# fore pair passes the jet of the lift engine on both sides, and its aft one stays under the crew door when that stands open
BRACE = dict(r=.085, out=.11, turn=35.0, up=.17, roots=dict(fore=((1.35, 1.35), (-.59, 1.10)), aft=((.72, 1.35), (-1.0, 1.35))))
THUMPER = dict(at=(.44, .44), lift=.34)                                            # weight on the fore starboard foot that knocks on the ground

POD = dict(x=4.45, z=3.60, y=(-9.6, -3.9), r=.92)
BELL = dict(pivot=-9.42, swing=9.0, r=.75, mouth=-10.36)
LIFT = [dict(name=f"{'Fore' if y > 0 else 'Aft'} {'starboard' if s > 0 else 'port'}", s=s, x=s * x, y=y, top=top, exit=bot, r=r) for x, y, top, bot, r in ((3.35, 7.40, 2.02, 1.58, .36), (4.45, -5.05, 2.66, 2.16, .44)) for s in (1, -1)]
RATED = dict(main=170, fore=85, aft=165)                                   # kN each
POWER = dict(reactor=650, pack=2400, drill=2400, pump=500)                 # kW, kWh, kW, kW: the liquids team's figures

# Two vessels lie side by side, starboard and port. y is where their heads end, r the outside. Lagging and shell take `wall`, inside
# it each holds 7 cubic metres and a little gas. The glass runs along the outer side and fills with the share of the litres: the
# height of the liquid in a lying drum is no measure for it. valves: where the bridge feeds both. saddles: from the fore head aft
TANKS = dict(x=1.06, y=(-1.44, -6.40), r=.84, z=3.86, wall=.11, saddles=(.55, 1.84, 3.12, 4.41), glass=(-5.70, -2.14), valves=(-2.62, -5.22), m3=7.0, tonnes=12.0)
SEP = dict(y=(-6.72, -9.52), r=.78, z=3.93)
BRIDGE = 4.72
BOOM = dict(root=(0, -9.76, 3.05), axis=(0, -.95, .31), out=1.7)
PIPES = 2 * sum(k for _, k in DRUM["rings"]) - 2                           # one place in each drum belongs to a drill head
STRING = (PIPES + 1) * PIPE["l"]                                           # all pipes and one head

MASS = [("Hull, frames, engine bay", 4970, .60, 2.2), ("House, cab and glass", 2950, 7.80, 3.5), ("Lower rooms", 850, 4.60, 2.3), ("Batteries, water and air under the cab", 1750, 8.40, 1.8),
        ("Mast", 1000, YW, 8.74), ("Mast rams", 200, 1.115, 5.765), ("Hinge frame, drive and two arms", 700, 2.30, 4.0), ("Pipe, 76 lengths", 1505, .78, 3.4), ("Drill heads, two", 320, .90, 3.4), ("Clamp, seal, belly doors and side plates", 640, YW, 1.4), ("Transfer pumps", 600, -.55, 3.6), ("Hoses and lockers", 230, -.95, 1.6), ("Two tanks, empty", 1050, -3.90, 4.0),
        ("Separator and piping", 850, -7.80, 4.0), ("Two main engines", 2900, -6.60, 3.6), ("Reactor and shield", 1650, -6.40, 2.0), ("Fore legs and beams", 1160, 7.10, 1.8), ("Aft legs and beams", 1090, -3.10, 1.7),
        ("Lift engines", 330, -.40, 2.3), ("Scanner boom and stern", 255, -9.70, 2.9)]


def swung(y, z, up):
    """Where a point of the upright mast is when it stands up by this share. 0 lies aft, 1 stands."""
    (py, pz), a = MAST["pivot"], radians(90 * (1 - up)); y, z = y - py, z - pz
    return py + y * cos(a) - z * sin(a), pz + y * sin(a) + z * cos(a)


def ram(up):
    """How the two rams stand by then: degrees from the way they are drawn, and metres from pin to pin."""
    (by, bz), e = RAMS["base"], RAMS["eye"]; lean = lambda p: (degrees(atan2(p[1] - bz, p[0] - by)), hypot(p[0] - by, p[1] - bz))
    a, l = lean(swung(*e, up)); return a - lean(e)[0], l


def ram_steps():
    """The swing in short straight pieces, so that plain joints of the table can follow it: (share, degrees, metres)"""
    n = RAMS["steps"]; return [(k / n, *ram(k / n)) for k in range(n + 1)]


def middle(rows):
    m = sum(r[1] for r in rows)
    return dict(kg=m, y=sum(r[1] * r[2] for r in rows) / m, z=sum(r[1] * r[3] for r in rows) / m)


def lying(rows):
    """The same lumps in flight: mast down, seal up."""
    at = {"Mast": swung(YW, 8.74, 0), "Mast rams": (.20, 4.88), "Hinge frame, drive and two arms": (2.30, 3.6)}
    return [(n, m, *at.get(n, (y, z + 1.0 if n.startswith("Clamp") else z))) for n, m, y, z in rows]


def balance(state="empty"):
    rows = lying(MASS) if state in ("flight", "full flight") else list(MASS)
    if state in ("full", "full flight"): rows += [("Liquid", TANKS["tonnes"] * 1000, sum(TANKS["y"]) / 2, TANKS["z"])]
    if state == "string down":                  # the pipe leaves the drums and hangs on the drive, at the well
        rows = [r for r in rows if not r[0].startswith("Pipe,")] + [("Pipe on the drive", 1505, YW, 5.6)]
    b = middle(rows)
    f, a = LEGS[0]["y"], LEGS[2]["y"]
    b["fore"] = (b["y"] - a) / (f - a)
    b["margin"] = min(f - b["y"], b["y"] - a)
    b["tip"] = degrees(atan2(min(b["margin"], LEG["foot"][0]), b["z"]))
    b["lean"] = degrees(atan2(POD["z"] - b["z"], b["y"] - BELL["pivot"]))
    f, a = LIFT[0]["y"], LIFT[2]["y"]
    b["lift fore"] = (b["y"] - a) / (f - a)
    w = b["kg"] * 9.81 / 1000                   # at a full Earth g, far above any world here
    b["spare"] = min(2 * RATED["fore"] / (w * b["lift fore"]), 2 * RATED["aft"] / (w * (1 - b["lift fore"])))
    return b


def head(r):
    """Outline of a tank from its fore head to its aft one: (radius, metres aft) for a vessel of this radius inside the drawn one."""
    y1, y0 = TANKS["y"]; d = TANKS["r"] - r; l = y1 - y0 - 2 * d; k = r / TANKS["r"]
    cap = [(max(.02, r * sin(a)), .50 * k * (1 - cos(a))) for a in (pi / 2 * i / 10 for i in range(11))]
    return [(q, d + h) for q, h in cap] + [(q, d + l - h) for q, h in cap[::-1]]


def holds():
    """Cubic metres inside one tank."""
    P = head(TANKS["r"] - TANKS["wall"]); return sum(pi * (b[1] - a[1]) * (a[0] ** 2 + a[0] * b[0] + b[0] ** 2) / 3 for a, b in zip(P, P[1:]))


def gate(s):
    """Direction from the middle of a drum to the mast of its arm."""
    return atan2(ARM["y"] - DRUM["y"], s * (ARM["x"] - DRUM["x"]))


def slot(s, ring=0, k=0):
    """Pipe place k of a drum ring, counted from the gate that faces the arm."""
    r, n = DRUM["rings"][ring]; a = gate(s) + s * 2 * pi * k / n
    return s * DRUM["x"] + r * cos(a), DRUM["y"] + r * sin(a)


def turn(x, y):
    """How an arm has to stand, degrees out from straight ahead, and how far it reaches, to hold a pipe at (x, y). x counts away from the middle."""
    dx, dy = x - ARM["x"], y - ARM["y"]
    return degrees(atan2(dx, dy)), hypot(dx, dy) - ARM["hold"]


def contents(left=PIPES, head=False):
    """What stands in the drums. The outer ring empties first, then the inner ring can pass through it. {side: [(ring, k, is head)]}"""
    out = {}
    for s, n in ((1, (left + 1) // 2), (-1, left // 2)):
        inner = min(13, n); outer = n - inner
        out[s] = [(1, k, False) for k in range(inner)] + [(0, k + 1, False) for k in range(outer)] + ([(0, 0, True)] if s < 0 or head else [])
    return out


def spot(z, y0=YW):
    """What the driller sees in the well: height where the line from the drill seat over the sill meets the string."""
    ex, ey, ez = DRILLEYE
    return ez + (z[1] - ez) * (ey - y0) / (ey - z[0])


if __name__ == "__main__":
    for s in ("empty", "flight", "string down", "full", "full flight"):
        b = balance(s)
        print(f"{s:12} {b['kg']/1000:5.1f} t  y {b['y']:+.2f}  z {b['z']:.2f}  fore feet {b['fore']*100:.0f} %  tips at {b['tip']:.0f} deg  main engines lean {b['lean']:.1f} of {BELL['swing']:.0f} deg  fore lift {b['lift fore']*100:.0f} %  spare at 1 g x{b['spare']:.2f}")
    print("pipes", PIPES, "and a head:", round(STRING, 1), "m", round(PIPES * PIPE["l"] * PIPE["kg"]), "kg; depth under the feet", round(STRING - SIT, 1))
    print("string seen from the drill seat down to z", round(spot(SLOPE[0]), 2))
    for g, w in ((1.8, "Vesper"), (1.45, "Ochre"), (1.92, "Lumen"), (.8, "Rime")): print(w, "weight empty", round(balance()["kg"] * g / 1000), "kN, full", round(balance("full")["kg"] * g / 1000), "kN")
    print("arm at the gate", [round(q, 3) for q in turn(*slot(1))], "inner ring", [round(q, 3) for q in turn(*slot(1, 1))], "at the well", [round(q, 3) for q in turn(0, YW)])
    print("one tank holds", round(holds(), 2), "m3 inside its lagging, asked", TANKS["m3"])
    for d in (300, 350, 400, 500, 900): print("extra lengths for", d, "m:", ceil((d + SIT - STRING) / PIPE["l"]), round((d + SIT - STRING) * PIPE["kg"]), "kg")
