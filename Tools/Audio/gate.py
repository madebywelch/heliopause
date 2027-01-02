# /// script
# dependencies = ["numpy", "scipy", "soundfile>=0.13", "onnxruntime"]
# ///
"""uv run Tools/Audio/gate.py [game files...]  (default: full audit). See gate.md."""
from functools import cache
import csv
import hashlib
import json
from math import gcd
from pathlib import Path
import sys
import tempfile
import urllib.request

import numpy as np
import onnxruntime as ort
from scipy.signal import resample_poly, welch
import soundfile as sf

from generate import CLIPS, ROOT, TAKES

AUDIO = ROOT / "Assets/Heliopause/Audio"
LEGACY_LOOPS = {"Cabin", "Coast", "Drive", "Leak", "Storm", "WarpLoop",
                "Resources/Flight/DroverLoad", "Resources/Flight/DroverTyreDeck",
                "Resources/Flight/DroverTyreRock", "Resources/Flight/DroverTyreSoil"}

# Two deliberate clicks, rendered by quest_effects.py without a recipe.
PHRASES = {"Resources/Ship/QuestDone"}


def name_for(clip, number):
    numbered = clip.get("variants", 1) > 1 and (number or not clip.get("unnumberedFirst"))
    return clip["file"].removesuffix(".wav") + (str(number + 1) if numbered else "")


@cache
def recipes():
    return {name_for(c, i): c for path in sorted(CLIPS.glob("*.json"))
            for c in json.loads(path.read_text()) for i in range(c.get("variants", 1))}


def model_file(name, sha):
    path = TAKES / name
    if not path.exists():
        TAKES.mkdir(parents=True, exist_ok=True)
        url = ("https://huggingface.co/zeropointnine/yamnet-onnx/resolve/"
               "ac2ca3bd45d12ec1f19f1144205ea529b4e9dedf/" + name)
        with urllib.request.urlopen(url, timeout=60) as response:
            data = response.read()
        if hashlib.sha256(data).hexdigest() != sha:
            raise RuntimeError(f"Unexpected YAMNet download for {name}")
        with tempfile.NamedTemporaryFile(dir=TAKES, delete=False) as f:
            f.write(data)
        Path(f.name).replace(path)
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != sha:
        raise RuntimeError(f"Corrupt YAMNet cache, remove {path}")
    return data


@cache
def labels():
    data = model_file("yamnet_class_map.csv", "cdf24d193e196d9e95912a2667051ae203e92a2ba09449218ccb40ef787c6df2")
    return [row["display_name"] for row in csv.DictReader(data.decode().splitlines())]


@cache
def classifier():
    data = model_file("yamnet.onnx", "1510041dce24a2e9e84ec546807ac408ae496da6d1ed41bc3ccba649623f8e19")
    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    return ort.InferenceSession(data, options, providers=["CPUExecutionProvider"])


def content(x, rate, voice, music, prompt):
    factor = gcd(rate, 16000)
    mono = resample_poly(x.mean(axis=1), 16000 // factor, rate // factor)
    # Keep inference memory bounded even on the three-minute score.
    hop = 7680
    batches = []
    for start in range(0, max(1, len(mono) - 7920), 20 * hop):
        block = mono[start:start + 20 * hop + 7920].astype("f")
        batches.append(classifier().run(["output_0"], {"waveform": block})[0][:20])
    scores = np.concatenate(batches)
    if prompt:
        best = scores.mean(axis=0).argmax()
        print(f'YAMNet {labels()[best]} ({scores[:, best].mean():.2f}) | requested {prompt}')
    for label, allowed, classes in (("voice", voice, [0, 2, 5, 24]), ("music", music, [132])):
        strength = scores[:, classes].max(axis=1)
        if label == "music":
            # Isolated metallic transients often score as music in a single frame.
            if len(strength) < 2:
                continue
            strength = np.minimum(strength[1:], strength[:-1])
        if not allowed and strength.max() >= .8:
            yield label, f"{strength.max():.2f}@{strength.argmax() * .48:.2f}s"


def db(value):
    return 20 * np.log10(np.maximum(value, 1e-12))


def frames(x, n):
    return x[:len(x) // n * n].reshape(-1, n)


def spectrum(y, rate, band):
    # Half-overlapping windows keep short tones at a block boundary visible.
    n = min(len(y), rate // 10)
    windows = np.lib.stride_tricks.sliding_window_view(y, n)[::n // 2]
    power = np.abs(np.fft.rfft(windows * np.hanning(n))) ** 2
    freq = np.fft.rfftfreq(n, 1 / rate)
    total = power.sum(axis=1)
    for label, lo, hi, fraction in (("whine", 4000, band, .3), ("birdie", band, rate, .04)):
        bins = (freq >= lo) & (freq < hi)
        if bins.any():
            ratio = np.where(total > total.max() * .001, power[:, bins].max(axis=1) / (total + 1e-20), 0)
            if ratio.max() > fraction:
                hz = freq[bins][power[ratio.argmax(), bins].argmax()]
                yield label, f"{hz:.0f}Hz/{ratio.max():.0%}"
    if len(y) >= rate // 2:
        f, p = welch(y, rate, nperseg=min(rate, len(y)))
        for hz in (50, 60):
            share = p[abs(f - hz) <= 2].sum() / (p.sum() + 1e-20)
            if share > .25:
                yield "hum", f"{hz}Hz/{share:.0%}"


def seam(y, rate):
    n = min(len(y) // 2, rate // 5)
    ends = np.stack([y[:n], y[-n:]])
    levels = db(np.sqrt(np.mean(ends ** 2, axis=1)))
    if abs(levels[0] - levels[1]) > 6:
        yield "seam-level", f"{abs(levels[0] - levels[1]):.1f}dB"
    f, p = welch(ends, rate, nperseg=min(n, rate // 20))
    bands = np.array([p[:, (f >= a) & (f < b)].sum(axis=1)
                      for a, b in zip([0, 125, 500, 2000, 8000], [125, 500, 2000, 8000, rate])])
    distance = abs(np.diff(bands / (bands.sum(axis=0) + 1e-20))).sum() / 2
    if distance > .4:
        yield "seam-spectrum", f"{distance:.0%}"


def event(y, rate, phrase=False):
    n = rate // 500
    rms = np.sqrt(np.mean(frames(y, n) ** 2, axis=1))
    if not rms.max():
        return
    level = rms / rms.max()
    onset = np.flatnonzero(level >= .1)[0]
    if onset * n > .020 * rate:
        yield "late", f"{1000 * onset * n / rate:.0f}ms"
    if level[0] > .7:
        yield "attack", f"{level[0]:.0%}"
    if level[-1] > .15 or level[-3:].min() > .1:
        yield "tail", f"{level[-1]:.0%}"
    # Re-arm after 40 ms quiet, ignoring the substructure of a single hit.
    if len(level) >= 21 and not phrase:
        valley = np.lib.stride_tricks.sliding_window_view(level, 20).max(axis=1)
        repeat = np.flatnonzero((valley < .1) & (np.maximum.accumulate(level)[19:] >= .5)
                                & (np.maximum.accumulate(level[::-1])[::-1][19:] >= .4))
        if repeat.size:
            yield "repeat", f"after{(repeat[0]+20)*2}ms"
    if len(level) >= 100 and level.argmax() < len(level) - 60:
        floor = level[-60:-10]
        if np.median(floor) > .02 and np.std(floor) < .3 * floor.mean():
            yield "floor", f"{db(np.median(floor)):.1f}dB"


def inspect(x, rate, name, clip=None, *, describe=False):
    if rate < 8000 or len(x) < rate // 100 or not np.isfinite(x).all() or not np.any(x):
        return {"invalid": "silent/nonfinite/short/rate"}
    if clip is None:
        clip = recipes().get(name, {})
    loop = clip.get("loop", name in LEGACY_LOOPS)
    music = name.startswith("Resources/Music/") or name in {"Orbit", "Periapsis", "Resources/Flight/Entry"}
    voice = name.startswith("Resources/Warnings/") or clip.get("voice")
    spatial = name.startswith(("Resources/Fauna/", "Resources/Footsteps/", "Resources/Flight/Drover",
                               "Resources/Flight/StemSnap"))
    issues = {}
    if (spatial or clip.get("spatial") or clip.get("channels") == 1) and x.shape[1] != 1:
        issues["mono"] = str(x.shape[1])
    for y in x.T:
        peak = np.abs(y).max()
        if not peak:
            continue
        jump = abs(y[0] - y[-1]) if loop else max(abs(y[0]), abs(y[-1]))
        if jump > .01 * peak:
            issues["join" if loop else "edge"] = f"{jump / peak:.2%}"
        if abs(y.mean()) > .005:
            issues["dc"] = f"{y.mean():+.4f}"
        if peak >= .999 or np.any((np.diff(y) == 0) & (np.abs(y[1:]) >= .95) & (np.diff(y, prepend=0)[:-1] == 0)):
            issues["clip"] = f"{peak:.4f}"
        true_peak = np.abs(resample_poly(y, 4, 1, padtype="wrap" if loop else "constant")).max()
        if db(true_peak) > -1:
            issues["tp"] = f"{db(true_peak):+.2f}dBTP"
        error = np.abs(np.diff(y, n=2))
        size = rate // 100
        # Include neighbours across frame boundaries. A normal hit split
        # across two frames can otherwise look isolated in its quieter half.
        blocks = frames(np.pad(error, (0, -len(error) % size)), size)
        rms = np.sqrt(np.mean(blocks ** 2, axis=1))
        nearby = np.lib.stride_tricks.sliding_window_view(np.pad(rms, 1), 3).max(axis=1)
        bad = np.flatnonzero(blocks.max(axis=1) > np.maximum(.04 * peak, 10 * nearby))
        if bad.size:
            i = bad[0] * size + blocks[bad[0]].argmax() + 1
            issues["click"] = f"{i/rate:.5f}s"
        issues.update(spectrum(y, rate, clip.get("bandHz", clip.get("highCut", 12000))))
        if loop:
            issues.update(seam(y, rate))
        elif not music and not voice:
            issues.update(event(y, rate, clip.get("phrase") or name in PHRASES))
    issues.update(content(x, rate, voice, music, clip.get("prompt") if describe else None))
    return issues


def report(issues):
    return " ".join(f"{rule}={value}" for rule, value in issues.items()) or "OK"


def audit(paths):
    rows = []
    for path in paths:
        relative = path.resolve().relative_to(AUDIO)
        try:
            x, rate = sf.read(path, always_2d=True)
        except sf.LibsndfileError as error:
            issues = {"invalid": str(error)}
        else:
            issues = inspect(x, rate, relative.with_suffix("").as_posix())
        rows.append((len(issues), str(relative), report(issues)))
    for _, name, result in sorted(rows, key=lambda row: (-row[0], row[1])):
        print(name, result)
    return any(count for count, _, _ in rows)


if __name__ == "__main__":
    paths = list(map(Path, sys.argv[1:])) or sorted(p for p in AUDIO.rglob("*") if p.suffix in (".wav", ".ogg"))
    sys.exit(audit(paths))
