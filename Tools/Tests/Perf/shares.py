"""What a picture with 100 pilots close by is made of. Holds on a busy Studio.

python3 -B Tools/Tests/Perf/shares.py [RUNS]     build and play, writes $OUT/shares
python3 -B Tools/Tests/Perf/shares.py --read FOLDER...

Replays the crowd of mega.py. Within one player each part of the crowd stays
undrawn for a second at a time, in a new order every round. What is saved
against the full picture of the same round is its share. Milliseconds from a
shared machine compare only inside one run.
"""
import contextlib
import math
import os
from pathlib import Path
import shutil
import statistics
import subprocess
import sys

import mega
import perf

OTHERS, ROUNDS = 100, 11
SCOPES = [
    ("CrewSession", "bool ReadFrames(int peer,byte[] bytes)", "poses read"),
    ("CrewDisplay", "internal void Tick(CrewPilot[] pilots,CrewPilot me,float dt)", "display, rest"),
    ("CrewDisplay", "internal void Deck(CrewDisplay display,View origin,in CrewFrame observer,float dt)", "ships posed"),
    ("CrewDisplay", "internal void Person(CrewDisplay display,View deck,in CrewFrame observer,float dt,float blend)", "people posed"),
    ("CrewDisplay", "internal void PlaceMount(CrewDisplay display)", "tools placed"),
    ("Throng", "internal void Work(float dt)", "crowd job for workers"),
    ("Throng", "internal void Draw(Camera eyes,float dt)", "crowd job and submit"),
    ("HullCrowd", "internal void Draw(Camera eyes)", "hulls submitted"),
    ("CrewTerrain", "internal override void Tick(float dt,bool publish)", "digs taken"),
    ("CrewTracks", "internal override void Tick(float dt,bool publish)", "tracks"),
    ("CrewHose", "internal override void Tick(float dt,bool publish)", "beams and soil streams"),
    ("GroundHand", "internal void Tick(Hands hands,float dt)", "own digging"),
    ("Groundwork", "void Take()", "dug ground built"),
    ("IslandStream", "public void Update(double east, double north, float altitude, Quaternion inverse, Vector3 velocity,\n"
     "            Vector3 observer = default, Vector3 wind = default, float rain = 0, float low = float.PositiveInfinity)", "terrain"),
    ("FloraField", "void LateUpdate()", "plants"),
    ("Expedition", "void Update()", "game, Update"),
    ("Expedition", "void LateUpdate()", "game, LateUpdate"),
]


def install(runtime):
    mega.install(runtime)
    shutil.copy(perf.HERE / "PerfShares.cs.in", runtime / "PerfShares.cs")

    def patch(name, before, after):
        path = runtime / (name + ".cs")
        source = path.read_text()
        if source.count(before) != 1:
            raise RuntimeError(f"Missing or ambiguous share probe in {name}: {before}")
        path.write_text(source.replace(before, after))

    for name, signature, phase in SCOPES:
        path = runtime / (name + ".cs")
        source = path.read_text()
        if source.count(signature) != 1:
            raise RuntimeError(f"Missing or ambiguous share scope in {name}: {signature}")
        at = source.index("{", source.index(signature) + len(signature)) + 1
        path.write_text(source[:at] + f'\n            using var sharePhase=new PerfRoute.Phase("{phase}");' + source[at:])
    patch("PerfRoute", "            Clock();\n", "            Clock();\n            Phase.Hook(this);\n")
    patch("PerfRoute", 'File.WriteAllText(Path.Combine(Folder,"gpu.tsv"),text.ToString());',
          'File.WriteAllText(Path.Combine(Folder,"gpu.tsv"),text.ToString());\n            Phase.Write(Path.Combine(Folder,"phases.tsv"));')
    patch("PerfMega", "const int warm=12, seconds=60;", f"const int warm=12, seconds={7*ROUNDS};")
    patch("PerfMega", "            try { yield return ReplayMega(crew,number,spread,warm,seconds); }\n            finally { crew.EndTape(); }",
          '            Leg("alone.0");\n            yield return For(8);\n'
          '            try { yield return ReplayMega(crew,number,spread,warm,seconds); }\n            finally { crew.EndTape(); }\n'
          '            yield return For(1);\n            Leg("alone.1");\n            yield return For(8);')
    patch("PerfMega", "                    int due=Math.Min(stop,", "                    if(pass==1) Share(elapsed);\n                    int due=Math.Min(stop,")
    patch("PerfMega", '            Leg("drain");', '            Draw("all");\n            Leg("drain");')
    patch("Throng", "                if(!Ready(f)) continue;\n                for(int l=0;l<Levels;l++)",
          '                if(!Ready(f) || Human(f) && PerfRoute.Undrawn("people")) continue;\n                for(int l=0;l<Levels;l++)')
    patch("Throng", "Graphics.RenderMeshPrimitives(render,mesh,0,end-first);",
          'if(!PerfRoute.Undrawn("gloves")) Graphics.RenderMeshPrimitives(render,mesh,0,end-first);')
    patch("HullCrowd", "            if(count==0) return;\n            block.SetInteger",
          '            if(count==0 || PerfRoute.Undrawn("ships")) return;\n            block.SetInteger')


def blocks(rows, keys):
    """Mean of every key in every block of a second, by the name of the block."""
    found = {}
    for row in rows:
        found.setdefault(row["leg"], []).append([float(row[key]) for key in keys])
    return {leg: [statistics.mean(v for v in column if v > 0) if any(v > 0 for v in column) else 0
                  for column in zip(*values)] for leg, values in found.items()}


def read(folder):
    log = (folder / "player.log").read_text(errors="replace")
    if "PERF PASS" not in log or "Exception" in log:
        raise RuntimeError(f"Invalid run in {folder}")
    for line in log.splitlines():
        if line.startswith(("PERF mega ", "PERF received ")):
            print(line)
    frames = perf.table(folder / "frames.tsv")
    for before, row in zip([frames[0], *frames], frames):
        row["frame"] = 1000*(float(row["at"])-float(before["at"]))
    # The frames that change what is drawn belong to no block, as in gpu.tsv.
    settled = [row for i, row in enumerate(frames) if i >= 5 and frames[i-5]["leg"] == row["leg"]]
    picture = blocks(settled, ["frame", "Draw Calls Count"])
    timing = blocks(perf.table(folder / "gpu.tsv"), ["main", "render", "gpu"])
    table = {leg: picture[leg] + timing[leg] for leg in picture if leg in timing}
    names = ["frame", "draws", "main", "render", "gpu"]
    print(f"\nSHARES {folder.name}: saved when a part is not drawn, mean of the rounds, +- standard error, percent of the full picture")
    print(f"{'part':12}{'rounds':>7}" + "".join(f"{name:>26}" for name in names))
    full = [v for leg, v in table.items() if leg.startswith("all.")]
    whole = [statistics.mean(column) for column in zip(*full)]
    alone = [v for leg, v in table.items() if leg.startswith("alone.")]
    print(f"{'full':12}{len(full):7}" + "".join(f"{v:26.2f}" for v in whole))
    print(f"{'alone':12}{len(alone):7}" + "".join(f"{statistics.mean(c):26.2f}" for c in zip(*alone)))
    for part in ("people", "gloves", "tools", "ships", "crowd", "shadows"):
        saved = [[a-b for a, b in zip(table[f"all.{i}"], table[f"{part}.{i}"])] for i in range(ROUNDS)
                 if f"all.{i}" in table and f"{part}.{i}" in table]
        if len(saved) < 3:
            raise RuntimeError(f"Too few rounds for {part}")
        cells = []
        for total, column in zip(whole, zip(*saved)):
            error = statistics.stdev(column)/math.sqrt(len(column))
            cells.append(f"{statistics.mean(column):10.2f} +-{error:6.2f} {100*statistics.mean(column)/total:4.0f}%")
        print(f"{part:12}{len(saved):7}" + "".join(f"{cell:>26}" for cell in cells))
    rows = perf.table(folder / "phases.tsv")
    names = [name for name in rows[0] if name != "leg"]
    def mean(prefix):
        kept = [row for row in rows if row["leg"].startswith(prefix)]
        return {name: statistics.mean(float(row[name]) for row in kept) for name in names}
    crowd, solo = mean("all."), mean("alone.")
    total = sum(crowd.values())
    print(f"\nMAIN THREAD {folder.name}: {total:.2f} ms with everybody, {sum(solo.values()):.2f} ms alone, waits included")
    print(f"{'phase':28}{'ms':>9}{'share':>8}{'alone':>9}")
    for name in sorted(names, key=crowd.get, reverse=True):
        if crowd[name] >= .02:
            print(f"{name:28}{crowd[name]:9.2f}{100*crowd[name]/total:7.1f}%{solo[name]:9.2f}")


def main():
    if sys.argv[1:2] == ["--read"]:
        for folder in sys.argv[2:]:
            read(Path(folder))
        return
    runs = int(sys.argv[1]) if len(sys.argv) > 1 else 2
    out = Path(os.environ["OUT"]).resolve() / "shares"
    out.mkdir(parents=True)
    project = out.parent / "project"
    app = project / "Shares.app"
    os.environ.update(HELIOPAUSE_PERF_RELEASE="1", HELIOPAUSE_PERF_LEGS="mega", HELIOPAUSE_PERF_CAP="-1",
                      HELIOPAUSE_PERF_SYNC="0", HELIOPAUSE_PERF_WARM="1", HELIOPAUSE_SHIP="Swift",
                      HELIOPAUSE_SITE_SEED="987735", HELIOPAUSE_PERF_WEATHER="Clear", HELIOPAUSE_PERF_SIZE="3358x1724",
                      HELIOPAUSE_PERF_QUALITY="High", HELIOPAUSE_PERF_LAYOUT="near", HELIOPAUSE_PERF_OTHERS=str(OTHERS),
                      HELIOPAUSE_PERF_OMIT="all")
    code = perf.build(Path.cwd(), project, app, install)
    if code:
        sys.exit(code)
    window = project / "release.dylib"
    subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                    str(perf.HERE / "release.m"), "-o", str(window)], check=True)
    with (out / "shares.txt").open("w") as file:
        for run in range(runs):
            folder = out / f"run{run}"
            perf.play(app, folder, patience=1800, timeout=600, library=window)
            with contextlib.redirect_stdout(file):
                read(folder)
            file.flush()
    print((out / "shares.txt").read_text())


if __name__ == "__main__":
    main()
