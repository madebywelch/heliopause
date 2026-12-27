#!/bin/bash
# Make the prepared files of the title in Assets/Heliopause/Models/Resources/Title:
# its pictures, and one light model per ship from the ship as the game draws it.
# Run it after a ship, its paint or its lamps change. It needs a graphics device.
# bake.sh SOURCE CACHE : CACHE is a project copy with its Library, as render.sh uses
set -euo pipefail
[[ $# -eq 2 ]] || { echo "Usage: $0 SOURCE CACHE" >&2; exit 2; }
source_root=$(cd "$1" && pwd -P); cache=$(cd "$2" && pwd -P)
[[ "$cache" != "$source_root" && -f "$cache/.lighting-cache" ]] || { echo "Give a cache of its own." >&2; exit 2; }
version=$(awk '$1 == "m_EditorVersion:" {print $2}' "$source_root/ProjectSettings/ProjectVersion.txt")
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
folder=Assets/Heliopause/Models/Resources/Title
mkdir -p "$source_root/$folder"
for part in Assets Packages ProjectSettings; do rsync -a --delete "$source_root/$part/" "$cache/$part/"; done
export HELIOPAUSE_SHARED=${HELIOPAUSE_SHARED:-1} HELIOPAUSE_SITE_SEED=1 HELIOPAUSE_SHIP=Kestrel HELIOPAUSE_TITLE_BAKE="$cache/$folder"
log="$cache/title-bake.log"
python3 -B "$source_root/Tools/Tests/guarded_unity.py" "$editor" -batchmode -projectPath "$cache" -logFile "$log" -executeMethod Heliopause.TitleBaker.Start ||
    { grep -sE 'error CS|Exception|^TITLE|Shader error' "$log" | sort -u | head -40; echo "Failed, see $log" >&2; exit 1; }
grep -E '^TITLE|Shader error' "$log" || true
rsync -a --include='*.bytes' --include='*.png' --include='*.exr' --include='*.meta' --exclude='*' "$cache/$folder/" "$source_root/$folder/"
