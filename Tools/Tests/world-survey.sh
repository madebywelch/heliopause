#!/bin/bash
# Render a local comparison gallery without opening the working project.
# Usage: Tools/Tests/world-survey.sh <empty-directory> [0:seed 1:seed 2:seed 3:seed ...]
# Omit the list to survey all playable worlds and ten additional profiles.
set -euo pipefail

fail() { echo "$*" >&2; exit 2; }
[[ $# -gt 0 && -n "$1" && "$1" != -* ]] || fail "Usage: $0 <empty-directory> [world:unsigned-seed ...]"
out=$1
shift
seen=" "
for pair in "$@"; do
    if [[ ! "$pair" =~ ^[0-3]:[0-9]{1,10}$ ]] || (( 10#${pair#*:} > 4294967295 )); then
        fail "Expected world:seed with world 0 to 3 and decimal seed 0 to 4294967295, got '$pair'."
    fi
    key="${pair%%:*}:$((10#${pair#*:}))"
    [[ "$seen" != *" $key "* ]] || fail "Duplicate world and seed $key."
    seen+="$key "
done
export SURVEY_SEEDS="$*"
mkdir -p "$out"
SURVEY_OUT="$(cd "$out" && pwd -P)"
export SURVEY_OUT
[[ -z "$(ls -A "$SURVEY_OUT")" ]] || fail "Choose an empty output directory to avoid mixing surveys."
cd "$(dirname "$0")/../.."
export SURVEY_TEMPLATE="$PWD/Tools/Tests/WorldSurvey.html"
[[ -r "$SURVEY_TEMPLATE" ]] || fail "Missing gallery template at $SURVEY_TEMPLATE"
version=$(awk '$1 == "m_EditorVersion:" { print $2 }' ProjectSettings/ProjectVersion.txt)
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
limit=${UNITY_TIMEOUT:-600}
[[ -x "$editor" ]] || fail "Set UNITY_EDITOR to the Unity $version executable."
[[ "$limit" =~ ^[1-9][0-9]*$ ]] || fail "UNITY_TIMEOUT must be a positive integer in seconds."

project=$(mktemp -d "${TMPDIR:-/tmp}/HeliopauseSurvey.XXXXXXXX")
log="$project.log"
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

echo "Unity $version survey, log at $log"
cp -R Assets Packages ProjectSettings "$project/"
cp Tools/Tests/WorldSurvey.cs "$project/Assets/Heliopause/Editor/"
# The play mode coroutine terminates the editor after the last GPU readback.
python3 -B Tools/Tests/guarded_unity.py "$editor" -batchmode -projectPath "$project" -logFile "$log" -executeMethod Heliopause.WorldSurvey.Start &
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
grep -E '^(SURVEY |PASS |FAIL |.*error CS[0-9]+:|Shader error)' "$log" || true
if (( status != 0 )) || ! grep -q '^PASS world survey$' "$log" || [[ ! -s "$SURVEY_OUT/index.html" || ! -s "$SURVEY_OUT/survey.json" ]]; then
    echo "Survey failed (Unity exit $status). See $log" >&2
    tail -n 20 "$log" >&2 || true
    exit 1
fi
echo "$SURVEY_OUT/index.html"
