#!/bin/bash
# Record the real Unity listener at spawn, walking outside and back in.
# A separate project keeps the live editor, game preferences and speakers out of the test.
set -euo pipefail
tools=$(cd "$(dirname "$0")" && pwd -P)
[[ $# -eq 2 || ( $# -eq 3 && "$3" == --baseline ) ]] ||
    { echo "Usage: $0 SOURCE EMPTY_OUTPUT [--baseline]" >&2; exit 2; }
source_root=$(cd "$1" && pwd -P)
[[ -f "$source_root/Assets/Scenes/Heliopause.unity" ]] || { echo "Missing Heliopause scene." >&2; exit 2; }
version=$(awk '$1 == "m_EditorVersion:" {print $2}' "$source_root/ProjectSettings/ProjectVersion.txt")
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
limit=${UNITY_TIMEOUT:-600}
[[ -x "$editor" ]] || { echo "Set UNITY_EDITOR to the Unity $version executable." >&2; exit 2; }
[[ "$limit" =~ ^[1-9][0-9]*$ ]] || { echo "UNITY_TIMEOUT must be a positive number of seconds." >&2; exit 2; }
command -v ffmpeg >/dev/null || { echo "Install ffmpeg to encode the recorded samples." >&2; exit 2; }
mkdir -p "$2"
out=$(cd "$2" && pwd -P)
[[ -z "$(ls -A "$out")" ]] || { echo "Choose an empty destination." >&2; exit 2; }
for part in Assets Packages ProjectSettings; do
    [[ "$out/" != "$source_root/$part/"* ]] || { echo "Choose an output outside $part." >&2; exit 2; }
done
project=$(mktemp -d "${TMPDIR:-/tmp}/Storm.XXXXXXXX")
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

for part in Assets Packages ProjectSettings; do
    cp -R "$source_root/$part" "$project/"
done
touch "$project/.storm-preview"
settings="$project/ProjectSettings/ProjectSettings.asset"
sed -e 's/^  companyName: .*/  companyName: StormPreview/' \
    -e 's/^  productName: .*/  productName: UnityListenerTest/' \
    -e '/^  applicationIdentifier:/,/^  [^ ]/s/^    Standalone: .*/    Standalone: local.stormpreview.test/' "$settings" >"$settings.tmp"
mv "$settings.tmp" "$settings"
# Older revisions have neither StormAudio nor distance-based thunder.
probe="$project/Assets/Heliopause/Editor/StormPreview.cs"
if [[ ${3:-} == --baseline ]]; then
    [[ ! -e "$project/Assets/Heliopause/Runtime/StormAudio.cs" ]] ||
        { echo "--baseline requires a revision before StormAudio." >&2; exit 2; }
    echo '#define LEGACY_STORM' >"$probe"
fi
cat "$tools/StormPreview.cs" >>"$probe"
export HELIOPAUSE_STORM_OUTPUT="$out"
log="$out/unity.log"
echo "Recording with Unity $version. Log at $log"
python3 -B "$tools/../guarded_unity.py" "$editor" -batchmode -projectPath "$project" -logFile "$log" -executeMethod Heliopause.StormPreview.Start &
pid=$!
deadline=$((SECONDS + limit))
while kill -0 "$pid" 2>/dev/null; do
    if (( SECONDS >= deadline )); then
        echo "Recording timed out after ${limit}s. See $log" >&2
        exit 124
    fi
    sleep 1
done
status=0
wait "$pid" || status=$?
pid=
grep -E '^(STORM |.*error CS[0-9]+:|Shader error)' "$log" || true
if (( status != 0 )) || ! grep -q '^STORM PASS ' "$log"; then
    echo "Recording failed (Unity exit $status). See $log" >&2
    exit 1
fi
# Preserve the native stereo mix and sample rate. No normalization or processing.
ffmpeg -nostdin -v error -f f32le -ar "$(cat "$out/rate")" -ac 2 -i "$out/listener.f32" \
    -c:a pcm_s24le "$out/storm.wav"
rm -f "$out/listener.f32" "$out/rate"
ffmpeg -nostdin -nostats -hide_banner -i "$out/storm.wav" -af ebur128=peak=true -f null - 2>"$out/loudness.txt"
tail -n 14 "$out/loudness.txt"
echo "Recorded audio at $out/storm.wav, listener trace at $out/run.csv"
