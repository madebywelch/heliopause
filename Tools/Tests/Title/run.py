"""Run the title suite in a private test player.

run.py [SHIP ...]                  build one temporary player and run the suite
run.py --build APP                 make a Mac test player and APP.dylib
run.py --player APP [SHIP ...]     use that player without an editor
run.py --editor [SHIP ...]         compare with the original Game view
"""
import argparse
import os
from pathlib import Path
import plistlib
import re
import socket
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


# Sounder saves reopen in Dray. OldSaveChecks covers that transfer.
SHIPS = ("Swift", "Kestrel", "Dray", "Turnstone", "Heron")


def prepare(project):
    files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    files[Path("Assets/Heliopause/Runtime/TitleChecks.cs")] = (HERE / "TitleChecks.cs").read_bytes()
    # A prebuilt player must still pick a private crew port on each run.
    session = Path("Assets/Heliopause/Runtime/CrewSession.cs")
    port = b'public int Port => int.Parse(System.Environment.GetEnvironmentVariable("HELIOPAUSE_TITLE_PORT"));'
    files[session], count = re.subn(rb"public int Port => [0-9]+;", port, files[session])
    if count != 1:
        raise ValueError("Cannot give the crew a port of its own")
    # mirror assigns a private product name. Isolate the Mac bundle ID too.
    files[verify.SETTINGS], count = re.subn(rb"(?m)^    Standalone: com\.madebywelch\.heliopause$",
        b"    Standalone: com.madebywelch.heliopause.title", files[verify.SETTINGS])
    if count != 1:
        raise ValueError("Cannot isolate title player preferences")
    verify.mirror(project, files)
    print(f"Title source {digest[:12]}", flush=True)
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    return [editor, "-batchmode", "-disable-audio", "-job-worker-count", "3", "-projectPath", str(project)]


def window_library(app):
    return app.with_name(app.name + ".dylib")


def build(editor, app, logs):
    log = logs / "build.log"
    command = editor + ["-quit", "-logFile", str(log), "-executeMethod", "Heliopause.TitleChecks.Build"]
    with verify.unity_slot():
        code = verify.run_editor(command, dict(os.environ, HELIOPAUSE_TITLE_APP=str(app)),
                                 int(os.getenv("UNITY_TIMEOUT", "1200")))
    _, completed, failure, _ = verify.evidence(log)
    if code or failure or not completed:
        raise RuntimeError(f"Title build failed ({code}), see {log}. {failure}")

    # AppKit clips a 1080p window to 931 pixels on the Studio. Reuse the
    # release checks' window helper, with no tracing or timing enabled.
    subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                    str(HERE.parent / "Perf/release.m"), "-o", str(window_library(app))], check=True)


def check(command, logs, ships, **environment):
    start = time.monotonic()
    for ship in ships:
        output = logs / ship
        output.mkdir()
        log = output / "Unity.log"
        report = output / "failure.txt"
        with socket.socket() as free:
            free.bind(("127.0.0.1", 0))
            port = str(free.getsockname()[1])
        env = dict(os.environ, HELIOPAUSE_SHIP=ship, HELIOPAUSE_SITE_SEED="1", HELIOPAUSE_TITLE_PORT=port,
                   HELIOPAUSE_TITLE_OUTPUT=str(output), HELIOPAUSE_SAVE_ROOT=str(output / "profile"), **environment)
        with verify.unity_slot():
            code = verify.run_editor(command + ["-logFile", str(log)], env, int(os.getenv("UNITY_TIMEOUT", "600")),
                                     failure_report=report)
        checks, _, failure, last = verify.evidence(log)
        if code or failure or last != "title checks completed" or report.exists():
            reason = report.read_text(errors="replace").partition("\n")[0] if report.exists() else failure
            raise RuntimeError(f"{ship} title failed ({code}), see {log}. {reason}")
        if not (output / "profile/Journey.sav").exists():
            raise RuntimeError(f"{ship} quit in flight without saving, see {log}.")
        print(f"{ship} passed {checks-1} checks", flush=True)
        for line in log.read_text(errors="replace").splitlines():
            if line.startswith(("TITLE ", "LOOK ")):
                print(line)
    print(f"Title checks took {(time.monotonic()-start)/60:.2f} minutes", flush=True)


def play(app, logs, ships):
    binary = app
    environment = {}
    if app.is_dir():
        info = plistlib.loads((app / "Contents/Info.plist").read_bytes())
        binary = app / "Contents/MacOS" / info["CFBundleExecutable"]
        library = window_library(app)
        if not library.is_file():
            raise FileNotFoundError(f"Missing title window helper {library}")
        environment["DYLD_INSERT_LIBRARIES"] = str(library)
    return check([str(binary), "-screen-fullscreen", "0", "-screen-width", "1920", "-screen-height", "1080",
                  "-job-worker-count", "3"], logs, ships, **environment)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--editor", action="store_true")
    mode.add_argument("--build", type=Path)
    mode.add_argument("--player", type=Path)
    parser.add_argument("ships", nargs="*")
    args = parser.parse_args()
    ships = args.ships or ("Swift",)
    if not set(ships).issubset(SHIPS) or len(set(ships)) != len(ships):
        parser.error("Select distinct ships from " + ", ".join(SHIPS))
    if args.build and args.ships:
        parser.error("--build takes only an app path")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseTitle.", dir=os.getenv("HELIOPAUSE_TITLE_OUTPUT"))).resolve()
    print(f"Title captures and logs at {logs}", flush=True)
    if args.player:
        return play(args.player.resolve(), logs, ships)
    with tempfile.TemporaryDirectory(prefix="title-") as work:
        editor = prepare(Path(work))
        if args.editor:
            return check(editor + ["-executeMethod", "Heliopause.TitleChecks.StartTests"], logs, ships)
        if args.build:
            return build(editor, args.build.resolve(), logs)
        with tempfile.TemporaryDirectory(prefix="title-player-") as output:
            app = Path(output).resolve() / "Title.app"
            build(editor, app, logs)
            play(app, logs, ships)


if __name__ == "__main__":
    main()
