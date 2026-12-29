"""Try the settings in a release player: the window, shaders, the pace, Automatic and the cost of each preset.

player.py build SOURCE CACHE APP
player.py play APP OUT      starts it twice, so that saving is tried across a real restart

HELIOPAUSE_SETTINGS_LEGS takes desktop (alone, build and play with this leg), saved, pages, window, pictures, automatic, cost and captures, and from
TryRoute.cs every (alone), scenes, camera, controls, sound, hud, keys, odd, shapes and costs.
HELIOPAUSE_SETTINGS_PLACE limits scenes to ship, outside, rain, flight, clouds or orbit. The
costs are only worth reading on a quiet machine. Do not use the Mac meanwhile.
"""
import os
from pathlib import Path
import shutil
import subprocess
import sys

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path[:0] = [str(HERE.parent), str(HERE.parent / "Perf")]
import perf


def build(source, cache, app):
    os.environ["HELIOPAUSE_PERF_RELEASE"] = "1"
    if os.environ.get("HELIOPAUSE_SETTINGS_LEGS") == "desktop":
        # First launch without the perf player's saved window or settings.
        import uuid
        perf.IDENTIFIER += ".desktop" + uuid.uuid4().hex
    # perf.build mirrors the sources first, so its copies of the routes go last.
    copy = shutil.copy

    def both(origin, target):
        for route in ("SettingsRoute.cs", "TryRoute.cs"):
            copy(HERE / route, cache / "Assets/Heliopause/Runtime/")
        return copy(origin, target)

    perf.shutil.copy = both
    return perf.build(source, cache, app)


def play(app, out):
    out.mkdir(parents=True, exist_ok=True)
    binary = next((app / "Contents/MacOS").iterdir())
    legs = os.environ.get("HELIOPAUSE_SETTINGS_LEGS", "saved,pages,window,pictures,automatic,cost")
    width, height = os.environ.get("HELIOPAUSE_PERF_SIZE", "1920x1080").split("x")
    failed = False
    for turn, part in enumerate(["saved", legs] if "saved" in legs else ["every", "every"] if legs == "every" else [legs]):
        env = dict(os.environ, HELIOPAUSE_SETTINGS_ROUTE=str(out), HELIOPAUSE_SETTINGS_LEGS=part, HELIOPAUSE_SAVE_ROOT=str(out / "save"))
        env.pop("HELIOPAUSE_PERF", None)
        env.setdefault("HELIOPAUSE_SITE_SEED", "1")
        env.setdefault("HELIOPAUSE_SHIP", "Kestrel")
        log = out / f"player-{turn}.log"
        with perf.slot(1800):
            window = [] if part == "desktop" else ["-screen-fullscreen", "0", "-screen-width", width, "-screen-height", height]
            subprocess.run([str(binary), "-logFile", str(log), *window], env=env, timeout=1500)
        text = log.read_text(errors="replace")
        for line in text.splitlines():
            if line.startswith(("PASS", "FAIL", "ROUTE", "Automatic", "Window asks")) or "Exception" in line:
                print(line)
        failed |= "ROUTE PASS" not in text
    return failed


if __name__ == "__main__":
    paths = [Path(p).resolve() for p in sys.argv[2:]]
    sys.exit({"build": build, "play": play}[sys.argv[1]](*paths))
