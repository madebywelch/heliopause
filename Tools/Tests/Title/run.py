"""Check title switching and both ship launch paths in an isolated, silent Editor."""
import os
from pathlib import Path
import re
import socket
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify


def run():
    files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    files[Path("Assets/Heliopause/Runtime/TitleChecks.cs")] = (HERE / "TitleChecks.cs").read_bytes()
    # The checks host a crew. Two runs on one machine must not share its port.
    session = Path("Assets/Heliopause/Runtime/CrewSession.cs")
    with socket.socket() as free:
        free.bind(("127.0.0.1", 0))
        port = b"public int Port => %d;" % free.getsockname()[1]
    files[session], count = re.subn(rb"public int Port => [0-9]+;", port, files[session])
    if count != 1:
        raise ValueError("Cannot give the crew a port of its own")
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseTitle.", dir=os.getenv("HELIOPAUSE_TITLE_OUTPUT"))).resolve()
    print(f"Title captures and logs for {digest[:12]} at {logs}", flush=True)
    with tempfile.TemporaryDirectory(dir=logs, prefix="title-") as work:
        project = Path(work)
        verify.mirror(project, files)
        for ship in ("Kestrel", "Sounder", "Dray"):
            output = logs / ship
            output.mkdir()
            log = output / "Unity.log"
            command = [editor, "-batchmode", "-disable-audio", "-job-worker-count", "3",
                       "-projectPath", str(project), "-logFile", str(log),
                       "-executeMethod", "Heliopause.TitleChecks.StartTests"]
            env = dict(os.environ, HELIOPAUSE_SHIP=ship, HELIOPAUSE_SITE_SEED="1",
                       HELIOPAUSE_TITLE_OUTPUT=str(output), HELIOPAUSE_SAVE_ROOT=str(output / "profile"))
            code = verify.unity(command, env, int(os.getenv("UNITY_TIMEOUT", "600")))
            checks, _, failure, last = verify.evidence(log)
            if code or failure or last != "title checks completed" or (output / "failure.txt").exists():
                raise RuntimeError(f"{ship} title failed ({code}), see {log}. {failure}")
            if not (output / "profile/Journey.sav").exists():
                raise RuntimeError(f"{ship} quit in flight without saving, see {log}.")
            print(f"{ship} passed {checks-1} checks")
            for line in log.read_text(errors="replace").splitlines():
                if line.startswith("TITLE "):
                    print(line)


if __name__ == "__main__":
    run()
