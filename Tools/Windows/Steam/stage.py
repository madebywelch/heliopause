"""Stage the output of Tools/Windows/build.sh in a new SteamPipe directory."""

import argparse
import re
import shutil
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT_FILES = """
Build.txt Heliopause.exe UnityCrashHandler64.exe UnityPlayer.dll
concrt140.dll dstorage.dll dstoragecore.dll msvcp140.dll msvcp140_1.dll
msvcp140_2.dll msvcp140_atomic_wait.dll msvcp140_codecvt_ids.dll
vcruntime140.dll vcruntime140_1.dll vcruntime140_threads.dll
""".split()
TREES = ("D3D12", "Heliopause_Data", "MonoBleedingEdge")
REQUIRED = (
    "D3D12/D3D12Core.dll",
    "Heliopause_Data/globalgamemanagers",
    "Heliopause_Data/Managed/Assembly-CSharp.dll",
    "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
)


def ignore(directory, names):
    excluded = []
    for name in names:
        path = Path(directory) / name
        lower = name.lower()
        if (lower.startswith(".") or lower.endswith((".pdb", ".mdb", ".dbg", ".sym", ".dsym", ".exe"))
                or any(word in lower for word in ("donotship", "backupthisfolder", "launcher", "updater"))):
            excluded.append(name)
        elif path.is_symlink():
            raise ValueError(f"Unexpected link in player: {path}")
    return excluded


def stage(player, destination):
    player = player.resolve(strict=True)
    destination = destination.absolute()
    if destination.exists() or destination.is_symlink() or player in destination.resolve().parents:
        raise ValueError("Choose a new destination outside the player")
    for name in ROOT_FILES + list(TREES):
        if (player / name).is_symlink():
            raise ValueError(f"Unexpected link in player: {name}")
    stamp = player / "Steam.txt"
    if stamp.is_symlink() or not stamp.is_file() or stamp.read_bytes() != (player / "Build.txt").read_bytes():
        raise ValueError("Build the Steam player with WINDOWS_STEAM=1 before staging")

    destination.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=destination.parent) as temp:
        package = Path(temp) / "steam"
        content = package / "content"
        content.mkdir(parents=True)
        for name in ROOT_FILES:
            shutil.copyfile(player / name, content / name)
        build = (content / "Build.txt").read_text().strip()
        if not re.fullmatch(r"Heliopause [0-9]{4}", build):
            raise ValueError("Expected Heliopause and a four-digit number in Build.txt")
        for name in TREES:
            shutil.copytree(player / name, content / name, ignore=ignore)
        for name in REQUIRED:
            if not (content / name).is_file():
                raise ValueError(f"Incomplete player, missing {name}")
        for name in ("app.vdf", "windows.vdf"):
            shutil.copyfile(Path(__file__).with_name(name), package / name)

        files = sorted(p for p in content.rglob("*") if p.is_file())
        total = 0
        for path in files:
            size = path.stat().st_size
            total += size
            print(f"{size:12}  {path.relative_to(content)}")
        package.rename(destination)
        print(f"{build}, {len(files)} files, {total} bytes in {destination / 'content'}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    try:
        stage(args.player, args.destination)
    except (OSError, ValueError) as error:
        parser.error(str(error))
