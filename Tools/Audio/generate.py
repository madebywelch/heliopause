#!/usr/bin/env python3
"""Render the clip manifests in Tools/Audio/clips with ElevenLabs.

The key is read from the macOS Keychain, or ELEVENLABS_API_KEY if it is set.
Raw takes stay in Build/Audio, so a clip is only bought again when its prompt
changes. Playing or building the game needs neither the key nor this script.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
TAKES = ROOT / "Build/Audio"
CLIPS = Path(__file__).with_name("clips")
HOST = "https://api.elevenlabs.io/v1/"
RATE = 48000


def key():
    value = os.environ.get("ELEVENLABS_API_KEY")
    if not value:
        found = subprocess.run(["security", "find-generic-password", "-a", "heliopause", "-s", "ELEVENLABS_API_KEY", "-w"],
                               capture_output=True, text=True)
        value = found.stdout.strip()
    if not value:
        sys.exit("No key. Add ELEVENLABS_API_KEY to the login keychain under the account heliopause.")
    return value


def post(path, body, secret):
    request = urllib.request.Request(HOST + path, json.dumps(body).encode(),
                                     {"xi-api-key": secret, "Content-Type": "application/json"})
    for attempt in range(5):
        try:
            with urllib.request.urlopen(request, timeout=300) as reply:
                return reply.read(), reply.headers.get("character-cost") or "?"
        except urllib.error.HTTPError as error:
            detail = error.read(600).decode(errors="replace").replace(secret, "[key]")
            if error.code not in (429, 500, 502, 503) or attempt == 4:
                raise RuntimeError(f"HTTP {error.code} {detail}") from None
        time.sleep(3 * 2 ** attempt)


def request(clip):
    if clip["file"].startswith("Resources/Music/"):
        # Longer than the effects model allows.
        return "music?output_format=mp3_44100_192", {
            "prompt": clip["prompt"], "music_length_ms": round(clip["seconds"] * 1000),
            "model_id": "music_v1", "force_instrumental": True}
    return "sound-generation?output_format=mp3_44100_192", {
        "text": clip["prompt"], "duration_seconds": max(.5, min(22, clip["seconds"])),
        "prompt_influence": clip.get("influence", .45), "loop": bool(clip.get("loop")),
        "model_id": "eleven_text_to_sound_v2"}


def request_path(clip, variant):
    """Name a take after the exact request that bought it."""
    path, body = request(clip)
    name = hashlib.sha256(json.dumps([path, body, variant], sort_keys=True).encode()).hexdigest()[:20]
    return TAKES / f"{name}.mp3"


def take(clip, variant, secret):
    target = request_path(clip, variant)
    if target.is_file():
        return target, "cached"
    data, cost = post(*request(clip), secret)
    TAKES.mkdir(parents=True, exist_ok=True)
    partial = target.with_suffix(".part")
    partial.write_bytes(data)
    partial.replace(target)
    return target, cost


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("manifest", nargs="+", type=Path)
    parser.add_argument("--only", default="", help="render files whose path contains this text")
    parser.add_argument("--takes", type=int, default=2, help="attempts per sound effect, to choose from later")
    options = parser.parse_args()
    secret = key()
    jobs = []
    for manifest in options.manifest:
        for clip in json.loads(manifest.read_text()):
            if options.only in clip["file"]:
                attempts = 1 if clip["file"].startswith("Resources/Music/") else options.takes
                jobs += [(clip, i) for i in range(clip.get("variants", 1) * attempts)]

    def run(job):
        clip, variant = job
        try:
            path, cost = take(clip, variant, secret)
            return clip["file"], variant, path, cost
        except RuntimeError as error:
            return clip["file"], variant, None, str(error)

    failed = 0
    with ThreadPoolExecutor(3) as pool:
        for file, variant, path, cost in pool.map(run, jobs):
            failed += path is None
            print(file, variant, path or "FAILED", cost, flush=True)
    return failed != 0


if __name__ == "__main__":
    sys.exit(main())
