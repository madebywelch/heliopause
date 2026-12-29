"""Build the Heron and write every asset the game loads. From the repository root, with Blender 5.3.1 and meshoptimizer 0.25:

MESHOPT=/path/to/libmeshopt.dylib blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/heron/export.py [-- --out DIR --level N]
"""
import argparse
import gzip
from pathlib import Path
import struct
import sys
import time

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "parts")]; sys.path.append(str(HERE.parent / "dray")); sys.dont_write_bytecode = True
import bpy
import numpy as np
import checked_export, forge, slim, shape, outside as O, rooms as R
from size import *
from paints import AFAR, FEW, FINISH, LOW, OUT, ROOM, row

OUTDIR = HERE.parents[2] / "Assets/Heliopause/Models/Resources"
# File, how far it may stray in metres, what a wrong normal costs, which paints look alike by then, and how fine the Dray's joinery
# draws the rooms. The game draws a level from where its error is smaller than a pixel. The last three are one piece each: from there
# on the whole ship changes at once
LEVELS = [("Heron", .0004, .010, {}, 0, False), ("HeronNear", .002, .03, {}, 0, False), ("HeronMid", .006, .05, FEW, 1, False), ("HeronLow", .013, .07, LOW, 2, True), ("HeronFar", .050, .10, AFAR, None, True), ("HeronVeryFar", .085, .10, AFAR, None, True)]
FLIP = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], "f4")
SMOOTH = {"Spine", "Cab", "Door", "Nacelle", "Porthole", "Porthole sleeve", "Window frame", "Pane", "Door pane", "Rear pane", "Rear frame", "Window bar", "Door stop", "Stock magazine", "Band", *(f"Arm {i}" for i in range(1, 5))}      # skins, which come far finer than they need
GROOVE = .004                                                                                         # half a joint between two plates


def far(b, level):
    """The body that carries another one from afar. None leaves it out."""
    if level < 3 or not b: return b
    w = b.split()[0]
    if w in ("Fan", "Bell"): return ("Bell " if w == "Bell" and level < 5 else "Engine ") + b.split()[-1]
    if w == "Pin": return "Corner " + b.split()[-1]
    if b in R.BODIES: return b if "door" in b else ""
    if level == 3: return b
    if w in ("Post", "Handrail"): return None
    if w == "Tread": return "Gangway"
    if b.startswith("End tread"): return "Gangway end"
    if w == "Jaw": return "Cross slide"
    if w == "Guide": return f"Corner {(int(b.split()[-1]) + 1) // 2}"
    if w == "Carriage": return "Corner " + b.split()[-1]
    if b.startswith("Frame beam"): return "Frame end " + ("fore" if int(b.split()[-1]) > 2 else "aft")
    return b


def room(P):
    """Which room draws a triangle: the bunk over the ceiling, the lock, the store, else the cab."""
    x, y, z = P[..., 0], P[..., 1], P[..., 2]; r = np.full(x.shape, "Cab", object)
    r[(z > 4.83)] = "Bunk"; r[(z < 4.83) & (x > .475) & (y > 9.01) & (y < 10.50)] = "Lock"; r[(z < 4.83) & (x > .49) & (y > 7.40) & (y < 9.01)] = "Store"; return r


STRIP = lambda p: "bench" if p[0] < -1.2 and p[2] < 4.3 else str(room(p[None])[0]).lower()


def fits(p, d=.07):
    """Which points lie within the lining of the cab, or above the ceiling within the spine, where the bunk is."""
    def within(K, d):
        Q = shape.spline(K, 400); o = np.argsort(Q[:, 0]); zc, w, up, dn, nu, nd = (np.interp(p[:, 1], Q[o, 0], Q[o, k]) for k in range(1, 7)); h = p[:, 2] - zc; u = h > 0
        e, n = np.where(u, up, dn) - d, np.where(u, nu, nd); return (np.abs(p[:, 0]) / np.maximum(w - d, .01)) ** n + (np.abs(h) / np.maximum(e, .01)) ** n < 1
    return within(O.CABK, d) & (p[:, 1] < 12.93 - d) | within(O.SPINEK, d) & (p[:, 2] > 4.80) & (p[:, 1] < 8.26)


def trim(P, N):
    """Cut every triangle to the lining: halve those that cross it until the pieces are finger sized, then keep what lies inside."""
    if fits(P.reshape(-1, 3)).all(): return P, N
    keepP, keepN = [], []
    for _ in range(12):
        f = np.stack([fits(P[:, k]) for k in range(3)] + [fits((P[:, k] + P[:, k - 1]) / 2) for k in range(3)] + [fits(P.mean(1))], 1); L = np.linalg.norm(P - np.roll(P, -1, 1), axis=2); whole = f.all(1); keepP.append(P[whole]); keepN.append(N[whole])
        go = ~whole & (L.max(1) > .025) & (f.any(1) | (L.max(1) > .30)); P, N, L = P[go], N[go], L[go]
        if not len(P): break
        k = L.argmax(1); r = (np.arange(3)[None] + k[:, None]) % 3; i = np.arange(len(P))[:, None]; P, N = P[i, r], N[i, r]; m, q = (P[:, 0] + P[:, 1]) / 2, (N[:, 0] + N[:, 1]) / 2
        P, N = np.concatenate([np.stack([P[:, 0], m, P[:, 2]], 1), np.stack([m, P[:, 1], P[:, 2]], 1)]), np.concatenate([np.stack([N[:, 0], q, N[:, 2]], 1), np.stack([q, N[:, 1], N[:, 2]], 1)])
    return np.concatenate(keepP), np.concatenate(keepN)


def painted(P, N, paint, joints):
    """A skin in its own axes becomes plates of one colour each, with a dark line sunk between them."""
    k = shape.SKINS[paint]; todo = [(P, N)]; out = []
    if joints:
        # At arm's length the groove is a folded joint, sharing both edges
        # with the adjoining skin. At distance use a paler, flat seam.
        near = forge.SLACK[0] < .001; g = GROOVE if near else 1.1 * GROOVE if forge.SLACK[0] < .004 else 2.6 * GROOVE
        for ax, at in k["seams"]:
            n = np.eye(3)["xyz".index(ax)]; new = []
            for p, q in todo:
                a, rest = slim.cleave(p, q, n, at + g); gap, b = slim.cleave(*rest, n, at - g); new += [a, b]
                if not len(gap[0]): continue
                if near:
                    for rim, normals in slim.cleave(*gap, n, at):
                        if not len(rim): continue
                        depth = .003 * np.maximum(0, 1 - np.abs(rim @ n - at) / g)
                        rim = rim - normals * depth[..., None]
                        face = np.cross(rim[:, 1] - rim[:, 0], rim[:, 2] - rim[:, 0])
                        face /= np.maximum(1e-12, np.linalg.norm(face, axis=1, keepdims=True))
                        out.append(("void", rim, np.broadcast_to(face[:, None], rim.shape)))
                else:
                    out.append(("seam" if forge.SLACK[0] < .004 else "pale seam", *gap))
            todo = [t for t in new if len(t[0])]
    for a, b, c, d, low in k["bands"]:
        new = []
        for p, q in todo: x, y = slim.cleave(p, q, (a, b, c), d); out.append((low, *x)); new.append(y)
        todo = new
    return [(m, p, q) for m, p, q in out + [(k["upper"], p, q) for p, q in todo] if len(p)]


def draw(lod=0):
    """The outside as Blender objects, and with lod the rooms as triangles in R.OUT."""
    bpy.ops.wm.read_factory_settings(use_empty=True); forge.MAT.clear(); shape.SKINS.clear(); shape.RIDE[0] = ""; h = O.Heron(); bpy.context.view_layer.update()
    if lod is not None: R.all_of(lod)
    return h


def sheet(name, P, N):
    """Glass is one sheet in the game, the outer face of what is drawn. Its dark coat shows from outside only."""
    mid = P.mean(1); n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
    if name == "Rear pane": out = np.tile((0.0, -1.0, 0.0), (len(P), 1))
    else: out = mid - np.stack([np.zeros(len(P)), np.minimum(mid[:, 1], 11.4), np.full(len(P), O.PORT_Z if name == "Porthole" else 3.6)], 1); out /= np.linalg.norm(out, axis=1, keepdims=True)
    k = (n * out).sum(1) > .35; return P[k], N[k]


def pieces(level):
    """Everything as drawn: (name, body, paint, P, N, inside)."""
    _, slack, turn, _, lod, whole = LEVELS[level]; forge.SLACK[0] = slack; h = draw(lod); dg = bpy.context.evaluated_depsgraph_get(); out = []
    for o in h.col.objects:
        if o.type != "MESH" or not len(o.data.polygons): continue
        P, N, paint = slim.corners(o, dg); m = np.array(o.matrix_world); turned = np.linalg.det(m[:3, :3]) < 0; name = o.name.split(".")[0]
        # A skin loses its needless triangles first and is cut into its paints afterwards, so its plates meet without a crack
        if name in SMOOTH: names, ids = np.unique(paint, return_inverse=True); P, N, ids = slim.simplify_painted(P, N, ids, .6 * slack, turn); paint = names[ids]
        for k in np.unique(paint):
            s = paint == k; parts = painted(P[s], N[s], str(k), not whole) if k in shape.SKINS else [(str(k), P[s], N[s])]
            if name == "Rear bars":
                # The glass rests 35 mm forward of the sloping rear bulkhead.
                halves = slim.cleave(P[s], N[s], (0, 1, -O.SLOPE), O.AFT_LOW[0] - O.SLOPE * O.AFT_LOW[1] + .035)
                parts = [(mat, p, q) for mat, (p, q) in zip(("inner frame", "graphite"), halves) if len(p)]
            if turned: parts = [(q, p[:, ::-1], n[:, ::-1]) for q, p, n in parts]                              # an arm to port is the mirror of the other one
            for q, p, n in parts:
                p, n = p @ m[:3, :3].T + m[:3, 3], n @ m[:3, :3].T
                if q == "pane": p, n = sheet(name, p, n)
                out.append((name, o["body"], q, p, n, False))
    if lod is not None:
        for body, group, fin, P, N in R.OUT:
            P, N = trim(P, N)
            if len(P): out.append((group, body, fin, P, N, True))
    return h, out


def gather(level):
    """{(path, part, body, finish): [(P, N)]}. A path is what is shown or hidden together."""
    asset, slack, turn, alike, lod, whole = LEVELS[level]; h, all_ = pieces(level); out = {}
    for name, body, paint, P, N, inner in all_:
        skin = name in SMOOTH; mid = P.mean(1)
        if inner: f = ROOM.get(paint, paint)
        elif paint == "bunk lining": f = "walls"
        elif paint == "inner frame": f = "trim" if not whole else "graphite"
        else: f = OUT[paint]
        if whole and level > 3 and (inner or f == "walls"): continue
        if inner and f in ("cabinlamp", "holdlamp"): f = "strip"
        b = far(body, level)
        if b is None: continue
        if whole: where = np.full(len(P), "Afar", object)
        elif b: where = np.full(len(P), "Frame" if b.startswith(("Lifting", "Frame", "Carriage", "Corner", "Pin", "Guide")) else "Gangway" if b.startswith(("Gangway", "Tread", "End tread", "Post", "Handrail")) else b, object)
        elif paint == "inner frame": where = np.full(len(P), "Bunk" if name == "Porthole" else "Cab", object)
        elif f == "walls": where = np.full(len(P), "Bunk" if name in ("Spine", "Porthole sleeve") or paint == "bunk lining" else "Cab", object)          # never cut at a wall, or light shows through the cut
        elif inner: where = room(mid)
        elif skin: where = np.full(len(P), "Bow" if mid[:, 1].mean() > 4.6 or name in ("Porthole", "Porthole sleeve") else "Waist", object)
        else:
            k = slim.islands(P); y = np.array([mid[k == i, 1].mean() for i in range(k.max() + 1)])[k]; where = np.where(y > 6.4, "Bow", np.where(y < -7.6, "Stern", "Waist")).astype(object)
        fine = np.zeros(len(P), bool)
        if level < 2 and not skin and not inner:
            k = slim.islands(P); big = np.array([np.ptp(P[k == i].reshape(-1, 3), 0).max() for i in range(k.max() + 1)]); fine = big[k] < .16                             # too small to throw a shadow anybody sees
        for w, small in sorted({*zip(where.tolist(), fine.tolist())}):
            s = (where == w) & (fine == small); g = f if f != "strip" else "strip " + STRIP(mid[s].mean(0))
            while g in alike: g = alike[g]
            if g is None: continue
            p, q = P[s], N[s]
            if whole and not skin and not inner:                                                                              # rails and letters are thinner than the error. They stay as they are drawn
                k = slim.islands(p); thin = np.array([np.sort(np.ptp(p[k == i].reshape(-1, 3), 0))[1] < 2.2 * slack for i in range(k.max() + 1)])[k]
                if thin.any(): out.setdefault((f"Heron/{w}", "thin", b, g), []).append((p[thin], q[thin])); p, q = p[~thin], q[~thin]
            if len(p) and skin: out.setdefault((f"Heron/{w}", "skin", b, g, "canopy" if paint == "pane" and level < 4 else "main"), []).append((p, q))
            elif len(p): out.setdefault((f"Heron/{w}", "inside" if inner else "fine" if small else "main", b, g), []).append((p, q))
    return h, out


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
    h, soup = gather(level); asset, slack, turn, _, _, whole = LEVELS[level]; out, thin = [], {}
    for k in [k for k in soup if k[1] in ("thin", "skin")]: thin.setdefault(k[:1] + (k[4] if k[1] == "skin" else "main",) + k[2:4], []).extend(soup.pop(k))                  # these are as thin as they get
    for k in thin: soup.setdefault(k, [])
    if whole: soup = plain(soup, (.16, .30, .30)[level - 3], ("orange", "teal"), thin)
    for key in sorted(soup):
        P = np.concatenate([p for p, _ in soup[key]] or [np.zeros((0, 3, 3))]); N = np.concatenate([n for _, n in soup[key]] or [np.zeros((0, 3, 3))])
        if level and len(P): P, N = slim.simplify(P, N, slack * (.5 if not whole else .6 if level < 5 else 1), turn, slim.PRUNE | slim.PERMISSIVE if whole else 0)
        if thin.get(key): P = np.concatenate([P] + [p for p, _ in thin[key]]); N = np.concatenate([N] + [n for _, n in thin[key]])
        if not len(P): continue
        N = N / np.maximum(np.linalg.norm(N, axis=2, keepdims=True), 1e-9); a = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) > 1e-10; P, N = P[a], N[a]
        if not len(P): continue
        v = np.concatenate([np.round(P.reshape(-1, 3), 5), np.round(N.reshape(-1, 3), 3)], 1).astype("<f4") + 0.0; u, first, ix = np.unique(v, axis=0, return_index=True, return_inverse=True)
        order = np.argsort(first); rank = np.empty(len(order), int); rank[order] = np.arange(len(order)); out.append((key, u[order], rank[ix.ravel()].reshape(-1, 3)))
    return h, out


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
            f.write(struct.pack("<3f", 0, 0, 0)); w = np.concatenate([v[:, :3] @ FLIP.T, v[:, 3:] @ FLIP.T], 1).astype("<f4")
            num(len(w)); num(ix.size); f.write(w.tobytes()); f.write(ix[:, ::-1].astype("<i4").tobytes())


def main():
    a = argparse.ArgumentParser(); a.add_argument("--out"); a.add_argument("--level", type=int); a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    if a.level is not None and a.level not in range(len(LEVELS)):
        raise ValueError("Unknown detail level")
    with checked_export.staged("Heron", Path(a.out) if a.out else OUTDIR, partial=a.level is not None) as out:
        generate(out, a.level)


def generate(out, selected):
    rows, facts = [], None
    for i, level in enumerate(LEVELS):
        if selected is not None and i != selected: continue
        t = time.time(); h, b = pack(i); p = out / (level[0] + ".bytes"); write(p, b); by = {}
        for q in b: by[q[0][0][6:]] = by.get(q[0][0][6:], 0) + len(q[2])
        print("LEVEL", level[0], "TRIANGLES", sum(len(q[2]) for q in b), "BATCHES", len(b), "BYTES", p.stat().st_size, f"{time.time() - t:.0f} s", sorted(by.items(), key=lambda q: -q[1])[:40], flush=True)
        rows.append(dict(asset=level[0], slack=level[1], whole=level[5], triangles=sum(len(q[2]) for q in b), batches=len(b)))
        if i == 0:
            v = np.concatenate([q[1][:, :3] for q in b if not q[0][2].startswith(("Gangway", "Tread", "End", "Post", "Hand"))])
            import table; facts = table.facts(h, v.min(0), v.max(0))
    if selected is None: import table; table.write(out, facts, rows)


if __name__ == "__main__":
    main()
