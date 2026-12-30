# The same views on today's land, on the first trial and on the new one, a folder each in $OUT.
#   orrery studio 'bash Tools/Relief/Trial/run.sh'        or with some of today trial new
set -eu
export HELIOPAUSE_LOOK_VIEWS=ridge-flight
keep=$(mktemp -d)
python3 Tools/Relief/Trial/preview.py views
land='Assets/Heliopause/Runtime/Relief.cs Assets/Heliopause/Shaders/Relief.hlsl Assets/Heliopause/Shore/Resources/Vesper.bytes'
tar -cf "$keep/land.tar" $land
[ $# -gt 0 ] || set -- today trial new
for mode; do
    tar -xf "$keep/land.tar"
    if [ "$mode" != today ]; then python3 Tools/Relief/Trial/preview.py "$mode"; fi
    bash Tools/Tests/Look/render.sh . "$OUT/$mode" "$OUT/project"
done
