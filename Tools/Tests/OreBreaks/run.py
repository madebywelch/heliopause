"""Run only the ore histories with the compiler and managed references from Logic."""
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
TEMP = ROOT / "Temp/logic"
TEMP.mkdir(parents=True, exist_ok=True)


def trial(folder):
    # Reproduce the pre-integration run. Do not resolve any new merge conflicts.
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=ROOT)

    def extract(revision, *paths):
        data = git("archive", revision, *paths)
        subprocess.run(["tar", "-xf", "-"], cwd=folder, input=data, check=True)

    merged = subprocess.run(["git", "merge-tree", "--write-tree", "--name-only",
                             "dc85ad616", "1a3bba930"], cwd=ROOT, capture_output=True, text=True)
    tree, *conflicts = merged.stdout.split("\n\n")[0].splitlines()
    runtime = "Assets/Heliopause/Runtime/"
    if merged.returncode != 1 or conflicts != [runtime+"JourneyRecord.cs", runtime+"JourneyStore.cs"]:
        sys.exit("Unexpected trial merge result: " + merged.stdout + merged.stderr)
    extract(tree, runtime, "Assets/Heliopause/Shore", "Tools/Tests")
    extract("1a3bba930", *conflicts)  # wide homes 35, guest awards 36, host book 37
    extract("c296010c3", "Tools/Tests/Logic")
    extract("94ed31849", "Tools/Tests/OreBreaks/Main.cs.in")
    subprocess.run(["git", "apply", "--directory="+str(folder.relative_to(ROOT))], cwd=ROOT, check=True,
                   input=git("show", "--format=", "6e8894dfc"))
    return folder


with tempfile.TemporaryDirectory(dir=TEMP) as folder:
    work = Path(folder)
    args = sys.argv[1:]
    source = ROOT
    if "--trial" in args:
        args.remove("--trial")
        print("Trial dc85ad616 + 1a3bba930, Logic c296010c3", flush=True)
        source = trial(work)
    tests = source / "Tools/Tests"
    if not (tests / "Logic/run.py").exists():
        sys.exit("Needs hp-b0hnd and the crew recovery branches. Use --trial before integration.")
    sys.path.insert(0, str(tests))
    from Logic import run as logic

    logic.HERE = tests / "OreBreaks"
    logic.TEMP = TEMP
    logic.FLIGHT = logic.TRACKS = []
    os.environ["TMPDIR"] = str(work)
    with ThreadPoolExecutor(2) as pool:
        sdk = pool.submit(logic.sdk_folder, work)
        lib = logic.libraries(work)
    command = logic.compile_checks(work, sdk.result(), lib)
    sys.exit(subprocess.run(command + args, cwd=work).returncode)
