"""Kestrel. Four articulated long-stroke landing assemblies. SI units."""
import math
import bpy
from mathutils import Matrix, Vector as V

X, Y, Z = V((1,0,0)), V((0,1,0)), V((0,0,1))
MOUNTS = ((-8.1, 2.1, 1.57, -.68, .27), (8.7, 3.25, 1.86, .82, .52))


def finish(name, rgb, metallic, rough):
    mat = bpy.data.materials.new("Kestrel  /  Gear  /  " + name)
    mat.use_nodes = True
    mat.diffuse_color = (*rgb, 1)
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = mat.diffuse_color
    shader.inputs["Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = rough
    return mat


def palette():
    return dict(
        alloy=finish("Ceramic cladding", (.53,.515,.482), .43, .265),
        titanium=finish("Satin titanium", (.335,.319,.302), .78, .28),
        steel=finish("Forged steel", (.147,.144,.14), .84, .265),
        chrome=finish("Polished piston", (.665,.657,.634), .94, .145),
        graphite=finish("Anodized graphite", (.061,.064,.071), .78, .335),
        boot=finish("Bearing seals", (.013,.014,.017), .12, .49),
        cavity=finish("Socket lining", (.009,.010,.013), .37, .64),
        amber=finish("Hydraulic union", (.365,.196,.065), .73, .285),
    )


class Assembly:
    """The origin of each assembly is the socket centre. +u leads out
    along the rake, +v is the hinge axis, and +w follows the oleo."""
    def __init__(self, spec, side, collection, materials):
        x, y, z, dx, dy = spec
        self.col = collection
        self.mats = materials
        self.parts = []
        self.label = ("Forward" if x<0 else "Aft") + (" starboard" if side<0 else " port")
        self.root = self.link(self.label + "  /  undercarriage", None)
        self.root.empty_display_type = 'PLAIN_AXES'
        self.root.empty_display_size = .14
        self.root.location = (x, side*y, z)
        self.pad = V((dx, side*dy, -z))
        self.lower = self.pad + Z*.244
        self.upper = V((0,0,-.14))
        axis = self.upper - self.lower
        self.length = axis.length
        self.w = axis.normalized()
        self.u = V((dx, side*dy, 0)).normalized()
        self.v = Z.cross(self.u)
        self.n = self.v.cross(self.w)
        self.out = 1 if side*self.v.y > 0 else -1

    def link(self, name, data):
        obj = bpy.data.objects.new(name, data)
        self.col.objects.link(obj)
        if data is not None:
            self.parts.append(obj)
            obj.parent = self.root
        return obj

    def solid(self, name, points, faces, finish, bevel=0, smooth=0):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(points, [], faces)
        mesh.update()
        mesh.materials.append(self.mats[finish])
        obj = self.link(name, mesh)
        if smooth:
            for i, poly in enumerate(mesh.polygons):
                poly.use_smooth = i < smooth
        if bevel:
            edge = obj.modifiers.new('Edge radii', 'BEVEL')
            edge.width = bevel
            edge.segments = 3
            edge.limit_method = 'ANGLE'
            edge.angle_limit = .42
            edge.harden_normals = True
            obj.modifiers.new('Machined normals', 'WEIGHTED_NORMAL')
        return obj

    def rings(self, name, origin, axes, rings, material, bevel=0, smooth=False):
        """Closed sections specified counterclockwise, from -z to +z."""
        n = len(rings[0])
        last = n * (len(rings)-1)
        faces = []
        for row in range(0, last, n):
            for i in range(n):
                a, b = row+i, row+(i+1)%n
                faces.append((a,b,b+n,a+n))
        faces += [tuple(reversed(range(n))),tuple(range(last,last+n))]
        points = [p for ring in rings for p in ring]
        obj = self.solid(name,points,faces,material,bevel,last if smooth else 0)
        mat = Matrix(axes).transposed().to_4x4()
        mat.translation = origin
        obj.matrix_basis = mat
        return obj

    def shaft(self, name, a, b, radius, finish, bevel=.003, count=28):
        axis = b-a
        w = axis.normalized()
        u = (Z if abs(w.z)<.95 else Y).cross(w).normalized()
        v = w.cross(u)
        levels = (0, axis.length)
        rings = [[(radius*math.cos(i*math.tau/count),radius*math.sin(i*math.tau/count),h)
                  for i in range(count)] for h in levels]
        return self.rings(name, a, (u,v,w), rings, finish, bevel, count>8)

    def press(self, name, center, axes, profile, shapes, finish, bevel):
        # Sections are parallel to u/w. -v is the sweep direction.
        u,v,w = axes
        rings = [[(x*su,z*sw,h) for x,z in profile] for h,su,sw in shapes]
        return self.rings(name, center, (u,w,-v), rings, finish, bevel)

    def plate(self, name, center, axes, profile, half, finish, bevel=.005):
        return self.press(name, center, axes, profile, [(-half,1,1),(half,1,1)], finish, bevel)

    def pin(self, name, center, half, radius, outer=True):
        v = self.v
        self.shaft(name+"  /  inner race",center-v*half,center+v*half,radius,"steel",.005)
        for s in ((-1,1) if outer else (self.out,)):
            r = v*s
            base = center + r*half
            self.shaft(name+"  /  seal",base,base+r*.009,.84*radius,"boot",.002)
            self.shaft(name+"  /  thrust washer",base+r*.009,base+r*.016,.705*radius,"chrome",.0018)
            self.shaft(name+"  /  retention nut",base+r*.014,base+r*.028,.48*radius,"titanium",.002,6)
            self.shaft(name+"  /  hex recess",base+r*.026,base+r*.029,.245*radius,"graphite",0,6)

    def hose(self, name, points, radius=.011):
        data = bpy.data.curves.new(name,'CURVE')
        data.dimensions='3D'
        data.resolution_u=8
        data.bevel_depth=radius
        data.bevel_resolution=2
        data.use_fill_caps=True
        path=data.splines.new('BEZIER')
        path.bezier_points.add(len(points)-1)
        for point,co in zip(path.bezier_points,points):
            point.co=co
            point.handle_left_type='AUTO'
            point.handle_right_type='AUTO'
        data.materials.append(self.mats["boot"])
        self.link(name,data)

    def at(self, t, outward=0., across=0.):
        return self.lower+self.w*(self.length*t)+self.n*outward+self.v*across

    def widen(self, first, origin, axis):
        # Reinforce transverse sections without changing mounting heights.
        for obj in self.parts[first:]:
            local = obj.matrix_basis.to_3x3().inverted() @ axis
            for vertex in obj.data.vertices:
                vertex.co += .18*(vertex.co-local*vertex.co.dot(local))
            p = obj.location-origin
            obj.location += .18*(p-axis*p.dot(axis))
            obj.data.update()

    def footing(self):
        start = len(self.parts)
        u,v = self.u,self.v
        p = self.pad
        shoe = [(.629,-.241),(.629,.241),(.515,.378),(-.455,.378),(-.599,.218),
                (-.599,-.218),(-.455,-.378),(.515,-.378)]
        def shoe_layer(name, profile, material, bevel):
            rings = [[(x*scale,y*scale,h) for x,y in shoe] for scale,h in profile]
            self.rings(name,p,(u,v,Z),rings,material,bevel)
        shoe_layer("Landing tread",[(.983,0),(1,.017),(1,.046)],"boot",.005)
        shoe_layer("Crush perimeter",[(1,.046),(1,.068),(.976,.081)],"graphite",.004)
        shoe_layer("Sole casting",[(.968,.081),(.936,.121),(.889,.134)],"titanium",.008)
        shoe_layer("Expansion joint",[(.836,.134),(.836,.138)],"boot",.001)
        shoe_layer("Removable wear deck",[(.825,.138),(.804,.157)],"steel",.004)
        shoulder = [(-.32,.157),(.346,.157),(.286,.201),(.14,.349),(.036,.36),
                    (-.07,.349),(-.195,.234),(-.305,.202)]
        inlay = [(-.192,.178),(.211,.178),(.157,.218),(.064,.302),
                 (-.024,.311),(-.094,.256)]
        for side in (-1,1):
            self.plate("Foot trunnion",p+v*side*.175,(u,v,Z),shoulder,.054,"alloy",.014)
            self.plate("Rib relief",p+v*side*.229,(u,v,Z),inlay,.002,"steel",.001)
            for x in (-.339,.388):
                m = p+u*x+v*side*.238+Z*.157
                self.shaft("Pad anchor",m,m+Z*.009,.026,"graphite",.001,14)
                self.shaft("Pad bolt",m+Z*.009,m+Z*.019,.016,"chrome",.001,6)
            for x in (-.19,.176):
                self.plate("Perimeter drain",p+v*side*.368+u*x,(u,v,Z),
                    [(-.071,.081),(.071,.081),(.069,.115),(-.063,.115)],
                    .01,"graphite",.002)
        self.pin("Ankle",self.lower,.238,.086)
        lower = [(-.117,-.038),(-.083,-.102),(.057,-.102),(.116,-.044),(.107,.073),
                 (.072,.11),(-.075,.11),(-.111,.081)]
        self.plate("Swivel head",self.lower,(self.n,v,self.w),lower,.119,"steel",.015)

        self.widen(start, self.pad, Z)

    def socket(self):
        # Profile doubles back under the flange to form the shadowed well.
        def lip(name, profile, material):
            rings = [[(a*math.cos(i*math.tau/64),b*math.sin(i*math.tau/64),z)
                      for i in range(64)] for a,b,z in profile]
            return self.rings(name,V((0,0,0)),(X,Y,Z),rings,material,smooth=True)
        lip("Load spreading boss",[(.909,.514,-.009),(.916,.519,.006),(.841,.463,.120)],"graphite")
        lip("Socket tub",[(.795,.391,-.013),(.821,.415,.002)],"cavity")
        # An open annular rolled edge. Do not cap the return wall over the well.
        profile = [(.908,.517,.018),(.913,.52,-.009),(.873,.482,-.041),
                   (.822,.441,-.059),(.794,.407,-.057),(.781,.395,-.046),
                   (.775,.39,-.011)]
        points = [(a*math.cos(i*math.tau/64),-b*math.sin(i*math.tau/64),z)
                  for a,b,z in profile for i in range(64)]
        faces = []
        for j in range(len(profile)-1):
            for i in range(64):
                a,b = j*64+i,j*64+(i+1)%64
                faces.append((a,b,b+64,a+64))
        self.solid("Rolled fairing lip",points,faces,"titanium",smooth=len(faces))
        u,v = self.u,self.v
        cheeks = [(-.254,-.012),(-.213,-.082),(-.121,-.195),(-.051,-.227),(.058,-.227),
                  (.162,-.149),(.267,-.070),(.31,-.012)]
        for s in (-1,1):
            self.plate("Trunnion carrier",v*s*.244,(u,v,Z),cheeks,.049,"graphite",.014)
            self.shaft("Trunnion pinion",v*s*.24 - Z*.139 - u*.31,
                       v*s*.24 - Z*.139 - u*.117,.044,"titanium",.005)
        self.pin("Main trunnion",self.upper,.30,.109)
        for i in range(10):
            t=math.tau*i/10
            p=V((.839*math.cos(t),.449*math.sin(t),-.044))
            self.shaft("Countersunk socket screw",p-Z*.013,p+Z*.006,.018,"graphite",.001,16)

    def oleo(self):
        start = len(self.parts)
        def sleeve(name,a,b,r,finish,bevel):
            self.shaft(name,self.at(a),self.at(b),r,finish,bevel,44)
        sleeve("Ankle boot",.041,.118,.124,"graphite",.009)
        sleeve("Piston heel",.071,.133,.129,"titanium",.009)
        sleeve("Piston seating band",.121,.145,.114,"steel",.004)
        self.shoe.extend(self.parts[start:])
        sleeve("Hard chromed piston",.144,.536,.101,"chrome",.004)
        self.telescopes = [(self.parts[-1], .536-.144)]
        sleeve("Double wiper",.498,.538,.124,"boot",.004)
        sleeve("Lockring",.519,.566,.148,"titanium",.006)
        sleeve("Seal gland",.562,.599,.146,"graphite",.004)
        sleeve("Nitrogen chamber",.586,.965,.153,"steel",.008)
        sleeve("Oil port collar",.592,.622,.163,"chrome",.005)
        sleeve("Trunnion fillet",.905,.964,.165,"titanium",.009)
        sleeve("Trunnion eye",.953,1.015,.146,"graphite",.012)
        # One tapered shield protects the chamber and guide rods from grit.
        h = self.length
        form=[(-.17,.61*h),(-.119,.553*h),(.143,.553*h),(.196,.594*h),
              (.214,.90*h),(.176,.94*h),(-.137,.94*h),(-.187,.883*h)]
        self.press("Upper fairing", self.lower,(self.n,self.v,self.w),form,
                   [(-.184,.76,1),(-.124,1,1),(.124,1,1),(.184,.76,1)],"alloy",.012)
        for s in (-1,1):
            self.plate("Inspection seal",self.at(.754,0,s*.184),(self.n,self.v,self.w),
                [(-.095,-.114*h),(-.077,-.136*h),(.103,-.136*h),(.11,.113*h),
                 (.094,.135*h),(-.103,.135*h)],.0025,"graphite",.002)
            self.plate("Strut access",self.at(.754,0,s*.187),(self.n,self.v,self.w),
                [(-.088,-.112*h),(-.073,-.129*h),(.095,-.129*h),(.104,.112*h),
                 (.09,.129*h),(-.097,.129*h)],.003,"alloy",.002)
            for t in (.65,.858):
                center=self.at(t,.07,.188*s)
                self.shaft("Flush lock",center,center+self.v*s*.004,.009,"steel",.0007,12)

        self.widen(start, self.lower, self.w)

    def linkage(self):
        # Folding torque links and a hydraulic retraction jack.
        def strut(a,b,spacing):
            w=(b-a).normalized()
            n=self.v.cross(w)
            length=(b-a).length
            link=[(-.043,-.032),(.025,-.038),(.042,.017),(.032,length*.45),
                  (.048,length+.017),(.023,length+.037),(-.05,length+.024),(-.034,length*.46)]
            for side in (-1,1):
                self.plate("Anti-rotation arm",a+self.v*side*spacing,(n,self.v,w),
                           link,.016,"titanium",.008)
        a,b,c = self.at(.094,.215), self.at(.363,.45), self.at(.641,.308)
        self.joints = a,b,c
        bottom=len(self.parts)
        strut(a,b,.043)
        self.pin("Torque knuckle",b,.104,.053)
        self.bottom_arm = self.parts[bottom:]
        top = len(self.parts)
        strut(b,c,.085)
        self.top_arm = self.parts[top:]
        lower_pin = len(self.parts)
        lug=[(-.097,-.048),(-.014,-.040),(.026,-.017),(.018,.032),(-.087,.058)]
        self.plate("Heel lug",a,(self.n,self.v,self.w),lug,.022,"steel",.007)
        self.pin("Lower anchor",a,.063,.047)
        self.shoe.extend(self.parts[lower_pin:])
        self.plate("Shoulder lug",c,(self.n,self.v,self.w),lug,.061,"alloy",.006)
        self.pin("Upper anchor",c,.104,.052)
        d = -self.u*.51-Z*.087
        e = self.at(.594,-.158)
        axis=(e-d).normalized()
        # A double pin machined clevis attaches the jack to the socket floor.
        for s in (-1,1):
            self.plate("Retraction clevis",d+self.v*s*.102,(self.u,self.v,Z),
                       [(-.072,-.018),(-.049,-.055),(.039,-.06),(.079,-.013),(.095,.09),(-.096,.09)],
                       .026,"steel",.007)
        self.pin("Jack head",d,.137,.071)
        self.shaft("Retract cylinder",d,d.lerp(e,.593),.063,"graphite",.007)
        self.shaft("Retract jacket",d.lerp(e,.09),d.lerp(e,.477),.069,"titanium",.006)
        self.shaft("Jack collar",d.lerp(e,.58),d.lerp(e,.641),.072,"steel",.005)
        self.shaft("Jack ram",d.lerp(e,.64),e,.043,"chrome",.004)
        self.shaft("Jack end",e-axis*.085,e,.061,"titanium",.007)
        self.pin("Jack rod end",e,.099,.061)
        # The supply and return run inside the protected half of the elbow.
        for s in (-1,1):
            v=s*self.v
            head = d+v*.133
            feed = self.at(.825,-.19,s*.141)
            self.shaft("Hose union",feed,feed-self.n*.064,.025,"amber",.002,6)
            self.hose("Pressure line",[head,head-.043*self.u-.065*Z,
                      d+v*.161-.097*Z, self.at(.834,-.268,s*.168),feed-self.n*.065,
                      feed-self.n*.054],.013)
            first = len(self.parts)
            a=self.at(.112,-.034,s*.181)
            b=self.at(.595,-.034,s*.181)
            self.shaft("Guide shaft",a,b,.021,"chrome",.002,16)
            self.shaft("Fork boot",a,a.lerp(b,.17),.035,"steel",.005,20)
            self.telescopes.append((self.parts[-2], .595-.112))
            self.shoe.append(self.parts[-1])
            self.shaft("Fork web", a-self.v*s*.091, a, .028,"steel",.004,16)
            self.shoe.append(self.parts[-1])
            self.shaft("Guide gland",a.lerp(b,.797),b,.031,"graphite",.004,20)
            self.shaft("Guide bearing",a.lerp(b,.785),a.lerp(b,.82),.032,"chrome",.002,20)

            self.widen(first, self.lower, self.w)

    def suspension(self):
        # Editable in Object Properties > Custom Properties. Pivot drivers use
        # only Blender's built-in arithmetic so the saved model needs no script.
        root = self.root
        stroke = .233*self.length
        root["Compression"] = 0.0
        root.id_properties_ui("Compression").update(min=0., max=1., precision=3,
            description=f"Oleo load • 0 parked, 1 fully compressed ({stroke*1000:.0f} mm along the ram)")

        def drive(obj, path, axis, expression):
            driver = obj.driver_add(path, axis).driver
            driver.type = 'SCRIPTED'
            var = driver.variables.new()
            var.name = "q"
            var.type = 'SINGLE_PROP'
            var.targets[0].id = root
            var.targets[0].data_path = '["Compression"]'
            driver.expression = expression

        def carrier(name, parent, origin, parts):
            obj = self.link(name,None)
            obj.empty_display_type = 'PLAIN_AXES'
            obj.empty_display_size = .036
            obj.parent = parent
            obj.location = origin
            for part in parts:
                part.parent = obj
                part.location -= origin
            return obj

        q = "min(1,max(0,q))"
        shoe = carrier("Sliding piston",root,V((0,0,0)),self.shoe)
        for i,delta in enumerate(self.w*stroke):
            drive(shoe,'location',i,f"{delta:.8g}*{q}")
        for rod, length in self.telescopes:
            rod.parent = shoe
            drive(rod,'scale',2,f"1-{.233/length:.8g}*{q}")

        # The two fixed-length torque links meet at a common elbow. Solve the
        # triangle in the strut's working plane to avoid IK pole flips at rest.
        a,b,c = self.joints
        side = (c-a).dot(self.n)
        rise = (c-a).dot(self.w)
        gap = f"({rise:.8g}-{stroke:.8g}*{q})"
        distance2 = f"({side**2:.8g}+pow({gap},2))"
        for first, parent, origin, parts in ((True,shoe,a,self.bottom_arm),(False,root,c,self.top_arm)):
            obj = carrier("Lower torque link" if first else "Upper torque link",parent,origin,parts)
            obj.rotation_mode='AXIS_ANGLE'
            obj.rotation_axis_angle=(0,*self.v)
            one,two = (b-a,c-b) if first else (c-b,b-a)
            rest = math.atan2(one.dot(self.n),one.dot(self.w))
            bias = one.length_squared - two.length_squared
            angle = f"atan2({side:.8g},{gap})" + ('+' if first else '-')
            angle += f"acos(({bias:.8g}+{distance2})/({2*one.length:.8g}*sqrt({distance2})))-({rest:.8g})"
            drive(obj,'rotation_axis_angle',0,angle)

    def build(self,rig=True):
        self.socket()
        start = len(self.parts)
        self.footing()
        self.shoe = self.parts[start:]
        self.oleo()
        self.linkage()
        if rig:
            self.suspension()


def build(parent=None,rig=True):
    col=bpy.data.collections.new("Landing gear")
    (parent if parent is not None else bpy.context.collection).children.link(col)
    mats=palette()
    for spec in MOUNTS:
        for side in (-1,1):
            Assembly(spec,side,col,mats).build(rig)
    return col
