"""Look at bare worlds and at the tools of life. PILOT_PART is bare, tools, town, landings, obstacles or both."""
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify

SAID = ("PASS ", "PILOT ", "FAIL ", "Shader error", "program_source")


def run():
    part = os.environ.get("PILOT_PART", "both")
    parts = ("host", "guest") if part == "crew" else (part,)
    files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
    del files[verify.INJECT]
    files[Path("Assets/Heliopause/Runtime/LifeTour.cs")] = (HERE / "LifeTour.cs").read_bytes()
    files[Path("Assets/Heliopause/Runtime/LandingSurvey.cs")] = (HERE.parent / "Ores/LandingSurvey.cs").read_bytes()
    session = Path("Assets/Heliopause/Runtime/CrewSession.cs")
    with socket.socket() as free:
        free.bind(("127.0.0.1", 0))
        port = b"public int Port => %d;" % free.getsockname()[1]
    files[session], count = re.subn(rb"public int Port => [0-9]+;", port, files[session])
    if count != 1:
        raise ValueError("Cannot give the crew a port of its own")
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseLife.")).resolve()
    out = Path(os.environ.get("PILOT_KEEP", logs)).expanduser().resolve()
    shutil.rmtree(out, ignore_errors=True)
    out.mkdir(parents=True)
    print(f"Pictures and logs for {digest[:12]} at {out}", flush=True)
    limit = int(os.getenv("UNITY_TIMEOUT", "1800"))
    bad = []
    with tempfile.TemporaryDirectory(dir=logs, prefix="pilot-") as work, verify.unity_slot():
        children = []
        for each in parts:
            # A kept project spares half an hour of shaders.
            project = Path(os.environ["TOUR_CACHE"]).expanduser().resolve() / each if os.environ.get("TOUR_CACHE") else Path(work) / each
            verify.mirror(project, files)
            env = dict(os.environ, PILOT_PART=each, PILOT_OUTPUT=str(out), PILOT_MEETING=str(work),
                       HELIOPAUSE_SHIP="Swift" if each == "obstacles" else "Kestrel", HELIOPAUSE_SITE_SEED="1",
                       HELIOPAUSE_SAVE_ROOT=str(Path(work) / (each + "-saves")))
            log = out / f"{each}.log"
            children.append((each, log, subprocess.Popen(
                [editor, "-batchmode", "-disable-audio", "-job-worker-count", "3", "-projectPath", str(project),
                 "-logFile", str(log), "-executeMethod", "Heliopause.LifeTour.StartTests"], env=env, start_new_session=True)))
        end = time.monotonic() + limit
        try:
            while any(c.poll() is None for _, _, c in children) and time.monotonic() < end:
                time.sleep(.5)
        finally:
            for _, _, child in children:
                if child.poll() is None:
                    child.kill()
                    child.wait()
        for each, log, child in children:
            text = log.read_text(errors="replace") if log.exists() else ""
            for line in text.splitlines():
                if line.startswith(SAID) or "error CS" in line:
                    print(f"{each}: {line}")
            if child.returncode or "PASS completed" not in text or re.search(r"^PILOT (MISSED|STOPPED|ERROR)", text, re.M):
                bad.append(each)
    if bad:
        raise SystemExit("FAIL the pilot reports faults in " + ", ".join(bad))


if __name__ == "__main__":
    run()
