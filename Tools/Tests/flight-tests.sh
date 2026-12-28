#!/bin/bash
# Run in a fresh copy, even if the working project is open in the editor.
set -euo pipefail
cd "$(dirname "$0")/../.."

# Nothing may be keyboard only. All input goes through Hands.
python3 -B Tools/Tests/Pad/reads.py

version=$(awk '$1 == "m_EditorVersion:" { print $2 }' ProjectSettings/ProjectVersion.txt)
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
limit=${UNITY_TIMEOUT:-600}
[[ -x "$editor" ]] || { echo "Set UNITY_EDITOR to the Unity $version executable." >&2; exit 2; }
[[ "$limit" =~ ^[1-9][0-9]*$ ]] || { echo "UNITY_TIMEOUT must be a positive integer in seconds." >&2; exit 2; }

# The original flight path exercises the shared simulation. The second replay
# flies the production hull with its distinct controls and moving geometry.
case "${HELIOPAUSE_SHIP:-both}" in
    both)
        HELIOPAUSE_SHIP=Surveyor bash Tools/Tests/flight-tests.sh
        HELIOPAUSE_SHIP=Kestrel bash Tools/Tests/flight-tests.sh
        exit 0 ;;
    # The hauler shares no deck with the others and brings its own replay.
    Kestrel|Surveyor|Dray) echo "Airframe $HELIOPAUSE_SHIP" ;;
    *) echo "Use Kestrel, Surveyor or Dray for HELIOPAUSE_SHIP" >&2; exit 2 ;;
esac

project=$(mktemp -d "${TMPDIR:-/tmp}/Heliopause.XXXXXXXX")
log="$project.log"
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

echo "Unity $version flight tests, log at $log"
cp -R Assets Packages ProjectSettings "$project/"
# Force silence before the first script or audio source initializes.
sed -i.bak -E 's/^  m_Volume: .*/  m_Volume: 0/' "$project/ProjectSettings/AudioManager.asset"
grep -q '^  m_Volume: 0$' "$project/ProjectSettings/AudioManager.asset"
if [[ "$HELIOPAUSE_SHIP" == Dray ]]; then
    method=Heliopause.DrayChecks.Start
    # Beside the game, whose internals it reads.
    cp Tools/Tests/Dray/DrayChecks.cs "$project/Assets/Heliopause/Runtime/"
else
    method=Heliopause.RunChecks.Start
    cp Tools/Tests/RunChecks.cs "$project/Assets/Heliopause/Editor/"
fi
# The ore checks need the ground's internals, so they compile beside them.
cp Tools/Tests/Ores/OreSurvey.cs Tools/Tests/Ores/ReefChecks.cs "$project/Assets/Heliopause/Runtime/"
# These reach internal types, so they compile with the game.
cp Tools/Tests/Moon/MoonChecks.cs "$project/Assets/Heliopause/Runtime/"
# Play mode controls the exit status. Passing -quit would skip the coroutine.
python3 -B Tools/Tests/guarded_unity.py "$editor" -batchmode -projectPath "$project" -logFile "$log" -executeMethod "$method" &
pid=$!
deadline=$((SECONDS + limit))
while kill -0 "$pid" 2>/dev/null; do
    if (( SECONDS >= deadline )); then
        echo "Unity exceeded ${limit}s. See $log" >&2
        tail -n 20 "$log" >&2 || true
        exit 124
    fi
    sleep 1
done
status=0
wait "$pid" || status=$?
pid=
grep -E '^(PASS |FAIL |.*error CS[0-9]+:|Shader error)' "$log" || true
# A shader that Metal refuses draws nothing, and every new attempt costs more than the last.
if grep -m1 -A2 '^program_source:.*error:' "$log"; then
    echo "FAIL a shader does not compile on this machine's graphics driver"
    status=1
fi
if (( status != 0 )) || ! grep -q '^PASS completed$' "$log"; then
    echo "Flight tests failed (Unity exit $status). See $log" >&2
    tail -n 20 "$log" >&2 || true
    exit 1
fi
rm -f "$log"
