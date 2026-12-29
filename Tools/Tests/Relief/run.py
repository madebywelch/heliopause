"""Survey all Vesper revisions in a disposable, muted editor project."""
import gzip
import os
import shutil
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
    flights = sys.argv[1:] == ["--flights"]
    check = "TerrainFlights" if flights else "ReliefChecks"
    if sys.argv[1:] == ["--damp"]:
        check = "DampChecks"
    if sys.argv[1:] == ["--wet"]:
        check = "WetChecks"
    if sys.argv[1:] == ["--hoarbroom"]:
        check = "HoarbroomChecks"
    if check == "ReliefChecks" and not sys.argv[1:]:
        # Distinguish the two identical bakes only in the disposable survey.
        resource = Path("Assets/Heliopause/Shore/Resources/Vesper2.bytes")
        planes = bytearray(gzip.decompress(files[resource]))
        cells = len(planes) // 8
        planes[:2*cells] = (8*(1024+3000)).to_bytes(2, "little") * cells
        files[resource] = gzip.compress(planes, mtime=0)
    source = HERE
    if sys.argv[1:] == ["--dawnflush"]:
        check = "DawnflushChecks"
        source = HERE.parent / "Flora"
    if sys.argv[1:] == ["--cellarer"]:
        check = "CellarerChecks"
        source = HERE.parent / "Life"
    files[Path(f"Assets/Heliopause/Runtime/{check}.cs")] = (source / f"{check}.cs").read_bytes()
    version = files[verify.VERSION].decode().splitlines()[0].split()[1]
    editor = os.getenv("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    logs = Path(tempfile.mkdtemp(prefix="HeliopauseRelief.")).resolve()
    print(f"Surveying {digest[:12]} in {logs}", flush=True)
    with tempfile.TemporaryDirectory(dir=logs, prefix="survey-") as work:
        project = Path(work)
        verify.mirror(project, files)
        log = logs / "Unity.log"
        cmd = [editor, "-batchmode", "-disable-audio", "-nographics", "-job-worker-count", "4",
               "-projectPath", str(project), "-logFile", str(log), "-executeMethod",
               f"Heliopause.{check}.Run"]
        root = logs / "profile"
        root.mkdir()
        if flights:
            (root / "disposable").touch()
            shutil.copyfile(HERE.parent / "Journey/Saves/Sounder.sav", root / "Journey.sav")
        else:
            cmd.append("-quit")
        env = dict(os.environ, HELIOPAUSE_SHIP="Swift" if flights else "Kestrel", HELIOPAUSE_SITE_SEED="1",
                   HELIOPAUSE_SAVE_ROOT=str(root), HELIOPAUSE_OLD_SAVES=str(HERE.parent / "Journey/Saves"))
        code = verify.unity(cmd, env, int(os.getenv("UNITY_TIMEOUT", "600")))
        for line in log.read_text(errors="replace").splitlines():
            if "Leak Detected : Persistent" in line:
                raise RuntimeError(f"Native memory still in use after survey shutdown ({log}). {line}")
            if line.startswith(("PASS ", "FAIL ", "RELIEF ")) or "error CS" in line:
                print(line)
        _, complete, failure, _ = verify.evidence(log)
        if code or failure or not complete:
            raise RuntimeError(f"Survey failed ({code}), see {log}. {failure}")


if __name__ == "__main__":
    run()
