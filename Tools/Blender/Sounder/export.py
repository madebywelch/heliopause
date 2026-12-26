"""Build the Sounder exterior on Kestrel's shared rig, without copying the cabin."""
import argparse
import filecmp
import gzip
from pathlib import Path
import runpy
import sys
import tempfile

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
RIG = HERE.parent / "Kestrel"
TARGET = HERE.parents[2] / "Assets/Heliopause/Models/Resources/Sounder.bytes"
sys.dont_write_bytecode = True
sys.path.insert(0,str(RIG / "Source"))
sys.path.insert(0,str(HERE))
import bow
import loft
import pods
import stern
import spine
import shipcut
import sounder_bulkhead
import sounder_drives

kst = runpy.run_path(str(RIG / "Game/export.py"))


def export(group,target,inventory):
    materials, batches, pivots = {}, {}, {}
    for obj in group.objects:
        mesh = obj.data
        material = mesh.materials[0]
        name = obj["part"]
        pivot, data, indices, _ = kst['geometry'](mesh,obj.matrix_world)
        upper = name.startswith(("Crown fairing","Topsides")) or name in {
            "Refractor.007","Refractor.008","Refractor.017","Refractor.018"}
        path = "Kestrel/Upper aeroshell" if upper else "Kestrel/Lower monocoque"
        if name.startswith("Sounder / Engineering"):
            path = "Kestrel/Engineering"
        key = (path,name,"",material.name)
        batches[key] = [data[indices.ravel()]]
        pivots[key] = pivot
        materials[material.name] = kst['finish'](material)
    removed = shipcut.donor(TARGET.with_name("Kestrel.bytes"),materials,batches,pivots,sounder_bulkhead.adapt)
    with target.open("wb") as stream, gzip.GzipFile(filename="",fileobj=stream,mode="wb",compresslevel=4,mtime=0) as file:
        shipcut.omissions(file,removed)
        kst['write'](file,materials,batches,pivots,inventory)
    print("Sounder",len(batches),"draws",sum(len(p[0])//3 for p in batches.values()),"triangles")


def render(directory,samples):
    for section in ("helm","aft","boarding","deck","liner","pressure","core"):
        runpy.run_path(str(RIG/"Game"/(section+".py")))["prepare"]()
    for name in sounder_bulkhead.COMPRESSORS:
        bpy.data.objects[name].hide_render = True
    # The authored stair is extended in the hangar. Park both leaves in
    # their jambs at the matching full-deployment position.
    for label,sign in (("Aft",1),("Fore",-1)):
        for blade,travel in enumerate((.991,.526)):
            bpy.data.objects[f"Wind shutter {label} {blade}"].location.x += sign*travel
    for index in (0,5,7,8,10,15,17,18):
        suffix = f".{index:03d}" if index else ""
        for part in (*shipcut.SOCKETS,"Refractor"):
            bpy.data.objects[part+suffix].hide_render = True
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.cycles.device = 'CPU'
    scene.render.resolution_x,scene.render.resolution_y = 1680,864
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    directory.mkdir(parents=True,exist_ok=True)
    for label,pos,target,lens in (
        ("quarters",(-27,-34,7.8),(-1.63,0,2.87),43),
        ("starboard",(-7,-43,4.95),(.72,0,2.91),40),
        ("stern",(25,-31,8.22),(5.18,0,2.93),39),
    ):
        camera = scene.camera
        camera.data.type = 'PERSP'
        camera.data.lens = lens
        # The hangar piers are between the stern camera and the craft.
        camera.data.clip_start = 14
        camera.data.dof.use_dof = False
        camera.location = pos
        camera.rotation_euler = (Vector(target)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath = str(directory/(label+".png"))
        bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check",action="store_true")
    parser.add_argument("--inventory",action="store_true")
    parser.add_argument("--preview",type=Path)
    parser.add_argument("--samples",type=int,default=16)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    if not bpy.app.background or "Kestrel" not in bpy.data.collections:
        parser.error("Pass Tools/Blender/Kestrel/Kestrel.blend to Blender in background mode")
    loft.palette()
    bow.build()
    pods.build()
    stern.build()
    spine.build()
    sounder_bulkhead.build()
    sounder_drives.build()
    group = loft.assemble()
    temp = HERE.parents[2] / "Temp"
    temp.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=temp) as scratch:
        candidate = Path(scratch) / TARGET.name
        export(group,candidate,args.inventory)
        if TARGET.exists() and filecmp.cmp(TARGET,candidate,shallow=False):
            print("VERIFIED",TARGET,TARGET.stat().st_size)
        elif args.check:
            raise ValueError(f"Stale or absent Sounder geometry at {TARGET}")
        else:
            candidate.replace(TARGET)
            print("WROTE",TARGET,TARGET.stat().st_size)
    if args.preview:
        render(args.preview,args.samples)


if __name__=="__main__":
    main()
