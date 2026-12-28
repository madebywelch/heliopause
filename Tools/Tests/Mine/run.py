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
farm = Path.home() / "heliosphere-farm"
project = farm / "caches" / os.environ.get("MINE_CACHE", "minewalk-drive")
out = farm / "out" / os.environ.get("MINE_CACHE", "minewalk-drive")
shutil.rmtree(out, ignore_errors=True)
out.mkdir(parents=True)
with verify.unity_slot():
    verify.mirror(project, files)
    (project / "Temp" / "UnityLockfile").unlink(missing_ok=True)
    env = dict(os.environ, MINE_OUTPUT=str(out), HELIOPAUSE_SHIP=os.environ.get("HELIOPAUSE_SHIP", "Kestrel"), HELIOPAUSE_SITE_SEED="1",
               HELIOPAUSE_SAVE_ROOT=str(out / "saves"))
    log = out / "unity.log"
    code = subprocess.run([os.environ["UNITY_EDITOR"], "-batchmode", "-disable-audio", "-job-worker-count", "4", "-projectPath", str(project),
                           "-logFile", str(log), "-executeMethod", "Heliopause.MineWalk.Begin"], env=env, timeout=1500).returncode
text = log.read_text(errors="replace")
for line in text.splitlines():
    if line.startswith(("MINE ", "PASS ", "FAIL ")) or "error CS" in line or "Exception:" in line:
        print(line)
with tarfile.open(out / "pictures.tar", "w") as tar:
    for path in sorted([*out.glob("*.jpg"), *out.glob("*.csv")]):
        tar.add(path, path.name)
sys.exit(code)
