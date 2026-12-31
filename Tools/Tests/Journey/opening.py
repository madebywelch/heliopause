"""Run on a Studio. Only the temporary release player has the recorder."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import uuid
import zipfile

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parent / "Perf"))
import perf

out = Path(os.environ["OUT"]).resolve()
site = sys.argv[1] if len(sys.argv) > 1 else "first"
if site not in ("first", "second", "survey"):
    sys.exit("Choose first, second or survey")
out = out / (site + "-retry" if site == "second" else site)
out.mkdir(exist_ok=True)
cache = Path.home() / "Library/Caches/Heliopause/opening"
app = cache.parent / "Opening.app"
runtime = cache / "Assets/Heliopause/Runtime"
os.environ["HELIOPAUSE_PERF_RELEASE"] = "1"
perf.IDENTIFIER += ".opening" + uuid.uuid4().hex
editor = perf.editor


def instrument(*args):
    shutil.copy(here / "JourneyOpeningRecorder.cs", runtime)
    for file, needle, extra in [
        ("Expedition", "var site=LandingSite.Find(seed);", ' Debug.Log($"Landing site {site.East},{site.North}");'),
        ("StarMap", "label.normal.textColor=label.hover.textColor=tint;", " JourneyOpeningRecorder.Label(text,r);"),
        ("Instruments", "var r=new Rect(x,y,width,size+14);", ""),
        ("SettingsMenu", "var r=new Rect(x,y,width,size+14);", ""),
    ]:
        path = runtime / (file + ".cs")
        source = path.read_text()
        assert source.count(needle) == 1
        replacement = needle + extra
        if not extra:
            replacement += " JourneyOpeningRecorder.Label(message,r);"
        path.write_text(source.replace(needle, replacement))
    # A new Swift takes the first viable start. Exercise the other
    # surveyed clearing or the normal fallback in this Studio copy only.
    if site != "first":
        path = runtime / "JourneyStart.cs"
        source = path.read_text()
        needle = "foreach(var start in Starts) if(Appraise("
        assert source.count(needle) == 1
        starts = "new[]{Starts[1]}" if site == "second" else "Array.Empty<Start>()"
        path.write_text(source.replace(needle, needle.replace("Starts", starts)))
    return editor(*args)


perf.editor = instrument
if perf.build(perf.verify.ROOT, cache, app):
    sys.exit(1)
binary = next((app / "Contents/MacOS").iterdir())
with tempfile.TemporaryDirectory() as scratch, perf.slot(1800):
    frames = Path(scratch) / "frames"
    frames.mkdir()
    env = dict(os.environ, HELIOPAUSE_SAVE_ROOT=scratch, OPENING=str(out), FILM=str(frames))
    for var in ("HELIOPAUSE_PERF", "HELIOPAUSE_SITE_SEED", "HELIOPAUSE_SHIP"):
        env.pop(var, None)
    log = out / "player.log"
    env["LAUNCH"] = str(time.time())
    # Publish completed minutes as we go. A lost Studio connection used
    # to take even the first frame with it. Keep the current JPEG out.
    minute = 0

    def publish(finished=False):
        global minute
        images = sorted(frames.glob("*.jpg"))
        if not images:
            return
        until = 15 if finished else int(images[-1].stem) // 60000
        while minute < until:
            name = f"minute-{minute:02}.zip"
            with zipfile.ZipFile(frames / name, "w") as archive:
                for path in images:
                    if int(path.stem) // 60000 == minute:
                        archive.write(path, path.name)
            shutil.move(frames / name, out / name)
            minute += 1

    with subprocess.Popen([binary, "-logFile", log], env=env) as player:
        try:
            for _ in range(96):
                try:
                    result = player.wait(timeout=10)
                    break
                except subprocess.TimeoutExpired:
                    publish()
            else:
                sys.exit("Opening exceeded 960 seconds")
        finally:
            if player.poll() is None:
                player.kill()
    publish(True)
    if result:
        sys.exit(result)
    for path in Path(scratch).rglob("Journey times.txt"):
        shutil.copy(path, out)
    for line in log.read_text(errors="replace").splitlines():
        if "Exception" in line or "Landing site" in line or "Build 0" in line:
            print(line[:240])
    print((out / "input.txt").read_text()[:1400])

    # Retain the launch clock across loading stalls and missed samples.
    with (out / "film.txt").open("w") as listing:
        images = sorted(frames.glob("*.jpg"))
        if not images:
            sys.exit("No rendered frames")
        print(f"file '{images[0].name}'", file=listing)
        print(f"duration {int(images[0].stem)/1000:.3f}", file=listing)
        for frame, following in zip(images, images[1:] + [None]):
            end = int(following.stem) if following else 900000
            print(f"file '{frame.name}'", file=listing)
            print(f"duration {(end - int(frame.stem))/1000:.3f}", file=listing)
        print(f"file '{images[-1].name}'", file=listing)
    print(site, len(images), "frames", images[0].name, images[-1].name)
    print("Unzip and run ffmpeg -f concat -i film.txt -vf fps=4 -c:v libx264 "
          "-pix_fmt yuv420p -crf 23 -movflags +faststart opening.mp4")
