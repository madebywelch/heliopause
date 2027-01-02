"""Stage from the published 0552 tree locally, then run on a shared Studio."""
import csv
import math
import os
from pathlib import Path
import shutil
from statistics import mean, median, quantiles
import subprocess
import sys
import time

import perf

BUILDS = ("0545", "0552")
PLACES = "wake cabin landing pit base furnace lift".split()
PATCH = perf.HERE / "hour-input/0545.patch"
PARTS = ("Assets", "Packages", "ProjectSettings")


def stage():
    root = perf.HERE.parents[2]
    subprocess.run(["git", "diff", "--exit-code", "--quiet", "997ac3ab1", "--", *PARTS],
                   cwd=root, check=True)
    PATCH.parent.mkdir(exist_ok=True)
    with PATCH.open("wb") as patch:
        subprocess.run(["git", "diff", "--binary", "--no-renames", "997ac3ab1", "742896d99",
                        "--", *PARTS], cwd=root, stdout=patch, check=True)
    subprocess.run(["git", "apply", "--check", PATCH], cwd=root, check=True)


def prepare(runtime):
    # The Look helpers depend on editor scripts and are unused by this route.
    for script in ("PlayerViews.cs", "PlayerHomes.cs"):
        (runtime / script).unlink(missing_ok=True)


def build(project, out):
    source = project / "source"
    source.mkdir(parents=True)
    for part in PARTS:
        subprocess.run(["cp", "-cR", part, source], check=True)
    for number in reversed(BUILDS):
        if number == "0545":
            subprocess.run(["git", "apply", "--whitespace=nowarn", PATCH], cwd=source, check=True)
        perf.NAME = "Hour" + number
        perf.IDENTIFIER = "com.madebywelch.heliopause.hour" + number
        cache = project / "cache"
        code = perf.build(source, cache, project / (number + ".app"), prepare)
        shutil.copy(cache / "perf-build.log", out / (number + ".log"))
        if code:
            raise SystemExit(code)
    subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                    perf.HERE / "release.m", "-o", project / "window.dylib"], check=True)


def play(project, out, preset):
    gate = project / preset
    gate.mkdir()
    players = []
    with perf.slot(90):
        try:
            for side, number in enumerate(BUILDS):
                folder = out / (preset + number)
                folder.mkdir()
                env = dict(os.environ, HELIOPAUSE_PERF=str(folder), HELIOPAUSE_SAVE_ROOT=str(folder / "save"),
                           HELIOPAUSE_PERF_GATE=str(gate), HELIOPAUSE_PERF_SIDE=str(side),
                           HELIOPAUSE_PERF_PRESET=preset, DYLD_INSERT_LIBRARIES=str(project / "window.dylib"))
                binary = next((project / (number + ".app") / "Contents/MacOS").iterdir())
                players.append(subprocess.Popen([binary, "-logFile", folder / "player.log",
                                                 "-screen-fullscreen", "0", "-screen-width", "3358",
                                                 "-screen-height", "1724"], env=env))
            deadline = time.monotonic() + 1500
            while any(p.poll() is None for p in players):
                if time.monotonic() > deadline or any(p.poll() for p in players):
                    raise RuntimeError("Check player logs for " + preset)
                time.sleep(1)
        finally:
            for p in players:
                if p.poll() is None:
                    p.kill()
                p.wait()
    for number in BUILDS:
        log = (out / (preset + number) / "player.log").read_text(errors="replace")
        for line in log.splitlines():
            if line.startswith(("PERF hour", "PERF collected", "PERF PASS", "PERF FAIL")) or "Exception:" in line:
                print(number, line, flush=True)
        if "PERF PASS" not in log or "Exception:" in log:
            raise RuntimeError("Incomplete " + preset + number)


def blocks(folder):
    rows = perf.table(folder / "frames.tsv")
    result = {}
    for prev, row in zip(rows, rows[1:]):
        leg = row["leg"]
        if leg.startswith("hour-"):
            block = result.setdefault(leg, dict(wall=[], work=[], main=[], render=[], gpu=[]))
            block["wall"].append(1000 * (float(row["at"]) - float(prev["at"])))
            block["work"].append(float(row["work"]))
    for block in result.values():
        if len(block["wall"]) != 40:
            raise ValueError("Incomplete block")
        # The first interval contains the rendezvous. Match the route's
        # five-frame guard for delayed FrameTimingManager samples.
        for key in ("wall", "work"):
            del block[key][:5]
    for row in perf.table(folder / "gpu.tsv"):
        if row["leg"] in result:
            for key in ("main", "render", "gpu"):
                if float(row[key]) > 0:
                    result[row["leg"]][key].append(float(row[key]))
    return result


def report(out, preset):
    data = [blocks(out / (preset + number)) for number in BUILDS]
    with (out / (preset + ".tsv")).open("w") as table, (out / (preset + "-pairs.tsv")).open("w") as pairs:
        summary = csv.writer(table, delimiter="\t")
        delta = csv.writer(pairs, delimiter="\t")
        summary.writerow(["place", "build", "metric", "n", "mean", "median", "p99", "slowest1_mean", "max"])
        delta.writerow(["place", "metric", "round", "new_after_old", "new_before_old", "delta", "max_block_iqr"])
        for place in PLACES:
            for key in ("wall", "work", "main", "render", "gpu"):
                pools = [[], []]
                for r in range(8):
                    order = (0, 1, 1, 0) if r % 2 == 0 else (1, 0, 0, 1)
                    samples = [data[side][f"hour-{place}-{r}-{part}"][key] for part, side in enumerate(order)]
                    for side, values in zip(order, samples):
                        pools[side].extend(values)
                    if min(map(len, samples)) < 30:
                        continue
                    a, b, c, d = map(median, samples)
                    forward, reverse = (b-a, c-d) if r % 2 == 0 else (d-c, a-b)
                    quartiles = [quantiles(x, n=4, method="inclusive") for x in samples]
                    delta.writerow([place, key, r, forward, reverse, (forward+reverse)/2,
                                    max(q[2]-q[0] for q in quartiles)])
                for number, values in zip(BUILDS, pools):
                    values.sort()
                    n = len(values)
                    stats = [mean(values), median(values), values[math.ceil(.99*n)-1],
                             mean(values[-math.ceil(.01*n):]), values[-1]] if n else []
                    summary.writerow([place, number, key, n, *(round(x, 3) for x in stats)])


if __name__ == "__main__":
    if sys.argv[1:] == ["stage"]:
        stage()
    else:
        out = Path(os.environ["OUT"]).resolve()
        project = out / "project"
        os.environ.update(HELIOPAUSE_PERF_RELEASE="1", HELIOPAUSE_PERF_LEGS="hour",
                          HELIOPAUSE_PERF_SIZE="3358x1724", HELIOPAUSE_SHIP="Swift",
                          HELIOPAUSE_SITE_SEED="987735", HELIOPAUSE_PERF_CAP="-1", HELIOPAUSE_PERF_SYNC="0")
        build(project, out)
        for preset in ("High", "Low"):
            play(project, out, preset)
            report(out, preset)
