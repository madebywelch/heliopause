"""Prepare movable modules in the imported Kestrel, leaving the design file intact."""
from collections import defaultdict
from math import sin,cos,pi
import bpy
from mathutils import Vector

D=2.25
MOVING="Kestrel moving "
STATIC="Kestrel joinery"
parts={}


def obj(prefix):
    return next(o for o in bpy.data.objects if o.name.startswith(prefix))


class Piece:
    def __init__(self,name,collection):
        self.name=name
        self.collection=collection
        self.v=[]
        self.f=[]
        self.m=[]
        self.slots=[]
        self.smooth=[]

    def face(self,indices,mat,smooth):
        self.f.append(indices)
        if mat not in self.slots:self.slots.append(mat)
        self.m.append(self.slots.index(mat))
        self.smooth.append(smooth)

    def finish(self,target=None):
        m=bpy.data.meshes.new(self.name)
        m.from_pydata(self.v,[],self.f)
        for mat in self.slots:m.materials.append(mat)
        m.polygons.foreach_set("material_index",self.m)
        m.polygons.foreach_set("use_smooth",self.smooth)
        m.update()
        if target is None:
            target=bpy.data.objects.new(self.name,m)
            target.location.z=D
            self.collection.objects.link(target)
        else:target.data=m
        return target


def group(label):
    key=MOVING+label if label else STATIC
    if key not in parts:parts[key]=Piece(key,obj("Engine room   /").users_collection[0])
    return parts[key]


def split(name,classify):
    """Each manufactured item is a disconnected surface in a single design mesh."""
    original=obj(name)
    mesh=original.data
    p=[v.co.copy() for v in mesh.vertices]
    roots=list(range(len(p)))

    def root(i):
        while roots[i]!=i:
            roots[i]=roots[roots[i]]
            i=roots[i]
        return i

    for edge in mesh.edges:
        i,j=edge.vertices
        roots[root(i)]=root(j)
    islands=defaultdict(list)
    for i in range(len(p)):islands[root(i)].append(i)
    keep=Piece(name,original.users_collection[0])
    labels={}
    for key,indices in islands.items():
        coords=list(zip(*(p[i] for i in indices)))
        lo=Vector([min(c) for c in coords])
        hi=Vector([max(c) for c in coords])
        labels[key]=classify(*(lo+hi)*.5,*(hi-lo))
    offsets={}
    for i,co in enumerate(p):
        label=labels[root(i)]
        if label is False:continue
        target=keep if label is None else group(label)
        offsets[i]=len(target.v)
        target.v.append(co)
    for f in mesh.polygons:
        label=labels[root(f.vertices[0])]
        if label is False:continue
        target=keep if label is None else group(label)
        target.face(tuple(offsets[i] for i in f.vertices),mesh.materials[f.material_index],f.use_smooth)
    keep.finish(original)


def slab(name,center,size,mat,axis=2,r=.019,n=4):
    """Dimensioned radiused plate with a narrow rolled lip."""
    p=name if isinstance(name,Piece) else group(name)
    a,b=(axis+1)%3,(axis+2)%3
    w,h,t=size[a]*.5,size[b]*.5,size[axis]*.5
    r=min(w*.99,h*.99,r)
    v=min(t*.46,.0024,r*.39)
    count=(n+1)*4
    first=len(p.v)
    for k,(hgt,inset) in enumerate(((-t,v),(-t+v,0),(t-v,0),(t,v))):
        for corner,(u,s) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
            for j in range(n+1):
                th=(corner+j/n)*pi/2
                q=list(center)
                q[a]+=u*(w-r)+(r-inset)*cos(th)
                q[b]+=s*(h-r)+(r-inset)*sin(th)
                q[axis]+=hgt
                p.v.append(q)
        if k==0:continue
        for i in range(count):
            m=first+(k-1)*count+i
            j=first+(k-1)*count+(i+1)%count
            p.face((m,j,j+count,m+count),mat,True)
    p.face(tuple(reversed(range(first,first+count))),mat,False)
    p.face(tuple(range(first+3*count,first+4*count)),mat,False)


def mechanisms():
    def entry(x,y,z,w,d,h):
        if .22<z<.236 and d>.92:return False
        slot=round((x-1.711)/.455)
        if slot<0 or slot>2 or w>.45:return
        if 1<z<1.95 and -2.89<y<-2.728:return 'Locker'+str(slot)
        if .06<z<.409 and -2.64<y<-2.58:return 'Boot'+str(slot)
        if z>1 and d>.62:return False

    def galley(x,y,z,w,d,h):
        if z<.80 and d>.644 and w>1:return False
        if .848<z<.85 and w>.53:return False
        if z<.86 and 2.52<y<2.59 and w<.70 and d<.048:
            i=round((x+5.039)/.687)
            if 0<=i<8:
                if 3<=i<=6:return 'Pan'+str(i)+str(0 if z<.45 else 1 if z<.674 else 2)
                return 'Galley'+str(i)
        if -4.09<x<-4 and 1<z<1.08 and y>3:return False
        if .93<z<.96 and 2.61<y<2.66 and w<.075:return False

    def pantry(x,y,z,w,d,h):
        # Remove solid proxies behind all faces. New carcasses have usable shelves.
        if y< -1.25 and .5<x<1.01:
            if w>.4 and d>.6:return False
            if 1.50<z<1.52 and d>2:return False
            if x<.74 and w<.07:
                i=round((y+3.054)/.701)
                if 0<=i<=2:return ('Side' if z<1 else 'Upper')+str(i)
        if y>1 and x>0:
            if w>.9 and h>2:return False
            if x<.37 and y<3.2 and h<2:return False
        if -1.88<x<.04 and 2.76<y<2.849 and z>1.51:
            return 'Tall'+str(round((x+1.507)/.697))
        if -.83<x<-.80 and 3.034<y<3.05 and w>2:return False

    # Keep the working mirror and ring lamp on the cabin lining.
    split("Washroom   /   floating vanity",lambda x,y,z,w,d,h:False if z<1.20 else None)
    obj("Washroom   /   floating vanity").name="Washroom   /   illuminated vanity mirror"
    for name in ("teak grate", "rain rose", "vacuum head", "rail, folded hand towel"):
        bpy.data.objects.remove(obj("Washroom   /   "+name))
    split("Main access   /   perimeter",entry)
    split("Galley | Lower",galley)
    split("Salon | Aft arch",pantry)
    split("Engine room   /",lambda x,y,z,w,d,h:False if x>5.53 and h>1.15 else None)
    # Hooks, rail and towel had nothing to do aboard. The design scene keeps them.
    split("Engine room   /   acoustic door pocket",lambda x,y,z,w,d,h:False if y<0 and w<.14 and
        (1.6<z<1.76 and 5.15<x<5.28 and d<.1 or .9<z<.99 and 5.17<x<5.31 and h<.06) else None)
    split("Washroom   /   watertight",lambda x,y,z,w,d,h:False if abs(abs(x-3.31)-.64)<.055 and w<.051 else None)
    split("Aft pressure casing",lambda x,y,z,w,d,h:False if x<9.299 and abs(y)<.24 else None)


def cabinetry(steel,liner,trim,shadow):
    # All arrays below are in a local frame: centre, face width, face height,
    # worktop depth, first and last module centres, and direction into the locker.
    def carcass(x,y,base,top,step,count,depth,along=1,sign=1):
        def plate(u,v,z,w,d,h,mat):
            pos=[x,y,z];size=[0,0,h]
            pos[along]+=v*sign
            pos[1-along]+=u
            size[along]=d;size[1-along]=w
            slab(None,pos,size,mat,along,.006,2)
        centre=step*(count-1)*.5
        span=step*count
        plate(centre,depth,(base+top)/2,span,.018,top-base,shadow)
        for z in (base,top):
            if count==8 and z==top:
                plate(.142,depth*.5,z,.971,depth,.014,liner)
                plate(3.182,depth*.5,z,3.941,depth,.014,liner)
            else:plate(centre,depth*.5,z,span,depth,.014,liner)
        # Fixed compression strips underlap the moving fronts. The reveals
        # stay open on the face, but none looks through into the cabinet.
        low,high,front,stile = {
            .687:(.202,.825,.0028,.043),
            .455:(.619,2.015,.0069,.058) if top>1 else (.097,.377,.0043,.078),
            .701:(1.127,1.451,.0044,.049) if top>1 else (.129,.791,.0023,.057),
            .589:(.093,1.88,.0034,.066), .697:(1.568,1.841,.0018,.046),
        }[step]
        line = .009-front
        for lo,hi in ((base,low),(high,top)):
            plate(centre,line,(lo+hi)*.5,span,.018,hi-lo,shadow)
        for i in range(count+1):
            plate((i-.5)*step,line,(base+top)*.5,stile,.018,top-base,shadow)
            end=.702 if i==2 and count==8 else top
            plate((i-.5)*step,depth*.5,(base+end)/2,.017,depth,end-base,liner)
        for i in range(count):
            if count==8 and 3<=i<=6:
                for z in (.473,.675):
                    plate(i*step,line,z,step,.018,.038,shadow)
                for z in (.292,.554,.738):
                    for side in (-1,1):
                        plate(i*step+side*.323,.196,z,.026,.365,.022,steel)
            if step==.455 and top<1:
                for side in (-1,1):
                    plate(i*step+side*.206,.27,.164,.034,.529,.037,steel)
            if count==8 and 3<=i<=6 or step in (.701,.455) and top<1:continue
            # Housings carry the load back to the carcase, with the bearing
            # itself just outside the rolled edge of each door.
            side=-1
            u=(i+side*.5)*step
            reach={.455:.067,.687:.051,.697:.04,.701:.058,.589:.053}.get(step)
            if reach is None:continue
            for z in (base+(top-base)*.17,top-(top-base)*.17):
                plate(u,-reach*.5,z,.006,reach+.01,.064,steel)
                pin=[x,y,z]
                pin[1-along]+=u
                pin[along]-=reach*sign
                slab(None,pin,(.008,.008,.072),trim,2,.004,4)

    def drawer(key,x,y,z,w,h,direction=1):
        depth=.394 if direction==1 else .471
        def board(u,v,t,a,b,c,material):
            pos=[x,y,z+t];size=[0,0,c]
            pos[direction]+=v
            pos[1-direction]+=u
            size[direction]=b;size[1-direction]=a
            slab(key,pos,size,material,2,.006,2)
        # Inboard box narrower than the reveal to clear both runners.
        board(0,depth/2,0,w,depth,.011,liner)
        for s in (-1,1):
            board(s*(w/2-.007),depth/2,h/2,.013,depth,h,steel)
            board(s*(w/2+.002),depth*.52,h*.37,.006,depth*.91,.014,trim)
        board(0,depth-.006,h/2,w-.028,.012,h,liner)

    carcass(-5.039,2.592,.168,.854,.687,8,.602)
    carcass(1.711,-2.885,.559,2.057,.455,3,.677,1,-1)
    carcass(1.711,-2.638,.05,.423,.455,3,.91,1,-1)
    carcass(.578,-3.054,.039,.893,.701,3,.655,0)
    carcass(.713,-3.054,1.090,1.490,.701,3,.509,0)
    carcass(.362,1.5895,.037,1.934,.589,2,.848,0)
    carcass(-1.507,2.847,1.53,1.876,.697,3,.348)
    for i in range(3,7):
        for j,(z,h) in enumerate(((.221,.192),(.505,.133),(.701,.099))):
            drawer('Pan'+str(i)+str(j),-5.039+.687*i,2.588,z,.606,h)
    for i in range(3):
        drawer('Side'+str(i),.575,-3.054+.701*i,.16,.601,.491,0)
        x=1.711+.455*i
        key='Boot'+str(i)
        slab(key,(x,-2.92,.111),(.373,.571,.014),liner)
        for s in (-1,1):slab(key,(x+s*.182,-2.92,.193),(.01,.571,.151),steel)
        slab(key,(x,-3.196,.193),(.37,.017,.151),liner)
    # The outboard end of the cold locker meets the curved galley crown.
    slab(None,(.834,2.888,1.92),(.948,.93,.029),shadow)
    slab(None,(.544,2.458,1.934),(.36,.042,.034),shadow)
    # The crown is 21 mm above the pantry doors. Carry the head rail
    # forward under the canopy, clear of the closed leaves by 3 mm.
    slab(None,(.354,1.885,1.939),(.048,1.19,.04),shadow,0,.008)
    slab(None,(.364,2.844,1.924),(.046,.751,.074),shadow,0,.006)
    slab(None,(1.449,-3.295,1.063),(.072,.642,2.102),liner,0,.021)
    slab(None,(1.462,1.22,1.057),(.077,.143,2.105),liner,0,.019)
    # The bench cushion rests on the plinth, and the lockers land on
    # the upper rail rather than hanging above it.
    slab(None,(2.166,-3.09,.439),(1.361,.897,.03),liner)
    slab(None,(2.166,-3.141,.54),(1.355,.804,.031),shadow)
    slab(None,(2.167,-3.592,1.064),(1.401,.064,2.106),liner,1,.028)
    # The rear corner of the full-height store is behind the galley return.
    # Close it with a solid end panel. Both doors now open into the clear aisle.
    slab(None,(.363,2.934,.813),(.032,.9,1.578),liner,0,.04)
    for i in range(2):
        label='Cold'+str(i)
        y=1.5895+.589*i
        for z in (.491,.919,1.526):
            slab(None,(.781,y,z),(.842,.572,.024),liner)
        slab(label,(.334,y,.986),(.049,.576,1.86),liner,0,.033)
        slab(label,(.308,y,.986),(.004,.509,1.766),steel,0,.079)
        slab(label,(.305,y,.986),(.004,.499,1.756),liner,0,.075)
        handle=y+.212
        for z in (.832,1.283):
            slab(label,(.276,handle,z),(.054,.024,.024),trim,0,.011)
        slab(label,(.249,handle,1.0575),(.024,.024,.473),trim,2,.012)
    # Sink cut-out must remain open where the basin drops below the counter.
    # The two bays beside the sink share a lowered shelf. Run it under the
    # bowl, with a return on each end and a matching recess for the spout.
    slab(None,(-4.114,2.895,.701),(.641,.604,.019),liner)
    for x in (-4.425,-3.803):
        slab(None,(x,2.895,.776),(.018,.604,.163),liner)
    slab(None,(-4.114,3.166,.778),(.612,.066,.167),shadow)
    for x in (-5.446,.13):
        slab(None,(x,2.898,.497),(.108,.584,.639),liner)


def stores(steel,liner,trim,shadow,teal):
    """A floor-mounted cassette below the suit mirror. +Y runs into the cabinet."""
    centre=3.552
    case=Piece("Utility   /   stores cassette",obj("Washroom   /   watertight").users_collection[0])
    drawer=group("Stores drawer")

    def press(piece,profile):
        # Sweep the same return around the case, the door and the finger recess.
        # A flat land needs its own normals to keep the radii out of the paint.
        count=40
        for step,(y,w,lo,hi,r,mat) in enumerate(profile):
            first=len(piece.v)
            for i,(u,s) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
                for j in range(10):
                    a=(i+j/9)*pi/2
                    piece.v.append((centre+u*(w/2-r)+r*cos(a),y,(hi+lo)/2+s*((hi-lo)/2-r)+r*sin(a)))
            if not step:
                piece.face(tuple(reversed(range(first,first+count))),mat,False)
                continue
            for i in range(count):
                a=first+i
                b=first+(i+1)%count
                piece.face((a-count,b-count,b,a),mat,y!=profile[step-1][0])
        piece.face(tuple(range(first,first+count)),mat,False)

    # The liner closes the reveal behind the drawer. Its back sits against the
    # oak lining. Leave the curved skirting and the floor return grille clear.
    slab(case,(centre,3.232,.068),(1.015,.466,.086),shadow,2,.075,8)
    press(case,[
        (3.536,1.111,.119,1.011,.067,shadow),
        (3.521,1.142,.110,1.020,.076,steel),
        (2.972,1.142,.110,1.020,.076,teal),
        (2.950,1.136,.113,1.017,.073,teal),
        (2.937,1.120,.121,1.009,.065,teal),
        (2.932,1.106,.128,1.002,.058,trim),
        (2.932,1.076,.143,.987,.053,trim),
        (2.936,1.066,.148,.982,.048,shadow),
        (2.936,1.056,.163,.964,.052,shadow),
        (2.940,1.046,.168,.959,.047,shadow),
        (3.501,1.046,.168,.959,.047,shadow)])

    # A single deep-drawn front. At the finger hold the skin curls back under
    # itself so there is a real lip to pull on and a closed back to the cup.
    press(drawer,[
        (3.042,1.000,.193,.934,.044,steel),
        (3.026,1.032,.175,.952,.050,steel),
        (2.966,1.032,.175,.952,.050,teal),
        (2.951,1.026,.178,.949,.047,teal),
        (2.943,1.010,.186,.941,.039,liner),
        (2.941,.994,.194,.933,.031,liner),
        (2.941,.963,.210,.917,.026,liner),
        (2.947,.938,.223,.905,.027,liner),
        (2.947,.502,.775,.884,.046,liner),
        (2.944,.491,.781,.879,.043,trim),
        (2.941,.478,.787,.873,.040,trim),
        (2.943,.465,.793,.867,.034,trim),
        (2.948,.457,.797,.863,.030,trim),
        (2.957,.457,.797,.863,.030,trim),
        (2.964,.466,.792,.875,.032,steel),
        (2.975,.476,.790,.899,.037,shadow),
        (3.008,.476,.790,.899,.037,shadow),
        (3.017,.468,.794,.895,.033,shadow),
        (3.023,.449,.804,.885,.027,shadow)])

    # A tray with continuously rolled side walls. The runners stay captive
    # in their races even at full extension (370 mm toward the centreline).
    slab(drawer,(centre,3.263,.226),(.946,.448,.021),steel,2,.017,5)
    slab(drawer,(centre,3.256,.239),(.901,.421,.007),shadow,2,.018,5)
    slab(drawer,(centre,3.479,.519),(.915,.016,.584),teal,1,.021,5)
    for s in (-1,1):
        def rail(member,u,y,z,w,d,h,mat):
            slab(member,(centre+s*u,y,z),(w,d,h),mat,0,.008,4)
        rail(drawer,.465,3.263,.519,.016,.448,.584,teal)
        rail(drawer,.465,3.263,.810,.018,.449,.013,steel)
        for z in (.317,.675):
            rail(case,.517,3.272,z,.014,.450,.099,steel)
            for side in (-1,1):
                rail(case,.499,3.272,z+side*.038,.024,.450,.017,shadow)
            rail(drawer,.488,3.265,z,.032,.435,.049,steel)
            rail(drawer,.505,3.265,z,.006,.435,.056,trim)
    case.finish()


def doors(steel,enamel,trim,shadow,teal):
    for wet in (True,False):
        # Leave the engine leaves clear of the 41 mm deck tread and the
        # 2.0195 m overhead cassette, including the recessed meeting lips.
        width,base,top,normal=(.684,.036,2.044,1.314) if wet else (.839,.049,2.016,5.573)
        axis=int(wet)
        def plate(label,u,d,z,w,t,h,mat,r=.032):
            pos=(3.31+u,normal+d,z) if wet else (normal+d,u,z)
            dims=(w,t,h) if wet else (t,w,h)
            slab(label,pos,dims,mat,axis,r)
        for i,side in enumerate((-1,1)):
            key=('Privacy' if wet else 'Bay')+str(i)
            half=(top-base)/2
            z=base+half
            u=side*width/2
            plate(key,u,0,z,width-.012,.031,top-base,teal,.015)
            plate(key,side*.003,0,z,.006,.033,top-base,shadow,.002)
            for s in (-1,1):
                plate(key,u,s*.018,z,width-.073,.006,top-base-.082,enamel,.083)
                plate(key,u,s*.022,z-.018,width-.111,.004,top-base-.132,steel if not wet else teal,.074)
                plate(key,u,s*.024,z-.018,width-.127,.004,top-base-.148,enamel,.067)
                # Surface grips remain clear of the door cassette throughout travel.
                plate(key,side*.098,s*.027,1.062,.083,.006,.387,shadow,.039)
                plate(key,side*.098,s*.031,1.062,.029,.008,.263,trim,.014)
                for sign in (-1,1):
                    plate(key,side*.098,s*.029,1.062+sign*.127,.047,.01,.027,steel,.012)
            rear=side*(1.478*width)
            plate(None,rear,.052,z,width*1.004,.021,top-base,teal,.025)
            plate(None,rear,.068,z,width*.889,.011,top-base-.101,enamel,.062)
            plate(None,side*1.982*width,.019,z,.016,.098,top-base,shadow,.006)
        for h in (base-.008,top+.008):
            plate(None,0,0,h,4*width,.015,.015,steel,.006)

    # Behind the ends of the steel track, close the 56 mm return between
    # both fixed door pockets and the headliner. Stay aft of the leaf seals.
    cap=Piece("Engineering   /   pocket header",obj("Engine room   /").users_collection[0])
    for side in (-1,1):
        slab(cap,(5.616,side*1.292,2.044),(.040,.736,.056),shadow,0,.003)
    cap.finish()

    # The outboard end of the stowage return meets the entry jamb, below
    # the compression bed. Back the joint with the same 21 mm gasket.
    end=Piece("Entry   /   stowage return",obj("Engine room   /").users_collection[0])
    slab(end,(2.878,-3.117,1.056),(.021,.980,2.058),shadow,0,.008)
    end.finish()

    # The crown and tail castings have different pitches. Back their
    # meeting edge from inside the thrust housing, behind the lamp bed.
    bead=Piece("Engineering   /   transom bead",obj("Engine room   /").users_collection[0])
    slab(bead,(12.683,0,1.047),(.026,4.79,.054),shadow,0,.009)
    bead.finish()

    # Live engineering display on the axial pressure case, and the recess of the
    # plate that opens the drive circuit.
    for x,w,d,h,mat in [(9.303,.754,.076,.381,shadow),(9.261,.722,.025,.356,steel),
                        (9.24,.704,.024,.337,teal)]:
        slab(None,(x,0,1.048),(d,w,h),mat,0,.064)
    slab(None,(9.224,.091,1.048),(.013,.492,.268),shadow,0,.019)
    slab(None,(9.216,-.239,1.048),(.046,.151,.238),steel,0,.034)
    slab(None,(9.201,-.239,1.048),(.018,.109,.203),shadow,0,.028)


def compressor_cradles(material):
    # Close the channels beneath the compressors with a profiled web.
    # Its saddle meets the drums, behind the feed pipes and service feet.
    part=group(None)
    for side in (-1,1):
        section=[(-.429,.343),(.429,.343),(.429,.451),(.367,.669)]
        section.extend((.413*cos(t),1.028+.413*sin(t)) for t in
                       (-.43-(pi-.86)*i/24 for i in range(25)))
        section.extend([(-.367,.669),(-.429,.451)])
        n=len(section)
        first=len(part.v)
        for x in (6.243,9.265):
            part.v.extend((x,side*1.479+y,z) for y,z in section)
        for i in range(n):
            a,b=first+i,first+(i+1)%n
            part.face((a,b,b+n,a+n),material,False)
        part.face(tuple(reversed(range(first,first+n))),material,False)
        part.face(tuple(range(first+n,first+2*n)),material,False)


def prepare():
    parts.clear()
    mechanisms()
    def finish(name):return bpy.data.materials["Kestrel  /  "+name]
    steel=finish("Satin titanium");enamel=finish("Bone porcelain")
    liner=finish("Warm enamel");trim=finish("Brushed warm alloy")
    shadow=finish("Nitrile");teal=finish("Deep marine lacquer")
    cabinetry(steel,liner,trim,shadow)
    stores(steel,liner,trim,shadow,teal)
    compressor_cradles(finish("Black anodic oxide"))
    doors(steel,enamel,trim,shadow,teal)
    # A continuous compression bed under the roof covers the radiused
    # intersections of the three canopy panels with the bulkheads.
    slab(None,(7.558,0,2.105),(4.374,4.173,.058),shadow,2,.028)
    slab(None,(9.671,0,1.938),(.078,4.163,.331),shadow,0,.016)
    for side in (-1,1):
        slab(None,(7.544,side*2.059,2.041),(4.256,.078,.131),shadow,1,.024)
    slab(None,(5.356,.54,2.117),(.146,6.395,.098),shadow,2,.018)
    slab(None,(1.431,.004,2.149),(.124,7.279,.081),shadow,2,.009)
    # Fit the overhead cupboards to the actual curve of the headliner.
    for label,part in parts.items():
        if label.startswith(MOVING+'Upper'):
            for v in part.v:v.z=1.29+(v.z-1.784)*.71
        if label.startswith(MOVING+'Tall'):
            for v in part.v:v.z=1.704+(v.z-1.809)*.63
        part.finish()
    parts.clear()
