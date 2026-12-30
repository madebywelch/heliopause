"""The paint of her hull as the drawing has it. It knows where her joints, her dent, the mended patch and the replaced plate are.
bake.py turns it into SwiftPaint.jpg and SwiftPaintMake.jpg, which the game's hull shader wraps round her."""
from math import cos, pi, radians, sin
import bpy

CREAM, TEAL = "d6cdb9", "174850"
HOOPS, LONGS = (3.06, 1.13, -1.13, -2.42, -3.80, -4.24), (.60, 2.30)      # plate borders: across her at y, along her at an angle from the top
COWL = dict(hoops=(-4.72,), longs=(0, 1.25, pi), heat=(-4.60, -4.98), z=2.02)      # the frame round the drive: its borders run between its four ribs
NEWPLATE = dict(y=(-3.80, -2.42), a=(.60, 1.32))                   # starboard, behind the open door
MEND = dict(at=(1.835, 1.25, 1.82), r=(.25, .165))




def hexc(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c) + (1.0,)


class Nodes:
    def __init__(self, tree):
        self.t = tree
        tree.nodes.clear()

    def __call__(self, kind, inputs=None, **kw):
        n = self.t.nodes.new(kind)
        for k, v in kw.items():
            setattr(n, k, v)
        for k, v in (inputs or {}).items():
            s = n.inputs[k]
            if isinstance(v, bpy.types.NodeSocket):
                self.t.links.new(v, s)
            else:
                s.default_value = v
        return n

    def math(self, op, a, b=0.0, c=None, clamp=False):
        i = {0: a, 1: b}
        if c is not None:
            i[2] = c
        return self("ShaderNodeMath", i, operation=op, use_clamp=clamp).outputs[0]

    def mix(self, f, a, b, kind="MIX"):
        n = self("ShaderNodeMix", data_type="RGBA", blend_type=kind)
        n.inputs[0].default_value = 1
        for s, v in ((n.inputs[0], f), (n.inputs[6], a), (n.inputs[7], b)):
            if isinstance(v, bpy.types.NodeSocket):
                self.t.links.new(v, s)
            else:
                s.default_value = v
        return n.outputs[2]

    def ramp(self, f, a, b):
        return self("ShaderNodeMapRange", {0: f, 1: a, 2: b, 3: 0.0, 4: 1.0}, clamp=True).outputs[0]

    def noise(self, co, scale, detail=4, rough=0.6):
        return self("ShaderNodeTexNoise", {"Vector": co, "Scale": scale, "Detail": detail, "Roughness": rough}).outputs[0]


def ell(n, sep, at, r, wob, x=1):
    a = n.math("DIVIDE", n.math("SUBTRACT", sep[1], at[1]), r[0]); b = n.math("DIVIDE", n.math("SUBTRACT", sep[2], at[2]), r[1])
    d = n.math("SQRT", n.math("ADD", n.math("MULTIPLY", a, a), n.math("MULTIPLY", b, b))); d = n.math("ADD", d, n.math("MULTIPLY", n.math("SUBTRACT", wob, .5), .55))
    return n.math("MULTIPLY", n.ramp(d, 1.12, .92), n.math("GREATER_THAN", n.math("MULTIPLY", sep[0], x), 0.0))


def hullpaint(name, part="hull", rough=.36, what="colour"):
    """part: `hull`, `cowl`, or `door` and `rib`, which are pressed in one piece and have no joints. what: `colour`, or `make`, which is roughness, height of joints and rivets, and bare metal."""
    m = bpy.data.materials.new(name); m.use_nodes = True; n = Nodes(m.node_tree); co = n("ShaderNodeTexCoord").outputs["Object"]; geo = n("ShaderNodeNewGeometry"); sep = n("ShaderNodeSeparateXYZ", {0: co}).outputs
    nz = n("ShaderNodeSeparateXYZ", {0: geo.outputs["Normal"]}).outputs[2]; pz = n("ShaderNodeSeparateXYZ", {0: geo.outputs["Position"]}).outputs[2]; M = n.math
    big, mid, fine = n.noise(co, .6, 6), n.noise(co, 3.5, 8, .7), n.noise(co, 24, 7, .72)
    drip = n.noise(n("ShaderNodeMapping", {"Vector": co, "Scale": (5, 5, .30)}).outputs[0], 2.6, 7, .68); vert = M("SUBTRACT", 1.0, M("ABSOLUTE", nz))
    ang = M("ARCTAN2", M("ABSOLUTE", sep[0]), M("SUBTRACT", sep[2], 1.75)); y = sep[1]
    # Cream above, teal below, a masked edge between them that the years have chipped. It climbs towards the stern
    chips = n.noise(co, 58, 6, .72); h = M("ADD", M("SUBTRACT", sep[2], M("MULTIPLY", n("ShaderNodeMapRange", {0: sep[1], 1: -2.4, 2: -4.5}, interpolation_type="SMOOTHSTEP").outputs[0], .34)), M("MULTIPLY", M("SUBTRACT", fine, .5), .003)); k = n.ramp(h, 1.5215, 1.5190)
    sun = M("MULTIPLY", n.ramp(nz, .35, .95), n.ramp(big, .25, .70)); cream = n.mix(M("MULTIPLY", sun, .75), hexc(CREAM), hexc("ece8dd")); teal = n.mix(M("MULTIPLY", n.ramp(mid, .35, .75), .35), hexc(TEAL), hexc("2b5e64"))
    c = n.mix(k, cream, teal); worn = M("MULTIPLY", n.ramp(M("ADD", M("MULTIPLY", chips, 1.0), M("ADD", M("MULTIPLY", mid, .45), M("MULTIPLY", n.ramp(M("ABSOLUTE", M("SUBTRACT", h, 1.517)), .060, .0), .22))), .985, 1.0), n.ramp(M("ABSOLUTE", M("SUBTRACT", h, 1.517)), .075, .055)); c = n.mix(worn, c, hexc("8f8a80")); r = M("ADD", M("ADD", rough - .08, M("MULTIPLY", mid, .16)), M("MULTIPLY", sun, .22)); mt = 0.0; new = 0.0; seam = 0.0; dot = 0.0
    if part in ("hull", "cowl"):
        cowl = part == "cowl"; hoops, longs = (COWL["hoops"], COWL["longs"]) if cowl else (HOOPS, LONGS)
        reach = 1.75                                                 # metres round her for one radian. The cowl is slimmer, there it is measured
        if cowl: up = M("SUBTRACT", sep[2], 1.75); reach = M("SQRT", M("ADD", M("MULTIPLY", sep[0], sep[0]), M("MULTIPLY", up, up)))
        idx = 0.0; near = 9.0; run = M("MULTIPLY", ang, reach)
        for q in hoops: idx = M("ADD", idx, M("GREATER_THAN", y, q)); e = M("ABSOLUTE", M("SUBTRACT", y, q)); near = M("MINIMUM", near, M("ABSOLUTE", M("SUBTRACT", e, .042))); seam = M("MAXIMUM", seam, n.ramp(e, .0060, .0035))
        along = M("MULTIPLY", M("SUBTRACT", M("FRACT", M("DIVIDE", run, .105)), .5), .105); d = M("SQRT", M("ADD", M("MULTIPLY", near, near), M("MULTIPLY", along, along))); dot = n.ramp(d, .0085, .0058); near = 9.0
        girdle = 1.0 if cowl else M("MULTIPLY", M("GREATER_THAN", y, -3.80), M("LESS_THAN", y, 3.06))
        for q in longs: idx = M("ADD", idx, M("MULTIPLY", M("GREATER_THAN", ang, q), 7.0)); e = M("MULTIPLY", M("ABSOLUTE", M("SUBTRACT", ang, q)), reach); near = M("MINIMUM", near, M("ABSOLUTE", M("SUBTRACT", e, .042))); seam = M("MAXIMUM", seam, M("MULTIPLY", girdle, n.ramp(e, .0060, .0035)))
        along = M("MULTIPLY", M("SUBTRACT", M("FRACT", M("DIVIDE", y, .105)), .5), .105); d = M("SQRT", M("ADD", M("MULTIPLY", near, near), M("MULTIPLY", along, along))); dot = M("MAXIMUM", dot, M("MULTIPLY", girdle, n.ramp(d, .0085, .0058)))
        idx = M("ADD", idx, M("MULTIPLY", M("GREATER_THAN", sep[0], 0.0), 31.0)); tone = n("ShaderNodeTexWhiteNoise", {"W": M("ADD", idx, .37)}, noise_dimensions="1D").outputs[0]; q = M("ADD", .93, M("MULTIPLY", tone, .07)); c = n.mix(1.0, c, n("ShaderNodeCombineColor", {0: q, 1: q, 2: q}).outputs[0], "MULTIPLY")
        # The one plate that is not hers: a little greyer, cleaner, its lower corner never got the teal
        P = NEWPLATE; box = M("MINIMUM", M("MINIMUM", M("SUBTRACT", y, P["y"][0]), M("SUBTRACT", P["y"][1], y)), M("MULTIPLY", M("MINIMUM", M("SUBTRACT", ang, P["a"][0]), M("SUBTRACT", P["a"][1], ang)), 1.75)); box = M("MINIMUM", box, M("MULTIPLY", sep[0], 9.0))
        new = n.ramp(box, .0, .004); seam = M("MAXIMUM", seam, n.ramp(M("ABSOLUTE", box), .0075, .0045)); e = M("ABSOLUTE", M("SUBTRACT", box, .040)); a2 = M("MULTIPLY", M("SUBTRACT", M("FRACT", M("DIVIDE", M("ADD", y, run), .10)), .5), .10); dot = M("MULTIPLY", dot, M("SUBTRACT", 1.0, new)); dot = M("MAXIMUM", dot, M("MULTIPLY", new, n.ramp(M("SQRT", M("ADD", M("MULTIPLY", e, e), M("MULTIPLY", a2, a2))), .0095, .0068)))
        c = n.mix(new, c, n.mix(M("MULTIPLY", n.ramp(mid, .3, .7), .3), hexc("b4bab5"), hexc("a5ada9"))); r = M("ADD", r, M("MULTIPLY", new, .10))
        # The dent and the paint that was put over it by hand
        row = M("DIVIDE", M("ADD", sep[2], M("MULTIPLY", M("SUBTRACT", mid, .5), .012)), .047); ends = n("ShaderNodeTexWhiteNoise", {"W": M("FLOOR", row)}, noise_dimensions="1D").outputs[0]; ends2 = n("ShaderNodeTexWhiteNoise", {"W": M("ADD", M("FLOOR", row), 77.3)}, noise_dimensions="1D").outputs[0]; dy = M("SUBTRACT", y, MEND["at"][1])
        hair = n.noise(n("ShaderNodeMapping", {"Vector": co, "Scale": (1, 1.6, 95)}).outputs[0], 2.0, 5, .7); reach = M("ADD", MEND["r"][0] - .07, M("ADD", M("MULTIPLY", n.mix(M("GREATER_THAN", dy, 0.0), ends, ends2), .10), M("MULTIPLY", hair, .06))); inb = M("MINIMUM", M("SUBTRACT", reach, M("ABSOLUTE", dy)), M("SUBTRACT", MEND["r"][1], M("ABSOLUTE", M("SUBTRACT", sep[2], M("ADD", MEND["at"][2], M("MULTIPLY", M("SUBTRACT", mid, .5), .03))))))
        me = M("MULTIPLY", n.ramp(inb, .0, .003), M("GREATER_THAN", sep[0], 0.0)); gap = M("ABSOLUTE", M("SUBTRACT", M("FRACT", row), .5)); thin = M("MULTIPLY", n.ramp(hair, .52, .66), .55); c = n.mix(M("MULTIPLY", me, M("SUBTRACT", .95, thin)), c, n.mix(ends, hexc("cfb98a"), hexc("dcc898"))); c = n.mix(M("MULTIPLY", me, M("MULTIPLY", n.ramp(gap, .44, .5), .35)), c, hexc("a8946a")); r = M("ADD", r, M("MULTIPLY", me, .20))
        sc = n.noise(n("ShaderNodeMapping", {"Vector": co, "Rotation": (.35, 0, 0), "Scale": (3, 1.1, 46)}).outputs[0], 1.6, 5, .7); near_ = ell(n, sep, (1.83, 1.27, 1.80), (.17, .055), mid); scr = M("MULTIPLY", near_, n.ramp(sc, .56, .62)); c = n.mix(scr, c, hexc("77736b")); mt = M("MULTIPLY", scr, .7)
    old = M("SUBTRACT", 1.0, M("MULTIPLY", new, .8))
    st = M("MULTIPLY", M("MULTIPLY", n.ramp(drip, .50, .78), vert), M("MULTIPLY", old, .42)); c = n.mix(st, c, (.115, .098, .076, 1))
    ao = n("ShaderNodeAmbientOcclusion", {"Distance": .14}, samples=4).outputs["AO"]; c = n.mix(M("MULTIPLY", M("MULTIPLY", n.ramp(ao, .92, .35), M("ADD", .3, fine)), .75, clamp=True), c, (.050, .042, .034, 1))
    # What the engines blow back, and the ground on everything low
    blow = 0.0
    for yy in (2.52, -3.03):
        a = M("DIVIDE", M("ADD", y, -(yy - 1.05)), .72); b = M("DIVIDE", M("SUBTRACT", sep[2], .98), .42); blow = M("MAXIMUM", blow, n.ramp(M("SQRT", M("ADD", M("MULTIPLY", a, a), M("MULTIPLY", b, b))), 1.15, .25))
    low = M("MULTIPLY", n.ramp(sep[2], 1.30, .50), .26); du = M("MULTIPLY", M("MAXIMUM", M("MULTIPLY", blow, .85), low), n.ramp(M("ADD", M("MULTIPLY", mid, .7), M("MULTIPLY", fine, .4)), .28, .72)); top = M("MULTIPLY", M("MULTIPLY", n.ramp(nz, .55, .98), n.ramp(n.noise(co, 1.4, 7, .7), .38, .78)), .38)
    du = M("MULTIPLY", M("MAXIMUM", du, top), .85, clamp=True); c = n.mix(du, c, (.36, .26, .165, 1)); r = M("ADD", r, M("MULTIPLY", du, .35), clamp=True)
    if part in ("cowl", "rib"):
        # The bell bakes the enamel from the rim forward: straw, brown, then soot. The webs lead its heat into the wall behind the four ribs, so there it reaches further
        dz = M("SUBTRACT", sep[2], COWL["z"]); far = M("SQRT", M("ADD", M("MULTIPLY", sep[0], sep[0]), M("MULTIPLY", dz, dz))); a = radians(36)
        web = n.ramp(M("DIVIDE", M("ADD", M("MULTIPLY", M("ABSOLUTE", sep[0]), cos(a)), M("MULTIPLY", M("ABSOLUTE", dz), sin(a))), far), .955, 1.0)
        heat = M("ADD", n.ramp(y, *COWL["heat"]), M("ADD", M("MULTIPLY", web, .16), M("MULTIPLY", M("SUBTRACT", mid, .5), .35)))
        c = n.mix(M("MULTIPLY", n.ramp(heat, .15, .70), .65), c, hexc("d9b478"), "MULTIPLY"); c = n.mix(M("MULTIPLY", n.ramp(heat, .50, .95), .60), c, hexc("9a7358"), "MULTIPLY"); c = n.mix(M("MULTIPLY", n.ramp(heat, .78, 1.1), .60), c, hexc("37322e")); r = M("ADD", r, M("MULTIPLY", n.ramp(heat, .3, 1.0), .22), clamp=True)
    # Paint only leaves on edges and round the door
    bv = n("ShaderNodeBevel", {"Radius": .018}, samples=6).outputs[0]; e = n.ramp(n("ShaderNodeVectorMath", {0: bv, 1: geo.outputs["True Normal"]}, operation="DOT_PRODUCT").outputs["Value"], .992, .86); w = n.ramp(M("MULTIPLY", e, M("ADD", M("MULTIPLY", n.ramp(mid, .42, .62), .95), M("MULTIPLY", M("SUBTRACT", fine, .5), 1.4))), .42, .52); c = n.mix(w, c, hexc("5c5851")); mt = M("MAXIMUM", mt, M("MULTIPLY", w, .7))
    c = n.mix(M("MULTIPLY", seam, .92), c, (.016, .016, .016, 1)); c = n.mix(M("MULTIPLY", dot, .42), c, (.10, .092, .08, 1))
    H = M("ADD", .5, M("SUBTRACT", M("MULTIPLY", dot, .5), M("MULTIPLY", seam, .5)))
    e = n("ShaderNodeEmission", {0: c if what == "colour" else n("ShaderNodeCombineColor", {0: r, 1: H, 2: mt}).outputs[0]}); n("ShaderNodeOutputMaterial", {0: e.outputs[0]}); return m
