#!/bin/bash
# build.sh FOLDER : builds the Windows player on a Mac into FOLDER, which must not exist yet. The result is FOLDER/Heliopause.exe.
# Needs a Unity of the project's version with "Windows Build Support (Mono)". UNITY_EDITOR names another one than that of Unity Hub.
# Works on a copy of the project under Build/Windows, so the open project and the Mac player stay untouched.
# WINDOWS_STEAM=1 omits online Almanac answers for the Steam depot.
# WINDOWS_PROBE=1 puts GroundProbe.cs into the player, for a comparison of the land with a Mac. Never give that one to anybody.
# WINDOWS_RECORD=1 makes a slower development player that writes down the pipelines it needs, see PipelineRecorder.cs.
# WINDOWS_APIS=Direct3D12 builds for one graphics API only. WINDOWS_PROJECT names another place for the copy.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
out=${1:?Usage: build.sh FOLDER}
[[ ! -e "$out" ]] || { echo "Choose a new folder. Already exists at $out" >&2; exit 1; }
version=$(awk '$1=="m_EditorVersion:"{print $2}' "$root/ProjectSettings/ProjectVersion.txt")
unity=${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}
[[ -x "$unity" ]] || { echo "No Unity at $unity" >&2; exit 1; }
number=$(sed -nE 's/.*BuildNumber="([0-9]+)".*/\1/p' "$root/Assets/Heliopause/Runtime/Instruments.cs")
[[ "$number" =~ ^[0-9]{4}$ ]] || { echo "Cannot read the build number" >&2; exit 1; }
project=${WINDOWS_PROJECT:-$root/Build/Windows/project}
mkdir -p "$project" "$(dirname "$out")"
out=$(cd "$(dirname "$out")" && pwd)/$(basename "$out")
for part in Assets Packages ProjectSettings; do rsync -a --delete "$root/$part/" "$project/$part/"; done
cp "$root/Tools/Windows/WindowsBuilder.cs" "$project/Assets/Heliopause/Editor/"
cp "$root/Tools/Windows/"{GraphicsCheck,InterfaceLight}.cs "$project/Assets/Heliopause/Runtime/"
# Only ship recordings made for Windows. Metal lists cannot be used here.
for name in Pipelines{,First}{,Vulkan}.graphicsstate; do
    list="$project/Assets/Heliopause/Shore/Resources/$name"
    if [[ -f "$root/Tools/Windows/$name" ]]; then cp "$root/Tools/Windows/$name" "$list"
    else rm -f "$list" "$list.meta"; fi
done
[[ "${WINDOWS_RECORD:-}" != 1 ]] || cp "$root/Tools/Windows/PipelineRecorder.cs" "$project/Assets/Heliopause/Runtime/"
[[ "${WINDOWS_PROBE:-}" != 1 ]] || cp "$root/Tools/Windows/GroundProbe.cs" "$project/Assets/Heliopause/Runtime/"
# WINDOWS_ROUTE=1 isolates the automated keep or first landing player.
if [[ "${WINDOWS_ROUTE:-}" == 1 ]]; then
    mode=Keep
    [[ "${WINDOWS_RECORD:-}" != 1 ]] || mode=Record
    python3 -B "$root/Tools/Windows/route.py" "$project" "$mode"
fi
stage=$(mktemp -d "$(dirname "$out")/.windows.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
log=$out.log
echo "Building $number, log at $log"
code=0
WINDOWS_EXE="$stage/Heliopause.exe" "$unity" -batchmode -nographics -disable-audio -quit -buildTarget Win64 \
    -projectPath "$project" -logFile "$log" -executeMethod Heliopause.WindowsBuilder.Build || code=$?
bash "$root/Tools/Windows/messages.sh" "$log" || code=1
if [[ $code != 0 ]] || ! grep -q '^PASS completed' "$log" || [[ ! -f "$stage/Heliopause.exe" ]]; then
    echo "The Windows build failed with code $code. Read $log" >&2
    exit 1
fi
# Debug symbols and Burst's notes are for us and not for players.
mkdir -p "$out.symbols"
find "$stage" -maxdepth 1 \( -name '*DoNotShip*' -o -name '*_BackUpThisFolder*' -o -name '*.pdb' \) -exec mv {} "$out.symbols/" \;
printf '%s\r\n' "Heliopause $number" > "$stage/Build.txt"
if [[ "${WINDOWS_STEAM:-}" == 1 ]]; then cp "$stage/Build.txt" "$stage/Steam.txt"; fi
chmod 755 "$stage"
mv "$stage" "$out"
trap - EXIT
echo "Built $out/Heliopause.exe"
