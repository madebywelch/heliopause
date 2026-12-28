"""Dray in numbers. No Blender here: the shell, the checks and the data table all read this one file.

Metres in the build frame: +X starboard, +Y forward, +Z up, level parked ground at Z = 0, origin at the
loaded centre of mass along Y. The game frame is (x, z - DECK, y), so the hold floor is Y = 0 as on every ship.
"""
from math import cos, radians, sin, hypot, atan2, degrees, sqrt

DECK, CAB = 1.25, 2.65                    # hold and lock floor, crew floor
HOLD = (-8.40, 4.50)                      # clear hold, aft to forward
LOCK = (4.70, 7.90)
CLEAR, CEIL, WALL = 2.20, 4.05, 2.50      # half width and ceiling of the hold, outer skin plane
SILL = (0.93, 1.21)
CREW_CEIL = 4.80                          # 2.15 m over the crew floor. The judge asked for 2.1

# Spine. Every arm, hanger and nacelle frame lands on a node, never between two.
SPINE = dict(half=1.15, low=4.90, high=6.40, chord=0.27,
             nodes=(-13.30, -11.60, -9.90, -8.20, -6.50, -4.75, -3.05, -1.35, -0.10, 1.15, 2.85, 4.55, 6.15, 7.70))

# Four clamp stations, two arms each. Pods are 5.2 x 2.3 x 2.45 m and hang by four pins.
ARMS = (4.55, 1.15, -1.35, -4.75)
ARM = dict(root=1.30, tip=5.45, low=(4.98, 5.10), high=(6.10, 5.46))
POD = dict(l=5.2, w=2.3, h=2.45, x=4.07, y=(2.85, -3.05), top=4.09, pin=4.20, pin_x=1.00, pin_y=1.70, gross=5000)
STATIONS = [(s * POD["x"], y, s) for y in POD["y"] for s in (1, -1)]       # 1 fore starboard, 2 fore port, 3 aft starboard, 4 aft port
SPREADER = dict(low=4.64, high=4.84, x=0.92, y=1.70, drop=1.90, fall_x=0.62, fall_y=1.25, sheave=5.10)
CLAW = dict(z=4.74, open=38.0, ram_a=(0.92, 4.585), ram_b=0.24)            # barrel pin (toward the middle, z), rod pin below the claw pivot

# Legs: x, y, bottom and top of the outer box, retraction. The fore pair carries 58 percent.
LEGS = [dict(name=f"{'Fore' if y > 0 else 'Aft'} {'starboard' if s > 0 else 'port'}", s=s, x=s * x, y=y, low=low, top=top, up=up, fore=y > 0)
        for x, y, low, top, up in ((5.05, 8.20, 2.55, 4.70, 0.72), (5.55, -11.30, 2.32, 3.86, 0.60)) for s in (-1, 1)]
FOOT = dict(ankle=0.36, radius=0.80, tilt=12.3, bump=0.24, droop=0.14)     # ball height, pad radius, tilt, compression and extension from parked
LINK = dict(top=(0.31, 1.13), low=(0.27, 0.50), l=0.42)                    # torque link pins as (outboard of the leg axis, z), and rod length

# Main engines. The chamber turns in a ball, so no pipe crosses the gimbal.
NAC = dict(x=4.72, z=5.02, h=1.60, cut=0.72, rings=(-6.45, -7.85, -9.25, -10.60, -12.25))
# Fully loaded the push has to lean 6.9 degrees to pass the centre of mass, so the ball turns 9 and leaves 2 to steer with.
BELL = dict(pivot=-12.62, swing=9.0, mouth=-16.70, exit=1.38, base=(1.47, -12.40), lug=(0.90, -13.95), angles=(-45, 45))
LIFT = [dict(name=f"{'Fore' if y > 0 else 'Aft'} {'starboard' if s > 0 else 'port'}", s=s, x=s * x, y=y, top=top, exit=bot, r=r, swing=8.0, pivot=top - 0.70)
        for x, y, top, bot, r in ((3.32, 8.20, 4.70, 3.42, 0.68), (4.72, -7.15, 3.92, 2.70, 0.66)) for s in (-1, 1)]

# What the drives are built for, in kilonewtons each. Design figures: nobody has tuned them in flight.
RATED = dict(main=290, lift=196)                                           # 196 kN carries 20 t at one g, painted on the frame

# Two leaf ramp. The pins sit below the plates, so the open leaves butt together and lock under load.
RAMP = dict(l=(3.00, 2.42), half=1.96, clear=1.86, y=HOLD[0] - 0.24, z=DECK - 0.17, pin=0.17, slope=12.6, toe=0.36, crank=0.45, crank_x=2.74, base=(-6.72, 1.52))
DOOR = dict(y=(5.92, 7.08), z=(1.25, 3.38), out=0.135, slide=-1.24)        # plug door: out, then aft along the hull
STAIR = dict(y=6.50, top=1.16, run=0.72, x=-2.72, half=0.42, up=0.95, down=0.30, mast=(7.19, 7.40))   # hoists clear in flight, follows the ground when parked
SPRING = dict(x=1.05, y=(10.6, 14.6), z=(1.46, 2.13), travel=0.05)         # the cab rides on four units

# Crew cell section and the cab's wider rings: half width, height. The cab front adds y of centre and corner posts.
CELL = [(1.28, 2.35), (1.54, 3.10), (1.46, 4.62), (1.20, 5.06)]
RING = [(1.45, 2.20), (1.72, 3.10), (1.62, 4.72), (1.32, 5.20)]
FACE = [(0.90, 15.30, 14.70), (0.94, 16.75, 15.75), (0.86, 15.95, 15.00), (0.72, 15.20, 14.40)]   # centre half width, y centre, y corner
CELL_Y, CAB_Y = (7.97, 12.80), 12.95

SEAT = (0.0, 14.05)
EYE = (0.0, 14.22, CAB + 1.24)

# ---------------------------------------------------------------- inside
SUIT = dict(tall=1.79, r=0.285, step=0.25, eye=1.62, shoulder=(0.19, 1.45), reach=0.76)     # the game's capsule, and the arm of the suit
PASS = dict(x=(-0.48, 0.60), z=(1.46, 4.00), hull=(-0.62, 0.74, 1.40, 4.11))                # doorway from the lock to the steps, and the hole for it in the hull. A tall head passes on the third step
GATE = dict(x=0.62, top=3.40, leaf=(4.565, 4.635), slide=1.30)             # hold door, runs in a pocket in the bulkhead
CELLDOOR = dict(leaf=(7.700, 7.745), slide=-1.12)
# The washroom reaches as far into the aisle as 75 cm in front of the bunk allow. The toilet stands in a niche cut out of
# the air plant beside the steps, so the floor before the sink is free.
WC = dict(x=(-0.272, -0.200), y=(9.70, 11.225), door=(10.42, 11.17), slide=-0.76, niche=(9.05, -0.560))
TOILET = dict(x=-0.905, y=9.475, up=.030)                                  # middle of the bowl, and how much higher than the one of the Kestrel it stands
SINK = dict(x=(-1.36, -0.985), y=(10.80, 11.215), top=0.86, bowl=(-1.165, 11.010), spout=(-1.165, 0.985))
SHOWER = dict(x=-0.760, y=10.250, head=2.070)                              # the whole room is the shower: its head hangs under the ceiling over the free floor
STEPS = dict(x=(-0.45, 0.58), y=7.65, run=0.28, rise=0.20, n=7)
LINER = [(1.255, 2.65), (1.420, 3.13), (1.342, 4.58), (1.215, 4.80)]       # inner face of the crew cell's wall
CABIN = [(1.460, 2.65), (1.592, 3.11), (1.498, 4.70), (1.440, 4.80)]       # and of the cab's
BUNK = dict(x=0.56, y=(10.76, 12.70), top=0.56)
GALLEY = dict(x=-0.72, y=(11.275, 12.70), top=0.90)
TABLE = dict(x=(0.64, 1.216), y=(10.08, 10.66), top=0.72)
BENCH = dict(x=1.50, y=(5.05, 7.30), top=0.92)
# Bridge crane over the load side: two runways under the roof beams, a girder that rolls along the ship and a hoist that
# rolls across it. The hook hangs aft of the girder, so it reaches the head of the ramp. y and x are its places at rest.
RUNWAY = dict(x=(-0.62, 1.60), y=(-8.33, 4.42), z=(3.895, 4.05))
CRANE = dict(y=4.10, x=0.95, hook=-0.23, z=(3.74, 3.88), span=(-0.72, 1.70), run=(-8.03, 4.10), cross=(-0.30, 1.42))
HOIST = dict(pitch=0.060, drop=1.98)
# The gap over the ramp hinge is 25 cm. The plate lies over it when the ramp is down and is pushed upright as it shuts.
BRIDGE = dict(y=HOLD[0] + .010, z=DECK + .0185, l=.285)


def liner(z, prof=LINER):
    """Half width of the room at a height."""
    for (a, p), (b, q) in zip(prof, prof[1:]):
        if z <= q: return a + (b - a) * (z - p) / (q - p)
    return prof[-1][0]


# Where the first version carries things. Boxes are width, length, height.
STANDS = [(1.42, 2.90), (1.42, 1.15), (1.42, -0.60)]                       # 1.2 m, 750 kg crates or a pallet of cases
CRATE = 1.20                                                               # a side of it
# The trike stands in front: it is narrow enough to pass the parked Drover, and the Drover is not.
DROVER = dict(at=(-1.20, -3.90), size=(1.46, 2.55, 1.86), path=((-0.55, -7.8), (-1.20, -4.6)))
TRIKE = dict(at=(-0.95, 2.75), size=(1.01, 2.12, 1.81), path=((0.15, -1.2), (-0.95, 2.6)))

MASS = [("Cab and crew cell", 4200, 11.60, 3.6), ("Keel rails, bumper, batteries, water, air", 2600, 13.10, 1.5), ("Fore frame and shield", 2500, 8.20, 5.6),
        ("Fore legs", 1700, 8.20, 2.6), ("Spine, arms, winches, spreaders, radiators", 5300, -0.60, 5.5), ("Hold and lock", 5400, 0.10, 2.6),
        ("Stern frame and ramp", 1300, -8.80, 2.4), ("Two main engines", 4100, -10.90, 5.0), ("Reactor and shield", 3000, -10.40, 5.6),
        ("Aft legs", 1300, -11.30, 2.2), ("Four lift engines", 1200, 0.52, 4.0), ("Bottles and their contents", 1400, 1.00, 5.5)]
CARGO = [("Four pods, gross", 20000, -0.10, 2.9), ("Hold: crates and vehicles", 4000, -0.60, 1.9)]

# Radius of gyration of each part along the ship and across it, for the turning inertia
SPREAD = {"Cab and crew cell": (2.4, 1.2), "Keel rails, bumper, batteries, water, air": (2.9, 1.3), "Fore frame and shield": (.5, 3.2), "Fore legs": (.4, 5.05), "Spine, arms, winches, spreaders, radiators": (5.4, 2.2), "Hold and lock": (4.7, 2.1),
          "Stern frame and ramp": (.4, 1.6), "Two main engines": (2.2, 4.8), "Reactor and shield": (1.0, .5), "Aft legs": (.4, 5.55), "Four lift engines": (7.7, 4.1), "Bottles and their contents": (3.1, .5), "Four pods, gross": (3.3, 4.15), "Hold: crates and vehicles": (2.6, 1.2)}


def trim(rows=()):
    """Degrees both main engines lean so that their push passes the centre of mass, with some of the cargo aboard."""
    rows = MASS + list(rows); m = sum(r[1] for r in rows); y, z = (sum(r[1] * r[k] for r in rows) / m for k in (2, 3))
    return degrees(atan2(NAC["z"] - z, y - BELL["pivot"]))


def corner(L):
    """One number for a corner of the ship: clamp, frame and leg carry the same. Odd is starboard, one and two are ahead."""
    return (1 if L["s"] > 0 else 2) + (0 if L["y"] > 0 else 2)


def ship(p):
    """Build frame to game frame."""
    return (p[0], p[2] - DECK, p[1])


def balance(loaded=False):
    rows = MASS + (CARGO if loaded else [])
    m = sum(r[1] for r in rows)
    y, z = (sum(r[1] * r[k] for r in rows) / m for k in (2, 3))
    fore, aft = LEGS[0]["y"], LEGS[2]["y"]
    return dict(mass=m, y=y, z=z, fore=(y - aft) / (fore - aft))


# ---------------------------------------------------------------- mechanisms that need solving
def torque_links(bump, up):
    """Knee of the two equal links. Pins and knee as (outboard, z)."""
    a, b, l = (LINK["top"][0], LINK["top"][1] + up), (LINK["low"][0], LINK["low"][1] + up + bump), LINK["l"]
    dx, dz = a[0] - b[0], a[1] - b[1]
    d = hypot(dx, dz)
    h = sqrt(max(0.0, l * l - d * d / 4))
    return a, b, ((a[0] + b[0]) / 2 + h * dz / d, (a[1] + b[1]) / 2 - h * dx / d)


def ramp_pose(t):
    """Folded at 0, down at 1. Angles above the horizon of both leaves, pointing aft. The outer leaf leads so its toe never digs in."""
    a = 90 - t * (90 + RAMP["slope"])
    b = -90 + min(1.0, t / 0.86) * (90 - RAMP["slope"])
    return a, b


def ramp_points(a, b):
    """Pin of the inner leaf, pin between the leaves and the tip of the outer one, as (y, z)."""
    R, d = RAMP, lambda q: (-cos(radians(q)), sin(radians(q)))
    p0 = (R["y"], R["z"])
    p1 = tuple(p0[i] + d(a)[i] * R["l"][0] for i in (0, 1))
    return p0, p1, tuple(p1[i] + d(b)[i] * R["l"][1] for i in (0, 1))


def ramp_crank(a):
    """Crank pin on the end of the hinge shaft. Upright halfway through the travel."""
    q = radians(a + 90 - (90 - RAMP["slope"]) / 2)
    return RAMP["y"] - RAMP["crank"] * cos(q), RAMP["z"] + RAMP["crank"] * sin(q)



def ramp_bridge(a):
    """Angle of the bridge plate over the hinge gap for an angle of the inner leaf: the lowest that clears its tread."""
    if a > 88: return 90.0
    q = radians(a); n, d = (sin(q), cos(q)), (-cos(q), sin(q))
    for i in range(0, 181):
        t = radians(i / 2)
        ok = True
        for j in range(1, 13):
            y, z = BRIDGE["y"] - BRIDGE["l"] * j / 12 * cos(t) - RAMP["y"], BRIDGE["z"] + BRIDGE["l"] * j / 12 * sin(t) - RAMP["z"]
            if y * d[0] + z * d[1] > -.06 and y * n[0] + z * n[1] < RAMP["pin"] + (.040 if y * d[0] + z * d[1] > .13 else .024): ok = False
        if ok: return i / 2
    return 90.0
