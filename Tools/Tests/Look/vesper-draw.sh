#!/bin/bash
# VESPER_PREVIEW=1 compares 2 with 4, including trial crags, three starts and a northbound survey.
# Run from the game root with OUT set to the output directory.
# More draws can share the editor startup: vesper-draw.sh 1 2 3
set -euo pipefail
tools=$(dirname "$0")
[[ $# -gt 0 ]] || { echo "Give at least one draw number" >&2; exit 2; }
for draw in "$@"; do
    [[ $draw =~ ^(0|[1-9][0-9]*)$ && $draw -le 2147483647 ]] || exit 2
done
export VESPER_DRAWS=$(IFS=,; echo "$*")
export HELIOPAUSE_LOOK_VIEWS=vesper-draw HELIOPAUSE_LOOK_SIZE=1280x720
bash "$tools/render.sh" . "$OUT"
swift "$tools/vesper-sheet.swift" "$OUT" "$@"
