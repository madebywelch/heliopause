#!/usr/bin/env python3
"""Run independent Unity checks against saved files. Never drive the open editor."""
import argparse
import contextlib
from contextlib import contextmanager
import fcntl
import hashlib
import json
import os
from pathlib import Path
import plistlib
import re
import signal
import subprocess
import sys
import threading
import time

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "Build/FlightChecks"
INPUTS = ("Assets", "Packages", "ProjectSettings")
HARNESS = Path("Tools/Tests/RunChecks.cs")
BUILDER = Path("Tools/Tests/PlaytestBuilder.cs")
INJECT = Path("Assets/Heliopause/Editor/RunChecks.cs")
DRAY = Path("Tools/Tests/Dray/DrayChecks.cs")
DRAY_INJECT = Path("Assets/Heliopause/Runtime/DrayChecks.cs")
# These checks read game internals and compile in the runtime assembly.
BESIDE = {Path("Tools/Tests")/folder/name: Path("Assets/Heliopause/Runtime")/name
          for folder, name in (("Ores", "OreSurvey.cs"), ("Ores", "ReefChecks.cs"), ("Moon", "MoonChecks.cs"),
                               ("Home", "FirstRoom.cs"), ("Ores", "LandingReach.cs"), ("Relief", "LandingBake.cs"))}
AUDIO = Path("ProjectSettings/AudioManager.asset")
SETTINGS = Path("ProjectSettings/ProjectSettings.asset")
VERSION = Path("ProjectSettings/ProjectVersion.txt")
SEARCH = Path("UserSettings/Search.settings")
LANES = ("quick", "swift")
MANUAL = ("kestrel", "dray")
STOP = threading.Event()


def player_terrain(runtime, expression):
    """Select recorded ground before startup in a disposable player build."""
    relief = runtime / "ReliefMap.cs"
    source = relief.read_text()
    getter = "internal static int NewFlight => DefaultTerrain;"
    if source.count(getter) != 1:
        raise RuntimeError("Cannot select recorded Vesper terrain in the temporary player")
    relief.write_text(source.replace(getter, f"internal static int NewFlight => {expression};"))


def inventory(root):
    files = {}
    for folder in INPUTS:
        base = root / folder
        if base.is_symlink():
            raise ValueError(f"Unexpected link {base}")
        for item in base.rglob("*"):
            if item.is_symlink():
                raise ValueError(f"Unexpected link {item}")
            if item.is_file() and item.name != ".DS_Store":
                files[item.relative_to(root)] = stamp(item)
    return files


def stamp(path):
    stat = path.stat()
    return stat.st_ino, stat.st_size, stat.st_mtime_ns, stat.st_ctime_ns


def revision(root, player=False):
    scripts = (BUILDER,) if player else (HARNESS, DRAY, *BESIDE)
    return {**inventory(root), **{script: stamp(root / script) for script in scripts}}


def snapshot(root, before):
    # Hold one generation in memory while the lanes sync. An edit during capture
    # invalidates it, even if the editor saved a file of the same length.
    digest = hashlib.sha256()
    files = {}
    for path in sorted(before):
        data = (root / path).read_bytes()
        digest.update(bytes(path) + b"\0" + hashlib.sha256(data).digest())
        files[path] = data
    player = BUILDER in before
    if before != revision(root, player):
        raise RuntimeError("Source changed during capture")
    if INJECT in files:
        raise ValueError(f"Remove the duplicate harness at {INJECT}")
    if SETTINGS not in files or VERSION not in files:
        raise ValueError("Missing Unity project settings")
    if player:
        builder = INJECT.with_name(BUILDER.name)
        if builder in files:
            raise ValueError(f"Duplicate builder at {builder}")
        files[builder] = files.pop(BUILDER)
        return files, digest.hexdigest()
    files[INJECT] = files.pop(HARNESS)
    files[DRAY_INJECT] = files.pop(DRAY)
    for script, target in BESIDE.items():
        files[target] = files.pop(script)
    files[AUDIO], count = re.subn(rb"(?m)^  m_Volume: .*?$", b"  m_Volume: 0", files[AUDIO])
    if count != 1:
        raise ValueError("Cannot guarantee silent audio")
    return files, digest.hexdigest()


def sync(project, files):
    if project.parent != CACHE or project.name not in (*LANES, *MANUAL, "player") or project.resolve() != project:
        raise ValueError(f"Unsafe project path {project}")
    marker = project / ".flight-cache"
    if not project.exists():
        project.mkdir(parents=True)
        marker.touch()
    if not marker.is_file() or marker.is_symlink() or project == ROOT:
        raise ValueError(f"Refusing to change unowned directory {project}")
    lock = project / "Temp/UnityLockfile"
    if lock.parent.is_symlink() or lock.is_symlink():
        raise ValueError(f"Unsafe Unity lock path {lock}")
    if not lock.exists():
        return mirror(project, files)
    # Unity leaves an unlocked file after a compile error. Protect it through
    # synchronization, then let Unity reacquire it at launch.
    with lock.open("r+b") as handle:
        try:
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError as exc:
            raise RuntimeError(f"Another Unity process owns {project}") from exc
        mirror(project, files)


def mirror(project, files):
    # All lanes share one snapshot. Compile only the harness this lane runs.
    if project.name != "player":
        files = files.copy()
        del files[INJECT if project.name == "dray" else DRAY_INJECT]
    harness = DRAY_INJECT if project.name == "dray" else INJECT
    if project.name == "player":
        harness = INJECT.with_name(BUILDER.name)
    metas = {path.with_suffix(".cs.meta") for path in (harness, *BESIDE.values())}
    for name in inventory(project).keys() - files.keys() - metas:
        (project / name).unlink()
    for name, data in files.items():
        if name == SETTINGS and project.name != "player":
            # Escape saves preferences. Give each replay its own product identity.
            data, count = re.subn(rb"(?m)^  productName: .*?$", b"  productName: Heliopause-check-" + project.name.encode(), data)
            if count != 1:
                raise ValueError("Cannot isolate player preferences")
        target = project / name
        if target.is_file() and target.read_bytes() == data:
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        target.unlink(missing_ok=True)
        target.write_bytes(data)
    # Unity cannot create its search index once a check is in play mode, and then throws at startup.
    search = project / SEARCH
    search.parent.mkdir(exist_ok=True)
    search.write_text("indexOnEditorStartup = false\n")


SLOTS = 14


@contextmanager
def unity_slot():
    """Reserve a Unity run and yield a lock fd for exec on macOS.

    A run owns the machine unless HELIOPAUSE_SHARED=1. Up to SLOTS shared runs
    can overlap, for captures and checks that do not measure time. They never
    overlap an exclusive run, including one from an older checkout.
    """
    if sys.platform != "darwin":
        yield
        return
    cache = Path.home() / "Library/Caches/com.madebywelch.heliopause"
    cache.mkdir(parents=True, exist_ok=True)
    shared = os.environ.get("HELIOPAUSE_SHARED") == "1"
    busy = "Another Heliopause check or build is running. Retry after it finishes."
    with (cache / "verification.lock").open("a") as gate, contextlib.ExitStack() as held:
        lock = gate
        try:
            fcntl.flock(gate, (fcntl.LOCK_SH if shared else fcntl.LOCK_EX) | fcntl.LOCK_NB)
        except BlockingIOError as exc:
            raise RuntimeError(busy) from exc
        if shared:
            # The editor inherits both locks when it replaces a shell wrapper.
            os.set_inheritable(gate.fileno(), True)
            for index in range(SLOTS):
                lock = held.enter_context((cache / f"shared-{index}.lock").open("a"))
                try:
                    fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
                    break
                except BlockingIOError:
                    continue
            else:
                raise RuntimeError(f"All {SLOTS} shared slots are taken. " + busy)
        try:
            processes = subprocess.check_output(["/bin/ps", "-axww", "-o", "comm="],
                                                text=True, errors="replace", timeout=5)
        except (OSError, subprocess.SubprocessError) as exc:
            raise RuntimeError(f"Cannot check running Heliopause apps. Retry when ps is available. {exc}") from exc
        if not processes.strip():
            raise RuntimeError("Cannot check running Heliopause apps. ps returned no processes.")
        for process in processes.splitlines():
            name = Path(process.strip()).name
            if name in ("Heliopause", "Heliopause Viewer"):
                raise RuntimeError(f"{name} is open. Finish playing and close it before retrying verification.")
        yield lock.fileno()


def unity(command, env, timeout):
    with unity_slot():
        return run_editor(command, env, timeout)


def run_editor(command, env, timeout, *, failure_report=None):
    if STOP.is_set():
        raise RuntimeError("Cancelled")
    child = subprocess.Popen(command, env=env, start_new_session=True)
    deadline = time.monotonic() + timeout
    failed_at = None
    try:
        while child.poll() is None:
            if STOP.wait(.2):
                raise RuntimeError("Cancelled")
            now = time.monotonic()
            # The editor can hang inside Exit after recording a fatal error.
            if failure_report is not None and failed_at is None and failure_report.exists():
                failed_at = now
            if failed_at is not None and (now - failed_at >= 60 or now >= deadline):
                reason = failure_report.read_text(errors="replace").partition("\n")[0]
                raise RuntimeError(f"Unity did not exit {now - failed_at:.0f}s after failure in {failure_report}. {reason}")
            if now >= deadline:
                raise RuntimeError(f"Unity timed out after {timeout}s")
        return child.returncode
    finally:
        if child.poll() is None:
            child.terminate()
            try:
                child.wait(5)
            except subprocess.TimeoutExpired:
                child.kill()
                child.wait()


def evidence(log):
    lines = log.read_text(errors="replace").splitlines() if log.exists() else []
    checks = [line[5:] for line in lines if line.startswith("PASS ") and line != "PASS completed"]
    failure = next((line for line in lines if re.search(r"^FAIL |error CS\d+:|^Shader error", line)), "")
    return len(checks), "PASS completed" in lines, failure, checks[-1] if checks else ""


def save(lane, result):
    path = CACHE / (lane + ".json")
    temp = path.with_suffix(".tmp")
    temp.write_text(json.dumps(result, indent=2) + "\n")
    temp.replace(path)


def check_player(app, private_product):
    # The regular build stays pinned to Heliopause. Never choose a path from the plist.
    name = "Heliopause" if private_product is None else private_product
    binary = app / "Contents/MacOS" / name
    if binary.name != name or binary.resolve() != binary or not binary.is_file() or not os.access(binary, os.X_OK):
        raise RuntimeError(f"Invalid player executable at {binary}")
    if private_product is not None:
        info = app / "Contents/Info.plist"
        if info.is_symlink() or not info.is_file():
            raise RuntimeError(f"Invalid player metadata at {info}")
        raw = info.read_bytes()
        try:
            metadata = plistlib.loads(raw)
        except Exception as exc:
            # Invalid XML encodings and dates can also raise LookupError or AttributeError.
            raise RuntimeError(f"Invalid player metadata at {info}: {exc}") from exc
        if not isinstance(metadata, dict) or metadata.get("CFBundleExecutable") != name:
            raise RuntimeError(f"Invalid player at {app}, expected CFBundleExecutable {name}")
    if subprocess.run(["codesign", "--verify", "--deep", "--strict", app]).returncode:
        raise RuntimeError(f"Invalid player signature at {app}")


def run(lane, files, digest, before, timeout, private_product=None):
    project = CACHE / lane
    log = CACHE / f"{lane}-{time.time_ns()}.log"
    start = time.monotonic()
    result = dict(lane=lane, source=digest, started=time.time(), log=str(log),
                  state="running", warm=(project / "Library").is_dir(), pid=os.getpid())
    with (CACHE / (lane + ".lock")).open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            print(f"{lane} already busy. See verify.py status.", flush=True)
            return False
        save(lane, result)
        print(f"{lane}  {digest[:12]}  log at {log}", flush=True)
        try:
            if private_product is not None:
                products = re.findall(rb"(?m)^  productName: ([^\r\n]*)\r?$", files[SETTINGS])
                if (lane != "player" or not re.fullmatch(r"\w[\w .-]*", private_product)
                        or private_product.casefold() == "heliopause" or products != [private_product.encode()]):
                    raise ValueError("--private-product must match the isolated project's productName")
                result["privateProduct"] = private_product
            logs = sorted(CACHE.glob(f"{lane}-[0-9]*.log"))
            for old in logs[:-11]:
                if re.fullmatch(rf"{lane}-[0-9]+[.]log", old.name):
                    old.unlink()
            sync(project, files)
            version = files[VERSION].decode().splitlines()[0].split()[1]
            binary = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
            method = {
                "quick": "RunChecks.Smoke",
                "swift": "RunChecks.Start",
                "kestrel": "RunChecks.Start",
                "ecology": "RunChecks.Start",
                "dray": "DrayChecks.Start",
                "player": "PlaytestBuilder.Build",
            }[lane]
            cmd = [binary, "-batchmode", "-job-worker-count", "4", "-projectPath", str(project),
                   "-logFile", str(log), "-executeMethod", "Heliopause." + method]
            if lane != "dray":
                cmd.extend(["-nographics", "-disable-audio"])
            if lane in ("quick", "player"):
                cmd.append("-quit")
            result["syncSeconds"] = round(time.monotonic() - start, 2)
            env = dict(os.environ, HELIOPAUSE_SHIP={"dray": "Dray", "kestrel": "Kestrel"}.get(lane, "Swift"))
            env.pop("HELIOPAUSE_SITE_SEED", None)
            if lane == "player":
                folder = ROOT / "Build/Playtests" / f"{digest[:12]}-{time.time_ns()}"
                folder.mkdir(parents=True)
                app = folder / "Heliopause.app"
                env["PLAYTEST_APP"] = str(app)
                env.pop("HELIOPAUSE_SHIP", None)
            code = unity(cmd, env, timeout)
            checks, done, failure, last = evidence(log)
            result.update(exit=code, checks=checks, last=last)
            if code or not done or failure or not checks:
                raise RuntimeError(failure or f"Unity exit {code}, completion marker {done}. Inspect {log}")
            if lane == "player":
                check_player(app, private_product)
                result["app"] = str(app)
            result["state"] = "passed" if revision(ROOT, lane == "player") == before else "superseded"
        except (OSError, RuntimeError, ValueError) as exc:
            result.update(state="failed", error=str(exc))
        result["seconds"] = round(time.monotonic() - start, 2)
        save(lane, result)
        print(summary(result), flush=True)
        return result["state"] == "passed"


def summary(result):
    count = result.get("checks", 0)
    detail = result.get("error", result.get("app", ""))
    state = result["state"]
    if state == "running":
        count, _, failure, last = evidence(Path(result["log"]))
        detail = failure or last or "Preparing project"
        try:
            os.kill(result["pid"], 0)
        except ProcessLookupError:
            state = "interrupted"
    elapsed = result.get("seconds", time.time() - result["started"])
    return f"{result['lane']}  {result['source'][:12]}  {state}  {count} checks  {elapsed:.1f}s  {detail}".strip()


def watch(lanes, timeout):
    previous = submitted = None
    while not STOP.wait(.5):
        try:
            current = revision(ROOT)
            stable = previous == current
            previous = current
            if not stable or submitted == current:
                continue
            files, digest = snapshot(ROOT, current)
        except (FileNotFoundError, RuntimeError):
            previous = None
            continue
        # A failed or superseded lane ends this pass. Restart from the newest stable edit.
        submitted = current
        for lane in lanes:
            if STOP.is_set() or not run(lane, files, digest, current, timeout):
                break
        del files
    return 130


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("suite", choices=(*LANES, *MANUAL, "all", "player", "status"), nargs="?", default="quick")
    parser.add_argument("--watch", action="store_true", help="Recheck the latest saved revision after edits")
    parser.add_argument("--private-product", metavar="NAME", help="Expect the exact productName of a private player fixture")
    args = parser.parse_args()
    if args.private_product is not None and args.suite != "player":
        parser.error("--private-product requires player")
    if args.suite == "player" and args.watch:
        parser.error("Each player build creates a new app. Run player once per desired build.")
    if args.suite == "status":
        _, current = snapshot(ROOT, revision(ROOT))
        for lane in (*LANES, *MANUAL, "player"):
            path = CACHE / (lane + ".json")
            if path.exists():
                if lane == "player":
                    _, current = snapshot(ROOT, revision(ROOT, True))
                result = json.loads(path.read_text())
                if result["source"] != current and result["state"] == "passed":
                    result["state"] = "superseded"
                print(summary(result))
        return 0
    timeout = int(os.environ.get("UNITY_TIMEOUT", "1200" if args.suite == "player" else "600"))
    if timeout <= 0 or CACHE.resolve() != CACHE:
        raise ValueError("Expected a positive UNITY_TIMEOUT and a local Build/FlightChecks directory")
    CACHE.mkdir(parents=True, exist_ok=True)
    for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
        signal.signal(sig, lambda *_: STOP.set())
    lanes = LANES if args.suite == "all" else [args.suite]
    if args.watch:
        return watch(lanes, timeout)
    before = revision(ROOT, args.suite == "player")
    files, digest = snapshot(ROOT, before)
    passed = all(not STOP.is_set() and run(lane, files, digest, before, timeout, args.private_product) for lane in lanes)
    if before != revision(ROOT, args.suite == "player"):
        print("Inputs changed. Run again on the current source.")
        return 1
    return 0 if passed else 1


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, RuntimeError, ValueError, KeyError) as error:
        sys.exit(f"Verification failed. {error}")
