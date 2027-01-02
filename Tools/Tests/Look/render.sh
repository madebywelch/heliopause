#!/bin/bash
# Capture the suit, tracks, hull, plants and animals in clear daylight.
# HELIOPAUSE_LOOK_VIEWS=suit,tracks limits the run. The third argument reuses a
# project cache between runs, including one made by Lighting/render.sh.
# A new view is a method with [LookView("name")] in a *Views.cs of its own here,
# a partial class LookViews. No other file has to know it.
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
export HELIOPAUSE_SHIP=${HELIOPAUSE_SHIP:-Swift}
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
# Only the comparison project needs the old displaced shadow.
if [[ ${HELIOPAUSE_LOOK_VIEWS:-} == vesper-gravel ]]; then
    python3 - "$cache/Assets/Heliopause/Shore/Soil.hlsl" <<'PYTHON'
from pathlib import Path
import sys
path = Path(sys.argv[1])
source = path.read_text()
seat = '    float seat = 1-smoothstep(1,1.55,r);'
if source.count(seat) != 1:
    raise SystemExit("Check the gravel shadow comparison in Soil.hlsl")
source = source.replace('#define HELIOPAUSE_SOIL', '#define HELIOPAUSE_SOIL\nfloat _OldGravelCast;')
path.write_text(source.replace(seat, """    if (_OldGravelCast>0)
    {
        float2 old = d+sun*rise*.62;
        old = float2(c*old.x+s*old.y,c*old.y-s*old.x)*stretch;
        cast = 1-smoothstep(.62,1.02,length(old)/radius);
    }
""" + seat))
PYTHON
fi
# Exchange the expensive painted crown probes only inside the surveyed
# stands. Keep the broad ground tint and today's shader everywhere else.
if [[ ${HELIOPAUSE_LOOK_VIEWS:-} == crown-trial ]]; then
    python3 - "$cache/Assets/Heliopause/Shore/Regional.hlsl" <<'PYTHON'
from pathlib import Path
import sys
path = Path(sys.argv[1])
source = path.read_text()
uniform = 'float4 _CanopyPatch;'
detail = 'float detail = 1-smoothstep(520,1180,distanceToEye);'
if source.count(uniform) != 1 or source.count(detail) != 1:
    raise SystemExit("Check the canopy handover in Regional.hlsl")
source = source.replace(uniform, uniform + '\nfloat4 _TrialStand;')
path.write_text(source.replace(detail, detail + """
    float2 edge = abs(xz-_TrialStand.xy);
    if (willow && _TrialStand.w>0)
        detail *= smoothstep(_TrialStand.z-24,_TrialStand.z,max(edge.x,edge.y));"""))
PYTHON
fi
# Every script here comes along, a new one needs no line. What adds to LookViews
# is a script of the editor, the rest needs the game's internals and compiles
# beside them. farm/strict.sh runs the lines that begin with cp by themselves, so
# this stays one line.
cp "$tools/"*.{shader,compute} "$tools/../Ores/OreViews.cs" "$cache/Assets/Heliopause/Editor/"; for script in "$tools/"*.cs; do if grep -q 'partial class LookViews' "$script"; then cp "$script" "$cache/Assets/Heliopause/Editor/"; else cp "$script" "$cache/Assets/Heliopause/Runtime/"; fi; done
cp "$tools/../Storm/FlightSight.cs" "$tools/../Tracks/"{RutChecks,CrushChecks,DentViews,DentChecks,DentTrials,DentVan}.cs "$tools/../Sea/"{DryChecks,DryRules}.cs "$tools/../Crowd/CrowdChecks.cs" "$tools/../Rain/CabinRainChecks.cs" "$tools/../Audio/HomeAudioChecks.cs" "$tools/../Crew/"{FoulAir,GroundDigest}.cs "$tools/../Vehicles/"*.cs "$tools/../Ecology/"*.cs "$tools/../Snow/"Snow*.cs "$tools/../Ground/"*.cs "$tools/../Ores/"{OreSurvey,ReefChecks}.cs "$tools/../Turnstone/TurnstoneChecks.cs" "$cache/Assets/Heliopause/Runtime/"
echo '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]' >"$cache/Assets/Heliopause/Runtime/LookAccess.cs"
mkdir -p "$cache/Assets/Heliopause/Shore/Resources"
cp "$tools/../Ores/LodeProbe.shader" "$cache/Assets/Heliopause/Shore/Resources/"
# Request GPU timing on supporting platforms. Never change the source settings.
settings="$cache/ProjectSettings/ProjectSettings.asset"
sed 's/^  enableFrameTimingStats: 0$/  enableFrameTimingStats: 1/' "$settings" >"$settings.tmp"
mv "$settings.tmp" "$settings"
(cd "$cache" && shasum -a 256 "$scene" ProjectSettings/{GraphicsSettings,QualitySettings}.asset Assets/Heliopause/Editor/LookViews.cs) >"$out/inputs.sha256"
# A misspelt view would draw nothing and still pass. Say so before Unity starts.
python3 -B "$tools/names.py" "$source_root" "$cache" "${HELIOPAUSE_LOOK_VIEWS:-}" | tee "$out/failure.txt"
rm "$out/failure.txt"
run_look_editor() {
    local log=$1 status=0
    echo "Unity $version look views, log at $log"
    python3 -B "$tools/../guarded_unity.py" "$editor" -batchmode -projectPath "$cache" -logFile "$log" -executeMethod Heliopause.LookViews.Start || status=$?
    grep -E '^(LOOK |.*error CS[0-9]+:|Shader error)' "$log" || true
    if (( status != 0 )) || ! grep -q '^LOOK PASS$' "$log" || [[ -s "$out/failure.txt" ]]; then
        echo "Look views failed (Unity exit $status). See $log" >&2
        exit 1
    fi
}

# The paused crown camera lost its sky and distant sea after Low -> High.
# Keep the same project and slope, but start each preset with fresh render state.
if [[ ${HELIOPAUSE_LOOK_VIEWS:-} == crown-trial ]]; then
    HELIOPAUSE_CROWN_LEVEL=High run_look_editor "$out/unity.log"
    HELIOPAUSE_CROWN_LEVEL=Low run_look_editor "$out/unity-low.log"
else
    run_look_editor "$out/unity.log"
fi
