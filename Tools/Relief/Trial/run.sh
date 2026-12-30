# The same views on today's land, on the first trial and on the new one, a folder each in $OUT.
# In a disposable checkout, run OUT=$(mktemp -d) bash Tools/Relief/Trial/run.sh [today trial new]
set -eu
keep=$(mktemp -d)
python3 Tools/Relief/Trial/preview.py views
land='Assets/Heliopause/Runtime/Relief.cs Assets/Heliopause/Shaders/Relief.hlsl'
tar -cf "$keep/land.tar" $land
[ $# -gt 0 ] || set -- today trial new
for mode; do
    tar -xf "$keep/land.tar"
    export HELIOPAUSE_LOOK_VIEWS=ridge-flight
    if [ "$mode" = trial ]; then python3 Tools/Relief/Trial/preview.py trial; fi
    if [ "$mode" = new ]; then export HELIOPAUSE_LOOK_VIEWS=relief:ridge-flight; fi
    bash Tools/Tests/Look/render.sh . "$OUT/$mode" "$OUT/project"
done
