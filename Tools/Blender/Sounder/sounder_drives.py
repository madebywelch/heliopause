"""Transverse drive power and coolant connections for the freight hull.

The two fixed bells on each side sit outboard of the cargo tunnel. Keep
their induction stages on the same side of the pressure vessel and pass
each bus through the liner, never through the loading bulkhead.
"""
from math import cos, pi, sin, tau

from engineering import Part
import loft

IRON = "Kestrel  /  Black anodic oxide"
STEEL = "Kestrel  /  Satin titanium"
COPPER = "Kestrel  /  Annealed copper"
BRASS = "Kestrel  /  Brushed warm alloy"
COVER = "Kestrel  /  Bone porcelain"
PETROL = "Kestrel  /  Deep marine lacquer"
RUBBER = "Kestrel  /  Nitrile"

STATIONS = (-6.846, -8.446)
HEIGHT = 1.034


def bed(p):
    # The cradle shares the original compressor walk envelope. Anchor the
    # crash rail into its front sill rather than terminating it at a wall.
    p.panel((1.456,.134,-7.646),(1.062,.268,3.19),IRON,.117,.016)
    p.panel((1.456,.28,-7.646),(1.075,.046,3.21),STEEL,.123,.009)
    for a in STATIONS:
        p.panel((.926,.142,a),(.042,.186,1.404),PETROL,.046,.008,0)
        for z in (a-.643,a+.643):
            p.disc((.898,.142,z),0,.024,.019,STEEL,.002,8)
        for j in range(15):
            p.panel((.902,.14,a+.075*(j-7)),(.008,.105,.027),RUBBER,.012,.002,0,n=2)
    rail = .885
    p.pipe([(rail,.061,-6.135),(rail,.624,-6.135),(rail,.624,-9.157),(rail,.061,-9.157)],
           .027,STEEL,.144,20)
    for a in (-6.135,-7.646,-9.157):
        if a == -7.646:
            p.pipe([(rail,.061,a),(rail,.624,a)],.027,STEEL)
        p.panel((.933,.145,a),(.179,.184,.135),IRON,.032,.006,0)
        p.disc((rail,.261,a),1,.045,.065,BRASS,.006,20)
        p.disc((rail,.209,a),1,.056,.045,STEEL,.004,24)


def mounts(p,z):
    # Two saddles tie the rotor casing to each floor beam. The flanged
    # annular socket at the other end lands flush on the side pressure liner.
    for x in (1.218,1.802):
        p.panel((x,.33,z),(.207,.065,.894),PETROL,.045,.01)
        p.panel((x,.46,z),(.15,.203,.526),IRON,.038,.008,0)
        p.arc(x,HEIGHT,z,.452,.524,pi-.92,pi+.92,.144,STEEL,32)
        for s in (-1,1):
            p.disc((x,.371,z+s*.381),1,.036,.028,STEEL,.004,6)
    p.panel((1.974,HEIGHT,z),(.069,1.17,1.201),IRON,.139,.012,0)
    p.disc((1.923,HEIGHT,z),0,.545,.049,STEEL,.008,72)
    for k in range(12):
        t=tau*k/12
        p.disc((1.891,HEIGHT+.506*cos(t),z+.506*sin(t)),0,.017,.022,IRON,.003,6)


def induction(p,z):
    mounts(p,z)
    y = HEIGHT
    # An enclosed core, exposed cooling fins and a ceramic service cover.
    # Leave the top of the jacket clear for the hydraulic couplings.
    p.turn((0,y,z),0,[(1.006,.29),(1.038,.401),(1.081,.427),(1.254,.451),
                      (1.27,.419),(1.737,.419),(1.78,.445),(1.92,.451)],IRON,72)
    for x,r,d,m in ((1.141,.478,.098,PETROL),(1.222,.466,.068,BRASS),
                    (1.36,.449,.203,STEEL),(1.776,.463,.058,STEEL),(1.857,.471,.096,PETROL)):
        p.disc((x,y,z),0,r,d,m,.006,72)
    for i in range(8):
        p.disc((1.491+i*.033,y,z),0,.452,.02,COPPER,.003,72,.416)
    for start,end in ((.61,2.24),(-2.24,-.61)):
        p.arc(1.35,y,z,.442,.484,start,end,.29,COVER,40)
        p.arc(1.349,y,z,.482,.488,start+.064,start+.102,.27,STEEL,5)

    # Split cap runs around a recessed end bearing. Its retaining bolts
    # sit on the continuous flange, clear of the annular ventilation slots.
    p.disc((1.082,y,z),0,.482,.046,STEEL,.008,80,.324)
    p.disc((1.048,y,z),0,.446,.044,IRON,.005,80,.329)
    p.disc((1.025,y,z),0,.369,.033,BRASS,.004,80,.314)
    p.disc((1.013,y,z),0,.31,.026,RUBBER,.004,80)
    for i in range(12):
        t=tau*i/12
        p.disc((1.023,y+.408*cos(t),z+.408*sin(t)),0,.023,.013,STEEL,.002,8)
        p.disc((1.015,y+.408*cos(t),z+.408*sin(t)),0,.012,.007,RUBBER,.001,6)
    for i in range(6):
        t=tau*i/6
        p.arc(1.001,y,z,.194,.305,t-.193,t+.193,.032,COVER,16)
        p.disc((.984,y+.259*cos(t),z+.259*sin(t)),0,.019,.008,IRON,.001,12)
        p.disc((.979,y+.259*cos(t),z+.259*sin(t)),0,.011,.006,BRASS,.001,6)
        # A fin pack between each pair of insulated retaining lugs.
        for k in range(5):
            a=t+pi/6+(k-2)*.111
            p.arc(1.006,y,z,.201,.301,a-.032,a+.032,.019,COPPER,3)
    p.turn((0,y,z),0,[(.953,.112),(.956,.149),(.961,.158),(.997,.198),(1.013,.201)],PETROL,64)
    p.disc((.952,y,z),0,.124,.022,STEEL,.004,64,.066)
    p.disc((.952,y,z),0,.068,.026,IRON,.004,48,.031)
    p.disc((.953,y,z),0,.029,.01,BRASS,.002,6)
    for i in range(6):
        t=tau*(i+.5)/6
        p.disc((.94,y+.097*cos(t),z+.097*sin(t)),0,.009,.006,RUBBER,.001,8)


def coolant(p):
    # Feed and return land on separate ports along a common outboard header.
    # Terminate the ends inside the bay, clear of both sliding doors.
    p.panel((1.967,1.693,-7.646),(.059,.466,3.236),IRON,.041,.006,0)
    p.panel((1.929,1.77,-7.646),(.168,.269,3.092),PETROL,.068,.013,0)
    for a in (-6.178,-7.646,-9.114):
        p.panel((1.91,1.77,a),(.192,.296,.088),STEEL,.045,.008,2)
        p.disc((1.806,1.771,a),0,.024,.028,IRON,.003,8)
    for center in STATIONS:
        for s,material in ((-1,COPPER),(1,STEEL)):
            z = center+s*.144
            p.pipe([(1.35,1.417,z),(1.35,1.77,z),(1.894,1.77,z)],.044,material,.168,24)
            p.disc((1.35,1.475,z),1,.072,.091,IRON,.008,36)
            p.disc((1.35,1.531,z),1,.056,.031,BRASS,.004,28)
            p.disc((1.85,1.77,z),0,.086,.079,STEEL,.006,36)
            p.disc((1.79,1.77,z),0,.063,.051,IRON,.008,32)
            p.disc((1.746,1.77,z),0,.053,.05,BRASS,.003,28)


def build():
    # Kestrel's fitting tools operate on arbitrary local axes. Lay out one
    # bank in flight coordinates, then reverse the port winding on reflection.
    bank = Part("Sounder / Engineering drive bank",None)
    bed(bank)
    for z in STATIONS:
        induction(bank,z)
    coolant(bank)
    for side in (-1,1):
        indices = {}
        for face,finish in zip(bank.faces,bank.mat):
            vertices,faces = loft.parts[bank.name,bank.keys[finish]]
            section=[]
            for i in face:
                if i not in indices:
                    x,y,z = bank.vertices[i]
                    indices[i] = len(vertices)
                    vertices.append(loft.V((side*x,y,z)))
                section.append(indices[i])
            faces.append(section if side>0 else section[::-1])
