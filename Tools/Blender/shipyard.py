#!/usr/bin/env python3
"""Rebuild flight geometry in a disposable project. See docs/shipyard.md."""
import argparse
from dataclasses import dataclass
import fcntl
import gzip
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import zlib
from time import monotonic
from typing import Optional

ROOT = Path(__file__).resolve().parents[2]
MODELS = Path("Assets/Heliopause/Models/Resources")
QA = Path("Tools/Tests/Shipyard/verify.py")


@dataclass(frozen=True)
class Hull:
    scene: Optional[str]
    exporter: str
    inputs: tuple[str, ...] = ()
    test: Optional[str] = None
    donor: Optional[str] = None


# Each exporter writes MODELS/<name>.bytes relative to its own checkout.
SHIPS = {
    "Kestrel": Hull(
        scene="Tools/Blender/Kestrel/Kestrel.blend",
        exporter="Tools/Blender/Kestrel/Game/export.py",
        inputs=("Tools/Blender/Kestrel/Game/*.py", "Tools/Blender/Kestrel/Source/*.py",
                "Tools/Blender/parts/checked_export.py", "Tools/Blender/parts/seams.py",
                "Tools/Blender/parts/openings.json"),
        test="Tools/Blender/Kestrel/Game/check_boarding.py",
    ),
    "Sounder": Hull(
        scene="Tools/Blender/Kestrel/Kestrel.blend",
        exporter="Tools/Blender/Sounder/export.py",
        inputs=("Tools/Blender/Sounder/*.py", "Tools/Blender/Kestrel/Game/export.py",
                "Tools/Blender/Kestrel/Source/engineering.py",
                "Tools/Blender/Kestrel/Source/drives.py"),
        test="Tools/Tests/Sounder/check_crop.py",
        donor="Kestrel",
    ),
}


def plan(names):
    ids = {name.lower(): name for name in SHIPS}
    requested = set()
    for name in names or SHIPS:
        if name.lower() not in ids:
            raise ValueError(f"Unknown hull {name}. Choose from {', '.join(SHIPS)}")
        requested.add(ids[name.lower()])
    # A donor edit affects every branch, even when a variant prompted the build.
    for _ in SHIPS:
        for name, hull in SHIPS.items():
            if hull.donor and (name in requested or hull.donor in requested):
                requested.update((name, hull.donor))
    ordered = []

    def visit(name, stack):
        if name in ordered:
            return
        if name in stack or name not in SHIPS or not name.isidentifier():
            raise ValueError("Invalid hull dependency " + " -> ".join(stack + [name]))
        if SHIPS[name].donor:
            visit(SHIPS[name].donor, stack + [name])
        ordered.append(name)

    for name in SHIPS:
        if name in requested:
            visit(name, [])
    return ordered


def digest(path):
    return sha256(path.read_bytes()).hexdigest() if path.is_file() else None


def sources(hull, root, mirror=None):
    files = set()
    for pattern in (hull.scene, hull.exporter, hull.test, *hull.inputs):
        if not pattern:
            continue
        paths = [p for p in root.glob(pattern) if p.is_file()]
        if not paths:
            raise ValueError(f"No source matches {pattern}")
        files.update(paths)
    stamp = sha256(repr(hull).encode())
    for path in sorted(files):
        if not path.resolve().is_relative_to(root):
            raise ValueError(f"Input points outside project: {path}")
        rel = path.relative_to(root)
        content = path.read_bytes()
        stamp.update(rel.as_posix().encode() + b"\0" + sha256(content).digest())
        if mirror:
            target = mirror / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
    return stamp.hexdigest()


def geometry(path, overlay):
    """Read KST1 without loading Blender or Unity. Counts match KestrelModel.Read."""
    with gzip.open(path, "rb") as stream:
        def read(n):
            data = stream.read(n)
            if len(data) != n:
                raise ValueError(f"Truncated geometry in {path.name}")
            return data

        def count(limit, minimum=1):
            n, = struct.unpack("<i", read(4))
            if not minimum <= n <= limit:
                raise ValueError(f"Invalid count {n} in {path.name}")
            return n

        def tag():
            return read(count(4096, 0)).decode()

        if overlay:
            if read(4) != b"SND1":
                raise ValueError(f"{path.name} lacks the donor omission table")
            for _ in range(3 * count(4096)):
                tag()
        if read(4) != b"KST1":
            raise ValueError(f"Expected KST1 in {path.name}")
        finishes = set()
        for _ in range(count(1024)):
            name = tag()
            if name in finishes:
                raise ValueError(f"Duplicate finish {name}")
            finishes.add(name)
            read(56)
        draws = count(4096)
        triangles = 0
        for _ in range(draws):
            _, name, _, material = tag(), tag(), tag(), tag()
            if material not in finishes:
                raise ValueError(f"Missing finish {material} on {name}")
            read(12)
            nv, ni = count(1_000_000), count(6_000_000)
            read(24 * nv)
            if ni % 3 or max(memoryview(read(4 * ni)).cast("I")) >= nv:
                raise ValueError(f"Invalid triangles on {name}")
            triangles += ni // 3
        if stream.read(1):
            raise ValueError(f"Trailing geometry in {path.name}")
    return dict(triangles=triangles, draws=draws, bytes=path.stat().st_size)


def run(command, cwd, log):
    start = monotonic()
    with log.open("w") as output:
        result = subprocess.run(command, cwd=cwd, stdout=output, stderr=subprocess.STDOUT, timeout=1200)
    if result.returncode:
        lines = log.read_text(errors="replace").splitlines()
        clue = next((s for s in reversed(lines) if s.startswith("Ship check failed.") or "Error:" in s), "")
        raise RuntimeError(f"{log.stem} exited {result.returncode}. {clue} See {log}")
    return round(monotonic() - start, 3)


def blender_executable(override):
    requested = override or os.getenv("BLENDER") or shutil.which("blender") or "/Applications/Blender.app/Contents/MacOS/Blender"
    executable = shutil.which(requested)
    if not executable:
        raise ValueError(f"Cannot run Blender at {requested}. Set BLENDER or use --blender.")
    return Path(executable).resolve()


def save(path, data):
    with tempfile.NamedTemporaryFile("w", dir=path.parent, delete=False) as f:
        json.dump(data, f, indent=2)
        f.write("\n")
    os.replace(f.name, path)


def stage(name, args, mirror, blender, cache, report):
    start = monotonic()
    hull = SHIPS[name]
    live = ROOT / MODELS / f"{name}.bytes"
    target = mirror / MODELS / live.name
    stages = report["stages"]
    item = stages[name]
    key = dict(source=item["source"], tools=report["tools"],
               donor=stages[hull.donor]["sha256"] if hull.donor else None)
    before = item["before"]
    item["donor"] = key["donor"]
    cached = cache.get(name, {})
    if args.command == "check" or args.fresh:
        reason = "fresh"
    elif not before:
        reason = "new package"
    elif not isinstance(cached, dict) or not cached:
        reason = "first run"
    elif cached.get("sha256") != before:
        reason = "package changed"
    else:
        reason = next((field + " changed" for field in key if key[field] != cached.get(field)), "cached")
    item["reason"] = reason
    print(f"{name} · {reason}", flush=True)
    if reason == "cached":
        shutil.copyfile(live, target)
    else:
        command = [blender, "-b", "-noaudio", "--factory-startup", "--disable-autoexec",
                   "-t", "4", "--python-exit-code", "1"]
        scene = [mirror / hull.scene] if hull.scene else []
        item["export_s"] = run([*command, *scene, "-P", mirror / hull.exporter],
                               mirror, args.out / f"{name}-export.log")
        if not target.is_file() or target.is_symlink():
            raise ValueError(f"{name} exporter did not write {MODELS / live.name}")
        if hull.test:
            item["test_s"] = run([*command, "-P", mirror / hull.test], mirror, args.out / f"{name}-test.log")
    item.update(sha256=digest(target), **geometry(target, bool(hull.donor)))
    item["changed"] = item["sha256"] != before
    delta = ""
    if before and item["changed"]:
        try:
            old = geometry(live, bool(hull.donor))
            item["delta"] = {k: item[k] - v for k, v in old.items()}
            delta = f" ({item['delta']['triangles']:+,} tri, {item['delta']['bytes']:+,} B)"
        except (OSError, ValueError, EOFError, zlib.error):
            delta = " (replaces invalid geometry)"
    item["seconds"] = round(monotonic() - start, 3)
    status = "candidate" if item["changed"] else "identical"
    print(f"  {status}  {item['triangles']:,} tri  draws {item['draws']:,}  "
          f"{item['bytes']:,} B{delta}  {item['seconds']:.2f}s", flush=True)
    cache[name] = dict(sha256=item["sha256"], **key)


def publish(assets, changed):
    # Keep backup and replacement renames on Unity's volume even when --out is external.
    directory = ROOT / MODELS
    directory.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".shipyard-", dir=directory) as temp:
        pending = Path(temp)
        applied = {}
        for name in changed:
            file = name + ".bytes"
            shutil.copyfile(assets / file, pending / file)
            if (directory / file).exists():
                shutil.copy2(directory / file, pending / (file + ".old"))
        try:
            for name in changed:
                file = name + ".bytes"
                destination = directory / file
                os.replace(pending / file, destination)
                applied[destination] = pending / (file + ".old")
        except BaseException:
            for destination, backup in applied.items():
                if backup.exists():
                    os.replace(backup, destination)
                else:
                    destination.unlink()
            raise


def unity(args, assets, report):
    output = args.out / "unity"
    print(f"Unity · checking both flight hulls in isolation at {output}", flush=True)
    command = [sys.executable, ROOT / QA, "--project", ROOT, "--output", output]
    if assets:
        command += ["--assets", assets]
    run(command, ROOT, args.out / "unity-check.log")
    qa = json.loads((output / "shipyard-qa.json").read_text())
    if qa.get("state") != "passed" or any(qa.get("models", {}).get(k) != v["sha256"] for k, v in report["stages"].items()):
        raise ValueError("Unity did not verify the selected geometry")
    report["unity"] = qa
    print(f"  {len(qa['images'])} views  {qa['seconds']:.2f}s", flush=True)


def execute(args, report):
    if args.command == "verify":
        unity(args, None, report)
        return
    names = plan(args.ships)
    blender = blender_executable(args.blender)
    report["tools"] = dict(driver=digest(Path(__file__)), blender=str(blender),
                           modified=blender.stat().st_mtime_ns, size=blender.stat().st_size)
    manifest = args.out / "cache.json"
    try:
        cache = json.loads(manifest.read_text())
        if not isinstance(cache, dict):
            cache = {}
    except (FileNotFoundError, ValueError):
        cache = {}
    with tempfile.TemporaryDirectory(prefix="ships-", dir=args.out) as temp:
        mirror = Path(temp)
        assets = mirror / MODELS
        assets.mkdir(parents=True)
        # Freeze the whole family before starting Blender. A later stage must
        # not silently overwrite an edit made while a long check was running.
        for name in names:
            report["stages"][name] = dict(before=digest(ROOT / MODELS / f"{name}.bytes"),
                                          source=sources(SHIPS[name], ROOT, mirror))
        for name in names:
            stage(name, args, mirror, blender, cache, report)
        if args.unity:
            unity(args, assets, report)
        changed = []
        for name, item in report["stages"].items():
            path = MODELS / f"{name}.bytes"
            if (digest(ROOT / path) != item["before"] or digest(mirror / path) != item["sha256"]
                    or sources(SHIPS[name], ROOT) != item["source"]):
                raise ValueError(f"{name} changed during validation. Rerun the command.")
            if item["changed"]:
                changed.append(name)
        if changed and args.command == "check":
            raise ValueError(f"Stale packages: {', '.join(changed)}. Use build to update them.")
        if changed:
            publish(assets, changed)
            report["published"] = changed
            print("Published " + ", ".join(changed))
        save(manifest, cache)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="""list     Show available hulls and their donors.
check    Rebuild and compare without modifying packages.
build    Validate in scratch, then publish only changed packages.
verify   Render and test the installed Kestrel and Sounder in muted Unity.""")
    parser.add_argument("command", choices=("list", "check", "build", "verify"))
    parser.add_argument("ships", nargs="*", help="Default all. Donors and affected variants are included.")
    parser.add_argument("--out", type=Path, default=ROOT / "Logs/Shipyard", help="Logs, report.json and cache (Logs/Shipyard)")
    parser.add_argument("--blender", help="Blender executable (defaults to BLENDER or system install)")
    parser.add_argument("--fresh", action="store_true", help="Force a cold build")
    parser.add_argument("--unity", action="store_true", help="Run muted Unity on candidates before publication")
    args = parser.parse_intermixed_args(argv)
    if args.fresh and args.command != "build":
        parser.error("--fresh applies to build only")
    if args.command in ("list", "verify") and (args.ships or args.unity or args.blender):
        parser.error("Select hulls, --unity or --blender only with build or check")
    if args.command == "list":
        for name in plan([]):
            print(f"{name:16s} donor {SHIPS[name].donor or 'none':12s} {SHIPS[name].exporter}")
        return 0
    args.out = args.out.resolve()
    if args.out.is_relative_to(ROOT / "Assets"):
        parser.error("Keep logs and scratch work outside Unity Assets")
    args.out.mkdir(parents=True, exist_ok=True)
    start = monotonic()
    report = dict(command=args.command, stages={}, published=[], state="failed")
    # Serialize concurrent builds, including those using separate log folders.
    with Path(__file__).open() as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            parser.error("Another shipyard command is running in this checkout")
        try:
            execute(args, report)
            report["state"] = "passed"
        except (ValueError, RuntimeError, OSError, EOFError, zlib.error, subprocess.SubprocessError) as error:
            report["error"] = str(error)
            print(f"FAIL {error}", file=sys.stderr)
        finally:
            report["seconds"] = round(monotonic() - start, 3)
            save(args.out / "report.json", report)
            print(f"{report['state'].upper()}  {report['seconds']:.2f}s  {args.out / 'report.json'}")
    return 0 if report["state"] == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
