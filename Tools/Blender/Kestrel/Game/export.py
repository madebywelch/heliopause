"""Build the playable ship from the Kestrel design scene in Blender 5.3.

From the repository root run

blender -b --factory-startup --disable-autoexec Tools/Blender/Kestrel/Kestrel.blend \
    --python-exit-code 1 --python Tools/Blender/Kestrel/Game/export.py

Append -- --check to verify the packaged geometry without replacing it.
"""
import argparse
from collections import Counter, defaultdict
import filecmp
import gzip
from pathlib import Path
import re
import runpy
import struct
import sys
import tempfile

import bpy
import numpy as np

STAGE = Path(__file__).resolve().parent
ROOT = STAGE.parents[3]
TARGET = ROOT / "Assets/Heliopause/Models/Resources/Kestrel.bytes"

# Detail repeated across the stationary skin can share a draw call. Structural
# panels, lamps, glazing and articulated assemblies keep their Blender names.
TRIM = {
    "Fin", "Pressure fin", "Butt joint", "Conformal radiator", "Recessed cam",
    "Lock flag", "Weather separator", "Flush inspection hatch", "Marker bed",
    "Optical well", "Overhead spar", "Purge vent", "Service door / belly",
    "Flush release", "Lift well / aperture", "Wing root / expansion plate",
}


def finish(material):
    nodes = material.node_tree.nodes if material.node_tree else ()
    shader = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    clear = next((n for n in nodes if n.type == "BSDF_TRANSPARENT"), None)
    low = high = tuple(material.diffuse_color[:3])
    roughness = .38
    metal = glow = coat = 0
    scale = (0, 0, 0)
    glass = bool(clear)
    if shader:
        inputs = shader.inputs
        base = inputs["Base Color"]
        low = high = tuple(base.default_value[:3])
        metal = inputs["Metallic"].default_value
        glow = inputs["Emission Strength"].default_value
        roughness = inputs["Roughness"].default_value
        coat = inputs["Coat Weight"].default_value
        glass |= inputs["Transmission Weight"].default_value > .08
        if glow > 0:
            low = tuple(inputs["Emission Color"].default_value[:3])
        if base.is_linked:
            source = base.links[0].from_node
            if source.type == "VALTORGB":
                low = tuple(source.color_ramp.elements[0].color[:3])
                high = tuple(source.color_ramp.elements[-1].color[:3])
    if clear:
        low = tuple(clear.inputs[0].default_value[:3])
    for node in nodes:
        if node.type == "TEX_NOISE":
            scale = (node.inputs["Scale"].default_value,) * 3
            vector = node.inputs["Vector"]
            if vector.is_linked:
                source = vector.links[0].from_node
                if source.type == "VECT_MATH":
                    scale = tuple(source.inputs[1].default_value[k] for k in (1, 2, 0))
    return low + high + (metal, roughness, coat, glow) + scale + (int(glass),)


def array(items, key, width, dtype="f"):
    data = np.empty((len(items), width), dtype=dtype)
    items.foreach_get(key, data.ravel())
    return data


def geometry(mesh, transform):
    # Blender -Y entry on starboard, dorsal +Y, flight forward +Z. Ship-space
    # positions include parent transforms so a moving rig only needs its pivot.
    m = np.array(transform, dtype="f")[[1, 2, 0]]
    m[[0, 2]] *= -1
    m[1, 3] -= 2.25
    mesh.calc_loop_triangles()
    corners = array(mesh.loops, "vertex_index", 1, "i").ravel()
    vertices = array(mesh.vertices, "co", 3) @ m[:, :3].T + m[:, 3]
    normals = array(mesh.corner_normals, "vector", 3) @ np.linalg.inv(m[:, :3])
    normals /= np.maximum(1e-6, np.linalg.norm(normals, axis=1, keepdims=True))
    data = np.column_stack((vertices[corners], normals)).astype("<f")
    triangles = array(mesh.loop_triangles, "loops", 3, "i")
    if np.linalg.det(m[:, :3]) < 0:
        triangles = triangles[:, ::-1]
    slots = array(mesh.loop_triangles, "material_index", 1, "i").ravel()
    return tuple(m[:, 3]), data, triangles, slots


def objects(collection, path=""):
    path = f"{path}/{collection.name}" if path else collection.name
    for obj in collection.objects:
        if obj.hide_render or obj.type not in {"MESH", "CURVE", "SURFACE", "FONT"}:
            continue
        chain = []
        node = obj.parent
        while node:
            chain.append(node.name)
            node = node.parent
        yield collection.name, path, obj, "/".join(reversed(chain))
    for child in collection.children:
        yield from objects(child, path)


def collect():
    deps = bpy.context.evaluated_depsgraph_get()
    materials = {}
    batches = defaultdict(list)
    pivots = {}
    stats = Counter()
    for group, path, obj, parent in objects(bpy.data.collections["Kestrel"]):
        evaluated = obj.evaluated_get(deps)
        mesh = evaluated.to_mesh()
        try:
            if not mesh or not mesh.polygons:
                continue
            pivot, data, triangles, slots = geometry(mesh, evaluated.matrix_world)
            for slot in np.unique(slots):
                if slot >= len(mesh.materials) or mesh.materials[slot] is None:
                    raise ValueError(f"Missing material on {path}/{obj.name}, slot {slot}")
                material = mesh.materials[slot]
                if material.name not in materials:
                    materials[material.name] = finish(material)
                name = obj.name
                if group in ("Upper aeroshell", "Lower monocoque") and not parent:
                    base = re.sub(r"\.\d{3}$", "", name)
                    if (base.endswith("• seal") or base in TRIM) and not materials[material.name][9]:
                        name = base
                key = (path, name, parent, material.name)
                faces = triangles if len(mesh.materials) == 1 else triangles[slots == slot]
                batches[key].append(data[faces.ravel()])
                pivots.setdefault(key, pivot)
            stats[group] += len(triangles)
        finally:
            evaluated.to_mesh_clear()
    print("SELECT", stats, "TRIANGLES", sum(stats.values()), "BATCHES", len(batches))
    return materials, batches, pivots


def write(file, materials, batches, pivots, inventory):
    def number(n):
        file.write(struct.pack("<i", n))

    def text(s):
        encoded = s.encode("utf8")
        number(len(encoded))
        file.write(encoded)

    file.write(b"KST1")
    number(len(materials))
    for name, properties in materials.items():
        text(name)
        file.write(struct.pack("<14f", *properties))
        if inventory:
            print("MATERIAL", name, properties)
    number(len(batches))
    for key, parts in sorted(batches.items()):
        raw = np.ascontiguousarray(np.concatenate(parts, axis=0))
        if not np.isfinite(raw).all():
            raise ValueError(f"Invalid vertex data for {key}")
        vertices, ix = np.unique(raw.view("V24").ravel(), return_inverse=True)
        vertices = vertices.view("<f").reshape(-1, 6)
        # Restore face locality after deduplicating positions and split normals.
        _, first = np.unique(ix, return_index=True)
        order = np.argsort(first)
        ix = np.argsort(order)[ix].astype("<i")
        vertices = vertices[order]
        for tag in key:
            text(tag)
        file.write(struct.pack("<3f", *pivots[key]))
        number(len(vertices))
        number(len(ix))
        file.write(vertices.tobytes())
        file.write(ix.tobytes())
        if inventory:
            points = vertices[:, :3]
            print("PART", *key, len(vertices), len(ix)//3, points.min(axis=0), points.max(axis=0))


def main():
    parser = argparse.ArgumentParser(description="Export Kestrel geometry and movable assemblies")
    parser.add_argument("--check", action="store_true", help="Verify a byte-for-byte match")
    parser.add_argument("--inventory", action="store_true", help="Print finishes and part bounds in deck metres")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    if not bpy.app.background or "Kestrel" not in bpy.data.collections:
        parser.error("Pass the Kestrel design scene to Blender in background mode")
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(STAGE.parents[1]))
    from parts import checked_export
    sys.path.insert(0, str(Path(bpy.data.filepath).parent / "Source"))
    for section in ("helm", "aft", "boarding", "deck", "liner", "pressure", "core", "cabinwork", "hullwork"):
        runpy.run_path(str(STAGE / (section + ".py")))["prepare"]()
    bpy.context.view_layer.update()

    (ROOT / "Temp").mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=ROOT / "Temp") as scratch:
        temp = Path(scratch) / TARGET.name
        with temp.open("wb") as stream, gzip.GzipFile(
            filename="", fileobj=stream, mode="wb", compresslevel=4, mtime=0
        ) as file:
            write(file, *collect(), args.inventory)
        checked_export.verify("Kestrel", scratch)
        if TARGET.exists() and filecmp.cmp(TARGET, temp, shallow=False):
            print("VERIFIED", TARGET, TARGET.stat().st_size)
        elif args.check:
            raise ValueError(f"Stale or absent playable model at {TARGET}")
        else:
            TARGET.parent.mkdir(parents=True, exist_ok=True)
            temp.replace(TARGET)
            print("WROTE", TARGET, TARGET.stat().st_size)


if __name__ == "__main__":
    main()
