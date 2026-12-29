# Sounder freighter

Sounder keeps Kestrel's forward cabin, drives, sliding boarding hatch and landing assemblies. Its freighter hull adds a reinforced bow, raised bridge, dorsal girder, cargo shoulders and open loading portal. The painted outer doors use the same finish IDs as the hull.

The exporter cuts Kestrel's aft deck and pressure vessel at ship Z = -9.30 m, preserving the wing roots outside X = ±2.47 m. It moves the reactor and control stack off the centreline. The SND1 header lists removed components and the KST1 payload supplies their replacements. Runtime loading matches path, part and finish to keep the cutter intact and to let visitors switch ships.

Every Kestrel part that this file neither replaces nor removes also appears on Sounder. Kestrel's hull plates stay where Sounder shows Kestrel's skin and take Sounder's paint. `PLATING` in `shipcut.py` holds the regions where they end, just before Sounder's own skin rises through the laminate, and the cut closes their sides. After adding a part to Kestrel's skin or engines, rebuild Sounder and look at the hold, the roof, the bow and the engines.

Sounder replaces both of Kestrel's long compressors in full. Each outboard engine bank has two transverse induction stages, bolted to the side liner and deck, with paired coolant feeds to a shared header. Do not crop the old compressors at the loading arch. That leaves their exposed ends disconnected.

Kestrel's fixed engine pair moves 1.20 m outboard and 0.20 m up, to the middle of the opening in each cargo shoulder. `SEAT` in `shipcut.py` moves the cowls with their clamp bands and heat tiles, and `KestrelDrives.Seat` moves the exhaust, dust, sound and contacts. The ship check fails if the two differ, or if a pair is off the centre of its opening. `pods.py` builds the clamp ring and rubber bellows from the engine's own loft, and the wing ends in the cleft between the hold and the housing (`STUB`).

## Rebuild

Run `python3 Tools/Blender/shipyard.py build Sounder --unity` for a staged build and isolated camera checks. Inspect the `Sounder-manifold.png` and `Sounder-engineering.png` views for connections to the liner and clearance through the arch. The bay view captures the bare opening first. The remaining views include the static hold fittings and closed gate.

### Direct Blender export

The exporter reads the checked-in `Kestrel.bytes`. After changing the shared ship, [rebuild Kestrel](../Kestrel/Game/README.md) first. From the repository root with Blender 5.3.1, use the design scene without saving over it.

```sh
set -eu
blender=/Applications/Blender.app/Contents/MacOS/Blender
scene=Tools/Blender/Kestrel/Kestrel.blend
exporter=Tools/Blender/Sounder/export.py
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter"
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter" -- --check
```

The first command writes `Assets/Heliopause/Models/Resources/Sounder.bytes`. The second checks a byte-for-byte rebuild. Add `--inventory` for mesh bounds or `--preview /tmp/sounder --samples 16` for three Cycles views of the exterior at berth. Use Unity to check the cutaway, hold lining, powered ramp, live cockpit screens and control thrusters.

To check the cutting algorithm on known shapes without opening a scene, run the following command.

```sh
"$blender" -b --factory-startup --disable-autoexec --python-exit-code 1 --python Tools/Tests/Sounder/check_crop.py
```

## Verify in Unity

The batch check loads both hulls in an empty scene. It tests the visitor swaps, walking contacts, freight clearance, four sliding covers, pressure liner and lights, then casts rays at all sixteen control ports. It also runs the ocean shader against both panoramas, the exposed deck and points outside the ship to detect leaking windows or a rectangular shadow. It captures matching cameras with stairs extended and folded.

```sh
set -eu
testdir=$(mktemp -d)
project="$testdir/project"
mkdir "$project"
cp -R Assets Packages ProjectSettings "$project/"
cp Tools/Tests/Sounder/SounderChecks.cs "$project/Assets/Heliopause/Runtime/"
cp Tools/Tests/Shipyard/Waterline* "$project/Assets/Heliopause/Runtime/"
editor=/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity
HELIOPAUSE_SHIP=Kestrel HELIOPAUSE_CAPTURES="$testdir" "$editor" \
    -batchmode -noaudio -quit -projectPath "$project" -logFile "$testdir/check.log" \
    -executeMethod Heliopause.SounderChecks.Run
grep '^PASS ship geometry' "$testdir/check.log"
echo "$testdir"
```
