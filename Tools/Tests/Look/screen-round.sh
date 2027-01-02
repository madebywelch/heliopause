#!/bin/bash
# One Swift build, fresh play session per setup, one shared Unity import.
set -eu
export HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_SIZE=1920x1080
status=0
for view in screen-round home-round home-electric-round home-thermometer-round title-at-0-menu; do
    HELIOPAUSE_LOOK_VIEWS="$view" bash Tools/Tests/Look/render.sh . "$OUT/$view" "$OUT/project" || status=1
done
python3 - "$OUT" <<'PY'
import sys
from pathlib import Path

root = Path(sys.argv[1])
rows = {
    "cabin": "Swift door", "hold": "Hold", "printer": "Swift printer",
    "helm": "Helm", "ore-scan": "Ore scanner", "system": "System map", "freight": "Ship services",
    "visor": "Visor", "map": "Ground map", "pack": "Backpack", "craft": "Crafting",
    "locker": "Locker", "furnace": "Furnace inventory", "settings": "Display settings",
    "detector": "Hand scanner", "detector-use": "Hand scanner in use",
    "post": "Power post", "board-0": "Home power", "board-1": "Sources",
    "board-2": "Ship", "board-3": "Forecast", "board-4": "Furnace at home",
    "shelter": "Shelter", "socket": "Shelter socket", "smelter": "Electric furnace",
    "thermometer": "Thermometer",
}
pictures = {p.stem: p.relative_to(root) for p in root.glob("*/*.png")}
missing = []
def image(key):
    if key not in pictures:
        missing.append(key)
        return f'<strong>Missing {key}</strong>'
    return f'<a href="{pictures[key]}"><img loading="lazy" alt="{key}" src="{pictures[key]}"></a>'

with (root / "screens.html").open("w") as out:
    print("""<!doctype html><meta charset="utf-8"><title>Swift · first hours</title>
    <style>body{background:#0b141a;color:#e1eff6;font:18px system-ui;margin:24px}
    h2{font-weight:500}section{display:grid;grid-template-columns:1fr 1fr;gap:12px}
    img{display:block;width:100%}strong{color:coral}header{position:sticky;top:0;background:#0b141a;padding:12px 0}
    body:has(input:checked) section{grid-template-columns:1920px 1920px}
    </style><header><label><input type="checkbox" checked> Full size</label> · Day left · Night right</header>
    <h2>Title · fixed light</h2><section>""", image("title-0m00s-menu"), "</section>", file=out)
    for key, label in rows.items():
        print(f'<h2>{label}</h2><section>', image(key+"-day"), image(key+"-night"), "</section>", file=out)
if missing:
    sys.exit("Missing pictures " + ", ".join(missing))
PY
exit "$status"
