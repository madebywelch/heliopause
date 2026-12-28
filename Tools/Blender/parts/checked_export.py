"""Validate the packed hull in a clean Blender before replacing any game assets."""
from contextlib import contextmanager
from pathlib import Path
import shutil
import subprocess
import tempfile


def verify(ship, folder):
    import bpy

    # The exporters and the pose solver load different modules called table.
    # Run the same command as a standalone check, with no export state in memory.
    command = [bpy.app.binary_path, "-b", "-noaudio", "--factory-startup", "--disable-autoexec",
               "--python-exit-code", "1", "-P", Path(__file__).with_name("seams.py"),
               "--", ship, "--res", Path(folder).resolve()]
    closed = False
    with subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                          text=True, errors="replace") as process:
        for line in process.stdout:
            print(line, end="", flush=True)
            closed |= line.strip() == "CLOSED"
    if process.returncode or not closed:
        raise RuntimeError(f"Ship check failed. {ship} export stopped before publication. See the seam report above.")


@contextmanager
def staged(ship, destination, partial=False):
    """Keep single-level experiments away from game assets and publish complete sets together."""
    destination = destination.resolve()
    if partial:
        if any(part.casefold() == "assets" for part in destination.parts):
            raise ValueError("For --level, choose a scratch --out folder outside Unity Assets")
        destination.mkdir(parents=True, exist_ok=True)
        yield destination
        return
    destination.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=destination, prefix=".hull-") as tmp:
        folder = Path(tmp)
        yield folder
        verify(ship, folder)
        # A failed replacement must not mix levels from two different exports.
        applied = []
        try:
            for candidate in sorted(folder.iterdir()):
                target = destination / candidate.name
                previous = None
                if target.exists():
                    previous = candidate.with_suffix(candidate.suffix + ".old")
                    shutil.copy2(target, previous)
                candidate.replace(target)
                applied.append((target, previous))
        except BaseException:
            for target, previous in reversed(applied):
                if previous is None:
                    target.unlink()
                else:
                    previous.replace(target)
            raise
