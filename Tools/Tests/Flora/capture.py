"""Render flora siblings and two measurements of the same wind interval in an isolated Unity copy."""

import argparse
import csv
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
BASELINE = "f33d79976c3b6d474001e5b64b3393da13f947bc"
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


def baseline(path):
    return subprocess.check_output(
        ["git", "show", f"{BASELINE}:Assets/Heliopause/{path}"], cwd=ROOT, text=True
    )


def prepare(project):
    """Only add test code to the isolated project. Do not open the working tree."""
    for folder in ("Assets", "Packages", "ProjectSettings"):
        shutil.copytree(ROOT / folder, project / folder)
    root = project / "Assets/Heliopause"
    runtime = root / "Runtime"
    shaders = root / "Shaders"
    for name in ("LineageProbe.cs", "WindProbe.cs"):
        shutil.copyfile(HERE / name, runtime / name)
    old = baseline("Runtime/FloraWind.cs")
    (runtime / "FloraWindBefore.cs").write_text(old.replace("class FloraWind", "class FloraWindBefore"))
    reference = baseline("Shaders/Flora.shader").replace("Heliopause/Flora", "Hidden/FloraBefore")
    (shaders / "FloraBefore.shader").write_text(reference)

    # Extract the rendering function verbatim so the readback cannot drift from the shader.
    probe = (HERE / "BendProbe.shader").read_text()
    for tag, src in (("Before", reference), ("Now", (shaders / "Flora.shader").read_text())):
        code = src[src.index("#include"):src.index("float Vein(")]
        if "float3 Bend(" not in code:
            raise ValueError("Expected the flora vertex deformation before Vein()")
        instrument = probe.replace("Hidden/ProbeNow", "Hidden/Probe" + tag)
        instrument = instrument.replace('#include "Bend.hlsl"', code)
        (shaders / f"Probe{tag}.shader").write_text(instrument)


def render(output, editor, trees_only):
    log = output / "unity.log"
    with tempfile.TemporaryDirectory(prefix="HeliopauseFlora.") as tmp:
        project = Path(tmp)
        prepare(project)
        with verify.unity_slot():
            result = subprocess.run([
                editor, "-batchmode", "-job-worker-count", "2", "-projectPath", project,
                "-logFile", log, "-executeMethod", "Heliopause.LineageProbe.Inspect",
            ], timeout=900, env=dict(os.environ, FLORA_GALLERY=str(output) + os.sep,
                                      FLORA_TREES_ONLY="1" if trees_only else "0"))
    text = log.read_text(errors="replace")
    for line in text.splitlines():
        if line.startswith(("METRICS ", "FAIL ", "WIND ", "TREE ", "REVERSAL ", "LINEAGE COMPLETE", "Shader error")):
            print(line, flush=True)
    if result.returncode or "LINEAGE COMPLETE issues=0" not in text:
        raise SystemExit(f"Flora capture failed. See {log}")


def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-nostdin", "-loglevel", "error", "-y", "-filter_threads", "1",
                    "-filter_complex_threads", "1", *args], check=True)


def finish(directory):
    records = json.loads((directory / "lineages.json").read_text())
    families = {r["world"] + "-" + r["species"] for r in records}
    if len(records) != 24 or len({r["name"] for r in records}) != 24 or len(families) != 8:
        raise ValueError("Expected 24 distinct named varieties in eight families")
    for name in sorted(families):
        inputs = []
        for variant in range(3):
            path = directory / f"{name}-{variant}.png"
            sibling = directory / f"{name}-{variant}-sibling.png"
            if path.stat().st_size <= 10000 or path.read_bytes() == sibling.read_bytes():
                raise ValueError(f"Empty or duplicate population capture for {path}")
            inputs.extend(["-i", path])
        ffmpeg(*inputs, "-filter_complex", "hstack=inputs=3", "-frames:v", "1", "-threads", "1",
               directory / (name + ".png"))

    with (directory / "wind.tsv").open() as data:
        rows = list(csv.DictReader(data, delimiter="\t"))
    if len(rows) != 300 or any(a[k] != b[k] for a, b in zip(rows, rows[150:])
                               for k in ("time", "windX", "windZ", "rain")):
        raise ValueError("Wind replays did not use identical weather and timestamps")
    encode_clips(directory, ["grass-before", "grass"], comparison="grass-compare")
    print("PASS 48 plant studies, 8 triptychs and 3 silent 5-second replays at 30 fps")


def encode_clips(directory, videos, comparison=None):
    encode = ["-an", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-colorspace", "bt709",
              "-color_primaries", "bt709", "-color_trc", "bt709", "-threads", "1", "-crf", "16",
              "-preset", "veryfast", "-movflags", "+faststart"]
    raw = ["-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", "1280x720", "-framerate", "30", "-i"]
    source = []
    for name in videos:
        src = directory / (name + ".rgb")
        if src.stat().st_size != 1280 * 720 * 3 * 150:
            raise ValueError(f"Truncated raw frames in {src}")
        ffmpeg(*raw, src, "-vf", "vflip,scale=out_color_matrix=bt709", *encode, directory / (name + ".mp4"))
        source.extend([*raw, src])
    if comparison:
        ffmpeg(*source, "-filter_complex", "hstack=inputs=2,vflip,scale=out_color_matrix=bt709",
               *encode, directory / (comparison + ".mp4"))
    for name in videos + ([comparison] if comparison else []):
        fields = subprocess.check_output(["ffprobe", "-v", "error", "-show_entries",
            "stream=codec_type,width,height,avg_frame_rate,nb_frames,duration", "-of", "json",
            directory / (name + ".mp4")])
        streams = json.loads(fields)["streams"]
        if (len(streams) != 1 or streams[0]["codec_type"] != "video" or
                int(streams[0]["nb_frames"]) != 150 or streams[0]["avg_frame_rate"] != "30/1"):
            raise ValueError(f"Unexpected streams for {name}: {streams}")
    for name in videos:
        (directory / (name + ".rgb")).unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="Empty directory outside the project")
    parser.add_argument("--trees-only", action="store_true",
                        help="Render only the current Tidewillow and Crown Spire weather replays")
    args = parser.parse_args()
    out = args.output.resolve()
    if out == ROOT or ROOT in out.parents:
        parser.error("Select an output directory outside the Unity project")
    for tool in ("git", "ffmpeg", "ffprobe"):
        if not shutil.which(tool):
            parser.error(f"Missing {tool} on PATH")
    version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    if not os.access(editor, os.X_OK):
        parser.error(f"Set UNITY_EDITOR to the Unity {version} executable")
    out.mkdir(parents=True, exist_ok=True)
    if any(out.iterdir()):
        parser.error("Output directory must be empty")
    if hasattr(os, "nice"):
        os.nice(15)
    render(out, editor, args.trees_only)
    if args.trees_only:
        encode_clips(out, ["breeze", "squall"])
        print("PASS two silent 5-second canopy replays at 30 fps")
    else:
        finish(out)


if __name__ == "__main__":
    main()
