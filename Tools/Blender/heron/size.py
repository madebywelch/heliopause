"""Every size and weight of the Heron in one place. Metres, kilograms, kilonewtons, degrees. X starboard, Y ahead, Z up from level ground under parked feet."""
from math import cos, sin, tan, asin, radians, degrees, atan2, sqrt, pi, hypot

LOAD_Y = -2.10                                   # middle of the bay, of the legs and of the four engines
ARMS = (LOAD_Y + 6.90, LOAD_Y - 6.90)            # the two pairs of arms
CORNERS = [(s, y) for y in ARMS for s in (-1, 1)]  # 1 fore port, 2 fore starboard, 3 aft port, 4 aft starboard
LEG = dict(x=5.05, top=6.95, tube=2.45, r=(.30, .19), rod=5.00, foot=.80, ball=.33, kneel=-1.50, stretch=1.60)      # one sleeve, one rod
LEGS = ["Fore port", "Fore starboard", "Aft port", "Aft starboard"]                # as CORNERS
PLACES = [(-1, -1), (1, -1), (-1, 1), (1, 1)]     # the corners of the frame, port aft first
ENGINE = dict(x=6.55, z=6.10, cant=10.0, gimbal=12.0, r=.72, nose=1.70, exit=1.95, mouth=.60, rated=196.0, lean_fore=45.0)
HOIST = dict(fall_x=1.55, fall_y=2.30, fall_z=5.27, head_x=.95, head_y=.85, head_z=5.00, roof=3.92, drop=22.0, cross=(.45, .90), slew=185.0, speed=.40, jaw_y=2.62)
FRAME = dict(beam=.60, half=3.0, long=(1.5, 3.0, 4.5), wide=(1.5, 3.0), stand=.50, guide=.41, reach=.43, slide=.56)     # guide: how far outside the corner, how deep below the roof, how far it slides up
CAB = dict(floor=2.45, ceil=4.80, y=(6.55, 12.10), aft_eye=(0.0, 6.78, 3.69), eye=(0.0, 11.20, 3.69), door=(9.70, .95, 2.47, 4.52))
STAIR = dict(x=2.00, z=2.40, half=.30, long=2.60, second=2.00, step=.236, steep=66.0,          # gangway on a hinge at the sill, a second length slides out below it
             treads=[.236 * k for k in range(1, 11)], treads2=[2.36 - .236 * k for k in range(6)], under=.15, hang=-.15, posts=(.29, 1.30, 2.50), folded=(.055, .947, 1.839), rail=.86, rail1=(.262, 1.42), rail2=(1.28, 2.54))
# Side, first post offset and matching handrail names in the channel plan.
RAILS = ((-1, 0, ""), (1, len(STAIR["posts"]), " 2"))
BUNK = dict(z=5.02, y=(5.42, 7.40), half=1.20, hatch=(-.72, .14, 7.40, 8.20))
SLING = dict(long=15.0, fore=5.6, aft=-6.4, x=(2.6, 3.0))       # a wreck hangs on four slings from the four pins of the 3 x 9 m frame

# Weight, place along the ship and height. Empty with full tanks of its own, without building stock.
MASS = [("Spine, arms and rails", 4300, -1.6, 6.10), ("Four engines with their mounts", 4000, LOAD_Y, 6.10), ("Four legs", 2300, LOAD_Y, 3.90), ("Cab, crew gear and lock", 4000, 8.70, 3.60),
        ("Hoists, trolley and lines", 1500, LOAD_Y, 5.75), ("Lifting frame", 1300, LOAD_Y, 4.60), ("Power unit and heat plates in the tail", 1900, -11.60, 6.05), ("Batteries, propellant, water in the tail", 1700, -10.90, 5.95)]
STOCK = ("Building stock under the tail", 1200, -10.90, 5.40)
LOAD = 15000                                     # most in the frame
FAN = 1000.0                                     # newtons of each of the four fans on the hoist block
WORLDS = dict(Lumen=1.92, Vesper=1.80, Ochre=1.45, Rime=0.80)
AIR = 1.225
BODY, SUIT = .27, .36                            # half a person wide: plain clothes as the walk check uses it, and in a suit

# What a home weighs today, from HomeShape.Kg
KG = dict(deck=60, wall=35, window=40, door=45, roof=40)
# Rooms that come whole. Weights are my proposal
WHOLE = dict(greenhouse=5000, workshop=6000, tank_dry=2500, tank_full=14500)


def total(rows): return sum(r[1] for r in rows)
def centre(rows): m = total(rows); return sum(r[1] * r[2] for r in rows) / m, sum(r[1] * r[3] for r in rows) / m


def room(nx, nz, windows=2, doors=1, fit=0):
    """Weight of a closed room of nx by nz cells."""
    edge = 2 * (nx + nz); return nx * nz * (KG["deck"] + KG["roof"]) + (edge - windows - doors) * KG["wall"] + windows * KG["window"] + doors * KG["door"] + fit


def gangway(high):
    """Angle and length of the gangway for a sill so high over the ground. Flat when she kneels, steep when she stands tall."""
    S = STAIR; steep = radians(S["steep"]); a = steep
    for _ in range(12): h = high - .055 - S["under"] * cos(a); a = min(steep, asin(min(1, h / S["long"])))                       # the wheels at its foot stand on the ground
    return degrees(a), max(S["long"], h / sin(a))
