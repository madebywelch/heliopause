"""Run sky_pairs.py stage locally, then sky_pairs.py on a shared Studio."""
from collections import defaultdict
import os
from pathlib import Path
import shutil
from statistics import median, quantiles
import subprocess
import sys

import perf

inputs = perf.HERE / "sky-input"
versions = {"0543": "bf54aaf91", "0544": "6fe986265", "0547": "360921061", "0548": "128217938"}
batches, batch_size = 12, 5
# Set from the first shared run before collecting new data. Steady blocks
# had ~0.7 ms IQR, busy ones 4-20 ms. Never filter on the paired difference.
max_block_iqr = 1.5


def stage():
    # The Studio has no Git history. Keep private inputs out of Git.
    inputs.mkdir(exist_ok=True)
    for ext in ("json", "sav"):
        shutil.copy(Path.home() / "shots" / ("0209." + ext), inputs)
    for build, rev in versions.items():
        shader = subprocess.check_output(
            ["git", "show", rev + ":Assets/Heliopause/Shaders/Horizon.shader"], text=True)
        (inputs / (build + ".txt")).write_text(shader)


def install(runtime):
    # The timing player needs no Look views. PlayerHomes expects editor
    # helpers from CraftTrial that are absent from the perf project.
    for script in ("PlayerViews.cs", "PlayerHomes.cs"):
        (runtime / script).unlink(missing_ok=True)

    # All variants see the same includes, scene and global keywords.
    resources = runtime.parent / "Shaders/Resources"
    resources.mkdir(exist_ok=True)
    for build in versions:
        name = "Sky" + build
        shader = (inputs / (build + ".txt")).read_text()
        shader = shader.replace('"Heliopause/Horizon"', f'"Heliopause/{name}"')
        shader = shader.replace('#include "', '#include "../').replace('../Packages/', 'Packages/')
        # Compile only the Vesper eye variant. The inline cloud march used
        # by reflection cameras timed out in FXC after 600 s on the Studio.
        shader = shader.replace("#pragma multi_compile_fragment _ _CLOUD_MARCH", "#define _CLOUD_MARCH 1")
        shader = shader.replace("#pragma multi_compile_fragment _ _AIRLESS", "")
        (resources / (name + ".shader")).write_text(shader)

    def replace(file, before, after):
        path = runtime / file
        data = path.read_text()
        assert data.count(before) == 1, before
        path.write_text(data.replace(before, after))

    shutil.copy(perf.HERE / "SkyPairs.cs.in", runtime / "SkyPairs.cs")
    replace("CloudMarch.cs", "int frame, rendered=-10;",
            "int frame, rendered=-10; internal bool LastFrame => rendered==Time.frameCount-1;")
    replace("Weather.cs", "CloudMarch clouds;",
            "CloudMarch clouds; internal bool MarchedLastFrame => clouds?.LastFrame==true;")
    replace("Expedition.cs", "weather.Simulate(this,calm);",
            "weather.Simulate(this,PerfRoute.HoldLanding(this,calm));")
    # At most 12 x 2 x (3200 measured + 360 warm) frames plus startup.
    replace("PerfRoute.cs", "const int Limit=60000;", "const int Limit=100000;")
    replace("PerfRoute.cs", 'if(Wants("hover"))', '''if(Wants("pairs"))
            {
                yield return LandingShotRun();
                yield break;
            }
            if(Wants("hover"))''')


def iqr(values):
    q1, _, q3 = quantiles(values, method="inclusive")
    return q3 - q1


def summarize(out):
    samples = defaultdict(list)
    for row in perf.table(out / "gpu.tsv"):
        if row["leg"].startswith("pair-") and float(row["gpu"]) > 0:
            samples[row["leg"]].append(float(row["gpu"]))
    with (out / "pairs.tsv").open("w") as pairs, (out / "sky.tsv").open("w") as summary:
        print("preset\tbuild\tround\tA1\tB1\tB2\tA2\tforward\treverse\tdelta\tmaxBlockIQR\tsteady", file=pairs)
        print("preset\tbuild\tsample\tn\tforward\treverse\tmedian\tIQR\tmin\tmax", file=summary)
        for preset in ("Low", "High"):
            for build in versions:
                results, steady = [], []
                # Keep the original steady subset as a diagnostic.
                prefix = f"pair-{preset}-"
                indices = {int(leg.split("-")[2]) for leg in samples
                           if leg.startswith(prefix) and leg.split("-")[3] == build}
                if not indices or indices != set(range(len(indices))):
                    raise ValueError(f"Missing rounds for {preset} {build}")
                for i in range(len(indices)):
                    legs = [f"pair-{preset}-{i}-{build}-{j}" for j in range(4)]
                    for leg in legs:
                        if len(samples[leg]) < 30:
                            raise ValueError(f"{leg}: only {len(samples[leg])} GPU samples")
                    blocks = [median(samples[leg]) for leg in legs]
                    forward = blocks[1] - blocks[0]
                    reverse = blocks[2] - blocks[3]
                    result = forward, reverse, (forward + reverse) / 2
                    results.append(result)
                    spread = max(iqr(samples[leg]) for leg in legs)
                    if spread <= max_block_iqr:
                        steady.append(result)
                    print(preset, build, i, *(f"{x:.4f}" for x in (*blocks, *result, spread)),
                          int(spread <= max_block_iqr), sep="\t", file=pairs)
                # Each estimate uses five disjoint ABBA rounds. Take the
                # median after pairing so load changes cancel locally.
                grouped = []
                for start in range(0, len(results) - batch_size + 1, batch_size):
                    group = results[start:start + batch_size]
                    grouped.append(tuple(map(median, zip(*group))))
                for label, rows in (("all", results), ("steady", steady), ("batch", grouped)):
                    if len(rows) < 8:
                        print(preset, build, label, len(rows), *["NA"] * 6, sep="\t", file=summary)
                        continue
                    forward, reverse, differences = zip(*rows)
                    values = (median(forward), median(reverse), median(differences),
                              iqr(differences), min(differences), max(differences))
                    print(preset, build, label, len(rows), *(f"{x:.4f}" for x in values),
                          sep="\t", file=summary)
    print((out / "sky.tsv").read_text())


def run():
    out = Path(os.environ["OUT"]).resolve()
    project = out / "project"
    app = project / "SkyPairs.app"
    perf.NAME, perf.IDENTIFIER = "SkyPairs", "com.madebywelch.heliopause.skypairs"
    os.environ.update(HELIOPAUSE_PERF_RELEASE="1", HELIOPAUSE_PERF_SIZE="3456x2168",
                      HELIOPAUSE_PERF_STATE=str(inputs / "0209.json"), HELIOPAUSE_PERF_WARM="1",
                      HELIOPAUSE_SHIP="Swift", HELIOPAUSE_SITE_SEED="987735",
                      HELIOPAUSE_PERF_SYNC="0", HELIOPAUSE_PERF_CAP="-1",
                      HELIOPAUSE_PERF_SAVE=str(inputs / "0209.sav"), HELIOPAUSE_PERF_PRESET="Low",
                      HELIOPAUSE_PERF_LEGS="pairs", HELIOPAUSE_PERF_BATCHES=str(batches),
                      HELIOPAUSE_PERF_BATCH_SIZE=str(batch_size))
    code = perf.build(Path.cwd(), project, app, install)
    shutil.copy(project / "perf-build.log", out)
    if code:
        sys.exit(code)
    if "Shader error in 'Heliopause/Sky" in (out / "perf-build.log").read_text(errors="replace"):
        sys.exit("Sky shader compilation failed")
    window = project / "window.dylib"
    subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                    perf.HERE / "release.m", "-o", window], check=True)
    perf.play(app, out / "sky", patience=90, timeout=2400, library=window)
    summarize(out / "sky")


if __name__ == "__main__":
    if sys.argv[1:] == ["stage"]:
        stage()
    else:
        run()
