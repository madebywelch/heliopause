"""Generate the folding weather station in metres.

    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/station.py -- Assets/Heliopause/Models/Station.fbx

The cassette is modelled about its own local origin. Shipyard places it at the
dock so the use target and removable assembly share the same transform.
"""

import sys
from math import cos, pi, radians, sin, tau
from pathlib import Path

import bpy
from mathutils import Matrix, Vector as V
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from vessel_geometry import (
    X, Y, Z, begin, cyl, export, hull_materials, loft, materials, plate, rim,
    rr, screw, select, stencil,
)

FRONT = X, Z, -Y
DOCK = Z * 1.31


def turned(mat, center, profile, sides=36):
    loft(mat, [[center + V((r*cos(i*tau/sides), r*sin(i*tau/sides), h))
                for i in range(sides)] for h, r in profile], smooth=True)


def tripod():
    # Spread three clevises around a radially flared central casting.
    turned("Dark", V(), [(.526,.047),(.532,.076),(.552,.099),(.607,.099),(.632,.069),(.66,.067)])
    for i in range(3):
        angle = i*tau/3
        outward = V((sin(angle),cos(angle),0))
        across = Z.cross(outward)
        pad = outward*.405
        toe, hip = pad+Z*.064, outward*.116+Z*.58
        turned("Black", pad, [(-.023,.064),(.009,.064),(.015,.059)])
        turned("Alloy", pad, [(.015,.059),(.021,.059),(.035,.039),(.04,.038)])
        for side in [-1,1]:
            # Fork ends and pivot bearings at both ends of the spar.
            lower = toe+side*across*.023
            upper = hip+side*across*.035
            plate("Iron", lower-Z*.016, .053,.073,.017, -.005,.005,(outward,Z,across))
            plate("Alloy", upper-outward*.021, .106,.063,.018, -.007,.007,(outward,Z,across))
            screw(lower+side*across*.006,side*across,.010)
            screw(upper+side*across*.008,side*across,.012)
        cyl("Steel", toe-.03*across, toe+.03*across, .009)
        cyl("Steel", hip-.043*across, hip+.043*across, .012)
        # A sliding lower rod enters the die-cast upper stay through a boot.
        d = (hip-toe).normalized()
        perp = across.cross(d)
        cyl("Steel", toe, toe.lerp(hip,.455), .015, 20)
        cyl("Iron", toe.lerp(hip,.38), toe.lerp(hip,.45), .023, 24, .026)
        loft("Orange", [[toe.lerp(hip,t)+across*x+perp*y for x,y in rr(w,h,.009,4)]
                        for t,w,h in [(.44,.04,.046),(.50,.041,.048),(.88,.052,.063),
                                      (.99,.052,.062),(1.025,.05,.036)]], bevel=.002)
        # A short diagonal brace locks the leg angle to the bottom collar.
        base, end = outward*.038+Z*.411, toe.lerp(hip,.55)
        cyl("Iron", base, end, .011, 16)
        cyl("Alloy", base, base.lerp(end,.54), .015, 16)
    turned("Alloy",V(),[(.392,.034),(.398,.046),(.430,.046),(.439,.035),(.53,.035)])
    turned("Steel",V(),[(.66,.046),(.69,.046),(.709,.04),(1.07,.04),(1.153,.079)])
    # Open-sided radiation shield, with air gaps around the sensor core.
    for i in range(6):
        turned("Ivory",Z*(.771+i*.039), [(0,.10),(.007,.10),(.019,.081),(.021,.04)])


def dock():
    # Depth is measured outwards from the mast along -Y. The return runs
    # all the way into the dock so the empty aperture has a real inner wall.
    plate("Iron",DOCK,.413,.295,.078,-.132,.058,FRONT,.012)
    rim("Bone",DOCK,.295,.177,.024,
        [(-.077,.063),(-.063,.079),(.09,.08),(.135,.068),(.142,.058),
         (.142,.014),(.133,0),(.052,0),(.052,.049),(-.077,.049)],FRONT)
    rim("Black",DOCK,.295,.177,.024,[(.079,.081),(.089,.081),(.089,.078),(.079,.078)],FRONT)
    plate("Black",DOCK,.294,.176,.023,.058,.063,FRONT)
    for i in range(-4,5):
        plate("Steel",DOCK+X*(i*.016),.006,.025,.002,.063,.068,FRONT,.0005)
    for side in [-1,1]:
        for sign in [-1,1]:
            screw(DOCK+X*(.167*side)+Z*(.102*sign)-Y*.142,-Y,.0074)
        # The opposing guide rails terminate at the contact block.
        plate("Alloy",DOCK+X*(.141*side),.013,.064,.004,.061,.131,FRONT)
    # Spindle and thrust bearing, clear of the rotating tail.
    turned("Dark",Z*1.468,[(0,.079),(.032,.079),(.045,.056),(.05,.046)])
    turned("Alloy",Z*1.518,[(0,.042),(.012,.042),(.027,.025),(.208,.025),(.218,.035),(.231,.035)])
    cyl("Steel",Z*1.749,Z*1.774,.019,24)


def cartridge():
    select("Cartridge")
    plate("Dark",V(),.263,.159,.016,-.061,.010,FRONT,.004)
    plate("Black",V(),.284,.166,.021,.010,.018,FRONT)
    plate("Orange",V(),.283,.162,.019,.018,.036,FRONT,.004)
    plate("Black",Z*.051,.197,.019,.008,.036,.040,FRONT,.001)
    plate("Phosphor",Z*.051,.187,.011,.005,.040,.044,FRONT,.001)
    stencil("WEATHER  LOG",Z*.024-Y*.0364, X,Z,.018,"Black")
    # Sweep a D-shaped pull through continuous bends, with two mounting bosses.
    path = [(-.106,.036)]
    for side in [-1,1]:
        for i in range(9):
            a = (i if side<0 else 8-i)*pi/16
            path.append((side*(.081+.025*cos(a)),.075+.025*sin(a)))
        plate("Dark",X*(side*.106)-Z*.027,.037,.059,.014,.036,.049,FRONT)
    path.append((.106,.036))
    loops = []
    for i,(x,y) in enumerate(path):
        a,b = path[max(0,i-1)], path[min(len(path)-1,i+1)]
        side = V((b[1]-a[1],b[0]-a[0],0)).normalized()
        loops.append([V((x,-y,-.027))+side*u+Z*v for u,v in rr(.018,.023,.008,4)])
    loft("Iron",loops,smooth=True)


def vane():
    select("Wind vane")
    # The blind bore clears the 38 mm axle by 1 mm on both sides.
    turned("Dark",Z*1.751,[(.025,.020),(0,.020),(0,.035),(.008,.041),(.066,.041),(.087,.032),(.091,.024)])
    cyl("Steel",V((0,-.221,1.79)),V((0,.305,1.79)),.011)
    cyl("Iron",V((0,-.177,1.79)),V((0,-.243,1.79)),.029,24,.020)
    cyl("Orange",V((0,-.243,1.79)),V((0,-.294,1.79)),.020,24,.003)
    # The orange tail points downwind. Its leading edge stops above the mast.
    profile = [(.104,-.014),(.249,-.079),(.344,-.079),(.307,.004),
               (.344,.122),(.241,.122),(.104,.016)]
    loft("Orange",[[V((x,y,1.79+z)) for y,z in profile] for x in [-.006,.006]],bevel=.003)


def clearance():
    # Exercise the actual bevelled meshes. Ignore only the fully seated pose
    # where the back of the memory cassette touches its electrical contacts.
    def geometry(name):
        mesh = bpy.data.objects[name].data
        return [v.co.copy() for v in mesh.vertices], [tuple(f.vertices) for f in mesh.polygons]

    body = BVHTree.FromPolygons(*geometry("Weather recorder"))
    cartridge_points, faces = geometry("Cartridge")
    for mm in range(1,201):
        offset = DOCK-Y*(.129+mm*.001)
        if body.overlap(BVHTree.FromPolygons([v+offset for v in cartridge_points],faces)):
            raise ValueError(f"Cartridge fouls the dock at {mm} mm")
    vane_points, faces = geometry("Wind vane")
    for angle in range(360):
        rotation = Matrix.Rotation(radians(angle),3,"Z")
        if body.overlap(BVHTree.FromPolygons([rotation@v for v in vane_points],faces)):
            raise ValueError(f"Vane fouls the bearing at {angle} degrees")
    print("PASS station clearance, 200 extraction poses and 360 wind headings")


if __name__ == "__main__":
    destination = begin("Station")
    hull_materials()
    light = materials["Phosphor"] = bpy.data.materials.new("Phosphor")
    light.diffuse_color = (.44,.95,.57,1)
    select("Weather recorder")
    tripod()
    dock()
    cartridge()
    vane()
    export(destination)
    clearance()
