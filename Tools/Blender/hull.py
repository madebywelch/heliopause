"""Generate the Heliopause hull FBX with Blender 5.3 in background mode.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/hull.py -- Assets/Heliopause/Models/Hull.fbx

Add --check-clearance before the FBX path to test an existing export without changing it.

Blender coordinates are X starboard, Y forward, Z up. Keep material and mesh
names aligned with Shipyard, which orients the model under the Unity root.
"""

import itertools
import random
import sys
from math import cos, pi, sin, tau
from pathlib import Path

from mathutils import Vector as V

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True
from vessel_geometry import (
    X,
    Y,
    Z,
    add,
    begin,
    block,
    box,
    cyl,
    export,
    groups,
    hull_materials,
    loft,
    plate,
    rail,
    rim,
    rr,
    screw,
    select,
    stencil,
    strut,
)

rng = random.Random(617)


def cabin_shell():
    # Pressure vessel interior, with the observation port, cockpit and sliding door left open.
    block("Trim", -1.69, 1.69, -4.54, 3.92, -0.11, 0)
    block("Trim", -1.69, 1.69, -4.54, 3.92, 2.35, 2.46)
    block("Trim", -1.72, -1.65, -4.54, 3.92, 0, 2.35)
    block("Trim", -1.68, 1.68, -4.58, -4.50, 0, 2.35)
    for a, b, lo, hi in [
        (-4.54, -3.88, 0, 2.35),
        (-3.88, -2.76, 2.06, 2.35),
        (-2.76, -2, 0, 2.35),
        (-2, 0.35, 0, 0.86),
        (-2, 0.35, 1.99, 2.35),
        (0.35, 3.92, 0, 2.35),
    ]:
        block("Trim", 1.65, 1.71, a, b, lo, hi, 0.002)

    def viewport(name, base, w, h, r, far, basis):
        rim(
            "Trim",
            base,
            w,
            h,
            r,
            [
                (0.02, 0.125),
                (-0.07, 0.125),
                (-0.094, 0.111),
                (-0.10, 0.102),
                (-0.10, 0.037),
                (-0.092, 0.024),
                (-0.048, 0.00),
                (0.022, -0.01),
                (0.06, -0.01),
                (0.06, 0.12),
            ],
            basis,
        )
        rim(
            "Black",
            base,
            w,
            h,
            r,
            [
                (-0.046, 0.016),
                (-0.052, -0.008),
                (-0.046, -0.023),
                (0.027, -0.032),
                (far - 0.018, -0.032),
                (far + 0.042, -0.011),
                (far + 0.045, 0.034),
                (far + 0.028, 0.07),
                (far - 0.016, 0.07),
                (0.01, 0.03),
            ],
            basis,
        )
        rim(
            "Dark",
            base,
            w,
            h,
            r,
            [
                (0.005, -0.02),
                (0.005, -0.034),
                (0.015, -0.041),
                (0.049, -0.041),
                (0.057, -0.034),
                (0.057, -0.012),
            ],
            basis,
        )
        rim(
            "Alloy",
            base,
            w,
            h,
            r,
            [(far, 0.046), (far + 0.06, 0.056), (far + 0.059, 0.072), (far + 0.023, 0.09), (far, 0.088)],
            basis,
        )
        for x in [-1, 1]:
            for y in [-0.34, 0, 0.34]:
                screw(
                    V(base) + basis[0] * x * (w / 2 + 0.072) + basis[1] * h * y - basis[2] * 0.10,
                    -basis[2],
                    0.013,
                )
            for y in [-1, 1]:
                screw(
                    V(base) + basis[0] * x * w * 0.355 + basis[1] * y * (h / 2 + 0.072) - basis[2] * 0.10,
                    -basis[2],
                    0.012,
                )
        select(name)
        if name == "WindowSide":
            plate("Glass", base, w, h, r, far - 0.051, far - 0.041, basis, 0)
        select("Hull")

    viewport("WindowSide", (1.65, -0.825, 1.425), 2.35, 1.13, 0.16, 0.34, (Y, Z, X))
    windscreen_reveal()
    plate("Alloy", (0, -0.825, 0.796), 0.46, 0.105, 0.018, 1.531, 1.559)
    plate("Black", (0, -0.825, 0.796), 0.269, 0.072, 0.016, 1.519, 1.534)
    plate("Orange", (0, -0.825, 0.796), 0.244, 0.063, 0.015, 1.486, 1.521, bev=0.006)
    for y in [-1.019, -0.631]:
        screw((1.53, y, 0.796), -X, 0.014)


def windscreen_reveal():
    # A tapered aperture keeps the rim clear of the piloting instruments. The
    # long spans use the same curve as the weather seal rather than flat chords.
    def contour(w, h, r):
        corners = rr(w, h, r, 10)
        points = []
        for i, a in enumerate(corners):
            b = corners[(i + 1) % len(corners)]
            steps = 24 if i in (10, 32) else 1
            for k in range(steps):
                points.append((a[0] + (b[0] - a[0]) * k / steps, a[1] + (b[1] - a[1]) * k / steps))
        return points

    def position(x, z, d):
        lateral = (x / 1.5) ** 2
        x = x * (1 - 0.039 * z)
        return V(
            (
                x,
                3.924 + d - 0.253 * lateral - 0.092 * z,
                1.695 - 0.095 * lateral + z * (1.116 - 0.114 * lateral),
            )
        )

    def loop(d, margin):
        return [position(x, z, d) for x, z in contour(2.90 + 2 * margin, 1.024 + 2 * margin, 0.304 + margin)]

    def shell(z):
        return [V((x, 3.91 + z - 0.15 * (x / 1.67) ** 2, 1.166 + h)) for x, h in contour(3.35, 2.401, 0.021)]

    loft("Trim", [loop(0.028, 0.089), shell(0.026), shell(0.088), loop(0.102, 0.087)], False)
    for mat, profile in [
        (
            "Trim",
            [
                (0.051, 0.118),
                (-0.060, 0.118),
                (-0.091, 0.102),
                (-0.107, 0.080),
                (-0.107, 0.028),
                (-0.091, 0.012),
                (-0.032, -0.003),
                (0.062, -0.003),
            ],
        ),
        ("Alloy", [(-0.104, 0.029), (-0.112, 0.026), (-0.103, 0.016), (-0.085, 0.021)]),
        (
            "Black",
            [
                (-0.071, 0.014),
                (-0.057, -0.022),
                (0.162, -0.031),
                (0.251, -0.021),
                (0.298, 0.013),
                (0.303, 0.04),
                (0.088, 0.041),
            ],
        ),
        ("Dark", [(0.051, -0.027), (0.067, -0.045), (0.104, -0.045), (0.123, -0.025)]),
        (
            "Iron",
            [
                (0.219, -0.02),
                (0.245, -0.036),
                (0.296, -0.013),
                (0.312, 0.023),
                (0.306, 0.045),
                (0.249, 0.047),
            ],
        ),
    ]:
        loft(mat, [loop(d, m) for d, m in profile], False)

    for side in (-1, 1):
        for z in [-0.166, 0.166]:
            screw(position(1.516 * side, z, -0.107), -Y, 0.012)
        for x in [0.354, 1.071]:
            for z in (-0.582, 0.582):
                screw(position(x * side, z, -0.107), -Y, 0.012)


# Rounded skin. Cross sections are in XZ, sampled and inset into the exposed expansion joints.
body = [(1.99, 0.10), (1.99, 0.60), (1.99, 2.19)]
body += [(1.35 + 0.64 * cos(i * pi / 16), 2.19 + 0.51 * sin(i * pi / 16)) for i in range(1, 9)]
body += [(0, 2.70), (-1.35, 2.70)]
body += [(-1.35 - 0.64 * sin(i * pi / 16), 2.19 + 0.51 * cos(i * pi / 16)) for i in range(1, 9)]
body += [(-1.99, 0.60), (-1.99, 0.10)]
body += [(-1.33 - 0.66 * cos(i * pi / 16), 0.10 - 0.57 * sin(i * pi / 16)) for i in range(1, 9)]
body += [(0, -0.47), (1.33, -0.47)]
body += [(1.33 + 0.66 * sin(i * pi / 16), 0.10 - 0.57 * cos(i * pi / 16)) for i in range(1, 8)]


def seg(mat, curve, stations, depth=0.052):
    def pt(x, z, y, w, h, c):
        return (x * w, y, c + (z - 1.1) * h)

    def ring(y, w, h, c):
        return [pt(x, z, y, w, h, c) for x, z in curve] + [
            pt(x, z, y, w - depth / 2, h - depth / 1.5, c) for x, z in reversed(curve)
        ]

    loft(mat, [ring(*s) for s in stations], bevel=0.003)


def shell(a, b, sc1=(1, 1, 1.1), sc2=(1, 1, 1.1), orange=False, part=False):
    stations = [
        (a, *sc1),
        (a + 0.007, sc1[0] + 0.004, sc1[1] + 0.004, sc1[2]),
        (b - 0.007, sc2[0] + 0.004, sc2[1] + 0.004, sc2[2]),
        (b, *sc2),
    ]
    for i, j, mat in [
        (0, 1, "Dark"),
        (1, 2, "Ivory"),
        (2, 10, "Ivory"),
        (10, 12, "Ivory"),
        (12, 20, "Ivory"),
        (20, 21, "Ivory"),
        (21, 22, "Dark"),
        (22, 30, "Dark"),
        (30, 32, "Dark"),
        (32, 40, "Dark"),
    ]:
        if i == 30 and a in (-5.43, -4.45, -3.88, 0.35, 1.53):
            continue
        if part and i < 2:
            continue
        if (
            not orange
            and mat == "Ivory"
            and ((a in [-5.43, 2.74] and i in [1, 20]) or (a in [-3.88, -0.825, 1.53] and i in [2, 12]))
        ):
            mat = "Bone"
        section = (body + [body[0]])[i : j + 1]
        # At the boarding sill the outer heat shield ends below the door sweep.
        if a == -3.88 and i == 32:
            section = section[:-2] + [(1.966, -0.056)]
        seg("Orange" if orange and mat != "Dark" else mat, section, stations)


def hull_skin():
    shell(-6.32, -5.43, (0.91, 0.92, 1.11), (1, 1, 1.1), True)
    shell(-5.43, -4.45)
    for a, b in zip(
        [-4.45, -3.88, -2.76, -2, -0.825, 0.35, 1.53, 2.74],
        [-3.88, -2.76, -2, -0.825, 0.35, 1.53, 2.74, 3.93],
    ):
        shell(a, b, part=True)
        for lo, hi, mat in [(0.1, 0.60, "Dark"), (0.60, 2.19, "Ivory")]:
            if a == -3.88:
                lo = max(lo, 2.06)
            if -2 <= a < 0.35 and hi > 1:
                block(mat, 1.94, 1.998, a, b, lo, 0.86, 0.006)
                lo = 1.99
            if lo < hi:
                block(
                    "Bone" if a in (-2.76, 2.74) and mat == "Ivory" else mat, 1.94, 1.998, a, b, lo, hi, 0.006
                )
        for z in [0.22, 0.66, 2.124]:
            for y in [a + 0.052, b - 0.052]:
                if a != -3.88:
                    screw((1.998, y, z), X, 0.013)
                screw((-1.998, y, z), -X, 0.013)


# The bow is a single set of shared stations. Glazing, seams and thermal skin all
# follow these points so no windshield pillar can project past the cowl.
# Station, half-beam, ridge, canopy sill, chine, keel, windshield sweep, crown ratio.
sections = [
    (3.904, 1.996, 2.706, 1.22, 0.6, -0.475, 0.0, 0.30),
    (4.117, 1.983, 2.676, 1.142, 0.598, -0.43, 0.028, 0.31),
    (4.377, 1.956, 2.525, 1.076, 0.58, -0.381, 0.108, 0.42),
    (4.65, 1.912, 2.282, 1.058, 0.567, -0.306, 0.198, 0.55),
    (5.04, 1.834, 1.877, 1.025, 0.543, -0.189, 0.282, 0.58),
    (5.458, 1.735, 1.481, 0.987, 0.517, -0.044, 0.35, 0.58),
    (5.814, 1.599, 1.071, 0.941, 0.498, 0.084, 0.391, 0.57),
    (5.972, 1.553, 1.048, 0.919, 0.497, 0.144, 0.379, 0.53),
    (6.33, 1.386, 1.012, 0.883, 0.506, 0.239, 0.344, 0.49),
    (6.672, 1.154, 0.974, 0.821, 0.537, 0.351, 0.28, 0.38),
    (6.924, 0.849, 0.919, 0.760, 0.561, 0.431, 0.171, 0.32),
    (7.078, 0.426, 0.868, 0.711, 0.592, 0.526, 0.0, 0.31),
]


def bow_section(data, s):
    y, w, top, side, chine, bottom, setback, rad = data

    def p(a, z):
        return V((a * w * s, y - setback * a * a, z))

    return [
        p(0, top),
        p(0.491, top - 0.017 * (top - side)),
        p(0.676, top - 0.073 * rad * (top - side)),
        p(0.828, top - 0.264 * rad * (top - side)),
        p(0.937, top - 0.684 * rad * (top - side)),
        p(0.985, top - 1.118 * rad * (top - side)),
        p(1, side),
        p(0.995 + 0.077 * max(0, 1 - abs(y - 5.52) / 1.56), chine),
        p(0.976 + 0.067 * max(0, 1 - abs(y - 5.52) / 1.56), bottom + 0.598 * (chine - bottom)),
        p(0.937, bottom + 0.304 * (chine - bottom)),
        p(0.867, bottom + 0.141 * (chine - bottom)),
        p(0.701, bottom + 0.035 * (chine - bottom)),
        p(0.406, bottom + 0.009 * (chine - bottom)),
        p(0, bottom),
    ]


def patch(mat, rows, mirror=False):
    points = [p for row in rows for p in row]
    m = len(rows[0])
    faces = []
    for i in range(len(rows) - 1):
        for j in range(m - 1):
            k = i * m + j
            face = (k, k + 1, k + 1 + m, k + m)
            faces.append(face[::-1] if mirror else face)
    add(mat, points, faces, 0, False)


def pipe(mat, pts, radius, n=8):
    """Sweep a round seal through the exact perimeter including tangent corners."""
    tangents = [(pts[min(len(pts) - 1, i + 1)] - pts[max(0, i - 1)]).normalized() for i in range(len(pts))]
    u = (X if abs(tangents[0].x) < 0.5 else Z).cross(tangents[0]).normalized()
    loops = []
    for p, t in zip(pts, tangents):
        w = t.cross(u).normalized()
        u = w.cross(t).normalized()
        loops.append([p + radius * (u * cos(k * tau / n) + w * sin(k * tau / n)) for k in range(n)])
    loft(mat, loops, smooth=True)


def lens(base, direction, r):
    for col, a, b, w, r2 in [
        ("Iron", -0.033, 0.025, 1.42, 1.28),
        ("Steel", 0.025, 0.034, 1.21, 1.20),
        ("Black", 0.032, 0.039, 1.11, 1.11),
        ("Light", 0.039, 0.048, 0.85, 0.81),
    ]:
        cyl(col, base + direction * a, base + direction * b, r * w, 16, r * r2, 0.0018)


# A continuous pressure ring bridges the deck curves to the lift body.
def band_station(y, s):
    return [(x * s, y, 1.10 + (z - 1.10) * s) for x, z in body]


def canopy():
    loft(
        "Iron",
        [
            band_station(y, w)
            for y, w in [
                (3.854, 1.001),
                (3.872, 1.011),
                (3.931, 1.013),
                (3.967, 1.007),
                (3.988, 0.986),
                (3.966, 0.958),
                (3.854, 0.958),
            ]
        ],
        False,
        0.002,
    )
    for side in (-1, 1):
        stations = [bow_section(data, side) for data in sections]
        for i, (a, b) in enumerate(itertools.pairwise(stations)):
            mat = "Glass" if 2 <= i < 6 else ("Bone" if i in (1, 6, 10) else "Ivory")
            if mat == "Glass":
                select("WindowFront")
            patch(mat, [a[:7], b[:7]], side < 0)
            select("Hull")
            patch("Ivory" if i not in (1, 6, 10) else "Bone", [a[6:8], b[6:8]], side < 0)
            patch("Dark", [a[7:], b[7:]], side < 0)
            if i in (1, 7, 8, 9, 10):
                pipe("Alloy", a[:8], 0.008, 7)
            if i > 0:
                pipe("Black", a[7:], 0.0078, 6)
            for j in (8, 10, 12):
                pipe("Black", [a[j], b[j]], 0.009, 6)
        # Close the rounded tip.
        p = stations[-1]
        add("Iron", p, [list(range(14)) if side > 0 else list(reversed(range(14)))])
        # Heat shield and return flanges close the triangular transition on all three sides.
        sill = [stations[k][6] for k in range(2, 7)]
        underside = [point + V((-0.094 * side, 0, -0.031)) for point in sill]
        patch("Black", [sill, underside], side < 0)
        cheek = V((1.521 * side, 4.011, 1.084))
        add(
            "Dark",
            [cheek] + sill,
            [([0, i, i + 1] if side > 0 else [0, i + 1, i]) for i in range(1, len(sill))],
        )
        slot = stations[6][6]
        cyl("Iron", slot + V((-0.036 * side, 0, 0)), slot + V((0.06 * side, 0, 0)), 0.065, 16, bev=0.006)
        # Recessed reveal from the cabin frame to the outermost wraparound corner.
        ledge = [
            V((x * side, 4.02, z)) for x, z in [(0, 1.078), (1.004, 1.078), (1.32, 1.078), (1.546, 1.074)]
        ]
        patch("Dark", [ledge, [stations[6][j] for j in (0, 2, 4, 6)]], side < 0)
        inner = [
            V((x * side, 4.01, z))
            for x, z in [
                (0, 2.258),
                (1.04, 2.222),
                (1.391, 2.156),
                (1.528, 2.108),
                (1.57, 2.046),
                (1.572, 1.846),
                (1.546, 1.074),
            ]
        ]
        patch("Iron", [inner, stations[2][:7]], side > 0)
        patch(
            "Black",
            [[V((1.543 * side, 4.0, 1.075)), V((1.56 * side, 4.0, 2.126))], [stations[2][6], stations[2][5]]],
            side > 0,
        )
        # Exterior pressure seals, instrument rails and inset side structure.
        for idx in [2, 6]:
            edge = stations[idx][:7]
            pipe("Dark", edge, 0.038 if idx == 6 else 0.058, 12)
            pipe("Alloy", [p + V((0, 0.024, 0.022)) for p in edge], 0.024 if idx == 6 else 0.036, 12)
        # A single pair of load-bearing uprights sits outboard of the
        # approach sightline. Keep their extrusion centred on a glazing seam.
        for j, r in ((3, 0.034), (6, 0.052)):
            edge = [st[j] for st in stations[2:7]]
            pipe("Black", edge, r, 12)
            tint = V((0.009 * side, 0.019, 0.017)) if j == 3 else V((0.037 * side, 0.023, 0.019))
            pipe("Alloy", [p + tint for p in edge], r * 0.62, 10)
        for j in (6, 7):
            pipe("Iron", [st[j] for st in stations[6 if j == 6 else 0 :]], 0.019, 9)
        for j in (1, 3):
            pipe("Alloy", [st[j] for st in stations[6:]], 0.009, 7)
        # Recessed landing lamps set into angled cheek shields.
        d = V((side * 0.697, 0.717, 0)).normalized()
        u = V((0.717 * side, -0.697, 0.0)).normalized()
        p = V((1.138 * side, 6.449, 0.714))
        for mat, w, h, r, a, b in [
            ("Bone", 0.70, 0.267, 0.103, -0.151, 0.055),
            ("Iron", 0.627, 0.222, 0.088, 0.041, 0.066),
            ("Black", 0.583, 0.189, 0.075, 0.066, 0.084),
        ]:
            plate(mat, p, w, h, r, a, b, (u, Z, d), 0.008)
        for x in [-0.196, -0.06, 0.108]:
            lens(p + d * 0.079 + u * x, d, 0.044 if x < 0 else 0.061)
        # Flush vents and forward RCS clusters.
        d = V((side * 0.911, 0.412, 0)).normalized()
        u = V((side * 0.410, -0.912, 0)).normalized()
        p = V((side * 1.690, 5.629, 0.703))
        plate("Alloy", p, 0.574, 0.234, 0.058, -0.087, 0.053, (u, Z, d))
        plate("Black", p, 0.542, 0.209, 0.048, 0.052, 0.064, (u, Z, d))
        for x in [-0.172, 0, 0.172]:
            c = p + d * 0.06 + u * x
            cyl("Iron", c, c + d * 0.043, 0.067, 20, 0.073, 0.002)
            cyl("Steel", c + d * 0.043, c + d * 0.054, 0.073, 20, 0.073, 0.002)
            cyl("Black", c + d * 0.054, c + d * 0.058, 0.06, 20)
        for idx in (1, 3, 5, 7, 8):
            screw(stations[idx][6].lerp(stations[idx][7], 0.39), V((side, 0.22, 0)).normalized(), 0.018)
        for idx in [1, 2, 3, 4]:
            for j in [8, 9]:
                pt = (
                    stations[j][idx]
                    .lerp(stations[j][idx + 1], 0.19)
                    .lerp(stations[j + 1][idx].lerp(stations[j + 1][idx + 1], 0.19), 0.46)
                )
                screw(pt + V((side * 0.001, 0.003, 0.007)), V((side * 0.22, 0.31, 1)).normalized(), 0.013)
    for w, h, r, a, b, mat in [
        (0.859, 0.315, 0.119, -0.091, 0.017, "Dark"),
        (0.804, 0.271, 0.109, 0.015, 0.039, "Alloy"),
        (0.751, 0.227, 0.096, 0.039, 0.051, "Black"),
    ]:
        plate(mat, (0, 7.074, 0.693), w, h, r, a, b, (X, Z, Y), 0.006)
    for x, r in [(-0.246, 0.029), (-0.151, 0.047), (0, 0.089), (0.151, 0.047), (0.246, 0.029)]:
        for col, d, m in [("Alloy", 0.056, 1), ("Dark", 0.064, 0.8), ("Black", 0.067, 0.63)]:
            cyl(col, (x, 7.124, 0.693), (x, 7.074 + d, 0.693), r * m, 24, bev=0.001)
    for s in (-1, 1):
        cyl("Light", (0.32 * s, 7.127, 0.692), (0.32 * s, 7.129, 0.692), 0.010, 12)


DRIVE_PIVOT = V((0, -7.50, 1.135))
DRIVE_EXIT = 8.285


def fairing(mat, s, sections, radius=0.012):
    """A chine at each shoulder and a flat gasket land along the crown."""
    loops = []
    for y, a, b, lo, hi in sections:
        profile = [
            (0, 0.26),
            (0.03, 0.10),
            (0.105, 0),
            (0.79, 0),
            (0.94, 0.078),
            (1, 0.24),
            (1, 0.63),
            (0.952, 0.804),
            (0.804, 0.963),
            (0.67, 1),
            (0.167, 1),
            (0.064, 0.90),
            (0, 0.67),
        ]
        loops.append([V((s * (a + u * (b - a)), y, lo + v * (hi - lo))) for u, v in profile])
    loft(mat, loops, bevel=radius)


def gimbal(s, x):
    # Each chamber and bell pivots in its own fork. A stainless hollow
    # trunnion passes through the two relieved socket faces, concentric with X.
    center = DRIVE_PIVOT + X * x * s
    select("VectorDrive")

    def parallel(a):
        return [
            center + 0.474 * V((sin(a), cos(a) * cos(t * tau / 40), cos(a) * sin(t * tau / 40)))
            for t in range(40)
        ]

    loops = [parallel(a * 1.24 / 13) for a in range(-13, 14)]
    for sign, at in [(1, len(loops)), (-1, 0)]:
        loops.insert(
            at,
            [
                center + X * sign * 0.4485 + 0.103 * (Y * cos(t * tau / 40) + Z * sin(t * tau / 40))
                for t in range(40)
            ],
        )
    loft("Iron", loops, False, smooth=True)
    for sign in (-1, 1):
        direction = sign * X
        sleeve("Steel", center + direction * 0.447, center + direction * 0.482, 0.149, 0.103)
        sleeve("Dark", center + direction * 0.469, center + direction * 0.482, 0.169, 0.133)
        for pos, radius in ((0.288, 0.377), (0.321, 0.349)):
            sleeve(
                "Dark",
                center + direction * (pos - 0.008),
                center + direction * (pos + 0.008),
                radius + 0.009,
                radius - 0.009,
            )
        select("Hull")
        cyl("Steel", center + direction * 0.413, center + direction * 0.548, 0.094, 28)
        cyl("Black", center + direction * 0.487, center + direction * 0.532, 0.181, 32, bev=0.003)
        cyl("Alloy", center + direction * 0.504, center + direction * 0.552, 0.237, 36, bev=0.004)
        select("VectorDrive")
    nozzle(V((s * x, 0, DRIVE_PIVOT.z)))
    select("Hull")


def engine_mount(s):
    # Service hatches follow the rake of the nacelle beside the airlock.
    n = V((s * 0.365, 0.931, 0)).normalized()
    u = V((-s * 0.931, 0.365, 0)).normalized()
    panel = V((s * 2.634, -4.511, 1.43))
    basis = (u, Z, n)
    for mat, w, h, r, a, b in [
        ("Alloy", 0.716, 0.823, 0.097, -0.066, 0.018),
        ("Dark", 0.672, 0.789, 0.068, 0.014, 0.031),
        ("Bone", 0.629, 0.726, 0.056, 0.028, 0.038),
        ("Ivory", 0.596, 0.697, 0.046, 0.037, 0.043),
    ]:
        plate(mat, panel, w, h, r, a, b, basis, 0.004)
    for sign in (-1, 1):
        for height in (-0.277, 0.277):
            screw(panel + n * 0.043 + u * sign * 0.249 + Z * height, n, 0.013)
        offset = u * 0.205 * sign
        box("Alloy", panel + offset + n * 0.049 - Z * 0.019, (0.025, 0.079, 0.012), 0.003, basis)
    plate("Iron", panel + Z * 0.113, 0.372, 0.109, 0.021, 0.042, 0.051, basis)
    plate("Black", panel + Z * 0.113, 0.328, 0.068, 0.013, 0.051, 0.056, basis)
    stencil("COOLANT", panel + Z * 0.112 + n * 0.057, u * s, Z, 0.051, "Ivory")
    for k in range(3):
        box("Iron", panel + n * 0.048 - Z * (0.059 + k * 0.042), (0.284, 0.017, 0.011), 0.003, basis)
    for sign in (-1, 1):
        p = panel + u * 0.415 * sign
        strut("Iron", p - Z * 0.59 - n * 0.016, p + Z * 0.416 - n * 0.005, 0.029, 0.041, 0.004)
    plate("Dark", panel - Z * 0.851, 0.567, 0.200, 0.033, -0.182, 0.032, basis)
    for z in [0.801, 0.851, 0.901]:
        box("Orange", panel - Z * z - n * 0.045, (0.471, 0.024, 0.181), 0.003, basis)
    for j in range(2):
        plate("Iron", (0, -5.18, 0.843 + j * 0.969), 0.368, 0.049, 0.018, s * 3.288, s * 3.343)
        for k in [-1, 1]:
            screw((3.344 * s, -5.18 + k * 0.134, 0.843 + j * 0.969), s * X, 0.012)
    # The box spar passes from the pressure vessel to the two stationary
    # cheeks. Only the exhaust necks and their ball joints are articulated.
    core = [
        (-4.362, 1.946, 2.091, 0.394, 1.627),
        (-4.451, 1.946, 2.287, 0.256, 1.825),
        (-4.685, 1.946, 2.927, 0.014, 1.997),
        (-4.943, 1.946, 3.314, -0.041, 2.045),
        (-5.437, 1.927, 3.33, -0.131, 2.132),
        (-5.922, 0.849, 3.540, -0.154, 2.14),
        (-6.303, 0.79, 3.607, -0.042, 2.058),
        (-6.620, 0.83, 3.612, 0.189, 2.028),
        (-6.842, 0.885, 3.615, 0.435, 1.969),
        (-6.941, 0.985, 3.612, 0.692, 1.969),
    ]
    fairing("Iron", s, [(y, a, max(a + 0.012, b - 0.128), lo, hi - 0.222) for y, a, b, lo, hi in core], 0.011)
    # Sloping heat-resistant armour flows back into the individual nozzle forks.
    lower = [(y, a, b - 0.028, lo - 0.025, lo + 0.407 * (hi - lo)) for y, a, b, lo, hi in core]
    fairing("Dark", s, lower)
    outer = [
        (-4.351, 1.961, 2.096, 0.901, 1.887),
        (-4.46, 1.947, 2.424, 0.789, 2.111),
        (-4.75, 1.938, 3.113, 0.680, 2.085),
        (-4.969, 1.926, 3.333, 0.608, 2.094),
        (-5.405, 1.926, 3.346, 0.541, 2.011),
        (-5.601, 1.913, 3.471, 0.562, 2.012),
    ]
    fairing("Ivory", s, outer)
    fairing(
        "Bone",
        s,
        [
            (-5.608, 1.912, 3.476, 0.565, 2.015),
            (-5.973, 1.87, 3.62, 0.592, 2.054),
            (-6.297, 1.844, 3.668, 0.724, 2.229),
        ],
    )
    fairing(
        "Orange",
        s,
        [
            (-6.304, 1.8, 3.677, 0.739, 2.229),
            (-6.597, 1.227, 3.698, 0.837, 2.148),
            (-6.66, 1.211, 3.702, 0.893, 2.133),
        ],
    )
    # Dorsal cooling shroud flows over both bells, entirely outside
    # the swept envelope. The rear edge is stepped for exhaust heat.
    roof = [
        (-4.324, 1.311, 1.982, 2.132, 2.43),
        (-4.593, 1.147, 2.378, 2.121, 2.561),
        (-5.183, 0.984, 2.98, 2.111, 2.58),
        (-5.82, 0.745, 3.345, 1.758, 2.54),
        (-6.61, 0.803, 3.566, 1.678, 2.376),
        (-7.224, 1.070, 3.615, 1.673, 2.223),
        (-7.899, 1.235, 3.561, 1.692, 1.986),
        (-8.024, 1.491, 3.436, 1.724, 1.856),
    ]
    fairing("Dark", s, [(y, a - 0.018, b + 0.017, lo - 0.012, lo + 0.141) for y, a, b, lo, hi in roof])
    # Structural web and machined bearing caps bracket each pair of engines.
    web = [
        (-6.548, 0.431),
        (-7.426, 0.731),
        (-7.668, 0.785),
        (-7.854, 0.999),
        (-7.884, 1.218),
        (-7.856, 1.403),
        (-7.704, 1.732),
        (-7.435, 1.931),
        (-6.627, 2.084),
    ]
    for a, b in [(0.893, 1.322), (2.376, 2.484), (3.538, 3.708)]:
        loft("Iron", [[(x * s, y, z) for y, z in web] for x in (a, b)], bevel=0.024)
    for x in (1.86, 3.0):
        gimbal(s, x)
    for x, width in [(3.715, 0.37), (0.907, 0.31)]:
        axis = X * s * (1 if x > 2 else -1)
        pivot = DRIVE_PIVOT + X * s * x
        for mat, a, b, r in [
            ("Black", -0.053, 0.013, 1),
            ("Alloy", 0.012, 0.026, 0.94),
            ("Ivory", 0.022, 0.039, 0.839),
            ("Iron", 0.035, 0.048, 0.579),
            ("Dark", 0.047, 0.062, 0.453),
            ("Steel", 0.061, 0.072, 0.267),
        ]:
            cyl(mat, pivot + axis * a, pivot + axis * b, r * width, 48, bev=0.005)
        for i in range(12):
            u = tau * i / 12
            screw(pivot + axis * 0.039 + (Z * sin(u) + Y * cos(u)) * width * 0.714, axis, 0.013)
    # Cooling manifolds and pressure relief doors on the protected side.
    axis = X * s
    for y, w, z in [(-5.982, 0.498, 1.502), (-6.472, 0.267, 1.458)]:
        x = 3.673 if y > -6.2 else 3.707
        plate("Iron", (0, y, z), w, 0.597, 0.065, s * (x - 0.145), s * x, bev=0.008)
        plate("Black", (0, y, z), w - 0.04, 0.55, 0.044, s * x, s * (x + 0.008))
        for i in range(8):
            box("Alloy", (s * (x + 0.014), y, z + 0.207 - i * 0.059), (0.026, w - 0.09, 0.024), 0.006)
    for j in range(4):
        a = -6.173 - j * 0.133
        block("Black", s * 3.552, s * 3.64, a - 0.03, a + 0.035, 0.465, 0.817, 0.008)
    plate("Dark", (0, -5.1825, 1.425), 0.411, 0.246, 0.073, s * 3.305, s * 3.376)
    for delta in (-0.0875, 0.0875):
        jet(V((s * 3.395, -5.1825 + delta, 1.425)), s * X, 0.054)


def drive():
    # Closing pressure bulkhead behind the airlock cassette. A narrowing
    # central boat tail leaves a thermal break between the two power units.
    axis = (X, Z, Y)
    rings = [
        (-6.272, 3.656, 2.952, 1.11, 0.629),
        (-6.40, 3.543, 2.870, 1.118, 0.667),
        (-6.613, 3.077, 2.693, 1.175, 0.717),
        (-6.917, 2.340, 2.436, 1.25, 0.634),
        (-7.167, 1.867, 2.064, 1.286, 0.472),
        (-7.336, 1.424, 1.638, 1.34, 0.348),
        (-7.389, 1.326, 1.515, 1.34, 0.321),
    ]
    loft("Dark", [[(x, y, z + h) for x, z in rr(w, d, r)] for y, w, d, h, r in rings], bevel=0.012)
    for mat, w, d, r, a, b in [
        ("Bone", 1.331, 1.519, 0.321, -7.349, -7.412),
        ("Iron", 1.265, 1.452, 0.292, -7.410, -7.435),
        ("Black", 1.179, 1.358, 0.262, -7.434, -7.447),
    ]:
        plate(mat, (0, 0, 1.341), w, d, r, a, b, axis, 0.01)
    for s in (-1, 1):
        engine_mount(s)
        for j in range(12):
            z = 0.883 + j * 0.080
            box("Iron", (s * 0.269, -7.467, z), (0.461, 0.044, 0.047), 0.009)
        lens(V((s * 0.287, -7.448, 1.868)), -Y, 0.051)
        plate("Dark", (0, 3.5325, 1.425), 0.402, 0.205, 0.086, 1.994 * s, 2.037 * s)
        for delta in (-0.0875, 0.0875):
            jet(V((s * 2.065, 3.5325 + delta, 1.425)), X * s, 0.054)
        plate("Iron", (s * 0.594, 5.0625, 0), 0.263, 0.443, 0.089, -0.065, -0.229, (X, Y, Z))
        for y in (4.975, 5.150):
            jet(V((s * 0.594, y, -0.26)), -Z, 0.064)


def jet(p, n, r):
    sleeve("Steel", p - n * 0.041, p, r + 0.014, r)
    cyl("Black", p - n * 0.043, p - n * 0.008, r, 18, bev=0.001)


def nozzle(origin):
    start_hull = len(groups["VectorDrive"])
    start_light = len(groups["Nozzles"])

    def bell(mat, profile):
        loops = []
        for axial, r in profile:
            loops.append(
                [origin + V((r * cos(i * tau / 48), -axial, r * sin(i * tau / 48))) for i in range(48)]
            )
        loft(mat, loops, False, smooth=True)

    cyl("Black", origin - 7.58 * Y, origin - 7.652 * Y, 0.587, 48, 0.581, 0.006)
    bell("Alloy", [(7.637, 0.564), (7.679, 0.561), (7.711, 0.541), (7.711, 0.505), (7.637, 0.499)])
    bell("Dark", [(7.64, 0.514), (7.801, 0.487), (7.876, 0.414), (7.84, 0.314), (7.644, 0.307)])
    bell(
        "Iron",
        [
            (7.647, 0.423),
            (7.706, 0.436),
            (7.827, 0.382),
            (7.942, 0.367),
            (8.208, 0.497),
            (8.224, 0.49),
            (8.224, 0.448),
            (7.947, 0.302),
            (7.86, 0.273),
            (7.637, 0.264),
        ],
    )
    bell(
        "Black",
        [
            (7.852, 0.305),
            (7.915, 0.304),
            (8.210, 0.453),
            (8.217, 0.459),
            (8.217, 0.439),
            (7.922, 0.284),
            (7.852, 0.265),
        ],
    )
    bell("Steel", [(7.866, 0.377), (7.903, 0.385), (7.942, 0.375), (7.942, 0.364), (7.866, 0.357)])
    bell(
        "Alloy",
        [(8.173, 0.492), (8.223, 0.514), (8.250, 0.501), (8.250, 0.461), (8.220, 0.449), (8.173, 0.449)],
    )
    for i in range(20):
        theta = i * tau / 20
        ray = V((cos(theta), 0, sin(theta)))
        strut("Iron", origin - 7.716 * Y + ray * 0.507, origin - 7.796 * Y + ray * 0.486, 0.052, 0.042, 0.007)
        strut("Dark", origin - 7.931 * Y + ray * 0.368, origin - 8.199 * Y + ray * 0.494, 0.024, 0.027, 0.004)
        if i % 2 == 0:
            screw(origin - 7.683 * Y + ray * 0.538, -Y, 0.016)
    # Segmented seal around the hot throat and center pintle.
    bell("Dark", [(7.848, 0.257), (7.881, 0.263), (7.894, 0.255), (7.891, 0.239), (7.851, 0.23)])
    cyl("Black", origin - 7.856 * Y, origin - 7.957 * Y, 0.071, 24, 0.053, 0.003)
    cyl("Alloy", origin - 7.956 * Y, origin - 7.98 * Y, 0.047, 20, 0.031, 0.002)
    select("Nozzles")
    cyl("Light", origin - 7.847 * Y, origin - 7.866 * Y, 0.284, 48, bev=0.001)
    select("VectorDrive")
    old_lip = origin - 8.25 * Y
    new_lip = origin - DRIVE_EXIT * Y
    for name, start in [("VectorDrive", start_hull), ("Nozzles", start_light)]:
        for _, verts, _, _, _ in groups[name][start:]:
            for i, p in enumerate(verts):
                verts[i] = tuple(new_lip + 0.696 * (V(p) - old_lip))


def bent_grip(material, center, span, normal, half_width, depth, radius, tube):
    """A continuous U-shaped tube with round, tangent elbows and an open finger space."""
    pts = []
    for side in (-1, 1):
        post = center + span * side * half_width
        bend = post + normal * (depth - radius) - span * side * radius
        elbow = [
            bend + radius * (cos(i * pi / 24) * span * side + sin(i * pi / 24) * normal) for i in range(13)
        ]
        arm = [post] + elbow
        pts.extend(arm if side < 0 else reversed(arm))
    pipe(material, pts, tube, 18)


def door_skin(mat, width, height, r, a, b, bevel):
    # Both grip wells are holes, including through the inner structural plate.
    from mathutils.geometry import tessellate_polygon

    loops = [[V((u - 3.32, v + 1.03)) for u, v in rr(width, height, r)]]
    for side in (-1, 1):
        loops.append([V((u - 3.32 + side * 0.274, v + 1.04)) for u, v in reversed(rr(0.296, 0.177, 0.073))])
    pattern = tessellate_polygon(loops)
    points = [(x, u, v) for x in (a, b) for loop in loops for u, v in loop]
    count = len(points) // 2
    faces = list(pattern) + [(i + count, k + count, j + count) for i, j, k in pattern]
    start = 0
    for loop in loops:
        for i in range(len(loop)):
            j = start + (i + 1) % len(loop)
            k = start + i
            faces.append((k, j, j + count, k + count))
        start += len(loop)
    add(mat, points, faces, bevel)


def recessed_grip(side, y):
    center = V((1.8175, y, 1.04))
    axis = (Y, Z, X * side)
    plate("Dark", center, 0.290, 0.173, 0.072, -0.001, 0.003, axis, 0.0006)
    rim(
        "Iron",
        center,
        0.296,
        0.177,
        0.073,
        [(0.054, 0.009), (0.057, 0.007), (0.057, -0.002), (0.052, -0.004), (0.045, -0.003), (0.046, 0.009)],
        axis,
    )
    rim(
        "Black",
        center,
        0.296,
        0.177,
        0.073,
        [
            (0.054, -0.003),
            (0.051, -0.007),
            (0.011, -0.015),
            (0.004, -0.022),
            (0.001, -0.021),
            (0.001, 0.001),
            (0.047, 0.001),
        ],
        axis,
    )
    n = side * X
    for direction in (-1, 1):
        pt = center + Y * direction * 0.094
        cyl("Alloy", pt + n * 0.0028, pt + n * 0.010, 0.022, 24, bev=0.001)
        cyl("Steel", pt + n * 0.009, pt + n * 0.017, 0.014, 24, bev=0.001)
    bent_grip("Orange", center + n * 0.012, Y, n, 0.094, 0.035, 0.022, 0.011)
    for direction in (-1, 1):
        pt = center + n * 0.047 + Y * direction * 0.061
        cyl("Dark", pt - Y * 0.003, pt + Y * 0.003, 0.0118, 20, bev=0.0004)


def boarding_rails():
    # Each rail has two flanged end fittings, recessed mounting bolts and
    # continuous bent tube. The fittings stay outside the sliding door cassette.
    for side in (-1, 1):
        y = -3.32 + side * 0.768
        for sign, x in [(-1, 1.65), (1, 1.998)]:
            n = sign * X
            center = V((x, y, 1.21))
            for direction in (-1, 1):
                p = center + Z * direction * 0.268
                plate("Iron", p, 0.086, 0.123, 0.036, -0.005, 0.012, (Y, Z, n), 0.004)
                for dz in (-0.043, 0.043):
                    screw(p + Z * dz + n * 0.012, n, 0.008)
                cyl("Alloy", p + n * 0.008, p + n * 0.037, 0.031, 24, 0.027, 0.002)
                cyl("Dark", p + n * 0.034, p + n * 0.043, 0.025, 24, bev=0.002)
            bent_grip("Orange", center + n * 0.027, Z, n, 0.268, 0.110, 0.063, 0.021)
            for dz in (-0.141, 0.141):
                p = center + n * 0.137 + Z * dz
                cyl("Iron", p - Z * 0.007, p + Z * 0.007, 0.022, 20, bev=0.001)


def hatch():
    # Door surround, seal and sill
    bay = (0, -3.32, 1.03)
    rim(
        "Trim",
        bay,
        1.12,
        2.06,
        0.133,
        [
            (1.68, 0.117),
            (1.615, 0.117),
            (1.59, 0.088),
            (1.59, 0.029),
            (1.663, 0.007),
            (1.717, 0.007),
            (1.717, 0.112),
        ],
    )
    rim(
        "Dark",
        bay,
        1.12,
        2.06,
        0.133,
        [
            (1.916, 0.018),
            (1.916, -0.003),
            (1.965, -0.005),
            (2.012, -0.003),
            (2.045, 0.032),
            (2.041, 0.109),
            (2.016, 0.129),
            (1.955, 0.129),
            (1.955, 0.072),
            (1.931, 0.072),
            (1.931, 0.05),
        ],
    )
    rim(
        "Black",
        bay,
        1.12,
        2.06,
        0.133,
        [(1.926, 0.014), (1.926, 0.001), (1.962, 0.001), (1.981, 0.002), (1.98, 0.016)],
    )
    for y in [-3.958, -2.682]:
        for z in [0.183, 0.539, 0.991, 1.40, 1.886]:
            screw((2.045, y, z), X, 0.017)
            screw((1.59, y, z), -X, 0.015)
    boarding_rails()
    # The inner and outer skins enclose the pressure leaf on all six sides.
    # Both bearing rails run past the jambs. Each has a replaceable wiper.
    block("Dark", 1.709, 1.935, -5.139, -5.090, -0.017, 2.078, 0.008)
    for lo, hi in [(1.693, 1.748), (1.887, 1.937)]:
        block("Iron", lo, hi, -5.103, -3.913, -0.016, 2.067, 0.006)
    for z in (-0.014, 2.074):
        block("Iron", 1.698, 1.939, -5.122, -2.692, z - 0.014, z + 0.014, 0.004)
        # The track never projects into the moving panel's envelope.
        height = 0.001 if z < 0 else 2.059
        block("Dark", 1.774, 1.861, -5.086, -2.705, height - 0.001, height + 0.001, 0.0005)
    # Continuous rounded liner, hard seal retainer and twin nitrile lips.
    for s in (-1, 1):

        def x(mm, s=s):
            return 1.8175 + s * (mm + 14) * 0.001

        def moulding(mat, profile):
            rim(mat, bay, 1.12, 2.06, 0.133, [(x(d), offset * 0.001) for d, offset in profile])

        moulding("Iron", [(113, 26), (111, 2), (98, -3), (72, -3), (59, 3), (56, 46), (96, 67)])
        moulding("Steel", [(89, 4), (88, -4), (83, -5), (80, -4), (79, 2)])
        moulding(
            "Black", [(75, 3), (71, -7), (66, -11), (58, -11), (51, -7), (49, 8), (51, 30), (61, 30), (64, 3)]
        )
        moulding("Dark", [(66, -10), (64, -13), (61, -14), (59, -12), (58, -9)])
    # Solid strike wall at the forward jamb and elastomer crash stop.
    block("Iron", 1.725, 1.91, -2.719, -2.653, -0.011, 2.067, 0.009)
    block("Alloy", 1.759, 1.876, -2.729, -2.706, 0.001, 2.059, 0.005)
    block("Black", 1.77, 1.865, -2.737, -2.722, 0.002, 2.058, 0.004)
    for x0 in (1.781, 1.854):
        block("Dark", x0 - 0.004, x0 + 0.004, -2.738, -2.732, 0.021, 2.039, 0.002)

    select("Hatch")
    # The forward edge becomes the flush cover of the aft slot when open.
    door_skin("Iron", 1.152, 2.052, 0.006, 1.773, 1.862, 0.003)
    block("Dark", 1.758, 1.877, -2.760, -2.742, 0.007, 2.053, 0.003)
    block("Steel", 1.786, 1.849, -2.745, -2.740, 0.013, 2.047, 0.0015)
    for z in (0.188, 0.594, 0.986, 1.474, 1.884):
        cyl("Black", (1.8175, -2.742, z), (1.8175, -2.7395, z), 0.008, 8, bev=0.0005)
    for s in (1, -1):
        mat = "Ivory" if s > 0 else "Trim"
        p = 1.862 if s > 0 else 1.773
        door_skin("Black", 1.12, 2.045, 0.142, p, p + s * 0.002, 0.0006)
        door_skin(mat, 1.073, 1.998, 0.115, p + s * 0.002, p + s * 0.005, 0.001)
        door_skin("Bone" if s > 0 else "Alloy", 0.951, 1.775, 0.102, p + s * 0.005, p + s * 0.006, 0.0003)
        door_skin(mat, 0.909, 1.726, 0.087, p + s * 0.006, p + s * 0.008, 0.0006)
        face = p + s * 0.008
        for l in (1, -1):
            y = -3.32 + l * 0.35
            for z in [0.26, 0.5, 1.52, 1.8]:
                screw((face, y, z), X * s, 0.011)
            recessed_grip(s, -3.32 + l * 0.274)
            for z in (0.345, 1.705):
                block("Alloy", face, face + s * 0.002, y - 0.057, y + 0.057, z - 0.028, z + 0.028, 0.0008)
                screw((face + s * 0.002, y, z), s * X, 0.014)
        plate("Iron", (0, -3.32, 1.44), 0.225, 0.091, 0.014, face, face + s * 0.003, bev=0.001)
        plate("Light", (0, -3.32, 1.44), 0.091, 0.013, 0.004, face + s * 0.003, face + s * 0.004, bev=0.0003)


# The pivot stays attached to the sill. The two ramp stages and handrails
# share its frame and are driven by BoardingSteps in the running ship.
STEP_HINGE = V((2.218, -3.32, -0.064))
STEP_STROKE = 0.989
STEP_POSTS = (0.17, 1.465)


def boarding_steps():
    select("Gear")
    block("Dark", 1.885, 2.151, -3.915, -2.725, -0.112, 0)
    axis = STEP_HINGE
    cyl("Steel", axis - Y * 0.529, axis + Y * 0.529, 0.022, 32)
    for s in (-1, 1):
        y = axis.y + s * 0.312
        plate("Alloy", (axis.x - 0.059, y, axis.z), 0.208, 0.101, 0.044, -0.05, 0.05, (X, Z, Y))
        # The bearing is captured by the jamb. Follow the closed panel's
        # contour, tapering back into the pressure surround at both ends.
        ribs = []
        for z, nose in [(-.182, 2.11), (-.162, 2.23), (-.125, 2.286),
                        (-.067, 2.301), (1.373, 2.301), (1.438, 2.29),
                        (1.493, 2.257), (1.565, 2.122), (1.591, 2.036)]:
            ribs.append([V((x, axis.y+s*d, z)) for x,d in [
                (2.009,.615), (nose-.015,.615), (nose,.624), (nose,.653),
                (nose-.012,.671), (2.021+(nose-2.036)*.59,.689), (2.009,.706)]])
        loft("Bone", ribs, bevel=.004)
        block("Black", 2.092,2.293, axis.y+s*.607,axis.y+s*.616, .028,1.399,.003)
        for z in (.104,.473,1.061,1.354):
            screw((2.301,axis.y+s*.639,z), X,.009)
        u = Y * s
        cyl("Steel", axis+u*.525, axis+u*.701, .022, 24)
        sleeve("Iron", axis+u*.526, axis+u*.633, .048, .023)
        sleeve("Alloy", axis+u*.542, axis+u*.591, .052, .043)
        cyl("Dark", axis+u*.681, axis+u*.71, .047, 40)
        cyl("Steel", axis+u*.71, axis+u*.715, .033, 32)
        screw(axis+u*.715, u, .016)
        block("Black", 2.031, 2.118, y - 0.106, y + 0.106, -0.001, 0.004, 0.002)
        block("Light", 2.056, 2.093, y - 0.092, y + 0.092, 0.004, 0.006, 0.001)

    # Form the outer spar around an open-sided slot, with 4 mm clearance
    # above and below the inner section's raised traction strips.
    select("Boarding ramp")
    block("Alloy", 0.058, 1.328, -0.513, 0.513, 0.006, 0.024)
    block("Iron", 0.058, 1.328, -0.513, 0.513, -0.068, -0.048)
    block("Dark", 0.058, 0.11, -0.513, 0.513, -0.048, 0.006)
    for s in (-1, 1):
        sleeve("Alloy", Y * (0.391*s), Y * (0.518*s), 0.046, 0.025)
        block("Alloy", 0.031, 0.113, s * 0.395, s * 0.51, -0.03, 0.03)
        block("Dark", 0.065, 1.328, s * 0.477, s * 0.514, -0.057, 0.016)
    # The underside closes the bay flush with the bearing cheeks. Return
    # the skin round the spar, keeping the slot clear for the lower board.
    flat = (X,Y,Z)
    panel = (.695,0,0)
    rim("Iron",panel,1.274,1.197,.052,[(-.055,-.009),(-.064,0),(-.076,0)],
        flat,True,bevel=.002)
    rim("Bone",panel,1.262,1.188,.049,[(-.076,0),(-.08,-.002),(-.083,-.009)],
        flat,True,bevel=.001)
    for s in (-1,1):
        for x in (.122,.49,1.06,1.268):
            screw((x,s*.545,-.083),-Z,.009)
    stencil("KEEP   CLEAR", (1.106,0,-.084), Y, X, .06, "Iron")
    stencil("B O A R D I N G    R A M P", (1.043,0,-.084), Y, X, .032, "Iron")
    # High visibility identification stripe continues onto the two fixed
    # cheeks with the ramp latched. It doubles as a stow alignment witness.
    for x0,x1 in ((.687,.755),(.779,.794)):
        block("Orange",x0,x1,-.585,.585,-.0836,-.083,.0002)
        select("Gear")
        for s in (-1,1):
            block("Orange",2.301,2.3016,axis.y+s*.625,axis.y+s*.652,axis.z+x0,axis.z+x1,.0002)
        select("Boarding ramp")

    select("Boarding tongue")
    block("Steel", 0.16, 1.519, -0.472, 0.472, -0.044, -0.014)
    plate("Dark",(1.454,0,0),.196,1.037,.033,-.065,-.013,flat,.005)
    plate("Iron",(1.434,0,0),.175,1.197,.052,-.076,-.054,flat,.005)
    plate("Bone",(1.432,0,0),.166,1.185,.049,-.083,-.075,flat,.003)
    for s in (-1,1):
        for d in (.222,.543):
            screw((1.419,s*d,-.083),-Z,.009)
    # Full-width rubber shoe, relieved at both corners so it cannot dig in.
    plate("Black",(1.535,0,0),.034,1.02,.016,-.083,-.063,flat,.002)
    for i, name in enumerate(("Boarding ramp", "Boarding tongue")):
        select(name)
        h = -0.012 if i else 0.024
        extent = 0.428 if i else 0.467
        start = 0.187 if i else 0.104
        end = 1.516 if i else 1.29
        stride = (end - start) / 6
        for j in range(6):
            x = start + (j+.5)*stride
            plate("Dark",(x,0,0),stride-.006,extent*2,.023,h-.002,h+.002,flat,.001)
            plate("Black",(x-.006,0,0),stride-.031,extent*2-.052,.017,h+.002,h+.006,flat,.001)
            for rib in (-.044,0,.044):
                block("Dark",x+rib-.011,x+rib+.001,-extent+.042,extent-.042,h+.006,h+.008,.0008)
            block("Alloy",x+stride*.5-.018,x+stride*.5-.005,-extent+.026,extent-.026,h+.002,h+.008,.002)
            for s in (-1,1):
                block("Orange",x-stride*.5+.019,x+stride*.5-.019,s*(extent-.019),s*(extent-.006),h+.002,h+.006,.001)

    # Each pivot has a captured pin, a hollow upright and a sliding riser.
    # The grip is telescopic too, so it follows the moving toe of the ramp.
    for s, side in [(-1, "Aft"), (1, "Fore")]:
        for i, end in enumerate(("In", "Out")):
            x = STEP_POSTS[i]
            a = V((x, 0.565*s, 0.084))
            select("Boarding tongue" if i else "Boarding ramp")
            block("Iron", x-0.072, x+0.072, 0.494*s, 0.602*s, -0.048, 0.024, 0.01)
            for direction in (-1,1):
                plate("Alloy", a-0.036*Z, 0.062, 0.136, 0.026, direction*0.039, direction*0.053)
                screw(a + direction*0.053*X, direction*X, 0.014)
            cyl("Steel", a-0.053*X, a+0.053*X, 0.011, 20)
            key = f"Boarding {side} {end}"
            select(key + " post")
            sleeve("Iron", a-0.035*X, a+0.035*X, 0.031, 0.014)
            sleeve("Dark", a+0.023*Z, a+0.416*Z, 0.028, 0.018)
            sleeve("Alloy", a+0.396*Z, a+0.424*Z, 0.031, 0.018)
            select(key + " grip")
            u = X * (-1 if i else 1)
            pts = [a+0.046*Z, a+0.436*Z]
            for j in range(13):
                q = j*pi/24
                pts.append(a + (0.44+0.066*sin(q))*Z + 0.066*(1-cos(q))*u)
            line = a+0.506*Z
            pts.append(line + u*(1.18 if i else 0.09))
            pipe("Steel", pts, 0.016, 16)
            if not i:
                sleeve("Orange", line+0.078*X, line+1.167*X, 0.027, 0.019)
                for d in (0.082, 1.135):
                    sleeve("Iron", line+d*X, line+(d+0.028)*X, 0.03, 0.022)


def sleeve(material, a, b, radius, bore):
    """Turn a hollow bearing or telescoping sleeve around the actual strut axis."""
    axis = (b - a).normalized()
    u = axis.cross(Z if abs(axis.z) < 0.8 else Y).normalized()
    v = axis.cross(u)
    radial = [u * cos(i * tau / 24) + v * sin(i * tau / 24) for i in range(24)]
    loft(
        material,
        [
            [p + n * r for n in radial]
            for p, r in [
                (a, bore),
                (a, radius - 0.006),
                (a + axis * 0.006, radius),
                (b - axis * 0.006, radius),
                (b, radius - 0.006),
                (b, bore),
            ]
        ],
        False,
        smooth=True,
    )


# The pressure pads articulate on ball joints at the ends of the telescoping links.
GEAR_STATIONS = ((-1, -4.5), (1, 1.58))


def gear_points(s, t, c):
    prefix = "Gear" + ("F" if t > 0 else "R") + ("L" if s < 0 else "R")
    a = V((s * 0.689, c - 0.755 * t, -0.236))
    b = V((s * 1.28, c, -0.861))
    h = V((s * 0.689, c + 0.755 * t, -0.236))
    return prefix, a, b, h


def ball_joint(p, r):
    loft(
        "Iron",
        [
            [
                p + r * (X * sin(a) + (Y * cos(i * tau / 24) + Z * sin(i * tau / 24)) * cos(a))
                for i in range(24)
            ]
            for a in [j * pi / 16 for j in range(-7, 8)]
        ],
        smooth=True,
    )


def pressure_ball(p):
    # A shallow spherical housing cups the gimballed ankle. The replaceable
    # lower shoe has a small flat land so it can exert pressure on rock.
    def sector(r, h, a):
        return p + X * (cos(a) * r) + Y * (sin(a) * r) + Z * h

    def rings(mat, profile):
        loft(mat, [[sector(r, h, i * tau / 48) for i in range(48)] for r, h in profile], False, smooth=True)

    rings(
        "Iron",
        [
            (0.076, -0.058),
            (0.102, -0.054),
            (0.194, -0.070),
            (0.220, -0.088),
            (0.216, -0.112),
            (0.064, -0.112),
        ],
    )
    rings("Alloy", [(0.087, -0.069), (0.109, -0.051), (0.151, -0.057), (0.162, -0.069), (0.155, -0.086)])
    rings(
        "Dark",
        [
            (0.098, -0.088),
            (0.192, -0.072),
            (0.229, -0.077),
            (0.250, -0.098),
            (0.245, -0.122),
            (0.228, -0.158),
            (0.205, -0.185),
            (0.170, -0.212),
            (0.144, -0.219),
            (0.091, -0.219),
        ],
    )
    rings("Steel", [(0.240, -0.110), (0.248, -0.110), (0.242, -0.131), (0.228, -0.150), (0.226, -0.148)])
    rings("Orange", [(0.233, -0.076), (0.246, -0.087), (0.251, -0.096), (0.250, -0.102), (0.231, -0.098)])
    cyl("Iron", p - Z * 0.209, p - Z * 0.226, 0.150, 40, 0.138, 0.004)
    cyl("Dark", p - Z * 0.218, p - Z * 0.235, 0.060, 32, bev=0.002)
    for j in range(12):
        a = j * tau / 12
        # Curved steel heel plates and relieved rubber tread blocks.
        for mat, profile in [
            (
                "Alloy" if j % 3 else "Iron",
                [
                    (0.235, -0.149),
                    (0.224, -0.169),
                    (0.205, -0.190),
                    (0.180, -0.208),
                    (0.150, -0.220),
                    (0.147, -0.212),
                    (0.222, -0.146),
                ],
            ),
            ("Dark", [(0.139, -0.222), (0.144, -0.230), (0.137, -0.235), (0.071, -0.235), (0.071, -0.222)]),
        ]:
            loft(mat, [[sector(r, h, a + i * 0.073) for r, h in profile] for i in range(-3, 4)], bevel=0.001)
        screw(sector(0.19, -0.070, a), Z, 0.009)
    for sign in (-1, 1):
        for mat, r, a, b in [
            ("Dark", 0.086, 0.091, 0.139),
            ("Alloy", 0.074, 0.132, 0.156),
            ("Iron", 0.062, 0.155, 0.170),
            ("Black", 0.05, 0.167, 0.177),
            ("Steel", 0.027, 0.176, 0.182),
        ]:
            cyl(mat, p + X * sign * a, p + X * sign * b, r, 24, bev=0.002)


def bay_lips(s, y):
    select("Hull")
    # Partially close the rectangular equipment recess around the ball and
    # leave slots for the diagonally folding suspension cylinders.
    for t in (-1, 1):
        for outer, inner, tip in [(0.414, 0.578, 0.527), (1.289, 1.171, 1.206)]:
            points = [
                (outer, 0.004),
                (tip, 0.004),
                (tip, 0.121),
                (inner, 0.327),
                (inner, 0.866),
                (outer, 0.866),
            ]
            loft(
                "Dark", [[(x * s, y + dy * t, z) for x, dy in points] for z in (-0.445, -0.476)], bevel=0.004
            )
            for i in (0.41, 0.76):
                screw((s * (outer + inner) / 2, y + t * i, -0.476), -Z, 0.012)
            for a, b in itertools.pairwise(points[1:-1]):
                pipe("Alloy", [V((s * x, y + t * dy, -0.477)) for x, dy in (a, b)], 0.006)


def gear_bays():
    # The centre keel, shear web, stringers and inner pressure ceiling replace
    # the removed belly panels. The lid is open below until each shoe comes up.
    for lower, upper in [(-5.43, -5.4), (-3.6, -2.76), (0.35, 0.68), (2.48, 2.74)]:
        block("Dark", -1.335, 1.335, lower, upper, -0.475, -0.419, 0.004)
    for _, c in GEAR_STATIONS:
        block("Black", -1.34, 1.34, c - 0.91, c + 0.91, -0.141, -0.109, 0.006)
        block("Dark", -0.397, 0.397, c - 0.91, c + 0.91, -0.476, -0.14, 0.009)
        for s in (-1, 1):
            block("Iron", s * 1.293, s * 1.345, c - 0.90, c + 0.90, -0.476, -0.125, 0.005)
            block("Iron", s * 0.381, s * 0.409, c - 0.89, c + 0.89, -0.478, -0.135, 0.004)
            for dy in (-0.890, 0.890):
                block("Iron", s * 0.38, s * 1.315, c + dy - 0.019, c + dy + 0.019, -0.475, -0.131, 0.004)
                block("Alloy", s * 0.431, s * 1.285, c + dy - 0.017, c + dy + 0.017, -0.482, -0.469, 0.003)
                for x in (0.487, 1.239):
                    screw((s * x, c + dy, -0.482), -Z, 0.011)
            for j in range(5):
                y = c + (j - 2) * 0.242
                block("Iron", s * 0.445, s * 1.274, y - 0.016, y + 0.016, -0.155, -0.131, 0.004)
                screw((s * 1.19, y, -0.155), -Z, 0.012)
            for x in (0.434, 1.275):
                block("Black", s * (x - 0.006), s * (x + 0.006), c - 0.74, c + 0.74, -0.167, -0.137, 0.002)
            for v in (-0.787, 0.787):
                block("Iron", s * 0.424, s * 1.276, c + v - 0.052, c + v + 0.052, -0.153, -0.13, 0.003)
            for y in [c - 0.71, c - 0.33, c + 0.33, c + 0.71]:
                screw((s * 0.325, y, -0.476), -Z, 0.014)


def landing_gear():
    select("Hull")
    gear_bays()
    for s in (-1, 1):
        for t, c in GEAR_STATIONS:
            bay_lips(s, c)
            prefix, a, b, h = gear_points(s, t, c)
            for anchor, barrel, rod in [(a, "Upper", "Piston"), (h, "Brace", "Rod")]:
                axis = (b - anchor).normalized()
                select("Hull")
                # Paired trunnions in the roof of the well. The cheeks are
                # entirely outside the path of the telescoping actuator.
                # Align each trunnion across the actuator's mid-stroke plane.
                shaft = V((1, -0.46 * s * (1 if c > anchor.y else -1), 0)).normalized()
                for hand in (-1, 1):
                    pin = anchor + shaft * hand * 0.126
                    block(
                        "Iron",
                        pin.x - 0.024,
                        pin.x + 0.024,
                        pin.y - 0.044,
                        pin.y + 0.044,
                        -0.233,
                        -0.127,
                        0.009,
                    )
                    cyl("Dark", pin - shaft * 0.028, pin + shaft * 0.028, 0.059, 24, bev=0.004)
                    cyl("Steel", anchor + shaft * hand * 0.080, anchor + shaft * hand * 0.161, 0.022, 20)
                    screw(anchor + shaft * hand * 0.161, shaft * hand, 0.014)
                select(prefix + barrel)
                ball_joint(anchor, 0.074)
                sleeve("Iron", anchor + axis * 0.055, anchor + axis * 0.634, 0.055, 0.040)
                sleeve("Alloy", anchor + axis * 0.083, anchor + axis * 0.587, 0.060, 0.052)
                sleeve("Orange", anchor + axis * 0.494, anchor + axis * 0.526, 0.063, 0.057)
                for pos in (0.117, 0.584):
                    sleeve("Dark", anchor + axis * (pos - 0.024), anchor + axis * (pos + 0.024), 0.067, 0.053)
                select(prefix + rod)
                cyl("Steel", b - axis * 0.687, b - axis * 0.064, 0.033, 24)
                sleeve("Dark", b - axis * 0.129, b - axis * 0.073, 0.043, 0.032)
            select(prefix + "Foot")
            cyl("Dark", b - X * 0.124, b + X * 0.124, 0.107, 24, bev=0.011)
            cyl("Steel", b - X * 0.151, b + X * 0.151, 0.078, 20, bev=0.004)
            cyl("Iron", b - X * 0.174, b + X * 0.174, 0.047, 6)
            pressure_ball(b)
    select("Hull")


def chine(s):
    # A continuous lifting surface descends away from the observation port.
    # Its swept root stays below the canopy sill and clears the boarding rail.
    #    station, root beam, tip, root face, tip face, rib depth, tip depth
    ribs = [
        (-2.423, 1.947, 2.197, 0.472, 0.151, 0.427, 0.186),
        (-2.267, 1.931, 2.876, 0.537, 0.200, 0.497, 0.209),
        (-2.047, 1.891, 3.186, 0.548, 0.195, 0.568, 0.223),
        (-1.583, 1.864, 3.312, 0.578, 0.224, 0.677, 0.257),
        (-0.351, 1.817, 3.266, 0.573, 0.232, 0.770, 0.328),
        (0.396, 1.781, 3.171, 0.691, 0.263, 0.843, 0.371),
        (1.432, 1.768, 3.015, 1.001, 0.364, 1.173, 0.465),
        (2.514, 1.783, 2.795, 1.134, 0.489, 1.215, 0.499),
        (3.516, 1.807, 2.471, 1.107, 0.582, 1.046, 0.421),
        (4.263, 1.774, 2.222, 1.019, 0.659, 0.852, 0.348),
        (4.918, 1.657, 2.037, 0.967, 0.733, 0.473, 0.291),
        (5.396, 1.564, 1.831, 0.864, 0.762, 0.264, 0.227),
        (5.947, 1.416, 1.581, 0.831, 0.747, 0.209, 0.157),
        (6.329, 1.163, 1.312, 0.761, 0.708, 0.147, 0.088),
    ]

    def point(rib, u, level, extra=0):
        y, x, b, h, t, d, k = rib
        width = b - x
        # The upper and lower skins share every longitudinal edge.
        return V((s * (x + u * width), y, h + (t - h) * u - (d + (k - d) * u) * level + extra))

    thermal = [
        (0.0, 0.22),
        (0.57, 0.21),
        (0.887, 0.27),
        (0.982, 0.35),
        (1, 0.48),
        (0.992, 0.72),
        (0.947, 0.91),
        (0.819, 1),
        (0.30, 1),
        (0.098, 0.843),
        (0.0, 0.712),
    ]
    # At the narrow end, a wider fillet collapses the corner on the cap.
    loft("Dark", [[point(r, u, v) for u, v in thermal] for r in ribs], bevel=0.006)
    # The leading ceramic lip has its own saddle and a replaceable lower keel.
    for i, (r0, r1) in enumerate(itertools.pairwise(ribs)):
        gap = 0.004 / (r1[0] - r0[0])

        def inset(r, b, gap=gap):
            return [a + (v - a) * gap for a, v in zip(r, b)]

        panel = (inset(r0, r1), inset(r1, r0))
        for j, (u, v) in enumerate(((0.0, 0.573), (0.584, 0.825), (0.842, 1))):
            mat = "Ivory"
            if (i in (0, 4, 7, 10) and j == 0) or (i in (2, 7) and j == 1):
                mat = "Bone"
            if j == 2:
                mat = "Alloy"
            if (i in (1, 2) and j == 2) or (i == 4 and j <= 1) or (i == 5 and j == 0):
                mat = "Orange"
            if j < 2:
                section = [(u, 0.332), (u, 0.052), (u + 0.015, 0.0), (v - 0.015, 0.0), (v, 0.04), (v, 0.32)]
            else:
                section = [
                    (u, 0.384),
                    (u, 0.09),
                    (0.865, 0.043),
                    (0.934, 0.048),
                    (0.976, 0.133),
                    (1, 0.253),
                    (1, 0.437),
                ]
            loft(mat, [[point(r, a, b) for a, b in section] for r in panel], bevel=0.0028)
        if i <= 8:
            for u in (0.611, 0.808):
                p = point(panel[0], u, 0, 0.006).lerp(point(panel[1], u, 0, 0.006), 0.17)
                normal = (point(panel[0], 1, 0) - point(panel[0], 0, 0)).cross(Y * s).normalized()
                screw(p, normal, 0.012)
        if i in (3, 6):
            for j in range(9):
                f = 0.16 + 0.078 * j
                r = [a + (b - a) * f for a, b in zip(r0, r1)]
                a, b = point(r, 0.604, 0), point(r, 0.806, 0)
                strut("Iron", a, b, 0.043, 0.02, 0.003)
                strut("Black", a.lerp(b, 0.05) + Z * 0.007, b.lerp(a, 0.05) + Z * 0.007, 0.034, 0.011, 0.003)
        # Dark line between tip and upper spars.
        pipe("Black", [point(r, 0.834, 0.09) for r in panel], 0.007)
    # Armoured wingtip skates with separate inspection and position lights.
    p = V((s * 3.30, -1.48, 0.115))
    n = V((s, 0.038, 0)).normalized()
    axis = (V((-0.038, s, 0)).normalized(), Z, n)
    for mat, w, h, r, a, b in [
        ("Dark", 1.044, 0.138, 0.055, -0.147, 0.019),
        ("Steel", 0.773, 0.090, 0.035, 0.018, 0.025),
        ("Black", 0.711, 0.074, 0.027, 0.023, 0.032),
        ("Light", 0.350, 0.022, 0.009, 0.032, 0.036),
    ]:
        plate(mat, p + Y * 0.268, w, h, r, a, b, axis)
    for j in range(4):
        x = 2.283 + j * 0.103
        strut("Iron", (s * x, -2.292, 0.077), (s * (x + 0.106), -2.366, 0.026), 0.047, 0.117, 0.004)
    # Caps above the side tanks tie the upper pressure hull to the strakes.
    fin = [
        (2.743, 2.006),
        (2.71, 1.495),
        (2.585, 0.769),
        (2.491, 0.523),
        (1.725, 0.461),
        (1.627, 0.669),
        (1.601, 1.341),
        (1.709, 1.916),
        (1.883, 2.112),
        (2.482, 2.146),
    ]
    loft("Dark", [[(s * x, y, z) for y, z in fin] for x in (1.988, 2.086)], bevel=0.026)
    for x, mat in [(2.126, "Bone"), (2.151, "Ivory")]:
        outline = [
            (2.31 + (y - 2.31) * (0.96 if mat == "Bone" else 0.926), 1.34 + (z - 1.34) * 0.935)
            for y, z in fin
        ]
        loft(mat, [[(s * p, y, z) for y, z in outline] for p in (x - 0.052, x)], bevel=0.014)
    p = V((2.15 * s, 2.156, 1.648))
    plate("Iron", p, 0.624, 0.372, 0.081, -0.02, 0.028, (Y, Z, s * X), 0.006)
    plate("Black", p, 0.556, 0.325, 0.062, 0.028, 0.036, (Y, Z, s * X), 0.003)
    for j in range(-1, 2):
        c = p + Y * j * 0.16
        cyl("Alloy", c + X * s * 0.033, c + X * s * 0.060, 0.072, 16)
        cyl("Dark", c + X * s * 0.060, c + X * s * 0.069, 0.057, 16)
        cyl("Orange" if j == 0 else "Steel", c + X * s * 0.065, c + X * s * 0.079, 0.037, 8)
    for y in [1.838, 2.527]:
        for z in [1.199, 1.876]:
            screw((s * 2.151, y, z), s * X, 0.017)
    stencil("S E R V I C E", (2.153 * s, 2.153, 1.336), Y * s, Z, 0.059, "Iron")


def crown(s):
    # Compound shoulders sweep aft, separated by a sunken spine which
    # carries the antenna and two banks of replaceable cooler cassettes.
    # Station, inner and outer edges, high and low edge height.
    stations = [
        (4.031, 0.154, 1.342, 2.716, 2.484),
        (3.616, 0.155, 1.712, 2.781, 2.406),
        (2.439, 0.208, 1.857, 2.862, 2.374),
        (0.669, 0.249, 1.982, 3.016, 2.259),
        (-0.866, 0.321, 2.098, 3.067, 2.231),
        (-1.997, 0.59, 2.139, 3.063, 2.221),
        (-3.339, 0.644, 2.166, 2.982, 2.274),
        (-4.301, 0.522, 2.214, 2.923, 2.189),
        (-4.755, 0.416, 2.844, 2.932, 2.196),
        (-5.734, 0.234, 3.481, 2.923, 2.051),
        (-6.516, 0.078, 3.624, 2.726, 2.078),
        (-7.184, 0.192, 3.671, 2.490, 2.062),
        (-8.057, 1.343, 3.491, 2.051, 1.918),
    ]

    def pt(r, u, delta=0):
        y, a, b, h, edge = r
        x = a + (b - a) * u
        height = h + (edge - h) * u**3.20
        if y >= -5.432:
            radial = max(0, min(1, (x - 1.345) / 0.664))
            height = max(height, 2.204 + 0.521 * (1 - radial**2) ** 0.5)
        return V((s * x, y, height + delta))

    def strip(mat, data, u, v, depth, offset):
        us = [u + (v - u) * i / 6 for i in range(7)]
        loops = []
        for r in data:
            path = [pt(r, k, offset) for k in us] + [pt(r, k, offset - depth) for k in reversed(us)]
            loops.append(path)
        loft(mat, loops, bevel=0.005)

    strip("Dark", stations, 0, 1, 0.099, -0.019)
    loft(
        "Iron",
        [
            [pt(r, u, -0.043) for u in (0, 0.38, 0.72, 1)]
            + [
                V(
                    (
                        s * (r[1] + (r[2] - r[1]) * u),
                        r[0],
                        max(2.13, r[4] - 0.179) if r[0] > -5.85 else r[4] - 0.179,
                    )
                )
                for u in (1, 0.72, 0.38, 0)
            ]
            for r in stations[7:]
        ],
        bevel=0.008,
    )
    for i, (a, b) in enumerate(itertools.pairwise(stations)):
        t = 0.005 / (a[0] - b[0])
        a0 = [v + (w - v) * t for v, w in zip(a, b)]
        a1 = [w + (v - w) * t for v, w in zip(a, b)]
        for j, (u, v) in enumerate(((0.005, 0.274), (0.282, 0.764), (0.772, 0.989))):
            mat = "Ivory"
            if j == 0:
                mat = "Bone" if i in (0, 1, 2, 3, 4, 5, 9, 10) else "Alloy"
            if (i == 4 and j in (1, 2)) or (i == 9 and j in (1, 2)):
                mat = "Orange"
            if i == 11:
                mat = "Iron"
            strip(mat, [a0, a1], u, v, 0.049, 0.009)
        if i in (1, 3, 7, 10):
            for n in range(6):
                k = 0.29 + n * 0.086
                st = [v + (w - v) * k for v, w in zip(a, b)]
                strut("Iron", pt(st, 0.048, 0.009), pt(st, 0.226, 0.009), 0.032, 0.028, 0.004)
        if i < 11:
            for u in [0.31, 0.729, 0.823]:
                p = pt(a, u, 0.010).lerp(pt(b, u, 0.010), 0.12)
                axis = (pt(a, u - 0.01) - pt(a, u + 0.01)).cross(pt(b, u) - pt(a, u)) * s
                screw(p, axis.normalized(), 0.012)
    # Segmented return wall at the recessed central thermal channel.
    inner = [(y, 0.016, a + 0.051, min(h - 0.064, 2.652), h - 0.026) for y, a, b, h, d in stations[:-3]]
    fairing("Dark", s, inner, 0.005)


def radiator(s):
    # Swept, canted heat exchangers mounted directly on both power nacelles.
    # Their foil edges follow the flow into the fixed aft fairings.
    sections = [
        (-4.19, 1.645, 2.42, 2.591, 0.225),
        (-4.78, 1.963, 2.36, 2.772, 0.256),
        (-5.524, 2.284, 2.29, 2.991, 0.299),
        (-6.796, 2.743, 1.977, 3.221, 0.251),
        (-7.388, 2.944, 1.919, 3.121, 0.194),
        (-7.539, 2.964, 1.852, 2.373, 0.179),
    ]

    def pt(row, f, w):
        y, x, z, h, d = row
        return V((s * (x + w * d + (h - z) * f * 0.375), y, z + (h - z) * f))

    def blade(mat, data, floor, top, width, bev):
        profile = [
            (-0.86, floor),
            (0.86, floor),
            (1, floor + 0.031),
            (0.51, top - 0.039),
            (0.38, top),
            (-0.158, top),
            (-0.302, top - 0.037),
            (-0.944, floor + 0.034),
        ]
        loft(mat, [[pt(st, u, v * width) for v, u in profile] for st in data], bevel=bev)

    # The leading section has only 5.3 mm of rise at its bottom corner.
    blade("Dark", sections, 0, 1, 1, 0.003)
    blade("Ivory", sections[1:], 0.187, 0.877, 1.242, 0.007)
    blade("Orange", sections[2:-1], 0.801, 1.015, 0.691, 0.007)
    for i in range(10):
        f = 0.07 + 0.086 * i
        r = [v + (w - v) * f for v, w in zip(sections[2], sections[3])]
        strut("Iron", pt(r, 0.309, 1.141), pt(r, 0.75, 0.802), 0.079, 0.072, 0.007)
    lens(pt(sections[-2], 0.879, 0.056), V((0, -1, 0)), 0.036)


def lifting_body():
    for s in (-1, 1):
        chine(s)
        crown(s)
        radiator(s)
    for y in [-1.21, 0.64, 2.431]:
        w = 0.326 if y > 2 else 0.402
        plate("Iron", (0, y, 0), w, 1.383, 0.057, 2.685, 2.749, (X, Y, Z), 0.011)
        for i in range(-6, 7):
            box("Black", (0, y + 0.091 * i, 2.753), (w - 0.097, 0.066, 0.032), 0.009)
            box("Alloy", (0, y + 0.091 * i, 2.774), (w - 0.113, 0.038, 0.016), 0.005)


def equipment():
    # Radar assembly
    box("Iron", (0, -2.886, 2.743), (1.11, 1.49, 0.121), 0.053)
    cyl("Dark", (0, -2.89, 2.756), (0, -2.89, 2.973), 0.386, 32, 0.35)
    # The bolted receiver stays aboard when the mast shears at the flange.
    cyl("Black", (0, -2.89, 2.970), (0, -2.89, 2.976), 0.228, 32)
    for i in range(12):
        screw((0.286 * cos(i * tau / 12), -2.89 + 0.286 * sin(i * tau / 12), 2.973), Z, 0.018)
    select("Dish")
    cyl("Alloy", (0, -2.89, 2.977), (0, -2.89, 3.141), 0.235, 32)
    strut("Iron", (0, -2.89, 3.051), (0, -2.72, 3.427), 0.162, 0.18)
    cyl("Dark", (-0.233, -2.725, 3.427), (0.233, -2.725, 3.427), 0.124, 24)
    o = V((0, -2.73, 3.54))
    n = V((-0.203, 0.45, 0.88)).normalized()
    cyl("Iron", o - n * 0.098, o, 0.254, 48, 0.532)
    cyl("Ivory", o, o + 0.08 * n, 0.537, 48, 0.532)
    cyl("Bone", o + 0.079 * n, o + 0.089 * n, 0.495, 48, 0.487)
    cyl("Dark", o + 0.08 * n, o + 0.221 * n, 0.023)
    cyl("Alloy", o + 0.221 * n, o + 0.243 * n, 0.055)
    select("Hull")
    for s in (1, -1):
        for y in [-5.0]:
            box("Iron", (1.22 * s, y, 2.702), (0.28, 0.73, 0.057), 0.022)
            for i in range(8):
                box("Dark", (1.22 * s, y - 0.278 + i * 0.078, 2.737), (0.23, 0.043, 0.028), 0.012)
        for y, z, w, h in [
            (-2.331, 0.952, 0.324, 0.354),
            (1.073, 1.18, 0.743, 0.464),
            (3.3, 0.91, 0.616, 0.345),
        ]:
            plate("Alloy", (0, y, z), w, h, 0.065, 1.983 * s, 2.013 * s)
            plate("Dark", (0, y, z), w - 0.055, h - 0.055, 0.052, 2.013 * s, 2.026 * s)
            if h > 0.46:
                plate("Ivory", (0, y, z), w - 0.08, h - 0.08, 0.045, 2.023 * s, 2.035 * s)
                for j in [-1, 1]:
                    screw((2.035 * s, y + j * w * 0.318, z + h * 0.299), X * s)
                    screw((2.035 * s, y + j * w * 0.318, z - h * 0.299), X * s)
            else:
                for i in range(6):
                    box("Iron", (2.033 * s, y, z - 0.098 + 0.04 * i), (0.039, w - 0.105, 0.019), 0.006)
    # Expansion grooves, bolt caps, thruster cooling and access details.
    for s in (1, -1):
        for y in (-5.43, -4.45, -3.88, -2.76, -2, -0.825, 0.35, 1.53, 2.74):
            for lo, hi in [(0.101, 0.60), (0.6, 2.19)]:
                if s > 0 and y in (-3.88, -2.76):
                    continue
                if s > 0 and y == -0.825 and hi == 2.19:
                    block("Iron", s * 1.985, s * 2.0025, y - 0.011, y + 0.011, 0.6, 0.86, 0)
                    lo = 1.99
                block("Iron", s * 1.985, s * 2.0025, y - 0.011, y + 0.011, lo, hi, 0)
            for i in (0, 1):
                if s > 0 and i and y in (-3.88, -2.76):
                    continue
                pts = body[2:11] if not i else list(body[32:]) + [body[0]]
                for (x, z), (x2, z2) in itertools.pairwise(pts):
                    strut("Iron", (x * s, y, z), (x2 * s, y, z2), 0.022, 0.022, 0)
            for h in (-0.47, 2.70):
                if h < 0 and y in (-4.45, -3.88, 1.53):
                    continue
                block("Iron", 0, 1.35 * s, y - 0.009, y + 0.009, h - 0.011, h + 0.011, 0)
        for y in [-2.35]:
            plate("Iron", (0, y, 0.259), 0.553, 0.308, 0.038, 1.971 * s, 2.002 * s)
            plate("Black", (0, y, 0.259), 0.515, 0.276, 0.034, 1.993 * s, 2.009 * s)
            for i in range(5):
                box("Dark", (2.017 * s, y, 0.164 + 0.047 * i), (0.026, 0.464, 0.022), 0.003)
            block("Alloy", 2 * s, 2.009 * s, y - 0.282, y + 0.282, 0.442, 0.457, 0.002)
        for y in [-1.65, -0.5, 1.906, 3.163]:
            for x, z in [(1.81, 2.559), (1.594, 2.666)]:
                screw((s * x, y, z), V((0.636 * s, 0, 0.77)), 0.014)
        for y, width in [(-4.887, 0.47), (2.877, 0.553), (-2.352, 0.44)]:
            for i in range(2):
                block(
                    "Alloy",
                    1.996 * s,
                    2.002 * s,
                    y - width / 2,
                    y + width / 2,
                    1.86 + i * 0.043,
                    1.873 + i * 0.043,
                    0,
                )
            for i in range(3):
                block(
                    "Iron", 1.996 * s, 2.003 * s, y - 0.104, y + 0.104, 1.792 - i * 0.024, 1.80 - i * 0.024, 0
                )
        y = 3.045
        cyl("Dark", (s * 1.151, y, -0.271), (s * 1.151, y, -0.496), 0.433, 32, 0.429)
        cyl("Iron", (s * 1.151, y, -0.473), (s * 1.151, y, -0.602), 0.347, 32, 0.390)
        cyl("Black", (s * 1.151, y, -0.603), (s * 1.151, y, -0.622), 0.345, 32)
        for y in [-4.223, 0.634, 1.222, 1.879, 2.573, 3.702]:
            for h in (1.93, 0.692):
                for i in (0, 1):
                    screw((s * 1.998, y + i * 0.041, h), X * s, 0.008)


def stencils():
    # A few fine flaked edges and offshade paint nicks at metal joints.
    for i in range(463):
        s = rng.choice([1, 1, -1])
        y = rng.choice([-4.45, -2.76, -2.0, 0.35, 1.53, 2.74, 3.92])
        if rng.random() < 0.7:
            y += rng.uniform(-0.048, 0.048)
        else:
            y += rng.uniform(-0.36, 0.36)
        h = rng.uniform(0.618, 2.15)
        if y > 3.91 or (s == 1 and (-3.99 < y < -2.65 or -2.09 < y < 0.43)):
            continue
        x = s * (2.001 + rng.uniform(0, 0.0013))
        l = rng.uniform(0.002, 0.024)
        w = rng.uniform(0.002, 0.01)
        tri = [(x, y, h), (x, y + l, h + 0.5 * w), (x, y + l * 0.63, h + w)]
        add(rng.choice(["Bone", "Bone", "Alloy", "Iron"]), tri, [(0, 1, 2)] if s > 0 else [(0, 2, 1)])
    # Inset industrial stencils as outlines; no projected labels on glass.
    for s in (1, -1):
        stencil("HELIOPAUSE", (2.005 * s, 1.011, 1.836), Y * s, Z, 0.131, "Iron")
        stencil("D E E P    S U R V E Y", (2.005 * s, 1.011, 1.693), Y * s, Z, 0.062, "Alloy")
    stencil("AIRLOCK", (1.589, -3.32, 2.131), -Y, Z, 0.048, "Iron")
    stencil("AIRLOCK", (2.052, -3.32, 2.135), Y, Z, 0.059, "Ivory")
    select("Hatch")

    for s in (-1, 1):
        x = 1.8715 if s > 0 else 1.7635
        stencil("P R E S S U R E    S E A L", (x, -3.32, 1.27), Y * s, Z, 0.036, "Iron")
        stencil("SLIDE   TO   OPEN", (x, -3.32, 0.812), Y * s, Z, 0.034, "Iron")
    select("Hull")


# Fastener tracks and raised cowl plates. Deposits collect near seals, drain slots and recesses.
def chip(s, x, y, z, w, h, mat="Bone", slant=0):
    shape = [
        (-0.46, -0.31),
        (-0.31, -0.48),
        (0.23, -0.5),
        (0.44, -0.28),
        (0.37, 0.02),
        (0.46, 0.14),
        (0.31, 0.38),
        (0.105, 0.45),
        (-0.34, 0.39),
        (-0.5, 0.19),
    ]
    pts = []
    for a, b in shape:
        p = 1 + rng.uniform(-0.26, 0.26)
        pts.append((s * x, y + (a * w + b * slant) * p, z + b * h * p))
    add(mat, pts, [list(range(10)) if s > 0 else list(reversed(range(10)))])


def grime(s, start, end, z, depth, chance=0.35):
    y = start
    while y < end:
        width = rng.uniform(0.023, 0.087)
        h = rng.uniform(0.024, 0.072)
        if rng.random() < chance:
            h += rng.uniform(0.03, depth)
        if s == 1 and -2.095 < y < 0.437 and z > 1.996:
            h = min(h, 0.053)
        if z < 0.678:
            h = min(h, 0.052)
        chip(s, 2.0008 + rng.random() * 0.001, y, z - h * 0.38, width, h, "Bone", 0.008)
        if h > 0.12:
            chip(s, 2.0038 + rng.random() * 0.001, y + 0.005, z - h * 0.26, 0.012, 0.52 * h, "Alloy", 0.004)
        y += width * rng.uniform(0.73, 1.6)


def weathering():
    for s in [1, -1]:
        ranges = [(-5.41, -4.006), (-2.636, 3.895)] if s > 0 else [(-5.41, 3.895)]
        for a, b in ranges:
            block("Dark", 1.993 * s, 2.003 * s, a, b, 2.174, 2.196, 0)
            block("Iron", 1.992 * s, 2.004 * s, a, b, 0.594, 0.613, 0)
            grime(s, a, b, 2.15, 0.33, 0.29)
            grime(s, a, b, 0.641, 0.090, 0.17)
            for y in [
                -5.312,
                -4.665,
                -4.328,
                -3.63,
                -2.434,
                -1.83,
                -1.16,
                -0.625,
                -0.243,
                0.606,
                1.77,
                2.526,
                2.982,
                3.597,
            ]:
                if y < a or y > b:
                    continue
                block("Iron", 1.99 * s, 2.008 * s, y - 0.068, y + 0.068, 2.123, 2.176, 0.004)
                block("Steel", 2.006 * s, 2.013 * s, y - 0.055, y + 0.055, 2.134, 2.16, 0.003)
                for pos in (-0.039, 0.039):
                    screw((s * 2.013, y + pos, 2.147), X * s, 0.007)
                if s > 0 and -2.075 < y < 0.41:
                    continue
                chip(s, 2.0022, y, 2.064, 0.056, 0.129, "Bone", 0.019)
                for i in range(4):
                    w = rng.uniform(0.011, 0.047)
                    chip(
                        s,
                        2.0026 + rng.random() * 0.0008,
                        y + rng.uniform(-0.026, 0.026),
                        2.102 - rng.random() * 0.089,
                        w,
                        w * rng.uniform(1, 3),
                        "Alloy",
                        0.02,
                    )
            # Additional lapped panel on the belly of the vessel.
            for y in [
                -4.21,
                -3.39,
                -2.956,
                -1.748,
                -1.272,
                -0.494,
                -0.034,
                0.361,
                1.341,
                1.872,
                2.786,
                3.838,
            ]:
                if y < a or y > b:
                    continue
                block("Black", 1.986 * s, 2.004 * s, y - 0.012, y + 0.012, 0.113, 0.579, 0)
                block("Alloy", 2.004 * s, 2.012 * s, y - 0.025, y + 0.025, 0.475, 0.529, 0.004)
                for z in [0.16, 0.28, 0.452, 0.521]:
                    chip(
                        s,
                        2.002 + rng.random() * 0.001,
                        y + rng.uniform(-0.06, 0.08),
                        z,
                        0.014,
                        0.143,
                        "Iron",
                        0.024,
                    )
        for y, z in [(1.073, 1.18)]:
            plate("Iron", (0, y, z), 0.219, 0.092, 0.02, 2.032 * s, 2.039 * s)
            plate("Alloy", (0, y, z), 0.191, 0.065, 0.016, 2.039 * s, 2.047 * s)
            block("Black", 2.042 * s, 2.053 * s, y - 0.064, y + 0.064, z - 0.003, z + 0.018, 0.001)
            block("Orange", 2.046 * s, 2.05 * s, y - 0.054, y + 0.054, z - 0.026, z - 0.014, 0.001)
            for i in [-1, 1]:
                for j in [1, 2]:
                    chip(
                        s,
                        2.037 + rng.random() * 0.001,
                        y + 0.157 * i + rng.uniform(-0.06, 0.06),
                        z - 0.092,
                        0.065,
                        0.015,
                        "Bone",
                        0.05,
                    )
            grime(s, y - 0.282, y + 0.282, z - (0.379 if y < 0 else 0.238), 0.17, 0.41)
        for y in [-4.446, 1.531, 2.74, 3.894]:
            for j in range(13):
                width = rng.uniform(0.014, 0.043)
                z = rng.uniform(0.699, 2.077)
                chip(
                    s,
                    2.001 + rng.random() * 0.001,
                    y + rng.uniform(-0.046, 0.041),
                    z,
                    width,
                    width * rng.uniform(0.9, 4.5),
                    "Bone",
                    0.014,
                )
                chip(
                    s,
                    2.004 + rng.random() * 0.001,
                    y + rng.uniform(-0.009, 0.012),
                    z,
                    0.012,
                    0.034,
                    "Alloy",
                    0.017,
                )

        # The aft paint band wraps a tapered section. Carry the slope through its wear marks.
        def taper(y):
            return 2.001 + (y + 5.43) * 0.201

        for z in [0.652, 1.516, 2.044]:
            strut("Iron", (s * taper(-6.307), -6.307, z), (s * taper(-5.436), -5.436, z), 0.014, 0.014, 0)
        for y in [-6.283, -6.142, -5.71, -5.492]:
            for z in [0.739, 1.457, 1.582, 1.993]:
                screw((s * taper(y), y, z), V((s, -0.196, 0)), 0.018)
        for i in range(38):
            y = rng.uniform(-6.295, -5.49)
            z = rng.choice([0.677, 1.53, 2.035]) + rng.uniform(-0.044, 0.043)
            l = rng.uniform(0.008, 0.053)
            tri = [
                (s * (taper(y + t) + 0.0013), y + t, z + w) for t, w in [(0, 0), (l, 0), (0.13 * l, l * 0.78)]
            ]
            add(rng.choice(["Alloy", "Bone", "Iron"]), tri, [(0, 1, 2)] if s > 0 else [(0, 2, 1)])
        for y in (-4.217, -2.331):
            for z in (1.269, 1.38, 1.491):
                block("Bone", 1.996 * s, 2.022 * s, y - 0.068, y + 0.068, z - 0.047, z + 0.047, 0.009)
                block("Alloy", s * 2.022, s * 2.026, y - 0.034, y + 0.034, z - 0.024, z + 0.024, 0.001)
            block("Iron", 1.979 * s, 2.006 * s, y - 0.040, y + 0.04, 1.041, 1.59, 0.003)
        # Contrasting bands around the aft utility fairing and lower flight sensors.
        for y in [-5.377, 3.846]:
            for j in range(3):
                block(
                    "Orange",
                    1.998 * s,
                    2.005 * s,
                    y - 0.034,
                    y + 0.034,
                    1.174 + j * 0.124,
                    1.237 + j * 0.124,
                    0,
                )
        for z in (1.647, 1.78):
            for j in range(3):
                chip(s, 2.006 + rng.random() * 0.001, -4.242 + j * 0.042, z, 0.033, 0.09, "Alloy", 0.018)

    grime(1, -1.985, 0.286, 0.765, 0.067, 0.33)
    for y in [-1.785, -1.37, -0.984, -0.574, -0.162, 0.155]:
        for z in [0.752, 2.097]:
            block("Alloy", 1.996, 2.018, y - 0.047, y + 0.047, z - 0.021, z + 0.021, 0.003)
            screw((2.018, y, z), X, 0.011)
    select("Hatch")

    for i in range(45):
        y = rng.uniform(-3.698, -2.944)
        z = rng.choice([0.22, 0.244, 0.299, 1.852]) + rng.uniform(-0.019, 0.019)
        chip(
            1,
            1.871 + rng.random() * 0.0009,
            y,
            z,
            rng.uniform(0.009, 0.057),
            rng.uniform(0.008, 0.026),
            "Bone",
            0.003,
        )
    for y in (-3.657, -2.983):
        for j in range(12):
            chip(
                1,
                1.871 + rng.random() * 0.001,
                y + rng.uniform(-0.04, 0.04),
                rng.uniform(0.44, 0.862),
                0.031,
                0.061,
                "Bone",
                0.008,
            )
    for y in [-3.716, -2.924]:
        for z in (0.624, 1.386):
            block("Alloy", 1.869, 1.873, y - 0.018, y + 0.018, z - 0.084, z + 0.084, 0.003)
            for i in (-1, 1):
                screw((1.873, y, z + i * 0.061), X, 0.008)
    select("Hull")


def check_clearance(path):
    """Reimport the finished FBX and test the same displacements as the flight scripts."""
    import bpy
    from math import asin, atan2, hypot, radians
    from mathutils import Quaternion
    from mathutils.bvhtree import BVHTree

    bpy.ops.import_scene.fbx(filepath=str(path))

    def geometry(name):
        mesh = bpy.data.objects[name].data
        return [v.co.copy() for v in mesh.vertices], [tuple(t.vertices) for t in mesh.loop_triangles]

    vertices, faces = geometry("Hull")
    stairs, steps = geometry("Gear")
    faces.extend(tuple(i + len(vertices) for i in face) for face in steps)
    static = BVHTree.FromPolygons(vertices + stairs, faces, all_triangles=True)

    def clear(name, pose, points, triangles):
        moving = BVHTree.FromPolygons(points, triangles, all_triangles=True)
        hits = static.overlap(moving)
        if hits:
            contact = points[triangles[hits[0][1]][0]]
            raise RuntimeError(f"{name} intersects the hull or stairs at {pose} near {contact}")
        return moving

    door, triangles = geometry("Hatch")
    for i in range(301):
        travel = 1.146 * i / 300
        clear("Hatch", f"{travel:.4f} m aft", [v - travel * Y for v in door], triangles)
    print("Hatch clear in 301 poses over 1.146 m aft")

    # Match BoardingSteps.Pose. The hinges and hollow telescopic sections
    # must clear one another, the pressure door and the hull over the stroke.
    ramp = {name: geometry(name) for name in bpy.data.objects.keys() if name.startswith("Boarding ")}
    if len(ramp) != 10:
        raise RuntimeError("Incomplete boarding ramp")
    closed = BVHTree.FromPolygons(door,triangles,all_triangles=True)

    def ease(value):
        t = max(0, min(1, value))
        return t*t*(3-2*t)

    length = 1.552 + STEP_STROKE
    sole = .083
    home = asin((1.096+STEP_HINGE.z)/hypot(length, sole)) - atan2(sole, length)
    poses = [(i, home, STEP_STROKE) for i in range(101)]
    poses += [(i, radians(angle), stroke) for angle in (-14,6,39)
              for stroke in (0,.5*STEP_STROKE,STEP_STROKE) for i in range(10,101,10)]
    for i, pitch, stroke in poses:
        travel = i / 100
        hinge = Quaternion(Y, (pi/2 + pitch)*ease(travel/.84) - pi/2)
        level = STEP_HINGE.z - (1.552+stroke)*sin(pitch) - sole*cos(pitch)
        reach = stroke*ease((travel-.27)/.61)*X
        fold = (1-ease((travel-.48)/.27))*pi/2
        rise = .314*ease((travel-.75)/.25)*Z
        trees = {}
        for name, (vs, fs) in ramp.items():
            offset = V()
            turn = Quaternion()
            if name == "Boarding tongue":
                offset = reach
            elif name != "Boarding ramp":
                _, side, end, part = name.split()
                sign, index = (-1 if side == "Aft" else 1), int(end == "Out")
                pivot = V((STEP_POSTS[index], 0.565*sign, 0.084))
                turn = Quaternion(X, fold*sign)
                offset = reach*index + pivot - turn@pivot
                if part == "grip":
                    offset += turn@rise
            pts = [STEP_HINGE + hinge@(offset + turn@v) for v in vs]
            lowest = min(v.z for v in pts)
            if pitch>=0 and lowest < level - .001:
                raise RuntimeError(f"{name} cuts into the ground at {i}%")
            if pitch>=0 and i == 100 and name == "Boarding tongue" and lowest > level + .005:
                raise RuntimeError("Ramp toe misses the ground")
            current = clear(name, f"{i}% deployment", pts, fs)
            for other, tree in {"closed hatch": closed, **trees}.items():
                contacts = tree.overlap(current)
                if contacts:
                    v = pts[fs[contacts[0][1]][0]]
                    raise RuntimeError(f"{name} fouls {other} at {i}% near {v}")
            trees[name] = current
    print(f"Boarding ramp, toe and handrails clear in {len(poses)} poses at four inclines and three lengths")

    for name in ("VectorDrive", "Nozzles"):
        vs, fs = geometry(name)
        for degree in range(91):
            rotation = Quaternion(X, degree * pi / 180)
            pts = [DRIVE_PIVOT + rotation @ (v - DRIVE_PIVOT) for v in vs]
            clear(name, f"{degree} degrees", pts, fs)
        print(f"{name} clear over 90 degrees of thrust vectoring")

    for s in (-1, 1):
        for t, c in GEAR_STATIONS:
            prefix, mount, ankle, hinge = gear_points(s, t, c)
            pieces = [
                (part, pivot, anchor, *geometry(prefix + part))
                for part, pivot, anchor in [
                    ("Upper", mount, mount),
                    ("Piston", ankle, mount),
                    ("Brace", hinge, hinge),
                    ("Rod", ankle, hinge),
                    ("Foot", ankle, None),
                ]
            ]
            poses = [(ankle - Z * cm / 100, f"{cm} cm extension") for cm in range(-18, 25)]
            for i in range(101):
                f = i / 100
                pos = ankle - X * (0.43 * s * f * (2 - f)) + Z * (-0.21 + 0.761 * f)
                poses.append((pos, f"{i}% stowed"))
            for target, label in poses:
                trees = {}
                for part, pivot, anchor, vs, fs in pieces:
                    rotation = (
                        (ankle - anchor).rotation_difference(target - anchor) if anchor else Quaternion()
                    )
                    origin = target if pivot == ankle else pivot
                    pts = [rotation @ (v - pivot) + origin for v in vs]
                    trees[part] = clear(prefix + part, label, pts, fs)
                # Piston ends seat inside the foot. The cylinders must stay
                # clear of both the shoe and the polished rod in their bore.
                for barrel, rod in [("Upper", "Piston"), ("Brace", "Rod")]:
                    for other in (rod, "Foot"):
                        if trees[barrel].overlap(trees[other]):
                            raise RuntimeError(f"{prefix}{barrel} fouls {other} at {label}")
            print(f"{prefix} clear in 43 suspension poses and 101 folding poses")
            vs, fs = geometry(prefix + "Foot")
            # Contact samples in LandingGear.GroundLimit must hit the same
            # replaceable tread as the centre pad, including over the grooves.
            shoe = BVHTree.FromPolygons(vs, fs, all_triangles=True)
            lowest = min(v.z for v in vs)
            for dx, dy in [(0, 0), *itertools.product((-0.095, 0.095), (-0.055, 0.055))]:
                sample = ankle + V((dx, dy, -0.5))
                hit = shoe.ray_cast(sample, Z, 1)[0]
                if hit is None or abs(hit.z - lowest) > 0.0001 or abs(lowest - ankle.z + 0.235) > 0.0001:
                    raise RuntimeError(f"{prefix} tread misses the gear contact sample at {sample}")
            for cm in (-18, -10, -5, 0, 5, 16, 21):
                for tilt in (5, 10):
                    for i in range(12):
                        a = i * tau / 12
                        rotation = Quaternion((cos(a), sin(a), 0), tilt * pi / 180)
                        target = ankle - Z * cm / 100
                        pts = [rotation @ (v - ankle) + target for v in vs]
                        label = f"{cm} cm extension, {tilt} degrees tilt around azimuth {30 * i}"
                        clear(prefix + "Foot", label, pts, fs)
            print(f"{prefix} clear in 168 terrain contact poses")


def main():
    check = "--check-clearance" in sys.argv
    if check:
        sys.argv.remove("--check-clearance")
    path = begin("hull")
    if check:
        check_clearance(path)
        return
    hull_materials()
    select("Hull")
    cabin_shell()
    hull_skin()
    canopy()
    drive()
    hatch()
    boarding_steps()
    landing_gear()
    equipment()
    lifting_body()
    stencils()
    weathering()
    export(path)


if __name__ == "__main__":
    main()
