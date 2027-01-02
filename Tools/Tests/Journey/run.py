"""Run the solo save, restart and recovery checks in an isolated, muted Unity project.

HELIOPAUSE_JOURNEY_BUILD=1 HELIOPAUSE_PERF_RELEASE=1 python3 Tools/Tests/Perf/perf.py build SOURCE CACHE APP
HELIOPAUSE_JOURNEY_BUILD=1 bash Tools/Linux/build.sh FOLDER
python3 Tools/Tests/Journey/run.py --player APP_OR_LINUX_EXECUTABLE
Use --fleet for all ships, including the Kestrel damage round trip and Dray swap. The editor is the default. Optional method and ship filters apply to either route.
"""
import argparse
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


def prepare_editor(project):
    files, _ = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    for source in HERE.glob("*.cs"):
        files[Path("Assets/Heliopause/Runtime") / source.name] = source.read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    verify.mirror(project, files)
    return editor


def run(only="", ship="", player=None, fleet=False):
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseJourney.", dir=os.getenv("HELIOPAUSE_JOURNEY_OUTPUT"))).resolve()
    print(f"Unity logs at {logs}", flush=True)
    # Studio collects the entire logs tree even if project cleanup fails.
    project = Path(tempfile.mkdtemp(prefix="journey-")).resolve()
    try:
        if player:
            binary = next((player / "Contents/MacOS").iterdir()) if player.is_dir() else player
            executable = str(binary.resolve())
        else:
            executable = prepare_editor(project)
        journey = project / "Build/Journey"
        steps = [
            ("JourneyChecks.CheckFiles", "Swift", "journey storage checks completed", journey),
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
        if not player and only == "ModeCheckFiles":
            steps = [("JourneyChecks.ModeCheckFiles", "Swift", "journey storage checks completed", journey)]
        elif not player and only == "HeatCheckFiles":
            steps = [("JourneyChecks.HeatCheckFiles", "Swift", "ship heat checked", journey)]
        elif not player and only == "Drift":
            steps = [("JourneyPlayChecks.Drift", "Swift", "drift checked", project / "Build/Drift")]
        if not fleet and ship in ("", "Swift") and only != "SwapShips":
            # Keep loading both historic files into their real ships from a Swift preview.
            steps = [(method, "Swift", expected, saves) for method, vessel, expected, saves in steps
                     if method in ("OldSaveChecks.Resume", "JourneyPlayChecks.WriteFlight", "JourneyPlayChecks.ReadFlight") or
                     (vessel == "Swift" and method != "JourneyPlayChecks.SwapShips")]
        matches = [step for step in steps if only in step[0] and ship in step[1]]
        if not matches:
            raise ValueError("No matching journey checks")
        for method, vessel, expected, saves in matches:
            log = logs / f"{method}-{vessel}-{saves.name}.log"
            command = [executable, "-batchmode", "-job-worker-count", "3", "-logFile", str(log)]
            if player:
                command.append("-disable-audio")
            else:
                command.extend(["-projectPath", str(project), "-executeMethod", "Heliopause." + method])
            if method.endswith("CheckFiles"):
                command.append("-nographics")
                if not player:
                    command.append("-quit")
            env = dict(os.environ, HELIOPAUSE_SITE_SEED="404", HELIOPAUSE_SHIP=vessel,
                       HELIOPAUSE_SAVE_ROOT=str(saves), HELIOPAUSE_OLD_SAVES=str(HERE / "Saves"),
                       HELIOPAUSE_SAVED_SHIP=saves.name.removeprefix("Old"))
            if player:
                env["HELIOPAUSE_JOURNEY_CHECK"] = method
                for key in ("HELIOPAUSE_PERF", "HELIOPAUSE_LOOK", "HELIOPAUSE_PAD_OUTPUT"):
                    env.pop(key, None)
            start = time.monotonic()
            code = verify.unity(command, env, int(os.environ.get("UNITY_TIMEOUT", "600")))
            minutes = (time.monotonic() - start) / 60
            count, _, failure, last = verify.evidence(log)
            if code or failure or last != expected:
                raise RuntimeError(f"{method} failed ({code}), see {log}. {failure}")
            print(f"{method} in {vessel} passed, {count-1} checks, {minutes:.2f} min", flush=True)
    finally:
        remove_project(project)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("only", nargs="?", default="")
    parser.add_argument("ship", nargs="?", default="")
    parser.add_argument("--fleet", action="store_true")
    parser.add_argument("--player", type=Path)
    run(**vars(parser.parse_args()))
