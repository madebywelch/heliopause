"""Windowed pressure doors. Slide in the original Kestrel cassettes."""
from math import cos, sin, pi
import bpy
import boarding


def cabin(name):
    return bpy.data.materials['Kestrel  /  '+name]


steel=cabin('Satin titanium')
graphite=bpy.data.materials['Entry  /  Anodized frame']
nickel=bpy.data.materials['Entry  /  Nickel edge guard']
marine=cabin('Deep marine lacquer')
enamel=cabin('Warm enamel')
glass=cabin('Low iron privacy screen')
rubber=cabin('Nitrile')
bronze=cabin('Brushed warm alloy')

def outline(l, r, b, t, cut, radius, inset=0):
    """A milled octagon. Two tangent bends and one flat at each corner."""
    x, y = (r+l)/2, (t+b)/2
    w, h = (r-l)/2-radius, (t-b)/2-radius
    assert min(w, h) > cut and radius > inset
    for corner, (dx, dy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        for arc in range(2):
            trim = (corner+arc) % 2
            ox = x+dx*(w-trim*cut)
            oy = y+dy*(h-(1-trim)*cut)
            for j in range(7):
                angle = (2*corner+arc+j/6)*pi/4
                yield ox+(radius-inset)*cos(angle), oy+(radius-inset)*sin(angle)


class Leaf(boarding.Parts):
    """One mesh for all finishes of a rigid leaf, in (span, depth, height)."""
    def __init__(self, obj, side=0):
        self.obj = obj
        self.side = side
        self.vertices = []
        self.faces = []
        self.slots = []
        self.materials = []
        self.smooth = []

    def add(self, key, points, faces, smooth=0):
        # Cabin pressure lock faces aft, boarding hatch faces inboard.
        offset = len(self.vertices)
        if self.side:
            self.vertices.extend((5.573+d, self.side*u, z) for u,d,z in points)
        else:
            pivot = self.obj.parent.location.z - boarding.DECK
            self.vertices.extend((u,d,z-pivot) for u,d,z in points)
        mat = key[1]
        if mat not in self.materials:
            self.materials.append(mat)
        index = self.materials.index(mat)
        for i, face in enumerate(faces):
            order = reversed(face) if self.side == 1 else face
            self.faces.append(tuple(offset+j for j in order))
            self.slots.append(index)
            self.smooth.append(i<smooth)

    def finish(self):
        mesh = bpy.data.meshes.new(self.obj.name)
        mesh.from_pydata(self.vertices, [], self.faces)
        for mat in self.materials:
            mesh.materials.append(mat)
        mesh.polygons.foreach_set("material_index", self.slots)
        mesh.polygons.foreach_set("use_smooth", self.smooth)
        mesh.update()
        if mesh.validate():
            raise ValueError(f"Invalid faces in {self.obj.name}")
        self.obj.modifiers.clear()
        self.obj.data = mesh

    def band(self, shape, start, end, mat, inner=None):
        # Swept from the outside radius in toward the light opening.
        first = list(outline(*shape, start[1]))
        last = list(outline(*(inner or shape), end[1]))
        n = len(first)
        for s in (-1,1):
            points = [(x,s*d,z) for d,ring in ((start[0],first),(end[0],last)) for x,z in ring]
            faces = []
            for i in range(n):
                j = (i+1)%n
                f = (i,i+n,j+n,j)
                faces.append(f if s==1 else tuple(reversed(f)))
            self.add((None,mat),points,faces)

    def cap(self, mat, shape, depth, inset):
        for s in (-1,1):
            points = [(x,s*depth,z) for x,z in outline(*shape,inset)]
            order = tuple(range(len(points)))
            self.add((None,mat),points,[order[::-1] if s==1 else order])

    def plate(self, mat, shape, depth, proud, bevel):
        self.band(shape,(depth,0),(proud,bevel),mat)
        self.cap(mat,shape,proud,bevel)

    def stiffener(self, shape, depth):
        # Drawn in one sheet. The raised perimeter bead protects the inset
        # panel and both sides leave the cassette wipers clear.
        last=(depth,0)
        for step in ((.014,.005),(.023,.014),(.024,.018),(.024,.041),
                     (.023,.044),(.015,.061),(.014,.066)):
            self.band(shape,last,step,enamel)
            last=step
        self.cap(enamel,shape,*last)
        l,r,b,t,c,a=shape
        for s in (-1,1):
            for u in (l+.029,r-.029):
                for z in (b+c+a,t-c-a):
                    self.rod('',steel,(u,s*.024,z),(u,s*.025,z),.008,20)
                    self.rod('',graphite,(u,s*.025,z),(u,s*.0253,z),.0035,6)

    def aperture(self, shell, armor, port, base, skin):
        # Continuous inner and outer skins with a real opening through both.
        self.band(shell,(0,0),(base,0),steel)
        self.band(shell,(base,0),(base,0),graphite,armor)
        self.band(armor,(base,0),(.015,.009),steel)
        self.band(armor,(.015,.009),(.021,.019),skin)
        self.band(armor,(.021,.019),(.021,-.085),skin,port)
        self.band(port,(.021,-.085),(.012,-.070),skin)
        # The sight glass is trapped between a pair of gasketed retaining flanges.
        self.band(port,(.012,-.070),(.012,-.060),rubber)
        self.band(port,(.012,-.060),(.024,-.052),steel)
        self.band(port,(.024,-.052),(.026,-.049),nickel)
        self.band(port,(.026,-.049),(.026,-.019),steel)
        self.band(port,(.026,-.019),(.022,-.014),nickel)
        self.band(port,(.022,-.014),(.018,-.010),rubber)
        self.band(port,(.018,-.010),(.009,0),rubber)
        profile = [(z,u) for u,z in outline(*port)]
        self.prism('',glass,profile,-.009,.009,axis=1)
        l,r,b,t,c,a = port
        for s in (-1,1):
            for z in (b-.034,t+.034):
                for u in (l+a+c,(l+r)/2,r-a-c):
                    self.rod('',graphite,(u,s*.026,z),(u,s*.027,z),.011,20)
                    self.rod('',nickel,(u,s*.027,z),(u,s*.029,z),.008,6)
            for u in (l-.034,r+.034):
                z=(b+t)*.5
                self.rod('',graphite,(u,s*.026,z),(u,s*.027,z),.011,20)
                self.rod('',nickel,(u,s*.027,z),(u,s*.029,z),.008,6)


def bay(side):
    leaf=Leaf(bpy.data.objects[f'Kestrel moving Bay{int(side>0)}'],side)
    leaf.aperture((.006,.833,.049,2.016,.001,.003),
                  (.026,.797,1.205,1.966,.095,.049),
                  (.148,.675,1.366,1.803,.059,.077),.006,marine)
    leaf.box('',rubber,0,.006,-.016,.016,.049,2.016)
    leaf.stiffener((.199,.797,.266,1.197,.072,.086),.006)
    leaf.plate(steel,(.027,.797,.082,.254,.037,.033),.006,.021,.012)
    surround=(.031,.19,.716,1.192,.017,.053)
    leaf.band(surround,(.006,0),(.015,.006),steel)
    leaf.band(surround,(.015,.006),(.015,.013),bronze)
    leaf.band(surround,(.015,.013),(.008,.022),steel)
    leaf.cap(rubber,surround,.008,.022)
    leaf.plate(marine,(.031,.19,.266,.707,.043,.027),.006,.022,.011)
    # Tangent elbows terminate at the bronze sockets. Maximum depth including
    # the tube is 34 mm from the median plane, inside the 35 mm pocket.
    for s in (-1,1):
        for z in (.807,1.101):
            leaf.rod('',bronze,(.111,s*.008,z),(.111,s*.012,z),.024,32)
        leaf.bent_rail('',nickel,.111,[(s*.012,.807),(s*.026,.807),
                                      (s*.026,1.101),(s*.012,1.101)],.008,.012)
    leaf.finish()


def hatch():
    # Keep the shell pivot, leading stile, inset pull and rain sweep.
    group=bpy.data.objects['Aft leaf']
    for obj in list(group.children):
        if obj.name in ('Entry  /  Cladding','Entry  /  Shoe guard'):
            bpy.data.objects.remove(obj,do_unlink=True)
    leaf=Leaf(next(o for o in group.children if o.name=='Entry  /  Pressure web'))
    leaf.aperture((-.745,.942,.002,2.045,.001,.002),
                  (-.51,.926,1.114,2.012,.125,.07),
                  (-.346,.59,1.314,1.811,.114,.084),.0055,marine)
    leaf.stiffener((-.51,.926,.247,1.101,.095,.106),.0055)
    leaf.plate(steel,(-.51,.926,.034,.234,.051,.034),.0055,.023,.013)
    leaf.finish()


def prepare():
    bay(-1)
    bay(1)
    hatch()
