#!/usr/bin/env python3
"""Run the ecology simulation against a saved project snapshot, outside the open editor."""
import argparse
import os
from pathlib import Path
import signal
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
sys.dont_write_bytecode = True
from Tools.Tests import verify as flight


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache", type=Path, default=ROOT / "Build/EcologyChecks")
    args = parser.parse_args()
    timeout = int(os.environ.get("UNITY_TIMEOUT", "600"))
    cache = args.cache.absolute()
    if timeout <= 0 or cache.resolve() != cache or any(cache.is_relative_to(ROOT / d) for d in flight.INPUTS):
        parser.error("Use a positive UNITY_TIMEOUT and a local cache outside Unity inputs")
    cache.mkdir(parents=True, exist_ok=True)
    for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
        signal.signal(sig, lambda *_: flight.STOP.set())

    # The same snapshot, muted mirror, exclusive lock and stale-input
    # detection as flight checks. Install the fixture only in this lane.
    flight.CACHE = cache
    flight.LANES = ("ecology",)
    flight.HARNESS = Path("Tools/Tests/Ecology/EcologyChecks.cs")
    flight.INJECT = Path("Assets/Heliopause/Runtime/EcologyChecks.cs")
    # Every other *Checks.cs here belongs to the same class and compiles beside it.
    parts = [flight.HARNESS.parent / p.name for p in sorted((ROOT / flight.HARNESS.parent).glob("*Checks.cs"))
             if p.name != flight.HARNESS.name]
    base = flight.revision
    flight.revision = lambda root, player=False: {**base(root, player), **{p: flight.stamp(root / p) for p in parts}}
    before = flight.revision(ROOT)
    files, digest = flight.snapshot(ROOT, before)
    for part in parts:
        files[flight.INJECT.with_name(part.name)] = files.pop(part)
    return 0 if flight.run("ecology", files, digest, before, timeout) else 1


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, RuntimeError, ValueError, KeyError) as error:
        sys.exit(f"Ecology check failed. {error}")
