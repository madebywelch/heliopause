"""The Dray while she is being built: five states out of her own parts, for the yard at home.

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/dray/slip.py [-- --level N] [--out FOLDER]

One file for each distance holds every part once. The path of a batch says in which states it stands, "DraySlip 2-4" is
there from the ribs until the skin closes over it. No finished ship is changed by this file.

1 keel and legs   the fore frame, the spine and the engine cradles stand on her own four legs, the floor frames lie on blocks
2 ribs            hoops of hold, lock, cell and cab, the arms, the stern frame, the springs
3 floors, tanks   decks, bottles, reactor, winches, tank fairings
4 half skinned    from the stern forward. The gas tight wall runs one bay ahead of the plates, the lowest strake ahead of the rest
5 skinned         no engines, no lift units, no jets, no lamps, no looms, no helm: those are set by hand
"""
import argparse
import sys
from pathlib import Path
from types import SimpleNamespace

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE)); sys.dont_write_bytecode = True
from hull import RIBS
from hullwork import *
from kit import HEAD, Kit
import kst
from dray import Ship
from cockpit import CabRoom
from lock import LockRoom

OUT = HERE.parents[2] / "Assets/Heliopause/Models/Resources"
LEVELS = {0: "DraySlip", 1: "DraySlipNear", 2: "DraySlipFar", 3: "DraySlipVeryFar"}
CUT = RIBS[7]                                             # the plates of the hold end here while she is half skinned
LOOMS = {"cable", "orange", "copper", "teal"}
HEADS = len(HEAD[0])


class SlipKit(Kit):
    """Asks for every solid in which states it stands, by the step that draws it and the place where it lies."""
    when = None

    def raw(self, p, n, mat):
        if not self.seen() or not len(p): return
        p, n = np.asarray(p, "f4").reshape(-1, 3), np.asarray(n, "f4").reshape(-1, 3)
        if self.body == "Crew door": p = p + np.array((-DOOR["out"], DOOR["slide"], 0), "f4")
        # One call draws a whole row of bolts, and each of them goes with its own plate
        for i in range(0, len(p), HEADS) if mat == "fastener" and len(p) % HEADS == 0 else (0,):
            q, m = (p[i:i + HEADS], n[i:i + HEADS]) if mat == "fastener" and len(p) % HEADS == 0 else (p, n)
            states = self.when(self.group, mat, q.min(0), q.max(0))
            if states: self.out.setdefault((states, self.body, mat), []).append((q, m))

    # What runs the whole length of the hold is laid in two lengths, so that one of them can wait
    def parted(self, y0, y1, draw):
        cut = {"Hold skin": RIBS[8], "Hold roof": RIBS[6]}.get(self.group) if abs(y1 - y0) > 9 else None
        for a, b in ((y0, cut), (cut, y1)) if cut else ((y0, y1),): draw(a, b)

    def span(self, x1, x2, y1, y2, z1, z2, mat, r=None):
        self.parted(y1, y2, lambda a, b: Kit.span(self, x1, x2, a, b, z1, z2, mat, r))

    def prism(self, poly, axis, a, b, mat, r=None):
        if axis != "y": return Kit.prism(self, poly, axis, a, b, mat, r)
        self.parted(a, b, lambda p, q: Kit.prism(self, poly, axis, p, q, mat, r))

    def slab(self, poly, t, mat, lift=0.0, r=None):
        ys = [p[1] for p in poly]; lo, hi = min(ys), max(ys)
        self.parted(lo, hi, lambda a, b: Kit.slab(self, [(p[0], a if p[1] == lo else b, p[2]) for p in poly] if (a, b) != (lo, hi) else poly, t, mat, lift, r))


class Slip(Ship):
    def __init__(self, lod=0):
        super(Ship, self).__init__(lod); k = self.k; k.__class__ = SlipKit; k.when = self.when; k.fasteners = None; self.merge = {}
        for self.step in ("spine", "portal", "arms", "keel", "hold", "door", "stair", "stern", "cab", "legs", "engines", "lifts", "jets", "stations", "bottles", "reactor", "radiators", "walk", "floorframes", "blocks", "ribs", "cage", "floors"):
            getattr(self, self.step)()
        self.park()
        if lod <= 1:
            # Keep the gangway clear through the unfinished lock into the cab.
            self.step = "access"
            with k.on(group="Slip", tier=1, r=.004):
                k.span(-2.55, 2.2, 4.70, 7.91, DECK - .04, DECK, "deck")
                for x in (-.27, .27):
                    k.span(x - .042, x + .042, 13.56, 14.35, CAB, CAB + .035, "orange")
                for x in (-NAC["x"], NAC["x"]):
                    k.ring((x, -7.15, 3.36), Z, .73, .66, .05, "orange", 40)
            lock = LockRoom(lod)
            lock.k = k
            lock.steps()
            self.step = "helm"
            cab = CabRoom(lod)
            cab.cab_shell()  # Window planes for the binnacle stays. Leave the lining off the slip.
            cab.k = k
            with cab.inside("Cab inside", "Cab and cell", "Cab"):
                cab.pilot_seat()
                cab.consoles()
                cab.binnacles()

    def when(self, g, m, lo, hi):
        """First and last state in which a solid stands, or nothing for what comes after the skin."""
        s, (x, y, z), size = self.step, (lo + hi) / 2, hi - lo; x = abs(x)
        if s == "helm": return "8-8"
        if s in ("lifts", "jets") or s == "engines" and (g != "Nacelles" or m == "graphite" and size[0] > 1.9 and -10.7 < y < -6.4):
            return "6-8" if lo[0] + hi[0] < 0 else "7-8"
        if m in ("mark", "ink"): return "5-5"
        if s in OWN: return OWN[s] if isinstance(OWN[s], str) else OWN[s](z)
        if s == "spine": return "2-5" if z < 4.77 and x > 1.1 else "1-5"                       # the straps that carry the hold come with its ribs
        if s == "portal": return "5-5" if m == "graphite" else "1-5"
        if s == "arms": return "3-5" if g == "Winches" else "2-5"
        if s == "keel":
            if m == "cable": return None
            if g == "Bumper": return "5-5" if m == "rubber" else "2-5"
            if m == "fastener" and (y > 16 or z > 1.43): return "2-5"                              # of the bumper and of the feet of the springs
            return "2-5" if g == "Springs" else "1-5" if m in ("chassis", "chassis2", "fastener") else "3-5"
        if s == "hold":
            if g == "Sill": return "1-5"
            if g == "Hold belly":
                if m == "chassis": return "1-5"
                if m == "graphite" and size[1] > 9 and size[0] > 3: return "3-5"
                return skin(y, 0) if m in ("slate2", "fastener") else "5-5"
            if m in ("slate2", "slate") and size[1] > 4: return "4-5" if y < 0 else "5-5"                       # wall and roof in two lengths
            # Each rib strap covers a joint, so it comes with the plate behind it
            return skin(y, 1 if z < 1.66 else -1 if z > 3.645 else 0)
        if s == "stern": return "2-5" if g == "Stern frame" and m != "rubber" else "5-5"
        if s == "cab":
            if m == "slate2" and lo[1] > 12.70 and hi[1] < 13.0 and size[0] > 2: return "2-5"      # the ring that ties cell and cab
            if x > 1.55 and 2.3 < z < 3.05 and y < 12.7: return "3-5"                            # tank fairings
            return "4-5" if y < 11.45 else "5-5"
        if s == "engines":
            return "1-5" if m in ("chassis", "chassis2") else "5-5" if y > -7.9 or size[1] > 3 else "4-5"
        if s == "reactor": return "4-5" if m == "armour2" or m == "fastener" else "3-5"
        if s == "radiators": return "4-5" if y < 0 else "5-5"
        if s == "walk": return None if m in LOOMS or g != "Service walk" and g != "Cable tray" else "5-5"
        return {"legs": "1-5", "bottles": "3-5"}.get(s, "5-5")

    def lamp(self, *_, **__):
        """Lamps come with the wiring."""

    # ---------------------------------------------------------------- what the finished ship hides
    def floorframes(self):
        """The grillage of the hold: a frame under every rib and two keelsons in line with the rails of the cab."""
        k = self.k
        with k.on(group="Slip", tier=3, r=.004):
            for y in RIBS[1:-1]: self.rolled((-2.125, y, 1.078), (2.125, y, 1.078), .11, .176, "hrib", Z, .018, .014, .42, .06)
            for s in (1, -1): k.ibeam((s * 1.05, RIBS[0] + .02, 1.074), (s * 1.05, RIBS[-1] - .16, 1.074), .13, .160, "hrib", Z, .014, .018)
        with k.on(group="Slip", tier=2, r=.006):                                             # packing between ring frame and hoop, where the plates will end
            for s in (1, -1):
                for j, y in enumerate(NAC["rings"][:4]):
                    a, b = (octo(s * NAC["x"], NAC["z"], NAC["h"] + d, NAC["cut"] + .586 * d) for d in (-.03, .060))
                    for i in range(8):
                        if i == 0 and j < 2: continue
                        for t in (.22, .78): p, q = (lerp((c[i][0], y, c[i][1]), (c[(i + 1) % 8][0], y, c[(i + 1) % 8][1]), t) for c in (a, b)); k.beam(p, q, .10, .10, "chassis", Y)

    def blocks(self):
        """Timber under the sills and the rails, until ribs and straps are closed and she hangs in her own frame. They reach into the ground, which is never quite flat."""
        k = self.k; r = random.Random(4)
        def stack(x, y, top):
            z = -.30; along = False; n = 6; h = (top - z) / n
            for i in range(n):
                along = not along
                for e in (-.27, .27) if i < n - 1 else (0,):
                    d = r.uniform(-.018, .018); q = .96 + r.uniform(-.07, .07)
                    k.box((x + (e if along else d), y + (d if along else e), z + h * (i + .5)), (.20, q, h - .004) if along else (q, .20, h - .004), "board2", Matrix.Rotation(r.uniform(-.03, .03), 3, "Z"))
        with k.on(group="Slip", tier=3, r=.010):
            for s in (1, -1):
                for i in (1, 4, 8, 12): stack(s * 2.33, RIBS[i], .932)
                for y in (11.68, 15.45): stack(s * 1.05, y, 1.021)

    def ribs(self):
        """The hoops of the hold as its inside shows them, carried on through the lock: post, inner flange, knee with a hole, beam."""
        k = self.k; d = DOOR["y"]
        for i, y in enumerate(RIBS):
            y = min(max(y, RIBS[0] + .095), RIBS[-1] - .07)
            for s in (1, -1):
                low = 3.50 if s < 0 and d[0] - .05 < y < d[1] + .05 else 1.21                     # the crew door stands in this one
                with k.on(group="Slip", tier=3, r=.005): k.span(s * 2.215, s * 2.413, y - .0075, y + .0075, low, 4.12, "hrib", 0); k.span(s * 2.200, s * 2.216, y - .085, y + .085, low, 4.05, "hrib")
                with k.on(group="Slip", tier=2, r=.004): k.span(s * 2.386, s * 2.402, y - .055, y + .055, low, 4.12, "hrib")
                with k.on(group="Slip", tier=1, r=.003):
                    w = [(s * 2.215, 3.42), (s * 2.215, 4.05), (s * 1.70, 4.05), (s * 1.70, 3.98)]
                    if low < 2: k.web(w if s > 0 else w[::-1], [(s * 2.085, 3.905, .062)], "y", y - .006, y + .006, "hrib"); k.beam((s * 2.206, y, 3.41), (s * 1.694, y, 3.976), .11, .012, "hrib", (s * -.5, 0, -.5)); k.ring((s * 2.085, y, 3.905), Y, .070, .060, .018, "hrib", 20, 0)
                    for z in seams(low + .35, 3.75, 6): k.span(s * 2.217, s * 2.386, y - .050, y + .050, z - .006, z + .006, "hrib", 0)
                    if low < 2: k.prism([(s * 2.216, 1.20), (s * 1.98, 1.20), (s * 1.98, 1.23), (s * 2.216, 1.52)], "y", y - .007, y + .007, "hrib")      # bracket down to the floor frame
                k.bolts([(s * 2.200, y + q, z) for q in (-.060, .060) for z in seams(low + .17, 3.36, 7) if low < 2], -X * s, .010)
            with k.on(group="Slip", tier=3, r=.004): k.span(-2.20, 2.20, y - .007, y + .007, 4.064, 4.186, "hrib", 0); k.span(-2.215, 2.215, y - .055, y + .055, 4.050, 4.064, "hrib"); k.span(-2.28, 2.28, y - .055, y + .055, 4.186, 4.200, "hrib")
            with k.on(group="Slip", tier=2, r=.004):
                for s in (1, -1): k.beam((s * 2.392, y, 4.10), (s * 2.12, y, 4.345), .10, .020, "hrib", (s, 0, 1)); k.span(s * 2.10, s * 2.13, y - .05, y + .05, 4.195, 4.355, "hrib")
            with k.on(group="Slip", tier=1, r=.003):
                for x in (-1.4, -.28, .28, 1.4): k.span(x - .006, x + .006, y - .050, y + .050, 4.064, 4.186, "hrib", 0)
        a, b = RIBS[0] + .04, RIBS[-1] - .02
        with k.on(group="Slip", tier=2, r=.003):
            for x in (-1.92, -1.15, -.38, .38, 1.15, 1.92): k.span(x - .025, x + .025, a, b, 4.198, 4.352, "hrib", 0)       # purlins under the roof plates
            for z in (1.64, 2.65, 3.645):                                              # stringers where the plates of the wall will meet
                for s in (1, -1):
                    for p, q in ((a, b),) if s > 0 or z > 3.5 else ((a, d[0] - .08), (d[1] + .08, b)):
                        k.span(s * 2.384, s * 2.436, p, q, z - .035, z - .023, "hrib", 0); k.span(s * 2.424, s * 2.436, p, q, z - .035, z + .035, "hrib", 0)
            for y in (d[0] - .06, d[1] + .06): k.span(-2.29, -2.436, y - .035, y + .035, 1.21, 4.12, "hrib")                    # posts of the crew door and the beam over it
            k.span(-2.30, -2.436, d[0] - .06, d[1] + .06, 3.47, 3.54, "hrib")

    def cage(self):
        """Cell and cab are a cage of posts under the straps one sees outside. It stands on the four springs."""
        k = self.k; both = lambda P: P + [(-x, *q) for x, *q in reversed(P)]
        def hoop(P, w=.085, h=.085):
            for p, q in zip(P, P[1:] + P[:1]):
                e = (V(q) - V(p)).normalized() * .035; o = (V(p) + V(q)) / 2 - V((0, 12.2, 3.65)); k.ibeam(V(p) - e, V(q) + e, w, h, "hrib", o, .014, .016)
        sec = [(x - .155, z + (.075 if z < 3 else -.17 if z > 4.9 else 0)) for x, z in CELL]
        with k.on(group="Slip", tier=3, r=.004):
            for y in (8.06, 9.84, 11.24, 12.62): hoop([V((x, y, z)) for x, z in both(sec)])
            for s in (1, -1):
                for x, z in sec: k.beam((s * x, 8.06, z), (s * x, 12.80, z), .070, .070, "hrib")
                k.ibeam((s * 1.05, 8.06, 2.415), (s * 1.05, 12.95, 2.415), .11, .15, "hrib", Z, .014, .018)              # over the springs
                k.ibeam((s * 1.05, 12.80, 2.255), (s * 1.05, 14.85, 2.255), .11, .16, "hrib", Z, .014, .018)
        with k.on(group="Slip", tier=2, r=.004):
            for y in (8.95, 10.54, 11.93): hoop([V((x, y, z)) for x, z in both(sec)], .055, .070)
        eye = V((0, 13.6, 3.7)); into = lambda p: p + (eye - p).normalized() * .17; N = range(len(RING))
        ring = [[into(V(p)) for p in ((-RING[i][0], CAB_Y + .06, RING[i][1]), (-RING[i][0], FACE[i][2], RING[i][1]), (-FACE[i][0], FACE[i][1], RING[i][1]), (FACE[i][0], FACE[i][1], RING[i][1]), (RING[i][0], FACE[i][2], RING[i][1]), (RING[i][0], CAB_Y + .06, RING[i][1]))] for i in N]
        with k.on(group="Slip", tier=3, r=.006):
            for P in ring:
                for p, q in zip(P, P[1:]): k.beam(p, q, .070, .070, "hrib")
            for a, b in zip(ring, ring[1:]):
                for p, q in zip(a, b): k.beam(p, q, .070, .070, "hrib", Y)
            for j in (0, 3): k.beam(ring[j][0], ring[j][5], .070, .070, "hrib"); k.beam(ring[j][1], ring[j][4], .070, .070, "hrib")
        with k.on(group="Slip", tier=1, r=.004):                                             # a cast node where posts and rails meet
            for P in ring:
                for p in P: k.box(p, (.115, .115, .115), "hrib")

    def floors(self):
        """Decks. In the hold they lie on the floor frames, in the cell on joists between the hoops, open over the steps."""
        k = self.k; rails = (-2.075, -.36, .72, 2.075); edges = [-2.20] + [x + s * .035 for x in rails for s in (-1, 1)] + [2.20]
        with k.on(group="Slip", tier=2, r=.004):
            k.span(-2.19, 2.19, RIBS[0] + .018, RIBS[-1] - .06, 1.172, DECK - .016, "hvoid", 0)
            for a, b in zip(RIBS, RIBS[1:]):
                for i in range(0, len(edges), 2): k.span(edges[i] + .004, edges[i + 1] - .004, max(a, RIBS[0] + .02) + .004, min(b, RIBS[-1] - .06) - .004, DECK - .016, DECK, "deck")
        with k.on(group="Slip", tier=2, r=.005):
            x0, x1, y1 = STEPS["x"][0], STEPS["x"][1], STEPS["y"] + STEPS["run"] * STEPS["n"]
            for a, b, y, e in ((-1.20, x0, 8.10, y1), (x1, 1.20, 8.10, y1), (-1.20, 1.20, y1, 11.24), (-1.20, 1.20, 11.25, 12.80), (-1.24, 1.24, 12.81, 14.35)): k.span(a + .004, b - .004, y + .004, e - .004, CAB - .030, CAB, "deck")
            for y in (9.72, 10.54, 11.24, 11.93, 12.62, 13.4, 14.2): k.span(-1.20, 1.20, y - .03, y + .03, CAB - .11, CAB - .030, "hrib")


def skin(y, ahead):
    """Plates go on from the stern forward. ahead is how many bays a strake runs in front of the middle one."""
    return "4-5" if y < CUT + ahead * (RIBS[1] - RIBS[0]) + .15 else "5-5"


# The ribs vanish behind the skin of the hold. Through the panes of the cab one still sees its cage and its floor.
OWN = {"floorframes": lambda z: "1-2" if z < 2 else "1-5", "blocks": "1-3", "ribs": "2-4", "cage": "2-5", "floors": lambda z: "3-4" if z < 2 else "3-5"}


def pack(ship):
    """States 1-5 are the hull. On top of skin 5, add port (6), starboard (7), helm (8)."""
    out = []
    for states in sorted({k[0] for k in ship.k.out}):
        own = {}
        for (w, _, m), parts in ship.k.out.items():
            if w == states: own.setdefault(("Slip", "", m), []).extend(parts)
        for key, *rest in kst.pack(SimpleNamespace(outside=True, merge={}, k=SimpleNamespace(lod=ship.k.lod, out=own, pivots={}))): out.append((("DraySlip " + states, "Slip", "", key[3]), *rest))
    return out


def main():
    a = argparse.ArgumentParser(); a.add_argument("--level", type=int, choices=LEVELS); a.add_argument("--out", type=Path, default=OUT)
    a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    a.out.mkdir(parents=True, exist_ok=True)
    for lod in LEVELS if a.level is None else (a.level,):
        batches = pack(Slip(lod)); path = a.out / (LEVELS[lod] + ".bytes"); kst.write(path, batches); kst.read(path)
        row = []
        for n in range(1, 6):
            there = [b for b in batches if int(b[0][0][-3]) <= n <= int(b[0][0][-1])]
            row.append(f"{n}: {sum(len(b[3]) for b in there)} in {len(there)}")
        print("SLIP", path.name, path.stat().st_size, "bytes, triangles in draws,", ", ".join(row), flush=True)


if __name__ == "__main__":
    main()
