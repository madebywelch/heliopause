#!/usr/bin/env python3
"""skid.py OUT : compare the slides of the skid leg with ruts to those without, frame by frame."""
import csv, re, statistics, sys
from collections import defaultdict
from pathlib import Path

out = Path(sys.argv[1])
read = lambda n: list(csv.DictReader((out / n).open(), delimiter="\t"))
frames, cuts, gpu = read("frames.tsv"), read("cuts.tsv"), read("gpu.tsv")
log = (out / "player.log").read_text(errors="replace")
print(*[l for l in log.splitlines() if l.startswith(("PERF skid", "PERF Apple", "PERF PASS", "Built")) or "Exception" in l], sep="\n")


def row(name, values, key=""):
    v = sorted(values)
    pick = lambda q: v[min(len(v) - 1, int(q * len(v)))]
    print(f"{name:34}{len(v):7}{pick(.5):8.2f}{pick(.95):8.2f}{pick(.99):8.2f}{v[-1]:8.2f}")


print(f"\n{'':34}{'n':>7}{'median':>8}{'p95':>8}{'p99':>8}{'worst':>8}")
for what, table, key in (("frame", frames, "ms"), ("script", frames, "work"), ("gpu", gpu, "gpu"), ("render", gpu, "render")):
    for leg in ("still", "slide", "after"):
        for mode in ("cut", "whole"):
            v = [float(f[key]) for f in table if f["leg"] == f"{mode} {leg}"]
            if v:
                row(f"{what} {leg} {mode}", v)

print("\nworst script and frame of every slide, in the order they ran")
spans = []
for i, f in enumerate(frames):
    if f["leg"].endswith(" slide"):
        if not spans or spans[-1][1] != i - 1:
            spans.append([i, i, f["leg"]])
        spans[-1][1] = i
for a, b, leg in spans:
    part = frames[a:b + 1]
    print(f"  {leg:18} frame {max(float(f['ms']) for f in part):7.2f}  script {max(float(f['work']) for f in part):7.2f}")

# A cut in frame n is measured in row n, and the tiles follow in the next frames.
names = [n for n in frames[0] if n not in ("at", "leg", "ms", "work", "altitude", "collections")]
print("\nframes from a cut on (rows with several cuts count once), rounds 2 and later")
windows = defaultdict(list)
seen = set()
for c in cuts:
    r, held = int(c["row"]), c["withheld"] == "1"
    if int(c["round"]) < 2 or r in seen:
        continue
    seen.add(r)
    for k in range(6):
        if r + k < len(frames):
            windows[held, k].append(r + k)
for k in range(6):
    for held in (False, True):
        ids = windows[held, k]
        if ids:
            row(f"script +{k} {'whole' if held else 'cut'}", [float(frames[i]["work"]) for i in ids])
print("\ncuts per round", dict(sorted((int(r), sum(c["round"] == r for c in cuts)) for r in {c["round"] for c in cuts})))
print("\nmarkers of the 12 worst frames within five of a cut")
ids = sorted({i for (held, k), v in windows.items() if not held for i in v}, key=lambda i: -float(frames[i]["work"]))[:12]
for i in ids:
    f = frames[i]
    big = sorted(((int(f[n]) / 1e6, n) for n in names if "Allocated" not in n), reverse=True)[:5]
    print(f"  row {i} frame {float(f['ms']):.2f} script {float(f['work']):.2f}  " + ", ".join(f"{n} {v:.2f}" for v, n in big if v > .05))

# Each slide by itself: total and worst extra work in the frames that hold a cut.
print("\nper slide from round 2: cut frames, their median and worst script ms, median of the other frames")
for r in sorted({int(c["round"]) for c in cuts}):
    if r < 2:
        continue
    rows = sorted({int(c["row"]) for c in cuts if int(c["round"]) == r})
    held = next(c["withheld"] for c in cuts if int(c["round"]) == r) == "1"
    near = {i + k for i in rows for k in (0, 1)}
    span = next((a, b) for a, b, leg in spans if a <= rows[0] <= b)
    hit = [float(frames[i]["work"]) for i in rows]
    ms = [float(frames[i]["ms"]) for i in rows]
    rest = [float(frames[i]["work"]) for i in range(span[0], span[1] + 1) if i not in near]
    print(f"  {r} {'whole' if held else 'cut':6}{len(rows):4}  script {statistics.median(hit):6.2f} {max(hit):6.2f}  frame {statistics.median(ms):6.2f} {max(ms):6.2f}  rest {statistics.median(rest):6.2f} {max(rest):6.2f}")
