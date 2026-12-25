# Kestrel flight geometry

The game and standalone viewer both load `Assets/Heliopause/Models/Resources/Kestrel.bytes` through `KestrelModel.Load`. Rebuilding the game does not require Blender.

## Rebuild the geometry

The source scene and its Python modules live together on the `design/kestrel` branch. These commands use its tested revision `59ec7a2de6825f89c3809bf4677b10f31f273b03` in a temporary directory and leave the active checkout on the game branch. Run from the repository root on macOS with Blender 5.3.1.

```sh
set -eu
design=$(mktemp -d)
revision=59ec7a2de6825f89c3809bf4677b10f31f273b03
git archive "$revision" Tools/Blender/Kestrel/Kestrel.blend Tools/Blender/Kestrel/Source | tar -x -C "$design"
scene="$design/Tools/Blender/Kestrel/Kestrel.blend"
exporter="$PWD/Tools/Blender/Kestrel/Game/export.py"
blender=/Applications/Blender.app/Contents/MacOS/Blender
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter"
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter" -- --check
```

Use only the second Blender command to check the committed model without changing it. Add `--inventory` after `--check` for per-part bounds, material parameters and triangle counts. The source scene has SHA-256 `9703303b1f89dc750cc5875f2d0996dd20c9e118b1a69506d7f707d4e9d26ffe`.

The export prepares the helm, aft machinery and boarding rig before fitting the curved deck, cabin lining, pressure doors and reactor. These operations leave the original scene intact. Blender coordinates map to ship metres as `(-y, z - 2.25, -x)`. Each moving object retains its pivot, parent path and one independently addressable mesh per material. Only repeated stationary trim shares draws. The two panoramic panes use the game's pressure glass shader. To verify the rendered result, build with `Tools/FloraView/build.sh` and switch to **Ship**. Inspect the bow, entry and stern presets, then use Shift and drag to pan across details.
