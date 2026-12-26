# Sounder freighter

Sounder shares Kestrel's pressure vessel, cabin and landing assemblies. The additional KST1 layer contains the new bow, bridge visor, cargo shoulders and relocated lights. The loader replaces matching fixtures by path, name and finish to keep one working lamp at each location.

## Rebuild

From the repository root with Blender 5.3.1, use the original design scene without saving over it.

```sh
set -eu
blender=/Applications/Blender.app/Contents/MacOS/Blender
scene=Tools/Blender/Kestrel/Kestrel.blend
exporter=Tools/Blender/Sounder/export.py
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter"
"$blender" -b --factory-startup --disable-autoexec "$scene" --python-exit-code 1 --python "$exporter" -- --check
```

The first command writes `Assets/Heliopause/Models/Resources/Sounder.bytes`. The second checks a byte-for-byte rebuild. Add `--inventory` for mesh bounds or `--preview /tmp/sounder --samples 16` for three Cycles views of the assembled model. Unity supplies the live cockpit screens and control thrusters.

## Verify in Unity

The batch check loads both ships, tests the visitor and walking colliders, checks the light count, and casts rays at the sixteen control ports. It renders both hulls at the same six camera positions.

```sh
set -eu
testdir=$(mktemp -d)
project="$testdir/project"
mkdir "$project"
cp -R Assets Packages ProjectSettings "$project/"
cp Tools/Tests/Sounder/SounderChecks.cs "$project/Assets/Heliopause/Runtime/"
editor=/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity
HELIOPAUSE_SHIP=Kestrel HELIOPAUSE_CAPTURES="$testdir" "$editor" \
    -batchmode -noaudio -quit -projectPath "$project" -logFile "$testdir/check.log" \
    -executeMethod Heliopause.SounderChecks.Run
grep '^PASS ship geometry' "$testdir/check.log"
echo "$testdir"
```
