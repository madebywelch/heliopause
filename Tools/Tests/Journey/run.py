"""Run the solo save, restart and recovery checks in an isolated, muted Unity project."""
import errno
import os
from pathlib import Path
import shutil
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


def remove_project(project):
    # A shader writer can repopulate a directory after the editor exits.
    for delay in (0, 0.1, 0.5):
        if delay:
            time.sleep(delay)
        try:
            shutil.rmtree(project)
            return
        except OSError as error:
            if error.errno != errno.ENOTEMPTY:
                raise
            last = error
    print(f"Warning: could not remove {project} after retries: {last}", file=sys.stderr)


def run(only="", ship=""):
    files, _ = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    for source in HERE.glob("*.cs"):
        files[Path("Assets/Heliopause/Runtime") / source.name] = source.read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseJourney.", dir=os.getenv("HELIOPAUSE_JOURNEY_OUTPUT")))
    print(f"Unity logs at {logs}", flush=True)
    # Studio collects the entire logs tree even if project cleanup fails.
    project = Path(tempfile.mkdtemp(prefix="journey-")).resolve()
    try:
        verify.mirror(project, files)
        journey = project / "Build/Journey"
        steps = [
            ("JourneyChecks.CheckFiles", "Kestrel", "journey storage checks completed", journey),
            ("JourneyPlayChecks.WriteFlight", "Kestrel", "journey written", journey),
            ("JourneyPlayChecks.ReadFlight", "Dray", "journey resumed", journey),
        ]
        for saved, expected, vessel in (("Kestrel", "Kestrel", "Dray"), ("Sounder", "Dray", "Kestrel")):
            root = project / "Build" / f"Old{expected}"
            root.mkdir(parents=True)
            shutil.copyfile(HERE / "Saves" / f"{saved}.sav", root / "Journey.sav")
            steps.append(("OldSaveChecks.Resume", vessel, "old journey resumed", root))
        steps += [("JourneyPlayChecks.DoorHabits", vessel, "door habits checked", project / "Build" / f"Doors{vessel}")
                  for vessel in ("Swift", "Dray", "Turnstone", "Kestrel", "Heron", "Surveyor")]
        steps.append(("JourneyPlayChecks.SwapShips", "Swift", "ships swapped", project / "Build/Swap"))
        steps += [(f"JourneyPlayChecks.{name}", "Swift", "hands and place kept", project / "Build" / name)
                  for name in ("Hands", "ToppledHands")]
        if only == "ModeCheckFiles":
            steps = [("JourneyChecks.ModeCheckFiles", "Kestrel", "journey storage checks completed", journey)]
        if only == "HeatCheckFiles":
            steps = [("JourneyChecks.HeatCheckFiles", "Swift", "ship heat checked", journey)]
        if only == "Drift":
            steps = [("JourneyPlayChecks.Drift", "Swift", "drift checked", project / "Build/Drift")]
        for method, vessel, expected, saves in steps:
            if only not in method or ship not in vessel:
                continue
            log = logs / f"{method}-{vessel}.log"
            command = [editor, "-batchmode", "-job-worker-count", "3", "-projectPath", str(project),
                       "-logFile", str(log), "-executeMethod", "Heliopause." + method]
            if method.endswith("CheckFiles"):
                command.extend(["-nographics", "-quit"])
            env = dict(os.environ, HELIOPAUSE_SITE_SEED="404", HELIOPAUSE_SHIP=vessel,
                       HELIOPAUSE_SAVE_ROOT=str(saves), HELIOPAUSE_OLD_SAVES=str(HERE / "Saves"),
                       HELIOPAUSE_SAVED_SHIP=saves.name.removeprefix("Old"))
            code = verify.unity(command, env, int(os.environ.get("UNITY_TIMEOUT", "600")))
            count, _, failure, last = verify.evidence(log)
            if code or failure or last != expected:
                raise RuntimeError(f"{method} failed ({code}), see {log}. {failure}")
            print(f"{method} in {vessel} passed, {count-1} checks", flush=True)
    finally:
        remove_project(project)


if __name__ == "__main__":
    run(*sys.argv[1:3])  # a part of a name runs those alone, a ship after it only that ship
