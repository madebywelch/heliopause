#!/bin/bash
# build.sh FOLDER : builds the Linux player on a Mac into FOLDER, which must not exist yet. The result is FOLDER/Heliopause.x86_64.
# Needs a Unity of the project's version with "Linux Build Support (Mono)". UNITY_EDITOR names another one than that of Unity Hub.
# Works on a copy of the project under Build/Linux, so the open project and the Mac player stay untouched.
# LINUX_PROJECT names a dedicated project copy. LINUX_RECORD=1 stages the development flight for pipeline recording.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
out=${1:?Usage: build.sh FOLDER}
[[ ! -e "$out" ]] || { echo "Choose a new folder. Already exists at $out" >&2; exit 1; }
version=$(awk '$1=="m_EditorVersion:"{print $2}' "$root/ProjectSettings/ProjectVersion.txt")
unity=${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}
[[ -x "$unity" ]] || { echo "No Unity at $unity" >&2; exit 1; }
number=$(sed -nE 's/.*BuildNumber="([0-9]+)".*/\1/p' "$root/Assets/Heliopause/Runtime/Instruments.cs")
[[ "$number" =~ ^[0-9]{4}$ ]] || { echo "Cannot read the build number" >&2; exit 1; }
project=${LINUX_PROJECT:-$root/Build/Linux/project}
mkdir -p "$project" "$(dirname "$out")"
out=$(cd "$(dirname "$out")" && pwd)/$(basename "$out")
for part in Assets Packages ProjectSettings; do rsync -a --delete "$root/$part/" "$project/$part/"; done
cp "$root/Tools/Linux/LinuxBuilder.cs" "$project/Assets/Heliopause/Editor/"
resources="$project/Assets/Heliopause/Shore/Resources"
rm -f "$resources"/Pipelines{,First}.graphicsstate{,.meta}
if [[ -f "$root/Tools/Linux/Pipelines.graphicsstate" ]]; then
    cp "$root/Tools/Linux/Pipelines.graphicsstate" "$resources/"
fi
if [[ "${HELIOPAUSE_JOURNEY_BUILD:-}" == 1 ]]; then
    python3 -B "$root/Tools/Tests/Journey/stage.py" "$project"
    sed 's/^  productName: Heliopause$/  productName: HeliopauseJourney/' "$root/ProjectSettings/ProjectSettings.asset" > "$project/ProjectSettings/ProjectSettings.asset"
fi
if [[ "${HELIOPAUSE_PAD_BUILD:-}" == 1 ]]; then
    cp "$root/Tools/Tests/Pad/PadChecks.cs" "$root/Tools/Tests/Crew/FoulAir.cs" "$project/Assets/Heliopause/Runtime/"
    sed 's/^  productName: Heliopause$/  productName: HeliopausePad/' "$root/ProjectSettings/ProjectSettings.asset" > "$project/ProjectSettings/ProjectSettings.asset"
fi
if [[ "${HELIOPAUSE_HOME_BUILD:-}" == 1 ]]; then
    cp "$root"/Tools/Tests/Home/*.cs "$project/Assets/Heliopause/Runtime/"
fi
if [[ "${LINUX_RECORD:-}" == 1 ]]; then
    cp "$root/Tools/Windows/PipelineRecorder.cs" "$project/Assets/Heliopause/Runtime/"
    python3 -B "$root/Tools/Windows/route.py" "$project" Record
fi
stage=$(mktemp -d "$(dirname "$out")/.linux.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
log=$out.log
echo "Building $number, log at $log"
code=0
LINUX_EXE="$stage/Heliopause.x86_64" "$unity" -batchmode -nographics -disable-audio -quit -buildTarget Linux64 \
    -projectPath "$project" -logFile "$log" -executeMethod Heliopause.LinuxBuilder.Build || code=$?
bash "$root/Tools/Windows/messages.sh" "$log" || code=1
if [[ $code != 0 ]] || ! grep -q '^PASS completed' "$log" || [[ ! -f "$stage/Heliopause.x86_64" ]]; then
    echo "The Linux build failed with code $code. Read $log" >&2
    exit 1
fi
# Debug symbols and Burst's notes are for us and not for players.
mkdir -p "$out.symbols"
find "$stage" -maxdepth 1 \( -name '*DoNotShip*' -o -name '*_BackUpThisFolder*' -o -name '*.pdb' \) -exec mv {} "$out.symbols/" \;
printf '%s\r\n' "Heliopause $number" > "$stage/Build.txt"
chmod 755 "$stage" "$stage/Heliopause.x86_64"
mv "$stage" "$out"
trap - EXIT
grep '^PASS completed' "$log"
echo "Built $out/Heliopause.x86_64"
