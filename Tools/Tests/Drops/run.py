"""Run the dropped stack histories against this checkout, without Unity."""
from pathlib import Path
import os
import subprocess
import sys
import tempfile

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parent))
from Logic import run

run.HERE = here
run.FLIGHT = run.TRACKS = []
run.TEMP.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory(dir=run.TEMP) as folder:
    work = Path(folder)
    os.environ["TMPDIR"] = folder
    command = run.compile_checks(work, run.sdk_folder(work), run.libraries(work))
    with subprocess.Popen([*command, "journal"], cwd=work, stdout=subprocess.PIPE, text=True) as host:
        try:
            if host.stdout.readline().strip() != "ready":
                sys.exit("Managed host failed before the durable drop")
        finally:
            host.kill()
    sys.exit(subprocess.run(command, cwd=work).returncode)
