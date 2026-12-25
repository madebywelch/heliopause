"""Run blender -b --factory-startup --python-exit-code 1 --python Tools/Blender/lod.py."""

from pathlib import Path

import bpy
from mathutils import Vector

MODELS = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Models"
# Keep a denser silhouette for the shell and seams at the hatch and windscreen.
PARTS = {
    "Hull": {
        "Hull": .39, "Hatch": .58, "VectorDrive": .33, "Gear": .4,
        "Boarding ramp": .36, "Boarding tongue": .36,
        **{f"Gear{leg}Foot": .3 for leg in ("FL", "FR", "RL", "RR")},
    },
    "Cabin": {
        "Deck": .4, "Engineering": .29, "Head": .33, "FlightDeck": .42,
        "Stowage": .34, "Berth": .34, "Galley": .36, "PilotSeat": .39,
        "GalleyRack": .36, "AftLockers": .36, "WindowDesk": .38,
    }
}


def read(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if "FINISHED" not in bpy.ops.import_scene.fbx(filepath=str(path)):
        raise RuntimeError(f"Cannot read {path}")


def describe(obj):
    # Unity assigns submeshes by first polygon appearance. The FBX material
    # array alone can look unchanged after a lamp or a thin seal is collapsed.
    used = dict.fromkeys(poly.material_index for poly in obj.data.polygons)
    slots = [obj.data.materials[i].name for i in used]
    return (len(obj.data.loop_triangles), slots, obj.matrix_world.copy(),
            [Vector(p) for p in obj.bound_box])


def generate(model, ratios):
    read(MODELS / f"{model}.fbx")
    bpy.ops.object.select_all(action="DESELECT")
    source = {}
    for name, ratio in ratios.items():
        obj = bpy.data.objects[name]
        obj.select_set(True)
        source[name] = describe(obj)
        modifier = obj.modifiers.new("Distant view", "DECIMATE")
        modifier.ratio = ratio
        modifier.use_collapse_triangulate = True

    output = MODELS / "Resources" / f"{model}LOD.fbx"
    output.parent.mkdir(exist_ok=True)
    temporary = output.with_suffix(".tmp")
    try:
        result = bpy.ops.export_scene.fbx(
            filepath=str(temporary), use_selection=True, object_types={"MESH"},
            axis_forward="-Z", axis_up="Y", apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_UNITS", bake_anim=False,
            add_leaf_bones=False, mesh_smooth_type="OFF", use_mesh_modifiers=True,
        )
        if "FINISHED" not in result:
            raise RuntimeError(f"Cannot export {output}")

        # Check the serialized result, including units, axes and material assignments.
        read(temporary)
        total = reduced = 0
        for name, (full, materials, transform, corners) in source.items():
            count, slots, matrix, bounds = describe(bpy.data.objects[name])
            drift = max((transform @ a - matrix @ b).length for a, b in zip(corners, bounds))
            if slots != materials or drift > .025 or count > .65 * full:
                raise RuntimeError(f"{name}: {count}/{full}, {drift} m, "
                                   f"materials {slots} vs {materials}, transform {matrix} vs {transform}")
            print(f"{name:<18} {full:>6} -> {count:>6}   max bounds drift {drift:.5f} m", flush=True)
            total += full
            reduced += count
        print(f"{model} total   {total} -> {reduced}", flush=True)
        temporary.replace(output)
    finally:
        temporary.unlink(missing_ok=True)


if __name__ == "__main__":
    for asset, parts in PARTS.items():
        generate(asset, parts)
