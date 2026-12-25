# Bay 07, wet apron and open-sided service structure. Roof lights are physical
# reflectors so the glazing reads the actual shape of the hangar in each view.
floor=mat('Station / dark wet concrete','525B62',.32,.27,.13,grain=.95)
nt=floor.node_tree
noise=next(n for n in nt.nodes if n.type=='TEX_NOISE')
noise.inputs['Scale'].default_value=.65
noise.inputs['Roughness'].default_value=.71
bump=next(n for n in nt.nodes if n.type=='BUMP')
bump.inputs['Distance'].default_value=.043
bump.inputs['Strength'].default_value=.32
ramp=next(n for n in nt.nodes if n.type=='VALTORGB')
ramp.color_ramp.elements[0].position=.32;ramp.color_ramp.elements[0].color=(.088,.088,.088,1)
ramp.color_ramp.elements[1].position=.64;ramp.color_ramp.elements[1].color=(.325,.325,.325,1)
structure=mat('Station / weathering steel','343B42',.59,.43,grain=4)
rim=mat('Station / sill','626466',.23,.4,grain=.6)
eaves=mat('Station / corrugated span','464A4E',.47,.48,grain=6)
diffuse=mat('Station / skylights','D1E3F7',.05,.34,emission=1.53)
sky=mat('Station / low cloud','BCC6D4',.01,.58,emission=1.35)
mist=mat('Station / sea fog','A3B0BF',.04,.6,emission=.95)
mist2=mat('Station / foothills','909FAC',.02,.69,emission=.98)
cube(stage,'Concrete', (0,0,-.13),(144,144,.26),floor)
for i in range(-4,5):
    for orient in range(2):
        cube(stage,'Expansion joint',(i*5.5+.08,0,.0003)if orient else (0,i*5.5+.08,.0003),(.014,66,.001)if orient else (66,.014,.001),slate)
for side in (-1,1):
    cube(stage,'Horizon',(0,side*56,22),(170,.3,48),sky)
    cube(stage,'Horizon',(side*63,0,22),(.3,148,48),sky)
    for layer in range(2):
        verts=[]
        contours=[(rng.uniform(.13,.39)*2**i,rng.uniform(0,2*pi),1.47*.612**i)for i in range(9)]
        for j in range(1931):
            x=(j-965)*.064
            z=.75+layer*1.73+sum(amp*sin(phase+freq*x)for freq,phase,amp in contours)+rng.random()*.206
            verts.extend([(x,side*(44+6*layer),z),(x,side*(44+6*layer),0)])
        mesh(stage,'Rain over the headland',verts,[(k,k+1,k+3,k+2)for k in range(0,len(verts)-2,2)],mist if layer else mist2)
        for direction in (-1,1):
            v=[(direction*(52+layer*4),p[0],p[2]*.7) for p in verts]
            mesh(stage,'Breakwater',v,[(k,k+1,k+3,k+2)for k in range(0,len(v)-2,2)],mist if layer else mist2)
    for orient in (0,1):
        def beam(title,x,y,z,a,d,e,m):
            return cube(stage,title,(y,x,z)if orient else (x,y,z),(d,a,e)if orient else (a,d,e),m,.012)
        pole=side*(30 if orient else 24)
        beam('Kerb',0,pole,.085,58,.38,.17,rim)
        beam('Overhead rail',0,pole,8.56,61,.76,1.08,structure)
        beam('Crane track',0,pole-.48,8.14,61,.23,.24,steel)
        for x in range(-30,31,10):
            beam('Weather pier',x,pole,4.29,.53,.81,8.58,structure)
            beam('Base shoe',x,pole,.72,.79,.94,1.44,rim)
        for x in range(-29,31,3):beam('Perimeter bollard',x,pole-side*.98,.31,.135,.135,.62,steel)
for x in range(-30,31,5):
    cube(stage,'Spanning truss',(x,0,9.55),(.18,49,.38),structure,.012)
    cube(stage,'Chord',(x,0,9.35),(.32,49,.064),slate,.02)
    for y in range(-24,24,3):
        tube(stage,'Wind brace',[(x+.035,y,9.37),(x+.035,y+1.5,9.924),(x+.035,y+3,9.37)],.046,steel)
for j in range(-8,9):
    cube(stage,'Roof frame',(0,j*3,9.94),(60,.132,.22),structure,.017)
    cube(stage,'Rooflight' if j%3 else 'Walkway',(0,j*3+1.5,10.1),(60,2.97,.064),diffuse if j%3 else eaves)
    for x in range(-29,31,5):
        cube(stage,'Mullion',(x,j*3+1.5,10),( .062,3,.113),structure)
for x in (-12,0,12):
    area(stage,'Overcast sky',(x,0,9.1),(x,0,0),10,14,934,(.89,.932,1))
for side in (-1,1):
    area(stage,'Bounce',(-8*side,side*13,5),(0,0,3),19,5,1660,(.82,.88,1))
    area(stage,'Bay rim',(side*14,side*3,6),(4*side,0,3),9,3,1360,(1,.938,.807))
area(stage,'Key',(-10,-8,8),(-6,0,3),10,5,1380,(1,.858,.706))
