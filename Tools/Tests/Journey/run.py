"""Run the solo save, restart and recovery checks in an isolated, muted Unity project."""
import os
from pathlib import Path
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


def run():
    files, _ = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    for source in HERE.glob("*.cs"):
        files[Path("Assets/Heliopause/Runtime") / source.name] = source.read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseJourney.", dir=os.getenv("HELIOPAUSE_JOURNEY_OUTPUT")))
    print(f"Unity logs at {logs}", flush=True)
    with tempfile.TemporaryDirectory(dir=logs, prefix="journey-") as work:
        project = Path(work)
        verify.mirror(project, files)
        steps = [
            ("JourneyChecks.CheckFiles", "Kestrel", "journey storage checks completed"),
            ("JourneyPlayChecks.WriteFlight", "Kestrel", "journey written"),
            ("JourneyPlayChecks.ReadFlight", "Sounder", "journey resumed"),
        ]
        for method, vessel, expected in steps:
            log = logs / (method + ".log")
            command = [editor, "-batchmode", "-job-worker-count", "3", "-projectPath", str(project),
                       "-logFile", str(log), "-executeMethod", "Heliopause." + method]
            if method.endswith("CheckFiles"):
                command.extend(["-nographics", "-quit"])
            env = dict(os.environ, HELIOPAUSE_SITE_SEED="404", HELIOPAUSE_SHIP=vessel,
                       HELIOPAUSE_SAVE_ROOT=str(project / "Build/Journey"))
            code = verify.unity(command, env, int(os.environ.get("UNITY_TIMEOUT", "600")))
            count, _, failure, last = verify.evidence(log)
            if code or failure or last != expected:
                raise RuntimeError(f"{method} failed ({code}), see {log}. {failure}")
            print(f"{method} passed, {count-1} checks", flush=True)


if __name__ == "__main__":
    run()
