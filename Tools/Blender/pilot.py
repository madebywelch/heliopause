"""Build the seated exterior pilot without changing the walking rig.

    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/pilot.py -- Assets/Heliopause/Models/Pilot.fbx

Metres in vessel coordinates. X is starboard, Y forward and Z up.
"""

import sys
from math import cos, radians, sin
from pathlib import Path

from mathutils import Matrix
from mathutils import Vector as V

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from suit import band, limbs, shaped, suit_materials, torso
from vessel_geometry import (
    X,
    Y,
    Z,
    begin,
    box,
    cyl,
    export,
    groups,
    hull_materials,
    loft,
    rail,
    screw,
    select,
)


def flex(degrees):
    return Matrix.Rotation(radians(degrees), 3, "X")


def compression(height, minimum):
    # Compress only the underside of the liner where it bears on a cushion.
    return minimum + (height - minimum) * 0.06 if height < minimum else height


def fit_chest(p):
    x, y, z = p
    # The pressure pack nests in the seat recess. Keep the front fittings
    # rigid while flattening the bladder between the shell and backrest.
    if y < -0.1:
        y = -0.1 + (y + 0.1) * 0.26
    return x, 2.325 - (z - 0.95) * 0.125 + y, z - 0.27715


def arm(side, points):
    joint = V((side * 0.29, 0.042, 1.063))
    elbow = V((side * 0.31, 2.235, 0.836))
    # Arm bands and cuff electronics remain rigid on their respective links.
    upper = min(z for x, y, z in points) > 1.03 and max(y for x, y, z in points) < 0.11
    upper = upper or max(z for x, y, z in points) > 1.12
    bend = flex(50)
    for point in points:
        x, y, z = V(point) - joint
        if upper:
            offset = V((x - side * 0.058 * z, y * 0.82 + z * 0.265, z * 0.84))
        else:
            offset = bend @ V((x, y, z))
            offset.y *= 0.9
        yield tuple(elbow + offset)


def leg(points):
    # Knees pass under the MFD shelf and the boot treads rest on the footwell.
    pivot = V((0, 0.023, 0.486))
    knee = V((0, 2.716, 0.694))
    thigh = flex(100)
    shin = flex(11)
    cap = flex(39)
    low = min(z for x, y, z in points)
    high = max(z for x, y, z in points)
    front = min(y for x, y, z in points)
    for point in points:
        p = V(point)
        delta = p - pivot
        upper = knee + thigh @ delta
        lower = knee + shin @ delta
        boot = p + V((0, 2.787, 0.2272))
        if high < 0.268:
            q = boot
        elif (low > 0.42 and high < 0.56) or (front > 0.09 and low > 0.385):
            q = knee + cap @ delta
        elif low > 0.56:
            q = upper
        else:
            # Knit the continuous fabric through the knee and ankle bends.
            q = boot.lerp(lower, max(0, min(1, (p.z - 0.17) / 0.12)))
            q = q.lerp(upper, max(0, min(1, (p.z - 0.39) / 0.185)))
        if p.z > 0.56:
            q.z = compression(q.z, 0.5266)
            if abs(q.x) > 0.215:
                q.z = compression(q.z, 0.562)
        yield tuple(q)


def fit_suit():
    for name, items in groups.items():
        side = -1 if name.startswith("Left") else 1
        for i, (mat, points, faces, bevel, smooth) in enumerate(items):
            if name == "Chest":
                # The walking suit label faces down towards the wearer.
                # Face it towards a viewer looking in through the canopy.
                if mat == "Phosphor" and min(p[2] for p in points) > 1.26:
                    points = [(-x, y, 2 * 1.281 - z) for x, y, z in points]
                new = [fit_chest(p) for p in points]
            elif name.endswith("Arm"):
                new = list(arm(side, points))
            else:
                new = list(leg(points))
            items[i] = (mat, new, faces, bevel, smooth)


def helmet():
    select("PilotHelmet")
    # Helmet centreline and visor align with the helm camera at (0, 2.32, 1.32).
    y = 2.278
    band("Rubber", 0, y, 1.137, 0.125, 0.107, 0.041)
    band("Steel", 0, y, 1.153, 0.135, 0.119, 0.012)
    band("Orange", 0, y, 1.162, 0.134, 0.117, 0.008)
    shaped(
        "Ivory",
        [
            (0, y + dy, z, w, d)
            for z, dy, w, d in (
                (1.161, 0, 0.118, 0.111),
                (1.179, 0.012, 0.135, 0.135),
                (1.219, 0.012, 0.154, 0.156),
                (1.30, 0, 0.164, 0.169),
                (1.359, -0.006, 0.161, 0.163),
                (1.398, -0.011, 0.148, 0.152),
                (1.431, -0.015, 0.126, 0.129),
                (1.455, -0.017, 0.094, 0.094),
                (1.47, -0.019, 0.056, 0.065),
                (1.476, -0.02, 0.023, 0.03),
            )
        ],
        n=48,
        power=0.91,
    )

    def faceplate(mat, scale, offset):
        # A wrapped pressure visor built from horizontal arcs. The inside
        # return band gives the gasket actual thickness along the temples.
        loops = []
        for height, width, radius in [
            (-0.101, 0.61, 0.138),
            (-0.091, 0.88, 0.153),
            (-0.068, 0.985, 0.178),
            (-0.031, 1, 0.196),
            (0.025, 1, 0.197),
            (0.062, 0.956, 0.185),
            (0.081, 0.84, 0.169),
            (0.088, 0.63, 0.16),
        ]:
            row = []
            for depth, samples in [(0, range(-20, 21)), (-0.013, range(20, -21, -1))]:
                for i in samples:
                    a = radians(67 * i / 20 * width * scale)
                    row.append(
                        (
                            sin(a) * (0.178 + depth + offset),
                            y + 0.020 + (radius + depth + offset) * cos(a),
                            1.319 + height * scale,
                        )
                    )
            loops.append(row)
        loft(mat, loops, smooth=True, bevel=0.001)

    faceplate("Rubber", 1.09, -0.007)
    faceplate("Steel", 1.045, 0.001)
    faceplate("Black", 1, 0.010)
    for side in (-1, 1):
        ear = V((side * 0.153, y - 0.028, 1.297))
        axis = X * side
        for mat, start, end, r in [
            ("Rubber", -0.008, 0.014, 0.08),
            ("Steel", 0.012, 0.022, 0.074),
            ("Ivory", 0.020, 0.032, 0.068),
            ("Orange", 0.031, 0.035, 0.046),
            ("DarkSteel", 0.035, 0.038, 0.036),
        ]:
            cyl(mat, ear + axis * start, ear + axis * end, r, 32, bev=0.002)
        for a in range(0, 360, 60):
            screw(ear + axis * 0.032 + (Y * cos(radians(a)) + Z * sin(radians(a))) * 0.055, axis, 0.004)
        for k in [-1, 0, 1]:
            box("Black", ear + axis * 0.038 + Z * k * 0.011, (0.003, 0.039, 0.004), 0.001)
        rail("Rubber", ear + Z * 0.025, (side * 0.163, y + 0.11, 1.349), 0.013)
        # Chin filters, gasket and retention tabs.
        collar = V((side * 0.091, y + 0.125, 1.196))
        d = V((side * 0.52, 0.78, -0.25)).normalized()
        cyl("DarkSteel", collar - d * 0.026, collar + d * 0.023, 0.031, 24)
        cyl("Steel", collar + d * 0.022, collar + d * 0.029, 0.027, 24)
        cyl("Black", collar + d * 0.028, collar + d * 0.03, 0.021, 24)
        for i in [-1, 0, 1]:
            box("Steel", collar + d * 0.031 + Z * i * 0.008, (0.026, 0.005, 0.003), 0.001)
    box("DarkSteel", (0, y + 0.154, 1.194), (0.111, 0.033, 0.034), 0.011)
    box("Orange", (0, y + 0.172, 1.194), (0.068, 0.007, 0.015), 0.003)


def main():
    path = begin("seated pilot")
    hull_materials()
    suit_materials()
    torso()
    limbs()
    fit_suit()
    helmet()
    export(path, segments=2)


if __name__ == "__main__":
    main()
