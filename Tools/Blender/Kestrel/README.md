# Kestrel

Open [Kestrel.blend](Kestrel.blend) in Blender. The saved scene contains the ship, its materials, a coastal hangar and fifteen cameras. The studio lights and building are hidden in the modelling viewport. No external libraries, linked textures or script permissions are required to open it. Verified in Blender 5.3.1.

## Inspect

- Select the **Kestrel** collection for the vessel. The bow faces negative X, the entry is on negative Y and the landing surface is at Z = 0. Units are metres.
- The parked model measures 27.06 m from nose to exhaust, 11.92 m across the hull and 6.10 m high. The deployed stair takes the overall width to 13.10 m.
- Use the **Forward quarter** camera for the exterior. **Pilot bays**, **Helm**, **Berth**, **Saloon**, **Washroom** and **Drive service** cover the occupied spaces. The Plan cutaway uses a visibility pass in the render script.
- Select any of the four objects named **undercarriage**. In Object Properties, change **Custom Properties** > **Compression** from 0 to 1. Each leg has a separate control. At 0 the foot rests on the floor. At 1 the piston reaches the end of its travel relative to the fixed hull. The stroke is 325 mm forward and 412 mm aft.

This is an editable design model. The engines are fixed ahead-thrust units with separate lift ports. The stair is deployed, doors are open and the helm displays are powered down. The [game export](Game/README.md) adapts this model for flight. The [inspection viewer](Viewer/README.md) shows the original design at berth.

## Reproduce

Run these commands from this directory on a Mac with Blender installed. Set BLENDER to the executable path for a different install. The separate output folder preserves edits to the supplied blend.

```sh
mkdir -p Build
KESTREL_OUT="$PWD/Build" sh Source/render.sh
/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --disable-autoexec "$PWD/Build/Kestrel.blend" --python-exit-code 1 --python "$PWD/clearance.py"
```

For a quick preview of one angle use

```sh
KESTREL_OUT="$PWD/Build" VIEWS=Bow FINAL='' SAVE='' WIDTH=960 SAMPLES=4 sh Source/render.sh
```

Set VIEWS to an empty string to rebuild only the model. Source/render.sh lists all available render names. Use FINAL='' to choose WIDTH and SAMPLES. By default the script writes to the parent of Source, including Kestrel.blend.

## Clearance test

The Blender check samples 15 routes at 7,849 points with a standing character capsule and sleeve probes. It checks floor continuity and headroom, along with the 12 stair rises of 187.5 mm. It allows for controller skin and step height. The check assumes open passages. The narrowest measured portal is the 1.006 m gap between the helm seats. Unity collision meshes and moving parts need their own tests.
