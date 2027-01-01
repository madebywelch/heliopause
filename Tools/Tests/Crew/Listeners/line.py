"""Reproduce hp-sdlh5 with python3 -B Tools/Tests/Crew/Listeners/line.py <.NET 8 SDK folder>.

Requires local history for the named branches. Reuse the cadence compiler and
Unity stubs in an isolated source tree. Only the host and interest patches
affect that compiler's input. World records are charged by size in Line.cs.in.
"""
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
CREW = HERE.parent.relative_to(ROOT)
RUNTIME = Path("Assets/Heliopause/Runtime")
BASE = "8a1d582fd"


def build(work, sdk):
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=ROOT)

    def copy(path):
        target = work / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(git("show", f"{BASE}:{path}"))

    for name in ("NetChecks.cs", "NetSoak.cs", "Listeners/compare.py", "Listeners/Stubs.cs.in"):
        copy(CREW / name)
    for part in "Snapshot Interest Host Facts Wire Change Meter Place State Coordinates".split():
        copy(RUNTIME / f"Crew{part}.cs")
    for part, revision in [("Host", "ed12ecc1c"), ("Interest", "8d3b6289d")]:
        patch = git("diff", revision + "^", revision, "--", RUNTIME / f"Crew{part}.cs")
        subprocess.run(["git", "apply", "--directory", work.relative_to(ROOT)],
                       cwd=ROOT, input=patch, check=True)
    folder = work / CREW / "Listeners"
    (folder / "Soak.cs.in").write_bytes((HERE / "Line.cs.in").read_bytes())
    compiler = runpy.run_path(str(folder / "compare.py"))
    return compiler["build"](sdk, "line", None, cadence=True)


if __name__ == "__main__":
    sdk = Path(sys.argv[1]).resolve()
    (ROOT / "Temp").mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=ROOT / "Temp") as folder:
        program = build(Path(folder), sdk)
        print("players group active upload_Bps poses ground facts animals plants homes clock "
              "total busiest payload messages segments separate  (12 second counts)", flush=True)
        subprocess.run([sdk / "dotnet", program], check=True)
