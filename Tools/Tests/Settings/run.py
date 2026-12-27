"""Check every setting in an isolated, silent Editor. HELIOPAUSE_SETTINGS_PICTURES=0 skips the pictures of each page."""
import os
from pathlib import Path
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


def run():
    files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    files[Path("Assets/Heliopause/Runtime/SettingsChecks.cs")] = (HERE / "SettingsChecks.cs").read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseSettings.", dir=os.getenv("HELIOPAUSE_SETTINGS_LOGS"))).resolve()
    print(f"Settings pictures and logs for {digest[:12]} at {logs}", flush=True)
    kept = os.getenv("HELIOPAUSE_SETTINGS_PROJECT")
    with tempfile.TemporaryDirectory(dir=logs, prefix="settings-") as work:
        project = Path(kept or work)
        verify.mirror(project, files)
        log = logs / "Unity.log"
        command = [editor, "-batchmode", "-disable-audio", "-job-worker-count", "3", "-projectPath", str(project),
                   "-logFile", str(log), "-executeMethod", "Heliopause.SettingsChecks.StartTests"]
        env = dict(os.environ, HELIOPAUSE_SITE_SEED="1", HELIOPAUSE_SETTINGS_OUTPUT=str(logs),
                   HELIOPAUSE_SAVE_ROOT=str(logs / "profile"))
        code = verify.unity(command, env, int(os.getenv("UNITY_TIMEOUT", "900")))
        checks, _, failure, last = verify.evidence(log)
        for line in log.read_text(errors="replace").splitlines():
            if line.startswith("PASS ") or "error CS" in line:
                print(line)
        if code or failure or last != "settings checks completed" or (logs / "failure.txt").exists():
            detail = (logs / "failure.txt").read_text() if (logs / "failure.txt").exists() else failure
            raise RuntimeError(f"settings failed ({code}), see {log}. {detail}")
        print(f"settings passed {checks-1} checks")


if __name__ == "__main__":
    run()
