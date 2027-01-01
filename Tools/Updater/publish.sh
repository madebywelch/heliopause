#!/bin/bash
# publish.sh [--mac Heliopause.app] [--windows FOLDER] [--launchers FOLDER] [--build N] [--needs N] [--anew yes] [--again BAD] [--to FOLDER] : gives a release to the testers.
# It sends only what the store does not have yet. The last file it sends makes the release visible, until then nobody sees anything.
# --launchers is the folder that build.sh filled. Give it the first time and for every new launcher.
# --anew yes takes nothing over from the feed in the store. Needed when the script says that somebody changed the store.
# --again BAD takes a bad build back: the good build you give goes out under the number BAD, and every launcher loads it by itself.
# --to puts everything into a folder on this Mac instead, for trying things out. Notes come from Changes.txt.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd -P); . "$here/settings.sh"
words=(--changes "$here/../../Assets/Heliopause/Shore/Resources/Changes.txt"); folder=
while [[ $# -gt 1 ]]; do
    case $1 in
        --launchers) words+=(--launcher-windows "$2/HeliopauseSetup.exe")
            if [[ $HELIOPAUSE_MAC == 1 ]]; then words+=(--launcher-mac "$2/Heliopause Launcher.app"); fi;;
        --mac)
            [[ $HELIOPAUSE_MAC == 1 ]] || { echo '--mac conflicts with HELIOPAUSE_MAC=0' >&2; exit 2; }
            words+=("$1" "$2");;
        --to) folder=$2;;
        --windows|--build|--needs|--changes|--anew|--again) words+=("$1" "$2");;
        *) echo "Unknown option $1" >&2; exit 2;;
    esac
    shift 2
done
[[ $# -eq 0 ]] || { echo "$1 needs a value" >&2; exit 2; }
publish_tool
if [[ -n "$folder" ]]; then read_key | "$PUBLISH" feed --out "$folder" "${words[@]}"; exit; fi
[[ "$STORE_URL" == https://* && "$FEED_URL" == https://* ]] || { echo 'Set STORE_URL and FEED_URL in settings.sh first, see README.md. Or give --to FOLDER.' >&2; exit 1; }
# The feed names no place: every launcher loads from the address it asked, and several lead to the same bucket.
# The keys go through a pipe, so that they never stand in a file or in a list of running programs.
{ read_key; read_store_key; } | "$PUBLISH" feed --store "$STORE_URL" --book "$BOOK" "${words[@]}"
"$PUBLISH" look "$FEED_URL" "$(cat "$here/release.pub")" "$BOOK"
