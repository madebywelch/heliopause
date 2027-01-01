"""Play with a controller in the editor (no arguments) or a test player.

HELIOPAUSE_PAD_BUILD=1 HELIOPAUSE_PERF_RELEASE=1 python3 Tools/Tests/Perf/perf.py build SOURCE CACHE APP
HELIOPAUSE_PAD_BUILD=1 bash Tools/Linux/build.sh FOLDER
python3 Tools/Tests/Pad/run.py --player APP_OR_LINUX_EXECUTABLE
"""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path[:0] = [str(HERE.parent), str(HERE)]
import reads
import verify


def editor_command(project, log):
    files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    files[Path("Assets/Heliopause/Runtime/PadChecks.cs")] = (HERE / "PadChecks.cs").read_bytes()
    files[Path("Assets/Heliopause/Runtime/FoulAir.cs")] = (HERE.parent / "Crew/FoulAir.cs").read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    print(f"Controller source {digest[:12]}", flush=True)
    verify.mirror(project, files)
    return [editor, "-batchmode", "-disable-audio", "-job-worker-count", "3", "-projectPath", str(project),
            "-logFile", str(log), "-executeMethod", "Heliopause.PadChecks.StartTests"]


def run():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, help="Pad test app bundle or executable")
    app = parser.parse_args().player
    found = list(reads.strays())
    if found:
        raise RuntimeError("Read outside Hands:\n" + "\n".join(found))
    print("PASS every key, click and button is read by Hands", flush=True)
    logs = Path(tempfile.mkdtemp(prefix="HeliopausePad.", dir=os.getenv("HELIOPAUSE_PAD_OUTPUT"))).resolve()
    print(f"Controller captures and logs at {logs}", flush=True)
    log = logs / "Unity.log"
    with tempfile.TemporaryDirectory(prefix="pad-") as work:
        if app:
            # ScreenCapture needs a window even with a graphics device in batch mode.
            binary = next((app / "Contents/MacOS").iterdir()) if app.is_dir() else app
            command = [str(binary.resolve()), "-disable-audio", "-job-worker-count", "3",
                       "-logFile", str(log), "-screen-fullscreen", "0", "-screen-width", "1920", "-screen-height", "1080"]
        else:
            command = editor_command(Path(work), log)
        env = dict(os.environ, HELIOPAUSE_SHIP=os.getenv("HELIOPAUSE_SHIP", "Kestrel"), HELIOPAUSE_SITE_SEED="1", HELIOPAUSE_PAD_OUTPUT=str(logs),
                   HELIOPAUSE_SAVE_ROOT=str(logs / "profile"))
        env.pop("HELIOPAUSE_PERF", None)
        env.pop("HELIOPAUSE_LOOK", None)
        if app and sys.platform == "darwin":
            # Keep AppKit from clipping the controller window on short displays.
            window = logs / "release.dylib"
            subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                            str(HERE.parent / "Perf/release.m"), "-o", str(window)], check=True)
            env["DYLD_INSERT_LIBRARIES"] = str(window)
        code = verify.unity(command, env, int(os.getenv("UNITY_TIMEOUT", "900")))
        checks, _, failure, last = verify.evidence(log)
        for line in log.read_text(errors="replace").splitlines():
            if line.startswith(("PASS ", "PAD ", "FAIL ")):
                print(line)
        # The first error of the game stops the run. Name it, no check does.
        stopped = logs / "failure.txt"
        if stopped.exists():
            failure = stopped.read_text(errors="replace").partition("\n")[0]
        if code or failure or last != "controller checks completed":
            raise RuntimeError(f"Controller checks failed ({code}), see {log}. {failure}")
        if not (logs / "profile/Journey.sav").exists():
            raise RuntimeError(f"Quitting with the controller saved nothing, see {log}.")
        print(f"Controller passed {checks-1} checks")


if __name__ == "__main__":
    run()
