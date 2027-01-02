# /// script
# dependencies = ["numpy", "scipy", "soundfile>=0.13", "onnxruntime"]
# ///
"""Master and gate generated takes on the sound seat with ffmpeg and uv.

    uv run Tools/Audio/master.py Tools/Audio/clips/outdoors.json

See gate.md for retry, listening and cache behaviour.

Loops are joined with an equal power crossfade. One-shots are cut to the first
event, faded and levelled. The best of the takes is chosen by measurement:
an even level and a quiet seam for a loop, one clean attack for a one-shot.
A recipe can name its take, counted from 0, where the level alone picks wrong:
a drifting tone can be as even as a steady one.
A list names the slot of every variant, for a family picked from one pool.
Each clip takes the loudness of its synthesised stand-in, if Build/Audio/Standins
has one, so replacing a sound does not upset the mix. A recipe can set it with
loudDb, so the takes of one cue match, and let a one-shot run out with decay,
the seconds in which it falls to a third. An ffmpeg filter in the recipe shapes
the tone after the edit, so a mix Robert chose by ear is repeated exactly.
Clips over five seconds are stored as Vorbis, shorter ones as 16-bit PCM.
"""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import wave

import numpy as np

sys.path.insert(0, str(Path(__file__).parent))
import generate
from generate import ROOT, RATE, request_path  # noqa: E402

AUDIO = ROOT / "Assets/Heliopause/Audio"
STANDINS = ROOT / "Build/Audio/Standins"


def decode(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(path), "-f", "f32le", "-ac", "2", "-ar", str(RATE), "-"],
                         check=True, capture_output=True).stdout
    return np.frombuffer(raw, "<f4").reshape(-1, 2).astype(np.float64)


def envelope(x, seconds=.01):
    n = max(1, int(RATE * seconds))
    power = np.mean(x * x, axis=1)
    power = power[:len(power) // n * n].reshape(-1, n).mean(axis=1)
    return np.sqrt(power + 1e-14), n


def loop(x, seconds):
    fade = int(RATE * min(1.5, .12 * len(x) / RATE))
    # Skip the encoder's padding at both ends before folding the tail over.
    x = x[int(.03 * RATE):len(x) - int(.03 * RATE)]
    ramp = np.linspace(0, np.pi / 2, fade)[:, None]
    head, tail = x[:fade], x[-fade:]
    body = x[:-fade].copy()
    body[:fade] = head * np.sin(ramp) + tail * np.cos(ramp)
    level, _ = envelope(body, .4)
    decibels = 20 * np.log10(level)
    join = abs(decibels[0] - decibels[-1])
    return body, -(np.std(decibels) + join)


def shot(x, seconds, decay=None):
    level, n = envelope(x)
    top = level.max()
    loud = np.flatnonzero(level > .12 * top)
    start = max(0, loud[0] * n - int(.004 * RATE))
    x = x[start:start + int(seconds * RATE)].copy()
    if decay:
        # Generated debris keeps falling evenly. This lets it run out like one load.
        x *= np.exp(-np.arange(len(x)) / RATE / decay)[:, None]
        top = envelope(x)[0].max()
    level, n = envelope(x)
    # A second attack almost as strong as the first is another footstep.
    rises = np.flatnonzero((level[4:] > .5 * top) & (level[4:] > 3 * level[:-4]))
    events = 1 + np.count_nonzero(np.diff(rises) > 12) if len(rises) else 1
    quiet = np.flatnonzero(level > .012 * top)
    x = x[:min(len(x), (quiet[-1] + 3) * n)]
    out = min(len(x) // 3, int(.06 * RATE))
    x[-out:] *= np.cos(np.linspace(0, np.pi / 2, out))[:, None]
    x[:48] *= np.linspace(0, 1, 48)[:, None]
    peak = np.argmax(level) * n / RATE
    return x, -2 * (events - 1) - 1.5 * max(0, peak - .35 * seconds)


def loudness(x):
    """Level of the louder tenths of a second, which is what sets a mix."""
    level, _ = envelope(np.asarray(x), .1 if len(x) > .3 * RATE else .02)
    return np.percentile(level, 90)


def standin(name):
    """The synthesised clip that the game was balanced with."""
    path = STANDINS / f"{name}.wav"
    return loudness(decode(path)) if path.is_file() else None


def lowcut(x, hertz):
    """Remove the thump that takes up the level without being heard."""
    spectrum = np.fft.rfft(x, axis=0)
    ratio = (np.fft.rfftfreq(len(x), 1 / RATE) / hertz)[:, None] ** 4
    return np.fft.irfft(spectrum * ratio / (1 + ratio), len(x), axis=0)


def highcut(x, hertz):
    """Take the edge off a take that is brighter than what it stands for."""
    spectrum = np.fft.rfft(x, axis=0)
    ratio = (np.fft.rfftfreq(len(x), 1 / RATE) / hertz)[:, None] ** 2
    return np.fft.irfft(spectrum / (1 + ratio), len(x), axis=0)


def filtered(x, clip):
    # The FFT treats the ends as neighbours. Give the filter's response
    # room on both sides of a single event, keeping the lead before the hit.
    if not clip.get("loop") and ("lowCut" in clip or "highCut" in clip):
        pad = int(RATE * .010)
        x = np.pad(x, ((pad, pad), (0, 0)))
    if "lowCut" in clip:
        x = lowcut(x, clip["lowCut"])
    if "highCut" in clip:
        x = highcut(x, clip["highCut"])
    if "filter" in clip:
        x = toned(x, clip["filter"])
    return x


def fade_edges(x):
    n = min(len(x) // 2, int(.0025 * RATE))
    ramp = np.sin(np.linspace(0, np.pi / 2, n))[:, None] ** 2
    x[:n] *= ramp
    x[-n:] *= ramp[::-1]


def toned(x, chain):
    """Run the recipe's ffmpeg filter, keeping the length of the edit."""
    raw = subprocess.run(["ffmpeg", "-v", "error", "-f", "f32le", "-ac", str(x.shape[1]), "-ar", str(RATE), "-i", "-",
                          "-af", chain, "-f", "f32le", "-"], input=x.astype("<f4").tobytes(), check=True, capture_output=True).stdout
    return np.frombuffer(raw, "<f4").reshape(-1, x.shape[1]).astype(np.float64)[:len(x)]


def levelled(x, target, ceiling):
    if target is None:
        return x * ceiling / max(1e-6, np.abs(x).max())
    x = x * target / max(1e-7, loudness(x))
    # Round off the rare peaks instead of lowering the whole clip for them.
    knee = .7 * ceiling
    over = np.abs(x) > knee
    x[over] = np.sign(x[over]) * (knee + (ceiling - knee) * np.tanh((np.abs(x[over]) - knee) / (ceiling - knee)))
    return x


def write(path, x):
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype("<i2")
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as f:
        f.setnchannels(x.shape[1])
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(pcm.tobytes())


def prepare(clip, x):
    # DC removal, filtering and gain all follow the edit in shot().
    # Preserve a continuous loop, even when it crosses at a high level.
    if not clip.get("loop") or np.abs(x[0] - x[-1]).max() > .01 * np.abs(x).max():
        fade_edges(x)


def publish(source, name):
    target = AUDIO / (name + source.suffix)
    target.parent.mkdir(parents=True, exist_ok=True)
    source.replace(target)
    other = target.with_suffix(".ogg" if target.suffix == ".wav" else ".wav")
    other.unlink(missing_ok=True)
    meta = Path(str(other) + ".meta")
    if meta.exists():
        meta.replace(str(target) + ".meta")
    return target


def install(clip, name, x):
    """Blender entry point for drover_voices.py."""
    prepare(clip, x)
    wav = AUDIO / f"{name}.wav"
    write(wav, x)
    ogg = wav.with_suffix(".ogg")
    if len(x) <= 5 * RATE:
        return wav
    import aud
    aud.Sound.buffer(x.astype(np.float32), RATE).write(
        str(ogg), RATE, x.shape[1], aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 128000 * x.shape[1])
    wav.unlink()
    # The same asset in another container. Keep its identity for the scene.
    meta = Path(str(wav) + ".meta")
    if meta.exists():
        meta.replace(str(ogg) + ".meta")
    return ogg


def candidate(clip, name, source, folder, wanted):
    import gate
    import soundfile as sf

    try:
        x = decode(source)
    except subprocess.CalledProcessError as error:
        return None, error.stderr.decode(errors="replace")[:200]
    if len(x) < RATE // 50 or not np.isfinite(x).all() or not x.any():
        return None, "short, nonfinite or silent source"
    score = 0
    if clip.get("loop"):
        if len(x) < RATE * .55:
            return None, "loop too short"
        x, score = loop(x, clip["seconds"])
    elif not name.startswith("Resources/Music/"):
        x, score = shot(x, clip["seconds"], clip.get("decay"))
    if len(x) < RATE // 50:
        return None, "event shorter than 20 ms"
    x = x - x.mean(axis=0)
    if clip.get("channels", 2) == 1:
        x = x.mean(axis=1, keepdims=True)
    x = levelled(filtered(x, clip), wanted, 10 ** (clip.get("peakDb", -3) / 20))
    prepare(clip, x)
    path = folder / (source.stem + (".ogg" if len(x) > 5 * RATE else ".wav"))
    if path.suffix == ".wav":
        write(path, x)
    else:
        sf.write(path, x, RATE, subtype="VORBIS", compression_level=.5)
    decoded, rate = sf.read(path, always_2d=True)
    issues = gate.inspect(decoded, rate, name, clip, describe=True)
    return (None if issues else (score, path)), gate.report(issues)


def master(clip, number, folder):
    import gate

    name = gate.name_for(clip, number)
    wanted = 10 ** (clip["loudDb"] / 20) if "loudDb" in clip else (
        None if name.startswith("Resources/Music/") else standin(name))
    first = clip.get("take", 0)
    if isinstance(first, list):
        indices = [first[number]]
    else:
        indices = [number + i * clip.get("variants", 1) for i in range(first, first + 5)]
    # Score existing takes before buying another. A named take gets first refusal.
    indices.sort(key=lambda i: not request_path(clip, i).is_file())
    passed = []
    for index in indices:
        source = request_path(clip, index)
        if not source.is_file():
            if passed:
                break
            source, _ = generate.take(clip, index, generate.key())
        result, reason = candidate(clip, name, source, folder, wanted)
        print(name, source.name, reason, flush=True)
        if result:
            passed.append(result)
            if "take" in clip:
                break
    if not passed:
        raise SystemExit(f"{name}: every take rejected, see reasons above. This variant is unchanged.")
    score, best = max(passed, key=lambda pair: pair[0])
    target = publish(best, name)
    print(f"{target.relative_to(AUDIO)} from {best.stem} score {score:.2f}")


def main(manifests):
    if not manifests:
        raise SystemExit("Usage: uv run Tools/Audio/master.py recipe.json [...]")
    generate.TAKES.mkdir(parents=True, exist_ok=True)
    for manifest in manifests:
        for clip in json.loads(Path(manifest).read_text()):
            for number in range(clip.get("variants", 1)):
                with tempfile.TemporaryDirectory(dir=ROOT / "Build") as folder:
                    master(clip, number, Path(folder))


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:])
