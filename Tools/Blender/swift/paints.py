"""Finishes. A paint of the drawing becomes one finish of the game. HullFinish.cs reads two things from a name: where it is
(Gear, Drive, Entry for rooms where boots go, else the cabin) and, last, what class of material it is.
The hull itself has one finish. Its cream and rescue orange, sun, dust, joints and rivets, the mended dent and the
plate of another ship are a picture that bake.py takes from the drawing: SwiftPaint."""


def rgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + .055) / 1.055) ** 2.4 if x > .04045 else x / 12.92 for x in c)


def _f(name, col, metal=0.0, rough=.5, coat=0.0, glow=0.0, col2=None, grain=(0, 0, 0), glass=0):
    return dict(name=name, col=rgb(col), col2=rgb(col2 or col), metal=metal, rough=rough, coat=coat, glow=glow, grain=grain, glass=glass)


ALONG = (72.0, 144.0, 2.0)
FINISH = {
    "hull": _f("Swift hull  /  Gear  /  Enamel", "d6cdb9", .05, .36, .22),
    "cream": _f("Swift cream  /  Gear  /  Enamel", "d6cdb9", .05, .40, .20),
    # The engine supports stand in full sun beside a hull that has weathered. Their web is a shade deeper, or its recess is lost.
    "yoke": _f("Swift yoke  /  Gear  /  Enamel", "c6bca5", .05, .46, .12),
    "yoke web": _f("Swift yoke web  /  Gear  /  Enamel", "9d937e", .05, .56, 0),
    "teal": _f("Swift teal  /  Gear  /  Enamel", "174850", .05, .35, .20),
    "frames": _f("Swift frames  /  Gear  /  Enamel", "2f3336", .10, .46, .05),
    "arch": _f("Swift wells  /  Gear  /  Enamel", "26292b", .05, .62, 0),
    "orange": _f("Swift hands on  /  Gear  /  Enamel", "ae5606", .05, .40, .20),
    "steel": _f("Swift steel  /  Gear  /  Hydraulic union", "a9abab", .95, .28),
    "bare": _f("Swift treads  /  Gear  /  Satin titanium", "8e8c86", .90, .38),
    "chrome": _f("Swift  /  Gear  /  Polished piston", "c9c9c6", .95, .14),
    "rubber": _f("Swift rubber  /  Gear  /  rubber", "17181a", 0, .75),
    "void": _f("Swift recesses  /  Gear  /  air gap", "08090a", 0, .70),
    "pod": _f("Swift casing  /  Drive  /  Satin titanium", "b2b1aa", .90, .42),
    "throat": _f("Swift  /  Drive  /  Carbon throat", "121110", 0, .70),
    "bell": _f("Swift  /  Drive  /  Thermal oxide", "5a4a3e", .95, .38),
    "blade": _f("Swift  /  Drive  /  Nickel superalloy", "6f7274", .90, .32),
    # Rooms
    "liner": _f("Swift cabin lining / Warm enamel", "cfc6b2", 0, .60),
    "cloth": _f("Swift cabin cloth / Headlining", "8d8877", 0, .90, col2="9c9683"),
    "weave": _f("Swift cabin bunk wall / Wool", "7c97b2", 0, .90, col2="93acc4"),
    "panel": _f("Swift cabin walls / Warm enamel", "c3bba9", 0, .60),
    "leaf": _f("Swift cabin frames / Enamel", "8d9a97", 0, .48),
    "cab": _f("Swift cabin cupboards / Enamel", "26565c", 0, .42, .1),
    "trim": _f("Swift cabin trim / Enamel", "2f3336", .10, .46),
    "hand": _f("Swift cabin hands on / Enamel", "ae5606", 0, .40),
    "rail": _f("Swift cabin steel / Satin titanium", "a9abab", .90, .30),
    "floor": _f("Entry Swift floor / linoleum", "3a3e3d", 0, .60),
    "seam": _f("Swift cabin joints / hairline", "161412", 0, .70),
    "grip": _f("Swift cabin grips / rubber", "17181a", 0, .75),
    "wood": _f("Swift cabin wood / Ash", "7a5638", 0, .45, col2="a68460", grain=ALONG),
    "ply": _f("Swift cabin doors / Ash", "a98c66", 0, .50, col2="c4aa84", grain=(72.0, 2.0, 144.0)),
    "oak": _f("Swift cabin oak / Ash", "8a5c34", 0, .46, col2="b88752", grain=(2.0, 144.0, 72.0)),          # its grain runs across the ship
    "china": _f("Swift cabin china / Vitreous china", "e6e4de", 0, .16),
    "charcoal": _f("Swift cabin seats / Charcoal hide", "252b30", 0, .52, col2="39424a"),
    "hide": _f("Swift cabin seats / Cognac", "7a4e2b", 0, .52, col2="8c5f38"),
    "wool": _f("Swift cabin mattress / Wool", "b3a68c", 0, .90, col2="c9bea6"),
    "quilt": _f("Swift cabin quilt / Wool", "8c4a22", 0, .90, col2="a35f33"),
    "pillow": _f("Swift cabin pillow / Linen", "d9d2c2", 0, .90, col2="e6e0d3"),
    "screen": _f("Swift screens / ceramic blackout", "04070a", 0, .10),
    # Light and glass
    "glass": _f("K / silica laminate", "dfe4dc", .67, .08, .23, glass=1),
    "reeded": _f("Swift cabin pane / Reeded glass", "86c8da", 0, .12, glass=1),
    "lamp head": _f("Swift lamp / head", "ffe6bd", 0, .2, .5, 7),
    "lamp porch": _f("Swift lamp / porch", "ffe6bd", 0, .2, .5, 6),
    "lamp red": _f("Swift lamp / red", "ff2a12", 0, .22, .5, 4),
    "lamp reading": _f("Swift lamp / reading", "ffe2b4", 0, .3, 0, 4.2),
    **{f"lamp {room}": _f(f"Swift lamp / {room}", "ffe2b4", 0, .3, 0, 4.2) for room in ("helm", "hold", "cabin", "toilet")},
}
BOTH = {k: k for k in FINISH if k.startswith("lamp")} | {k: k for k in ("glass", "reeded", "screen", "seam", "floor", "wood", "oak", "ply", "china", "wool", "quilt", "pillow", "cab", "panel", "leaf", "liner", "cloth", "weave", "throat")}
OUT = dict(BOTH, hull="hull", cream="cream", yoke="yoke", teal2="teal", pod="pod", dark2="frames", arch="arch", orange2="orange", bright="steel", bare="bare", chrome="chrome", rubber="rubber", black="void", bell="bell", blade="blade", screenglass="screen", housing="leaf", fabric="hide", woodx="wood")
OUT["yoke web"] = "yoke web"
IN = dict(OUT, charcoal="charcoal", teal2="cab", dark2="trim", orange2="hand", bright="rail", bare="rail", chrome="rail", black="seam", rubber="grip")
IN["rubber floor"] = "grip"

# From here on some finishes look alike: from 8 m, 20 m, 70 m
NEAR = dict(rail="steel", trim="frames", hand="orange", grip="frames", seam="frames", chrome="steel", hide="quilt", charcoal="frames")
LOW = dict(NEAR, **{"arch": "frames", "void": "frames", "rubber": "frames", "cream": "liner", "panel": "liner", "cloth": "liner", "weave": "liner", "leaf": "liner", "pillow": "liner", "wool": "liner", "china": "liner", "ply": "liner", "reeded": "liner", "wood": "liner", "oak": "liner", "quilt": "orange", "screen": "frames", "cab": "teal", "floor": "frames",
                    "lamp reading": None, "lamp hold": "lamp helm", "lamp cabin": "lamp helm", "lamp toilet": "lamp helm"})
AFAR = dict(LOW, **{"blade": "frames", "throat": "frames", "bell": "frames", "steel": "frames", "bare": "frames", "yoke": "liner"})


def row(k):
    f = FINISH[k]
    return [*f["col"], *f["col2"], f["metal"], f["rough"], f["coat"], f["glow"], *f["grain"], f["glass"]]
