#!/bin/bash
# Make the pictures behind the menu in Assets/Heliopause/Models/Resources/Title: every ship
# at the same berth between the dunes, drawn by the game itself, with the depth of each pixel.
# Run it after a ship, its paint or its lamps change. It needs a graphics device.
# bake.sh SOURCE CACHE [SHIP] : CACHE is a project copy with its Library, as render.sh uses. With SHIP only that one is made.
set -euo pipefail
[[ $# -eq 2 || $# -eq 3 ]] || { echo "Usage: $0 SOURCE CACHE [SHIP]" >&2; exit 2; }
source_root=$(cd "$1" && pwd -P); cache=$2
folder=$source_root/Assets/Heliopause/Models/Resources/Title
out=$(mktemp -d); trap 'rm -rf "$out"' EXIT
ships="Kestrel Dray Turnstone Swift Heron"
for ship in ${3:-$ships}; do
    [[ " $ships " == *" $ship "* ]] || { echo "Unknown title ship $ship" >&2; exit 2; }
    # A new ship has no picture to open the menu with. Any other one stands in while hers is made.
    for part in .png .png.meta Depth.png Depth.png.meta; do
        [[ -f "$folder/$ship$part" ]] || LC_ALL=C sed -E "s/^guid: .*/guid: $(uuidgen | tr -d - | tr A-F a-f)/" "$folder/Kestrel$part" >"$folder/$ship$part"
    done
    HELIOPAUSE_SITE_SEED=1 HELIOPAUSE_SHIP=$ship HELIOPAUSE_LOOK_VIEWS=menu-plate HELIOPAUSE_LOOK_SIZE=7168x3872 \
        bash "$source_root/Tools/Tests/Look/render.sh" "$source_root" "$out/$ship" "$cache"
    cp "$out/$ship/$ship.png" "$out/$ship/${ship}Depth.png" "$folder/"
done
