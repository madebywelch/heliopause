"""Studio release check. Run with HELIOPAUSE_SHARED=0 and OUT set by one.sh.
Pass --twice for same-player calibration. Each PERF_TABLE line is one JSON
record for the release collector. Only publish records from a successful job.
"""
import argparse
import json
import math
import os
from pathlib import Path
import socket
import statistics
import subprocess

import perf

LEGS = ("loading", "exit", "walk", "ore", "shelter", "furnace", "graphite", "landing", "night")
SIZE = "3358x1724"


def summary(folder):
    log = (folder / "player.log").read_text(errors="replace")
    if "PERF PASS" not in log or "Exception:" in log:
        raise RuntimeError(f"Incomplete release route in {folder}")
    rows = perf.table(folder / "frames.tsv")
    result = {}
    for leg in LEGS:
        frames = [r for r in rows if r["leg"] == leg]
        if not frames or any(int(r["rssBytes"]) <= 0 for r in frames):
            raise RuntimeError(f"Missing frames or memory for {leg}")
        # Intervals between early Updates include waits and stalls even when
        # Unity smooths deltaTime. Leg() runs after Update, before the action.
        ms = sorted(round((float(r["at"]) - float(prev["at"])) * 1000, 3)
                    for prev, r in zip(rows, rows[1:]) if r["leg"] == leg)
        if not ms or ms[0] <= 0:
            raise RuntimeError(f"Bad clock for {leg}")
        result[leg] = dict(frames=len(ms), seconds=round(sum(ms)/1000, 3),
                           median_ms=statistics.median(ms), p99_ms=ms[math.ceil(.99*len(ms))-1],
                           worst_ms=ms[-1], over16_7_pct=round(100*sum(x > 16.7 for x in ms)/len(ms), 3),
                           over33_pct=round(100*sum(x > 33 for x in ms)/len(ms), 3),
                           peak_rss_mib=round(max(int(r["rssBytes"]) for r in frames)/2**20, 1))
    return next(line for line in log.splitlines() if line.startswith("PERF release ")), result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build")
    parser.add_argument("--twice", action="store_true")
    args = parser.parse_args()
    if os.environ.get("HELIOPAUSE_SHARED") != "0":
        raise SystemExit("Release timing needs an exclusive Studio")
    out = Path(os.environ["OUT"]).resolve()
    project = out / "project"
    app = project / "ReleasePerf.app"
    os.environ.update(HELIOPAUSE_PERF_RELEASE="1", HELIOPAUSE_PERF_LEGS="release",
                      HELIOPAUSE_PERF_SIZE=SIZE, HELIOPAUSE_PERF_WARM="1",
                      HELIOPAUSE_SHIP="Swift", HELIOPAUSE_SITE_SEED="987735")
    code = perf.build(Path.cwd(), project, app)
    if code:
        raise SystemExit(code)
    window = project / "release.dylib"
    subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                    str(Path(__file__).with_suffix(".m")), "-o", str(window)], check=True)
    for run in range(1, 3 if args.twice else 2):
        folder = out / f"release-{run}"
        perf.play(app, folder, patience=60, timeout=360, library=window)
        settings, legs = summary(folder)
        record = dict(build=args.build, run=run, studio=socket.gethostname(), size=SIZE,
                      settings=settings, legs=legs)
        (folder / "table.json").write_text(json.dumps(record, indent=2) + "\n")
        print("PERF_TABLE", json.dumps(record, separators=(",", ":")), flush=True)


if __name__ == "__main__":
    main()
