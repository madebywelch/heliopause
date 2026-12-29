#!/bin/bash
# What O costs in every ship, one after the other in one project: survey-cost.sh SOURCE OUT
set -uo pipefail
tools=$(cd "$(dirname "$0")" && pwd -P)
mkdir -p "$2/project"; touch "$2/project/.lighting-cache"
bad=0
for ship in ${HELIOPAUSE_SHIPS:-Turnstone Swift Kestrel Dray Heron}; do
    HELIOPAUSE_SHIP=$ship HELIOPAUSE_SITE_SEED=987735 HELIOPAUSE_LOOK_SIZE=3456x2168 HELIOPAUSE_LOOK_VIEWS=survey-cost \
        bash "$tools/render.sh" "$1" "$2/$ship" "$2/project" || { echo "FAIL $ship"; bad=1; }
done
exit $bad
