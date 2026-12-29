"""Finishes. A paint of the drawing becomes one finish of the game. HullFinish.cs reads two things from a name: where it is
(Gear, Drive, Entry for the lock where boots go, else the cabin) and, last, what class of material it is.
The rooms keep the finishes of the Dray, whose joinery they are, under the Heron's name."""
import sys
from pathlib import Path
sys.path.append(str(Path(__file__).resolve().parents[1] / "dray"))
import finish as dray


def rgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + .055) / 1.055) ** 2.4 if x > .04045 else x / 12.92 for x in c)


def _f(name, col, metal=0.0, rough=.5, coat=0.0, glow=0.0, col2=None, grain=(0, 0, 0), glass=0):
    return dict(name=name, col=rgb(col), col2=rgb(col2 or col), metal=metal, rough=rough, coat=coat, glow=glow, grain=grain, glass=glass)


FINISH = {
    # Outside. Cream is hull, teal is belly and machinery, orange takes hold of the load or of a hand, graphite only carries
    "white": _f("Heron hull  /  Gear  /  Enamel", "d6cdb9", .05, .34, .25),
    "teal": _f("Heron belly  /  Gear  /  Enamel", "153f46", .05, .36, .25),
    "orange": _f("Heron hands on  /  Gear  /  Enamel", "ae5606", .05, .38, .20),
    "graphite": _f("Heron frames  /  Gear  /  Enamel", "303437", .10, .46, .06),
    "steel": _f("Heron steel  /  Gear  /  Hydraulic union", "a9aaa8", .95, .28),
    "rail": _f("Heron rails  /  Gear  /  gunmetal", "7f8282", .55, .52),
    "chrome": _f("Heron  /  Gear  /  Polished piston", "cfd0ce", .95, .14),
    "rod": _f("Heron leg rod  /  Gear  /  gunmetal", "34383a", .55, .34),
    "pale seam": _f("Heron joints from afar  /  Gear  /  Enamel", "aaa292", .05, .42),
    "seam": _f("Heron joints  /  Gear  /  Enamel", "7d7769", .05, .45),
    "rubber": _f("Heron rubber  /  Gear  /  rubber", "161718", 0, .60),
    "cable": _f("Heron rope  /  Gear  /  Satin titanium", "6d6f70", .85, .40),
    "tread": _f("Heron tread  /  Gear  /  Carborundum tread", "3b3e3f", .1, .62),
    "void": _f("Heron recesses  /  Gear  /  air gap", "0a0b0c", 0, .66),
    "bell": _f("Heron  /  Drive  /  Nickel superalloy", "6a625a", .90, .36),
    "throat": _f("Heron  /  Drive  /  Carbon throat", "0b0b0c", .1, .70),
    "eye": _f("Heron cameras / Porcelain", "0a1114", 0, .08),
    "dark glass": _f("Heron glass from afar / Porcelain", "10181b", 0, .10),
    "walls": _f("Heron cabin lining / Enamel", "cfc6b1", 0, .55),
    # Lamps, one finish for each circuit
    "lamp head": _f("Heron lamp / head", "ffdfb2", 0, .2, .5, 7), "lamp work": _f("Heron lamp / work", "ffdfb2", 0, .2, .5, 7), "lamp load": _f("Heron lamp / load", "ffdfb2", 0, .2, .5, 7), "lamp entry": _f("Heron lamp / entry", "ffdfb2", 0, .2, .5, 6),
    "lamp red": _f("Heron lamp / red", "ff2a14", 0, .22, .5, 5), "lamp green": _f("Heron lamp / green", "35ff6e", 0, .22, .5, 3), "beacon": _f("Heron lamp / beacon", "ff8a30", 0, .22, .5, 5),
    "pin lamp": _f("Heron lamp / pins", "35ff6e", 0, .22, .5, 2.5), "feet lamp": _f("Heron lamp / feet", "35ff6e", 0, .22, .5, 2.5),
    **{"strip " + r.lower(): _f("Heron lamp / " + r.lower(), "ffd7a2", 0, .3, 0, 4.2) for r in ("Cab", "Lock", "Store", "Bunk", "Bench")},
}
for q in ("hteal", "hrib"): dray.FINISH[q]["name"] = dray.FINISH[q]["name"].replace("Entry Dray", "Dray cabin")                              # nobody carries freight past them
FINISH.update({k: dict({q: f[q] for q in ("col", "col2", "metal", "rough", "coat", "glow", "grain", "glass")}, name=f["name"].replace("Dray", "Heron")) for k, f in dray.FINISH.items() if k not in FINISH and ("Entry Dray" in f["name"] or "Dray cabin" in f["name"] or k in ("glass", "mirror", "glow"))})
OUT = dict(cream="white", teal="teal", orange="orange", graphite="graphite", steel="steel", chrome="chrome", rail="rail", rod="rod", rubber="rubber", cable="cable", tread="tread", bell="bell", throat="throat", eye="eye", pane="glass", lining="walls", green="lamp green", red="lamp red", beacon="beacon", void="void", seam="seam", **{"pale seam": "pale seam"},
           **{k: k for k in ("lamp head", "lamp work", "lamp load", "lamp entry")})
ROOM = {"chassis": "graphite", "slate": "graphite", "slate2": "graphite", "armour": "cream", "armour2": "cream", "bone": "cream", "ink": "cink", "cast": "hsteel", "fastener": "hbolt", "dark": "cvoid"}                # joinery that borrows a paint from the Dray's outside

# From here on some finishes look alike: from 6 m, 13 m, 50 m, and 85 mm of error on. The first is for rooms seen through a window
FEW = {"hdark": "hrib", "line": "cmark", "hink": "cink", "hbolt": "hsteel", "tool": "csteel", "fastener": "csteel", "hcable": "hrubber", "crubber": "hrubber", "cvoid": "hrubber", "hvoid": "hrubber", "strap": "chand", "hand": "chand", "web": "belt", "board": "oak", "board2": "oak", "board3": "oak", "bench": "oak", "hpipe": "csteel", "hgun": "panel", "hsteel": "csteel", "paper": "cream", "linen": "cream", "drape": "sage", "china": "cream", "mirror": "csteel",
       "blanket": "hide", "belt": "panel", "screen": "hrubber", "cmark": "cream", "cink": "panel", "walls": "cream", "hliner": "cream", "deck": "lino", "grip": "lino", "quilt": "cream", "void": "rubber", "throat": "rubber", "eye": "rubber"}
LOW = dict(FEW, **{"tread": "graphite", "rubber": "graphite", "hrubber": "panel", "chrome": "steel", "rail": "steel", "cable": "steel", "strip lock": "strip cab", "strip store": "strip cab", "strip bench": "strip cab", "pin lamp": "strip cab", "feet lamp": "strip cab", "strip bunk": "strip cab", "hteal": "teal", "sage": "panel", "hrib": "cream", "csteel": "steel", "oak": "hide", "lamp load": "lamp work", "lamp entry": "lamp work", "chand": "orange", "trim": "panel", "glow": "strip cab"})
AFAR = dict(LOW, **{"glass": "dark glass", "rod": "graphite", "lamp work": "lamp head", "lamp red": None, "lamp green": None, "steel": "graphite", "bell": "graphite"})


def row(k):
    f = FINISH[k]; return [*f["col"], *f["col2"], f["metal"], f["rough"], f["coat"], f["glow"], *f["grain"], f["glass"]]
