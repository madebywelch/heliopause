"""Bakes the paint of the hull into two pictures that the hull shader wraps round her: along her from the stern to the bow, round her by
the angle from the top at a height of 1.75, over starboard to the keel and up again to port. It closes on itself.

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/swift/bake.py [-- --out DIR --size 4096]
"""
import argparse
from math import pi
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "parts")]; sys.dont_write_bytecode = True
import bmesh
import bpy
import numpy as np
from mathutils import Vector as V
import livery, ship as W

ENDS, AXIS = (-5.00, 4.50), 1.75                                     # SwiftPaint.cs has the same


def painted(o):
    """The faces of the stern frame that wear the paint and can be seen, as an object of their own. The rest stays and casts its shade."""
    keep = o.material_slots.find("hull")
    if keep < 0: return None
    new = bpy.data.objects.new("Cowl", o.data.copy()); bpy.context.scene.collection.objects.link(new); new.matrix_world = o.matrix_world
    zc = W.BELL["z"]; side, rise = W.COWL["root"]
    def seen(f):
        p = f.calc_center_median(); away = V((p.x, 0, p.z - zc)).normalized()
        return f.normal.dot(away) > .05 and p.y < side + rise * away.z ** 2 + .004          # before the root it lies inside the hull
    for me, mine in ((o.data, False), (new.data, True)):
        bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if (f.material_index == keep) != mine or mine and not seen(f)], context="FACES"); bm.to_mesh(me); bm.free()
    return new


def main():
    a = argparse.ArgumentParser(); a.add_argument("--out", default=str(HERE.parents[2] / "Assets/Heliopause/Models/Resources")); a.add_argument("--size", type=int, default=4096); a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    bpy.ops.wm.read_factory_settings(use_empty=True); W.kit.MAT.clear(); W.set_level(.0004); c = W.build(); s = bpy.context.scene; skins = []
    for o in list(c.objects):
        if o.type != "MESH": continue
        n, b = o.name.split(".")[0], o.parent.name[2:]
        if n in ("Hull plate", "Door skin"): skins.append((o, "door" if n == "Door skin" else "hull"))
        elif n == "Door pressings":
            # The lower pressing shares the skin's paint. Its own shadow would stain
            # its whole face. Keep the window doubler above the gap for the bake.
            bm = bmesh.new()
            bm.from_mesh(o.data)
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < 1.90], context="VERTS")
            bm.to_mesh(o.data)
            bm.free()
        elif b.split()[0] in ("Engine", "Fan", "Leg", "Foot", "Strut", "Rod", "Steps", "Step") or n.endswith("lass"): o.hide_render = True          # what moves leaves no dirt where it happens to stand
    # Last the frame round the drive, first its skin and then the ribs on it, with hardly a margin: ahead of it goes on the hull
    ship = [o for o in c.all_objects if o.type == "MESH" and o.name.split(".")[0] == "Stern bell"]
    for part, single in (("cowl", True), ("rib", False)): skins += [(q, part) for q in [painted(o) for o in ship if (len(o.material_slots) == 1) == single] if q]
    if [p for _, p in skins][-2:] != ["cowl", "rib"]: raise SystemExit("The stern frame has changed, bake.py does not find its skin and its ribs")
    for o, _ in skins:
        me = o.data; uv = me.uv_layers.new(name="wrap"); co = np.empty(len(me.vertices) * 3, "f4"); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3); li = np.empty(len(me.loops), "i4"); me.loops.foreach_get("vertex_index", li); P = co[li]
        start, total = np.empty(len(me.polygons), "i4"), np.empty(len(me.polygons), "i4"); me.polygons.foreach_get("loop_start", start); me.polygons.foreach_get("loop_total", total); v = np.arctan2(P[:, 0], P[:, 2] - AXIS) / (2 * pi)
        # A face to port that ends on the top line belongs to the end of the picture, also when rounding puts its corner a hair to starboard
        # A face across the lowest line has corners at both ends of the picture. It is laid on one side as a whole
        least, most = np.minimum.reduceat(v, start), np.maximum.reduceat(v, start); v = v + np.repeat((most - least > .5), total) * (v < 0); v = np.where(np.repeat(most < 1e-5, total) & ~np.repeat(most - least > .5, total), v + 1, v)
        uv.data.foreach_set("uv", np.stack([(P[:, 1] - ENDS[0]) / (ENDS[1] - ENDS[0]), v], 1).ravel().astype("f4"))
    s.render.engine = "CYCLES"; p = bpy.context.preferences.addons["cycles"].preferences; p.compute_device_type = "METAL"; p.get_devices()
    for d in p.devices: d.use = True
    s.cycles.device = "GPU"; s.cycles.samples = 12; s.render.bake.margin = 64; s.render.bake.use_clear = False
    for what, name, space in (("colour", "SwiftPaint", "sRGB"), ("make", "SwiftPaintMake", "Non-Color")):
        im = bpy.data.images.new(name, a.size, a.size, float_buffer=False); im.colorspace_settings.name = space; im.generated_color = (.5, .5, .5, 1)
        for i, (o, part) in enumerate(skins):
            m = livery.hullpaint(f"{what} {i}", part, what=what); t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = im; m.node_tree.nodes.active = t; o.data.materials.clear(); o.data.materials.append(m); bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o; bpy.ops.object.bake(type="EMIT", use_clear=False, margin=2 if part in ("cowl", "rib") else 64)
        im.filepath_raw = str(Path(a.out).resolve() / (name + ".jpg")); im.file_format = "JPEG"; im.save(quality=91) if bpy.app.version >= (4, 0) else im.save(); print("BAKED", name, Path(im.filepath_raw).stat().st_size, flush=True)


if __name__ == "__main__":
    main()
