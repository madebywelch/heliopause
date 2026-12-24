"""Generate the Heliopause suit FBX with Blender 5.3 in background mode.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/suit.py -- Assets/Heliopause/Models/Suit.fbx

Blender coordinates are X starboard, Y forward, Z up. Keep material and mesh
names aligned with Shipyard, which orients the model under the Unity root.
"""

import itertools
import random
import sys
from math import copysign, cos, sin, tau
from pathlib import Path

import bpy
from mathutils import Matrix
from mathutils import Vector as V

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True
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
    materials,
    plate,
    rail,
    screw,
    select,
    stencil,
    strut,
)

rng = random.Random(617)


def suit_materials():
    # Soft layers, hard components, and separate rigid sections for the first-person rig.
    for key, color in {
        "Navy": "313C51",
        "Rubber": "28292B",
        "Black": "191C20",
        "Bone": "D7CCB8",
        "Ivory": "E7DAC1",
        "Orange": "D6541F",
        "Steel": "999997",
        "DarkSteel": "4A4742",
        "Wool": "A7421C",
        "Leather": "795035",
        "Status": "FFB550",
        "Phosphor": "A5F5AE",
    }.items():
        mat = bpy.data.materials.new(name=key)
        mat.diffuse_color = tuple((int(color[i : i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)) + (1.0,)
        mat.roughness = 0.3 if "Steel" in key else 0.68
        mat.metallic = 0.7 if "Steel" in key else 0.08
        materials[key] = mat


def shaped(mat, rows, s=1, n=24, power=0.865, crush=0):
    def scal(a):
        return copysign(abs(a) ** power, a)

    loops = []
    for i, (x, y, z, a, b) in enumerate(rows):

        def pos(t, i=i, x=x, y=y, z=z, a=a, b=b):
            m = 1 + crush * (
                0.53 * sin(3 * t - i * 0.8) + 0.19 * sin(t * 7 + 0.86 * i) + 0.20 * cos(t * 4 + 2.4 * i)
            )
            return (
                s * (x + a * scal(cos(t)) * m),
                y + b * scal(sin(t)) * m,
                z + crush * 0.09 * sin(t * 2 + 0.8 * i),
            )

        loops.append([pos(t * tau / n) for t in range(n)])
    loft(mat, loops, smooth=True)


def band(mat, x, y, z, rx, ry, h, s=1, r=0.003, p=0.88):
    shaped(
        mat,
        [
            (x, y, z - h * 0.5, rx - r, ry - r),
            (x, y, z - h * 0.5 + r, rx, ry),
            (x, y, z + h * 0.5 - r, rx, ry),
            (x, y, z + h * 0.5, rx - r, ry - r),
        ],
        s,
        power=p,
    )


def textile(mat, keys, s=1):
    rows = []
    for start, end in itertools.pairwise(keys):
        n = max(1, int(abs(end[2] - start[2]) / 0.037))
        for i in range(n):
            x, y, z, a, b = (v + (w - v) * i / n for v, w in zip(start, end))
            k = rng.uniform(-0.002, 0.003)
            rows.append((x, y, z, a + k, b + k))
    rows.append(keys[-1])
    shaped(mat, rows, s, 24, 0.905, 0.047)


def torso():
    select("Chest")
    textile(
        "Navy",
        [
            (0, -0.022, 0.805, 0.130, 0.085),
            (0, -0.018, 0.857, 0.182, 0.115),
            (0, -0.013, 0.929, 0.195, 0.126),
            (0, -0.009, 1.019, 0.179, 0.117),
            (0, -0.007, 1.086, 0.166, 0.119),
            (0, -0.006, 1.22, 0.199, 0.129),
            (0, 0, 1.29, 0.210, 0.132),
            (0, -0.016, 1.378, 0.195, 0.104),
            (0, -0.014, 1.398, 0.121, 0.092),
        ],
    )
    band("Rubber", 0, -0.011, 0.976, 0.206, 0.143, 0.091, p=0.78)
    band("Orange", 0, -0.011, 0.975, 0.207, 0.144, 0.011, p=0.78)
    band("Black", 0, -0.009, 1.03, 0.181, 0.127, 0.03)
    band("Black", 0, -0.015, 1.379, 0.157, 0.125, 0.026)
    band("Steel", 0, -0.015, 1.397, 0.147, 0.113, 0.014)
    plate("DarkSteel", (0, 0.13, 0.981), 0.108, 0.071, 0.016, 0, 0.024, (X, Z, Y))
    plate("Steel", (0, 0.152, 0.981), 0.096, 0.053, 0.013, 0, 0.006, (X, Z, Y))
    box("Orange", (0, 0.161, 0.98), (0.052, 0.008, 0.014), 0.003)
    for z in [1.062, 1.102]:
        band("Rubber", 0, -0.014, z, 0.18, 0.131, 0.018)
    for side in (-1, 1):
        # Harness webbing and utility packs.
        for x, y, w, h in ((0.107, 0.115, 0.083, 0.112), (0.182, 0.034, 0.073, 0.121)):
            box("Black", (side * x, y, 0.976), (w, 0.067, h), 0.011)
            box("Rubber", (side * x, y + 0.026, 0.946), (w - 0.009, 0.033, 0.051), 0.009)
            box("Navy", (side * x, y + 0.035, 1.001), (w - 0.008, 0.04, 0.057), 0.011)
            box("Orange", (side * x, y + 0.051, 0.99), (0.016, 0.013, 0.027), 0.003)
        strut("Black", (0.113 * side, 0.11, 1.01), (0.153 * side, 0.098, 1.37), 0.039, 0.028)
        box("DarkSteel", (side * 0.149, 0.112, 1.313), (0.049, 0.024, 0.066), 0.006)
        box("Black", (side * 0.149, 0.126, 1.312), (0.033, 0.010, 0.05), 0.003)
        box("Orange", (side * 0.149, 0.13, 1.319), (0.026, 0.01, 0.015), 0.001)
        cyl("DarkSteel", (side * 0.132, 0.102, 1.172), (side * 0.132, 0.152, 1.172), 0.043, 18)
        cyl("Steel", (side * 0.132, 0.152, 1.172), (side * 0.132, 0.166, 1.172), 0.034, 14)
        cyl("Rubber", (side * 0.132, 0.166, 1.172), (side * 0.132, 0.183, 1.172), 0.024, 14)
        path = [
            V((side * x, y, z))
            for x, y, z in (
                (0.132, 0.177, 1.172),
                (0.132, 0.198, 1.164),
                (0.146, 0.199, 1.145),
                (0.174, 0.171, 1.113),
                (0.199, 0.099, 1.101),
                (0.208, 0, 1.137),
                (0.196, -0.141, 1.189),
                (0.118, -0.174, 1.219),
            )
        ]
        for i, (a, b) in enumerate(itertools.pairwise(path)):
            rail("Rubber", a * 0.99 + b * 0.01, b + (b - a).normalized() * 0.004, 0.013)
            if i in (2, 4, 6):
                cyl("DarkSteel", a, a + (b - a).normalized() * 0.018, 0.016, 12)
    plate("Rubber", (0, 0.108, 1.235), 0.218, 0.192, 0.034, 0, 0.047, (X, Z, Y), 0.004)
    plate("Bone", (0, 0.149, 1.236), 0.206, 0.155, 0.022, 0, 0.026, (X, Z, Y), 0.004)
    plate("Black", (0, 0.17, 1.251), 0.167, 0.102, 0.017, 0, 0.011, (X, Z, Y))
    for j in range(6):
        box(
            "Phosphor" if j < 4 else "DarkSteel", (-0.047, 0.184, 1.217 + j * 0.01), (0.04, 0.005, 0.006), 0.001
        )
    for j in range(3):
        cyl("DarkSteel", (0.002 + 0.028 * j, 0.181, 1.23), (0.002 + 0.028 * j, 0.187, 1.23), 0.009, 12)
        cyl(
            "Orange" if j == 1 else "Rubber",
            (0.002 + 0.028 * j, 0.187, 1.23),
            (0.002 + 0.028 * j, 0.19, 1.23),
            0.006,
            12,
        )
    stencil("REGULATOR", (0, 0.182, 1.281), X, -Z, 0.018, "Phosphor")
    # Padded graphite pressure pack.
    box("Rubber", (0, -0.159, 1.206), (0.334, 0.149, 0.369), 0.042)
    box("Bone", (0, -0.224, 1.197), (0.308, 0.073, 0.314), 0.032)
    for side in (-1, 1):
        cyl("DarkSteel", (0.118 * side, -0.181, 1.351), (0.118 * side, -0.181, 1.382), 0.028)
        for i in range(7):
            box("DarkSteel", (0.064 * side, -0.261, 1.233 + 0.011 * i), (0.098, 0.008, 0.007), 0.001)


def limbs():
    for side, name in [(-1, "Left"), (1, "Right")]:
        select(name + "Leg")
        # Straight seams and shallow wrinkles in the pressure liner.
        textile(
            "Navy",
            [
                (0.11, 0.003, 0.928, 0.083, 0.103),
                (0.111, 0.001, 0.847, 0.107, 0.131),
                (0.125, 0.007, 0.744, 0.109, 0.118),
                (0.128, 0.023, 0.616, 0.092, 0.097),
                (0.137, 0.037, 0.507, 0.081, 0.091),
                (0.141, 0.032, 0.436, 0.081, 0.082),
                (0.149, -0.011, 0.365, 0.077, 0.091),
                (0.151, -0.009, 0.30, 0.075, 0.073),
                (0.155, 0.012, 0.146, 0.067, 0.067),
            ],
            side,
        )
        for z in [0.455, 0.48, 0.51, 0.54]:
            band("Rubber", 0.14, 0.025, z, 0.084, 0.101, 0.018, side)
        band("DarkSteel", 0.147, 0.005, 0.392, 0.082, 0.108, 0.025, side)
        band("Rubber", 0.127, 0.023, 0.595, 0.104, 0.11, 0.038, side)
        band("Orange", 0.127, 0.023, 0.596, 0.105, 0.111, 0.011, side)
        band("Rubber", 0.123, 0.007, 0.742, 0.116, 0.124, 0.032, side)
        # Utility pouch and shin armor
        box("Black", (side * 0.213, 0.009, 0.686), (0.078, 0.149, 0.176), 0.024)
        box("Wool", (side * 0.236, 0.011, 0.68), (0.061, 0.134, 0.145), 0.023)
        box("Rubber", (side * 0.261, 0.013, 0.722), (0.018, 0.131, 0.058), 0.007)
        box("Orange", (side * 0.271, 0.013, 0.699), (0.013, 0.032, 0.048), 0.004)
        for mat, y, w, h, r, d in [
            ("Black", 0.097, 0.167, 0.173, 0.058, 0.060),
            ("Bone", 0.140, 0.151, 0.139, 0.050, 0.028),
            ("DarkSteel", 0.159, 0.116, 0.072, 0.025, 0.018),
        ]:
            plate(mat, (0.139 * side, y, 0.486), w, h, r, 0, d, (X, Z, Y), 0.007)
        for i in range(3):
            box("Rubber", (0.139 * side, 0.178, 0.467 + i * 0.019), (0.083, 0.006, 0.008), 0.002)
        for i in (-1, 1):
            screw((0.139 * side + 0.051 * i, 0.169, 0.521), Y, 0.006)
        plate("DarkSteel", (0.147 * side, 0.057, 0.33), 0.119, 0.158, 0.027, 0, 0.047, (X, Z, Y), 0.009)
        plate("Rubber", (0.147 * side, 0.098, 0.327), 0.083, 0.147, 0.019, 0, 0.013, (X, Z, Y), 0.004)
        for z in [0.306, 0.32, 0.334, 0.348]:
            box("Black", (0.147 * side, 0.112, z), (0.064, 0.004, 0.008), 0.001)
        # Moulded boots, heel, welt, toe cap and cross straps.
        shaped(
            "Rubber",
            [
                (0.157, 0.079, 0.009, 0.086, 0.176),
                (0.157, 0.08, 0.03, 0.088, 0.178),
                (0.157, 0.081, 0.05, 0.083, 0.177),
                (0.157, 0.085, 0.082, 0.081, 0.174),
                (0.156, 0.094, 0.113, 0.079, 0.153),
                (0.156, 0.068, 0.136, 0.077, 0.127),
                (0.156, 0.029, 0.166, 0.073, 0.087),
                (0.156, 0.008, 0.213, 0.071, 0.076),
                (0.156, 0.007, 0.256, 0.076, 0.078),
            ],
            side,
            28,
            0.707,
        )
        band("Black", 0.157, 0.079, 0.027, 0.092, 0.181, 0.034, side, 0.006, p=0.64)
        band("DarkSteel", 0.157, 0.078, 0.05, 0.09, 0.18, 0.016, side, 0.003, p=0.65)
        for j in range(9):
            box(
                "Black",
                (0.157 * side, -0.062 + j * 0.035, 0.013),
                (0.181 if 1 < j < 7 else 0.147, 0.021, 0.026),
                0.005,
            )
        for z in [0.178, 0.215, 0.249]:
            band("Black", 0.156, 0.012, z, 0.079, 0.088, 0.023, side)
            box("Steel", (0.221 * side, 0.065, z), (0.023, 0.037, 0.023), 0.004)
        band("Orange", 0.156, 0.012, 0.237, 0.079, 0.088, 0.009, side, 0.001)
        shaped(
            "DarkSteel",
            [
                (0.157, 0.208, 0.053, 0.085, 0.054),
                (0.157, 0.207, 0.084, 0.082, 0.052),
                (0.157, 0.20, 0.108, 0.077, 0.052),
                (0.157, 0.197, 0.121, 0.064, 0.045),
                (0.157, 0.181, 0.129, 0.056, 0.028),
            ],
            side,
            24,
            0.67,
        )
        for i in range(4):
            y = 0.106 + i * 0.017
            z = 0.163 - i * 0.008
            strut("Alloy", (0.103 * side, y, z - 0.003), (0.205 * side, y, z + 0.003), 0.009, 0.011, 0.003)
        for s in [-1, 1]:
            strut(
                "Black",
                (0.157 * side + 0.053 * s, 0.104, 0.159),
                (0.157 * side + 0.053 * s, 0.169, 0.128),
                0.013,
                0.014,
                0.002,
            )
        select(name + "Arm")
        # Sleeve and reinforced shoulder cap
        textile(
            "Navy",
            [
                (0.222, -0.01, 1.399, 0.045, 0.061),
                (0.228, -0.008, 1.369, 0.087, 0.091),
                (0.237, 0.006, 1.329, 0.096, 0.097),
                (0.252, 0.012, 1.263, 0.087, 0.093),
                (0.263, 0.018, 1.177, 0.076, 0.08),
                (0.279, 0.022, 1.101, 0.068, 0.071),
                (0.289, 0.04, 1.045, 0.069, 0.061),
            ],
            side,
        )
        band("Wool", 0.253, 0.012, 1.252, 0.091, 0.099, 0.079, side, 0.008)
        band("Orange", 0.255, 0.012, 1.233, 0.092, 0.100, 0.014, side)
        for j in range(4):
            band("Rubber", 0.284, 0.036, 1.043 + j * 0.023, 0.074, 0.071, 0.019, side)
        # Angled arm tubes use an orthonormal frame attached to the forearm.
        a = V((side * 0.29, 0.042, 1.063))
        b = V((side * 0.272, 0.195, 0.837))
        axisD = (b - a).normalized()
        u = axisD.cross(X).normalized()
        v = u.cross(axisD).normalized()

        def ring_section(mat, low, high, r, r2=None, n=24, a=a, b=b):
            cyl(mat, a.lerp(b, low), a.lerp(b, high), r, n, r2 or r, 0.003)

        ring_section("Rubber", -0.008, 1.05, 0.066, 0.051)
        ring_section("Bone", 0.10, 0.69, 0.077, 0.061)
        ring_section("DarkSteel", 0.08, 0.163, 0.079, 0.079)
        ring_section("Orange", 0.22, 0.287, 0.078, 0.075)
        ring_section("DarkSteel", 0.665, 0.731, 0.067)
        ring_section("Black", 0.732, 0.803, 0.063)
        ring_section("Orange", 0.81, 0.944, 0.061)
        ring_section("Steel", 0.939, 0.989, 0.062)
        ring_section("Rubber", 0.984, 1.07, 0.057)
        # Large glove control, visible on the outside of a turned wrist.
        n = (-u * 0.82 - v * 0.57 * side).normalized()
        r = axisD.cross(n).normalized()
        at = a.lerp(b, 0.436) + n * 0.065
        plate("Black", at, 0.088, 0.128, 0.012, 0, 0.018, (r, axisD, n), 0.003)
        plate("DarkSteel", at, 0.082, 0.122, 0.010, 0.017, 0.023, (r, axisD, n), 0.002)
        if side < 0:
            plate("Black", at, 0.069, 0.101, 0.009, 0.022, 0.026, (r, axisD, n), 0.001)
            stencil("EVA", at + n * 0.027 + axisD * 0.03, r, axisD, 0.016, "Phosphor")
            for i in range(6):
                box(
                    "Phosphor" if i < 5 else "DarkSteel",
                    at + n * 0.027 + axisD * (-0.029 + i * 0.007),
                    (0.048, 0.004, 0.002),
                    0.0006,
                    (r, axisD, n),
                )
            box("Status", at + n * 0.027 - axisD * 0.043, (0.018, 0.004, 0.002), 0.0006, (r, axisD, n))
        else:
            for j in range(3):
                box(
                    "Rubber",
                    at + n * 0.023 + axisD * (-0.032 + 0.032 * j),
                    (0.062, 0.021, 0.009),
                    0.003,
                    (r, axisD, n),
                )
        for i in (-1, 1):
            for j in (-1, 1):
                screw(at + r * 0.034 * i + axisD * 0.055 * j + n * 0.023, n, 0.003)
        # The thumb is opposed and each finger curls toward the palm.
        shaped(
            "Rubber",
            [
                (0.271, 0.19, 0.841, 0.039, 0.046),
                (0.262, 0.21, 0.815, 0.041, 0.054),
                (0.26, 0.217, 0.767, 0.041, 0.061),
                (0.257, 0.223, 0.739, 0.032, 0.054),
                (0.257, 0.225, 0.726, 0.024, 0.045),
            ],
            side,
            20,
            0.8,
        )
        shaped(
            "Bone",
            [
                (0.287, 0.211, 0.808, 0.015, 0.042),
                (0.29, 0.22, 0.78, 0.018, 0.055),
                (0.287, 0.226, 0.753, 0.016, 0.051),
                (0.285, 0.229, 0.739, 0.011, 0.043),
            ],
            side,
            16,
            0.78,
        )
        for j in range(4):
            x = 0.261 - (j - 1.5) ** 2 * 0.002
            y = 0.263 - j * 0.027
            z = 0.743 - j * 0.003 + 0.006 * (j - 1.6) ** 2
            k = [1, 1, 0.927, 0.77][j]
            finger = [
                (x, y, z, 0.015, 0.014),
                (x + 0.003, y + 0.011 * k, z - 0.019 * k, 0.014, 0.014),
                (x - 0.002, y + 0.019 * k, z - 0.043 * k, 0.014, 0.0135),
                (x - 0.011, y + 0.024 * k, z - 0.058 * k, 0.013, 0.013),
                (x - 0.030, y + 0.026 * k, z - 0.071 * k, 0.012, 0.012),
                (x - 0.041, y + 0.024 * k, z - 0.076 * k, 0.008, 0.008),
                (x - 0.043, y + 0.023 * k, z - 0.0765 * k, 0.004, 0.004),
            ]
            shaped("Black", finger, side, 13, 0.97)
            shaped(
                "DarkSteel",
                [
                    (x + 0.012, y, z + 0.014, 0.013, 0.012),
                    (x + 0.015, y + 0.004, z + 0.002, 0.013, 0.011),
                    (x + 0.014, y + 0.011 * k, z - 0.022 * k, 0.008, 0.01),
                ],
                side,
                12,
                0.91,
            )
            shaped(
                "Bone",
                [
                    (x + 0.013, y + 0.016 * k, z - 0.028 * k, 0.006, 0.01),
                    (x + 0.008, y + 0.02 * k, z - 0.039 * k, 0.007, 0.011),
                    (x + 0.004, y + 0.022 * k, z - 0.048 * k, 0.006, 0.009),
                ],
                side,
                12,
                0.9,
            )
        shaped(
            "Rubber",
            [
                (0.253, 0.237, 0.811, 0.028, 0.022),
                (0.245, 0.255, 0.792, 0.026, 0.026),
                (0.233, 0.269, 0.787, 0.022, 0.022),
                (0.222, 0.28, 0.771, 0.02, 0.020),
                (0.216, 0.286, 0.753, 0.018, 0.017),
                (0.213, 0.287, 0.743, 0.010, 0.012),
                (0.212, 0.286, 0.74, 0.006, 0.008),
            ],
            side,
            14,
        )
        shaped(
            "DarkSteel",
            [
                (0.24, 0.275, 0.794, 0.012, 0.011),
                (0.221, 0.293, 0.779, 0.013, 0.012),
                (0.215, 0.296, 0.764, 0.01, 0.009),
            ],
            side,
            12,
        )


def pose():
    # Lower-angle pose. Forward flex is concentrated in the elbows, with shoulders retained.
    for part in ("LeftArm", "RightArm"):
        for i, (mat, pts, faces, bev, smooth) in enumerate(groups[part]):
            new = []
            for x, y, z in pts:
                p = V((x, y, z))
                pivot = V((0.285, 0.036, 1.068))
                if z < 1.135:
                    delta = max(0, min((1.14 - z) / 0.107, 1.0)) ** 2
                    p = pivot + Matrix.Rotation(0.305 * delta, 3, "X") @ (p - pivot)
                new.append(tuple(p))
            groups[part][i] = (mat, new, faces, bev, smooth)


def main():
    path = begin("suit")
    hull_materials()
    suit_materials()
    torso()
    limbs()
    pose()
    export(path, segments=2)


if __name__ == "__main__":
    main()
