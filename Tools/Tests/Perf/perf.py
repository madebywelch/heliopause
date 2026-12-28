#!/usr/bin/env python3
"""Measure frame times in a built player along a fixed route.

perf.py build SOURCE CACHE APP   make a development player with the route inside
perf.py play APP OUT             run it alone on this Mac and print the report
perf.py explain CACHE OUT        name the calls inside the longest traced frames
perf.py report OUT               print the report again
perf.py survey APP OUT SOURCE    visit every world and weather, renew SOURCE's Pipelines asset

The route reads HELIOPAUSE_PERF_LEGS (cabin,foot,trike,ships,dig,dunes,climb,sky,crash,cost,snow,space,afloat and, only when named, flight), _CAP (60, or 0 for
no limit), _SIZE, _WEATHER, _CLIMB, _TRACE, _SHOTS (1 saves live
frames of space), _SCALE (pixels per
axis during cost) and _WARM (1 keeps the compiled shaders of the
last run). HELIOPAUSE_PERF_RELEASE=1 builds a release player, which times
scripts honestly but names no markers. Do not use the machine during play.
"""
import contextlib
import csv
import os
from pathlib import Path
import re
import shutil
import statistics
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import verify

# Preferences, saves and compiled shaders must never mix with the real game.
NAME, IDENTIFIER = "HeliopausePerf", "com.madebywelch.heliopause.perf"

PIPELINES = "Assets/Heliopause/Shore/Resources/Pipelines.graphicsstate"


def editor(cache, method, out, log, *extra):
    version = (cache / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
    binary = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    command = [binary, "-batchmode", "-projectPath", str(cache), "-logFile", str(log),
               "-executeMethod", "Heliopause.PerfBuilder." + method, *extra]
    with verify.unity_slot():
        return subprocess.run(command, env=dict(os.environ, **out)).returncode


def build(source, cache, app):
    cache.mkdir(parents=True, exist_ok=True)
    for part in ("Assets", "Packages", "ProjectSettings"):
        subprocess.run(["rsync", "-a", "--delete", f"{source / part}/", f"{cache / part}/"], check=True)
    shutil.copy(HERE / "PerfBuilder.cs", cache / "Assets/Heliopause/Editor/")
    shutil.copy(HERE / "PerfRoute.cs", cache / "Assets/Heliopause/Runtime/")
    settings = cache / "ProjectSettings/ProjectSettings.asset"
    text = settings.read_text().replace("enableFrameTimingStats: 0", "enableFrameTimingStats: 1")
    text = text.replace("productName: Heliopause\n", f"productName: {NAME}\n")
    settings.write_text(text.replace("Standalone: com.madebywelch.heliopause\n", f"Standalone: {IDENTIFIER}\n"))
    log = cache / "perf-build.log"
    code = editor(cache, "Build", {"HELIOPAUSE_PERF_APP": str(app)}, log, "-nographics")
    for line in sorted({l for l in log.read_text(errors="replace").splitlines() if "error CS" in l or l.startswith(("PERF", "Shader error"))}):
        print(line)
    return code


@contextlib.contextmanager
def slot(patience):
    # Wait for other checks to finish, for at most this many seconds.
    deadline = time.monotonic() + patience
    while True:
        with contextlib.ExitStack() as held:
            try:
                held.enter_context(verify.unity_slot())
            except RuntimeError:
                if time.monotonic() >= deadline:
                    raise
            else:
                yield
                return
        time.sleep(5)


def play(app, out, patience=0, timeout=1500):
    out.mkdir(parents=True, exist_ok=True)
    if any(out.iterdir()):
        sys.exit("Choose an empty output directory.")
    env = dict(os.environ, HELIOPAUSE_PERF=str(out), HELIOPAUSE_SAVE_ROOT=str(out / "save"))
    env.setdefault("HELIOPAUSE_SITE_SEED", "1")
    env.setdefault("HELIOPAUSE_SHIP", "Kestrel")
    width, height = env.get("HELIOPAUSE_PERF_SIZE", "2974x1466").split("x")
    binary = next((app / "Contents/MacOS").iterdir())
    if env.get("HELIOPAUSE_PERF_WARM") != "1":
        # A new build meets an empty Metal cache, as on its first launch.
        folder = subprocess.check_output(["getconf", "DARWIN_USER_CACHE_DIR"], text=True).strip()
        shutil.rmtree(Path(folder) / IDENTIFIER, ignore_errors=True)
    with slot(patience):
        subprocess.run([str(binary), "-logFile", str(out / "player.log"), "-screen-fullscreen", "0",
                        "-screen-width", width, "-screen-height", height], env=env, timeout=timeout, check=True)
    report(out)


def survey(app, out, source):
    # Record the starter's first look, then the longer routes with their own
    # machinery. Failed routes can still write a partial collection in Finish.
    os.environ.pop("HELIOPAUSE_PERF_STATES", None)
    for ship in ("Swift", "Kestrel", "Sounder", "Dray", "Turnstone"):
        os.environ["HELIOPAUSE_SHIP"] = ship
        os.environ["HELIOPAUSE_PERF_LEGS"] = "start,survey" if ship == "Swift" else "cabin,foot,dig,climb,survey,crash"
        folder = out / ship
        # With both vehicles on four worlds, Sounder reaches its first crash
        # just before the ordinary 25-minute limit. Leave room for all three.
        play(app, folder, patience=1800, timeout=2100)
        state = folder / "Pipelines.graphicsstate"
        log = (folder / "player.log").read_text(errors="replace")
        lines = log.splitlines()
        if ("PERF recording True" not in lines or "PERF PASS" not in lines
                or (ship == "Swift" and "PERF aboard True ship Swift" not in lines)
                or not re.search(r"^PERF [1-9][0-9]* variants, [1-9][0-9]* states, saved True$", log, re.M)
                or re.search(r"PERF FAIL|Exception:|Crash!!!|Fatal error", log)
                or not state.is_file() or not state.stat().st_size):
            raise RuntimeError(f"Incomplete {ship} shader recording in {folder}")
        os.environ["HELIOPAUSE_PERF_STATES"] = str(state)
    asset = source / PIPELINES
    with tempfile.TemporaryDirectory(dir=asset.parent) as tmp:
        staged = Path(tmp) / asset.name
        shutil.copy(state, staged)
        staged.replace(asset)


def table(path):
    with path.open() as handle:
        return list(csv.DictReader(handle, delimiter="\t"))


def spread(values):
    values = sorted(values)
    pick = lambda q: values[min(len(values) - 1, int(q * len(values)))]
    return pick(.5), pick(.95), pick(.99), values[-1]


def report(out):
    log = (out / "player.log").read_text(errors="replace")
    print(f"{log.count('Exception:')} exceptions")
    for line in log.splitlines():
        if line.startswith(("PERF", "Built")) and " | " not in line:
            print(line)
    frames, timing = table(out / "frames.tsv"), table(out / "gpu.tsv")
    legs = list(dict.fromkeys(f["leg"] for f in frames))
    print(f"\n{'place':22}{'frames':>7}  median    p95    p99  worst  >25ms   main   p99  render  gpu(median p95)")
    for leg in legs:
        if "|" in leg:
            continue
        ms = [float(f["ms"]) for f in frames if f["leg"] == leg]
        row = [t for t in timing if t["leg"] == leg]
        if not ms or not row:
            continue
        gpu = spread([float(t["gpu"]) for t in row])
        work = spread([float(f["work"]) for f in frames if f["leg"] == leg])
        middle = work[0], work[2], statistics.median(float(t["render"]) for t in row)
        print(f"{leg:22}{len(ms):7}" + "".join(f"{v:7.1f}" for v in spread(ms)) + f"{sum(v > 25 for v in ms):7}"
              + "".join(f"{v:7.1f}" for v in middle) + f"{gpu[0]:9.1f}{gpu[1]:7.1f}")
    costs([(f["leg"], float(f["ms"])) for f in frames], "frame")
    if any(t["leg"].startswith("snow") for t in timing):
        costs([(t["leg"], float(t["gpu"])) for t in timing], "GPU")
        costs([(f["leg"], float(f["work"])) for f in frames], "script")
    names = [n for n in frames[0] if n not in ("at", "leg", "ms", "work", "altitude", "collections")]
    typical = {n: statistics.median(int(f[n]) for f in frames) for n in names}
    print("\n30 longest frames, with every marker well above its own median (ms, or KB for memory)")
    settled = [i for i, f in enumerate(frames) if f["leg"] not in ("start", "title")]
    for i in sorted(settled, key=lambda i: -float(frames[i]["ms"]))[:30]:
        f = frames[i]
        cause = sorted(((int(f[n]) - typical[n], n) for n in names if n != "PlayerLoop"), reverse=True)
        cause = [f"{n} {(int(f[n])) / (1024 if 'Allocated' in n else 1e6):.1f}" for d, n in cause
                 if d > (200000 if "Allocated" in n else 1.5e6)]
        swept = " collected" if i and f["collections"] != frames[i - 1]["collections"] else ""
        print(f"{float(f['ms']):6.1f} {f['leg']:12} t={float(f['at']):6.1f} h={f['altitude']:>6}{swept}  " + ", ".join(cause[:9]))


def costs(frames, what):
    # Compare each trial with the full image just before and after it, so that
    # drifting clocks and other programs cancel.
    spans = []
    for leg, ms in frames:
        if not spans or spans[-1][0] != leg:
            spans.append((leg, []))
        spans[-1][1].append(ms)
    spans = [(leg, statistics.median(ms)) for leg, ms in spans if "|" in leg and not leg.endswith("settle")]
    saved, full = {}, {}
    for i, (leg, ms) in enumerate(spans):
        place, name = (p.strip() for p in leg.split("|"))
        if name == "all":
            full.setdefault(place, []).append(ms)
            continue
        beside = [v for l, v in spans[max(0, i - 1):i + 2] if l == place + " | all"]
        saved.setdefault(place, {}).setdefault(name, []).append(statistics.mean(beside) - ms)
    for place, names in saved.items():
        whole = statistics.median(full[place])
        print(f"\n{place}: full {what} {whole:.2f} ms, and what each part adds (spread of the trials)")
        for name, values in sorted(names.items(), key=lambda n: -statistics.median(n[1])):
            print(f"  {name:40}{statistics.median(values):6.2f} ms {100 * statistics.median(values) / whole:4.0f}%   ({min(values):.1f} to {max(values):.1f})")


if __name__ == "__main__":
    action, paths = sys.argv[1:2], [Path(a).resolve() for a in sys.argv[2:]]
    if action == ["build"] and len(paths) == 3:
        sys.exit(build(*paths))
    elif action == ["play"] and len(paths) == 2:
        play(*paths)
    elif action == ["survey"] and len(paths) == 3:
        survey(*paths)
    elif action == ["explain"] and len(paths) == 2:
        sys.exit(editor(paths[0], "Explain", {"HELIOPAUSE_PERF": str(paths[1])}, paths[1] / "explain.log", "-nographics"))
    elif action == ["report"] and len(paths) == 1:
        report(*paths)
    else:
        sys.exit(__doc__)
