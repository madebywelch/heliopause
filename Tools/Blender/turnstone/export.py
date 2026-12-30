"""Build the Turnstone and write every asset the game loads. From the repository root, with Blender 5.3.1 and meshoptimizer 0.25:

MESHOPT=/path/to/libmeshopt.dylib blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/turnstone/export.py [-- --out DIR --level N]
"""
import argparse
import gzip
from pathlib import Path
import struct
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE)); sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
from parts import checked_export
import bpy
import numpy as np
import kit, shell, slim, screens, table, facts as F
import outside as O, within as I
from finish import AFAR, FAR_AWAY, FINISH, IN, LOW, NEAR, OUT, row

OUTDIR = HERE.parents[2] / "Assets/Heliopause/Models/Resources"
# File, how far it may stray in metres, what a wrong normal costs, and which paints look alike by then. The game draws a level from
# where its error is smaller than a pixel. The last three are one piece each: from there on the whole ship changes at once
LEVELS = [("Turnstone", .0004, .010, {}, False), ("TurnstoneNear", .002, .03, {}, False), ("TurnstoneMid", .006, .05, NEAR, False), ("TurnstoneLow", .013, .07, LOW, True), ("TurnstoneFar", .050, .10, AFAR, True), ("TurnstoneVeryFar", .085, .10, FAR_AWAY, True)]
GROUND = F.F1                                                                                      # the lower floor is Y 0 in the game
FLIP = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], "f4")
INSIDE = ("Workshop", "Lock", "Cab", "Loft", "Toilet", "Stores", "Stair well", "Stair frame", "Bulkhead", "Forward bulkhead", "Lower", "Ceiling", "Sloped", "Inner frames", "Window glass", "Drill room", "Aft bulkhead", "Door rails", "Landing")
WELL = ("Drum", "Tower foot", "Rack teeth", "Arm masts", "Riser", "Well", "Drive hose")
ROOMS = ("Well", "Lock", "Shop", "Cab", "Toilet")
SOLID = {n: n for n in ("Crew door", "Hose flap starboard", "Hose flap port", "Tower", "Drive", "Well", "Chute", "Boom", "Bell starboard", "Bell port", "Stair", "Hood", "Hatch fore", "Hatch aft", "Rail starboard", "Rail port", "Ram starboard", "Ram port", "Ram rod starboard", "Ram rod port", "Pipe", "String")}
SOLID.update({L["name"] + t: L["name"] + (t if t != " screws" else " foot") for L in F.LEGS for t in ("", " foot", " screws")}); SOLID["Boom middle"] = "Boom"; SOLID.update({"Drum starboard": "Hull", "Drum port": "Hull", **{"Lift " + e["name"]: "Hull" for e in F.LIFT}})
JOINED = dict(SOLID, **{q + n: q + n for q in ("Arm ", "Arm hand ", "Ladder ", "Drum ") for n in ("starboard", "port")}, **{q: q for q in ("Boom middle", "Drill head", "Tank 1 level", "Tank 2 level", "Well hose", "Well hose stowed")}, **{L["name"] + " screws": L["name"] + " screws" for L in F.LEGS}, **{f"Jaw {i}": "Well" for i in (1, 2, 3)}, Thumper="Fore starboard foot")
LAST = {**{k: k for k in ("Tower", "Hood", "Ram starboard", "Ram port", "Ram rod starboard", "Ram rod port", "Well", "Stair", "Boom", "Hull")}, **{L["name"] + t: L["name"] for L in F.LEGS for t in ("", " foot")}, "Hose flap starboard": "Hull", "Hose flap port": "Hull", "Bell starboard": "Hull", "Bell port": "Hull", "Crew door": "Hull"}


def draw():
    """The whole ship at work, but with nothing in its drums, no pipe in the hole, and one pipe and one drill head to draw many times."""
    c = bpy.data.collections.new("T"); bpy.context.scene.collection.children.link(c); shell.begin(c); O.LAMPS.clear(); I.LIGHTS.clear(); screens.FACES.clear()
    O.all_of(); I.all_of()
    O.pipe(shell.Bit("One pipe", 0, 1, "Pipe"), 0, 0, 0); O.head((0, 0, 0), "Drill head", name="One drill head"); shell.finish_all(); bpy.context.view_layer.update(); return c


def room(P):
    x, y, z = P[..., 0], P[..., 1], P[..., 2]; r = np.full(x.shape, 3); w = F.WC
    r[(z < 3.42) & (y < 6.72)] = 2; r[(z < 3.42) & (y < 6.72) & (x > .30)] = 1; r[(z < 2.48) & (x < -1)] = 2; r[y < 4.14] = 0
    r[(x > w["x"][0]) & (y > w["y"][0]) & (y < w["y"][1] - .02) & (z > F.F2 + .01)] = 4; return r


def gather(level):
    """{(path, part, body, finish): [(P, N)]}. A path is what is shown or hidden together."""
    asset, slack, turn, alike, whole = LEVELS[level]; kit.SLACK[0] = slack; c = draw(); dg = bpy.context.evaluated_depsgraph_get(); out, rims = {}, []; objs = []
    for o in c.objects:
        if o.type == "MESH" and len(o.data.polygons): objs.append((o.name.split(".")[0], o.parent.name[2:], *slim.corners(o, dg)))
    for n, b, P, N, M in objs:
        if n in ("Hull plate", "House plate", "Engine skin"): rims.append(slim.border(P))
    rims = np.concatenate(rims)
    for n, b, P, N, M in objs:
        if level > 3 and n in ("Flap inside", "Door inside"): continue                              # behind their skins, and nearer to them than this level is true
        if n.endswith(" backing"):
            if whole: continue
            P, N = slim.backing(P, N, rims); M = np.full(len(P), "black")
        if n.endswith((" edge", " return")) or n == "Plate edge": N = slim.soften(P)
        skin = n in SKINS or n.endswith((" edge", " return", " backing")); inner = n.startswith(INSIDE) or n == "Door inside" or b in ("Pool door", "Shop door", "Toilet door", F.STORE["name"], "Drill seat")
        mid = P.mean(1)
        if b != "Hull": where = np.full(len(P), b); 
        elif inner: where = np.array(ROOMS)[room(mid)] if n not in ("Toilet wall", "Toilet front", "Toilet back") else np.full(len(P), "Cab")
        elif n.startswith(WELL) or n in ("Sight glass", "Cutter") and mid[:, 2].mean() < 3.4 and mid[:, 1].mean() < 4.1: where = np.full(len(P), "Well")
        elif n == "Cutter": where = np.full(len(P), "Shop")
        else:
            k = slim.islands(P); y = np.array([mid[k == i, 1].mean() if skin or np.ptp(P[k == i][..., 1]) < 4 else 0.0 for i in range(k.max() + 1)])[k]; where = np.where(y > 4.2, "Bow", np.where(y < -1.88, "Stern", "Waist"))
        fine = np.zeros(len(P), bool)
        if level < 2 and not skin and not whole:
            k = slim.islands(P); big = np.array([np.ptp(P[k == i].reshape(-1, 3), 0).max() for i in range(k.max() + 1)]); fine = big[k] < .16                             # too small to throw a shadow anybody sees
        for m in np.unique(M):
            if m == "strip": f = np.array(["strip " + w if w in ROOMS and not n.startswith("Riser") else "strip sight" for w in where])
            else: f = np.where((where != "Well") & (inner or n == "Door inside"), IN[m], OUT[m])
            sel = M == m
            for key in sorted({*zip(where[sel].tolist(), f[sel].tolist(), fine[sel].tolist())}):                 # sorted, so that two machines write the same bytes
                w, g, small = key; s = sel & (where == w) & (f == g) & (fine == small)
                while str(g) in alike: g = alike[str(g)]
                if g is None: continue
                bb = b
                if whole:
                    if level > 3 and w in ROOMS and w != "Well": continue
                    if b != "Hull":
                        if b not in (SOLID if level > 3 else JOINED): continue
                        bb = (SOLID if level > 3 else JOINED)[b]
                    if level == 5:
                        if bb not in LAST or w == "Well" and b == "Hull" and not n.startswith(("Drum", "Tower foot")): continue
                        bb = LAST[bb]
                    path = "Afar"
                else: path = str(w)
                p, q = P[s], N[s]; thin = np.zeros(len(p), bool)
                if whole and (level < 5 or n in ("Tower", "Tower foot")) and not skin:                                                                 # rails and letters are thinner than the error. They stay as they are drawn
                    k = slim.islands(p); thin = np.array([np.sort(np.ptp(p[k == i].reshape(-1, 3), 0))[1] < 2.2 * slack for i in range(k.max() + 1)])[k] | (g == "mark")
                    if thin.any(): out.setdefault((f"Turnstone/{path}", "thin", "" if bb == "Hull" else bb, str(g)), []).append((p[thin], q[thin])); p, q = p[~thin], q[~thin]
                if len(p) and (skin or level):
                    # Separate finishes are reduced independently. Keep the common
                    # borders of folded plates and both colours of the engine casing.
                    options = slim.PRUNE | slim.PERMISSIVE if whole else slim.LOCK if n in ("Hull plate", "House plate", "Plate edge", "Engine skin") else 0
                    p, q = slim.simplify(p, q, slack * (.6 if skin else .5), turn, options)
                if len(p): out.setdefault((f"Turnstone/{path}", "canopy" if m == "canopy" and not inner and level < 4 else "fine" if small else "main", "" if bb == "Hull" else bb, str(g)), []).append((p, q))
    return out


SKINS = {"Hull plate", "Ring frame", "House plate", "Engine skin", "Cab lining", "Lower wall", "Drill room wall", "Canopy glass", "Side glass", "Chin glass", "Porthole glass", "Canopy post", "Cab post", "Landing", "Flap skin", "Flap inside", "Door skin", "Door inside", "Service gap", "Service hatch",
         "Aft bulkhead", "Bulkhead", "Forward bulkhead", "Lock wall", "Drill room floor", "Lower floor", "Cab floor", "Loft floor", "Drill room ceiling", "Ceiling edge", "Ceiling front", "Stair frame", "Toilet wall", "Toilet front", "Toilet back", "Drum deck", "Hose locker", "Door leaf"}


def plain(soup, share, keep, thin):
    """From afar a small body needs no paint for its small parts. What covers less than its share takes the paint of the rest."""
    area = lambda parts: sum(np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1).sum() for P, _ in parts); bodies = {}
    for key in soup: bodies.setdefault(key[2], []).append(key)
    for b, keys in bodies.items():
        if not b: continue
        size = {k: area(soup[k] + thin.get(k, [])) for k in keys}; most = max(size, key=size.get)
        for k in keys:
            if k != most and size[k] < share * sum(size.values()) and k[3] not in keep: soup[most] = soup[most] + soup.pop(k); thin.setdefault(most, []).extend(thin.pop(k, []))
    return soup


def pack(level):
    soup = gather(level); whole = LEVELS[level][4]; out = []; thin = {}
    if whole: thin = {k[:1] + ("main",) + k[2:]: soup.pop(k) for k in list(soup) if k[1] == "thin"}; [soup.setdefault(k, []) for k in thin]
    if whole: soup = plain(soup, (.14, .30, .30)[level - 3], ("lamp red", "orange"), thin)
    for key in sorted(soup):
        P = np.concatenate([p for p, _ in soup[key]] or [np.zeros((0, 3, 3))]); N = np.concatenate([n for _, n in soup[key]] or [np.zeros((0, 3, 3))])
        if whole and len(P): P, N = slim.simplify(P, N, LEVELS[level][1] * (.6 if level < 5 else 1), LEVELS[level][2], slim.PRUNE | slim.PERMISSIVE)
        if thin.get(key): P = np.concatenate([P] + [p for p, _ in thin[key]]); N = np.concatenate([N] + [n for _, n in thin[key]])
        if not len(P): continue
        N /= np.maximum(np.linalg.norm(N, axis=2, keepdims=True), 1e-9); a = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) > 1e-10; P, N = P[a], N[a]
        v = np.concatenate([np.round(P.reshape(-1, 3), 5), np.round(N.reshape(-1, 3), 3)], 1).astype("<f4") + 0.0; u, first, ix = np.unique(v, axis=0, return_index=True, return_inverse=True)
        order = np.argsort(first); rank = np.empty(len(order), int); rank[order] = np.arange(len(order)); out.append((key, u[order], rank[ix.ravel()].reshape(-1, 3)))
    return out


def write(path, batches):
    """KST1, the layout KestrelModel.Read knows. Every mesh lies where it stands at work."""
    used = sorted({b[0][3] for b in batches})
    with open(path, "wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", compresslevel=6, mtime=0) as f:
        num = lambda n: f.write(struct.pack("<i", n))
        def text(s): e = s.encode("utf8"); num(len(e)); f.write(e)
        f.write(b"KST1"); num(len(used))
        for k in used: text(FINISH[k]["name"]); f.write(struct.pack("<14f", *row(k)))
        num(len(batches))
        for (group, name, parent, mat), v, ix in batches:
            for t in (group, name, parent, FINISH[mat]["name"]): text(t)
            own = parent in ("Pipe", "Drill head"); f.write(struct.pack("<3f", 0, 0, 0)); w = np.concatenate([(v[:, :3] - (0, 0, 0 if own else GROUND)) @ FLIP.T, v[:, 3:] @ FLIP.T], 1).astype("<f4")
            num(len(w)); num(ix.size); f.write(w.tobytes()); f.write(ix[:, ::-1].astype("<i4").tobytes())


def main():
    a = argparse.ArgumentParser(); a.add_argument("--out"); a.add_argument("--level", type=int); a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    with checked_export.staged("Turnstone", Path(a.out) if a.out else OUTDIR, a.level is not None) as out:
        generate(a, out)


def generate(a, out):
    rows = []
    for i, level in enumerate(LEVELS):
        if a.level is not None and i != a.level: continue
        bpy.ops.wm.read_factory_settings(use_empty=True); kit.MAT.clear(); b = pack(i); p = out / (level[0] + ".bytes"); write(p, b); by = {}
        for q in b: by[q[0][0][10:]] = by.get(q[0][0][10:], 0) + len(q[2])
        print("LEVEL", level[0], "TRIANGLES", sum(len(q[2]) for q in b), "BATCHES", len(b), "BYTES", p.stat().st_size, sorted(by.items(), key=lambda q: -q[1])[:40], flush=True)
        rows.append(dict(asset=level[0], slack=level[1], whole=level[4], triangles=sum(len(q[2]) for q in b), batches=len(b)))
        if i == 0:
            v = np.concatenate([q[1][:, :3] for q in b if q[0][2] not in ("Pipe", "Drill head") and not q[0][2].endswith("screws")]); size = dict(low=table.pt(v.min(0)), high=table.pt(v.max(0))); seen = [dict(l) for l in O.LAMPS], list(I.LIGHTS), [dict(q) for q in screens.FACES]
    if a.level is None:
        circuit = lambda n: O.CIRCUIT.get(n.split()[0], "site") if n != "Beacon" else "red"; lit = dict(Bench="Shop", Bunk="Bunk", Loft="Cab", **{"Drill room": "Well", "Cab aft": "Cab"})
        table.write(out, [(l, circuit(l["name"])) for l in seen[0]], [(l, lit.get(l[0], l[0]).lower()) for l in seen[1]], seen[2], size, rows)


if __name__ == "__main__":
    main()
