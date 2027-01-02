"""Run Home checks in the editor or a headless test player.

HELIOPAUSE_HOME_BUILD=1 HELIOPAUSE_PERF_RELEASE=1 python3 Tools/Tests/Perf/perf.py build SOURCE CACHE APP
HELIOPAUSE_HOME_BUILD=1 bash Tools/Linux/build.sh FOLDER
python3 Tools/Tests/Home/run.py --player APP_OR_LINUX_EXECUTABLE [--starts]
"""
import argparse
import os
from pathlib import Path
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


def editor_command(project, check):
    files, _ = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    for source in HERE.glob("*.cs"):
        files[Path("Assets/Heliopause/Runtime") / source.name] = source.read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    verify.mirror(project, files)
    return [editor, "-quit", "-projectPath", str(project), "-executeMethod", f"Heliopause.{check}.Run"]


def run():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--starts", action="store_true")
    parser.add_argument("--player", type=Path, default=os.getenv("HELIOPAUSE_HOME_PLAYER"))
    args = parser.parse_args()
    check = "FirstRoom" if args.starts else "HomeChecks"
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseHome.", dir=os.getenv("HELIOPAUSE_HOME_OUTPUT"))).resolve()
    print(f"Unity logs at {logs}", flush=True)
    log = logs / f"{check}.log"
    env = dict(os.environ, HELIOPAUSE_SHIP="Swift", HELIOPAUSE_SAVE_ROOT=str(logs / "profile"))
    if args.starts:
        env.update(HELIOPAUSE_SHIP="Swift", HELIOPAUSE_VARIED_LANDINGS="1")
        env.setdefault("OUT", str(logs))
    with tempfile.TemporaryDirectory(prefix="home-") as work:
        if args.player:
            app = args.player
            binary = next((app / "Contents/MacOS").iterdir()) if app.is_dir() else app
            command = [str(binary.resolve())]
            env["HELIOPAUSE_HOME_SUITE"] = check
            for key in ("HELIOPAUSE_PERF", "HELIOPAUSE_LOOK", "HELIOPAUSE_PAD_OUTPUT"):
                env.pop(key, None)
        else:
            command = editor_command(Path(work), check)
        command += ["-batchmode", "-nographics", "-job-worker-count", "3", "-logFile", str(log)]
        code = verify.unity(command, env, int(os.environ.get("UNITY_TIMEOUT", "600")))
    count, _, failure, last = verify.evidence(log)
    for line in log.read_text(errors="replace").splitlines():
        if line.startswith(("MISSED ", "HOME ", "FIRST ", "Assets/", "FAIL ")):
            print(line)
    if code or failure or last != ("first rooms completed" if args.starts else "home checks completed"):
        raise RuntimeError(f"{check} failed ({code}), see {log}. {failure}")
    if not args.starts:
        print(f"HomeChecks passed, {count-1} checks", flush=True)


if __name__ == "__main__":
    run()
