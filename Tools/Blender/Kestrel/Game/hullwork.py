"""Plate, frame and rig the outside of the Kestrel. Runs in the export scene."""
from bisect import bisect_left
from functools import lru_cache
import math
from math import cos, hypot, pi, sin, sqrt
from pathlib import Path
import runpy

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import boarding as source
import drives


SOURCE = Path(source.__file__).with_name('Kestrel.py').read_text()
# The hull chart (station, girth) is defined once, by the design script.
hull = dict(V=Vector, lru_cache=lru_cache, math=math, sin=sin, cos=cos, pi=pi, sqrt=sqrt)
exec(SOURCE[SOURCE.index('def line('):SOURCE.index('def shell(')], hull)
loft, smooth = hull['P'], hull['smooth']

LIP = 1/60              # girth of the first strip of the crown fairing
DROP = 6.0875, 6.14375  # stations between which the crown falls to the wing root


def P(x, u, side):
    """The skin as built. The loft jumps by up to 53 mm where the crown leaves
    the window cap and by up to 130 mm at the wing root. One strip of the crown
    fairing spans each jump."""
    a, b = DROP
    if u > 2 and a < x < b:
        return P(a, u, side).lerp(P(b, u, side), (x-a)/(b-a))
    if 2 < u < 2+LIP:
        return loft(x, 2, side).lerp(loft(x, 2+LIP, side), (u-2)/LIP)
    return loft(x, u, side)


def normal(x, u, side):
    low, high = u-.0001, u+.0001
    if u >= 1 and u % 1 < 2*LIP:
        # Both the topsides and the crown start in a fold. Measure across it.
        low = max(int(u), u-LIP)
        high = low+2*LIP
    along = P(x+.0001, u, side)-P(x-.0001, u, side)
    return along.cross(P(x, high, side)-P(x, low, side)).normalized()*(-side)


def F(x, u, side, h=0):
    p = P(x, u, side)
    return p+normal(x, u, side)*h if h else p


SEAM = .018     # half width of an open joint between two plates
PLATE = .016    # plating on the bare laminate
INLAY = .007    # plating that runs on below the enamel, which lies at 12 mm
ROLL = .005     # rolled edge of a plate
CHORD = .0015   # a plate may cut this far below the loft between two stations

# Lift ports and leg sockets that the belly plates are cut around.
WELLS = ((-5.2, 2.0, .69, .69), (7.1, 2.2, .69, .69), (-8.1, 2.1, .955, .562), (8.7, 3.25, .955, .562))

# Control ports, as point and normal on the skin and radius of the flange. The game
# draws them, see CutterPorts and Mount in KestrelDrives.cs. Port 4 stands on enamel.
PORTS = (((3.3134, -.077, 8.76), (.937, -.28, .209), .129), ((5.64, 1.19, -9.1), (.708, .705, .051), .129),
         ((1.5, -.8906, 9.74), (.137, -.981, .139), .151), ((1.5, 2.7205, 9.74), (.128, .983, .136), .151),
         ((5, 1.576, -9.41), (-.232, .97, -.078), .151), ((.79, 2.3859, 11.69), (.046, .981, .19), .168),
         ((.79, -.5865, 11.69), (.096, -.964, .25), .168))
GAP = .022      # open joint around the flange of a port


def finish(name):
    return bpy.data.materials[name]


def reach(x, u, way, side, gap):
    """Girth that a distance on the skin takes up beside a girth line."""
    edge = P(x, u, side)
    near, far = 0, .5
    for _ in range(14):
        half = .5*(near+far)
        near, far = (half, far) if (P(x, u+way*half, side)-edge).length < gap else (near, half)
    return far


def within(p, wells):
    """The well that a point lies in, and how far out as a share of its rim."""
    for x, y, a, b in wells:
        r = hypot((p.x-x)/a, (abs(p.y)-y)/b)
        if r < 1:
            return x, y, r


class Sheet:
    """Plates of one finish with rolled edges, returned to the skin they lie on."""
    def __init__(self, cover, fittings, keel):
        self.points, self.faces, self.kinds = [], [], []
        self.cover, self.fittings, self.keel = cover, fittings, keel

    def tuck(self, foot, top):
        """Keep a point of a plate below the enamel and the fittings. Tells
        whether one of them hides it."""
        out = (top-foot).normalized()
        paint = self.cover.ray_cast(foot+out*.06, -out, .09)[0]
        if paint is None:
            paint = self.fittings.ray_cast(foot+out*.06, -out, .09)[0]
        if paint is None:
            # The enamel is drawn in wider flats. Dive before its edge.
            return (foot+out*.003 if self.cover.find_nearest(top, .04)[0] else top), False
        return (paint-out*.009 if (paint-top).dot(out) < .009 else top), True

    def plate(self, at, s, t, h, wells=()):
        """at(s, t, height) maps the unit square, s and t include both rolled edges."""
        first, rows, cols = len(self.points), len(s), len(t)
        flip = (at(.5+1e-3, .5, 0)-at(.5, .5, 0)).cross(at(.5, .5+1e-3, 0)-at(.5, .5, 0)).dot(
            at(.5, .5, .01)-at(.5, .5, 0)) < 0
        cut, under = [], []
        for i, u in enumerate(s):
            for j, v in enumerate(t):
                rim = i in (0, rows-1) or j in (0, cols-1)
                p = at(u, v, h-ROLL*.8 if rim else h)
                cut.append(within(p, wells))
                p, paint = self.tuck(at(u, v, 0), p)
                under.append(paint)
                self.points.append(p)
        quads = []
        for i in range(rows-1):
            for j in range(cols-1):
                q = [i*cols+j, (i+1)*cols+j, (i+1)*cols+j+1, i*cols+j+1]
                if all(cut[k] for k in q) or all(under[k] for k in q):
                    continue
                edge = i in (0, rows-2) or j in (0, cols-2)
                quads.append((q[::-1] if flip else q, 1 if edge else 0))
        # Pull the corners left inside a well out to its rim.
        under_rim = {}
        for k in {k for q, _ in quads for k in q if cut[k]}:
            x, y, r = cut[k]
            p = self.points[first+k]
            sign = 1 if p.y > 0 else -1
            spot = Vector((x+(p.x-x)/r, sign*(y+(abs(p.y)-y)/r), 0))
            skin, n, _, _ = self.keel.ray_cast(spot, Vector((0, 0, 1)))
            n = n if n.z < 0 else -n
            self.points[first+k], under_rim[k] = skin+n*h, skin-n*.004
        edges = {}
        for q, _ in quads:
            for a, b in zip(q, q[1:]+q[:1]):
                if (b, a) in edges:
                    del edges[b, a]
                else:
                    edges[a, b] = True
        # No return where the plating ends below the enamel.
        edges = [(a, b) for a, b in edges if not (under[a] and under[b])]
        foot = {}
        for a, b in edges:
            for k in (a, b):
                if k not in foot:
                    foot[k] = len(self.points)
                    self.points.append(under_rim[k] if cut[k] else at(s[k//cols], t[k % cols], -.004))
        for q, kind in quads:
            self.faces.append([first+k for k in q])
            self.kinds.append(kind)
        for a, b in edges:
            self.faces.append([first+b, first+a, foot[a], foot[b]])
            self.kinds.append(2)

    def ribbon(self, rings, up, wells):
        first, n, under = len(self.points), len(rings[0]), []
        for ring in rings:
            for foot, top in ring:
                p, paint = self.tuck(foot, top)
                self.points.append(p)
                under.append(paint)
        a, b, c = rings[0][n//8][1], rings[0][n//8+1][1], rings[1][n//8][1]
        flip = (b-a).cross(c-a).dot(up) < 0
        for i in range(n):
            j = (i+1) % n
            q = [first+i, first+j, first+n+j, first+n+i]
            if any(within(self.points[k], wells) for k in q) or all(under[k-first] for k in q):
                continue
            self.faces.append(q[::-1] if flip else q)
            self.kinds.append(0)

    def finish(self, name, collection, material):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.points, [], self.faces)
        me.materials.append(material)
        bm = bmesh.new()
        bm.from_mesh(me)
        for face, kind in zip(bm.faces, self.kinds):
            face.smooth, face.tag = True, kind == 0
            face.material_index = 0
        for edge in bm.edges:
            edge.smooth = len({f.tag for f in edge.link_faces}) < 2 and edge.calc_face_angle(0) < .6
        bm.to_mesh(me)
        bm.free()
        collection.objects.link(bpy.data.objects.new(name, me))


def stations(lines, dense=()):
    """Stations along a plate, close where the loft bends and at the rolled edges.

    lines are samples of the plate at even steps in the same direction. dense
    lists spans that carry the rim of a well.
    """
    n = len(lines[0])-1
    length = max(sum((b-a).length for a, b in zip(p, p[1:])) for p in lines)
    step, e = length/n, min(.2, ROLL/length)
    need = [max((p[i-1]-2*p[i]+p[i+1]).length for p in lines)/step**2 for i in range(1, n)]
    need = [need[0]]+need+[need[-1]]
    total = [0]
    for i in range(n):
        rate = max(1/.24, sqrt(max(need[i:i+2])/(8*CHORD)))
        if any(a < (i+1)/n and i/n < b for a, b in dense):
            rate = max(rate, 1/.055)
        total.append(total[-1]+step*rate)
    count = max(2, math.ceil(total[-1]))
    inner = []
    for k in range(1, count):
        goal = total[-1]*k/count
        i = max(1, bisect_left(total, goal))
        inner.append((i-1+(goal-total[i-1])/(total[i]-total[i-1]))/n)
    return [0, e]+[q for q in inner if 1.6*e < q < 1-1.6*e]+[1-e, 1]


def seam(x, lean, low, high):
    """The butt joints drawn by the design, as station over girth."""
    def at(u):
        t = max(0, min(1, (u-low)/(high-low)))
        return x+lean*t*t*(3-2*t)
    return at


def cell(sheet, bed, side, left, right, low, high, wells=(), h=PLATE):
    """One hull plate between two joints and two girth lines."""
    middle = .5*(left(low(0))+right(high(0)))
    ends = [f(u) for f in (left, right) for u in (low(middle), high(middle))]
    span = [min(ends)+(max(ends)-min(ends))*i/32 for i in range(33)]
    joints = [(reach(x, low(x), 1, side, SEAM), reach(x, high(x), -1, side, SEAM)) for x in span]

    def chart(s, t, gap=SEAM):
        u = low(middle)+(high(middle)-low(middle))*t
        for _ in range(3):
            a, b = left(u)+gap, right(u)-gap
            x = a+(b-a)*s
            k = max(0, min(31.999, 32*(x-span[0])/(span[-1]-span[0])))
            i, f = int(k), k % 1
            lo, hi = ((p+(q-p)*f)*gap/SEAM for p, q in zip(joints[i], joints[i+1]))
            u = low(x)+lo+(high(x)-hi-low(x)-lo)*t
        return x, u

    def at(s, t, h):
        x, u = chart(s, t)
        p, n = P(x, u, side), normal(x, u, side)
        if wells:
            # deck.port_lift has moved the laminate round the port lift.
            p = sheet.keel.ray_cast(p+n*.12, -n, .24)[0] or p
        return p+n*h
    m, n = 48, 32
    grid = [[at(i/m, j/n, 0) for j in range(n+1)] for i in range(m+1)]
    dense = [], []
    for x, y, a, b in wells:
        rows = [(i/m, j/n) for i in range(m+1) for j in range(n+1)
                if hypot((grid[i][j].x-x)/a, (abs(grid[i][j].y)-y)/b) < 1.12]
        for spans, values in zip(dense, zip(*rows)):
            spans.append((min(values), max(values)))
    s = stations([[row[j] for row in grid] for j in range(0, n+1, 4)], dense[0])
    t = stations([grid[i] for i in range(0, m+1, 6)], dense[1])
    sheet.plate(at, s, t, h, wells)
    # A dark sealing strip closes the bottom of the seam around the plate.
    edge = [(q, 0) for q in s[1:-1]]+[(1, q) for q in t[1:-1]]
    edge += [(q, 1) for q in s[-2:0:-1]]+[(0, q) for q in t[-2:0:-1]]
    bed.ribbon([[[F(*chart(q, r, gap), side, k) for k in (0, max(.0055, h/2))] for q, r in edge] for gap in (0, .03)],
               normal(*chart(.5, .5), side), wells)


def level(u):
    return lambda x: u


def tree(objects):
    points, faces = [], []
    for ob in objects:
        first = len(points)
        points.extend(ob.matrix_world @ v.co for v in ob.data.vertices)
        faces.extend([first+i for i in p.vertices] for p in ob.data.polygons)
    return BVHTree.FromPolygons(points, faces)


def bed(laminate, enamel):
    """Seat the laminate below its enamel, which it broke through beside the entry."""
    cover = tree(enamel)

    def over(point):
        """Height over the enamel, its surface and normal. None beside the band."""
        p, n, _, far = cover.find_nearest(point, .09)
        if p is not None:
            up = (point-p).dot(n)
            if far**2-up**2 < .012**2:
                return up, p, n
    # The strips share their edge vertices. Both sides of a joint move together,
    # or it opens to the sky.
    low, key = set(), lambda v: tuple(round(c, 4) for c in v.co)
    for ob in laminate:
        vertices = ob.data.vertices
        for face in ob.data.polygons:
            spot = over(face.center)
            if not spot or spot[0] < -.03:
                continue
            corners = [vertices[i].co for i in face.vertices]
            spans = [over((a+b)/2) for i, a in enumerate(corners) for b in corners[i:]]
            if any(s and s[0] > -.007 for s in spans):
                low.update(key(vertices[i]) for i in face.vertices)
    for ob in laminate:
        for vertex in ob.data.vertices:
            spot = key(vertex) in low and over(vertex.co)
            if spot:
                vertex.co = spot[1]-spot[2]*.016
        ob.data.update()


def cladding(skin, keel):
    """Lay plates between the joints of the design, over the bare laminate."""
    enamel = [ob for ob in keel.objects if ob.name.startswith('Ocean')]
    bed([ob for c in (skin, keel) for ob in c.objects if ob.name.startswith(('Lower shell', 'Topsides'))], enamel)
    cover = tree(enamel)
    laminate = tree([ob for ob in keel.objects if ob.name.startswith(('Lower shell', 'Lift well / aperture'))])
    fittings = tree([ob for c in (skin, keel) for ob in c.objects if ob.type == 'MESH' and ob.name.startswith((
        'Flush inspection hatch', 'Thermal slot', 'Service door / belly', 'Purge vent', 'Intake / raised shoulder'))])
    crown, hatch, belly, upper, lower = (Sheet(cover, fittings, laminate) for _ in range(5))

    def spar(x):
        return 2.53+.078*smooth(-8, -2, x)

    def shield(x):
        return .228+.054*sin(x*.37)

    ribs = [seam(-12.95, .30, 2, 3)]+[seam(x, lean, 2, 3) for x, lean in (
        (-12.32, .37), (-10.06, .49), (-7.14, .40), (-4.36, .91), (-1.28, 1.04), (.86, .68),
        (2.74, -.39), (5.43, -.65), (7.32, -.74), (10.35, .35), (11.9, .31))]+[level(12.58)]
    frames = [level(-13.1)]+[seam(x, lean, .21, 1) for x, lean in (
        (-12.1, .27), (-9.82, -.47), (-7.38, -.26), (-4.5, -.75), (-2.02, -.72), (.42, -.34),
        (2.52, -.31), (5.69, .58), (7.54, .52), (9.62, .28), (11.84, .16))]+[level(12.6)]
    waist = [(1.77, .12), (2.83, 0), (5.39, 0), (6.19, -.2), (9.95, .13), (11.67, .13)]
    for side in (-1, 1):
        for i, (a, b) in enumerate(zip(ribs, ribs[1:])):
            # Ceramic service plates alternate with the titanium shell.
            # The aft intake and the stern hatch stand low on the skin.
            cell(hatch if i % 3 == 1 else crown, upper, side, a, b, level(2), spar,
                 h=INLAY if i in (7, 8) else PLATE)
            cell(hatch if i % 3 == 2 else crown, upper, side, a, b, spar, level(3),
                 h=INLAY if i in (9, 10) else PLATE)
        flank = [level(-1.2)]+[seam(x, lean, 1, 2) for x, lean in waist]+[level(12.55)]
        for i, (a, b) in enumerate(zip(flank, flank[1:])):
            # The boarding case stands between these two stations.
            if side < 0 and i in (1, 2, 3):
                continue
            cell(crown, upper, side, a, b, level(1), level(2), h=INLAY)
        for i, (a, b) in enumerate(zip(frames, frames[1:])):
            near = [w for w in WELLS if a(.5)-1 < w[0] < b(.5)+1]
            cell(belly, lower, side, a, b, level(0), shield, near)
            # The boarding case fills this side between the wing and the lounge.
            if side < 0 and i in (6, 7):
                continue
            h = PLATE if i < 2 else INLAY
            cell(belly, lower, side, a, b, shield, level(.66), near, h)
            cell(belly, lower, side, a, b, level(.66), level(1), near, h)
    crown.finish('Hull plating', skin, finish('K / opaline titanium'))
    hatch.finish('Hull plating / ceramic', skin, finish('K / ceramic hatches'))
    belly.finish('Ablation plating', keel, finish('K / ablation shield'))
    upper.finish('Plating joints', skin, finish('K / hairline'))
    lower.finish('Ablation joints', keel, finish('K / hairline'))
    # The joint cords now lie at the bottom of the open seams.
    for cord in bpy.data.objects:
        if cord.name.startswith('Butt joint'):
            cord.data.bevel_depth = .0045


def seats(skin, keel):
    """End the plates round every control port and lay a sealing strip in the gap.

    Runs on the finished skin, because the ports stand on the raised roof."""
    laminate = tree([ob for c in (skin, keel) for ob in c.objects
                     if ob.name.startswith(('Lower shell', 'Topsides', 'Crown fairing', 'Lift well / aperture'))])
    turns = [2*pi*i/48 for i in range(48)]
    seated = [(Vector((-z, -side*x, y+2.25)), Vector((-c, -side*a, b)).normalized(), r)
              for (x, y, z), (a, b, c), r in PORTS for side in (-1, 1)]

    def foot(point, n, h):
        return laminate.ray_cast(point+n*.12, -n, .24)[0]+n*h

    def ring(center, n, radius):
        a = n.orthogonal().normalized()
        b = n.cross(a)
        return [center+(a*cos(t)+b*sin(t))*radius for t in turns]

    for group, plating, joints in ((skin, ('Hull plating', 'Hull plating / ceramic'), 'Plating joints'),
                                   (keel, ('Ablation plating',), 'Ablation joints')):
        cut = set()
        for name in (*plating, joints):
            bm = bmesh.new()
            bm.from_mesh(group.objects[name].data)
            for port, (center, n, r) in enumerate(seated):
                reach = r+GAP
                inner = [f for f in bm.faces if abs((f.calc_center_median()-center).dot(n)) < .2
                         and any((v.co-center).length < reach+.3 for v in f.verts)]
                for p in ring(center, n, reach*cos(pi/48)):
                    out = (p-center).normalized()
                    parts = [*inner, *(e for f in inner for e in f.edges), *(v for f in inner for v in f.verts)]
                    parts = bmesh.ops.bisect_plane(bm, geom=list(dict.fromkeys(parts)), dist=1e-6,
                                                   plane_co=p, plane_no=out)['geom']
                    inner = [f for f in parts if isinstance(f, bmesh.types.BMFace)
                             and (f.calc_center_median()-p).dot(out) < 0]
                if not inner:
                    continue
                cut.add(port)
                hole = set(inner)
                # An edge of the rim has the hole on one side only, so it turns up once.
                rim = [next(l for l in e.link_loops if l.face not in hole) for f in inner for e in f.edges
                       if len(e.link_faces) == 2 and sum(g in hole for g in e.link_faces) == 1]
                rim = [(l.vert, l.link_loop_next.vert, l.edge) for l in rim]
                bmesh.ops.delete(bm, geom=inner, context='FACES_ONLY')
                corners = dict.fromkeys(v for a, b, _ in rim for v in (a, b))
                feet = {v: bm.verts.new(foot(v.co, n, -.004)) for v in corners}
                for a, b, e in rim:
                    # The return of a plate already stands on the laminate.
                    if (feet[a].co-feet[b].co).length > .001:
                        bm.faces.new((b, a, feet[a], feet[b]))
                    e.smooth = False
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
            bmesh.ops.delete(bm, geom=[e for e in bm.edges if not e.link_faces], context='EDGES')
            bm.to_mesh(group.objects[name].data)
            bm.free()
        cover = tree([group.objects[name] for name in plating])
        bm = bmesh.new()
        bm.from_mesh(group.objects[joints].data)
        for port in sorted(cut):
            center, n, r = seated[port]
            inner = [foot(p, n, .0035) for p in ring(center, n, r-.004)]
            outer = [foot(p, n, .0035) for p in ring(center, n, r+GAP+.03)]
            for i, p in enumerate(ring(center, n, r+GAP+.002)):
                # Where the gap opens into a joint or runs out below the enamel
                # no plate would hide the strip.
                if cover.ray_cast(outer[i]+n*.002, n, .05)[0] is None:
                    outer[i] = foot(p, n, .0035)
            inner, outer = ([bm.verts.new(p) for p in line] for line in (inner, outer))
            for i in range(48):
                j = (i+1) % 48
                bm.faces.new((inner[i], outer[i], outer[j], inner[j])).smooth = True
        bm.to_mesh(group.objects[joints].data)
        bm.free()


def bar(skin, side, path, profile, tag):
    """Sweep a closed section (across, height) along a line on the hull chart."""
    loops = []
    for i, (x, u) in enumerate(path):
        run = F(*path[min(i+1, len(path)-1)], side)-F(*path[max(0, i-1)], side)
        n = normal(x, u, side)
        across = n.cross(run).normalized()
        loops.append([F(x, u, side)+across*a+n*h for a, h in profile])
    skin.strip(loops, [tag]*(len(loops)-1), cap=True)


def window_frames(group):
    """Machined caps over the round glazing splines, and the flange that clamps the glass."""
    skin = drives.Skin()
    mats = dict(cap=finish('K / gunmetal'))
    flange = [(-.036, -.003), (.036, -.003), (.036, .018), (.030, .024), (-.030, .024), (-.036, .018)]
    rim = .056
    # Stations close up toward the stem, where the two flanges meet.
    xs = [-13.4995+12.1395*(i/120)**2.2 for i in range(121)]
    for side in (-1, 1):
        for x in (-12.32, -10.06, -7.3, -4.56, -2.81):
            w, h = (.069, .069) if x == -7.3 else (.047, .047)
            cap = [(-w, -.004), (w, -.004), (w, h-.021), (w-.012, h-.005), (.014, h+.003),
                   (-.014, h+.003), (.012-w, h-.005), (-w, h-.021)]
            bar(skin, side, [(x+.21*sin((x+13.5)*.22)*t, 1+t) for t in (.03+.94*i/24 for i in range(25))],
                cap, 'cap')
        for edge, way in ((1, -1), (2, 1)):
            bar(skin, side, [(x, edge+way*reach(x, edge, way, side, rim)) for x in xs], flange, 'cap')
        # The ends stop below the round splines of the sill and the brow.
        x = -1.28+rim
        low, high = 1-reach(x, 1, -1, side, .045), 2+reach(x, 2, 1, side, .045)
        bar(skin, side, [(x, low+(high-low)*i/44) for i in range(45)], flange, 'cap')
    skin.finish('Glazing frames', group, mats)
    # The caps replace the round spines, which stood 26 mm further out.
    for ob in list(group.objects):
        if ob.name.startswith('Anodized spine') and ob.data.splines[0].points[0].co.x < -2:
            bpy.data.objects.remove(ob, do_unlink=True)


class Fitted(source.Parts):
    """New pieces on a body that already exists."""
    def __init__(self, name, mats):
        body = bpy.data.objects[name]
        super().__init__(body.users_collection[0], mats, name)
        bpy.data.objects.remove(self.parent)
        self.parent = body


def entry(mats):
    """Coaming around the wind shutters and screwed covers over their pockets."""
    case = Fitted('Shutter case', mats)
    for sign in (-1, 1):
        def panel(name, finish, points, lo, hi, bevel):
            case.prism(name, finish, [(z, sign*x) for x, z in points], lo, hi, axis=1, bevel=bevel)
        panel('Entry coaming', 'liner', [(.001, 4.385), (.689, 4.385), (1.034, 4.040), (1.034, 1.045),
              (1.104, 1.045), (1.104, 4.069), (.733, 4.440), (.001, 4.440)], 4.656, 4.682, .006)
        for z in (1.15, 1.72, 2.29, 2.86, 3.43, 3.93):
            case.rod('Coaming studs', 'graphite', (sign*1.069, 4.680, z), (sign*1.069, 4.686, z), .012, 6, .001)
        panel('Livery lap', 'rubber', [(1.103, 3.157), (1.586, 3.157), (1.586, 3.173), (1.103, 3.173)],
              4.656, 4.6645, .001)
        for finish, lo, hi in (('belly', 1.085, 1.430), ('belly', 2.030, 3.125), ('shell', 3.205, 3.535),
                               ('shell', 3.755, 4.310)):
            l, r, c = 1.138, 1.556, .045
            panel('Pocket cover', finish, [(l+c, lo), (r-c, lo), (r, lo+c), (r, hi-c), (r-c, hi),
                  (l+c, hi), (l, hi-c), (l, lo+c)], 4.656, 4.670, .004)
            for x in (l+.050, r-.050):
                for z in (lo+.050, hi-.050):
                    case.rod('Cover screws', 'graphite', (sign*x, 4.669, z), (sign*x, 4.672, z), .011, 12)
    case.link()
    # The curtain of the door pocket ends 22 mm below its track. Its lip closes
    # the line of sight from the lobby into the wing.
    tracks = Fitted('Pressure tracks', mats)
    tracks.box('Pocket lip', 'rubber', .956, 2.604, 2.6372, 2.6408, 4.268, 4.300)
    tracks.link()


def railings(mats, rig):
    """A stanchion at each side of the fold and a knee rail between the posts.

    The posts lean toward the landing when the flight folds, so the outer one
    stands further from the fold and stays inside its own half of the rail.
    """
    for flight, reach, end in (('Inner', -.17, 4.332), ('Outer', .58, 6.779)):
        steps = Fitted(flight+' flight', mats)
        y, z = rig['at'](rig['split']+reach, 0)
        for side, name in ((1, 'aft'), (-1, 'fore')):
            rail, x = Fitted(f'{flight} {name} rail', mats), side*.856
            steps.rod('Rail boots', 'graphite', (x, y, z-.072), (x, y, z+.021), .036, 28, .0035)
            rail.rod('Rail collars', 'edge', (x, y, z+.0215), (x, y, z+.048), .028, 28, .003)
            rail.rod('Grab rails', 'rail', (x, y, z+.046), (x, y, z+.918), .017, 24)
            foot = source.DECK-(end-source.LANDING)*source.RISE/source.RUN
            rail.rod('Knee rail', 'rail', (x, y, z+.47), (x, end, foot+.47), .013, 20)
            rail.link()
        steps.link()


def nacelles(group):
    """Clamp bands on the cowl joints and heat tiles around the twin outlets.

    They join the thrust objects. The game moves and dents an engine by that name.
    """
    half = drives.half_outline()
    outline = half[:-1]+[(-u, -v) for u, v in half[:-1]]
    n = len(outline)
    mats = dict(band=finish('Kestrel  /  Drive  /  Smoked pearl'), tile=finish('Kestrel  /  Drive  /  Satin titanium'))

    def rim(k):
        i = math.floor(k)
        a, b = outline[i % n], outline[(i+1) % n]
        return [p+(q-p)*(k-i) for p, q in zip(a, b)]
    for label in ('Starboard', 'Port'):
        skin = drives.Skin()
        for x in (10.12, 11.93):
            ring = [[drives.surface(x+d, u, v, sink) for u, v in outline] for d, sink in (
                (-.042, .014), (-.042, -.010), (-.034, -.016), (.034, -.016), (.042, -.010), (.042, .014))]
            skin.strip(ring+ring[:1], ['band']*len(ring))
        count = 26
        for i in range(count):
            a, b = n*i/count+.35, n*(i+1)/count-.35
            section = [(13.032, .003), (13.032, -.010), (13.040, -.016), (13.288, -.016), (13.296, -.010), (13.296, .003)]
            skin.strip([[drives.surface(x, *rim(a+(b-a)*j/8), sink) for x, sink in section] for j in range(9)],
                       ['tile']*8, cap=True)
        body = bpy.data.objects[label+'  /  Twin fixed thrust'].data
        trim = skin.finish(label+' trim', group, mats)
        slots = [body.materials.find(m.name) for m in trim.data.materials]
        bm = bmesh.new()
        bm.from_mesh(body)
        first = len(bm.faces)
        bm.from_mesh(trim.data)
        bm.faces.ensure_lookup_table()
        for face in bm.faces[first:]:
            face.material_index = slots[face.material_index]
        bm.to_mesh(body)
        bm.free()
        bpy.data.objects.remove(trim)


def prepare():
    rig = runpy.run_path(str(Path(__file__).with_name('boarding.py')))
    mats = {k: finish('Entry  /  '+v) for k, v in dict(liner='Titanium lining', edge='Nickel edge guard',
            rail='Brushed rail', graphite='Anodized frame', rubber='Weather seal').items()}
    mats.update(shell=finish('K / opaline titanium'), belly=finish('K / ablation shield'))
    skin, keel, glazing, cowls = (bpy.data.collections[k] for k in (
        'Upper aeroshell', 'Lower monocoque', 'Observation glazing', 'Engine cowls'))
    stock = {ob.name for c in (skin, glazing) for ob in c.objects}
    cladding(skin, keel)
    window_frames(glazing)
    # The hull chart is the design. The game ship has a higher roof over the helm.
    bpy.context.view_layer.update()
    helm = runpy.run_path(str(Path(__file__).with_name('helm.py')))
    helm['fair']([ob for c in (skin, glazing) for ob in c.objects if ob.name not in stock])
    seats(skin, keel)
    entry(mats)
    railings(mats, rig)
    nacelles(cowls)
