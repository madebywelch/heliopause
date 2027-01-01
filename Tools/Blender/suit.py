"""Generate the Heliopause suit FBX with Blender 5.3 in background mode.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/suit.py -- Assets/Heliopause/Models/Suit.fbx

Blender coordinates are X starboard, Y forward, Z up. Keep material and mesh
names aligned with Shipyard, which orients the model under the Unity root.
"""

import itertools
import random
import sys
from math import copysign, cos, pi, remainder, sin, sqrt, tau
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
        "SuitShell": "D6D1BC",
        "SuitFlex": "414E5A",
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
    """Low-detail pressure pack fitted against the seated pilot's backrest."""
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
            "Phosphor" if j < 4 else "DarkSteel",
            (-0.047, 0.184, 1.217 + j * 0.01),
            (0.04, 0.005, 0.006),
            0.001,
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
    """Continuous fabric and merged limb groups used by the seated pilot."""
    for side, name in [(-1, "Left"), (1, "Right")]:
        select(name + "Leg")
        thigh = [
            (0.11, 0.003, 0.928, 0.083, 0.103),
            (0.111, 0.001, 0.847, 0.107, 0.131),
            (0.125, 0.007, 0.744, 0.109, 0.118),
            (0.128, 0.023, 0.616, 0.092, 0.097),
            (0.137, 0.037, 0.507, 0.081, 0.091),
        ]
        shin = [
            (0.141, 0.032, 0.436, 0.081, 0.082),
            (0.149, -0.011, 0.365, 0.077, 0.091),
            (0.151, -0.009, 0.30, 0.075, 0.073),
            (0.155, 0.012, 0.146, 0.067, 0.067),
        ]
        textile("Navy", thigh + shin, side)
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


# Walking garment. Each rigid rig member carries its own seams and panel
# laminates. Heights and joint centres are in Footing's rest pose.
def catmull_rom(t, a, b, c, d):
    return b + 0.5 * t * ((c - a) + t * ((2 * a - 5 * b + 4 * c - d) + t * (3 * (b - c) - a + d)))


def curve(points, steps=4):
    p = [V(q) for q in points]
    return [
        catmull_rom(t / steps, p[max(0, i - 1)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)])
        for i in range(len(p) - 1)
        for t in range(steps)
    ] + [p[-1]]


def tube(mat, points, radius, sides=7):
    """Parallel transport keeps the section continuous around a bent hose or seam."""
    points = list(points)
    rings = []
    for i, p in enumerate(points):
        t = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        if i == 0:
            u = t.cross(X if abs(t.x) < 0.8 else Y)
        u = (u - t * t.dot(u)).normalized()
        v = t.cross(u)
        r = radius[i] if isinstance(radius, list) else radius
        rings.append([p + r * (u * cos(j * tau / sides) + v * sin(j * tau / sides)) for j in range(sides)])
    loft(mat, rings, smooth=True)


def seam(points, r=0.0017, stitch=False, mat="Rubber"):
    tube(mat, points, r)
    if stitch:
        # Beeswax thread breaks at regular stitch lengths, even on a curved welt.
        for a, b in itertools.pairwise(points):
            d = (b - a).length
            count = max(1, round(d / 0.009))
            for i in range(count):
                cyl("Bone", a.lerp(b, i / count), a.lerp(b, (i + 0.58) / count), r * 1.11, 5, bev=0)


def sections(rows, z):
    for i, (a, b) in enumerate(itertools.pairwise(rows)):
        if z <= b[2]:
            t = max(0, (z - a[2]) / (b[2] - a[2]))
            prev, after = rows[max(i - 1, 0)], rows[min(i + 2, len(rows) - 1)]
            return [catmull_rom(t, *parts) for parts in zip(prev, a, b, after)]
    return rows[-1]


def taut(hem=None, patches=()):
    """How much of its folds the cloth keeps. A bound hem and a sewn-on patch
    hold it flat, or the folds cut through the edge and it looks torn."""

    def at(h, angle):
        loose = 1 if hem is None else min(1, abs(h - hem) / 0.045)
        for low, high, start, end in patches:
            up = max(low - h, h - high, 0) / 0.022
            around = max(abs(remainder(angle - (start + end) / 2, tau)) - (end - start) / 2, 0) / 0.32
            loose = min(loose, sqrt(up * up + around * around))
        return 0.12 + 0.88 * loose * loose * (3 - 2 * loose)

    return at


def fabric(mat, rows, side=1, folds=0.003, phase=0, transform=None, power=0.91, n=36, keep=None, crown=0):
    """Fit an irregular folded fabric surface, then reuse it as a pattern
    for the reinforcement, webbing and raised seams in contact with it.
    A crown adds rings near the top, so that it closes round."""
    low, high = rows[0][2], rows[-1][2]

    def at(h, angle, offset=0):
        x, y, _, a, b = sections(rows, h)
        # Swept creases are deepest near the inside of the bent joints.
        u = angle + phase
        d = h * 92 + 2.45 * cos(u * 2 - h * 11) + 0.46 * sin(3 * u + 55 * h)
        depth = folds * (
            0.83 * sin(d) - 0.36 * sin(2 * d) + 0.52 * cos(5 * u - h * 14) + 0.34 * sin(u * 9 + h * 5)
        )
        depth *= 0.61 + 0.39 * sin(u + h * 17) ** 2
        if keep:
            depth *= keep(h, angle)

        def shape(t):
            return copysign(abs(t) ** power, t)

        p = V(
            (
                side * (x + (a + depth + offset) * shape(sin(angle))),
                y + (b + depth + offset) * shape(cos(angle)),
                h,
            )
        )
        return transform(p) if transform else p

    count = max(8, round((high - low) / 0.008))
    levels = [low + (high - low) * i / count for i in range(count + 1)]
    levels[-1:] = [high - (high - levels[-2]) * 0.5**i for i in range(1, crown + 1)] + [high]
    loft(mat, [[at(h, tau * j / n) for j in range(n)] for h in levels], smooth=True)
    return at


def binding(at, mat, low, high, start, end, depth=0.003, stitched=False):
    """Bias-cut overpanel. Both selvages use the same underlying textile function."""
    count = max(2, round((high - low) / 0.008))
    width = max(5, round((end - start) * 9))
    loops = []
    for i in range(count + 1):
        h = low + (high - low) * i / count
        edge = min(1, i, count - i)
        arc = [start + (end - start) * j / width for j in range(width + 1)]
        loops.append(
            [at(h, t, depth * (0.66 + 0.34 * edge)) for t in arc] + [at(h, t, -0.002) for t in reversed(arc)]
        )
    loft(mat, loops, smooth=True)
    for angle in (start, end):
        points = [at(low + (high - low) * i / count, angle, depth) for i in range(count + 1)]
        seam(points, 0.0015, stitched)


def harness():
    select("Chest")
    shell = fabric(
        "SuitFlex",
        [
            (0, -0.016, 0.814, 0.112, 0.065),
            (0, -0.018, 0.885, 0.178, 0.105),
            (0, -0.018, 0.934, 0.182, 0.121),
            (0, -0.009, 0.981, 0.177, 0.117),
            (0, -0.009, 1.045, 0.159, 0.111),
            (0, -0.013, 1.127, 0.165, 0.116),
            (0, -0.006, 1.242, 0.190, 0.129),
            (0, -0.006, 1.304, 0.203, 0.125),
            (0, -0.016, 1.369, 0.180, 0.101),
            (0, -0.018, 1.397, 0.117, 0.085),
        ],
        folds=0.0043,
        phase=0.2,
        n=48,
    )
    for side in (-1, 1):
        binding(shell, "SuitShell", 1.021, 1.378, *sorted((0.13 * side, 1.46 * side)), stitched=True)
        binding(shell, "Black", 0.957, 1.372, *sorted((0.62 * side, 0.91 * side)), depth=0.010)
        binding(
            shell, "SuitFlex", 0.963, 1.372, *sorted((0.655 * side, 0.875 * side)), depth=0.011, stitched=True
        )
        strap = curve(
            [
                (side * x, y, z)
                for x, y, z in [
                    (0.115, 0.079, 1.337),
                    (0.124, 0.052, 1.378),
                    (0.133, 0.016, 1.402),
                    (0.131, -0.077, 1.394),
                    (0.133, -0.154, 1.358),
                    (0.121, -0.168, 1.259),
                ]
            ]
        )
        loft(
            "Rubber",
            [
                [q + X * 0.022 * s + d * 0.005 * t for s, t in [(-1, -1), (1, -1), (1, 1), (-1, 1)]]
                for i, q in enumerate(strap)
                for d in [(strap[min(i + 1, len(strap) - 1)] - strap[max(0, i - 1)]).cross(X).normalized()]
            ],
            bevel=0.002,
        )
        for s in (-1, 1):
            tube("SuitFlex", [pt + X * 0.020 * s for pt in strap], 0.002)
    # Interlocking front closure with a retained textile pull.
    binding(shell, "Black", 0.998, 1.352, -0.11, 0.11, 0.006)
    for i in range(58):
        h = 1.004 + 0.00575 * i
        a = shell(h, -0.052, 0.007)
        b = shell(h, 0.052, 0.007)
        tube("DarkSteel", [a, b], 0.0019, 6)
    p = shell(1.327, 0, 0.007)
    plate("Steel", p, 0.025, 0.036, 0.005, -0.004, 0.006, (X, Z, Y), 0.0015)
    tube(
        "Steel",
        curve(
            [
                p + V((x, 0.008, z))
                for x, z in [(-0.007, 0.006), (-0.008, -0.018), (0, -0.024), (0.008, -0.018), (0.007, 0.006)]
            ]
        ),
        0.0021,
    )
    tab = [p + V((0, y, z)) for y, z in [(0.008, -0.021), (0.019, -0.031), (0.019, -0.066), (0.022, -0.079)]]
    loft(
        "Wool",
        [
            [v + X * dx + Y * dy for dx, dy in [(-0.008, 0), (0.008, 0), (0.008, 0.003), (-0.008, 0.003)]]
            for v in tab
        ],
        bevel=0.001,
    )
    for i in (-1, 1):
        tube("Bone", [q + X * i * 0.006 + Y * 0.003 for q in tab], 0.00065, 5)

    # Helmet locking ring, waist webbing and the protected back-mounted bladder.
    for mat, z, w, d, h in [
        ("Rubber", 1.368, 0.152, 0.116, 0.034),
        ("Steel", 1.388, 0.151, 0.118, 0.013),
        ("Orange", 1.396, 0.144, 0.115, 0.006),
        ("Black", 1.405, 0.139, 0.111, 0.012),
    ]:
        band(mat, 0, -0.014, z, w, d, h, r=min(0.003, h / 3))
    band("Black", 0, -0.013, 0.975, 0.188, 0.13, 0.069, p=0.82)
    band("SuitFlex", 0, -0.013, 0.975, 0.190, 0.132, 0.047, p=0.82)
    for z in (0.949, 1.0):
        band("Rubber", 0, -0.013, z, 0.19, 0.133, 0.008, r=0.002, p=0.82)
    plate("DarkSteel", (0, 0.11, 0.975), 0.094, 0.057, 0.009, 0, 0.017, (X, Z, Y))
    for s in (-1, 1):
        plate("Steel", (s * 0.023, 0.126, 0.975), 0.043, 0.046, 0.006, 0, 0.004, (X, Z, Y), 0.001)
        plate("Black", (s * 0.028, 0.130, 0.975), 0.016, 0.029, 0.004, 0, 0.002, (X, Z, Y), 0.0005)
    band("Rubber", 0, -0.128, 1.211, 0.154, 0.092, 0.329, r=0.028, p=0.56)
    band("Bone", 0, -0.162, 1.212, 0.149, 0.080, 0.285, r=0.027, p=0.59)
    for s in (-1, 1):
        # Breathing circuit. A single ribbed hose follows a tangent bend
        # from the chest bayonet back around the waist to the life pack.
        n = V((s * 0.14, 0.945, 0.28)).normalized()
        p = shell(1.169, 0.378 * s, 0.002)
        collar = [
            ("Rubber", -0.024, 0.008, 0.045),
            ("DarkSteel", 0.007, 0.014, 0.041),
            ("Steel", 0.014, 0.019, 0.038),
            ("Black", 0.019, 0.026, 0.034),
            ("Orange", 0.026, 0.031, 0.030),
            ("DarkSteel", 0.031, 0.040, 0.026),
            ("Rubber", 0.040, 0.047, 0.021),
        ]
        for mat, d, e, r in collar:
            cyl(mat, p + n * d, p + n * e, r, 36, bev=min((e - d) * 0.26, 0.0017))
        u = n.cross(Z).normalized()
        for i in range(14):
            radial = u * cos(tau * i / 14) + n.cross(u) * sin(tau * i / 14)
            tube("Steel", [p + n * 0.020 + radial * 0.034, p + n * 0.026 + radial * 0.034], 0.00145, 6)
        hose = curve(
            [
                p + n * 0.044,
                p + n * 0.058,
                (s * 0.102, 0.173, 1.157),
                (s * 0.134, 0.154, 1.119),
                (s * 0.171, 0.094, 1.088),
                (s * 0.192, 0.021, 1.089),
                (s * 0.185, -0.088, 1.116),
                (s * 0.156, -0.156, 1.143),
                (s * 0.129, -0.176, 1.154),
            ],
            8,
        )
        tube("Rubber", hose, [0.0148 + 0.00125 * cos(tau * i / 3) for i in range(len(hose))], 16)
        for i in (1, 13, 53):
            tube("DarkSteel", hose[i : i + 3], 0.0166, 16)
        armhole(s)


def armhole(side):
    """The yoke of the chest that the head of the sleeve turns in. Its faces
    stand square on the chest and the sleeve, so both seams stay clean lines."""

    def ring(x, grow):
        # Round about the shoulder joint, so that the sleeve fits at any angle.
        loop = []
        for i in range(48):
            c, s = cos(tau * i / 48), sin(tau * i / 48)
            loop.append(
                V(
                    (
                        side * x,
                        -0.008 + (0.099 + grow) * copysign(abs(c) ** 0.9, c),
                        1.338 + ((0.066 if s > 0 else 0.090) + grow) * copysign(abs(s) ** 0.9, s),
                    )
                )
            )
        return loop

    inner, outer = ring(0.158, -0.001), ring(0.206, -0.002)
    loft("SuitFlex", [inner, ring(0.166, 0.002), ring(0.184, 0.003), ring(0.199, 0.001), outer], smooth=True)
    seam([*inner, inner[0]], 0.0024)
    seam([*outer, outer[0]], 0.0032)
    line = ring(0.197, 0.0016)
    seam([*line, line[0]], 0.0013, True)


def pressure_joint(side, x, y, z, rx, ry, rz):
    shaped(
        "Rubber",
        [
            (x, y, z + rz * sin(i * tau / 40), rx * cos(i * tau / 40), ry * cos(i * tau / 40))
            for i in range(-9, 10)
        ],
        side,
        28,
        0.96,
    )


def leg(side, name):
    select(name + "Leg")
    patch = (0.668, 0.827, 1.31, 1.81)
    at = fabric(
        "SuitFlex",
        [
            (0.139, 0.031, 0.481, 0.070, 0.067),
            (0.138, 0.030, 0.536, 0.082, 0.087),
            (0.131, 0.023, 0.616, 0.086, 0.089),
            (0.124, 0.011, 0.71, 0.094, 0.102),
            (0.116, 0.004, 0.791, 0.096, 0.114),
            (0.111, -0.005, 0.856, 0.097, 0.108),
            (0.11, -0.004, 0.921, 0.072, 0.076),
        ],
        side,
        0.005,
        side * 0.5,
        keep=taut(patches=[patch]),
    )
    binding(at, "SuitShell", 0.528, 0.851, -0.81, 1.21, 0.0035, True)
    binding(at, "Wool", *patch, 0.004)
    for z in (0.558, 0.764):
        for dz, r, mat in [(-0.009, 0.0029, "Rubber"), (0.009, 0.0029, "Rubber"), (0, 0.0075, "Black")]:
            tube(mat, [at(z + dz, t * tau / 48, 0.003) for t in range(49)], r, 7)
    # Shaped, gusseted pouch is sewn to the outer thigh below the webbing.
    binding(at, "SuitFlex", 0.607, 0.748, 0.62, 1.44, 0.016, True)
    line = [at(0.713, 0.64 + i * 0.032, 0.017) for i in range(26)]
    tube("Black", line, 0.004)
    for i in range(len(line) - 2):
        if i % 2 == 0:
            p = at(0.713, 0.64 + (i + 1) * 0.032, 0.021)
            tube("Steel", [p - Z * 0.002, p + Z * 0.002], 0.0009, 5)
    tube(
        "Orange",
        curve(
            [
                line[2],
                line[2] + V((side * 0.006, 0.010, -0.008)),
                line[2] + V((side * 0.013, 0.006, -0.028)),
                line[3] + V((side * 0.009, 0.005, -0.032)),
                line[3],
            ]
        ),
        0.002,
    )
    select(name + "Shin")
    pressure_joint(side, 0.139, 0.031, 0.486, 0.082, 0.079, 0.085)
    at = fabric(
        "SuitFlex",
        [
            (0.156, 0.012, 0.159, 0.053, 0.059),
            (0.154, 0.005, 0.228, 0.066, 0.069),
            (0.151, -0.009, 0.313, 0.065, 0.080),
            (0.149, -0.014, 0.355, 0.073, 0.084),
            (0.141, 0.015, 0.414, 0.073, 0.078),
            (0.139, 0.032, 0.49, 0.071, 0.070),
        ],
        side,
        0.0034,
        0.4 * side,
    )
    binding(at, "SuitShell", 0.216, 0.405, -1.2, 1.17, 0.0035, True)
    for h in (0.227, 0.242, 0.257):
        tube("Rubber", [at(h, t * tau / 42, 0.0045) for t in range(43)], 0.0054, 8)
    # Asymmetric sliding knee guard. The leg stays clear of the shin
    # during flexion while the ribbed underlayer closes the back of the joint.
    cap = V((side * 0.139, 0.084, 0.478))

    def kneepad(mat, rx, rz, stages):
        def p(t, scale, d):
            x = copysign(abs(cos(t)) ** 0.77, cos(t)) * (1 + 0.115 * sin(t))
            up = copysign(abs(sin(t)) ** 0.77, sin(t))
            return cap + V((rx * scale * x, d - 0.021 * (scale * x) ** 2, rz * scale * up))

        loft(mat, [[p(i * tau / 36, scale, d) for i in range(36)] for d, scale in stages], smooth=True)

    kneepad("Rubber", 0.080, 0.092, [(-0.027, 0.83), (-0.006, 1), (0.020, 1), (0.033, 0.96), (0.037, 0.76)])
    kneepad(
        "DarkSteel",
        0.075,
        0.083,
        [(0.021, 0.99), (0.036, 1), (0.043, 0.91), (0.049, 0.68), (0.052, 0.47), (0.053, 0.18)],
    )
    for i in range(5):
        h = -0.034 + 0.016 * i
        line = [
            cap
            + V(
                (
                    x,
                    0.053 - 0.0265 * (x / 0.075) ** 2 - 0.0021 * (h / 0.04) ** 2,
                    h + 0.003 * (x / 0.048) ** 2,
                )
            )
            for x in [j * 0.005 for j in range(-10, 11)]
        ]
        tube("Rubber", line, 0.003, 8)
    for s in (-1, 1):
        p = V((side * 0.139 + s * 0.073, 0.033, 0.486))
        cyl("DarkSteel", p - X * s * 0.008, p + X * s * 0.012, 0.029, 24, bev=0.003)
        cyl("Steel", p + X * s * 0.012, p + X * s * 0.014, 0.019, 20, bev=0.0007)
        screw(p + X * s * 0.014, X * s, 0.008)
        q = cap + V((s * 0.044, 0.038, 0.056))
        screw(q, Y, 0.005)


def boot(side, name):
    select(name + "Boot")
    pressure_joint(side, 0.156, 0.012, 0.171, 0.063, 0.068, 0.067)
    # Wide metatarsal platform, relieved arch and swept outer toe. The
    # last carries the instep hardware and the raised perimeter of the sole.
    sole = [
        (-0.092, 0.041, -0.004),
        (-0.084, 0.058, -0.004),
        (-0.051, 0.069, -0.003),
        (0.014, 0.072, 0),
        (0.078, 0.068, 0.004),
        (0.142, 0.078, 0.010),
        (0.190, 0.078, 0.012),
        (0.228, 0.067, 0.014),
        (0.249, 0.051, 0.013),
        (0.258, 0.031, 0.010),
        (0.261, 0.014, 0.008),
    ]
    upper = [
        (-0.088, 0.038, 0.036, 0.095, -0.003),
        (-0.076, 0.057, 0.031, 0.134, -0.003),
        (-0.056, 0.067, 0.032, 0.151, -0.002),
        (0.017, 0.073, 0.033, 0.173, 0),
        (0.072, 0.070, 0.032, 0.153, 0.004),
        (0.126, 0.074, 0.031, 0.127, 0.009),
        (0.162, 0.074, 0.032, 0.111, 0.011),
        (0.203, 0.073, 0.034, 0.103, 0.012),
        (0.231, 0.062, 0.041, 0.095, 0.012),
        (0.246, 0.037, 0.045, 0.082, 0.009),
        (0.25, 0.020, 0.050, 0.067, 0.008),
    ]

    def shoe(mat, rows):
        def point(row, t):
            y, w, bottom, top, offset = row

            def s(t):
                return copysign(abs(t) ** 0.68, t)

            return V(
                (
                    side * (0.156 + offset + w * s(cos(t))),
                    y,
                    bottom + (top - bottom) * (0.5 + 0.5 * s(sin(t))),
                )
            )

        loft(mat, [[point(row, i * tau / 32) for i in range(32)] for row in rows], smooth=True)
        return point

    for mat, z, h in [("Black", 0.009, 0.030), ("DarkSteel", 0.028, 0.042)]:
        shoe(mat, [(y, w, z + max(0, y - 0.207) * 0.20, h + max(0, y - 0.207) * 0.20, o) for y, w, o in sole])
    for index in range(11):
        y = -0.077 + index * 0.030
        w, o = next((w, o) for end, w, o in sole if end >= y)
        for s in (-1, 1):
            p = V((side * (0.156 + o + (0.452 * w * s)), y, 0.008))
            axis = Matrix.Rotation(side * s * 0.18, 3, "Z")
            box("Black", p, (w * 0.85, 0.021, 0.016), 0.0025, tuple(axis @ v for v in (X, Y, Z)))
    shoe("Rubber", upper)
    # The shaped cap takes the load at the front of the boot and laps
    # over the welt. A shallow tread protects the leather above the toe.
    cap = [
        (0.155, 0.076, 0.036, 0.115, 0.010),
        (0.168, 0.078, 0.036, 0.116, 0.011),
        (0.186, 0.080, 0.036, 0.113, 0.012),
        (0.210, 0.077, 0.036, 0.110, 0.012),
        (0.235, 0.068, 0.038, 0.104, 0.013),
        (0.251, 0.053, 0.043, 0.096, 0.012),
        (0.259, 0.029, 0.051, 0.084, 0.009),
        (0.261, 0.014, 0.055, 0.076, 0.008),
        (0.261, 0.005, 0.061, 0.069, 0.008),
    ]
    point = shoe("DarkSteel", cap)
    for index in range(4):
        row = cap[index + 1]
        line = [point(row, tau * (0.092 + 0.316 * j / 18)) for j in range(19)]
        tube("Black", line, 0.0023, 7)
    rail = [point(row, 0.07 * tau) for row in cap[:6]]
    rail += [point(cap[6], tau * (0.07 + i * 0.03)) for i in range(13)]
    rail += [point(row, 0.43 * tau) for row in reversed(cap[:6])]
    tube("Rubber", rail, 0.0027)
    # Lace anchors are placed on the actual last. The locking cables cross
    # above the instep and run through both fairleads on either side.
    anchors = []
    for y, w, bottom, top, o in [
        (0.094, 0.072, 0.032, 0.143, 0.006),
        (0.119, 0.074, 0.032, 0.131, 0.009),
        (0.143, 0.075, 0.031, 0.120, 0.011),
    ]:
        row = (y, w, bottom, top, o)
        anchors.append(row)
        for s in (-1, 1):
            p = point(row, tau * (0.25 + s * 0.161))
            n = V((s * -side * 0.75, 0.24, 0.62)).normalized()
            cyl("Rubber", p - n * 0.007, p + n * 0.006, 0.013, 14, bev=0.0015)
            cyl("Steel", p + n * 0.005, p + n * 0.010, 0.009, 16, bev=0.001)
            cyl("Black", p + n * 0.010, p + n * 0.011, 0.0045, 12, bev=0)
    for a, b in itertools.pairwise(anchors):
        for s in (-1, 1):
            line = []
            for i in range(17):
                row = tuple(u + (v - u) * i / 16 for u, v in zip(a, b))
                t = (0.25 + s * (0.161 - 0.322 * i / 16)) * tau
                n = V((side * cos(t), 0.36, sin(t))).normalized()
                line.append(point(row, t) + n * (0.008 + 0.0024 * s * sin(pi * i / 16)))
            tube("SuitShell", line, 0.0026, 7)
    band("Black", 0.156, 0.012, 0.166, 0.075, 0.083, 0.062, side, 0.009)
    band("Orange", 0.156, 0.012, 0.183, 0.0755, 0.084, 0.014, side, 0.002)
    band("Steel", 0.156, 0.012, 0.198, 0.074, 0.082, 0.009, side, 0.0015)
    for i in range(17):
        a = tau * (i / 17)
        sx = copysign(abs(sin(a)) ** 0.88, sin(a))
        sy = copysign(abs(cos(a)) ** 0.88, cos(a))
        centre = V((side * (0.156 + 0.075 * sx), 0.012 + 0.083 * sy, 0.165))
        cyl("DarkSteel", centre - Z * 0.008, centre + Z * 0.008, 0.002, 8, bev=0.0007)


def sleeve(side, name):
    select(name + "Arm")
    hem = 1.073
    badge = (1.233, 1.353, 0.72, 2.38)
    sleeve = fabric(
        "SuitShell",
        [
            (0.290, 0.042, hem, 0.0690, 0.0720),
            (0.287, 0.038, 1.095, 0.0720, 0.0750),
            (0.268, 0.020, 1.176, 0.074, 0.077),
            (0.253, 0.009, 1.254, 0.077, 0.087),
            (0.236, 0.001, 1.312, 0.080, 0.089),
            (0.229, -0.006, 1.350, 0.070, 0.077),
            (0.226, -0.008, 1.378, 0.050, 0.054),
            (0.225, -0.008, 1.392, 0.028, 0.030),
            (0.225, -0.008, 1.397, 0.004, 0.004),
        ],
        side,
        0.0057,
        side * 0.8,
        keep=taut(hem, [badge]),
        crown=3,
    )
    binding(sleeve, "SuitFlex", 1.080, 1.30, -1.77, -0.49, 0.004, True)
    binding(sleeve, "Wool", *badge, 0.004, True)
    for z in (1.102, 1.122):
        tube("Rubber", [sleeve(z, t * tau / 36, 0.001) for t in range(37)], 0.003, 8)
    # Both halves of the sleeve end in a bound hem clear of the rubber ball.
    tube("Rubber", [sleeve(hem, t * tau / 48, -0.001) for t in range(49)], 0.0045, 8)
    pressure_joint(side, 0.29, 0.042, 1.063, 0.067, 0.070, 0.067)
    select(name + "Forearm")
    elbow = V((side * 0.290, 0.042, 1.063))
    wrist = V((side * 0.272, 0.256, 0.893))
    w = (elbow - wrist).normalized()
    v = w.cross(X).normalized()
    u = v.cross(w)

    def point(q):
        return wrist + q.x * u + q.y * v + q.z * w

    # Build each layer in the bent forearm's frame, including the quilted
    # inner elbow visible to the wearer and the cuff's rotary wrist seal.
    fore = fabric(
        "SuitShell",
        [
            (0, 0, 0.034, 0.046, 0.048),
            (0, 0, 0.066, 0.056, 0.056),
            (0, -0.002, 0.107, 0.060, 0.063),
            (0, 0, 0.156, 0.065, 0.065),
            (0, 0.003, 0.214, 0.068, 0.069),
            (0, 0, 0.256, 0.0685, 0.0700),
        ],
        side,
        0.0043,
        side * 0.42,
        point,
        keep=taut(0.256, [(0.074, 0.216, 0.36, 0.83)]),
    )
    binding(fore, "SuitFlex", 0.055, 0.227, -1.82, -0.52, 0.004, True)
    binding(fore, "Wool", 0.074, 0.216, 0.36, 0.83, 0.0035, True)
    tube("Rubber", [fore(0.256, t * tau / 48, -0.001) for t in range(49)], 0.0045, 8)
    for i in range(7):
        h = 0.123 + i * 0.015
        seam([fore(h + 0.011 * sin(t), t, 0.006) for t in [-1.74 + k * 0.095 for k in range(13)]], 0.002)
    # Double-stitched outer gauntlet seam and keeper loop.
    seam([fore(0.062 + i * 0.008, -0.22, 0.0025) for i in range(24)], 0.0018, True)
    for h, r, mat in [(0.084, 0.003, "Rubber"), (0.227, 0.0023, "SuitFlex")]:
        tube(mat, [fore(h, t * tau / 40, 0.002) for t in range(41)], r)
    for mat, z1, z2, r1, r2 in [
        ("Rubber", -0.017, 0.009, 0.046, 0.054),
        ("DarkSteel", 0.008, 0.015, 0.055, 0.057),
        ("Steel", 0.015, 0.021, 0.057, 0.057),
        ("Black", 0.021, 0.024, 0.056, 0.056),
        ("Orange", 0.024, 0.036, 0.057, 0.058),
        ("DarkSteel", 0.036, 0.053, 0.059, 0.060),
        ("Black", 0.053, 0.062, 0.061, 0.061),
        ("SuitFlex", 0.062, 0.070, 0.061, 0.058),
    ]:
        cyl(mat, wrist + w * z1, wrist + w * z2, r1, 36, r2, min(0.0013, (z2 - z1) * 0.3))
    for i in range(28):
        a = tau * i / 28
        r = v * cos(a) + u * sin(a)
        tube("Steel", [wrist + w * 0.038 + r * 0.059, wrist + w * 0.050 + r * 0.060], 0.0013, 5)
    # A formed lock tongue wraps the visible part of the retaining collar.
    t = -0.86 * side
    normal = v * cos(t) + u * sin(t)
    across = normal.cross(w).normalized()
    p = wrist + w * 0.035 + normal * 0.057
    plate("Black", p, 0.036, 0.036, 0.008, -0.003, 0.004, (across, w, normal), 0.001)
    plate("Steel", p, 0.029, 0.030, 0.006, 0.004, 0.006, (across, w, normal), 0.0008)
    plate("Orange", p, 0.013, 0.021, 0.003, 0.006, 0.008, (across, w, normal), 0.0008)
    for i in [-1, 1]:
        tube(
            "DarkSteel",
            [
                p + normal * 0.008 + across * 0.005 * i + w * 0.002,
                p + normal * 0.008 + across * 0.005 * i + w * 0.008,
            ],
            0.0007,
            5,
        )


def glove(side, name):
    select(name + "Glove")
    # Single continuous palm sweeps away from the seal. Opposed thumbs and
    # gently flexed digits meet through the reinforced web below the knuckles.
    wrist = V((side * 0.272, 0.256, 0.893))
    toward = V((-side * 0.11, 0.41, -0.91)).normalized()
    back = V((side * 0.985, 0.160, -0.046))
    width = back.cross(toward).normalized() * side
    back = toward.cross(width) * side

    def hand(x, y, z):
        return wrist + back * x + width * y + toward * z

    def cushion(mat, rows, n=28):
        rings = []
        for z, x, y, rx, ry in rows:
            rings.append([hand(x + rx * cos(t), y + ry * sin(t), z) for t in [j * tau / n for j in range(n)]])
        loft(mat, rings, smooth=True)

    cushion(
        "Rubber",
        [
            (-0.018, 0, 0, 0.033, 0.039),
            (0.005, 0, 0, 0.039, 0.043),
            (0.029, 0.002, 0.002, 0.038, 0.047),
            (0.062, 0.005, 0.004, 0.035, 0.055),
            (0.089, 0.008, 0.004, 0.032, 0.056),
            (0.108, 0.006, 0.005, 0.023, 0.049),
            (0.117, 0.006, 0.004, 0.010, 0.040),
        ],
    )
    cushion(
        "SuitShell",
        [
            (0.019, 0.028, 0.003, 0.008, 0.029),
            (0.042, 0.029, 0.003, 0.012, 0.044),
            (0.068, 0.030, 0.003, 0.012, 0.050),
            (0.089, 0.030, 0.003, 0.010, 0.048),
            (0.094, 0.032, 0.002, 0.005, 0.041),
        ],
    )
    for dy in (-0.036, -0.011, 0.014, 0.039):
        tube(
            "SuitFlex",
            curve(
                [
                    hand(x, dy, z)
                    for x, z in [
                        (0.031, 0.033),
                        (0.038, 0.053),
                        (0.038, 0.075),
                        (0.036, 0.09),
                        (0.028, 0.105),
                    ]
                ]
            ),
            0.0045,
        )
    for i in range(3):
        cushion(
            "Black",
            [
                (0.006 + i * 0.007, 0, 0, 0.039, 0.046),
                (0.008 + i * 0.007, 0, 0, 0.041, 0.048),
                (0.011 + i * 0.007, 0, 0, 0.039, 0.046),
            ],
        )
    for i in range(4):
        k = (0.94, 1, 0.93, 0.78)[i]
        y = 0.044 - i * 0.0265
        h = 0.093 + 0.007 * (1 - (i - 1.3) ** 2)

        def digit(x, q, base=y, spread=0.055 - i * 0.033, height=h, length=k):
            return hand(x, base + q * spread, height + q * length)

        pts = curve(
            [
                digit(x, q)
                for x, q in [
                    (0.019, 0.000),
                    (0.019, 0.014),
                    (0.016, 0.032),
                    (0.009, 0.047),
                    (-0.002, 0.061),
                    (-0.017, 0.073),
                    (-0.031, 0.079),
                    (-0.036, 0.0795),
                ]
            ],
            3,
        )
        radii = [0.0128 - 0.0028 * t / (len(pts) - 1) for t in range(len(pts))]
        radii[-3:] = [0.009, 0.006, 0.003]
        tube("Black", pts, radii, 14)
        # Split abrasion panels leave the flexure exposed at each joint.
        tube("SuitShell", pts[:8], [0.014, 0.014, 0.014, 0.014, 0.014, 0.0138, 0.0133, 0.013], 14)
        tube("SuitFlex", pts[9:13], [0.0128, 0.0127, 0.0124, 0.0123], 14)
        tube("Rubber", pts[14:18], [0.0118, 0.0118, 0.0117, 0.0113], 14)
    thumb = curve(
        [
            hand(x, y, z)
            for x, y, z in [
                (-0.011, 0.013, 0.031),
                (-0.024, 0.033, 0.04),
                (-0.033, 0.048, 0.058),
                (-0.038, 0.049, 0.081),
                (-0.041, 0.043, 0.093),
                (-0.041, 0.04, 0.097),
            ]
        ],
        3,
    )
    tube(
        "Rubber",
        thumb,
        [
            0.021,
            0.021,
            0.021,
            0.021,
            0.02,
            0.019,
            0.018,
            0.017,
            0.016,
            0.016,
            0.015,
            0.014,
            0.013,
            0.012,
            0.009,
            0.004,
        ],
        16,
    )
    tube("SuitFlex", thumb[4:10], [0.021, 0.02, 0.019, 0.018, 0.017, 0.017], 16)
    seam(
        [hand(-0.033, y, z) for y, z in [(-0.021, 0.026), (-0.011, 0.029), (0.01, 0.034), (0.027, 0.042)]],
        0.0015,
    )


def walking_helmet():
    # A stand-in on the right pivot. The game keeps the object and fits the
    # mirrored dome and neck ring from Runtime/BubbleHelmet.cs in its place.
    from pilot import helmet

    helmet()
    groups["SuitHelmet"] = [
        (mat, [(x, y - 2.283, z + 0.28) for x, y, z in pts], faces, bev, smooth)
        for mat, pts, faces, bev, smooth in groups.pop("PilotHelmet")
    ]


def verify_attachments():
    """Catch detached trims, tread blocks and exposed seam ends before export."""
    from mathutils.bvhtree import BVHTree

    for name, parts in groups.items():
        if name == "SuitHelmet":
            continue  # Imported intact from the seated pilot.
        if name.endswith("Boot"):
            sole = min(z for _, points, *_ in parts for _, _, z in points)
            if abs(sole) > 0.0001:
                raise RuntimeError(f"{name} sole is {sole * 1000:.2f} mm from deck level")

        # Each stitch is a separate solid. Use a sweep on X to limit the
        # candidate pairs and allow a submillimetre tolerance on both skins.
        epsilon = 0.00018
        solids = []
        for i, (_, points, faces, *_) in enumerate(parts):
            left = min(p[0] for p in points) - epsilon
            right = max(p[0] for p in points) + epsilon
            solids.append((left, right, i, BVHTree.FromPolygons(points, faces, epsilon=epsilon)))
        contacts = [set() for _ in solids]
        active = []
        for left, right, i, tree in sorted(solids):
            active = [item for item in active if item[0] >= left]
            for _, j, other in active:
                if tree.overlap(other):
                    contacts[i].add(j)
                    contacts[j].add(i)
            active.append((right, i, tree))
        attached = {0}
        pending = [0]
        while pending:
            neighbours = contacts[pending.pop()] - attached
            attached.update(neighbours)
            pending.extend(neighbours)
        if len(attached) < len(parts):
            missing = min(set(range(len(parts))) - attached)
            mat, points, *_ = parts[missing]
            raise RuntimeError(f"Detached {mat} on {name} near {points[0]}")


def main():
    path = begin("suit")
    hull_materials()
    suit_materials()
    harness()
    for side, name in [(-1, "Left"), (1, "Right")]:
        leg(side, name)
        boot(side, name)
        sleeve(side, name)
        glove(side, name)
    walking_helmet()
    verify_attachments()
    export(path, segments=2)


if __name__ == "__main__":
    main()
