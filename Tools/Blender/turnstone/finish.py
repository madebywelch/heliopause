"""Finishes. A paint of the drawing becomes one finish of the game. HullFinish.cs reads two things from a name: where it is
(Gear, Drive, Entry for rooms where boots go, else the cabin) and, last, what class of material it is."""


def rgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + .055) / 1.055) ** 2.4 if x > .04045 else x / 12.92 for x in c)


def _f(name, col, metal=0.0, rough=.5, coat=0.0, glow=0.0, col2=None, grain=(0, 0, 0), glass=0):
    return dict(name=name, col=rgb(col), col2=rgb(col2 or col), metal=metal, rough=rough, coat=coat, glow=glow, grain=grain, glass=glass)


ALONG = (72.0, 144.0, 2.0)
FINISH = {
    # Outside. Four colours carry the ship from far away: teal, warm white, dark frames, and orange for whatever works or is grabbed
    "teal": _f("Turnstone teal  /  Gear  /  Enamel", "194852", .05, .34, .25),
    "white": _f("Turnstone white  /  Gear  /  Enamel", "d8d2c3", .05, .33, .25),
    "frames": _f("Turnstone frames  /  Gear  /  Enamel", "3b4143", .10, .46, .06),
    "orange": _f("Turnstone hands on  /  Gear  /  Enamel", "ae5606", .05, .36, .20),
    "steel": _f("Turnstone steel  /  Gear  /  Hydraulic union", "a9abab", .95, .26),
    "chrome": _f("Turnstone  /  Gear  /  Polished piston", "d2d1cc", .95, .13),
    "cast": _f("Turnstone  /  Gear  /  gunmetal", "5d5c59", .85, .44),
    "pipe": _f("Turnstone drill pipe  /  Gear  /  Satin titanium", "9a9992", .70, .40),
    "rubber": _f("Turnstone rubber  /  Gear  /  rubber", "17191a", 0, .50),
    "void": _f("Turnstone recesses  /  Gear  /  air gap", "0a0b0c", 0, .66),
    "tread": _f("Turnstone deck  /  Gear  /  Carborundum tread", "2c3436", .1, .70),
    "mark": _f("Turnstone stencil light  /  Gear  /  Enamel", "ded8c6", 0, .55),
    "ink": _f("Turnstone stencil dark  /  Gear  /  Enamel", "17191b", 0, .55),
    "bell": _f("Turnstone  /  Drive  /  Thermal oxide", "54483f", .90, .38),
    "dark glass": _f("Turnstone glass from afar / Porcelain", "10181b", 0, .10),
    # Rooms. The drill room is open to the air and gets boots and mud, the rest is wiped
    "wet wall": _f("Entry Turnstone drill room / Enamel", "a3aca6", 0, .52),
    "wet floor": _f("Entry Turnstone drill room floor / Carborundum tread", "3a3c3c", .1, .62),
    "liner": _f("Turnstone cabin walls / Enamel", "cdc6b6", 0, .52),
    "cupboard": _f("Turnstone cabin cupboards / Enamel", "1d4a53", 0, .46),
    "cream": _f("Turnstone cabin cream / Enamel", "d8d2c3", 0, .46),
    "trim": _f("Turnstone cabin frames / Enamel", "363b3d", 0, .52),
    "hand": _f("Turnstone cabin hands on / Enamel", "ae5606", 0, .48),
    "rail": _f("Turnstone cabin steel / Satin titanium", "9c9d9c", .90, .32),
    "floor": _f("Turnstone cabin floor / linoleum", "4a4f4e", 0, .62),
    "wood": _f("Turnstone cabin wood / Ash", "8a6238", 0, .50, col2="bd9562", grain=ALONG),
    "hide": _f("Turnstone cabin seats / Cognac", "7a4522", 0, .52, col2="8c5128"),
    "wool": _f("Turnstone cabin blanket / Wool", "7c3819", 0, .90, col2="9c5230"),
    "sheet": _f("Turnstone cabin sheets / Linen", "d9d2be", 0, .90, col2="ece6d6"),
    "china": _f("Turnstone basin / Vitreous china", "d8d1c1", 0, .30),
    "mirror": _f("Kestrel  /  Silvered glass", "f2f3f4", 1.0, .041),                      # the loader keeps the stock shader for this one name
    "screen": _f("Turnstone screens / ceramic blackout", "07090a", 0, .18),
    # Light and glass
    "glass": _f("K / silica laminate", "dfe4dc", .67, .08, .23, glass=1),
    "sight glass": _f("Turnstone sight glass", "e6f0ec", 0, .05, 1.0, glass=1),
    "liquid": _f("Turnstone liquid", "2fb9a6", 0, .15, 0, .5),
    "gauge": _f("Turnstone gauge / liquid", "2fb9a6", 0, .3, 0, 1.1),
    "tell-tale": _f("Turnstone lamp / tell-tale", "56d6c4", 0, .3, 0, 2.2),
    "lamp head": _f("Turnstone lamp / head", "ffe6bd", 0, .2, .5, 7),
    "lamp tower": _f("Turnstone lamp / tower", "ffe6bd", 0, .2, .5, 7),
    "lamp site": _f("Turnstone lamp / site", "ffe6bd", 0, .2, .5, 6),
    "lamp red": _f("Turnstone lamp / red", "ff2a12", 0, .22, .5, 5),
    "lamp green": _f("Turnstone lamp / green", "3cff6a", 0, .22, .5, 3),
    "lamp amber": _f("Turnstone lamp / amber", "ff9a24", 0, .22, .5, 4),
    "strip sight": _f("Turnstone lamp / sight glass", "ffe2b4", 0, .3, 0, 5),
    **{f"strip {room}": _f(f"Turnstone lamp / {room.lower()}", "ffe2b4", 0, .3, 0, 4.2) for room in ("Well", "Lock", "Shop", "Cab", "Toilet")},
}

OUT = dict(hull="teal", belly="frames", house="white", pod="white", door="white", cream="white", teal2="teal", dark2="frames", orange2="orange", bright="steel", cast="cast", chrome="chrome", pipe="pipe",
           rubber="rubber", hoseblack="rubber", black="void", deckgrip="tread", tread="wet floor", mark="mark", markdark="ink", bell="bell", liner="liner", liner2="wet wall", red="lamp red", green="lamp green", amber="lamp amber",
           canopy="glass", pane="glass", gauge="sight glass", brine="gauge", empty="void", strip="strip sight", gaugeface="cream", floorsoft="floor", wood="wood", fabric="hide", ore="cast", bone="cream", rust="orange",
           hide="hide", blanket="wool", mirror="mirror", china="china")
OUT.update({"flow": "liquid", "teal glow": "tell-tale", "scr red": "lamp red", "scr base": "screen", "scr ink": "tell-tale", "scr teal": "tell-tale", "lamp head": "lamp head", "lamp tower": "lamp tower", "lamp site": "lamp site"})
IN = dict(OUT, cream="cream", teal2="cupboard", dark2="trim", orange2="hand", bright="rail", chrome="rail", black="screen", gaugeface="sheet")

# From here on some finishes look alike: from 8 m, 22 m, 70 m, and 150 m
# The strip behind the glass is thinner than a pixel from 8 m on and would break into bright dashes. The liquid is lit without it
NEAR = dict({"strip sight": None}, cast="frames", ink="void", rail="steel", trim="frames", hand="orange", sheet="cream", screen="void", mirror="rail", hide="wool")
LOW = dict(NEAR, **{"mark": "white", "tread": "frames", "void": "frames", "rubber": "frames", "wet floor": "frames", "floor": "frames", "cupboard": "teal", "cream": "white", "china": "white", "wool": "orange", "wood": "liner", "chrome": "steel", "tell-tale": "gauge", "lamp tower": "lamp site", "lamp amber": "lamp red", "lamp green": "gauge",
                    "strip Well": "lamp site", "strip Lock": "strip Cab", "strip Shop": "strip Cab", "strip Toilet": "strip Cab"})
AFAR = dict(NEAR, **{"pipe": "steel", "rubber": "frames", "void": "frames", "tread": "frames", "chrome": "steel", "glass": "dark glass", "sight glass": None, "tell-tale": "gauge",
                     "liner": "white", "wet wall": "frames", "wet floor": "frames", "lamp tower": "lamp head", "lamp site": "lamp head", "strip Well": "lamp head"})
FAR_AWAY = dict(AFAR, steel="frames", gauge="frames", bell="frames", liquid="white")


def row(k):
    f = FINISH[k]
    return [*f["col"], *f["col2"], f["metal"], f["rough"], f["coat"], f["glow"], *f["grain"], f["glass"]]
