#!/bin/bash
# The refill from oil in each ship named, pictures and a clip: refill.sh OUT Swift Kestrel
set -uo pipefail
here=$(cd "$(dirname "$0")" && pwd -P); out=$1; shift; bad=0
for ship in "$@"; do
    HELIOPAUSE_SHIP=$ship HELIOPAUSE_LOOK_VIEWS=printer-refill bash "$here/render.sh" "$here/../../.." "$out/$ship" "$out/project" || bad=1
    for f in "$out/$ship"/refill-*.png; do [[ -f $f ]] && cp "$f" "$out/$ship-$(basename "$f")"; done
    # No ffmpeg on the Studios. The first ship's film comes back and becomes a clip on the Mac:
    # ffmpeg -f mjpeg -framerate 30 -i refill-film.txt -i minute-refill.wav -c:v libx264 -crf 20 -pix_fmt yuv420p -c:a aac -shortest refill.mp4
    [[ $ship == "$1" ]] || rm -f "$out/$ship/refill-film.txt"
done
exit $bad
