#!/bin/bash
# Each walk starts a fresh flight. Carry the claimed pair between worlds by ID.
set -euo pipefail
export KEEPER_CHECK=1
for view in marsh-sneak kept-reedhart cellarer-founders home-habitat-bread; do
    HELIOPAUSE_LOOK_VIEWS="$view" bash Tools/Tests/Look/render.sh . "$OUT/$view" "$OUT/project"
done
