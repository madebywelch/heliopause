"""Run the home, ledger, air and item checks in an isolated Unity project without a scene."""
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
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseHome.", dir=os.getenv("HELIOPAUSE_HOME_OUTPUT")))
    print(f"Unity logs at {logs}", flush=True)
    with tempfile.TemporaryDirectory(dir=logs, prefix="home-") as work:
        project = Path(work)
        verify.mirror(project, files)
        log = logs / "HomeChecks.log"
        command = [editor, "-batchmode", "-nographics", "-quit", "-job-worker-count", "3", "-projectPath", str(project),
                   "-logFile", str(log), "-executeMethod", "Heliopause.HomeChecks.Run"]
        code = verify.unity(command, dict(os.environ), int(os.environ.get("UNITY_TIMEOUT", "600")))
        count, _, failure, last = verify.evidence(log)
        for line in log.read_text(errors="replace").splitlines():
            if line.startswith(("MISSED ", "HOME ")):
                print(line)
        if code or failure or last != "home checks completed":
            raise RuntimeError(f"HomeChecks failed ({code}), see {log}. {failure}")
        print(f"HomeChecks passed, {count-1} checks", flush=True)


if __name__ == "__main__":
    run()
