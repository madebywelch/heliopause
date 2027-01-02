"""Exclusive Studio only. HELIOPAUSE_SHARED=0 python3 Tools/Tests/Perf/mega.py BUILD SIZE

Run 3358x1724 and 1920x1080 separately to fit the Studio time limit.
"""
import contextlib
import csv
import math
import os
from pathlib import Path
import shutil
import socket
import statistics
import subprocess
import sys

import perf


def install(runtime):
    # Instrument only this copy. Reject stale probes before spending a Studio turn.
    # Only the instrumented copy has MegaRecord and MegaCut.
    shutil.copy(perf.HERE / "PerfMega.cs.in", runtime / "PerfMega.cs")
    def patch(name, before, after):
        path = runtime / (name + ".cs")
        source = path.read_text()
        if source.count(before) != 1:
            raise RuntimeError(f"Missing or ambiguous mega probe in {name}: {before}")
        path.write_text(source.replace(before, after))

    patch("PerfRoute", 'Leg("begin");', '''game.Settings.Choose(Setting("QUALITY","High"));
            game.Settings.size=1;
            game.Settings.frames=0;
            game.Settings.vsync=false;
            game.Settings.Revision++;
            Leg("begin");''')
    patch("PerfRoute", 'if(Wants("satellites"))', 'if(Wants("mega")) { yield return Mega(); yield break; }\n            if(Wants("satellites"))')
    patch("CrewTerrain", "int Known =>", "internal void MegaCut(GroundRecord cut) => arrived.Enqueue(cut);\n        int Known =>")
    patch("CrewHose", "var pilot=Pilot(source);", """return MegaRecord(source,said);
        }

        internal Verdict MegaRecord(int source,Record said)
        {
            var pilot=Pilot(source);""")
    patch("CrewHose", "hose.miner.Mine(game,ore,hose.broke,!hose.front,dt);", """PerfRoute.Beams++;
                    if(PerfRoute.Omit!="beams") hose.miner.Mine(game,ore,hose.broke,!hose.front,dt);""")
    patch("CrewHose", "hose.stream.Tick(source,null,!seen,dt);", """if(hose.on) PerfRoute.Streams++;
            hose.stream.Tick(source,null,!seen,dt);""")
    patch("GroundStream", "if(OceanWorld.HasAir(OceanWorld.World)) dusty+=",
          'if(PerfRoute.Omit!="dust" && OceanWorld.HasAir(OceanWorld.World)) dusty+=')
    # Keep ship and deck poses. Only miners continue through Person in the suits leg.
    patch("CrewDisplay", "ship.Aft(Peer,motion,", "PerfRoute.ShipCalls++;\n                ship.Aft(Peer,motion,")
    patch("CrewDisplay", "var model=display.Vessel(Pilot.Hull);",
          'if(PerfRoute.Omit=="ships") return;\n                var model=display.Vessel(Pilot.Hull);')
    patch("CrewDisplay", "bool ground=frame.Grounded;",
          'if(PerfRoute.Omit=="suits" && Peer%3!=2) return;\n                bool ground=frame.Grounded;')
    patch("CrewDisplay", "!game.InOrbit,!whole && !insideBody,glass.Shut",
          '!game.InOrbit,!whole && !insideBody && PerfRoute.Omit!="suits",glass.Shut')
    # Wear also calls Dress, even when the same outfit only needs new markings.
    # Hide the figures, including both stock gloves. The separate right tool grip
    # under body keeps its glove, claw, streams and ore even on a reused rig.
    # Active domes can still qualify in HelmetMirror.Prominent (it checks enabled,
    # not forceRenderingOff), so shared reflection camera work can remain.
    patch("CrewSuit", "void Dress(Outfit outfit)", '''void Dress(Outfit outfit)
        {
            DressFigure(outfit);
            if(PerfRoute.Omit=="suits")
            {
                PerfRoute.HideFigure(walking);
                PerfRoute.HideFigure(seatedPilot);
                PerfRoute.HideFigure(desk?.body);
            }
        }

        void DressFigure(Outfit outfit)''')


def summary(folder, size, quality, n, layout, omit):
    log = (folder / "player.log").read_text(errors="replace")
    if "PERF PASS" not in log or "Exception:" in log or f"PERF mega {quality} {size} " not in log:
        raise RuntimeError(f"Invalid mega run in {folder}")
    settings = next(line for line in log.splitlines() if line.startswith("PERF mega "))
    if "scale 1 cap -1 sync 0 " not in settings:
        raise RuntimeError(settings)
    frames = perf.table(folder / "frames.tsv")
    ms = sorted(1000*(float(b["at"])-float(a["at"])) for a, b in zip(frames, frames[1:]) if b["leg"]=="mega")
    if sum(ms) < 59990 or min(ms) <= 0:
        raise RuntimeError(f"Bad sample length in {folder}")
    timing = [r for r in perf.table(folder / "gpu.tsv") if r["leg"]=="mega"]
    def mean(key):
        values = [float(r[key]) for r in timing if float(r[key]) > 0]
        return round(statistics.mean(values), 3) if values else "NA"
    return dict(build=sys.argv[1], studio=socket.gethostname(), quality=quality, size=size,
                layout=layout, others=n, omit=omit, seconds=round(sum(ms)/1000, 3), frames=len(ms),
                fps=round(1000/statistics.mean(ms), 2), mean_ms=round(statistics.mean(ms), 3),
                low1_fps=round(1000/statistics.mean(ms[-math.ceil(len(ms)/100):]), 2),
                p99_ms=round(ms[math.ceil(.99*len(ms))-1], 3),
                ideal60_fps=round(1000/statistics.mean(max(x,1000/60) for x in ms), 2),
                main_ms=mean("main"), render_ms=mean("render"), gpu_ms=mean("gpu"),
                samples=len(timing), settings=settings,
                activity=next(line for line in log.splitlines() if line.startswith("PERF received ")))


def main():
    if os.environ.get("HELIOPAUSE_SHARED") != "0":
        sys.exit("Mega timing needs an exclusive Studio")
    if len(sys.argv) != 3 or sys.argv[2] not in ("3358x1724", "1920x1080"):
        sys.exit("Usage: mega.py BUILD 3358x1724|1920x1080")
    size = sys.argv[2]
    out = Path(os.environ["OUT"]).resolve() / f"mega-{size}"
    out.mkdir(parents=True, exist_ok=True)
    project = out.parent / "project"
    app = project / "Mega.app"
    os.environ.update(HELIOPAUSE_PERF_RELEASE="1", HELIOPAUSE_PERF_LEGS="mega",
                      HELIOPAUSE_PERF_CAP="-1", HELIOPAUSE_PERF_SYNC="0", HELIOPAUSE_PERF_WARM="1",
                      HELIOPAUSE_SHIP="Swift", HELIOPAUSE_SITE_SEED="987735", HELIOPAUSE_PERF_WEATHER="Clear")
    code = perf.build(Path.cwd(), project, app, install)
    if code:
        sys.exit(code)
    window = project / "release.dylib"
    subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                    str(perf.HERE / "release.m"), "-o", str(window)], check=True)
    failures = []
    with (out / "mega.csv").open("w") as data:
        writer = None
        for quality in ("High", "Low"):
            for layout in ("near", "spread"):
                cases = [(n, "all") for n in (0, 10, 25, 50, 100, 200, 400)]
                if (quality, size, layout) == ("High", "3358x1724", "near"):
                    cases[5:5] = [(100, part) for part in ("suits", "ships", "beams", "dust", "ground", "net", "all")]
                for idx, (n, omit) in enumerate(cases):
                    folder = out / f"{size}-{quality}-{layout}-{idx}-{n}-{omit}"
                    os.environ.update(HELIOPAUSE_PERF_SIZE=size, HELIOPAUSE_PERF_QUALITY=quality,
                                      HELIOPAUSE_PERF_LAYOUT=layout, HELIOPAUSE_PERF_OTHERS=str(n),
                                      HELIOPAUSE_PERF_OMIT=omit)
                    print("Starting", folder.name, flush=True)
                    try:
                        with (project / "latest.txt").open("w") as report, contextlib.redirect_stdout(report):
                            perf.play(app, folder, patience=1800, timeout=600, library=window)
                        row = summary(folder, size, quality, n, layout, omit)
                    except (RuntimeError, subprocess.SubprocessError) as error:
                        # Each row starts a fresh player. Keep independent results.
                        failures.append(folder.name)
                        print("FAILED", folder.name, error, flush=True)
                        continue
                    if writer is None:
                        writer = csv.DictWriter(data, fieldnames=row)
                        writer.writeheader()
                    writer.writerow(row)
                    data.flush()
                    print("MEGA", row, flush=True)
    if failures:
        sys.exit("Invalid mega rows: " + ", ".join(failures))


if __name__ == "__main__":
    main()
