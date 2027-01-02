#!/bin/bash
# Reproduce the cargo flight in a muted copy, including its own saves and player preferences.
set -euo pipefail
cd "$(dirname "$0")/../../.."

version=$(awk '$1=="m_EditorVersion:" {print $2}' ProjectSettings/ProjectVersion.txt)
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
timeout=${UNITY_TIMEOUT:-600}
[[ -x "$editor" ]] || { echo "Set UNITY_EDITOR to Unity $version." >&2; exit 2; }
[[ "$timeout" =~ ^[1-9][0-9]*$ ]] || { echo "UNITY_TIMEOUT must be a positive integer." >&2; exit 2; }
method=Heliopause.FreightChecks.Start
case "${HELIOPAUSE_FREIGHT_TEST:-flight}" in
    flight) : "${HELIOPAUSE_SHIP:=Swift}" ;;
    doors|gear) ;;
    exits) method=Heliopause.ExitChecks.Start ;;
    left|ramp|vehicles)
        [[ "${HELIOPAUSE_SHIP:-Dray}" == Dray ]] || { echo "$HELIOPAUSE_FREIGHT_TEST requires Dray." >&2; exit 2; }
        HELIOPAUSE_SHIP=Dray
        if [[ "$HELIOPAUSE_FREIGHT_TEST" == ramp ]]; then
            method=Heliopause.CargoRampChecks.Start
        elif [[ "$HELIOPAUSE_FREIGHT_TEST" == vehicles ]]; then
            method=Heliopause.VehicleChecks.Start
            # With -nographics, small rounding differences accumulate on the rough road.
            drive=trike-drive.txt
            if [[ "${HELIOPAUSE_HEADLESS:-0}" == 1 ]]; then drive=trike-drive-headless.txt; fi
            export HELIOPAUSE_TRIKE_DRIVE="$PWD/Tools/Tests/Vehicles/$drive"
        fi ;;
    sea) method=Heliopause.HelmChecks.Start
        [[ "${HELIOPAUSE_SHIP:-Kestrel}" =~ ^(Kestrel|Swift)$ && "${HELIOPAUSE_HEADLESS:-0}" != 1 ]] || { echo "sea requires Kestrel or Swift, and graphics." >&2; exit 2; } ;;
    clumsy|helm|launch) method=Heliopause.HelmChecks.Start ;;
    walk) method=Heliopause.WalkChecks.Start; : "${HELIOPAUSE_SHIP:=Kestrel}" ;;
    climb) method=Heliopause.ClimbChecks.Start ;;
    # Compares what is drawn with what stops a suit. Takes any hull the game knows.
    solid) : "${HELIOPAUSE_SHIP:=Dray}" ;;
    *) echo "Expected HELIOPAUSE_FREIGHT_TEST=flight, gear, doors, left, ramp, vehicles, clumsy, helm, launch, sea, climb, walk, exits or solid." >&2; exit 2 ;;
esac
case "${HELIOPAUSE_FREIGHT_TEST:-flight}/${HELIOPAUSE_SHIP:-}" in
    clumsy/) ships=(Swift Kestrel Dray Turnstone Heron) ;;
    clumsy/Swift|clumsy/Turnstone|clumsy/Heron) ships=("$HELIOPAUSE_SHIP") ;;
    launch/|launch/Kestrel|walk/Kestrel) ships=(Kestrel) ;;
    launch/*) echo "launch requires Kestrel." >&2; exit 2 ;;
    walk/Swift|walk/Dray|walk/Turnstone|walk/Heron) [[ "${HELIOPAUSE_WALK_PART:-}" == Boarding ]] || exit 2; ships=("$HELIOPAUSE_SHIP") ;;
    walk/*) echo "Unsupported walk hull." >&2; exit 2 ;;
    gear/) ships=(Swift Kestrel Dray Turnstone Heron Surveyor) ;;
    gear/Swift|gear/Heron|gear/Turnstone|gear/Surveyor) ships=("$HELIOPAUSE_SHIP") ;;
    sea/) ships=(Kestrel Swift) ;;
    sea/Swift) ships=(Swift) ;;
    exits/) ships=(Swift Kestrel Dray Turnstone) ;;
    */both|*/) ships=(Kestrel Dray) ;;
    flight/Swift|*/Kestrel|*/Dray|helm/Swift|helm/Surveyor|solid/Surveyor|solid/Swift|solid/Turnstone|solid/Heron|exits/Swift|exits/Turnstone|exits/Heron|exits/Surveyor)
        ships=("$HELIOPAUSE_SHIP") ;;
    *) echo "Unsupported hull for ${HELIOPAUSE_FREIGHT_TEST:-flight}: $HELIOPAUSE_SHIP" >&2; exit 2 ;;
esac

output=${HELIOPAUSE_FREIGHT_OUTPUT:-${TMPDIR:-/tmp}}
base=$(cd "$output" && pwd)
run=$(mktemp -d "$base/HeliopauseFreight.XXXXXXXX")
project="$run/project"
mkdir "$project"
pid=
cleanup() {
    if [[ -n "$pid" ]] && kill -TERM "$pid" 2>/dev/null; then
        sleep 3
        kill -KILL "$pid" 2>/dev/null || true
        wait "$pid" 2>/dev/null || true
    fi
    # The result is known. Leftover files must not turn a pass into a failure.
    rm -rf "$project" || echo "Could not delete all of $project" >&2
}
trap cleanup EXIT
trap 'exit 130' INT TERM HUP

options=(-batchmode -job-worker-count 3)
if [[ "${HELIOPAUSE_HEADLESS:-0}" == 1 ]]; then
    options+=(-nographics -disable-audio)
    echo "Headless freight QA logs at $run"
else
    echo "Freight QA screenshots and logs at $run"
fi
cp -R Assets Packages ProjectSettings "$project/"
sed -i.bak -E 's/^  m_Volume: .*/  m_Volume: 0/' "$project/ProjectSettings/AudioManager.asset"
sed -i.bak -E "s/^  productName: .*/  productName: HeliopauseFreightQA$$/" "$project/ProjectSettings/ProjectSettings.asset"
if [[ "$method" == Heliopause.ExitChecks.Start ]]; then
    cp Tools/Tests/Ramp/ExitChecks.cs "$project/Assets/Heliopause/Runtime/"
elif [[ "$method" == Heliopause.CargoRampChecks.Start ]]; then
    export HELIOPAUSE_DRAY_PART=ramp
    cp Tools/Tests/Ramp/CargoRampChecks.cs Tools/Tests/Dray/DrayChecks.cs "$project/Assets/Heliopause/Runtime/"
elif [[ "$method" == Heliopause.VehicleChecks.Start ]]; then
    if [[ "${HELIOPAUSE_SOLAR:-0}" != 1 ]]; then ships=(Dray-first Dray); fi
    cp Tools/Tests/Vehicles/*.cs Tools/Tests/Crew/FoulAir.cs "$project/Assets/Heliopause/Runtime/"
elif [[ "$method" == Heliopause.HelmChecks.Start ]]; then
    cp Tools/Tests/Helm/*.cs "$project/Assets/Heliopause/Runtime/"
elif [[ "$method" == Heliopause.ClimbChecks.Start ]]; then
    cp Tools/Tests/Climb/ClimbChecks.cs "$project/Assets/Heliopause/Runtime/"
elif [[ "$method" == Heliopause.WalkChecks.Start ]]; then
    cp Tools/Tests/Walk/*.cs "$project/Assets/Heliopause/Runtime/"
else
    cp Tools/Tests/Crew/FoulAir.cs "$project/Assets/Heliopause/Runtime/"
    cp Tools/Tests/Freight/*.cs "$project/Assets/Heliopause/Editor/"
fi
for ship in "${ships[@]}"; do
    export HELIOPAUSE_SHIP="${ship%-first}" HELIOPAUSE_SITE_SEED=1
    if [[ "${HELIOPAUSE_FREIGHT_TEST:-}" == clumsy ]]; then export HELIOPAUSE_SITE_SEED=987735; fi
    if [[ "$ship" == Dray-first ]]; then export HELIOPAUSE_FIRST_DRIVE=1; else unset HELIOPAUSE_FIRST_DRIVE; fi
    export HELIOPAUSE_CAPTURES="$run/$ship"
    export HELIOPAUSE_SAVE_ROOT="$run/$ship/profile"
    mkdir -p "$HELIOPAUSE_SAVE_ROOT"
    log="$run/$ship/game.log"
    grep -q '^  m_Volume: 0$' "$project/ProjectSettings/AudioManager.asset"
    grep -q '^  productName: HeliopauseFreightQA' "$project/ProjectSettings/ProjectSettings.asset"
    echo "Running $ship"
    python3 -B Tools/Tests/guarded_unity.py "$editor" "${options[@]}" -projectPath "$project" -logFile "$log" \
        -executeMethod "$method" &
    pid=$!
    deadline=$((SECONDS + timeout))
    while kill -0 "$pid" 2>/dev/null; do
        if (( SECONDS >= deadline )); then
            echo "Unity exceeded ${timeout}s. See $log" >&2
            exit 124
        fi
        sleep 1
    done
    status=0
    wait "$pid" || status=$?
    pid=
    grep -E '^(PASS |FAIL |HELM |WALK |CAPTURE |RAMP |.*error CS[0-9]+:|Shader error|Unhandled exception during build:)' "$log" || true
    if (( status != 0 )) || ! grep -q '^PASS completed$' "$log"; then
        echo "Freight QA failed for $ship (Unity exit $status). See $log" >&2
        exit 1
    fi
done
