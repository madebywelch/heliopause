"""Walk a freshly dug mine with real keys, in a kept, silent Editor project. MINE_PARTS limits the parts."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
import verify

files, digest = verify.snapshot(verify.ROOT, verify.revision(verify.ROOT))
del files[verify.INJECT]
files[Path("Assets/Heliopause/Runtime/MineWalk.cs")] = (HERE / "MineWalk.cs").read_bytes()
editor = Path(os.environ["UNITY_EDITOR"])
root = editor.parent if editor.name == "editor" else verify.ROOT / "Build/Mine"
name = os.environ.get("MINE_CACHE", "minewalk-drive")
if not name or name == ".." or Path(name).name != name:
    sys.exit("MINE_CACHE must be a single directory name")
project = root / "caches" / name
out = root / "out" / name
shutil.rmtree(out, ignore_errors=True)
out.mkdir(parents=True)
with verify.unity_slot():
    verify.mirror(project, files)
    (project / "Temp" / "UnityLockfile").unlink(missing_ok=True)
    env = dict(os.environ, MINE_OUTPUT=str(out), HELIOPAUSE_SHIP=os.environ.get("HELIOPAUSE_SHIP", "Kestrel"), HELIOPAUSE_SITE_SEED="1",
               HELIOPAUSE_SAVE_ROOT=str(out / "saves"))
    log = out / "unity.log"
    code = subprocess.run([str(editor), "-batchmode", "-disable-audio", "-job-worker-count", "4", "-projectPath", str(project),
                           "-logFile", str(log), "-executeMethod", "Heliopause.MineWalk.Begin"], env=env, timeout=1500).returncode
text = log.read_text(errors="replace")
for line in text.splitlines():
    if line.startswith(("MINE ", "PASS ", "FAIL ")) or "error CS" in line or "Exception:" in line:
        print(line)
with tarfile.open(out / "pictures.tar", "w") as tar:
    for path in sorted([*out.glob("*.jpg"), *out.glob("*.csv")]):
        tar.add(path, path.name)
sys.exit(code)
