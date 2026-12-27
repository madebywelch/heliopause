#!/usr/bin/env python3
"""Render and check registered flight hulls in an isolated, reusable Unity project."""
import argparse
from contextlib import contextmanager
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import signal
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
sys.dont_write_bytecode = True
from Tools.Tests import verify as flight
from Tools.Blender.shipyard import SHIPS as HULLS

CHECK = Path("Tools/Tests/Sounder/SounderChecks.cs")
INJECT = {path: Path("Assets/Heliopause/Runtime") / path.name for path in
          (CHECK, CHECK.with_name("FleetChecks.cs"), CHECK.with_name("ShipRecord.cs"), CHECK.with_name("EngineChecks.cs"),
           Path("Tools/Tests/Shipyard/PressureChecks.cs"),
           Path("Tools/Tests/Shipyard/WaterlineChecks.cs"), Path("Tools/Tests/Shipyard/Waterline.shader"))}
MODELS = Path("Assets/Heliopause/Models/Resources")
SHIPS = tuple(HULLS)
VIEWS = ("side", "front", "stern", "nose", "helm", "ramp", "flight", "shutter", "under",
         "quarter", "pressure", "open", "engineering", "manifold")
HOLD_VIEWS = ("bay", "cargo-seal", "cargo-forward", "cargo-passage")
COMPLETE = "PASS ship geometry, controls, lamps, switch, visitor and deck clearance"


@contextmanager
def exclusive(directory):
    directory.mkdir(parents=True, exist_ok=True)
    fd = os.open(directory, os.O_RDONLY)
    try:
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError as error:
            raise RuntimeError(f"Another ship check owns {directory}") from error
        yield
    finally:
        os.close(fd)


def snapshot(source, assets):
    before = flight.inventory(source)
    for path in INJECT:
        before[path] = flight.stamp(source / path)
    paths = {name: source / name for name in before}
    if assets:
        override = {MODELS / f"{s}.bytes": assets / f"{s}.bytes" for s in SHIPS}
        supplied = {key: path for key, path in override.items() if path.is_file()}
        if not supplied:
            raise ValueError(f"No {' or '.join(s+'.bytes' for s in SHIPS)} in {assets}")
        for key, path in supplied.items():
            if path.is_symlink():
                raise ValueError(f"Linked candidate {path}")
            paths[key] = path
            before[key] = flight.stamp(path)
    files = {name: path.read_bytes() for name, path in paths.items()}
    if any(flight.stamp(path) != before[name] for name, path in paths.items()):
        raise RuntimeError("Unity inputs changed during capture. Run the check again.")
    for path, target in INJECT.items():
        if target in files:
            raise ValueError(f"Duplicate hull check at {target}")
        files[target] = files.pop(path)
    files[flight.AUDIO], count = re.subn(rb"(?m)^  m_Volume: .*?$", b"  m_Volume: 0", files[flight.AUDIO])
    if count != 1:
        raise ValueError("Cannot guarantee silent audio in the test copy")
    models = {s: paths[MODELS / f"{s}.bytes"] for s in SHIPS}
    return files, models


def sync(project, files):
    marker = project / ".shipyard-cache"
    if not project.exists():
        project.mkdir()
        marker.touch()
    if project.is_symlink() or not marker.is_file() or any(p.is_symlink() for p in project.iterdir()):
        raise ValueError(f"Refusing to change unowned directory {project}")
    lock = project / "Temp/UnityLockfile"
    if lock.is_symlink() or lock.parent.is_symlink():
        raise ValueError(f"Invalid Unity lock at {lock}")
    for target in INJECT.values():
        meta = target.with_name(target.name + ".meta")
        if (project / meta).is_file() and not (project / meta).is_symlink():
            files[meta] = (project / meta).read_bytes()
    if not lock.exists():
        return flight.mirror(project, files)
    with lock.open("r+b") as handle:
        try:
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError as error:
            raise RuntimeError(f"Unity is using {project}") from error
        flight.mirror(project, files)


def evidence(staged, code):
    log = staged / "unity.log"
    lines = log.read_text(errors="replace").splitlines() if log.exists() else []
    checks = [line for line in lines if line.startswith("PASS ")]
    failure = next((line for line in lines if re.search(
        r"^FAIL |error CS\d+:|^Shader error|^Unhandled exception during build:|"
        r"^InvalidOperationException:|^InvalidDataException:", line)), "")
    if "domain sockets" in failure and "invalid length" in failure:
        failure += " Use a shorter TMPDIR for Unity."
    if code or failure or COMPLETE not in checks:
        raise RuntimeError(failure or f"Unity exit {code}, missing successful completion")
    for ship in SHIPS:
        if f"PASS {ship} pressure boundaries" not in checks:
            raise RuntimeError(f"Missing pressure boundary checks for {ship}")
        if not any(line.startswith(f"PASS {ship} main engines") for line in checks):
            raise RuntimeError(f"Missing engine seat check for {ship}")
    images = [f"{ship}-{view}.png" for ship in SHIPS for view in VIEWS]
    images += [f"Sounder-{view}.png" for view in HOLD_VIEWS]
    digests = {}
    for name in images:
        image = staged / name
        data = image.read_bytes() if image.is_file() else b""
        if not data.startswith(b"\x89PNG\r\n\x1a\n") or not data.endswith(b"IEND\xae\x42\x60\x82"):
            raise RuntimeError(f"Missing or invalid capture {name}")
        digests[name] = hashlib.sha256(data).digest()
    for ship in SHIPS:
        pairs = [("ramp", "shutter"), ("pressure", "open"), ("front", "flight")]
        if ship == "Sounder":
            pairs.append(("cargo-forward", "cargo-passage"))
        for a, b in pairs:
            if digests[f"{ship}-{a}.png"] == digests[f"{ship}-{b}.png"]:
                raise RuntimeError(f"{ship} {a} and {b} views are identical")
    return checks, images


def compare_records(staged, expected, output):
    """Keep every number the game holds about a ship, unless its change is accepted."""
    changed = []
    for ship in SHIPS:
        name = f"{ship}.txt"
        made = staged / name
        if not made.is_file():
            raise RuntimeError(f"Missing record of {ship}")
        now = made.read_text().splitlines()
        kept = expected / name
        before = kept.read_text().splitlines() if kept.is_file() else []
        made.replace(output / name)
        if now != before:
            pair = next(((a, b) for a, b in zip(before, now) if a != b),
                        (f"{len(before)} lines", f"{len(now)} lines"))
            changed.append(f"{ship} was '{pair[0]}' and is now '{pair[1]}'")
    if changed:
        raise RuntimeError(f"{'. '.join(changed)}. If that is intended, copy the records "
                           f"from {output} to {expected}.")


def run(source, output, cache, assets, timeout):
    project = cache / "shipyard"
    if output == cache or output.is_relative_to(project) or source.is_relative_to(project):
        raise ValueError("Use separate output, cache and project folders")
    for folder in flight.INPUTS:
        if any(p.is_relative_to(source / folder) for p in (output, cache)):
            raise ValueError(f"Keep the cache and output outside {folder}")
    start = time.monotonic()
    with exclusive(cache), exclusive(output), tempfile.TemporaryDirectory(dir=output) as tmp:
        staged = Path(tmp)
        result = dict(state="failed", warm=(project / "Library").is_dir())
        try:
            files, models = snapshot(source, assets)
            version = re.search(rb"(?m)^m_EditorVersion: (\S+)", files[flight.VERSION])
            if not version:
                raise ValueError("Missing Unity editor version in ProjectVersion.txt")
            version = version.group(1).decode()
            binary = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
            result["models"] = {s: hashlib.sha256(files[MODELS / f"{s}.bytes"]).hexdigest() for s in SHIPS}
            sync(project, files)
            del files
            env = dict(os.environ, HELIOPAUSE_SHIP="Kestrel", HELIOPAUSE_CAPTURES=tmp,
                       HELIOPAUSE_SAVE_ROOT=str(staged / "profile"))
            command = [binary, "-batchmode", "-disable-audio", "-job-worker-count", "2", "-quit",
                       "-projectPath", str(project), "-logFile", str(staged / "unity.log"),
                       "-executeMethod", "Heliopause.SounderChecks.Run"]
            print(f"Checking {', '.join(SHIPS)} in {project}", flush=True)
            code = flight.unity(command, env, timeout)
            checks, images = evidence(staged, code)
            compare_records(staged, source / CHECK.parent, output)
            for ship, path in models.items():
                if hashlib.sha256(path.read_bytes()).hexdigest() != result["models"][ship]:
                    raise RuntimeError(f"{ship} changed during the run. Recheck before publishing.")
            for name in images:
                (staged / name).replace(output / name)
            result.update(state="passed", checks=checks, images=images)
        except Exception as error:
            result["error"] = str(error)
            raise
        finally:
            log = staged / "unity.log"
            if not log.exists():
                log.write_text(result.get("error", "Interrupted") + "\n")
            log.replace(output / log.name)
            result["seconds"] = round(time.monotonic() - start, 2)
            manifest = staged / "shipyard-qa.json"
            manifest.write_text(json.dumps(result, indent=2) + "\n")
            manifest.replace(output / manifest.name)
        print(f"PASS {len(images)} matching views in {result['seconds']}s at {output}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=ROOT)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--assets", type=Path, help="Candidate Kestrel.bytes and/or Sounder.bytes")
    parser.add_argument("--cache", type=Path, default=os.environ.get("HELIOPAUSE_SHIPYARD_CACHE"))
    args = parser.parse_args()
    cache = args.cache or args.project / "Build/ShipyardCache"
    timeout = int(os.environ.get("UNITY_TIMEOUT", "600"))
    if timeout <= 0:
        raise ValueError("UNITY_TIMEOUT must be positive")
    for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
        signal.signal(sig, lambda *_: flight.STOP.set())
    run(args.project.resolve(), args.output.resolve(), cache.resolve(),
        args.assets.resolve() if args.assets else None, timeout)


if __name__ == "__main__":
    try:
        main()
    except (OSError, RuntimeError, ValueError, KeyError) as error:
        sys.exit(f"Ship check failed. {error}")
