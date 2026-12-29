"""Play the game with nothing but a controller, in an isolated, silent Editor."""
import os
from pathlib import Path
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path[:0] = [str(HERE.parent), str(HERE)]
import reads
import verify


def run():
    found = list(reads.strays())
    if found:
        raise RuntimeError("Read outside Hands:\n" + "\n".join(found))
    print("PASS every key, click and button is read by Hands", flush=True)
    files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    files[Path("Assets/Heliopause/Runtime/PadChecks.cs")] = (HERE / "PadChecks.cs").read_bytes()
    files[Path("Assets/Heliopause/Runtime/FoulAir.cs")] = (HERE.parent / "Crew/FoulAir.cs").read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopausePad.", dir=os.getenv("HELIOPAUSE_PAD_OUTPUT"))).resolve()
    print(f"Controller captures and logs for {digest[:12]} at {logs}", flush=True)
    with tempfile.TemporaryDirectory(dir=logs, prefix="pad-") as work:
        project = Path(work)
        verify.mirror(project, files)
        log = logs / "Unity.log"
        command = [editor, "-batchmode", "-disable-audio", "-job-worker-count", "3", "-projectPath", str(project),
                   "-logFile", str(log), "-executeMethod", "Heliopause.PadChecks.StartTests"]
        env = dict(os.environ, HELIOPAUSE_SHIP=os.getenv("HELIOPAUSE_SHIP", "Sounder"), HELIOPAUSE_SITE_SEED="1", HELIOPAUSE_PAD_OUTPUT=str(logs),
                   HELIOPAUSE_SAVE_ROOT=str(logs / "profile"))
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
