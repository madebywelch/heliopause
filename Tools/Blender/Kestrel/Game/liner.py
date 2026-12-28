"""Form the salon window returns and scribe the fitted cabinets to the canopy."""
from math import cos, pi, sin
import bpy
import bmesh
from interior import DECK, Fixture, V, width, Z


def blend(x, a, b):
    t = max(0, min((x-a)/(b-a), 1))
    return t*t*(3-2*t)


def loft(f, rows, finishes, reverse=False):
    """Sweep a sequence of open profiles. Keep grain continuous around each bend."""
    first = len(f.points)
    n = len(finishes)+1
    for i, row in enumerate(rows):
        assert len(row) == n
        f.points.extend(row)
        if i:
            for k, mat in enumerate(finishes):
                a = first+(i-1)*n+k
                face = (a, a+1, a+1+n, a+n)
                f.face(face[::-1] if reverse else face, mat)


def junction(f, side, name, section, joins, reverse):
    # Pattern the splice off the terminal ring of the installed forward trim.
    # Match flats to flats and finish the different bead counts with fans.
    vertices = bpy.data.objects['Bridge | '+name].data.vertices
    n = len(joins)
    a = len(f.points)
    f.points.extend(v.co.copy() for v in (vertices[:n] if side < 0 else vertices[-n:]))
    b = len(f.points)
    f.points.extend(section)
    i = j = 0
    for k, target in enumerate(joins):
        if k > i:
            face = (a+i,a+k,b+j)
            f.face(face[::-1] if reverse else face, 'Smoked')
        while j < target:
            face = (a+k,b+j+1,b+j)
            f.face(face[::-1] if reverse else face, 'Smoked')
            j += 1
        i = k


def window(f, side):
    # Use the actual lower rabbet, elliptical aft turn and upper rabbet of
    # the glass. The lift swept into the forward windshield ends before here.
    quartz = bpy.data.objects['Panoramic quartz / wrap']
    vertices = quartz.data.vertices
    n = 35
    rim = [V((v.co.x, side*abs(v.co.y), v.co.z-DECK)) for v in vertices]
    start = next(i for i in range(n, len(rim), n) if rim[i].x > -5.48)
    bottom, top, bend = rim[start::n], rim[start+n-1::n], rim[-n:]

    def lower(x):
        u = blend(x, -5.55, -3.15)
        y = 3.34-.026*u
        if side < 0:
            y += .161*blend(x,-2.08,-1.28)
        return V((x, side*y, .208+.736*u))

    def upper(x):
        return V((x, side*.877*width(x), 2.1055-.011*(x+5.35)**2))

    # A radiused inner eyebrow blends the tapered reveal into the ceiling.
    # The rear arc has the same parameterization as the glass rim, but sits
    # inside the seat back and the upper storage at a shallower angle.
    sill = [lower(p.x) for p in bottom]
    brow = [upper(p.x) for p in top]
    rear = []
    for p in bend:
        t = (p.z-bend[0].z)/(bend[-1].z-bend[0].z)
        q = sill[-1].lerp(brow[-1], t)
        q.x += .84*(p.x-bend[0].x)
        rear.append(q)
    lip = sill[:-1]+rear+brow[-2::-1]
    seal = bottom[:-1]+bend+top[-2::-1]
    rows = []
    for i, (a, b) in enumerate(zip(lip, seal)):
        along = lip[min(i+1, len(lip)-1)]-lip[max(i-1, 0)]
        inward = V((-along.z, 0, along.x)).normalized()
        # The visible black compression strip lands inside the structural bead.
        out = V((0, side, 0))
        end = b-out*.041
        step = a+out*.032+inward*.032
        rows.append([a, a+inward*.014, step-out*.014-inward*.004, step,
                     step+out*.008, step+out*.015, step.lerp(end,.82),
                     step.lerp(end,.86), end])
    loft(f, rows, ['Smoked']*4+['Bronze','Smoked','Pewter','Ebony'], side > 0)

    # Close the area behind the settee all the way to the aft structural arch.
    # No exposed outer shell or open space under the window capping.
    aft = 1.30
    lower_rows = []
    for p in sill+[V((aft, sill[-1].y, sill[-1].z))]:
        x, y, z = p
        lower_rows.append([(x,y,.015), (x,y,.077), (x,y,.084), (x,y,z-.045),
                           (x,y,z-.034), (x,y,z-.029), p])
    loft(f, lower_rows, ['Ebony','Bronze','Walnut','Ebony','Bronze','Smoked'], side > 0)
    junction(f, side, 'Coaming and perimeter drain', lower_rows[0][:-1]+rows[0],
             (0,1,1,1,2,2,3,3,4,5,6,7,8,9,12,13,13,14), side > 0)
    junction(f, side, 'Canopy welt', rows[-1], (0,2,4,5,7,8), side < 0)
    # Close the narrow sightline into the shell between the outer cove
    # extrusion and the upholstery seams, including the forward splice.
    welt = bpy.data.objects['Bridge | Canopy welt'].data.vertices
    lip_start = welt[0 if side < 0 else -6].co.copy()
    # Scribe the entire aft wall to the falling roof, keeping the vertical
    # timber joint continuous from the aft end of the window to the bulkhead.
    wall = []
    for p in rear:
        row = []
        t = blend(p.z,1.475,brow[-1].z)
        for x in run(p.x, aft):
            # Leave clearance for the outer locker to swing along the wall.
            offset = blend(x,-.55,.53)*(1-t)*(sill[-1].y-p.y) if side < 0 else 0
            cut = canopy(x,brow[-1].y)-brow[-1].z
            row.append((x,p.y+offset,p.z+t*cut*blend(x,p.x,p.x+.26)))
        wall.append(row)
    loft(f, wall, ['Headlining']*24, side < 0)
    # Continue the return over the rear arc while the wall blends into the
    # ceiling. Stopping at the end of the pane leaves a slit under the cove.
    rail = [lip_start]+brow[:-1]+[V(p) for p in wall[-1]]
    loft(f, [[p, p+.062*Z] for p in rail], ['Smoked'], side > 0)


def canopy(x, y):
    # Same cubic transverse section as interior.canopy. Lap the concealed
    # end by 8 mm into the canopy substrate across its upholstery seams.
    center = 2.769-.014*(x+4.09)**2
    edge = 2.115-.011*(x+5.35)**2
    return center+(edge-center)*abs(y/(.88*width(x)))**3+.015


def run(a, b, n=24):
    return [a+(b-a)*i/n for i in range(n+1)]


def cabinets(f):
    def crown(path, base, reverse=False):
        sections = []
        for x, y in path:
            height = canopy(x,y)
            sections.append([(x,y,base), (x,y,base+.019), (x,y,base+.026),
                             (x,y,height)])
        loft(f, sections, ['Ebony','Bronze','Walnut'], reverse)

    # The face above the cool store wraps around its inboard end. A narrow
    # return beside the worktop closes the void behind the last top locker.
    front = [(.351,y) for y in run(2.86,1.39)]
    front += [(.446-.095*cos(t),1.39-.095*sin(t)) for t in run(0,pi/2,12)[1:]]
    front += [(x,1.295) for x in run(.446,1.254)[1:]]
    crown(front, 1.937, True)
    f.panel((.338,2.875,.98),(.015,.790,1.92),'Walnut',.007,.003)
    f.panel((.350,2.478,.98),(.042,.012,1.92),'Smoked',.006,.002)
    # Follow the ceiling until it intersects the cupboard roof.
    crown([(x,2.854) for x in run(-1.854,.353)], 1.879, True)
    crown([(-1.854,y) for y in run(2.854,3.21)], 1.879)
    # Finish the sideboard below its shallow overhead locker. The top and
    # bottom rails cover the drawer runner space while leaving a 5 mm reveal.
    for z, h in ((.064,.072),(.853,.062)):
        f.panel((.558,-2.353,z),(.068,2.096,h),'Walnut',.013,.004)
    front = [(.717,y) for y in run(-3.49,-1.416)]
    front += [(.806-.089*cos(t),-1.416+.089*sin(t)) for t in run(0,pi/2,12)[1:]]
    front += [(x,-1.327) for x in run(.806,1.254)[1:]]
    crown(front, 1.493)


def coves(f):
    # Cast new channels from the as-built diffuser centerlines. Shorten the
    # cross lights before the feed rails and seat each feed in the cabinetry.
    ob = bpy.data.objects['Salon | Tensioned canopy and indirect cove']
    mesh = bmesh.new()
    mesh.from_mesh(ob.data)
    cove = ob.data.materials.find("Kestrel cabin | Cove")
    old = []
    for face in mesh.faces:
        if face.material_index != cove or face.verts[0].tag:
            continue
        rail = [face.verts[0]]
        rail[0].tag = True
        for point in rail:
            for edge in point.link_edges:
                other = edge.other_vert(point)
                if not other.tag:
                    other.tag = True
                    rail.append(other)
        old.extend(rail)
        rail.sort(key=lambda v: v.index)
        # Source cross lights have eight-sided rings and feeds have ten.
        n = 8 if len(rail) == 184 else 10
        path = [sum((v.co for v in rail[i:i+n]), V())/n for i in range(0,len(rail),n)]
        if len(path) == 23:
            x = path[0].x
            path = [p for p in path if abs(p.y) < .61*.88*width(x)]
            f.rod(path,.010,'Cove')
        elif len(path) == 91:
            outer = abs(path[-1].y) > 2.9
            end = .717 if path[-1].y < 0 else (-1.854 if outer else .351)
            i = next(i for i,p in enumerate(path) if p.x > end)
            a, b = path[i-1:i+1]
            def stop(offset):
                return a.lerp(b,(end-offset-a.x)/(b.x-a.x))
            path = [p for p in path[:i] if p.x < end-.06]
            if not outer:
                f.rod([p+.016*Z for p in path+[stop(.012)]],.021,'Smoked')
            f.rod(path+[stop(.034)],.009 if outer else .010,'Cove')
            f.rod([stop(.044),stop(.039),stop(.035),stop(-.002)],
                  [.011,.016,.017,.017],'Bronze')
        else:
            raise ValueError(f"Unexpected canopy diffuser sweep {len(rail)}")
    bmesh.ops.delete(mesh, geom=old, context='VERTS')
    mesh.to_mesh(ob.data)
    mesh.free()


def prepare():
    f = Fixture('Salon | Pressure lining', bpy.data.collections['Salon'])
    for side in (-1,1):
        window(f, side)
    cabinets(f)
    coves(f)
    f.flush()
