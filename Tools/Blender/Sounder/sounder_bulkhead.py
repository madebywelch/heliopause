"""Sounder's through passage and starboard reactor cradle, in deck metres."""
from math import cos, pi, sin

import numpy as np
import loft
from loft import V, X, Y, Z
from shipcut import crop

FRAME = "Sounder / Engineering passage"
CRADLE = "Sounder / Engineering cradle"
FORWARD, AFT = -9.298, -9.534
AXIS = -11.12
COMPRESSORS = ('Port   /   induction compressor','Starboard   /   induction compressor')


def adapt(key, vertices, faces):
    """Relocate complete connected solids, leaving adjacent cabinetry alone."""
    _, name, _, _ = key
    # The axial units discharge into the new cargo room. Replace all of each
    # assembly, including its original rails and cut coolant runs.
    if name in COMPRESSORS:
        return vertices, faces[:0]
    if name == "Aft pressure casing   /   thermal core":
        # Kestrel's louvres are batched with the structural liner. The
        # transverse drives need a continuous mounting face behind the header.
        x,y,z = vertices[:,:3].T
        vent = (abs(x)>1.95)&(abs(x)<1.989)&(y>1.47)&(y<1.83)&(z>-9.54)
        if not vent.any():
            return None
        if np.any(vent[faces].any(axis=1) != vent[faces].all(axis=1)):
            raise ValueError("A ventilation fin shares an edge with the pressure liner")
        return crop(vertices, faces[~vent[faces[:,0]]])
    reactor = name == "Reactor   /   shield and bus"
    if name == "Kestrel joinery":
        # Cradles run under the axial units. Retire them with the units.
        # The overhead liner also spans the cut. Neither it nor the cradles
        # belong to the display on the centreline of the pressure casing.
        x,y,z = vertices[:,:3].T
        cradle = (z < -6.2) & (abs(x) > 1) & (y < .9)
        if cradle.any():
            if np.any(cradle[faces].any(axis=1) != cradle[faces].all(axis=1)):
                raise ValueError("A drive cradle shares an edge with the cabin")
            return crop(vertices,faces[~cradle[faces[:,0]]])
        mask = (z < -9) & (abs(x) < .4) & (y < 1.3)
        if not mask.any():
            return None
        if np.any(mask[faces].any(axis=1) != mask[faces].all(axis=1)):
            raise ValueError("Drive panel shares an edge with the cabin")
    elif reactor or name == "Kestrel moving Isolator":
        mask = slice(None)
    else:
        return None
    moved = vertices.copy()
    x, y, z, nx, ny, nz = vertices[mask].T
    if reactor:
        # Shorten the two straight copper feeds, moving their round sockets
        # intact. Leave all bends and shield tessellation untouched.
        x = x - np.where(abs(x) > 1.4, np.sign(x)*.258, 0)
    # Same rigid frame as Engineering.UseVessel in the interaction rig.
    moved[mask] = np.column_stack((-z-7.515, y+.04, x+AXIS, -nz, ny, nx))
    return crop(moved,faces) if name == "Kestrel joinery" else (moved,faces)


def arch(d, z):
    # Left and right jambs share a tangent with the curved crown. The
    # sill is separate because the tread drops 28 mm into the cargo bay.
    r = .14+d
    side = [(r+.61, .012)]
    for i in range(13):
        a = i*pi/24
        side.append((.61+r*cos(a), 1.838+r*sin(a)))
    return [V((s*x, y, z)) for s in (1,-1) for x,y in (side if s>0 else reversed(side))]


def jamb(z):
    side = [(2.19,.012)]
    for i in range(13):
        side.append((2.19-1.58*max(0,i-6)/6, 1.838+.822*min(6,i)/6))
    return [V((s*x,y,z)) for s in (1,-1) for x,y in (side if s>0 else reversed(side))]


def passage():
    for face,z in ((Z,FORWARD),(-Z,AFT)):
        loft.sheet(FRAME,loft.graphite,[arch(.064,z),jamb(z)],face)
    # Interlocking clamp ring, recessed gasket, then the pressure liner.
    def strip(finish,*samples):
        loft.sheet(FRAME,finish,[arch(*sample) for sample in samples])
    strip(loft.steel,(.064,FORWARD),(.061,-9.284),(.051,-9.278),
          (.015,-9.278),(.004,-9.285),(0,-9.296),(0,-9.323))
    strip(loft.seal,(0,-9.323),(.008,-9.327),(.008,-9.338),(0,-9.341))
    strip(loft.enamel,(0,-9.341),(0,-9.490))
    strip(loft.seal,(0,-9.490),(.008,-9.493),(.008,-9.505),(0,-9.509))
    strip(loft.steel,(0,-9.509),(0,-9.53),(.004,-9.542),(.016,-9.548),
          (.052,-9.548),(.062,-9.543),(.064,AFT))
    # Form the two cargo-side webs with recessed pressed fields.
    def rear(x,y,h):
        return V((x,y,AFT-h))
    for sign in (-1,1):
        bounds = (.91,2.11,.104,2.53) if sign>0 else (-2.11,-.91,.104,2.53)
        loft.trim(FRAME,loft.slate,rear,bounds,.143,
                  [(0,-.002),(.009,.009),(.024,.012),(.059,.012),(.072,.006)],-Z,True)
        loft.bolts(FRAME,lambda x,y,h:rear(x,y,h+.012),
                   [(sign*x,y) for x in (.949,2.071) for y in (.25,1.31,2.38)],.014)
        loft.pipe(FRAME,loft.lamp,[V((sign*.752,.14,z)) for z in (-9.311,-9.518)],.008,12)
    loft.trim(FRAME,loft.slate,rear,(-.83,.83,2.139,2.53),.132,
              [(0,-.002),(.013,.009),(.041,.009),(.055,.004)],-Z,True)
    # A single continuous walking surface between two stainless edge strips.
    for left,right,finish in ((-.754,-.68,loft.steel),(-.68,.68,loft.graphite),(.68,.754,loft.steel)):
        loft.sheet(FRAME,finish,[[V((x,y,z)) for x in (left,right)] for y,z in
                   ((.048,-9.298),(.020,-9.55))],Y)


def cradle():
    def wall(z,y,h):
        return V((2.181-h,y,z))
    loft.trim(CRADLE,loft.graphite,wall,(AXIS-1.065,AXIS+1.065,.039,2.12),.48,
              [(0,-.002),(.009,.013),(.033,.021),(.052,.013)],-X,True)
    loft.bolts(CRADLE,lambda z,y,h:wall(z,y,h+.021),
               [(AXIS+s*1.035,y) for s in (-1,1) for y in (.53,1.07,1.61)],.017)
    for sign in (-1,1):
        for reach,height,x in ((1.279,1.770,1.921),(1.421,1.892,2.064)):
            z = AXIS+sign*reach
            loft.pipe(CRADLE,loft.steel,[V((x,height,z)),V((2.182,height,z))],.046,24)
            loft.pipe(CRADLE,loft.slate,[V((2.146,height,z)),V((2.183,height,z))],.086,24)


def build():
    passage()
    cradle()
