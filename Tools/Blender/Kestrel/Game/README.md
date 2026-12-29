# Kestrel flight geometry

The game and standalone viewer both load `Assets/Heliopause/Models/Resources/Kestrel.bytes` through `KestrelModel.Load`. Rebuilding the game does not require Blender.

## Rebuild the geometry

The [source scene](../Kestrel.blend) and [design modules](../Source/) are included in the repository. Run from the repository root on macOS with Blender 5.3.1.

```sh
set -eu
scene="$PWD/Tools/Blender/Kestrel/Kestrel.blend"
exporter="$PWD/Tools/Blender/Kestrel/Game/export.py"
blender=/Applications/Blender.app/Contents/MacOS/Blender
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter"
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter" -- --check
```

Use only the second Blender command to check the committed model without changing it. Add `--inventory` after `--check` for per-part bounds, material parameters and triangle counts. The source scene has SHA-256 `9703303b1f89dc750cc5875f2d0996dd20c9e118b1a69506d7f707d4e9d26ffe`.

The export prepares the helm, aft machinery and boarding rig before fitting the curved deck, cabin lining, pressure doors and reactor. `boarding.py` closes the hull below the side door with `apron`. Its slot, track and outer face have to match the seat `cutter` in `BoardingLadder.cs`, which hangs the ladder 10 mm or more clear of the plates, and the collider `Threshold` in `KestrelBoarding.cs`. `hullwork.py` then lays the hull plates, window frames and entry coaming, and `cabinwork.py` the panels, rib shoes, cable trays and the margin plank that closes the deck edge against the hull. The hull chart of the design jumps where the crown meets the window cap and the wing root, so place new skin parts with `P`, `normal` and `reach` from `hullwork.py`, never with the chart itself. Send parts forward of x = -8.8 through `helm.fair`, which raises them with the roof. Leave the wall flat at every place in `KestrelPlates.cs`, because a touch plate stands only 6 mm proud. The game also hangs the printer on the lobby wall (`Printer` in `ShipType.cs`) and draws the control ports on the skin (`CutterPorts` in `KestrelDrives.cs`). `lobby` keeps the wall bare behind the first, and `seats` ends the plates round the second from the table `PORTS`, so move them together. [Rebuild Sounder](../../Sounder/README.md) after every export, since she borrows these parts. These operations leave the original scene intact. Blender coordinates map to ship metres as `(-y, z - 2.25, -x)`. Each moving object retains its pivot, parent path and one independently addressable mesh per material. Only repeated stationary trim shares draws. The two panoramic panes use the game's pressure glass shader. To verify the rendered result, build with `Tools/FloraView/build.sh` and switch to **Ship**. Inspect the bow, entry and stern presets, then use Shift and drag to pan across details.
