"""Build a self-contained comparison folder from consecutive render.sh outputs."""
import argparse
import csv
from html import escape
import json
import math
from pathlib import Path
import shutil

VIEWS = ("Cabin", "Helm", "Quarter", "Landscape")
FIELDS = ("wall_p50_ms", "wall_p95_ms", "gpu_p50_ms", "gpu_p95_ms")


def collect(folder, reference):
    log = (folder / "unity.log").read_text(errors="replace").splitlines()
    if "LIGHTING PASS" not in log:
        raise ValueError(f"{folder} has no successful test result")
    poses = [line for line in log if line.startswith("LIGHTING ") and " sim=" in line]
    if len(poses) != len(VIEWS) or (reference and poses != reference):
        raise ValueError(f"Camera or weather changed in {folder}")
    rows = list(csv.DictReader((folder / "timings.csv").open()))
    if tuple(r["view"] for r in rows) != VIEWS:
        raise ValueError(f"Unexpected views in {folder}")
    for row in rows:
        if int(row["frames"]) < 1 or not (folder / (row["view"] + ".png")).is_file():
            raise ValueError(f"Incomplete view in {folder}")
        if not all(math.isfinite(float(row[k])) and float(row[k]) >= 0 for k in FIELDS):
            raise ValueError(f"Invalid timings in {folder}")
    return poses, rows


def build(out, runs):
    media = out / "media"
    stages, reference = [], []
    for path in runs:
        title, folder = path.split("=", 1)
        reference, rows = collect(Path(folder), reference)
        stages.append((title, Path(folder), rows))
    media.mkdir(exist_ok=True, parents=True)
    with (out / "frame-times.csv").open("w", newline="") as stream:
        writer = csv.DictWriter(stream, ["pass", *stages[0][2][0]])
        writer.writeheader()
        for idx, (title, folder, rows) in enumerate(stages):
            for row in rows:
                writer.writerow({"pass": title, **row})
                view = row["view"]
                for ext in ("png", "csv"):
                    shutil.copyfile(folder / f"{view}.{ext}", media / f"pass{idx}-{view}.{ext}")
    data = json.dumps([[name, rows] for name, _, rows in stages]).replace("<", r"\u003c")
    document = Path(__file__).with_name("comparison.html").read_text()
    (out / "lighting.html").write_text(document.replace("/*CAPTURES*/", data)
                                     .replace("<!--POSES-->", escape("\n".join(reference))))


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("output", type=Path)
    cli.add_argument("runs", nargs="+", metavar="LABEL=PATH")
    args = cli.parse_args()
    build(args.output, args.runs)
