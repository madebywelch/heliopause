#!/bin/bash
# Capture the suit, tracks, hull, plants and animals in clear daylight.
# HELIOPAUSE_LOOK_VIEWS=suit,tracks limits the run. The third argument reuses a
# project cache between runs, including one made by Lighting/render.sh.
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
export HELIOPAUSE_LOOK="$out" HELIOPAUSE_SOURCE="$source_root"
# Stills can share the machine. Use HELIOPAUSE_SHARED=0 when the GPU times matter.
export HELIOPAUSE_SHARED=${HELIOPAUSE_SHARED:-1}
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
cp "$tools/TidefeltViews.cs" "$cache/Assets/Heliopause/Editor/"
cp "$tools/HemlingViews.cs" "$cache/Assets/Heliopause/Editor/"
cp "$tools/StoveViews.cs" "$tools/StoveRootCheck.cs" "$cache/Assets/Heliopause/Editor/"
cp "$tools/ShotViews.cs" "$tools/LookViews.cs" "$tools/BodyViews.cs" "$tools/OrbitViews.cs" "$tools/SizeViews.cs" "$tools/HourViews.cs" "$tools/NavViews.cs" "$tools/WreckViews.cs" "$tools/DrayViews.cs" "$tools/SwiftViews.cs" "$tools/FarViews.cs" "$tools/ShadeViews.cs" "$tools/ShadeProbe.compute" "$tools/GroundViews.cs" "$tools/SeenGround.shader" "$tools/TetherViews.cs" "$tools/OpenDoorViews.cs" "$tools/BlowoutViews.cs" "$tools/DriveViews.cs" "$tools/ContactViews.cs" "$tools/HoleViews.cs" "$tools/VisorViews.cs" "$tools/MirrorViews.cs" "$tools/CloudViews.cs" "$tools/CloudReference.shader" "$tools/MinuteViews.cs" "$tools/LifeCostViews.cs" "$tools/PlacesViews.cs" "$tools/LivesViews.cs" "$tools/ClimberViews.cs" "$tools/WingViews.cs" "$tools/NatureViews.cs" "$tools/MeetingViews.cs" "$tools/SwimViews.cs" "$tools/SeabedViews.cs" "$tools/SwimDepth.shader" "$tools/TitleViews.cs" "$tools/MenuViews.cs" "$tools/MenuDepth.shader" "$tools/ShoreViews.cs" "$tools/WadeViews.cs" "$tools/SurfViews.cs" "$tools/SeaProbe.shader" "$tools/../Ores/OreViews.cs" "$cache/Assets/Heliopause/Editor/"
cp "$tools/LumenSpace.cs" "$tools/FloraFinds.cs" "$cache/Assets/Heliopause/Runtime/"
cp "$tools/FloraPortraits.cs" "$tools/BacksilverViews.cs" "$tools/HoarbroomViews.cs" "$tools/HeathViews.cs" "$tools/WickwoodViews.cs" "$tools/WickwoodChecks.cs" "$cache/Assets/Heliopause/Editor/"
# These need the game's internals, so they compile beside them.
cp "$tools/CrashChecks.cs" "$tools/MoonViews.cs" "$tools/MateStage.cs" "$tools/../Tracks/RutChecks.cs" "$tools/../Sea/DryChecks.cs" "$tools/../Sea/DryRules.cs" "$tools/../Tracks/CrushChecks.cs" "$tools/../Tracks/"{DentViews,DentChecks,DentTrials}.cs "$tools/../Crowd/CrowdChecks.cs" "$tools/../Rain/CabinRainChecks.cs" "$tools/LeftViews.cs" "$tools/../Audio/HomeAudioChecks.cs" "$tools/../Crew/FoulAir.cs" "$tools/AirViews.cs" "$tools/HomeViews.cs" "$tools/PowerViews.cs" "$tools/KeepingViews.cs" "$tools/FrameViews.cs" "$tools/RobotViews.cs" "$tools/RobotPlay.cs" "$tools/RobotLooks.cs" "$tools/InsideViews.cs" "$tools/DoorFilm.cs" "$tools/WipeViews.cs" "$tools/../Vehicles/"*.cs "$tools/RoverViews.cs" "$tools/../Ecology/"*.cs "$tools"/../Snow/Snow*.cs "$tools/CrashTrials.cs" "$tools/../Ground/"*.cs "$tools/../Crew/GroundDigest.cs" "$tools/../Ores/OreSurvey.cs" "$tools/../Ores/ReefChecks.cs" "$tools/TurnstoneViews.cs" "$tools/../Turnstone/TurnstoneChecks.cs" "$cache/Assets/Heliopause/Runtime/"
echo '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]' >"$cache/Assets/Heliopause/Runtime/LookAccess.cs"
mkdir -p "$cache/Assets/Heliopause/Shore/Resources"
cp "$tools/../Ores/LodeProbe.shader" "$cache/Assets/Heliopause/Shore/Resources/"
# Request GPU timing on supporting platforms. Never change the source settings.
settings="$cache/ProjectSettings/ProjectSettings.asset"
sed 's/^  enableFrameTimingStats: 0$/  enableFrameTimingStats: 1/' "$settings" >"$settings.tmp"
mv "$settings.tmp" "$settings"
(cd "$cache" && shasum -a 256 "$scene" ProjectSettings/{GraphicsSettings,QualitySettings}.asset Assets/Heliopause/Editor/LookViews.cs) >"$out/inputs.sha256"
cp "$tools/HeronTable.cs" "$tools/HeronViews.cs" "$cache/Assets/Heliopause/Editor/"
cp "$tools/ChatViews.cs" "$cache/Assets/Heliopause/Editor/"
cp "$tools/ChatStage.cs" "$cache/Assets/Heliopause/Runtime/"
log="$out/unity.log"
echo "Unity $version look views, log at $log"
status=0
python3 -B "$tools/../guarded_unity.py" "$editor" -batchmode -projectPath "$cache" -logFile "$log" -executeMethod Heliopause.LookViews.Start || status=$?
grep -E '^(LOOK |.*error CS[0-9]+:|Shader error)' "$log" || true
if (( status != 0 )) || ! grep -q '^LOOK PASS$' "$log" || [[ -s "$out/failure.txt" ]]; then
    echo "Look views failed (Unity exit $status). See $log" >&2
    exit 1
fi
