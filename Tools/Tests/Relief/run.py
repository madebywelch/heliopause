"""Survey all Vesper revisions in a disposable, muted editor project."""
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
    traffic = sys.argv[1:] == ["--cave-traffic"]
    check = "TerrainFlights" if flights else "ReliefChecks"
    if sys.argv[1:] == ["--damp"]:
        check = "DampChecks"
    if sys.argv[1:] == ["--wet"]:
        check = "WetChecks"
    if sys.argv[1:] == ["--hoarbroom"]:
        check = "HoarbroomChecks"
    if sys.argv[1:] in (["--landings"], ["--check-landings"], ["--verify-landings"], ["--repair-landings"]):
        check = "LandingBake"
        files[Path("Assets/Heliopause/Runtime/FirstRoom.cs")] = (HERE.parent / "Home/FirstRoom.cs").read_bytes()
        files[Path("Assets/Heliopause/Runtime/LandingReach.cs")] = (HERE.parent / "Ores/LandingReach.cs").read_bytes()
    if sys.argv[1:] == ["--cliffs"]:
        check = "CliffChecks"
        # StartLife supplies the scene-free FaunaField constructor.
        for item in (HERE / "StartLife.cs", HERE / "LandingBake.cs",
                     HERE.parent / "Home/FirstRoom.cs", HERE.parent / "Ores/LandingReach.cs"):
            files[Path("Assets/Heliopause/Runtime") / item.name] = item.read_bytes()
    if sys.argv[1:] == ["--start-life"]:
        check = "StartLife"
    if sys.argv[1:] == ["--rocks"]:
        check = "RockChecks"
    if sys.argv[1:] == ["--mouths"]:
        check = "MouthChecks"
    source = HERE
    if sys.argv[1:] == ["--reach"]:
        check = "LandingReach"
        source = HERE.parent / "Ores"
        files[Path("Assets/Heliopause/Runtime/FirstRoom.cs")] = (HERE.parent / "Home/FirstRoom.cs").read_bytes()
    if sys.argv[1:] == ["--treeline"]:
        check = "TreelineSurvey"
        source = HERE.parent / "Flora"
    if sys.argv[1:] == ["--dawnflush"]:
        check = "DawnflushChecks"
        source = HERE.parent / "Flora"
    if sys.argv[1:] == ["--cellarer"]:
        check = "CellarerChecks"
        source = HERE.parent / "Life"
    if traffic:
        check = "CaveTraffic"
        source = HERE.parent / "Ground"
        files[Path("Assets/Heliopause/Runtime/CaveChecks.cs")] = (source / "CaveChecks.cs").read_bytes()
    if sys.argv[1:] == ["--caves"]:
        check = "CaveChecks"
        source = HERE.parent / "Ground"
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
        elif not traffic:
            cmd.append("-quit")
        env = dict(os.environ, HELIOPAUSE_SHIP="Swift" if flights else "Dray" if traffic else "Kestrel", HELIOPAUSE_SITE_SEED="1",
                   HELIOPAUSE_SAVE_ROOT=str(root), HELIOPAUSE_OLD_SAVES=str(HERE.parent / "Journey/Saves"))
        # CliffChecks samples existing clearings. Keep their ramp counts and
        # log thin views for review even when a fresh bake would reject them.
        if sys.argv[1:] in (["--check-landings"], ["--cliffs"]):
            env["VESPER_CHECK_LIST"] = "1"
        if sys.argv[1:] in (["--verify-landings"], ["--repair-landings"]):
            env["VESPER_LIST_MODE"] = "repair" if sys.argv[1] == "--repair-landings" else "verify"
        if check in ("LandingBake", "LandingReach", "StartLife", "TreelineSurvey", "CliffChecks"):
            env["HELIOPAUSE_SHIP"] = "Swift"
        if check == "TreelineSurvey":
            env["TREELINE_SITES"] = str(source / "TreelineSites.csv")
        if check in ("LandingReach", "CliffChecks"):
            env["HELIOPAUSE_VARIED_LANDINGS"] = "1"
        try:
            code = verify.unity(cmd, env, int(os.getenv("UNITY_TIMEOUT", "600")))
        except RuntimeError:
            if log.exists():
                lines = log.read_text(errors="replace").splitlines()
                for line in lines:
                    if line.startswith(("PASS ", "FAIL ", "RELIEF ")):
                        print(line)
                print("\n".join(lines[-30:]))
            raise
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
