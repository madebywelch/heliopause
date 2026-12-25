"""Machine the Kestrel reactor and its service console in the axial bulkhead."""
from math import cos, pi, sin
from pathlib import Path
import runpy

import bpy
from engineering import M, Part, material


def casing(p):
    # Reuse the pressure plate and the pipe stubs already fitted to both induction
    # units. The annular lens is behind the ceramic ribs, inside a steel rebate.
    center = (0, 0, 1.037)

    def ring(x, inner, outer, depth, finish):
        p.disc((x, 0, center[2]), 0, outer, depth, finish, .004, 128, inner)

    ring(9.627, 0, .989, .123, "iron")
    ring(9.514, .922, .969, .108, "steel")
    ring(9.443, .918, .949, .036, "iron")
    ring(9.486, .769, .918, .165, "body")
    ring(9.468, .756, .782, .177, "bronze")
    ring(9.513, .583, .754, .114, "rubber")
    p.turn(center, 0, [(9.453,.619),(9.414,.619),(9.403,.643),(9.398,.660),
                       (9.398,.681),(9.403,.698),(9.414,.722),(9.453,.722)], "field", 160, True)
    for radius in (.636,.705):
        ring(9.409, radius-.003, radius+.003, .023, "iron")
    ring(9.428, .717, .752, .075, "steel")
    ring(9.418, .606, .626, .105, "steel")
    ring(9.450, .529, .605, .234, "iron")
    ring(9.427, .506, .530, .207, "bronze")
    ring(9.452, 0, .505, .228, "petrol")

    for i in range(16):
        a = i * pi/8
        # Bolts are carried by the flange in the gutter between service tiles.
        p.arc(9.378, 0, center[2], .788, .901, a+.042, a+pi/8-.042, .056, "shell")
        y, z = .844*cos(a), center[2]+.844*sin(a)
        p.disc((9.398, y, z), 0, .030, .012, "iron", n=24)
        p.disc((9.386, y, z), 0, .019, .015, "steel", n=6)
        p.arc(9.368, 0, center[2], .592, .759, a-.027, a+.027, .046, "iron", 3)
        p.arc(9.341, 0, center[2], .598, .735, a-.015, a+.015, .012, "steel", 3)
        # Axial copper windings visible inside the shield lip.
        for j in range(4):
            t = a + (j+.5)*pi/32
            p.arc(9.335, 0, center[2], .537, .592, t-.024, t+.024, .035, "copper", 3)

    # Feed and return lines end at collars on the same manifold as the engine
    # pipes. The upper return clears the inboard pipe on its way to the core.
    for side in (-1, 1):
        for j, (reach, h, end, rise, finish) in enumerate((
                (1.279, 1.730, .851, 1.432, "steel"),
                (1.679, 1.852, .703, 1.654, "copper"))):
            x = 9.436 + .143*j
            p.disc((x, side*reach, h), 0, .069, .084, "iron", .007, 32, .0475)
            p.pipe([(x, side*(reach-.053), h), (x, side*(end+.181), h),
                    (x, side*(end+.060), rise), (x, side*end, rise)],
                   .037, finish, .084, 20)
            p.disc((x, side*(end+.061), rise), 1, .058, .054, "bronze", .006, 28)


def console(p):
    # A single recessed rack carries both the existing drive isolator and the
    # reactor. The two touch surfaces share a plane with the status glass.
    p.panel((9.391, 0, 1.270), (.102, .776, .880), "iron", .085, .011, 0)
    p.panel((9.308, 0, 1.476), (.109, .754, .451), "rubber", .064, .007, 0)
    p.panel((9.250, 0, 1.476), (.026, .733, .439), "steel", .053, .005, 0)
    p.panel((9.230, 0, 1.476), (.018, .713, .423), "petrol", .047, .004, 0)
    p.panel((9.216, 0, 1.533), (.012, .663, .264), "rubber", .019, .002, 0)
    for side in (-1, 1):
        p.panel((9.219, side*.166, 1.341), (.008, .310, .089), "steel", .021, .001, 0)
        p.panel((9.214, side*.166, 1.341), (.008, .304, .083), "rubber", .018, .001, 0)
        for z in (1.291, 1.654):
            p.disc((9.219, side*.334, z), 0, .007, .006, "steel", .0007, 8)


def prepare():
    aft = runpy.run_path(str(Path(__file__).with_name("aft.py")))
    old = aft["obj"]("Aft pressure casing")
    # Keep the liner and longitudinal service ducts.
    aft["split"](old.name, lambda x, y, z, w, d, h: False if x < 9.68 and abs(y) < 1 else None)
    for key, name in (("rubber","Nitrile"), ("iron","Black anodic oxide"), ("shell","Bone porcelain"),
                      ("body","Warm enamel"), ("steel","Satin titanium"), ("copper","Annealed copper"),
                      ("bronze","Brushed warm alloy"), ("petrol","Deep marine lacquer")):
        M[key] = bpy.data.materials["Kestrel  /  "+name]
    material("field", "Reactor witness glass", (.046,.262,.320), .19, .25, 1.9)
    p = Part("Reactor   /   shield and bus", old.users_collection[0])
    casing(p)
    console(p)
    p.link()
