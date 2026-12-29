"""The man under the suit: his shape, clothes, hair, eyes and joints.

The body starts from the CC0 base mesh and targets of MakeHuman, which are not
kept in this project. docs/credits.md says where they come from.

    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/man.py -- \
        --makehuman DIR/makehuman/makehuman/data --pack DIR/pack --out made [--look]

DIR/makehuman is the source of MakeHuman, DIR/pack the unpacked system assets.
Everything in here is in the game's own axes: X to his right, Y up, Z ahead, in
metres, soles at zero. PilotBody.cs reads Man.bytes.
"""

import argparse
import gzip
import json
import sys
from io import BytesIO
from pathlib import Path
from struct import pack

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True

# Barefoot. The suit was drawn about a wearer of this height, with the eye of the
# camera at 1.62 m, and every chair in the game was built for him.
TALL = 1.765

# Nobody in particular: three faces mixed, a few years over thirty, then small
# corrections against the big eyes and the soft chin of the average head.
AGE, MUSCLE, IDEAL = 0.20, 0.62, 0.30
FACES = {"caucasian": 0.62, "asian": 0.14, "african": 0.24}
OWN = {
    "chin/chin-bones-incr": 0.35,
    "chin/chin-width-incr": 0.22,
    "chin/chin-prominent-incr": 0.18,
    "chin/chin-jaw-drop-incr": 0.10,
    "chin/chin-height-incr": 0.12,
    "head/head-rectangular": 0.22,
    "head/head-fat-decr": 0.18,
    "neck/neck-scale-horiz-incr": 0.18,
    "neck/neck-scale-depth-incr": 0.10,
    "eyes/l-eye-scale-decr": 0.34,
    "eyes/r-eye-scale-decr": 0.34,
    "eyes/l-eye-height2-decr": 0.22,
    "eyes/r-eye-height2-decr": 0.22,
    "eyes/l-eye-eyefold-down": 0.25,
    "eyes/r-eye-eyefold-down": 0.25,
    "eyebrows/eyebrows-trans-down": 0.16,
    "eyebrows/eyebrows-trans-forward": 0.25,
    "forehead/forehead-trans-backward": 0.15,
    "nose/nose-scale-vert-incr": 0.10,
    "nose/nose-hump-incr": 0.10,
    "nose/nose-width2-incr": 0.10,
    "nose/nose-point-width-decr": 0.10,
    "mouth/mouth-scale-horiz-incr": 0.12,
    "mouth/mouth-lowerlip-volume-decr": 0.18,
    "mouth/mouth-upperlip-volume-decr": 0.15,
    "ears/l-ear-scale-decr": 0.15,
    "ears/r-ear-scale-decr": 0.15,
    "ears/l-ear-wing-decr": 0.30,
    "ears/r-ear-wing-decr": 0.30,
    # No face is even.
    "nose/nose-trans-in": 0.03,
    "eyes/l-eye-trans-up": 0.04,
    "mouth/mouth-angles-up": 0.10,
}


def arguments():
    p = argparse.ArgumentParser()
    p.add_argument("--makehuman", required=True, type=Path)
    p.add_argument("--pack", required=True, type=Path)
    p.add_argument("--out", required=True, type=Path)
    p.add_argument("--look", action="store_true", help="only draw pictures of him")
    return p.parse_args(sys.argv[sys.argv.index("--") + 1 :])


ARGS = arguments()


class Base:
    """The base mesh in MakeHuman's own numbering, which every other file uses."""

    def __init__(self):
        points, uvs, self.faces, self.groups = [], [], [], {}
        group = ""
        for line in open(ARGS.makehuman / "3dobjs/base.obj"):
            word = line.split()
            if not word:
                continue
            if word[0] == "v":
                points.append([float(x) for x in word[1:4]])
            elif word[0] == "vt":
                uvs.append([float(x) for x in word[1:3]])
            elif word[0] == "g":
                group = word[1]
            elif word[0] == "f":
                corners = [w.split("/") for w in word[1:]]
                self.groups.setdefault(group, []).append(len(self.faces))
                self.faces.append(([int(c[0]) - 1 for c in corners], [int(c[1]) - 1 for c in corners]))
        self.points, self.uvs = np.array(points), np.array(uvs)
        # The mirror in shape() would turn every face inside out.
        self.faces = [(f[::-1], u[::-1]) for f, u in self.faces]

    def target(self, name, amount):
        if amount == 0:
            return
        for line in open(ARGS.makehuman / "targets" / (name + ".target")):
            if line[0] in "#\n":
                continue
            i, *move = line.split()
            self.points[int(i)] += amount * np.array([float(x) for x in move])

    def delta(self, name):
        was = self.points.copy()
        self.target(name, 1)
        moved, self.points = self.points - was, was
        return moved

    def shape(self):
        years = {"young": 1 - AGE, "old": AGE}
        strong = {"averagemuscle": 1 - max(0, 2 * MUSCLE - 1), "maxmuscle": max(0, 2 * MUSCLE - 1)}
        for age, a in years.items():
            for face, f in FACES.items():
                self.target(f"macrodetails/{face}-male-{age}", a * f)
            for muscle, m in strong.items():
                self.target(f"macrodetails/universal-male-{age}-{muscle}-averageweight", a * m)
                self.target(f"macrodetails/proportions/male-{age}-{muscle}-averageweight-idealproportions", a * m * IDEAL)
                self.target(f"macrodetails/height/male-{age}-{muscle}-averageweight-maxheight", a * m * 0.25)
        for name, amount in OWN.items():
            self.target(name, amount)
        body = sorted({i for f in self.groups["body"] for i in self.faces[f][0]})
        low, high = self.points[body, 1].min(), self.points[body, 1].max()
        self.scale = TALL / (high - low)
        print(f"MAN was {(high - low) * 0.1:.3f} m")
        self.points = (self.points - [0, low, 0]) * self.scale * [-1, 1, 1]
        self.body = body
        # The ankles, not the belly, stand over the origin.
        feet = 0.5 * (self.joint("ankle", 1) + self.joint("ankle", -1))
        self.points -= [feet[0], 0, feet[2] - 0.012]

    def joint(self, name, side=0):
        """The middle of the little cube that MakeHuman keeps in every joint. Its left is -X here."""
        group = "joint-" + ("r-" if side > 0 else "l-" if side < 0 else "") + name
        return self.points[sorted({i for f in self.groups[group] for i in self.faces[f][0]})].mean(axis=0)


# Bones ----------------------------------------------------------------------

TRUNK = ["Pelvis", "Loin", "Chest", "Neck", "Head"]
ARM = ["Collar", "Upper", "Fore", "Roll", "Hand"] + [f"Finger{d}{j}" for d in range(5) for j in range(3)]
LEG = ["Thigh", "Shin", "Foot", "Toes"]
SIDE = ARM + LEG
BONES = TRUNK + ["Left" + b for b in SIDE] + ["Right" + b for b in SIDE]
INDEX = {b: i for i, b in enumerate(BONES)}


def mine(name):
    """Which of these bones carries what MakeHuman gave to one of its 139."""
    stem, _, hand = name.partition(".")
    side = {"L": "Left", "R": "Right", "": ""}[hand]
    if stem in ("root", "pelvis", "spine05"):
        return "Pelvis"
    if stem in ("spine04", "spine03"):
        return "Loin"
    if stem in ("spine02", "spine01", "breast"):
        return "Chest"
    if stem in ("neck01", "neck02"):
        return "Neck"
    for old, new in {"clavicle": "Collar", "shoulder01": "Collar", "upperarm01": "Upper", "upperarm02": "Upper", "lowerarm01": "Fore",
                     "lowerarm02": "Roll", "wrist": "Hand", "upperleg01": "Thigh", "upperleg02": "Thigh", "lowerleg01": "Shin",
                     "lowerleg02": "Shin", "foot": "Foot"}.items():
        if stem == old:
            return side + new
    if stem.startswith("metacarpal"):
        return side + "Hand"
    if stem.startswith("finger"):
        # MakeHuman counts the thumb first, the glove counts it last.
        digit, joint = int(stem[6]), int(stem[8])
        return f"{side}Finger{(digit - 2) % 5}{joint - 1}"
    if stem.startswith("toe"):
        return side + "Toes"
    return "Head"


def weights(base):
    table = np.zeros((len(base.points), len(BONES)))
    raw = json.load(open(ARGS.makehuman / "rigs/default_weights.mhw"))["weights"]
    for name, pairs in raw.items():
        column = INDEX[mine(name)]
        for i, w in pairs:
            table[int(i), column] += w
    total = table.sum(axis=1, keepdims=True)
    return table / np.maximum(total, 1e-9)


def pivots(base):
    at = {}
    at["Pelvis"] = base.joint("spine-4")
    at["Loin"] = base.joint("spine-3")
    at["Chest"] = base.joint("spine-2")
    at["Neck"] = base.joint("neck")
    at["Head"] = base.joint("head")
    for side, s in (("Left", -1), ("Right", 1)):
        j = lambda name: base.joint(name, s)
        at[side + "Collar"] = j("clavicle")
        at[side + "Upper"] = j("shoulder")
        at[side + "Fore"] = j("elbow")
        at[side + "Hand"] = j("hand")
        at[side + "Roll"] = 0.5 * (j("elbow") + j("hand"))
        for d in range(5):
            for k in range(3):
                at[f"{side}Finger{d}{k}"] = j(f"finger-{(d + 1) % 5 + 1}-{k + 1}")
            at[f"{side}Tip{d}"] = j(f"finger-{(d + 1) % 5 + 1}-4")
        at[side + "Thigh"] = j("upper-leg")
        at[side + "Shin"] = j("knee")
        at[side + "Foot"] = j("ankle")
        at[side + "Toes"] = j("toe-2-1")
        at[side + "ToeTip"] = j("toe-2-4")
    at["LeftEye"], at["RightEye"] = base.joint("eye", -1), base.joint("eye", 1)
    return at


# Meshes ---------------------------------------------------------------------


class Part:
    """Points with weights, and corners with a place on the picture."""

    def __init__(self, name, points, faces, uvs, weight, extra=None):
        self.name, self.points, self.faces, self.uvs, self.weight = name, np.asarray(points, float), faces, uvs, weight
        self.extra = extra if extra is not None else np.zeros((len(self.points), 4))

    def pick(self, keep):
        """Only these faces, renumbered."""
        faces = [f for f, k in zip(self.faces, keep) if k]
        uvs = [u for u, k in zip(self.uvs, keep) if k]
        used = sorted({i for f in faces for i in f})
        place = {i: n for n, i in enumerate(used)}
        return Part(self.name, self.points[used], [[place[i] for i in f] for f in faces], uvs, self.weight[used], self.extra[used])

    def mesh(self):
        bm = bmesh.new()
        layer, uv = bm.verts.layers.deform.new(), bm.loops.layers.uv.new()
        extra = [bm.verts.layers.float.new(f"e{k}") for k in range(4)]
        verts = []
        for p, w, e in zip(self.points, self.weight, self.extra):
            v = bm.verts.new(p)
            for b in np.nonzero(w > 1e-4)[0]:
                v[layer][int(b)] = float(w[b])
            for k in range(4):
                v[extra[k]] = float(e[k])
            verts.append(v)
        for f, u in zip(self.faces, self.uvs):
            try:
                face = bm.faces.new([verts[i] for i in f])
            except ValueError:
                continue
            for loop, t in zip(face.loops, u):
                loop[uv].uv = t
        bm.normal_update()
        return bm

    @staticmethod
    def of(name, bm):
        bm.verts.index_update()
        layer, uv = bm.verts.layers.deform.active, bm.loops.layers.uv.active
        extra = [bm.verts.layers.float[f"e{k}"] for k in range(4)]
        weight = np.zeros((len(bm.verts), len(BONES)))
        for v in bm.verts:
            for b, w in v[layer].items():
                weight[v.index, b] = w
        weight /= np.maximum(weight.sum(axis=1, keepdims=True), 1e-9)
        part = Part(name, [v.co[:] for v in bm.verts], [[v.index for v in f.verts] for f in bm.faces],
                    [[l[uv].uv[:] for l in f.loops] for f in bm.faces], weight, np.array([[v[e] for e in extra] for v in bm.verts]))
        bm.free()
        return part


def group(base, table, name, members):
    faces = [base.faces[f] for f in members]
    return Part(name, base.points, [f[0] for f in faces], [[base.uvs[i] for i in f[1]] for f in faces], table).pick([True] * len(faces))


def fitted(base, table, folder, name, label):
    """Something made for the base mesh, carried along by its three nearest points."""
    lines = open(ARGS.pack / folder / name / (name + ".mhclo")).read().splitlines()
    scale, rows, obj = [1, 1, 1], [], name + ".obj"
    reading = False
    for line in lines:
        word = line.split()
        if not word or word[0].startswith("#"):
            continue
        if word[0] in ("x_scale", "y_scale", "z_scale"):
            axis = "xyz".index(word[0][0])
            a, b = base.points[int(word[1])], base.points[int(word[2])]
            scale[axis] = abs(a[axis] - b[axis]) / float(word[3])
        elif word[0] == "obj_file":
            obj = word[1]
        elif word[0] == "verts":
            reading = True
        elif reading:
            try:
                rows.append([float(x) for x in word])
            except ValueError:
                reading = False
    points, skin = [], []
    for row in rows:
        if len(row) == 1:
            points.append(base.points[int(row[0])])
            skin.append(table[int(row[0])])
        else:
            i, w = [int(x) for x in row[:3]], row[3:6]
            points.append(sum(base.points[k] * v for k, v in zip(i, w)) + np.array(row[6:9]) * scale * [-1, 1, 1])
            skin.append(sum(table[k] * v for k, v in zip(i, w)))
    uvs, faces, places = [], [], []
    for line in open(ARGS.pack / folder / name / obj):
        word = line.split()
        if word and word[0] == "vt":
            uvs.append([float(x) for x in word[1:3]])
        elif word and word[0] == "f":
            corners = [w.split("/") for w in word[1:]]
            faces.append([int(c[0]) - 1 for c in corners][::-1])
            places.append([uvs[int(c[1]) - 1] for c in corners][::-1])
    skin = np.clip(np.array(skin), 0, None)
    return Part(label, points, faces, places, skin / np.maximum(skin.sum(axis=1, keepdims=True), 1e-9))


# Clothes --------------------------------------------------------------------


def cut(bm, at, out, only=None):
    """Take away everything beyond a plane."""
    geometry = [g for g in list(bm.faces) + list(bm.edges) + list(bm.verts)]
    if only:
        faces = [f for f in bm.faces if only(f.calc_center_median())]
        edges = {e for f in faces for e in f.edges}
        verts = {v for f in faces for v in f.verts}
        geometry = faces + list(edges) + list(verts)
    bmesh.ops.bisect_plane(bm, geom=geometry, dist=1e-5, plane_co=Vector(at), plane_no=Vector(out), clear_outer=False, clear_inner=False)
    gone = [f for f in bm.faces if (not only or only(f.calc_center_median())) and (f.calc_center_median() - Vector(at)).dot(Vector(out)) > 0]
    bmesh.ops.delete(bm, geom=gone, context="FACES")


def puff(bm, amount):
    bm.normal_update()
    moves = {v: v.normal * (amount(v.co) if callable(amount) else amount) for v in bm.verts}
    for v, m in moves.items():
        v.co += m


def ease(bm, times, factor=0.5, only=None):
    """Cloth spans the hollows of a body."""
    verts = [v for v in bm.verts if not v.is_boundary and (not only or only(v.co))]
    for _ in range(times):
        bmesh.ops.smooth_vert(bm, verts=verts, factor=factor, use_axis_x=True, use_axis_y=True, use_axis_z=True)


def clear(bm, tree, gap, only=None):
    """Cloth lies on what is under it and never in it."""
    for v in bm.verts:
        if only and not only(v.co):
            continue
        spot, n, _, far = tree.find_nearest(v.co)
        if spot is not None and far < 0.05 and (v.co - spot).dot(n) < gap:
            v.co = spot + n * gap


def hang(bm, under, high, low, gap):
    """Below the shoulder blades a shirt spans whatever is under it, as a string round him would."""
    for v in bm.verts:
        t = float(smooth(high - v.co.y, 0, high - low))
        if t <= 0:
            continue
        slab = under[np.abs(under[:, 1] - v.co.y) < 0.022][:, [0, 2]]
        # The outermost line across this direction, over all lines that lie on his outline.
        way = np.array([v.co.x, v.co.z + 0.01])
        way /= max(1e-6, np.linalg.norm(way))
        middle = np.array([0, -0.01])
        far = 9.0
        for turn in np.radians(np.arange(-80, 81, 5)):
            side = np.array([way[0] * np.cos(turn) - way[1] * np.sin(turn), way[0] * np.sin(turn) + way[1] * np.cos(turn)])
            far = min(far, (((slab - middle) @ side).max() + gap) / np.cos(turn))
        spot = middle + way * far
        v.co = v.co.lerp(Vector((spot[0], v.co.y, spot[1])), t)


def flare(bm, ends):
    """The end of a sleeve stands off a little."""
    bm.normal_update()
    moves = {}
    for v in bm.verts:
        for a, n in ends:
            d = (Vector(a) - v.co).dot(Vector(n))
            if -0.004 < d < 0.05 and (v.co - Vector(a)).length < 0.16:
                moves[v] = v.normal * (0.0035 * (1 - max(0, d) / 0.05))
    for v, m in moves.items():
        v.co += m


def smooth_edges(bm, times):
    """Even out a cut that ran through old quads."""
    for _ in range(times):
        moves = {}
        for v in bm.verts:
            if v.is_boundary:
                near = [e.other_vert(v).co for e in v.link_edges if e.is_boundary]
                if len(near) == 2:
                    moves[v] = 0.5 * v.co + 0.25 * (near[0] + near[1])
        for v, p in moves.items():
            v.co = p


def hem(bm, thick, deep, band, only=None):
    """Fold the open edges in, so no cloth ends as a sheet of paper. band marks the ribbed edge in extra 0."""
    bm.normal_update()
    layer = bm.verts.layers.float["e0"]
    rim = [e for e in bm.edges if e.is_boundary and (not only or only(e))]
    normals = {v: v.normal.copy() for e in rim for v in e.verts}
    inward = {}
    for e in rim:
        f = e.link_faces[0]
        way = f.calc_center_median() - 0.5 * (e.verts[0].co + e.verts[1].co)
        along = (e.verts[1].co - e.verts[0].co).normalized()
        way = (way - along * way.dot(along)).normalized()
        for v in e.verts:
            inward[v] = inward.get(v, Vector()) + way
    for v in inward:
        v[layer] = band
    for step in (0, 1):
        made = bmesh.ops.extrude_edge_only(bm, edges=rim)["geom"]
        fresh = [g for g in made if isinstance(g, bmesh.types.BMVert)]
        rim = [g for g in made if isinstance(g, bmesh.types.BMEdge)]
        tree = KDTree(len(normals))
        olds = list(normals)
        for i, v in enumerate(olds):
            tree.insert(v.co, i)
        tree.balance()
        n2, i2 = {}, {}
        for v in fresh:
            old = olds[tree.find(v.co)[1]]
            n2[v], i2[v] = normals[old], inward[old].normalized()
        for v in fresh:
            v.co += -n2[v] * thick + i2[v] * (0.0006 if step == 0 else deep)
        normals, inward = n2, i2


def clothes(base, table, at):
    tights = group(base, table, "tights", base.groups["helper-tights"])
    s = {"Left": -1, "Right": 1}

    def limb(side, a, b, t):
        p, q = at[side + a], at[side + b]
        return p + (q - p) * t, (q - p) / np.linalg.norm(q - p)

    waist, crotch = at["Pelvis"], 0.5 * (at["LeftThigh"] + at["RightThigh"])
    throat = at["Neck"]
    # A round neck, higher behind than in front.
    neck = (np.array([0, throat[1] - 0.022, throat[2] + 0.02]), np.array([0, 0.90, 0.44]))
    neck = (neck[0], neck[1] / np.linalg.norm(neck[1]))
    nearneck = lambda c: abs(c[0]) < 0.12 and c[1] > throat[1] - 0.12

    whole = group(base, table, "Body", base.groups["body"])
    skin = BVHTree.FromPolygons([tuple(p) for p in whole.points], whole.faces)

    shorts = tights.mesh()
    cut(shorts, (0, waist[1] - 0.062, 0), (0, 1, 0))
    for side in s:
        cut(shorts, *limb(side, "Thigh", "Shin", 0.74), lambda c, k=s[side]: c[1] < crotch[1] - 0.05 and c[0] * k > 0)
        # The sleeves of the cover hang as low as that.
        cut(shorts, (s[side] * 0.29, 0, 0), (s[side], 0, 0))
    puff(shorts, 0.0050)
    ease(shorts, 6)
    ease(shorts, 22, 0.6, lambda c: c[1] > crotch[1] - 0.09 and c[2] < -0.02)
    # Nothing is drawn under the front of them.
    ease(shorts, 30, 0.6, lambda c: abs(c[0]) < 0.075 and crotch[1] - 0.16 < c[1] < crotch[1] + 0.09)
    smooth_edges(shorts, 6)
    flare(shorts, [limb(side, "Thigh", "Shin", 0.74) for side in s])
    clear(shorts, skin, 0.0045)
    # The waistband lies flat under the shirt.
    shorts.normal_update()
    tuck = {v: v.normal * (0.013 * max(0, min(1, (v.co.y - crotch[1] + 0.005) / 0.03))) for v in shorts.verts}
    for v, m in tuck.items():
        v.co -= m
    hem(shorts, 0.0016, 0.012, 1, lambda e: e.verts[0].co.y < crotch[1])
    under = Part.of("Shorts", shorts)
    shirt = tights.mesh()
    cut(shirt, (0, crotch[1] - 0.035, 0), (0, -1, 0))
    cut(shirt, neck[0], neck[1], nearneck)
    for side in s:
        cut(shirt, *limb(side, "Upper", "Fore", 0.56), lambda c, k=s[side]: c[0] * k > 0.19)
    puff(shirt, lambda c: 0.0060 + 0.0045 * max(0, min(1, (waist[1] + 0.10 - c[1]) / 0.16)))
    ease(shirt, 5)
    # It falls straight from the shoulder blades and the belly.
    ease(shirt, 26, 0.6, lambda c: c[1] < waist[1] + 0.02)
    smooth_edges(shirt, 6)
    flare(shirt, [limb(side, "Upper", "Fore", 0.56) for side in s])
    clear(shirt, skin, 0.0045)
    clear(shirt, BVHTree.FromPolygons([tuple(p) for p in under.points], under.faces), 0.0085, lambda c: c[1] < waist[1] + 0.06)
    trunk = whole.weight[:, [INDEX[b] for b in ("Pelvis", "Loin", "LeftThigh", "RightThigh")]].sum(axis=1) > 0.5
    hang(shirt, whole.points[trunk], waist[1] + 0.10, waist[1] - 0.01, 0.0105)
    # The collar lies on the neck all the way round.
    rim = {v for v in shirt.verts if v.is_boundary and v.co.y > throat[1] - 0.13 and abs(v.co.x) < 0.14}
    second = {e.other_vert(v) for v in rim for e in v.link_edges} - rim
    for ring, keep in ((rim, 0.0), (second, 0.5)):
        for v in ring:
            spot, n, _, far = skin.find_nearest(v.co)
            v.co = v.co * keep + (spot + n * 0.0034) * (1 - keep)
    hem(shirt, 0.0014, 0.012, 1)
    return [Part.of("Shirt", shirt), under], neck



def hidden(part, at, neck):
    """The faces of the body that no camera can reach under the cloth. They are not kept."""
    sleeve = {}
    out = []
    for f in part.faces:
        c = part.points[f].mean(axis=0)
        side = "Right" if c[0] > 0 else "Left"
        k = 1 if c[0] > 0 else -1
        w = part.weight[f].mean(axis=0)
        torso = w[[INDEX[b] for b in ("Pelvis", "Loin", "Chest", side + "Collar")]].sum()
        up, down = at[side + "Upper"], at[side + "Fore"]
        arm = np.dot(c - up, down - up) / np.dot(down - up, down - up)
        hip, knee = at[side + "Thigh"], at[side + "Shin"]
        leg = np.dot(c - hip, knee - hip) / np.dot(knee - hip, knee - hip)
        under = False
        if (np.dot(c - neck[0], neck[1]) < -0.055 or abs(c[0]) > 0.13) and c[1] > hip[1] - 0.05 and not (c[0] * k > 0.19 and arm > 0.47):
            under = True
        if c[1] <= hip[1] and leg < 0.66 and c[0] * k < 0.30 and w[[INDEX[side + "Hand"]]].sum() < 0.01 and arm < 0.4 or \
           c[1] <= hip[1] and leg < 0.66 and w[[INDEX[side + "Thigh"], INDEX["Pelvis"]]].sum() > 0.5:
            under = True
        out.append(under)
    return out


def sock(base, table, body, side, at):
    """Knitted over the toes, so they never show one by one."""
    k = 1 if side == "Right" else -1
    top = at[side + "Foot"][1] + 0.115
    foot = body.pick([(body.points[f].mean(axis=0)[0] * k > 0) and body.points[f][:, 1].max() < top + 0.03 for f in body.faces])
    bm = foot.mesh()
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary])
    mesh = bpy.data.meshes.new("sock")
    bm.to_mesh(mesh)
    bm.free()
    ob = bpy.data.objects.new("sock", mesh)
    bpy.context.collection.objects.link(ob)
    m = ob.modifiers.new("r", "REMESH")
    m.mode, m.voxel_size = "VOXEL", 0.0055
    m = ob.modifiers.new("s", "SMOOTH")
    m.factor, m.iterations = 0.5, 24
    m = ob.modifiers.new("d", "DISPLACE")
    m.strength, m.mid_level = 0.0062, 0
    m = ob.modifiers.new("c", "DECIMATE")
    m.ratio = 0.16
    done = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    points = np.array([v.co[:] for v in done.vertices])
    points[:, 1] = np.maximum(points[:, 1], 0.0005)
    faces = [list(p.vertices) for p in done.polygons]
    bpy.data.objects.remove(ob)
    tree = KDTree(len(foot.points))
    for i, p in enumerate(foot.points):
        tree.insert(p, i)
    tree.balance()
    skin = np.array([np.mean([foot.weight[i] for _, i, _ in tree.find_n(p, 6)], axis=0) for p in points])
    part = Part("Socks", points, faces, [[(0, 0)] * len(f) for f in faces], skin)
    bm = part.mesh()
    cut(bm, (0, top - 0.012, 0), (0, 1, 0))
    smooth_edges(bm, 8)
    hem(bm, 0.0012, 0.006, 1)
    return Part.of("Socks", bm)


def join(name, parts):
    points, faces, uvs, weight, extra, n = [], [], [], [], [], 0
    for p in parts:
        points.append(p.points)
        weight.append(p.weight)
        extra.append(p.extra)
        faces += [[i + n for i in f] for f in p.faces]
        uvs += p.uvs
        n += len(p.points)
    return Part(name, np.concatenate(points), faces, uvs, np.concatenate(weight), np.concatenate(extra))


# Pictures -------------------------------------------------------------------


def read_picture(path):
    image = bpy.data.images.load(str(path))
    image.colorspace_settings.name = "Non-Color"
    w, h = image.size
    pixels = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(pixels)
    bpy.data.images.remove(image)
    return pixels.reshape(h, w, 4)


def write_picture(path, pixels):
    h, w = pixels.shape[:2]
    image = bpy.data.images.new("out", w, h, alpha=True)
    image.colorspace_settings.name = "Non-Color"
    rgba = np.ones((h, w, 4), np.float32)
    rgba[..., : pixels.shape[2]] = pixels
    image.pixels.foreach_set(rgba.ravel())
    image.filepath_raw, image.file_format = str(path), "PNG"
    image.save()
    bpy.data.images.remove(image)


def sample(picture, uv):
    h, w = picture.shape[:2]
    x, y = np.clip((np.asarray(uv) * [w, h]).astype(int), 0, [w - 1, h - 1]).T
    return picture[y, x]


def smooth(x, a, b):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def lay_out(part, size, values=None):
    """Where on the body every texel of his picture lies, or any other value of its points. NaN where nothing is drawn."""
    values = part.points if values is None else values
    where = np.full((size, size, values.shape[1]), np.nan, np.float32)
    for f, u in zip(part.faces, part.uvs):
        for a, b, c in ((0, 1, 2), (0, 2, 3))[: len(f) - 2]:
            t = np.array([u[a], u[b], u[c]]) * size - 0.5
            low, high = np.floor(t.min(axis=0)).astype(int) - 1, np.ceil(t.max(axis=0)).astype(int) + 2
            low, high = np.maximum(low, 0), np.minimum(high, size)
            if (high <= low).any():
                continue
            m = np.array([t[1] - t[0], t[2] - t[0]]).T
            d = np.linalg.det(m)
            if abs(d) < 1e-9:
                continue
            x, y = np.meshgrid(np.arange(low[0], high[0]), np.arange(low[1], high[1]))
            k = np.linalg.inv(m) @ np.array([x.ravel() - t[0, 0], y.ravel() - t[0, 1]])
            inside = (k[0] > -0.02) & (k[1] > -0.02) & (k.sum(axis=0) < 1.02)
            p = values[[f[a], f[b], f[c]]]
            where[y.ravel()[inside], x.ravel()[inside]] = (p[0] + np.outer(k[0], p[1] - p[0]) + np.outer(k[1], p[2] - p[0]))[inside]
    return where


def noise(p, scale, seed):
    """Value noise over points in space."""
    q = np.asarray(p, float) * scale + seed * 17.3
    i = np.floor(q).astype(np.int64)
    f = q - i
    f = f * f * (3 - 2 * f)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                n = (i[..., 0] + dx) * 73856093 ^ (i[..., 1] + dy) * 19349663 ^ (i[..., 2] + dz) * 83492791 ^ seed * 961
                n = (n * 1103515245 + 12345) & 0x7FFFFFFF
                n = (n ^ (n >> 13)) * 1274126177 & 0x7FFFFFFF
                w = (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2])
                out = out + w * (n % 65536) / 65535.0
    return out


def level(p, c, cell=0.024):
    """The colour of the skin with every detail smaller than a hand taken away."""
    low = p.min(axis=0) - 2 * cell
    k = (p - low) / cell
    shape = tuple(np.ceil(k.max(axis=0)).astype(int) + 3)
    total, count = np.zeros((*shape, 3)), np.zeros(shape)
    i = np.round(k).astype(int)
    np.add.at(total, tuple(i.T), c)
    np.add.at(count, tuple(i.T), 1)
    for _ in range(4):
        for axis in range(3):
            total = 0.5 * total + 0.25 * (np.roll(total, 1, axis) + np.roll(total, -1, axis))
            count = 0.5 * count + 0.25 * (np.roll(count, 1, axis) + np.roll(count, -1, axis))
    f = np.floor(k).astype(int)
    w = k - f
    out, sum_ = np.zeros_like(c), np.zeros(len(c))
    for d in np.ndindex(2, 2, 2):
        share = np.prod(np.where(d, w, 1 - w), axis=1)
        at = tuple((f + d).T)
        out += share[:, None] * total[at]
        sum_ += share * count[at]
    return out / np.maximum(sum_, 1e-9)[:, None]


SIZE = 2048


def paint(body, at, brows):
    """His skin. The two photographs of MakeHuman are the ground, the rest is his own."""
    old = read_picture(ARGS.pack / "skins/middleage_caucasian_male/middleage_lightskinned_male_diffuse.png")[..., :3]
    young = read_picture(ARGS.pack / "skins/young_caucasian_male/young_lightskinned_male_diffuse.png")[..., :3]
    skin = (0.62 * old + 0.38 * young).astype(np.float64)
    where = lay_out(body, SIZE)
    seen = ~np.isnan(where[..., 0])
    p = where[seen]
    eye = 0.5 * (at["LeftEye"] + at["RightEye"])
    q = p - eye
    c = skin[seen]
    # Both photographs are pale and pink. A man who has seen some sun is not.
    c = c ** 1.12 * [0.94, 0.885, 0.835]
    grey = c @ [0.3, 0.6, 0.1]
    c = grey[:, None] + (c - grey[:, None]) * 1.04
    # The photographs of the limbs were taken in another light than those of the trunk.
    body_ = smooth(-q[:, 1], 0.10, 0.17)
    even = level(p, c)
    tone = c.mean(axis=0) * 0.35 + even[np.argsort(-body_)[: len(c) // 2]].mean(axis=0) * 0.65
    c *= 1 + (np.clip(tone / np.maximum(even, 0.05), 0.75, 1.45) - 1) * (0.75 * body_)[:, None]
    # Blood shows at the nose, the cheeks, the ears and the knuckles.
    x = np.abs(q[:, 0])
    ruddy = np.exp(-((q[:, 1] + 0.036) / 0.016) ** 2 - (x / 0.016) ** 2) * (q[:, 2] > 0.01)
    ruddy += 0.75 * np.exp(-((q[:, 1] + 0.036) / 0.020) ** 2 - ((x - 0.043) / 0.020) ** 2) * (q[:, 2] > -0.02)
    ruddy += 0.7 * np.exp(-((q[:, 1] + 0.012) / 0.03) ** 2) * smooth(x, 0.068, 0.078) * (q[:, 1] > -0.06)
    ruddy *= 0.75 + 0.5 * noise(p, 160, 3)
    c *= 1 - ruddy[:, None] * [0.02, 0.13, 0.12]
    # Yellow above the brow, cooler round the mouth where the beard is.
    c *= 1 + (smooth(q[:, 1], 0.02, 0.05) * (q[:, 2] > -0.03))[:, None] * [0.01, 0.01, -0.03]
    mouth = np.exp(-((q[:, 1] + 0.071) / 0.0125) ** 2 - (x / 0.026) ** 2)
    beard = smooth(-q[:, 1], 0.040, 0.062) * (1 - smooth(-q[:, 1], 0.112, 0.135)) * smooth(q[:, 2], -0.082, -0.050)
    side = smooth(-q[:, 1], 0.004, 0.05) * smooth(x, 0.058, 0.068) * smooth(q[:, 2], -0.085, -0.070) * (1 - smooth(q[:, 2], -0.058, -0.042)) * (1 - smooth(-q[:, 1], 0.095, 0.120))
    cheek = np.exp(-((q[:, 1] + 0.050) / 0.018) ** 2 - ((x - 0.045) / 0.016) ** 2)
    beard = np.clip(np.maximum(beard, side) * (1 - mouth) * (1 - 0.9 * cheek), 0, 1)
    grain = 0.55 + 0.9 * noise(p, 1500, 5) * (0.6 + 0.8 * noise(p, 90, 9))
    c *= 1 - (0.30 * beard * grain)[:, None] * [1.0, 0.90, 0.78]
    # Lips a man has, not lipstick.
    grey = c @ [0.3, 0.6, 0.1]
    c = c + (0.45 * mouth)[:, None] * (grey[:, None] * [1.16, 0.93, 0.88] - c)
    # Tone never lies evenly, and a few spots tell of years outside.
    broad = noise(p, 28, 1) - 0.5
    fine = noise(p, 240, 2) - 0.5
    c *= 1 + broad[:, None] * [0.05, 0.08, 0.10] + fine[:, None] * [0.035, 0.05, 0.055]
    spots = smooth(noise(p, 330, 7), 0.87, 0.95) * smooth(noise(p, 60, 8), 0.45, 0.75)
    c *= 1 - spots[:, None] * [0.10, 0.17, 0.22]
    # Shaved close the scalp shows through, a little darker than the rest.
    grows, _ = scalp(p, at, lay_out(body, SIZE, body.ear[:, None])[seen][:, 0])
    grows *= p[:, 1] > at["Head"][1] - 0.075
    old_scalp = smooth(level(p, c) @ [0.3, 0.6, 0.1], 0.52, 0.40) * (1 - grows) * (p[:, 1] > at["Head"][1] - 0.03) * (q[:, 2] < -0.05)
    c *= 1 + (0.30 * old_scalp)[:, None]
    c *= 1 - (0.42 * grows)[:, None] * [0.95, 1.0, 1.02]
    # Brows are too fine for the distance they are seen from, so they are part of the skin.
    hairs = read_picture(ARGS.pack / "eyebrows/eyebrow001/eyebrow001.png")[..., 3]
    near = np.nonzero((np.abs(q[:, 1] - 0.02) < 0.035) & (q[:, 2] > -0.045))[0]
    cover = np.zeros(len(near))
    for f, u in zip(brows.faces, brows.uvs):
        for a, b, d in ((0, 1, 2), (0, 2, 3))[: len(f) - 2]:
            t = brows.points[[f[a], f[b], f[d]], :2]
            m = np.array([t[1] - t[0], t[2] - t[0]]).T
            if abs(np.linalg.det(m)) < 1e-12:
                continue
            k = np.linalg.inv(m) @ (p[near, :2] - t[0]).T
            inside = (k[0] >= 0) & (k[1] >= 0) & (k.sum(axis=0) <= 1)
            if inside.any():
                w = k[:, inside]
                place = np.array(u[a]) + np.outer(w[0], np.array(u[b]) - u[a]) + np.outer(w[1], np.array(u[d]) - u[a])
                cover[inside] = np.maximum(cover[inside], sample(hairs[..., None], place)[:, 0])
    cover = (cover * (0.62 + 0.5 * noise(p[near], 1400, 40)))[:, None].clip(0, 0.92)
    c[near] = c[near] * (1 - cover) + cover * [0.20, 0.145, 0.115]
    skin[seen] = np.clip(c, 0, 1)
    # Run the colours over the edge, or the seams show in the distance.
    filled, solid = skin.copy(), seen.copy()
    for _ in range(12):
        total, count = np.zeros_like(filled), np.zeros(solid.shape)
        for axis, step in ((0, 1), (0, -1), (1, 1), (1, -1)):
            moved, there = np.roll(filled, step, axis), np.roll(solid, step, axis)
            total += moved * there[..., None]
            count += there
        fresh = ~solid & (count > 0)
        filled[fresh] = total[fresh] / count[fresh][:, None]
        solid |= fresh
    filled[~solid] = c.mean(axis=0)
    alpha = np.zeros((SIZE, SIZE))
    alpha[seen] = grows
    return np.dstack([filled, alpha])


# Height of the hairline over the eyes, by the angle from straight ahead: brow,
# temple, the short strip before the ear, over it, down behind it and the nape.
HAIRLINE = np.array([(0, 0.066), (28, 0.069), (42, 0.063), (54, 0.045), (62, 0.030), (68, 0.004), (72, -0.018), (79, -0.020), (83, -0.008), (90, 0.002), (101, -0.004),
                     (108, -0.024), (116, -0.048), (130, -0.066), (180, -0.074)])


def edge(turn, height):
    """How far it is to the hairline over the skin in metres. Height alone says too much where the line is steep."""
    line = np.column_stack([np.radians(HAIRLINE[:, 0]) * 0.085, HAIRLINE[:, 1]])
    spot = np.column_stack([np.radians(turn) * 0.085, height])
    far = np.full(len(spot), np.inf)
    for a, b in zip(line, line[1:]):
        k = np.clip((spot - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
        far = np.minimum(far, np.linalg.norm(spot - a - k[:, None] * (b - a), axis=1))
    return far * np.sign(height - np.interp(turn, HAIRLINE[:, 0], HAIRLINE[:, 1]))


def scalp(p, at, ear):
    """Where his hair grows, from 0 to 1, and how long it is there in metres."""
    q = p - 0.5 * (at["LeftEye"] + at["RightEye"])
    turn = np.degrees(np.arctan2(np.abs(q[:, 0]), q[:, 2] + 0.095))
    uneven = 0.007 * (noise(p, 95, 31) - 0.5) + 0.004 * (noise(p, 300, 32) - 0.5)
    over = q[:, 1] - np.interp(turn, HAIRLINE[:, 0], HAIRLINE[:, 1]) + uneven
    # The clippers went round the sides and the nape. Over the forehead nothing was cut.
    in_ = edge(turn, q[:, 1]) + uneven
    cut = smooth(turn, 36, 54)
    # The shells hide the skin from a third on, so the thin part of the edge is long and flat.
    fade = 0.36 * np.clip((in_ + 0.007) / 0.015, 0, 1) + 0.64 * smooth(in_, 0.006, 0.024)
    grows = smooth(over, -0.004, 0.013) * (1 - cut) + fade * cut
    length = 0.0032 + 0.0118 * smooth(q[:, 1], 0.020, 0.085)
    length *= 1 - 0.55 * cut * (1 - smooth(in_, 0.002, 0.028))
    return grows * (1 - smooth(ear, 0.12, 0.30)), length


# Making him -----------------------------------------------------------------


SHELLS = 12


def hair(body, at):
    grows, length = scalp(body.points, at, body.ear)
    grows *= body.weight[:, INDEX["Head"]] + body.weight[:, INDEX["Neck"]] > 0.5
    body.extra[:, 2], body.extra[:, 3] = grows, length
    head = (body.pick([max(grows[i] for i in f) > 0.004 for f in body.faces]))
    n = normals(head)
    eye = 0.5 * (at["LeftEye"] + at["RightEye"])
    crown = eye + [0.006, 0.105, -0.125]
    away = head.points - crown
    comb = away - n * np.sum(away * n, axis=1, keepdims=True)
    comb /= np.maximum(np.linalg.norm(comb, axis=1, keepdims=True), 0.02)
    # Forward on top, down at the sides, and never two the same.
    lie = 0.55 + 0.5 * (noise(head.points, 45, 4) - 0.5)
    sweep = np.array([noise(head.points, 60, k) - 0.5 for k in (21, 22, 23)]).T * 0.8
    comb = comb + sweep - n * np.sum(sweep * n, axis=1, keepdims=True)
    out = []
    for k in range(SHELLS):
        t = (k + 0.4) / SHELLS
        # It lies down towards the edge. How dense it is there stands in the picture.
        size = head.extra[:, 3] * (0.45 + 0.55 * head.extra[:, 2])
        rise = n * t * (1 - 0.30 * t)
        points = head.points + size[:, None] * (rise + comb * (lie * t * t)[:, None])
        extra = np.column_stack([np.full(len(points), t), np.ones(len(points)), head.extra[:, 2], head.extra[:, 3]])
        shell = Part("Hair", points, head.faces, head.uvs, head.weight, extra)
        shell.flow = comb * (2 * lie * t)[:, None] + n * (1 - 0.6 * t)
        out.append(shell)
    whole = join("Hair", out)
    whole.flow = np.concatenate([s.flow for s in out])
    whole.flow /= np.linalg.norm(whole.flow, axis=1, keepdims=True)
    return whole


def normals(part):
    n = np.zeros_like(part.points)
    for f in part.faces:
        p = part.points[f]
        way = sum(np.cross(p[i] - p[0], p[(i + 1) % len(f)] - p[0]) for i in range(1, len(f) - 1))
        for i in f:
            n[i] += way
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def eyeballs(at, base):
    """Two balls with a cornea on each. The iris is painted by the shader."""
    parts = []
    for side, k in (("Left", "l"), ("Right", "r")):
        shell = base.points[sorted({i for f in base.groups[f"helper-{k}-eye"] for i in base.faces[f][0]})]
        middle = 0.5 * (shell.min(axis=0) + shell.max(axis=0))
        radius = 0.5 * np.median(shell.max(axis=0) - shell.min(axis=0))
        print(f"MAN eye {side} at {middle.round(4)} radius {radius:.4f}")
        at[side + "Eye"] = middle
        points, faces, uvs = [], [], []
        rings, around = 16, 28
        for i in range(rings + 1):
            a = np.pi * 0.62 * (i / rings) ** 1.25
            r = radius
            bulge = radius * 0.085 * (1 - smooth(a, 0.30, 0.58))
            for j in range(around):
                b = 2 * np.pi * j / around
                way = np.array([np.sin(a) * np.cos(b), np.sin(a) * np.sin(b), np.cos(a)])
                points.append(middle + way * r + np.array([0, 0, bulge]))
        for i in range(rings):
            for j in range(around):
                m = (j + 1) % around
                quad = [i * around + j, (i + 1) * around + j, (i + 1) * around + m, i * around + m]
                faces.append(quad if i else quad[:3])
                uvs.append([[(points[q][0] - middle[0]) / radius * 0.5 + 0.5, (points[q][1] - middle[1]) / radius * 0.5 + 0.5] for q in faces[-1]])
        weight = np.zeros((len(points), len(BONES)))
        weight[:, INDEX["Head"]] = 1
        extra = np.zeros((len(points), 4))
        extra[:, 1], extra[:, 3] = 1, radius
        parts.append(Part("Eyes", points, faces, uvs, weight, extra))
    return join("Eyes", parts)


def shade(parts, solid):
    """How much of the sky every point can see, for the corners no light map knows."""
    trees = [BVHTree.FromPolygons([tuple(p) for p in s.points], s.faces) for s in solid]
    rng = np.random.default_rng(5)
    rays = rng.normal(size=(56, 3))
    rays /= np.linalg.norm(rays, axis=1, keepdims=True)
    for part in parts:
        n = normals(part)
        for i, (p, m) in enumerate(zip(part.points, n)):
            ways = rays * np.sign(rays @ m)[:, None] + m * 0.35
            start = Vector(p + m * 0.0012)
            open_ = 0
            for w in ways:
                hit = min((h[3] for h in (t.ray_cast(start, Vector(w), 0.09) for t in trees) if h[0] is not None), default=0.09)
                open_ += smooth(hit, 0.0, 0.09)
            part.extra[i, 1] = open_ / len(ways)


def build():
    base = Base()
    base.shape()
    table = weights(base)
    at = pivots(base)
    for b in ("Pelvis", "Chest", "Neck", "Head", "LeftEye", "RightUpper", "RightFore", "RightHand", "RightThigh", "RightShin", "RightFoot", "RightToes"):
        print(f"MAN {b} {at[b].round(4)}")
    whole = group(base, table, "Body", base.groups["body"])
    lids = {k: base.delta(f"expression/units/caucasian/eye-{k}-closure") * base.scale * [-1, 1, 1] for k in ("left", "right")}
    used = sorted({i for f in base.groups["body"] for i in base.faces[f][0]})
    blink = (lids["left"] + lids["right"])[used]
    garments, neck = clothes(base, table, at)
    garments.append(join("Socks", [sock(base, table, whole, side, at) for side in ("Left", "Right")]))
    eyes = eyeballs(at, base)
    whole.ear = np.linalg.norm(base.delta("ears/l-ear-wing-incr") + base.delta("ears/r-ear-wing-incr"), axis=1)[used]
    whole.ear /= whole.ear.max()
    grown = hair(whole, at)
    brows = fitted(base, table, "eyebrows", "eyebrow001", "Brows")
    skin = paint(whole, at, brows)
    top = at["RightFoot"][1] + 0.090
    under = hidden(whole, at, neck)
    feet = [whole.points[f][:, 1].max() < top for f in whole.faces]
    # What is inside the mouth stays shut away.
    inner = []
    for f, u in zip(whole.faces, whole.uvs):
        x, y = np.mean(u, axis=0)
        head = whole.weight[f[0], INDEX["Head"]] > 0.4
        inner.append(head and (x < 0.16 and 0.53 < y < 0.65 or 0.25 < x < 0.44 and 0.16 < y < 0.36 or x > 0.74 and y < 0.145))
    whole.blink = blink
    keep = [not (a or b or c) for a, b, c in zip(under, feet, inner)]
    index = sorted({i for f, k in zip(whole.faces, keep) if k for i in f})
    body = whole.pick(keep)
    body.blink = blink[index]
    # Where cloth lies on him he gives a little, or he shows through it.
    cloth = [BVHTree.FromPolygons([tuple(p) for p in g.points], g.faces) for g in garments]
    n = normals(body)
    for i, p in enumerate(body.points):
        if any(t.ray_cast(Vector(p - n[i] * 0.004), Vector(n[i]), 0.022)[0] is not None for t in cloth):
            body.points[i] = p - n[i] * 0.007
    for name, p in (("shirt", garments[0].points), ("shorts", garments[1].points), ("body", body.points)):
        far = p[np.abs(p[:, 0]) > 0.45]
        print("MAN", name, "beyond the elbow", len(far), far[:, 1].min() if len(far) else "")
    lashes = fitted(base, table, "eyelashes", "eyelashes02", "Lashes")
    # Those are made for a cover girl. His are half as long.
    lids_tree = BVHTree.FromPolygons([tuple(p) for p in whole.points], whole.faces)
    roots = np.array([lids_tree.find_nearest(Vector(p))[0][:] for p in lashes.points])
    lashes.points = roots + 0.42 * (lashes.points - roots)
    # A man's lower lashes are not seen from where anybody stands.
    lashes.root = roots
    # Lashes ride on the lid they grow from.
    tree = KDTree(len(whole.points))
    for i, p in enumerate(whole.points):
        tree.insert(p, i)
    tree.balance()
    eye = 0.5 * (at["LeftEye"][1] + at["RightEye"][1])
    upper = [lashes.root[f][:, 1].mean() > eye + 0.0005 for f in lashes.faces]
    held = np.array([blink[tree.find(p)[1]] for p in lashes.root])
    # The whole row goes down with the lid, not each hair by itself.
    for side in (-1, 1):
        of = (lashes.points[:, 0] * side > 0) & (lashes.root[:, 1] > eye + 0.0005)
        for i in np.nonzero(of)[0]:
            near = np.abs(lashes.points[:, 0] - lashes.points[i, 0]) < 0.004
            held[i] = held[of & near][np.argmax(np.linalg.norm(held[of & near], axis=1))]
    used = sorted({i for f, k in zip(lashes.faces, upper) if k for i in f})
    # On a shut eye they point down.
    held = held - np.outer(1.7 * np.maximum(0, lashes.points[:, 1] - lashes.root[:, 1]), [0, 1, 0])
    lashes = lashes.pick(upper)
    lashes.blink = held[used]
    shade([body, *garments], [body, *garments])
    for p in (lashes,):
        p.extra[:, 1] = 1
    return base, at, body, neck, garments, eyes, grown, lashes, skin


def show(at, body, garments, eyes, grown, lashes, skin):
    """Quick pictures, long before the game sees him."""
    ARGS.out.mkdir(parents=True, exist_ok=True)
    write_picture(ARGS.out / "skin.png", skin[..., :3])
    scene = bpy.context.scene
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)

    def material(name, color, rough, picture=None, alpha=None):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (*color, 1)
        b.inputs["Roughness"].default_value = rough
        for path, socket in ((picture, "Base Color"), (alpha, "Alpha")):
            if path:
                t = m.node_tree.nodes.new("ShaderNodeTexImage")
                t.image = bpy.data.images.load(str(path))
                m.node_tree.links.new(t.outputs["Color" if socket == "Base Color" else "Alpha"], b.inputs[socket])
        if name == "Body":
            b.inputs["Subsurface Weight"].default_value = 0.25
            b.inputs["Subsurface Radius"].default_value = (0.012, 0.004, 0.002)
        return m

    looks = {
        "Body": material("Body", (1, 1, 1), 0.45, ARGS.out / "skin.png"),
        "Shirt": material("Shirt", (0.16, 0.17, 0.18), 0.85),
        "Shorts": material("Shorts", (0.11, 0.12, 0.13), 0.85),
        "Socks": material("Socks", (0.10, 0.11, 0.12), 0.9),
        "Eyes": material("Eyes", (0.75, 0.72, 0.68), 0.1),
        "Hair": material("Hair", (0.02, 0.014, 0.010), 0.6),
        "Lashes": material("Lashes", (0.01, 0.01, 0.01), 0.6, None, ARGS.pack / "eyelashes/eyelashes02/eyelashes02.png"),
    }
    iris = material("Iris", (0.09, 0.045, 0.02), 0.1)
    for part in (body, *garments, eyes, grown, lashes):
        mesh = bpy.data.meshes.new(part.name)
        faces = part.faces
        if part.name == "Hair":
            faces = faces[: len(faces) // SHELLS * 4]
        mesh.from_pydata([(p[0], p[2], p[1]) for p in part.points], [], [f[::-1] for f in faces])
        uv = mesh.uv_layers.new()
        uv.data.foreach_set("uv", np.array([c for u in part.uvs[: len(faces)] for c in u[::-1]], np.float32).ravel())
        mesh.shade_smooth()
        ob = bpy.data.objects.new(part.name, mesh)
        ob.data.materials.append(looks[part.name])
        if part.name == "Eyes":
            ob.data.materials.append(iris)
            for poly, u in zip(mesh.polygons, part.uvs):
                x, y = np.mean(u, axis=0) - 0.5
                poly.material_index = int(x * x + y * y < 0.055)
        scene.collection.objects.link(ob)
        print(f"MAN {part.name}: {len(part.points)} points, {sum(len(f) - 2 for f in part.faces)} triangles")
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.data.angle = 3.2, 0.02
    sun.rotation_euler = (np.radians(-48), 0, np.radians(-155))
    scene.collection.objects.link(sun)
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.65, 0.8, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.55
    scene.world = world
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples, scene.cycles.use_denoising = 40, True
    eye = 0.5 * (at["LeftEye"] + at["RightEye"])

    def shot(name, target, way, distance, lens, size):
        way = np.array(way, float) / np.linalg.norm(way)
        spot = np.array(target) + way * distance
        camera.location = (spot[0], spot[2], spot[1])
        look = Vector((-way[0], -way[2], -way[1]))
        camera.rotation_euler = look.to_track_quat("-Z", "Y").to_euler()
        camera.data.lens = lens
        scene.render.resolution_x, scene.render.resolution_y = size
        scene.render.filepath = str(ARGS.out / name)
        bpy.ops.render.render(write_still=True)

    shot("face.png", eye + [0, -0.03, -0.05], (0.35, 0.02, 1), 0.95, 85, (900, 1000))
    shot("front-face.png", eye + [0, -0.03, -0.05], (0, 0.0, 1), 0.95, 85, (800, 900))
    shot("profile.png", eye + [0, -0.03, -0.06], (1, 0.05, 0.05), 0.95, 85, (800, 900))
    shot("front.png", (0, 0.9, 0), (0.25, 0.05, 1), 4.2, 70, (900, 1100))
    shot("back.png", (0, 0.9, 0), (0.5, 0.15, -1), 4.2, 70, (900, 1100))


# Handing him over -------------------------------------------------------------


BACK = np.array([-3.5, 0.0, -26.0])


def hand(at):
    """His own right hand in the frame of the glove, and the glove's shapes closed on thinner fingers."""
    import glove

    j = lambda name: at["Right" + name] * 1000
    wrist = j("Hand")
    ahead = glove.unit(j("Finger10") - wrist)
    thumb = j("Finger00") - j("Finger30")
    thumb = glove.unit(thumb - ahead * np.dot(thumb, ahead))
    frame = np.column_stack([np.cross(thumb, ahead), thumb, ahead])
    # His palm is thinner than the glove and his fingers start further from the wrist.
    # Laid so that both hands close on a handle in the same place.
    spot = lambda p: frame.T @ (p - wrist) + glove.WRIST + BACK
    radii = [(9.4, 8.6, 7.6, 6.6), (9.6, 8.8, 7.8, 6.8), (9.2, 8.4, 7.4, 6.4), (8.4, 7.4, 6.6, 5.8), (11.5, 10.8, 9.8, 8.2)]
    digits = []
    for d in range(5):
        joints = [spot(j(f"Finger{d}{k}")) for k in range(3)] + [spot(j(f"Tip{d}"))]
        digits.append(glove.Digit(joints, glove.THUMB_PAD if d == 4 else (-1, 0, 0), radii[d]))
    glove.DIGITS, glove.GIVE = digits, 2.0
    # A hand at rest is already bent a little. The shapes count from straight.
    curl = glove.curl

    def straight(index, bends, spread=0.0):
        d, was, own = digits[index], 0.0, []
        for k in range(3):
            tilt = np.degrees(np.arctan2(-d.frames[k][0, 2], d.frames[k][2, 2]))
            own.append(tilt - was)
            was = tilt
        return curl(index, [b - o for b, o in zip(bends, own)], spread)

    glove.curl = straight
    shapes = glove.poses()
    for d in digits:
        print("MAN digit", [np.round(x, 1).tolist() for x in d.joints])
    return frame, shapes, glove.quaternion


def ready(part):
    """Corners with one normal for each point, split where the picture has a seam."""
    n = normals(part)
    index, points, triangles = {}, [], []
    for f, u in zip(part.faces, part.uvs):
        corner = []
        for i, t in zip(f, u):
            key = (i, round(t[0], 5), round(t[1], 5))
            if key not in index:
                index[key] = len(points)
                points.append(key)
            corner.append(index[key])
        for k in range(1, len(corner) - 1):
            triangles.append((corner[0], corner[k], corner[k + 1]))
    pick = [k[0] for k in points]
    lean = np.zeros((len(points), 4))
    if hasattr(part, "flow"):
        lean[:, :3] = part.flow[pick]
    elif hasattr(part, "blink"):
        b = part.blink[pick]
        size = np.linalg.norm(b, axis=1)
        lean[:, 3] = size
        lean[:, :3] = np.where(size[:, None] > 1e-6, b / np.maximum(size[:, None], 1e-9), [0, 0, 1])
    lean[np.linalg.norm(lean[:, :3], axis=1) < 0.5, 2] = 1
    weight = part.weight[pick]
    best = np.argsort(-weight, axis=1)[:, :4]
    amount = np.take_along_axis(weight, best, axis=1)
    amount /= amount.sum(axis=1, keepdims=True)
    print(f"MAN {part.name}: {len(points)} vertices, {len(triangles)} triangles")
    table = np.zeros(len(points), dtype=[("p", "<f4", 3), ("n", "<f4", 3), ("t", "<f4", 4), ("uv", "<f4", 2), ("e", "<f4", 4), ("b", "u1", 4), ("w", "<f4", 4)])
    table["p"], table["n"], table["t"], table["uv"] = part.points[pick], n[pick], lean, [k[1:] for k in points]
    table["e"], table["b"], table["w"] = part.extra[pick], best, amount
    return table, np.array(triangles, "<u2" if len(points) < 65536 else "<u4")


def thin(part, share):
    """The same shape with fewer triangles, for a few steps further away."""
    bm = part.mesh()
    mesh = bpy.data.meshes.new("thin")
    bm.to_mesh(mesh)
    bm.free()
    ob = bpy.data.objects.new("thin", mesh)
    bpy.context.collection.objects.link(ob)
    for b in BONES:
        ob.vertex_groups.new(name=b)
    m = ob.modifiers.new("d", "DECIMATE")
    m.ratio, m.use_collapse_triangulate = share, True
    done = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    bm = bmesh.new()
    bm.from_mesh(done)
    out = Part.of(part.name, bm)
    if hasattr(part, "blink"):
        tree = KDTree(len(part.points))
        for i, p in enumerate(part.points):
            tree.insert(p, i)
        tree.balance()
        out.blink = np.array([part.blink[tree.find(p)[1]] for p in out.points])
    return out


def divide(body, neck):
    """What the wearer of the eyes must not see, and the rest."""
    above = [np.dot(body.points[f].mean(axis=0) - neck[0], neck[1]) > -0.026 and body.weight[f][:, [INDEX["Head"], INDEX["Neck"], INDEX["Chest"]]].mean(axis=0).sum() > 0.5
             for f in body.faces]
    out = []
    for keep in (above, [not a for a in above]):
        part = body.pick(keep)
        part.blink = body.blink[sorted({i for f, k in zip(body.faces, keep) if k for i in f})]
        out.append(part)
    # Looking down at himself he must not look into his own neck. It is closed
    # there, which nobody else ever sees.
    limbs = out[1]
    edges = {}
    for f in limbs.faces:
        for a, b in zip(f, f[1:] + f[:1]):
            edges[a, b] = f
    rim = {a: b for a, b in edges if (b, a) not in edges
           and np.dot(limbs.points[a] - neck[0], neck[1]) > -0.052 and abs(limbs.points[a][0]) < 0.12
           and np.dot(limbs.points[b] - neck[0], neck[1]) > -0.052}
    ring, at_ = [], max(rim, key=lambda i: np.dot(limbs.points[i] - neck[0], neck[1]))
    while at_ in rim and at_ not in ring:
        ring.append(at_)
        at_ = rim[at_]
    print("MAN neck closed over", len(ring), "of", len(rim), "points")
    middle = len(limbs.points)
    place = next(u[f.index(ring[0])] for f, u in zip(limbs.faces, limbs.uvs) if ring[0] in f)
    limbs.points = np.vstack([limbs.points, limbs.points[ring].mean(axis=0) - neck[1] * 0.030])
    limbs.weight = np.vstack([limbs.weight, limbs.weight[ring].mean(axis=0)])
    limbs.extra = np.vstack([limbs.extra, [0, 0.10, 0, 0]])
    limbs.blink = np.vstack([limbs.blink, [0, 0, 0]])
    for a, b in zip(ring, ring[1:] + ring[:1]):
        limbs.faces.append([b, a, middle])
        limbs.uvs.append([place, place, place])
    return out


def cap(grown):
    """One layer of the hair, closed, for the distance."""
    n = len(grown.points) // SHELLS
    k = int(SHELLS * 0.55)
    faces = len(grown.faces) // SHELLS
    keep = [min(grown.extra[i, 2] for i in f) > 0.3 for f in grown.faces[:faces]]
    one = Part("Hair", grown.points[k * n : (k + 1) * n], grown.faces[:faces], grown.uvs[:faces], grown.weight[:n], grown.extra[k * n : (k + 1) * n].copy())
    one.extra[:, 0] = 0
    return one.pick(keep)


def write(at, body, neck, garments, eyes, grown, lashes, skin):
    ARGS.out.mkdir(parents=True, exist_ok=True)
    write_picture(ARGS.out / "ManSkin.png", skin)
    write_picture(ARGS.out / "ManLashes.png", read_picture(ARGS.pack / "eyelashes/eyelashes02/eyelashes02.png")[..., 3:].repeat(3, axis=2))
    lashes.name = "Fringe"
    head, limbs = divide(body, neck)
    near = [("Head", [head, eyes, grown, lashes]), ("Body", [limbs, *garments])]
    far = [("Head", [thin(head, 0.34), thin(eyes, 0.12), cap(grown)]), ("Body", [thin(limbs, 0.34), *(thin(g, 0.30) for g in garments)])]
    frame, shapes, quaternion = hand(at)
    out = BytesIO()

    def text(s):
        out.write(pack("<B", len(s)) + s.encode())

    out.write(pack("<Ii", 0x314E414D, len(BONES)))
    for b in BONES:
        text(b)
        out.write(pack("<3f", *at[b]))
    for tip in [f"{s}Tip{d}" for s in ("Left", "Right") for d in range(5)] + ["LeftToeTip", "RightToeTip"]:
        out.write(pack("<3f", *at[tip]))
    out.write(pack("<4f3f", *quaternion(frame), *((np.array([0, 0, 13.0]) + BACK) * 0.001)))
    out.write(pack("<i", len(shapes)))
    for shape in shapes:
        for turns in shape.turns:
            for m in turns:
                out.write(pack("<4f", *quaternion(m)))
    out.write(pack("<i", 2))
    for level in (near, far):
        for name, parts in level:
            print("MAN", name)
            text(name)
            out.write(pack("<i", len(parts)))
            for part in parts:
                table, triangles = ready(part)
                text(part.name)
                out.write(pack("<iii", len(table), triangles.size, triangles.itemsize))
                out.write(table.tobytes())
                out.write(triangles.tobytes())
    data = gzip.compress(out.getvalue(), 9, mtime=0)
    (ARGS.out / "Man.bytes").write_bytes(data)
    print(f"MAN {len(data)} bytes")


def main():
    base, at, body, neck, garments, eyes, grown, lashes, skin = build()
    if not ARGS.look:
        write(at, body, neck, garments, eyes, grown, lashes, skin)
    else:
        show(at, body, garments, eyes, grown, lashes, skin)


if __name__ == "__main__":
    main()
