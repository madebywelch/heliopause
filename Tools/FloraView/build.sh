#!/bin/bash
# SOURCE selects the flight assets. CACHE is a dedicated, reusable build directory.
# DEST accepts an app path or the directory in which to place Heliopause Viewer.app.
set -euo pipefail
tools=$(cd "$(dirname "$0")" && pwd -P)
root=$(cd "${SOURCE:-$tools/../..}" && pwd -P)
fail() { echo "$*" >&2; exit 1; }
[[ -f "$root/Assets/Scenes/Heliopause.unity" ]] || fail "Missing flight scene under $root."
version=$(awk '$1 == "m_EditorVersion:" {print $2}' "$root/ProjectSettings/ProjectVersion.txt")
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
[[ -x "$editor" ]] || fail "Set UNITY_EDITOR to the Unity $version executable."
for file in FloraView.cs FloraViewShip.cs FloraViewRain.shader BuildFloraView.cs; do
    [[ -f "$tools/$file" ]] || fail "Missing $tools/$file."
done

bundle=com.madebywelch.heliopause.viewer
name="Heliopause Viewer.app"
cache=${CACHE:-"$HOME/Library/Caches/$bundle"}
dest=${DEST:-"$root/Build/$name"}
[[ "$dest" == *.app ]] || dest="$dest/$name"
mkdir -p "$cache" "$(dirname "$dest")"
cache=$(cd "$cache" && pwd -P)
dest="$(cd "$(dirname "$dest")" && pwd -P)/$(basename "$dest")"
project="$cache/Game"
[[ ! -L "$project" && "$root/" != "$project/"* && "$root/" != "$dest/"* &&
    "$dest/" != "$project/"* && "$project/" != "$dest/"* ]] ||
    fail "Keep the build cache, application and checkout separate."
for dir in Assets Packages ProjectSettings; do
    [[ ! -L "$project/$dir" && "$project/" != "$root/$dir/"* && "$dest/" != "$root/$dir/"* ]] ||
        fail "Do not put the cache or output inside project files."
done
identifier() { plutil -extract CFBundleIdentifier raw -o - "$1/Contents/Info.plist"; }
if [[ -e "$dest" || -L "$dest" ]]; then
    [[ ! -L "$dest" && "$(identifier "$dest")" == "$bundle" ]] || fail "Refusing to replace $dest."
fi

mkdir "$cache/.running" || fail "Another build owns $cache."
trap 'rmdir "$cache/.running"' EXIT
mkdir -p "$project"
if [[ -z "$(ls -A "$project")" ]]; then touch "$project/.flora-build"; fi
[[ -f "$project/.flora-build" && ! -e "$project/Temp/UnityLockfile" ]] || fail "Choose an empty or idle viewer cache."

# Stage the models, materials and simulation data used by the viewer. Leave flight audio out.
for hull in Kestrel Sounder; do
    [[ -s "$root/Assets/Heliopause/Models/Resources/$hull.bytes" ]] || fail "Missing playable $hull geometry."
done
for dir in Assets Packages ProjectSettings; do
    rsync -a --delete --include='/Heliopause/Models/Resources.meta' --include='/Heliopause/Models/Resources/' \
        --include='/Heliopause/Models/Resources/Kestrel.bytes*' --include='/Heliopause/Models/Resources/Sounder.bytes*' \
        --include='/Heliopause/Models/Resources/Reedhart.bytes*' \
        --include='/Heliopause/Models/Resources/Sailback.bytes*' \
        --include='/Heliopause/Models/Resources/Tidecrown.bytes*' \
        --include='/Heliopause/Models/Resources/Frostback.bytes*' \
        --include='/Heliopause/Models/Resources/Riftstalker.bytes*' \
        --include='/Heliopause/Models/Resources/Ledgehorn.bytes*' \
        --include='/Heliopause/Models/Resources/Stonepip.bytes*' \
        --include='/Heliopause/Models/Resources/Mender.bytes*' \
        --include='/Heliopause/Models/Resources/Thimbleback.bytes*' \
        --include='/Heliopause/Models/Resources/Thatchcurl.bytes*' \
        --include='/Heliopause/Models/Resources/Ferndiver.bytes*' \
        --include='/Heliopause/Models/Resources/Galekite.bytes*' \
        --include='/Heliopause/Models/Resources/Lowmane.bytes*' \
        --exclude='/Heliopause/Models/Resources/*' \
        --include='/Heliopause/Shore/Resources.meta' --include='/Heliopause/Shore/Resources/' \
        --include='/Heliopause/Shore/Resources/Backsilver.shader*' \
        --include='/Heliopause/Shore/Resources/Ephemeris.bytes*' \
        --include='/Heliopause/Shore/Resources/HullSurface.shader*' \
        --include='/Heliopause/Shore/Resources/TouchPlate.shader*' \
        --include='/Heliopause/Shore/Resources/FaunaRig.shader*' --include='/Heliopause/Shore/Resources/Burrow.shader*' \
        --include='/Heliopause/Shore/Resources/ReedhartSkin.mat*' \
        --include='/Heliopause/Shore/Resources/SailbackSkin.mat*' \
        --include='/Heliopause/Shore/Resources/TidecrownSkin.mat*' \
        --include='/Heliopause/Shore/Resources/FrostbackSkin.mat*' \
        --include='/Heliopause/Shore/Resources/RiftstalkerSkin.mat*' \
        --include='/Heliopause/Shore/Resources/LedgehornSkin.mat*' \
        --include='/Heliopause/Shore/Resources/StonepipSkin.mat*' \
        --include='/Heliopause/Shore/Resources/MenderSkin.mat*' \
        --include='/Heliopause/Shore/Resources/ThimblebackSkin.mat*' \
        --include='/Heliopause/Shore/Resources/ThatchcurlSkin.mat*' \
        --include='/Heliopause/Shore/Resources/FerndiverSkin.mat*' \
        --include='/Heliopause/Shore/Resources/GalekiteSkin.mat*' \
        --include='/Heliopause/Shore/Resources/LowmaneSkin.mat*' \
        --exclude='/Heliopause/Shore/Resources/*' --exclude='Resources/' --exclude='Resources.meta' \
        --exclude='FloraView*.meta' --exclude='BuildFloraView.cs.meta' \
        "$root/$dir/" "$project/$dir/"
done
runtime="$project/Assets/Heliopause/Runtime"
editor_dir="$project/Assets/Heliopause/Editor"
cp -p "$tools/BuildFloraView.cs" "$editor_dir/"
for file in "$tools"/FloraView*.cs "$tools"/FloraView*.shader; do
    if [[ -f "$file" ]]; then cp -p "$file" "$runtime/"; fi
done
log="$cache/Unity.log"
mkdir -p "$project/Build"
echo "Building Heliopause Viewer with Unity $version. Log at $log"
: > "$log"
status=0
(cd "$project" && python3 -B "$tools/../Tests/guarded_unity.py" "$editor" -batchmode -disable-audio -quit -projectPath "$project" -logFile "$log" \
    -executeMethod Heliopause.BuildFloraView.Start) || status=$?
grep -E '^(VIEWER |.*error CS[0-9]+:|Shader error)' "$log" || true
if (( status != 0 )) || ! grep -q '^VIEWER Succeeded ' "$log"; then
    tail -n 25 "$log" >&2 || true
    fail "Viewer build failed (Unity exit $status). See $log."
fi
player="$project/Build/$name"
[[ "$(identifier "$player")" == "$bundle" && -x "$player/Contents/MacOS/Heliopause Viewer" ]] ||
    fail "Unexpected viewer bundle or executable."
rsync -ac --delete "$player/" "$dest/"
codesign --verify --deep --strict "$dest"
echo "Built $dest"
