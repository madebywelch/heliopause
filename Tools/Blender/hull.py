"""Generate the Heliopause hull FBX with Blender 5.3 in background mode.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/hull.py -- Assets/Heliopause/Models/Hull.fbx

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
                1.6 + z + 0.085 - 0.12 * lateral + z * (0.085 - 0.160 * lateral),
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
            [(0.219, -0.02), (0.245, -0.036), (0.296, -0.013), (0.312, 0.023), (0.306, 0.045), (0.249, 0.047)],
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
    shell(-6.87, -6.42, (0.78, 0.82, 1.14), (0.90, 0.92, 1.11), True)
    shell(-6.42, -5.43, (0.90, 0.92, 1.11), (1, 1, 1.1), True)
    shell(-5.43, -4.45)
    for a, b in zip(
        [-4.45, -3.88, -2.76, -2, -0.825, 0.35, 1.53, 2.74], [-3.88, -2.76, -2, -0.825, 0.35, 1.53, 2.74, 3.93]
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


def nose_piece(mat, sections):
    loops = []
    for y, w, base, h, r in sections:
        loops.append([(x, y, z + base + h / 2) for x, z in rr(w, h, r)])
    loft(mat, loops, bevel=0.005)


# The bow is a single set of shared stations. Glazing, seams and thermal skin all
# follow these points so no windshield pillar can project past the cowl.
# Station, half-beam, ridge, canopy sill, chine, keel, windshield sweep, crown ratio.
sections = [
    (3.904, 1.996, 2.706, 1.22, 0.6, -0.475, 0.0, 0.30),
    (4.117, 1.983, 2.676, 1.142, 0.598, -0.43, 0.028, 0.31),
    (4.377, 1.956, 2.525, 1.076, 0.58, -0.381, 0.108, 0.42),
    (4.65, 1.912, 2.314, 1.058, 0.567, -0.306, 0.198, 0.55),
    (5.04, 1.834, 1.967, 1.025, 0.543, -0.189, 0.282, 0.58),
    (5.458, 1.735, 1.599, 0.987, 0.517, -0.044, 0.35, 0.58),
    (5.814, 1.599, 1.295, 0.941, 0.498, 0.084, 0.391, 0.57),
    (5.972, 1.553, 1.268, 0.919, 0.497, 0.144, 0.379, 0.53),
    (6.33, 1.386, 1.174, 0.883, 0.506, 0.239, 0.344, 0.49),
    (6.672, 1.154, 1.058, 0.821, 0.537, 0.351, 0.28, 0.38),
    (6.924, 0.849, 0.946, 0.760, 0.561, 0.431, 0.171, 0.32),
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
        p(0.995, chine),
        p(0.976, bottom + 0.598 * (chine - bottom)),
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
        ledge = [V((x * side, 4.02, z)) for x, z in [(0, 1.078), (1.004, 1.078), (1.32, 1.078), (1.546, 1.074)]]
        patch("Dark", [ledge, [stations[6][j] for j in (0, 2, 4, 6)]], side < 0)
        inner = [
            V((x * side, 4.01, z))
            for x, z in [
                (0, 2.123),
                (1.04, 2.123),
                (1.391, 2.119),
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
            pipe("Dark", edge, 0.058, 12)
            pipe("Alloy", [p + V((0, 0.024, 0.022)) for p in edge], 0.036, 12)
        for j, r in ((1, 0.031), (4, 0.061), (6, 0.052)):
            edge = [st[j] for st in stations[2:7]]
            pipe("Black", edge, r, 12)
            tint = V((0.009 * side, 0.019, 0.017)) if j == 1 else V((0.037 * side, 0.023, 0.019))
            pipe("Bone" if j == 4 else "Alloy", [p + tint for p in edge], r * 0.62, 10)
        for j in (6, 7):
            pipe("Iron", [st[j] for st in stations[6 if j == 6 else 0 :]], 0.019, 9)
        for j in (1, 3):
            pipe("Alloy", [st[j] for st in stations[6:]], 0.009, 7)
        # Recessed landing lamps set into angled cheek shields.
        d = V((side * 0.697, 0.717, 0)).normalized()
        u = V((0.717 * side, -0.697, 0.0)).normalized()
        p = V((1.099 * side, 6.449, 0.714))
        for mat, w, h, r, a, b in [
            ("Bone", 0.70, 0.267, 0.103, -0.151, 0.055),
            ("Iron", 0.627, 0.222, 0.088, 0.041, 0.066),
            ("Black", 0.583, 0.189, 0.075, 0.066, 0.084),
        ]:
            plate(mat, p, w, h, r, a, b, (u, Z, d), 0.008)
        for x in [-0.196, -0.06, 0.108]:
            lens(p + d * 0.079 + u * x, d, 0.044 if x < 0 else 0.061)
        # Flush vents and forward RCS clusters.
        d = V((side * 0.912, 0.410, 0)).normalized()
        u = V((side * 0.410, -0.912, 0)).normalized()
        p = V((side * 1.539, 5.581, 0.703))
        plate("Alloy", p, 0.574, 0.234, 0.058, -0.087, 0.053, (u, Z, d))
        plate("Black", p, 0.542, 0.209, 0.048, 0.052, 0.064, (u, Z, d))
        for x in [-0.172, 0, 0.172]:
            c = p + d * 0.06 + u * x
            cyl("Iron", c, c + d * 0.043, 0.067, 20, 0.073, 0.002)
            cyl("Steel", c + d * 0.043, c + d * 0.054, 0.073, 20, 0.073, 0.002)
            cyl("Black", c + d * 0.054, c + d * 0.058, 0.06, 20)
        # Side docking strip.
        d = V((side * 0.987, 0.158, 0)).normalized()
        u = V((side * 0.158, -0.987, 0)).normalized()
        p = V((side * 1.876, 4.56, 0.79))
        plate("Bone", p, 0.60, 0.344, 0.052, -0.086, 0.04, (u, Z, d))
        plate("Alloy", p, 0.483, 0.213, 0.032, 0.036, 0.051, (u, Z, d))
        plate("Dark", p, 0.463, 0.189, 0.026, 0.051, 0.058, (u, Z, d))
        for j in range(8):
            box("Iron", p + d * 0.062 + u * (-0.176 + 0.051 * j), (0.024, 0.157, 0.018), 0.005, (u, Z, d))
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


def drive():
    # The four isolated thrust bells mount to a common load-bearing aft frame.
    # Keep the throat surfaces in one separate renderer for the engine light.
    nose_piece(
        "Dark",
        [
            (-6.834, 3.105, -0.156, 2.600, 0.505),
            (-6.932, 3.165, -0.191, 2.639, 0.480),
            (-7.282, 3.080, -0.162, 2.590, 0.395),
            (-7.528, 2.998, -0.114, 2.501, 0.370),
        ],
    )
    for y, w, h, r, mat in [
        (6.952, 3.184, 2.662, 0.487, "Iron"),
        (7.08, 3.161, 2.654, 0.465, "Alloy"),
        (7.339, 3.095, 2.613, 0.430, "Iron"),
        (7.441, 3.068, 2.569, 0.402, "Alloy"),
    ]:
        nose_piece(
            mat, [(-y, w, 1.135 - h * 0.5, h, r), (-y - 0.036, w - 0.009, 1.136 - h * 0.5, h - 0.002, r)]
        )
    plate("Iron", (0, 0, 1.135), 2.94, 2.463, 0.363, -7.511, -7.586, (X, Z, Y), 0.012)
    for side in (-1, 1):
        for y, z in [(-7.33, 0.443), (-7.33, 1.822)]:
            strut("Dark", (side * 1.54, y + 0.267, z), (side * 1.486, y - 0.17, z), 0.132, 0.115, 0.022)
            strut("Alloy", (side * 1.604, y + 0.235, z), (side * 1.549, y - 0.148, z), 0.057, 0.069, 0.013)
        for i in range(7):
            z = 0.799 + i * 0.109
            strut("Iron", (side * 1.571, -7.074, z), (side * 1.49, -7.496, z), 0.069, 0.063, 0.009)
        # Recessed center web, access ports and heat shield latches.
        for x, z in [(1.368, 1.135), (0.105, 1.135), (0.071, 2.202), (0.071, 0.068)]:
            p = V((side * x, -7.586, z))
            cyl("Dark", p, p - 0.029 * Y, 0.054, 12)
            screw(p - 0.029 * Y, -Y, 0.026)
        for h in (0.535, 1.735):
            origin = V((0.675 * side, 0, h))
            nozzle(origin)
        for h in [2.387, -0.113]:
            for x in (0.293, 0.594, 0.892):
                box("Alloy", (x * side, -7.509, h), (0.119, 0.162, 0.068), 0.009)


def nozzle(origin):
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
    select("Hull")


def hatch():
    # Door surround, seal, sill and boarding light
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
            (1.775, 0.007),
            (1.775, 0.112),
        ],
    )
    rim(
        "Dark",
        bay,
        1.12,
        2.06,
        0.133,
        [
            (1.713, 0.018),
            (1.713, 0),
            (1.965, 0),
            (2.02, 0.012),
            (2.045, 0.032),
            (2.041, 0.109),
            (2.016, 0.129),
            (1.955, 0.129),
            (1.955, 0.072),
            (1.824, 0.072),
            (1.824, 0.05),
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
    for side in [1, -1]:
        y = -3.32 + side * 0.771
        for z in [0.96, 1.48]:
            cyl("Alloy", (1.65, y, z), (1.514, y, z), 0.032)
        rail("Orange", (1.514, y, 0.936), (1.514, y, 1.504), 0.026)
    block("Dark", 1.91, 2.274, -4.116, -2.524, 2.19, 2.318, 0.043)
    plate("Steel", (2.129, -3.32, 0), 0.40, 0.157, 0.064, 2.171, 2.22, (Y, X, Z))
    plate("Light", (2.129, -3.32, 0), 0.295, 0.119, 0.055, 2.147, 2.175, (Y, X, Z))
    # On opening the door rolls out 590 mm along two parallel ways. The
    # wheels then transfer to the fore-aft track for 1.29 m of travel.
    outer = 2.692
    bearing_z = 2.086
    race_z = bearing_z + 0.038
    for y in [-5.042, -3.624, -3.016]:
        block("Iron", 1.95, 2.769, y - 0.067, y + 0.067, race_z + 0.019, 2.231, 0.012)
        block("Alloy", 2.046, outer + 0.057, y - 0.041, y + 0.041, race_z, race_z + 0.022, 0.004)
        block("Dark", 2.745, 2.795, y - 0.073, y + 0.073, race_z + 0.013, 2.245, 0.007)
        screw((2.795, y, 2.186), X, 0.019)
    block("Dark", 2.621, 2.761, -5.045, -3.022, 2.158, 2.206, 0.012)
    block("Alloy", outer - 0.044, outer + 0.044, -5.044, -3.022, race_z + 0.001, 2.171, 0.007)
    block("Steel", outer + 0.044, outer + 0.050, -4.969, -3.087, 2.132, 2.148, 0.002)
    # The race is rigidly mounted above the boat. Only the yokes and rollers
    # belong to the plug, keeping movement on a single animation transform.
    select("Hatch")
    for y in [-3.624, -3.016]:
        block("Dark", 1.922, 2.128, y - 0.046, y + 0.046, 1.913, 1.993, 0.012)
        block("Iron", 2.081, 2.123, y - 0.038, y + 0.038, 1.941, bearing_z, 0.009)
        cyl("Steel", (2.054, y, bearing_z), (2.154, y, bearing_z), 0.014, 16)
        for x in [2.073, 2.131]:
            cyl("Dark", (x - 0.007, y, bearing_z), (x + 0.007, y, bearing_z), 0.0355, 24, bev=0.002)
        screw((2.154, y, bearing_z), X, 0.010)
        screw((2.128, y, 1.949), X, 0.013)
    plate("Iron", bay, 1.111, 2.052, 0.13, 1.781, 1.914, bev=0.013)
    for s in (1, -1):
        p = 1.914 if s > 0 else 1.781
        mat = "Ivory" if s > 0 else "Trim"
        plate(mat, bay, 1.066, 2.004, 0.115, p, p + s * 0.015, bev=0.005)
        plate("Bone" if s > 0 else "Alloy", bay, 0.946, 1.76, 0.102, p + s * 0.015, p + s * 0.031)
        plate(mat, bay, 0.909, 1.726, 0.087, p + s * 0.031, p + s * 0.048, bev=0.006)
        for l in (1, -1):
            y = -3.32 + l * 0.35
            for z in [0.26, 0.50, 1.52, 1.8]:
                screw((p + s * 0.049, y, z), X * s, 0.011)
            cyl("Dark", (p + s * 0.048, y, 1.04), (p + s * 0.081, y, 1.04), 0.119, 32, bev=0.006)
            cyl("Steel", (p + s * 0.081, y, 1.04), (p + s * 0.10, y, 1.04), 0.09, 12)
            cyl("Dark", (p + s * 0.10, y, 1.04), (p + s * 0.15, y, 1.04), 0.04, 12)
            block("Orange", p + s * 0.132, p + s * 0.185, y + l * 0.043, y - l * 0.184, 1.015, 1.065, 0.012)
            screw((p + s * 0.186, y, 1.04), X * s, 0.015)
            for z in [0.345, 1.705]:
                block("Alloy", p + s * 0.032, p + s * 0.064, y - 0.057, y + 0.057, z - 0.028, z + 0.028, 0.008)
                screw((p + s * 0.064, y, z), X * s, 0.014)
        plate("Iron", (0, -3.32, 1.44), 0.225, 0.091, 0.014, p + s * 0.048, p + s * 0.054)
        plate("Light", (0, -3.32, 1.44), 0.091, 0.013, 0.004, p + s * 0.054, p + s * 0.056)


def boarding_steps():
    select("Gear")
    block("Dark", 1.885, 2.23, -3.915, -2.725, -0.112, 0)
    for i in range(7):
        x = 2.20 + i * 0.3
        z = -1.10 * (i + 1) / 7
        block("Alloy", x, x + 0.30, -3.883, -2.757, z - 0.053, z, 0.009)
        block("Dark", x + 0.012, x + 0.262, -3.875, -2.765, z, z + 0.006, 0.002)
        block("Orange", x + 0.268, x + 0.30, -3.872, -2.768, z, z + 0.005, 0.002)
        for j in range(5):
            block(
                "Iron", x + 0.037 + j * 0.042, x + 0.055 + j * 0.042, -3.82, -2.82, z + 0.006, z + 0.011, 0.002
            )
    for s in (-1, 1):
        y = -3.32 + s * 0.588
        strut("Iron", (2.15, y, -0.05), (4.31, y, -1.193), 0.147, 0.075, 0.015)
        for i in [0, 1]:
            x = 2.805 + i * 1.207
            z = -0.401 - i * 0.633
            rail("Steel", (x, y, z), (x, y, z + 0.802), 0.019)
            cyl("Dark", (x, y, z - 0.045), (x, y, z + 0.114), 0.035, 12)
        rail("Steel", (2.805, y, 0.401), (4.012, y, -0.232), 0.025)
        rail("Orange", (2.87, y, 0.367), (3.42, y, 0.078), 0.027)
        rail("Alloy", (2.805, y, 0.003), (4.012, y, -0.63), 0.012)


def landing_gear():
    # Gimballed outrigger legs
    for s in (-1, 1):
        for t, c in [(-1, -5.95), (1, 4.08)]:
            a = V((s * 1.84, c - 0.94 * t, 0.37))
            b = V((s * 2.26, c, -0.861))
            d = b - a
            prefix = "Gear" + ("F" if t > 0 else "R") + ("L" if s < 0 else "R")
            for p in (a, b):
                select(prefix + ("Foot" if p == b else "Upper"))
                cyl("Dark", p - X * 0.197, p + X * 0.197, 0.181, 24, bev=0.012)
                cyl("Steel", p - X * 0.21, p + X * 0.21, 0.117, 20)
                cyl("Iron", p - X * 0.23, p + X * 0.23, 0.077, 6)
            select(prefix + "Upper")
            strut("Alloy", a + 0.08 * d, a + 0.54 * d, 0.331, 0.309, 0.032)
            strut("Dark", a + 0.13 * d, a + 0.16 * d, 0.351, 0.331, 0.012)
            strut("Dark", a + 0.47 * d, a + 0.548 * d, 0.365, 0.339, 0.016)
            select(prefix + "Piston")
            cyl("Steel", a + d * 0.34, b, 0.104, 24)
            cyl("Iron", a + d * 0.794, b, 0.128, 24)
            select(prefix + "Brace")
            c2 = V((s * 1.46, c - t * 1.57, -0.257))
            cyl("Dark", c2, c2.lerp(b, 0.63), 0.089)
            select(prefix + "Rod")
            cyl("Steel", c2.lerp(b, 0.43), b, 0.058)
            select(prefix + "Foot")
            cyl("Dark", b - 0.235 * Z, b - 0.137 * Z, 0.644, 16, 0.617, 0.013)
            cyl("Iron", b - 0.145 * Z, b - 0.052 * Z, 0.529, 16, 0.478, 0.011)
            for i in range(12):
                n = V((sin(i * tau / 12), cos(i * tau / 12), 0))
                strut("Alloy", b + n * 0.55 - 0.15 * Z, b + n * 0.25 - 0.036 * Z, 0.071, 0.042, 0.007)
                screw(b + n * 0.411 - Z * 0.052, Z, 0.023)
    select("Hull")


def equipment():
    # Radar assembly
    box("Iron", (0, -2.886, 2.743), (1.11, 1.49, 0.121), 0.053)
    cyl("Dark", (0, -2.89, 2.756), (0, -2.89, 2.973), 0.386, 32, 0.35)
    cyl("Alloy", (0, -2.89, 2.973), (0, -2.89, 3.141), 0.235, 32)
    strut("Iron", (0, -2.89, 3.051), (0, -2.72, 3.427), 0.162, 0.18)
    cyl("Dark", (-0.233, -2.725, 3.427), (0.233, -2.725, 3.427), 0.124, 24)
    o = V((0, -2.73, 3.54))
    n = V((-0.203, 0.45, 0.88)).normalized()
    cyl("Iron", o - n * 0.098, o, 0.254, 48, 0.532)
    cyl("Ivory", o, o + 0.08 * n, 0.537, 48, 0.532)
    cyl("Bone", o + 0.079 * n, o + 0.089 * n, 0.495, 48, 0.487)
    cyl("Dark", o + 0.08 * n, o + 0.221 * n, 0.023)
    cyl("Alloy", o + 0.221 * n, o + 0.243 * n, 0.055)
    for s in (1, -1):
        for y in [-5.0, 2.41]:
            box("Iron", (1.22 * s, y, 2.702), (0.28, 0.73, 0.057), 0.022)
            for i in range(8):
                box("Dark", (1.22 * s, y - 0.278 + i * 0.078, 2.737), (0.23, 0.043, 0.028), 0.012)
        for y, z, w, h in [
            (-4.826, 1.37, 0.65, 0.734),
            (-2.385, 0.952, 0.509, 0.354),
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
                block("Iron", 0, 1.35 * s, y - 0.009, y + 0.009, h - 0.011, h + 0.011, 0)
        for y in [-2.35, 0.751, 2.294]:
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
        for y in [-4.72, 3.045]:
            cyl("Dark", (s * 1.151, y, -0.271), (s * 1.151, y, -0.496), 0.433, 32, 0.429)
            cyl("Iron", (s * 1.151, y, -0.473), (s * 1.151, y, -0.602), 0.347, 32, 0.390)
            cyl("Black", (s * 1.151, y, -0.603), (s * 1.151, y, -0.622), 0.345, 32)
        for y in [-4.79, 3.037]:
            plate("Iron", (0, y, 0.342), 0.847, 0.409, 0.123, 1.97 * s, 2.021 * s)
            plate("Black", (0, y, 0.342), 0.806, 0.372, 0.102, 2.009 * s, 2.027 * s)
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
        stencil("H P   /   0 1", (2.005 * s, 1.011, 1.836), Y * s, Z, 0.203, "Iron")
        stencil("D E E P    S U R V E Y", (2.005 * s, 1.011, 1.693), Y * s, Z, 0.062, "Alloy")
    stencil("AIRLOCK", (1.589, -3.32, 2.131), -Y, Z, 0.048, "Iron")
    stencil("01   /   AIRLOCK", (2.052, -3.32, 2.135), Y, Z, 0.059, "Ivory")
    select("Hatch")

    for s in (-1, 1):
        x = 1.968 if s > 0 else 1.727
        stencil("P R E S S U R E    S E A L", (x, -3.32, 1.27), Y * s, Z, 0.036, "Iron")
        stencil("PULL   /   TURN", (x, -3.32, 0.812), Y * s, Z, 0.034, "Iron")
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
            for y in [-4.21, -3.39, -2.956, -1.748, -1.272, -0.494, -0.034, 0.361, 1.341, 1.872, 2.786, 3.838]:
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
        for y, z in [(-4.826, 1.37), (1.073, 1.18)]:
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
        # Dedicated replaceable tiles for docking harness and feed lines.
        y = 2.14
        for w, h, x, mat in [
            (0.901, 1.17, 2.008, "Alloy"),
            (0.864, 1.135, 2.019, "Bone"),
            (0.786, 1.051, 2.029, "Ivory"),
        ]:
            plate(mat, (0, y, 1.382), w, h, 0.058, (x - 0.023) * s, x * s)
        for d in (-0.349, 0.349):
            for z in (0.908, 1.382, 1.852):
                screw((2.029 * s, y + d, z), X * s, 0.016)
            block("Bone", s * 2.029, s * 2.044, y + d - 0.023, y + d + 0.023, 1.022, 1.28, 0.004)
        plate("Iron", (0, y, 1.524), 0.582, 0.348, 0.038, 2.024 * s, 2.039 * s)
        plate("Dark", (0, y, 1.524), 0.537, 0.299, 0.023, 2.039 * s, 2.049 * s)
        for i in [-1, 0, 1]:
            pos = V((s * 2.049, y + 0.166 * i, 1.524))
            cyl("Alloy", pos, pos + X * s * 0.038, 0.072, 12, bev=0.003)
            cyl("Black", pos + X * s * 0.038, pos + X * s * 0.048, 0.055, 16, bev=0.002)
            cyl("Iron" if i else "Orange", pos + X * s * 0.048, pos + X * s * 0.061, 0.034, 8)
        stencil("S E R V I C E", (2.035 * s, 2.14, 1.779), Y * s, Z, 0.064, "Dark")
        for z in [1.129, 1.187, 1.245]:
            block("Alloy", s * 2.029, s * 2.034, 1.916, 2.364, z, z + 0.01, 0)
        for i in range(16):
            chip(
                s,
                2.031 + rng.random() * 0.001,
                rng.uniform(1.812, 2.434),
                rng.uniform(0.892, 1.025),
                0.038,
                0.065,
                "Bone",
                0.012,
            )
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
            strut("Iron", (s * taper(-6.391), -6.391, z), (s * taper(-5.436), -5.436, z), 0.014, 0.014, 0)
        for y in [-6.323, -6.142, -5.71, -5.492]:
            for z in [0.739, 1.457, 1.582, 1.993]:
                screw((s * taper(y), y, z), V((s, -0.196, 0)), 0.018)
        for i in range(38):
            y = rng.uniform(-6.34, -5.49)
            z = rng.choice([0.677, 1.53, 2.035]) + rng.uniform(-0.044, 0.043)
            l = rng.uniform(0.008, 0.053)
            tri = [
                (s * (taper(y + t) + 0.0013), y + t, z + w) for t, w in [(0, 0), (l, 0), (0.13 * l, l * 0.78)]
            ]
            add(rng.choice(["Alloy", "Bone", "Iron"]), tri, [(0, 1, 2)] if s > 0 else [(0, 2, 1)])
        for y in (-4.151, -2.406):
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
            1.965 + rng.random() * 0.0009,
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
                1.965 + rng.random() * 0.001,
                y + rng.uniform(-0.04, 0.04),
                rng.uniform(0.44, 0.862),
                0.031,
                0.061,
                "Bone",
                0.008,
            )
    for y in [-3.716, -2.924]:
        for z in (0.624, 1.386):
            block("Alloy", 1.958, 1.982, y - 0.018, y + 0.018, z - 0.084, z + 0.084, 0.003)
            for i in (-1, 1):
                screw((1.982, y, z + i * 0.061), X, 0.008)
    select("Hull")


def main():
    path = begin("hull")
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
    stencils()
    weathering()
    export(path)


if __name__ == "__main__":
    main()
