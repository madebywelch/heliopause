"""Frame the Kestrel cabin: canopy ribs and pads, bulkhead panelling, joinery and bay structure."""
from math import cos, pi, sin
from pathlib import Path
import runpy

import bpy
from mathutils.bvhtree import BVHTree
from engineering import M as AFT, Part
from interior import AX, DECK, FORE, Fixture, Matrix, V, rotate, rounded, width

SEAMS = (-11.53, -10.34, -8.78, -7.149, -5.31, -3.39, -1.221, .423, 1.418)
RIBS = (-9.88, -7.11, -4.45, -1.57)


def ceiling(x, u, drop=0):
    """Point under the tensioned headliner, on the crown that helm.windscreen lifts."""
    center = 2.769-.014*(x+4.09)**2-.074*max(0, -9-x)
    edge = 2.115-.011*(x+5.35)**2
    t = max(0, min(1, (-x-8.8)/4.25))
    return V((x, .88*width(x)*u, center+(edge-center)*abs(u)**3+.55*t*t*(3-2*t)-drop))


def stations(a, b, n):
    # A pressed edge: 12 mm of return, a rolled shoulder, then the field.
    turn = (0, .003, .009, .022)
    return ([a+t for t in turn]+[a+.022+(b-a-.044)*i/n for i in range(1, n)]
            +[b-t for t in reversed(turn)])


def pads(f):
    # Each headliner bay carries a stretched pad inside a flat margin. The
    # pads stop either side of a rib and clear the seam extrusions.
    fall = (.010, .017, .0205, .022)
    ends = sorted([(x, .067) for x in SEAMS]+[(x, .092) for x in RIBS])
    for (a, m), (b, n) in zip(ends, ends[1:]):
        # The second rib crosses its seam, which leaves no bay between them.
        if b-n < a+m:
            continue
        xs = stations(a+m, b-n, 4)
        for side in (-1, 1):
            for lo, hi in ((.23, .65), (.677, .972)):
                first = len(f.points)
                rows = len(stations(0, 1, 6))
                for i, x in enumerate(xs):
                    beam = .88*width(x)
                    row = stations(side*lo*beam+.045, side*hi*beam-.045, 6) if side > 0 else \
                        stations(-hi*beam+.045, -lo*beam-.045, 6)
                    for j, y in enumerate(row):
                        edge = min(i, j, len(xs)-1-i, rows-1-j, 3)
                        f.points.append(ceiling(x, y/beam, fall[edge]))
                for i in range(len(xs)-1):
                    for j in range(rows-1):
                        k = first+i*rows+j
                        f.face((k, k+1, k+rows+1, k+rows), 'Headlining')


def sweep(f, x, section, reach, mat, n=56):
    rows = [[ceiling(x+dx, reach*(2*i/n-1), drop) for dx, drop in reversed(section)]
            for i in range(n+1)]
    f.skin(rows, mat, smooth=False)


def ribs(f):
    # The seam extrusion sits in the open joint, below the substrate and
    # above the lining, with a shadow gap along both sides.
    for x in SEAMS[1:-1]:
        sweep(f, x, ((-.009, -.010), (-.009, .004), (-.006, .007), (.006, .007),
                     (.009, .004), (.009, -.010)), .972, 'Pewter')
    for x in RIBS:
        sweep(f, x, ((-.054, .009), (-.052, .016), (-.031, .020), (-.024, .034),
                     (.024, .034), (.031, .020), (.052, .016), (.054, .009)), .945, 'Smoked')
        for side in (-1, 1):
            # Cast shoes tie the end of every rib into the canopy.
            p = ceiling(x, side*.925)
            along = (ceiling(x, side*.94)-ceiling(x, side*.91)).normalized()
            fore = (ceiling(x-.05, side*.925)-ceiling(x+.05, side*.925)).normalized()
            out = along.cross(fore).normalized()*side
            if out.z > 0:
                out = -out
            fore = out.cross(along)
            q = Matrix((along, fore, out)).transposed()
            f.panel(p+out*.018, (.214, .172, .022), 'Smoked', .036, .005, q, 4)
            f.panel(p+out*.047, (.146, .082, .062), 'Smoked', .026, .014, q, 4)
            for a in (-.082, .082):
                for b in (-.060, .060):
                    f.disc(p+q@V((a, b, .031)), .0085, .008, 'Aluminium', q, 12, .0015)


def stile(f, center, w, h, mat, q, proud=.010, r=.006):
    """A rail or stile let into its panel, each finish to a depth of its own."""
    back = .002+proud/2
    f.panel(V(center)+q@V((0, 0, (proud-back)*.5)), (w, h, proud+back), mat, r, .0035, q, 3)


def screens(f):
    # Frame and panel on the outside of both berth screens.
    for x, q in ((-5.657, AX), (-7.967, FORE)):
        def at(u, z):
            return V((x, 2.384, 0))+q@V((u, z, 0))
        for u in (-.514, .514):
            stile(f, at(u, .690), .082, 1.262, 'Walnut', q)
        for z, h in ((.128, .138), (.640, .082), (1.280, .082)):
            stile(f, at(0, z), .942, h, 'Walnut', q)
        for z, h in ((.398, .398), (.960, .554)):
            stile(f, at(0, z), .926, h, 'Bronze', q, .002, .010)
        stile(f, at(0, .398), .912, .384, 'Walnut', q, .0045, .008)
        f.panel(at(0, .960)+q@V((0, 0, .001)), (.908, .536, .014), 'Cognac', .030, .0065, q, 4)


def planter(f):
    # Continue the fluted front around the turned ends and the aisle face.
    cx, cy, w, h, r = -5.83, -2.205, .765, 1.73, .233
    def rail(z, tall):
        f.skin([rounded(cx, cy, z+dz, w+2*o, h+2*o, r+o) for o, dz in (
            (-.003, 0), (.011, 0), (.014, .003), (.014, tall-.003), (.011, tall), (-.003, tall))],
            'Walnut', caps=False)
    rail(.166, .036)
    rail(.684, .036)
    a, b = w/2-r, h/2-r
    def slat(p, angle):
        q = rotate('Z', angle)@AX
        f.panel(V((cx, cy, .443))+V((*p, 0))+q@V((0, 0, .002)), (.036, .490, .016),
                'Walnut', .006, .004, q, 2)
    n = round(2*b/.056)
    for i in range(n):
        slat((w/2, -b+2*b*(i+.5)/n), 0)
    for side in (-1, 1):
        for i in range(6):
            t = pi/2*(i+.5)/6
            slat((a+r*cos(t), side*(b+r*sin(t))), side*t*180/pi)
        for i in range(5):
            slat((a-2*a*(i+.5)/5, side*h/2), side*90)
        for i in range(6):
            t = pi/2*(1+(i+.5)/6)
            slat((-a+r*cos(t), side*(b+r*sin(t))), side*t*180/pi)


def fascias(f):
    # Fielded panels over the lockers, scribed to the crown of the canopy and
    # divided on the door modules below them. Dark battens back the joints.
    def field(x, base, a, b, top, steps, finish):
        # Stop square where the falling roof would close the panel to a point.
        while ceiling(x, b/(.88*width(x))).z-top-base < .034:
            b -= .002
        rows = []
        for proud, inset in steps:
            lo, hi = a+inset, b-inset
            ys = [lo+(hi-lo)*i/12 for i in range(13)]
            crown = [V((x-proud, y, ceiling(x, y/(.88*width(x))).z-top-inset)) for y in ys]
            rows.append(crown+[V((x-proud, hi, base+inset)), V((x-proud, lo, base+inset))])
        f.skin(rows, finish, smooth=False)
    for x, base, lines in ((.717, 1.542, (-3.405, -2.704, -2.003, -1.420)),
                           (.351, 1.986, (1.394, 2.126, 2.858))):
        field(x, base, lines[0], lines[-1], .046, ((-.003, 0), (.0025, 0)), 'Ebony')
        for a, b in zip(lines, lines[1:]):
            field(x, base+.007, a+.006, b-.006, .053, ((0, 0), (.007, 0), (.010, .003), (.0105, .009)), 'Walnut')


def mat(f):
    # Ribbed tiles over the helm runner, with a drained joint between them.
    for i in range(4):
        for j in range(6):
            f.panel((-9.415+(i-1.5)*.640, (j-2.5)*.693, .0325), (.628, .681, .005), 'Graphite',
                    .024, .0015, steps=3)


def dash(f):
    # Fitted hide covers in five lengths with an open seam between them.
    def top(y, dx, z):
        return V((-9.94+.127*y*y+dx, y, z))
    profile = ((-.362, .722), (-.364, .729), (-.360, .7335), (-.348, .736), (-.12, .737),
               (.10, .737), (.214, .736), (.226, .7335), (.230, .729), (.228, .722))
    for a, b in ((-1.80, -1.45), (-1.442, -.384), (-.376, .376), (.384, 1.442), (1.45, 1.80)):
        n = max(4, round((b-a)/.07))
        ys = [a, a+.003, a+.010]+[a+.010+(b-a-.020)*i/n for i in range(1, n)]+[b-.010, b-.003, b]
        rows = []
        for i, y in enumerate(ys):
            sink = (.012, .004, 0)[min(i, len(ys)-1-i, 2)]
            rows.append([top(y, dx, max(.722, z-sink)) for dx, z in profile])
        f.skin(rows, 'Charcoal hide')
    # Bolted shoes, turned collars and knee webs carry the desk to the deck.
    for y in (0, -1.66, 1.66):
        x = -9.94+.127*y*y
        f.panel((x-.296, y, .083), (.236, .212, .014), 'Pewter', .046, .004, steps=5)
        f.turned((x-.296, y, 0), [(.100, .088), (.103, .096), (.101, .104), (.090, .110),
                                  (.084, .124), (.076, .128)], 'Smoked', n=32)
        for dx, dy in ((-.095, -.082), (-.095, .082), (.095, -.082), (.095, .082)):
            f.disc((x-.296+dx, y+dy, .092), .0095, .010, 'Aluminium', n=6, b=.0015)
        f.panel((x+.012, y, .524), (.262, .236, .022), 'Smoked', .040, .006, steps=5)
        web = [(-.262, .215), (-.085, .378), (.092, .505), (.092, .533), (-.330, .533), (-.330, .470)]
        for side in (-1, 1):
            rows = [[V((x+dx, y+side*.052+t, z)) for dx, z in web] for t in (.006, -.006)]
            f.skin(rows, 'Pewter', smooth=False)


def margin(f):
    """Margin plank between the sole and the hull, all along both sides.

    The boards stop up to 230 mm short of the laminate at the bow and 50 mm
    short of it amidships. Under the coaming that slot was open to the bilge.
    """
    stage = runpy.run_path(str(Path(__file__).with_name('deck.py')))
    points, faces = [], []
    for name in ('Lower monocoque', 'Upper aeroshell'):
        for ob in bpy.data.collections[name].objects:
            if ob.name.startswith(('Lower shell', 'Lift well', 'Topsides')):
                first = len(points)
                points.extend(ob.matrix_world @ v.co for v in ob.data.vertices)
                faces.extend([first+i for i in p.vertices] for p in ob.data.polygons)
    hull = BVHTree.FromPolygons(points, faces)
    edge = stage['edges']()
    line = []
    for i in range(len(edge)):
        p, n, _, sole, _ = stage['profile'](edge, i)
        line.append((p-n*(sole+.03), n))
    aft = [(V((x, y-.03, 0)), V((0, 1, 0))) for x, y in
           ((-5.27, 3.835), (-5, 3.86), (-4.5, 3.885), (-4, 3.91), (-3.5, 3.925),
            *((-3+.0967*i, 3.94) for i in range(46)))]
    line = [(V((p.x, -p.y, 0)), -n) for p, n in reversed(aft)]+line+aft
    rows = []
    for p, n in line:
        hit = hull.ray_cast(V((p.x, p.y, DECK-.005)), n, 1)
        # Bedded 3 mm into the joint of the laminate.
        q = p+n*(hit[3]+.003)
        rows.append([V((p.x, p.y, -.010)), V((q.x, q.y, -.010)),
                     V((q.x, q.y, .0015)), V((p.x, p.y, .0015))])
    f.skin(rows, 'Ebony', smooth=False)


def table(f):
    # A dark stringing line lets the crown of the tea table into its border.
    for inset, z, finish in ((0, .4993, 'Ebony'), (.005, .5000, 'Ash')):
        f.panel((-3.105, -1.575, z), (1.846-2*inset, .659-2*inset, .008), finish,
                .298-inset, .0015, steps=12)


def lobby(p):
    # Recessed panels on the aft face of the salon bulkhead. The frame is
    # 14 mm proud and the fields lie 10 mm inside it.
    face = 1.441
    def plate(y, z, w, h, mat, proud, r, trim=0, b=.004):
        back = .002+proud/2
        p.panel((face+(proud-back)*.5, y, z), (proud+back, w, h), mat, r, b, 0, trim)
    plate(-1.648, .062, 1.86, .092, "iron", .012, .010)
    plate(-1.648, .113, 1.86, .009, "bronze", .009, .003, b=.001)
    # Two posts part the panelling into three fields. The upper one between them
    # shows the bare wall, because the game hangs the printer there (ShipType.cs).
    plate(-1.648, 1.069, 1.846, 1.868, "shell", .014, .072, .078)
    for y in (-1.071, -2.049):
        plate(y, 1.069, .078, 1.720, "shell", .014, .004)
    for y, w, boards in ((-.9175, .229, 2), (-1.560, .900, 0), (-2.2905, .405, 4)):
        plate(y, .640, w+.008, .080, "shell", .014, .004)
        plate(y, .402, w+.006, .390, "petrol", .003, .004, b=.001)
        for z, h in ((.402, .374), (1.318, 1.252)):
            plate(y, z, w-.006, h, "bronze", .0055, .012, .005, .001)
        if boards:
            plate(y, 1.318, w+.006, 1.268, "oak", .003, .004, b=.001)
        for i in range(boards):
            pitch = (w-.034)/boards
            plate(y+(i-(boards-1)/2)*pitch, 1.318, pitch-.006, 1.236, "oak", .0085, .006, b=.003)
    # The narrow return on the port side of the arch takes the same frame.
    plate(.908, .062, .250, .092, "iron", .012, .010)
    plate(.908, .113, .250, .009, "bronze", .009, .003, b=.001)
    plate(.908, 1.069, .236, 1.868, "shell", .014, .050, .046)
    plate(.908, .640, .152, .080, "shell", .014, .004)
    for z, h, mat in ((.3905, .425, "petrol"), (1.3185, 1.283, "oak")):
        plate(.908, z, .150, h, mat, .003, .004, b=.001)
        plate(.908, z, .140, h-.010, "bronze", .0055, .012, .005, .001)
    plate(.908, 1.3185, .122, 1.255, "oak", .0085, .006, b=.003)
    # Three pressed linings in the wide washroom frame.
    for i in (-1, 0, 1):
        p.panel((5.3095, 2.397+i*.676, 1.066), (.013, .650, 1.620), "body", .052, .005, 0)
    # Linings of the forward and outboard washroom walls, above and below a
    # rubbing strip at the height of the one in the lobby.
    for z, h in ((.530, .740), (1.490, 1.010)):
        for i in range(3):
            p.panel((1.6195, 1.760+i*.680, z), (.013, .655, h), "body", .052, .005, 0)
        for x in (1.990, 2.600):
            p.panel((x, 3.5325, z), (.585, .013, h), "shell", .052, .005, 1)
    p.panel((1.6205, 2.440, .943), (.013, 2.040, .022), "bronze", .009, .004, 0)
    p.panel((2.295, 3.5315, .943), (1.220, .013, .022), "bronze", .009, .004, 1)
    # Pressed fields on the bare flanks of the cold store and the sideboard.
    for x, y, z, w, h in ((.786, 1.2835, .600, .700, .840), (.786, 1.2835, 1.460, .700, .780),
                          (.905, -1.2905, .465, .540, .690), (.965, -1.2905, 1.290, .400, .270)):
        p.panel((x, y, z), (w, .013, h), "body", .052, .005, 1, .034)
    # Tongued boards on the outer pocket panel and a joint between the
    # ceiling fields, in place of two unbroken sheets. The boards stand in a
    # plain margin, which carries the touch plate of the engine room door.
    for i in range(8):
        p.panel((5.266, -1.737+(i-3.5)*.0953, 1.186), (.013, .0898, 1.020), "oak", .006, .003, 0, n=2)
    # Pressed fields and a rubbing strip on both leaves of the washroom wall.
    # The short one leaves the wall flat around the two touch plates.
    for x, z, w in ((2.028, .660, .840), (1.916, 1.226, .616), (4.702, .660, 1.056), (4.702, 1.226, 1.056)):
        p.panel((x, 1.0435, z), (w, .013, .520), "shell", .052, .005, 1, .034)
    for x, w in ((2.028, .900), (4.702, 1.116)):
        p.panel((x, 1.0425, .943), (w, .013, .022), "bronze", .009, .004, 1)
    for x, y, a, b, n in ((2.176, -.754, 1.160, 3.216, 1), (4.117, -.754, 2.165, 3.216, 2)):
        for i in range(n):
            for j in range(3):
                w, h = (a-.090)/n, (b-.090)/3
                p.panel((x+(i-(n-1)/2)*w, y+(j-1)*h, 2.0515), (w-.018, h-.018, .010),
                        "shell", .040, .004)


def bay(p):
    # Transverse frames cross the canopy at each ceiling joint. Knees land
    # them on the side walls and a cable tray hangs on their inboard ends.
    for x in (6.352, 7.147, 7.942, 8.737):
        for s in (-1, 1):
            p.panel((x, s*1.486, 2.066), (.104, 1.070, .016), "body", .012, .003)
            p.panel((x, s*1.486, 2.046), (.036, 1.066, .032), "body", .008, .003)
            p.panel((x, s*2.011, 1.975), (.104, .034, .190), "body", .012, .003, 1)
            knee = [(2.008, 2.050), (1.800, 2.050), (1.800, 2.026), (1.984, 1.842), (2.008, 1.842)]
            rows = [[V((x+t, s*y, z)) for y, z in knee] for t in (-.007, .007)]
            p.loft(rows if s > 0 else rows[::-1], "body", smooth=False)
            for dx in (-.036, .036):
                for y in (1.08, 1.56, 1.76):
                    p.disc((x+dx, s*y, 2.056), 2, .010, .010, "iron", n=6)
            for y in (1.208, 1.452):
                p.panel((x, s*y, 2.030), (.040, .012, .056), "iron", .004, .002, 1)
    for s in (-1, 1):
        for y in (1.202, 1.458):
            p.panel((7.6415, s*y, 1.998), (3.903, .012, .054), "body", .004, .002, 1)
        for i in range(20):
            p.panel((5.890+i*.190, s*1.330, 1.985), (.034, .256, .012), "body", .004, .002)
        # The forward gland stands on the aft face of the door pocket.
        for x in (5.664, 9.640):
            p.panel((x, s*1.330, 1.990), (.064, .330, .130), "iron", .022, .006, 0)
        for j, finish in enumerate(("rubber", "copper", "rubber")):
            y = s*(1.258+j*.072)
            p.pipe([(5.690, y, 2.007), (9.636, y, 2.007)], .0175, finish, n=10)


def prepare():
    # core.prepare has bound the other finishes to the saved scene.
    AFT["oak"] = bpy.data.materials["Kestrel  /  Smoked teak"]
    for label, group, draws in (("Salon | Canopy frames", "Salon canopy", (pads, ribs)),
                                ("Salon | Framed joinery", "Salon", (screens, planter, fascias, table, margin)),
                                ("Bridge | Desk covers and shoes", "Bridge", (dash, mat))):
        f = Fixture(label, bpy.data.collections[group])
        for draw in draws:
            draw(f)
        f.flush()
    for label, group, draw in (("Main access   /   framed panels", "Companionway   /   pressure locks", lobby),
                               ("Engineering canopy   /   frames and trays", "Engineering canopy", bay)):
        p = Part(label, bpy.data.collections[group])
        draw(p)
        p.link()
