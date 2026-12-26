#!/bin/bash
# Reproduce the freight handoff in a muted copy, including its own saves and player preferences.
set -euo pipefail
cd "$(dirname "$0")/../../.."

version=$(awk '$1=="m_EditorVersion:" {print $2}' ProjectSettings/ProjectVersion.txt)
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
timeout=${UNITY_TIMEOUT:-600}
[[ -x "$editor" ]] || { echo "Set UNITY_EDITOR to Unity $version." >&2; exit 2; }
[[ "$timeout" =~ ^[1-9][0-9]*$ ]] || { echo "UNITY_TIMEOUT must be a positive integer." >&2; exit 2; }
method=Heliopause.FreightChecks.Start
case "${HELIOPAUSE_FREIGHT_TEST:-flight}" in
    flight) ;;
    customs)
        [[ "${HELIOPAUSE_SHIP:-Sounder}" == Sounder ]] || { echo "Customs requires Sounder." >&2; exit 2; }
        HELIOPAUSE_SHIP=Sounder ;;
    racks)
        method=Heliopause.RackChecks.Start
        HELIOPAUSE_SHIP=${HELIOPAUSE_SHIP:-Kestrel} ;;
    *) echo "Expected HELIOPAUSE_FREIGHT_TEST=flight, customs or racks." >&2; exit 2 ;;
esac
case "${HELIOPAUSE_SHIP:-both}" in
    both) ships=(Kestrel Sounder) ;;
    Kestrel|Sounder) ships=("$HELIOPAUSE_SHIP") ;;
    *) echo "Expected HELIOPAUSE_SHIP=Kestrel, Sounder or both." >&2; exit 2 ;;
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
    rm -rf "$project"
}
trap cleanup EXIT
trap 'exit 130' INT TERM HUP

echo "Freight QA screenshots and logs at $run"
cp -R Assets Packages ProjectSettings "$project/"
sed -i.bak -E 's/^  m_Volume: .*/  m_Volume: 0/' "$project/ProjectSettings/AudioManager.asset"
sed -i.bak -E "s/^  productName: .*/  productName: HeliopauseFreightQA$$/" "$project/ProjectSettings/ProjectSettings.asset"
if [[ "$method" == Heliopause.RackChecks.Start ]]; then
    cp Tools/Tests/Racks/RackChecks.cs "$project/Assets/Heliopause/Editor/"
else
    cp Tools/Tests/Routes/FreightRouteChecks.cs "$project/Assets/Heliopause/Runtime/"
    cp Tools/Tests/Freight/FreightChecks.cs Tools/Tests/Customs/CustomsChecks.cs "$project/Assets/Heliopause/Editor/"
fi
for ship in "${ships[@]}"; do
    export HELIOPAUSE_SHIP="$ship" HELIOPAUSE_SITE_SEED=1
    export HELIOPAUSE_CAPTURES="$run/$ship"
    export HELIOPAUSE_SAVE_ROOT="$run/$ship/profile"
    mkdir -p "$HELIOPAUSE_SAVE_ROOT"
    log="$run/$ship/game.log"
    grep -q '^  m_Volume: 0$' "$project/ProjectSettings/AudioManager.asset"
    grep -q '^  productName: HeliopauseFreightQA' "$project/ProjectSettings/ProjectSettings.asset"
    echo "Running $ship"
    "$editor" -batchmode -job-worker-count 3 -projectPath "$project" -logFile "$log" \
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
    grep -E '^(PASS |FAIL |CAPTURE |.*error CS[0-9]+:|Shader error|Unhandled exception during build:)' "$log" || true
    if (( status != 0 )) || ! grep -q '^PASS completed$' "$log"; then
        echo "Freight QA failed for $ship (Unity exit $status). See $log" >&2
        exit 1
    fi
done
