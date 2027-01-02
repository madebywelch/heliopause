"""Exclusive Studio only. Run from the game root after the preview pieces land."""
import os
from pathlib import Path
import shutil
import socket
import statistics
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "Perf"))
import perf


def prepare(runtime):
    # perf.build supplies a disposable copy. Fail if a hook has moved.
    def insert(file, anchor, addition):
        path = runtime / file
        source = path.read_text()
        if source.count(anchor) != 1:
            raise RuntimeError(f"Check the steps timing hook in {file}: {anchor}")
        path.write_text(source.replace(anchor, anchor + "\n" + addition))

    shutil.copy(HERE / "StepsCost.cs", runtime)
    insert("PerfRoute.cs", 'throw new InvalidOperationException(sky+" weather unavailable");',
           '            if(Wants("steps")) { Sit(Expedition.Station.Walking); yield return Steps(); yield break; }')
    insert("Expedition.cs", "void LateUpdate()\n        {", "            PerfRoute.FrameSteps(this);")
    insert("SolarSystem.cs", "public static SolarLight Observe(Expedition game)\n        {",
           "            if(PerfRoute.Framed) return PerfRoute.StepsLight(game.Latitude,game.SurfaceAngle);")
    insert("ReliefView.cs", "Follow(east + observer.x, north + observer.z, altitude - ground);", """
            if(PerfRoute.Refill)
            {
                var area=levels[0].filled;
                area.width=Chunk;
                Dispatch(0,levels[0],area);
                PerfRoute.Fills++;
            }""")


def measure(folder):
    log = (folder / "player.log").read_text(errors="replace")
    if "PERF PASS" not in log or "Exception:" in log:
        raise RuntimeError(f"Incomplete timing in {folder}")
    frames = perf.table(folder / "frames.tsv")
    timings = perf.table(folder / "gpu.tsv")
    result = {}
    for leg in ("view 0", "view 90", "view 180", "view 270", "strip"):
        rows = [r for r in frames if r["leg"] == leg][10:]
        elapsed = [(float(b["at"]) - float(a["at"])) * 1000 for a, b in zip(rows, rows[1:])]
        gpu = [float(r["gpu"]) for r in timings if r["leg"] == leg and float(r["gpu"]) > 0]
        if len(elapsed) < 280 or len(gpu) < 200 or min(elapsed) <= 0:
            raise RuntimeError(f"Missing frames in {folder} {leg}")
        median, p95, _, _ = perf.spread(elapsed)
        gpu_ms = statistics.median(gpu)
        print(f"{folder.name} {leg} ms median {median:.3f} p95 {p95:.3f} GPU {gpu_ms:.3f}",
              *(f"{key} {statistics.mean(float(r[key]) for r in rows)/1e6:.4f}"
                for key in ("Heliopause.Terrain", "Heliopause.Plants")))
        result[leg] = median, gpu_ms
    print(f"{folder.name} extra GPU ms per relief strip {result['strip'][1]-result['view 270'][1]:+.3f}")
    return {leg: ms for leg, (ms, _) in result.items() if leg != "strip"}


def main():
    if os.environ.get("HELIOPAUSE_SHARED") != "0":
        sys.exit("Wait for exclusive Studio timings to resume")
    out = Path(os.environ["OUT"]).resolve()
    project = out / "project"
    app = project / "Steps.app"
    os.environ.update(HELIOPAUSE_PERF_LEGS="steps", HELIOPAUSE_PERF_PRESET="Low",
                      HELIOPAUSE_PERF_SIZE="1920x1080", HELIOPAUSE_PERF_CAP="-1",
                      HELIOPAUSE_PERF_SYNC="0", HELIOPAUSE_PERF_WEATHER="Clear",
                      HELIOPAUSE_PERF_WARM="1", HELIOPAUSE_SHIP="Swift")
    print("Steps Studio", socket.gethostname())
    code = perf.build(Path.cwd(), project, app, prepare)
    if code:
        sys.exit(code)
    sites = set()
    for seed in (987735, 218408271, 1514386918, 3836969517):
        preview = seed != 987735
        os.environ.update(HELIOPAUSE_SITE_SEED=str(seed), HELIOPAUSE_VARIED_LANDINGS=str(int(preview)))
        folder = out / str(seed)
        perf.play(app, folder, patience=60)
        values = measure(folder)
        if not preview:
            baseline = values
            continue
        site = (folder / "player.log").read_text(errors="replace").split("PERF steps revision 4 Swift ")[1].split(" bearing")[0]
        if site in sites:
            raise RuntimeError(f"Repeated preview clearing {site}")
        sites.add(site)
        for leg, ms in values.items():
            delta = ms - baseline[leg]
            print(f"Steps {seed} {leg} vs shipped {delta:+.3f} ms", "OVER" if delta > 1 else "within")


if __name__ == "__main__":
    main()
