"""Build the Swift and write every asset the game loads. From the repository root, with Blender 5.3.1 and meshoptimizer 0.25:

MESHOPT=/path/to/libmeshopt.dylib blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/swift/export.py [-- --out DIR --level N]
"""
import argparse
import gzip
from pathlib import Path
import struct
import sys
import time

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "parts")]; sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
from parts import checked_export
import bpy
import numpy as np
import forge, slim, motion, solids, table, ship as W
from paints import AFAR, FINISH, IN, LOW, NEAR, OUT, row

OUTDIR = HERE.parents[2] / "Assets/Heliopause/Models/Resources"
# File, how far it may stray in metres, what a wrong normal costs, and which paints look alike by then. The game draws a level from
# where its error is smaller than a pixel. The last three are one piece each: from there on the whole ship changes at once
LEVELS = [("Swift", .0004, .010, {}, False), ("SwiftNear", .002, .03, {}, False), ("SwiftMid", .006, .05, NEAR, False), ("SwiftLow", .013, .07, LOW, True), ("SwiftFar", .050, .10, AFAR, True), ("SwiftVeryFar", .085, .10, AFAR, True)]
FLIP = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], "f4")
SHELL = {"Hull plate", "Door skin"}
SHEET = {"Plate edges", "Doublers", "Pressings", "Door pressings"}          # lies on the shell in its paint. The game bends, burns and ices it with the plate below, but never tears it as a plate of its own
SKINS = SHELL | SHEET | {"Window frame", "Glass", "Canopy", "Door glass", "Door inside", "Lining", "Floor", "Bulkhead", "Well roof", "Arch", "Arch back", "Engine housing", "Sash", "Sash back", "Post", "Post back", "Pod skin", "Pod joint", "Reactor cover", "Rib", "Rail", "Rail slot", "Floor front", "Dent", "Fold"}
STRIPS = {"Fold", "Rib", "Rib edge", "Bulkhead edge", "Plate edges", "Doublers", "Door pressings", "Pressings"}          # so narrow that nobody sees a normal lean
ROUND = {"Doublers", "Door pressings"}          # plates with round corners. At 6 mm their upper and lower edge lose different points, and a corner opens into a slanted slit
ROOMS = ("Helm", "Porch", "Cabin", "Washroom")
INSIDE = {"Lining", "Window frame", "Floor", "Floor front", "Floor edge", "Fold", "Rib", "Rib edge", "Bulkhead", "Bulkhead edge", "Engine housing", "Furniture", "Alcove", "Drawer box", "Small things", "Soft", "Strips", "Sill", "Grip in", "Door inside", "Leaves", "Grips", "Post back", "Sash back"}
FAR_BODY = lambda b: "" if b == W.STORE["name"] or b.startswith(("Drawer", "Bunk", "Stick", "Throttle", "Roof", "Door ")) else b if not b.startswith(("Fan", "Strut", "Rod")) else {"Fan": "Engine", "Strut": "Leg", "Rod": "Leg"}[b.split()[0]] + b[b.index(" "):]


def most(*fns): return lambda *p: W.hi(*[fn(*p) for fn in fns])
# The cut edge of a sheet has to look away from the sheet. Here is what grows on that side. The flanges of a rib run from 12 to 28 mm off its middle
def ways():
    window = lambda X, Y, Z: W.where(X > .8, W.rect(Y, Z, W.DOOR["y"], 2.44, .43, .38, .17)); wells = [w[0] for w in W.wells()]
    return {"Reveal": most(*W.OPEN), "Well": most(*wells), "Rib edge": lambda X, Y, Z: np.abs(np.minimum.reduce([np.abs(Y - y) for y in (-1.95, -.93, .93)]) - .020), "Bulkhead edge": lambda *p: -most(*W.WALLS)(*p), "Post edge": lambda X, Y, Z: np.abs(X), "Sash edge": lambda *p: np.abs(W.sky_(*p) - .028), "Door edge": lambda *p: np.where(np.abs(window(*p)) < .02, window(*p), -W.door(*p))}
WAY = {}


def facing(P, grows):
    n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12); m = P.mean(1); turn = grows(*(m + n * .004).T) < grows(*(m - n * .004).T); P = P.copy(); P[turn] = P[turn][:, ::-1]; return P


def room(P):
    x, y, z = P[..., 0], P[..., 1], P[..., 2]; r = np.full(x.shape, "Cabin", object); r[y > W.AFT[0] + .03] = "Porch"; r[y > W.FORE[0] + .03] = "Helm"; r[(y < W.AFT[0] + .03) & (y > W.WET["wall"][0] + .02) & (x > W.WET["x"][0] + .02)] = "Washroom"; return r


def bay(P, N):
    """Cuts the woven wall by the bunk out of the lining. Returns what lies in it and the rest."""
    fore, aft = slim.cleave(P, N, (0, 1, 0), W.BAY["y"]); over, port = slim.cleave(*aft, (1, 0, 0), W.BAY["x"]); return port, tuple(np.concatenate(q) for q in zip(fore, over))


def gather(level):
    """{(path, part, body, finish): [(P, N)]}. A path is what is shown or hidden together, at a level of its own."""
    asset, slack, turn, alike, whole = LEVELS[level]; bpy.ops.wm.read_factory_settings(use_empty=True); forge.MAT.clear(); W.set_level(slack); c = W.build(); WAY.update(ways()); dg = bpy.context.evaluated_depsgraph_get(); out = {}
    for o in [o for o in c.objects if o.type == "MESH" and len(o.data.polygons)]:
        n, b = o.name.split(".")[0], o.parent.name[2:]; b = "" if b == "Hull" else b; P, N, M = slim.corners(o, dg); m = np.array(o.matrix_world); P = P @ m[:3, :3].T + m[:3, 3]; N = N @ m[:3, :3].T
        inner = n in INSIDE; skin = n in SKINS; mid = P.mean(1)
        if n in WAY: P = facing(P, WAY[n])
        if n.endswith((" edge", "Reveal", "Well", "Fold")): N = slim.soften(P)
        where = None if b else room(mid)
        for k in np.unique(M):
            s = M == k; f = (IN if inner else OUT)[str(k)]
            if b == W.STORE["name"] or b.startswith(("Drawer", "Bunk")): f = IN[str(k)]
            parts = [(f, P[s], N[s])]
            if n == "Lining":                                        # painted board above, a woven cloth one may lean on below, and the joints of the boards
                parts = []; hi_, lo_ = slim.cleave(P[s], N[s], (0, 0, 1), 1.88)
                if level < 2: line, lo_ = slim.cleave(*lo_, (0, 0, 1), 1.876); top_, r_ = slim.cleave(*hi_, (0, 0, 1), 2.863); second, r_ = slim.cleave(*r_, (0, 0, 1), 2.857); hi_ = tuple(np.concatenate(q) for q in zip(top_, r_)); parts += [("seam", *line), ("seam", *second)]
                for g, q in (("liner", hi_), ("cloth", lo_)):
                    if level > 1: parts.append((g, *q)); continue
                    for y in (-3.1, -2.42, -.45, .45, 1.9, 2.6): a_, r_ = slim.cleave(*q, (0, 1, 0), y + .003); j_, q2 = slim.cleave(*r_, (0, 1, 0), y - .003); parts.append(("seam", *j_)); parts.append((g, *a_)); q = q2
                    parts.append((g, *q))
                if "weave" not in alike: parts = [q for g, *q_ in parts for q in (zip(("weave", "liner"), *zip(*bay(*q_))) if g == "liner" else [(g, *q_)])]
                if level == 1:
                    # Reduce the liner and its hairline joints as a single surface.
                    # Simplifying each paint separately opens slits at the jamb.
                    paints = ("liner", "cloth", "seam", "weave")
                    points = np.concatenate([p for _, p, _ in parts])
                    normals = np.concatenate([q for _, _, q in parts])
                    ids = np.concatenate([np.full(len(p), paints.index(g)) for g, p, _ in parts])
                    points, normals, ids = slim.simplify_painted(points, normals, ids, slack * .6, turn)
                    parts = [(g, points[ids == i], normals[ids == i]) for i, g in enumerate(paints)]
            if n == "Fold" and k == "liner": parts = [*zip(("weave", "liner"), *zip(*bay(P[s], N[s])))]          # the folded edges go with their plates
            for g, p, q in parts:
                if not len(p): continue
                while g in alike: g = alike[g]
                # The jamb runs from the weather seal to the lining, behind the
                # glass. Keep the outer bead exposed and this return dry, even
                # where the next level would merge both into one finish.
                if not whole and n in ("Reveal", "Post edge", "Sash edge", "Door edge"): g = IN[str(k)]
                if g is None or whole and level > 3 and inner: continue
                bb = FAR_BODY(b) if whole else b; md = p.mean(1); ids = np.zeros(len(p), int)
                if whole: paths = np.full(len(p), "Swift/Afar", object)
                elif n in SHELL and not b: paths = np.full(len(p), "Swift/Shell", object)
                elif n in SHEET and not b: paths = np.full(len(p), "Swift/Sheet", object)
                elif g == "glass": paths = np.full(len(p), "Swift/Glass" if not b else "Swift/" + b, object)
                elif b.startswith(("Engine", "Fan")): paths = np.full(len(p), "Swift/Engines", object)
                elif b.startswith(("Leg", "Foot", "Strut", "Rod")): paths = np.full(len(p), "Swift/Legs", object)
                elif b == W.STORE["name"]: paths = np.full(len(p), "Swift/Washroom inside", object)
                elif b: paths = np.full(len(p), "Swift/Steps" if b.startswith("Step") else "Swift/" + ("Porch inside" if b.startswith("Drawer") else "Cabin inside" if b.startswith("Bunk") else "Helm inside" if b in ("Stick", "Throttle") else b), object)
                elif n == "Stern bell": paths = np.full(len(p), "Swift/Bell", object)
                elif n == "Alcove": paths = np.full(len(p), "Swift/Cabin inside", object)          # it reaches through the wall, but is only seen from the bunk
                elif inner:
                    r = room(md)
                    if n not in ("Lining", "Window frame", "Floor", "Fold", "Rib", "Rib edge", "Bulkhead", "Bulkhead edge"): k_ = slim.islands(p); r = np.array([str(room(md[k_ == i].mean(0)[None])[0]) for i in range(k_.max() + 1)], object)[k_]         # one thing stands in one room
                    paths = np.array([f"Swift/{q_} inside" for q_ in r], object)
                elif n in ("Well", "Well roof", "Belly eyes", "Lamps", "Machines", "Yoke", "Legs", "Leg nodes", "Steps"): paths = np.full(len(p), "Swift/Belly", object)
                else: paths = np.full(len(p), "Swift/Trim", object)
                fine = np.zeros(len(p), bool)
                if level < 2 and not skin and not inner: k_ = slim.islands(p); big = np.array([np.ptp(p[k_ == i].reshape(-1, 3), 0).max() for i in range(k_.max() + 1)]); fine = big[k_] < .12              # too small to throw a shadow anybody sees
                for w, small in sorted({*zip(paths.tolist(), fine.tolist())}):
                    t = (paths == w) & (fine == small); a_, b__ = p[t], q[t]
                    if whole and not skin:                           # what is thinner than the error stays as it is drawn
                        k_ = slim.islands(a_); thin = np.array([np.sort(np.ptp(a_[k_ == i].reshape(-1, 3), 0))[1] < 2.2 * slack for i in range(k_.max() + 1)])[k_]
                        if thin.any(): out.setdefault((w, "thin", bb, g), []).append((a_[thin], b__[thin])); a_, b__ = a_[~thin], b__[~thin]
                    if len(a_) and (skin or level) and (n != "Window frame" or level > 1) and not (level == 1 and n == "Lining"): a_, b__ = slim.simplify(a_, b__, LEVELS[1][1] if level == 2 and n in ROUND else slack * (1 if level == 1 and n in STRIPS else .6 if skin else .5), turn * (.15 if level and n in STRIPS else 1), slim.PRUNE | slim.PERMISSIVE if whole else 0)
                    if len(a_): out.setdefault((w, "canopy" if n == "Canopy" and not whole else "fine" if small else "main", bb, g), []).append((a_, b__))
    return out


def pack(level):
    soup = gather(level); _, slack, turn, _, whole = LEVELS[level]; out, thin = [], {k[:1] + ("main",) + k[2:]: soup.pop(k) for k in list(soup) if k[1] == "thin"}; [soup.setdefault(k, []) for k in thin]
    for key in sorted(soup):
        P = np.concatenate([p for p, _ in soup[key]] or [np.zeros((0, 3, 3))]); N = np.concatenate([n for _, n in soup[key]] or [np.zeros((0, 3, 3))])
        if whole and len(P): P, N = slim.simplify(P, N, slack * (.6 if level < 5 else 1), turn, slim.PRUNE | slim.PERMISSIVE)
        if thin.get(key): P = np.concatenate([P] + [p for p, _ in thin[key]]); N = np.concatenate([N] + [n for _, n in thin[key]])
        N = N / np.maximum(np.linalg.norm(N, axis=2, keepdims=True), 1e-9); a = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) > 1e-10; P, N = P[a], N[a]
        if not len(P): continue
        v = np.concatenate([np.round(P.reshape(-1, 3), 5), np.round(N.reshape(-1, 3), 3)], 1).astype("<f4") + 0.0; u, first, ix = np.unique(v, axis=0, return_index=True, return_inverse=True)
        order = np.argsort(first); rank = np.empty(len(order), int); rank[order] = np.arange(len(order)); out.append((key, u[order], rank[ix.ravel()].reshape(-1, 3)))
    return out


def write(path, batches):
    """KST1, the layout KestrelModel.Read knows. Every mesh lies where it stands in the state `drawn`."""
    used = sorted({b[0][3] for b in batches})
    with open(path, "wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", compresslevel=6, mtime=0) as f:
        num = lambda n: f.write(struct.pack("<i", n))
        def text(s): e = s.encode("utf8"); num(len(e)); f.write(e)
        f.write(b"KST1"); num(len(used))
        for k in used: text(FINISH[k]["name"]); f.write(struct.pack("<14f", *row(k)))
        num(len(batches))
        for (group, name, parent, mat), v, ix in batches:
            for t in (group, name, parent, FINISH[mat]["name"]): text(t)
            f.write(struct.pack("<3f", 0, 0, 0)); w = np.concatenate([(v[:, :3] - (0, 0, W.FLOOR)) @ FLIP.T, v[:, 3:] @ FLIP.T], 1).astype("<f4")
            num(len(w)); num(ix.size); f.write(w.tobytes()); f.write(ix[:, ::-1].astype("<i4").tobytes())


def main():
    a = argparse.ArgumentParser(); a.add_argument("--out"); a.add_argument("--level", type=int, action="append"); a.add_argument("--rough", action="store_true"); a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    with checked_export.staged("Swift", Path(a.out) if a.out else OUTDIR, a.level is not None) as out:
        generate(a, out)


def generate(a, out):
    rows, ends = [], None
    for i, level in enumerate(LEVELS):
        if a.level is not None and i not in a.level: continue
        t = time.time(); b = pack(i); p = out / (level[0] + ".bytes"); write(p, b); by = {}
        for q in b: by[q[0][0][6:]] = by.get(q[0][0][6:], 0) + len(q[2])
        print("LEVEL", level[0], "TRIANGLES", sum(len(q[2]) for q in b), "BATCHES", len(b), "BYTES", p.stat().st_size, f"{time.time() - t:.0f} s", sorted(by.items(), key=lambda q: -q[1]), flush=True)
        rows.append(dict(asset=level[0], slack=level[1], whole=level[4], triangles=sum(len(q[2]) for q in b), batches=len(b)))
        if ends is None: v = np.concatenate([q[1][:, :3] for q in b if not q[0][2].startswith("Step")]); ends = v.min(0), v.max(0)
        names = {q[0][2] for q in b} - {""}; motion.build(); lost = names - set(motion.BODIES)
        if lost: raise SystemExit(f"No motion for {lost}")
    solids.build(); table.write(out, *ends, rows)


if __name__ == "__main__":
    main()
