"""Bake the map's transparent catalogue. Six columns, three rows.
blender -b -noaudio --factory-startup --disable-autoexec -t 4 --python-exit-code 1 -P Tools/Blender/freight_goods.py
"""
from math import cos, pi, sin
from pathlib import Path
import bpy
from mathutils import Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
objects = scene.collection.objects


def material(code, metal=0, glow=0):
    mat = bpy.data.materials.new(code)
    rgb = [pow(c/255, 2.2) for c in bytes.fromhex(code)] + [1]
    mat.diffuse_color = rgb
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = rgb
    shader.inputs['Metallic'].default_value = metal
    shader.inputs['Roughness'].default_value = .3
    if glow:
        shader.inputs['Emission Color'].default_value = rgb
        shader.inputs['Emission Strength'].default_value = glow
    return mat


alloy = material('b5c9d6', .86)
steel = material('354a59', .69)
seal = material('112130')
ivory = material('f1ead8')
ochre = material('ff8b19', .18)
copper = material('ffac60', .82)
leaf = material('43b379', .15)
lime = material('c0ed6e')
aqua = material('45eadd', 0, .65)
ice = material('8eddff', .23, .23)
blue = material('386ecc', .38)
pink = material('ff847f', .15, .4)
violet = material('ad60ea', .31, .5)
resin = material('ff3384', .12, .8)


def mesh(name, primitive, **kwargs):
    primitive(**kwargs)
    obj = bpy.context.object
    data = obj.data
    data.name = name
    bpy.data.objects.remove(obj, do_unlink=True)
    data.materials.append(steel)
    for face in data.polygons:
        face.use_smooth = name == 'oval' or name == 'tube' and len(face.vertices) == 4
    return data


block = mesh('block', bpy.ops.mesh.primitive_cube_add, size=1)
tube = mesh('tube', bpy.ops.mesh.primitive_cylinder_add, vertices=48, depth=1)
orb = mesh('oval', bpy.ops.mesh.primitive_uv_sphere_add, segments=28, ring_count=16)


def part(data, pos, scale, mat, angles=(0,0,0), bevel=0):
    obj = bpy.data.objects.new(data.name, data)
    objects.link(obj)
    obj.parent = root
    obj.location, obj.scale, obj.rotation_euler = pos, scale, angles
    obj.material_slots[0].link = 'OBJECT'
    obj.material_slots[0].material = mat
    if bevel:
        mod = obj.modifiers.new('Fillet', 'BEVEL')
        mod.width, mod.segments = bevel, 4
        mod.harden_normals = True
    return obj


def box(pos, size, mat, bevel=.06):
    return part(block, pos, size, mat, bevel=bevel)


def oval(pos, size, mat, turn=0):
    return part(orb, pos, size, mat, (0,turn,0))


def cylinder(x, y, z, r, length, mat):
    return part(tube, (x,y,z), (r,r,length), mat, bevel=.04)


def rod(a, b, radius, mat):
    a, b = Vector(a), Vector(b)
    obj = part(tube, (a+b)*.5, (radius,radius,(a-b).length), mat)
    obj.rotation_euler = (b-a).to_track_quat('Z','Y').to_euler()


def vessel(x, y, count, fluid, sleeve, height=1):
    for z,r,h,mat in [(.47,.21,.88,fluid),(.08,.25,.16,sleeve),(.865,.25,.105,sleeve),
                      (.96,.19,.10,steel),(1.03,.14,.06,alloy)]:
        cylinder(x,y,z*height,r,h*height,mat)
    for i in range(count):
        cylinder(x,y,(.22+i*.115)*height,.22,.05*height,ivory)


def dispatch(which):
    if which == 0:  # Tide survey buoy
        for z,r,h,mat in [(0,.75,.18,seal),(.24,.85,.41,ochre),(.45,.81,.08,ivory),
                          (.53,.60,.11,steel),(.76,.32,.38,ivory),(1.03,.29,.15,aqua),(1.42,.04,.71,alloy)]:
            cylinder(0,0,z,r,h,mat)
        oval((0,0,1.79),(.084,)*3,pink)
        for j in (-1,1):
            rod((j*.51,0,.58),(j*.51,0,.96),.045,alloy)
            rod((j*.51,0,.96),(j*.29,0,.96),.045,alloy)
    elif which == 1:  # Storm recorder
        box((0,0,.5),(2.4,1.24,1.25),ochre,.12)
        for j in (-1,1):
            box((j*.91,0,.50),(.27,1.34,1.35),seal,.12)
            box((j*.91,-.68,.50),(.14,.035,.49),alloy)
            box((j*.42,0,1.23),(.13,.18,.25),steel)
        box((0,0,1.37),(.98,.19,.13),alloy)
        box((0,-.636,.53),(1.28,.088,.66),steel)
        box((0,-.69,.53),(1.12,.044,.53),seal)
        for i,h in enumerate((.13,.27,.33,.16,.4,.29,.18,.25)):
            box((i*.124-.43,-.72,.53),(.063,.032,h),aqua)
    elif which == 2:  # Seed preservation bank
        for x in (-.65,0,.65):
            vessel(x,0,0,leaf,ivory,1.25)
            for j in (-1,1):
                oval((x+.061*j,-.21,.64),(.056,.036,.22),lime,j*.29)
        for z in (.05,1.36):
            box((0,0,z),(2.12,.79,.19),alloy)
            box((0,-.405,z),(.58,.02,.12),leaf)
    else:
        for x,y in ((-.38,0),(.16,0),(-.12,.5)):
            vessel(x,y,3,ice,alloy,2.6)
            for j in (-1,1):
                rod((x+.16*j,-.154,.3),(x+.16*j,-.154,2.28),.022,steel)


def trade(which):
    if which == 0:
        for x in (-.54,0,.54):
            vessel(x,0,2,ivory,blue,1.83)
            for i in range(5):
                cylinder(x,0,.95+i*.105,.218,.03,alloy)
        rod((-.64,0,1.99),(.63,0,1.99),.095,alloy)
        box((0,0,.01),(1.9,.69,.21),steel)
    elif which == 1:
        for i in range(3):
            for j in range(3-i):
                x,z=(j-1+i*.5)*.66,i*.34
                box((x,0,z),(.63,1.7,.32),copper,.105)
                for y in (-.44,.44):
                    box((x,y,z),(.64,.112,.33),steel)
    elif which == 2:
        for x,y in ((-.48,0),(.42,.18),(0,.78)):
            oval((x,y,.5),(.48,.48,.48),aqua)
            cylinder(x,y,.12,.39,.24,steel)
            cylinder(x,y,1.05,.2,.55,aqua)
            cylinder(x,y,1.35,.244,.18,ivory)
            cylinder(x,y,1.42,.25,.04,ochre)
    else:
        for i in range(11):
            angle,length=(i-5)*.18,.95+.36*cos(i*1.27)
            x,y=sin(angle),.38*sin(i*2.9)
            end=(x*1.4,y*1.7,length)
            rod((x*.42,y,0),end,.20,blue if i%3==0 else ice)
            oval(end,(.20,.20,.29),ice,angle)


def medicine(world):
    # Match FloraLineage's light-bearing mat, lobes, bells and spiral rosette.
    if world == 1:
        for j in range(12):
            a=j*2.4
            x,y=.65*sin(a),.49*cos(a)
            oval((x,y,.41),(.27,.24,.42),ochre if j%2 else copper)
            oval((x,y,.75),(.15,.14,.18),lime)
            oval((x,y-.16,.49),(.063,.085,.28),ivory)
    else:
        for j in range(13):
            a=j*2.4
            f=.75 if j%2 else .46
            petal=oval((f*sin(a),f*cos(a),.26),(.19,.105,.59),
                       (blue if j%2 else ice) if world==3 else (leaf if j%2 else lime))
            petal.rotation_euler=(.98 if j%2 else .68,0,pi-a)
        if world==3:
            oval((0,0,.64),(.28,.28,.26),ice)
        else:
            for x,height in ((-.45,1.23),(.23,1.52)):
                rod((0,0,.24),(x,0,height),.04,leaf)
                rod((x,0,height),(x*1.37,-.21,height+.035),.037,leaf)
                oval((x*1.37,-.21,height-.16),(.21,.21,.30),pink if world==2 else ochre)
                oval((x*1.37,-.21,height-.39),(.18,.16,.11),ivory if world==2 else lime)
    vessel(.89,-.65,1,(leaf,ochre,pink,ice)[world],alloy,1.03)


def embryo(world):
    # Profile in an incubation port, with a curled tail and tucked limbs.
    shell=(leaf,ochre,blue,alloy)[world]
    body=(lime,copper,pink,ice)[world]
    for y,r,h,mat in ((0,1.18,.54,steel),(-.23,1.12,.18,alloy),
                      (-.32,1.023,.10,shell),(-.38,.942,.06,seal)):
        part(tube,(0,y,0),(r,r,h),mat,(pi/2,0,0),bevel=.018)
    for j in range(8):
        a=j*pi/4
        oval((1.075*sin(a),-.349,1.075*cos(a)),(.055,.031,.055),ivory)
    oval((-.25,-.48,.39),(.40,.135,.345),body)
    oval((-.45,-.49,.21),(.23,.145,.164),body)
    oval((-.36,-.632,.38),(.092,.041,.10),seal)
    oval((-.382,-.67,.415),(.024,.015,.024),ivory)
    oval((.35,-.48,.11),(.31,.125,.47),body,-.45)
    oval((.12,-.48,.40),(.20,.122,.29),body,-.94)
    for j in range(15):
        a=j*.18
        oval((.48*cos(a),-.478,-.18-.39*sin(a)),(.17-j*.008,.10,.14-j*.005),body)
    for j in range(2 if world%2 else 3):
        oval((.16-j*.129,-.575,.05-j*.11),(.06,.06,.17),ivory,-1.05)
    if world%2:
        for j in range(4):
            oval((.28+j*.1,-.46,.56-.098*j),(.06,.071,.21),shell,.39)
    for j in (-1,1):
        box((j*1.09,0,0),(.38,.71,.66),alloy,.15)
        box((j*1.15,-.36,0),(.19,.08,.39),aqua)


def premium(old):
    if old:
        for x in (-.36,.36):
            vessel(x,0,3,ochre,steel,1.64)
            cylinder(x,0,1.044,.217,.154,seal)
    else:
        for j in range(3):
            vessel((j-1)*.54,0,0,violet,alloy,1.34)
            cylinder((j-1)*.54,0,.70,.221,.16,resin)
        for i in range(4):
            x=(i-2)*.48
            for j in (0,1):
                oval((x+.09*j,-.29,.09+.18*j),(.125,.112,.194),resin if j else violet,.475)


# IDs shared with FreightBoard. Dispatch by destination, other goods by origin.
for tile in range(18):
    root=bpy.data.objects.new('Catalogue %d' % tile,None)
    objects.link(root)
    (dispatch,trade,medicine,embryo,premium)[tile//4](tile%4)
    root.rotation_euler=(.07 if tile//4==3 else .36,
                         {3:.97,4:-.27,16:.24,17:.45}.get(tile,0),
                         -.17 if tile//4==3 else -.45)
    bpy.context.view_layer.update()
    bounds=[o.matrix_world@Vector(p) for o in root.children for p in o.bound_box]
    x0,x1=min(v.x for v in bounds),max(v.x for v in bounds)
    z0,z1=min(v.z for v in bounds),max(v.z for v in bounds)
    scale=min(2.84/(x1-x0),1.86/(z1-z0))
    root.scale=(scale,)*3
    root.location=(3*(tile%6-2.5)-scale*(x0+x1)*.5,0,2*(1-tile//6)-scale*(z0+z1)*.5)


def sun(direction,color,power):
    data=bpy.data.lights.new('Studio','SUN')
    data.angle,data.color,data.energy=.42,color,power
    obj=bpy.data.objects.new('Studio',data)
    objects.link(obj)
    obj.rotation_euler=Vector(direction).to_track_quat('Z','Y').to_euler()


sun((-2,-4,4),(1,.85,.73),3.2)
sun((2,-1,2),(.53,.84,1),2.5)
sun((0,3,2),(.83,.91,1),4.7)
scene.world=bpy.data.worlds.new('Softbox')
scene.world.color=(.56,.61,.74)
camera=bpy.data.cameras.new('Catalogue')
camera.type='ORTHO'
camera.ortho_scale=18
scene.camera=bpy.data.objects.new('Catalogue',camera)
objects.link(scene.camera)
scene.camera.location,scene.camera.rotation_euler=(0,-24,0),(pi/2,0,0)
scene.render.engine='CYCLES'
scene.cycles.samples=12
scene.cycles.max_bounces=4
scene.cycles.use_denoising=True
scene.render.film_transparent=True
scene.render.resolution_x,scene.render.resolution_y=1728,576
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGBA'
scene.view_settings.look='AgX - Medium High Contrast'
output='Assets/Heliopause/Models/Resources/FreightGoods.png'
scene.render.filepath=str(Path(__file__).resolve().parents[2]/output)
bpy.ops.render.render(write_still=True)
