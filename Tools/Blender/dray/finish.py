"""Finishes. One table feeds both the KST1 export and the Cycles preview, so a picture shows what the game is given.

HullFinish.cs reads two things from a name. The middle word says how the surface ages, the last one picks the class of
material, so every name below already classifies. Nothing here is called skin (K /): that class draws plate seams and
nozzle soot where the Kestrel has them, and this ship models its own seams.
"""

def rgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + .055) / 1.055) ** 2.4 if x > .04045 else x / 12.92 for x in c)


def _f(name, col, metal, rough, coat=0.0, glow=0.0, kind="paint", glass=0, col2=None, grain=(0, 0, 0)):
    return dict(name=name, col=rgb(col), col2=rgb(col2 or col), metal=metal, rough=rough, coat=coat, glow=glow, kind=kind, glass=glass, grain=grain)


ALONG = (72.0, 144.0, 2.0)                      # veneer grain runs fore and aft, about fifty rings to the metre across it


FINISH = {
    # Paint. Lifting steel is ochre, what people live in is bone, what only holds cargo stays dark.
    "chassis": _f("Dray chassis  /  Gear  /  Enamel", "a87207", .10, .40, .16),
    "chassis2": _f("Dray older chassis  /  Gear  /  Enamel", "8a6414", .10, .48, .08),          # what was never repainted
    "armour": _f("Dray armour  /  Gear  /  Enamel", "b3b1a4", .10, .44, .10),
    "armour2": _f("Dray replaced armour  /  Gear  /  Enamel", "8d9089", .10, .46, .08),
    "slate": _f("Dray hold  /  Gear  /  Enamel", "3f4a4c", .10, .48, .06),
    "slate2": _f("Dray hold ribs  /  Gear  /  Enamel", "2b3335", .10, .48, .06),
    "bone": _f("Dray bottles  /  Gear  /  Enamel", "cbc2ac", .10, .42, .12),
    "teal": _f("Dray lockers  /  Gear  /  Enamel", "1e4b4d", .10, .44, .14),
    "orange": _f("Dray hands on  /  Gear  /  Enamel", "a93f0e", .10, .42, .14),
    "mark": _f("Dray stencil light  /  Gear  /  Enamel", "ded8c6", .0, .55),
    "ink": _f("Dray stencil dark  /  Gear  /  Enamel", "17191b", .0, .55),
    # Bare and heated metal
    "steel": _f("Dray stainless  /  Gear  /  seam stainless", "8e8d88", .9, .34, kind="metal"),
    "fastener": _f("Dray fasteners  /  Gear  /  Polished fasteners", "85837c", .9, .36, kind="metal"),
    "weld": _f("Dray welds  /  Gear  /  Thermal oxide", "5a5148", .8, .46, kind="oxide"),
    "graphite": _f("Dray machinery  /  Gear  /  gunmetal", "2e3234", .72, .44, kind="oxide"),
    "copper": _f("Dray coolant  /  Gear  /  Annealed copper", "96532c", .9, .32, kind="metal"),
    "cast": _f("Dray  /  Gear  /  Forged steel", "5d5c59", .85, .40, kind="metal"),
    "chrome": _f("Dray  /  Gear  /  Polished piston", "d2d1cc", .95, .12, kind="metal"),
    "titan": _f("Dray  /  Drive  /  Satin titanium", "857d72", .85, .32, kind="metal"),
    "bell": _f("Dray  /  Drive  /  Nickel superalloy", "6b6056", .85, .34, kind="metal"),
    "throat": _f("Dray  /  Drive  /  Carbon throat", "0d0d0e", .1, .70, kind="rubber"),
    # Soft and rough
    "rubber": _f("Dray rubber  /  Gear  /  rubber", "161616", .0, .62, kind="rubber"),
    "cable": _f("Dray cable  /  Gear  /  Nitrile", "1d1e20", .0, .50, kind="rubber"),
    "dark": _f("Dray recesses  /  Gear  /  air gap", "0b0c0d", .1, .62, kind="rubber"),
    "tread": _f("Dray tread  /  Gear  /  Carborundum tread", "3b3d3d", .3, .56, kind="grit"),
    # Light and glass
    "glass": _f("K / silica laminate", "dfe4dc", .67, .08, .23, kind="glass", glass=1),
    "lens": _f("Dray lamp / clear lens", "ffe3b8", .1, .2, .5, 7.0, kind="lamp"),
    "strip": _f("Dray lamp / work strip", "ffecce", .1, .2, .5, 5.0, kind="lamp"),
    "red": _f("Dray lamp / port", "ff2410", .1, .22, .5, 5.0, kind="lamp"),
    "green": _f("Dray lamp / starboard", "2dff72", .1, .22, .5, 4.0, kind="lamp"),
    "amber": _f("Dray lamp / marker", "ff8f1c", .1, .22, .5, 4.5, kind="lamp"),
    "injector": _f("Dray  /  Drive  /  Heat bluing", "3d3f4c", .8, .34, kind="metal"),

    # Inside. HullFinish knows a room by the start of the name: Entry is where boots and cargo go and it wears hard, a plain
    # name is the cabin, which is wiped every day. Neither place gets a lacquer coat, so no lamp is doubled in the paint.
    "hliner": _f("Entry Dray liner / Enamel", "a39d8b", 0, .55, kind="room"),
    "hrib": _f("Entry Dray ribs / Enamel", "5e675d", 0, .54, kind="room"),
    "hdark": _f("Entry Dray overhead / Enamel", "505854", 0, .58, kind="room"),
    "hoist": _f("Entry Dray lifting steel / Enamel", "a26c0c", 0, .52, kind="room"),
    "hteal": _f("Entry Dray lockers / Enamel", "2b4f4e", 0, .54, kind="room"),
    "hand": _f("Entry Dray hands on / Enamel", "a2400f", 0, .52, kind="room"),
    "line": _f("Entry Dray lines / Enamel", "cfc7b2", 0, .62, kind="room"),
    "hink": _f("Entry Dray stencil / Enamel", "1c1e1f", 0, .62, kind="room"),
    "deck": _f("Entry Dray deck / Enamel", "5b574e", 0, .52, kind="room"),
    "grip": _f("Entry Dray grip / Carborundum tread", "2e302f", .1, .60, kind="grit"),
    "hsteel": _f("Entry Dray steel / Forged steel", "6e6c67", .85, .34, kind="bare"),
    "tool": _f("Entry Dray tools / Hydraulic union", "8b8983", .9, .28, kind="bare"),
    "hbolt": _f("Entry Dray bolts / Polished fasteners", "7a7871", .9, .30, kind="bare"),
    "hgun": _f("Entry Dray machinery / gunmetal", "2c3032", .7, .44, kind="oxide2"),
    "hpipe": _f("Entry Dray pipes / Annealed copper", "8f5230", .9, .34, kind="bare"),
    "hrubber": _f("Entry Dray rubber / rubber", "1b1b1b", 0, .60, kind="rubber2"),
    "hcable": _f("Entry Dray cable / Nitrile", "1f2022", 0, .52, kind="rubber2"),
    "hvoid": _f("Entry Dray recess / air gap", "0a0b0b", 0, .62, kind="rubber2"),
    "strap": _f("Entry Dray straps / Wool", "a8430f", 0, .85, kind="cloth", col2="c8601f"),
    "web": _f("Entry Dray webbing / Graphite", "1f2122", 0, .80, kind="cloth", col2="333637"),
    "board": _f("Entry Dray boards / Ash", "64503a", 0, .62, kind="wood", col2="9b805c", grain=ALONG),
    "board2": _f("Entry Dray older boards / Ash", "4d4238", 0, .66, kind="wood", col2="80715c", grain=ALONG),
    "board3": _f("Entry Dray new boards / Ash", "8e6d43", 0, .58, kind="wood", col2="c9a774", grain=ALONG),
    "bench": _f("Entry Dray bench top / Ash", "6b4a2b", 0, .52, kind="wood", col2="a57f50", grain=ALONG),
    # The rooms somebody lives in: warm cream, dull green, wood where a hand rests
    "cream": _f("Dray cabin walls / Enamel", "c9bfa6", 0, .52, kind="room2"),
    "sage": _f("Dray cabin cupboards / Enamel", "66705c", 0, .52, kind="room2"),
    "trim": _f("Dray cabin frames / Enamel", "474b46", 0, .52, kind="room2"),
    "panel": _f("Dray cabin panels / Enamel", "2a2e2e", 0, .56, kind="room2"),
    "chand": _f("Dray cabin hands on / Enamel", "a2400f", 0, .50, kind="room2"),
    "cmark": _f("Dray cabin stencil light / Enamel", "d5cdb8", 0, .62, kind="room2"),
    "cink": _f("Dray cabin stencil dark / Enamel", "1f2121", 0, .62, kind="room2"),
    "paper": _f("Dray cabin paper / Enamel", "e6dcc2", 0, .68, kind="room2"),
    "quilt": _f("Dray cabin padding / Headlining", "8d7f66", 0, .84, kind="cloth", col2="ab9b7e"),
    "blanket": _f("Dray cabin blanket / Wool", "5e3527", 0, .88, kind="cloth", col2="83523d"),
    "linen": _f("Dray cabin sheets / Linen", "c0b7a2", 0, .90, kind="cloth", col2="ded6c3"),
    "drape": _f("Dray cabin curtain / Linen", "454f40", 0, .90, kind="cloth", col2="66715c"),
    "belt": _f("Dray cabin harness / Graphite", "202324", 0, .78, kind="cloth", col2="363a3b"),
    "hide": _f("Dray cabin seats / Cognac", "3d2718", 0, .56, kind="hide", col2="6a452b"),
    "oak": _f("Dray cabin wood / Ash", "7a5631", 0, .50, kind="wood", col2="b48a58", grain=ALONG),
    "lino": _f("Dray cabin floor / linoleum", "3a342b", 0, .50, kind="rubber2"),
    "csteel": _f("Dray cabin steel / Satin titanium", "85827b", .85, .30, kind="bare"),
    "china": _f("Dray cabin basin / Vitreous china", "d8d1c1", 0, .30, kind="glaze"),
    "crubber": _f("Dray cabin rubber / rubber", "1d1c1b", 0, .60, kind="rubber2"),
    "cvoid": _f("Dray cabin recess / air gap", "0b0b0a", 0, .62, kind="rubber2"),
    "screen": _f("Dray cabin screens / ceramic blackout", "07090a", 0, .18, kind="glaze"),
    "mirror": _f("Kestrel  /  Silvered glass", "f2f3f4", 1.0, .041, kind="mirror"),        # the loader keeps the stock shader for this one name
    "cabinlamp": _f("Dray lamp / cabin", "ffd7a2", 0, .3, 0, 4.2, kind="lamp"),
    "holdlamp": _f("Dray lamp / hold", "ffe9cc", 0, .3, 0, 5.0, kind="lamp"),
    "glow": _f("Dray lamp / backlight", "ffae52", 0, .3, 0, 1.6, kind="lamp"),
    "teallight": _f("Dray lamp / screen lines", "79d9c6", 0, .3, 0, 1.5, kind="lamp"),
    "amberlight": _f("Dray lamp / screen values", "ffb45e", 0, .3, 0, 1.9, kind="lamp"),
}

# Beyond a few hundred metres nobody can tell these apart, and each one is a draw call.
# From thirty metres a merged part takes one finish of its family. The black louvres and the painted signs stay what they are.
NEAR = {"strap": "orange", "chassis2": "chassis", "weld": "graphite", "fastener": "cast", "steel": "cast", "titan": "bell", "injector": "graphite", "throat": "rubber", "dark": "rubber", "cable": "rubber"}
# And a small part that moves takes the finish of most of it, because each finish of each moving part is a draw.
PLAIN = {"Claw ram barrel": {"*": "graphite"}, "Claw ram rod": {"*": "chrome"}, "Bell ram barrel": {"*": "graphite"}, "Bell ram rod": {"*": "chrome"}, "Ramp ram barrel": {"*": "graphite"}, "Ramp ram rod": {"*": "chrome"}, "Leg link": {"*": "graphite"}, "Claw ": {"*": "orange"},
         "Leg foot": {"*": "cast"}, "Leg tube": {"chrome": "cast", "mark": "cast"}, "Lift nozzle": {"cast": "bell", "chrome": "bell", "copper": "bell"}, "Bell ": {"cast": "bell", "graphite": "bell"}, "Spreader": {"cast": "graphite", "rubber": "graphite"}, "Cab spring": {"*": "orange"},
         "Crew door": {"armour2": "armour", "cast": "graphite", "slate": "slate2"}, "Ramp inner": {"cast": "graphite", "chrome": "graphite", "tread": "graphite"}, "Ramp outer": {"cast": "graphite", "tread": "graphite", "orange": "graphite"}, "Stair": {"cast": "graphite", "rubber": "graphite", "tread": "graphite"}, "Cab": {"chrome": "cast", "bone": "armour"}}


def plain(body, mat):
    """The finish a moving part wears from thirty metres."""
    for p, m in PLAIN.items():
        if body.startswith(p) and (p != "Cab" or body == "Cab"): return m.get("*", m.get(mat, mat)) if mat not in ("lens", "glass") else mat
    return mat


FAR = {"chassis2": "chassis", "armour2": "armour", "slate2": "slate", "bone": "armour", "mark": "armour", "ink": "graphite", "steel": "cast", "fastener": "cast", "weld": "graphite", "copper": "cast", "chrome": "cast",
       "titan": "bell", "throat": "graphite", "rubber": "graphite", "cable": "graphite", "dark": "graphite", "tread": "graphite", "strip": "lens", "injector": "graphite", "teal": "slate"}
# Through a window from thirty metres a room is five colours and its lamps.
FAR_ROOM = {"hoist": "chassis", "hteal": "hrib", "hdark": "hrib", "hand": "orange", "chand": "orange", "line": "hliner", "hink": "hgun", "grip": "hgun", "deck": "hgun", "hsteel": "hgun", "tool": "hgun", "hbolt": "hgun", "hpipe": "hgun", "hrubber": "hgun",
            "hcable": "hgun", "hvoid": "hgun", "strap": "orange", "web": "hgun", "board2": "board", "board3": "board", "bench": "board", "sage": "hrib", "trim": "panel", "cmark": "cream", "cink": "panel", "paper": "cream", "quilt": "cream", "blanket": "hide", "linen": "cream",
            "drape": "hrib", "belt": "panel", "oak": "board", "lino": "panel", "csteel": "panel", "china": "cream", "crubber": "panel", "cvoid": "panel", "screen": "panel", "mirror": "panel", "teallight": "amberlight", "glow": "amberlight"}
FAR.update(FAR_ROOM)
VERY_FAR = dict(FAR, orange="chassis", cast="graphite", bell="graphite", red="lens", green="lens", amber="lens", glass="graphite")


def row(key):
    """The fourteen numbers KST1 stores for a finish."""
    f = FINISH[key]
    return (*f["col"], *f["col2"], f["metal"], f["rough"], f["coat"], f["glow"], *f["grain"], float(f["glass"]))
