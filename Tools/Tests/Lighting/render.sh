#!/bin/bash
# Compare serialized scenes without opening the source project in Unity.
# Use the same idle cache for consecutive runs, one empty output per pass.
# The first run can import the project. Keep a GPU available for -batchmode.
# Each pass saves camera PNGs, raw render intervals, timings.csv and unity.log.
# The wall column measures Editor throughput, including presentation and stalls.
# GPU timing comes from Unity's asynchronous frame history when supported.
set -euo pipefail
tools=$(cd "$(dirname "$0")" && pwd -P)
[[ $# -eq 2 || $# -eq 3 ]] || { echo "Usage: $0 SOURCE EMPTY_OUTPUT [LIGHTING_CACHE]" >&2; exit 2; }
source_root=$(cd "$1" && pwd -P)
scene=Assets/Scenes/Heliopause.unity
[[ -f "$source_root/$scene" ]] || { echo "Missing $scene" >&2; exit 2; }
version=$(awk '$1 == "m_EditorVersion:" {print $2}' "$source_root/ProjectSettings/ProjectVersion.txt")
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
[[ -x "$editor" ]] || { echo "Set UNITY_EDITOR to the Unity $version executable." >&2; exit 2; }
mkdir -p "$2"
out=$(cd "$2" && pwd -P)
export HELIOPAUSE_LIGHTING="$out"
[[ -z "$(ls -A "$out")" ]] || { echo "Choose an empty output directory." >&2; exit 2; }
cache=${3:-"$out/project"}
mkdir -p "$cache"
cache=$(cd "$cache" && pwd -P)
for part in Assets Packages ProjectSettings; do
    if [[ "$cache/" == "$source_root/$part/"* || "$source_root/" == "$cache/$part/"* ||
          "$out/" == "$cache/$part/"* || -L "$cache/$part" ]]; then
        echo "Keep source, output and cache project files separate." >&2
        exit 2
    fi
done
if [[ -z "$(ls -A "$cache")" ]]; then touch "$cache/.lighting-cache"; fi
[[ "$cache" != "$source_root" && "$cache" != "$out" && -f "$cache/.lighting-cache" && ! -f "$cache/Temp/UnityLockfile" ]] ||
    { echo "Choose an empty or idle lighting cache." >&2; exit 2; }
mkdir "$cache/.running" || { echo "Another render owns this cache." >&2; exit 2; }
trap 'rmdir "$cache/.running"' EXIT
for part in Assets Packages ProjectSettings; do
    rsync -a --delete "$source_root/$part/" "$cache/$part/"
done
cp "$tools/LightingChecks.cs" "$cache/Assets/Heliopause/Editor/"
# Request GPU timing on supporting platforms. Never change the source settings.
settings="$cache/ProjectSettings/ProjectSettings.asset"
sed 's/^  enableFrameTimingStats: 0$/  enableFrameTimingStats: 1/' "$settings" >"$settings.tmp"
mv "$settings.tmp" "$settings"
(cd "$cache" && shasum -a 256 "$scene" ProjectSettings/{GraphicsSettings,QualitySettings}.asset Assets/Heliopause/Editor/LightingChecks.cs) >"$out/inputs.sha256"
log="$out/unity.log"
echo "Unity $version lighting checks, log at $log"
status=0
python3 -B "$tools/../guarded_unity.py" "$editor" -batchmode -projectPath "$cache" -logFile "$log" -executeMethod Heliopause.LightingChecks.Start || status=$?
grep -E '^(LIGHTING |.*error CS[0-9]+:|Shader error)' "$log" || true
if (( status != 0 )) || ! grep -q '^LIGHTING PASS$' "$log" || [[ -s "$out/failure.txt" ]]; then
    echo "Lighting checks failed (Unity exit $status). See $log" >&2
    exit 1
fi
