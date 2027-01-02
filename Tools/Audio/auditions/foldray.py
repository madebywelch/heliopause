# /// script
# dependencies = ["numpy", "scipy", "soundfile>=0.13", "onnxruntime", "pyloudnorm"]
# ///
"""uv run Tools/Audio/auditions/foldray.py [--order] builds previews in Build/Audio."""
import json
from pathlib import Path
import sys

import numpy as np
import pyloudnorm
from scipy.signal import butter, resample_poly, sosfilt
import soundfile as sf

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import gate
import generate

recipe = json.loads(Path(__file__).with_suffix(".json").read_text())
rate = generate.RATE


def source(layer, prompt, take):
    request = dict(file=layer + ".wav", prompt=recipe["layers"][layer][prompt],
                   seconds=recipe["seconds"], influence=recipe["influence"])
    return request, generate.request_path(request, take)


def edit(layer, prompt, take, trim, length, speed, cutoff, delay, peak):
    _, path = source(layer, prompt, take)
    x, sr = sf.read(path, always_2d=True)
    x = x[round(sr*trim/1000):round(sr*(trim+length)/1000)].mean(axis=1)
    x = resample_poly(x, rate, round(sr*speed))
    x = sosfilt(butter(3, [95, cutoff], 'bandpass', fs=rate, output='sos'), x)
    x[:96] *= np.linspace(0, 1, 96)
    x[-960:] *= np.linspace(1, 0, 960)
    return np.pad(x * 10**(peak/20) / max(abs(x)), (delay*48, 0))


def main():
    if "--order" in sys.argv:
        key = generate.key()
        for layer, prompts in recipe["layers"].items():
            for index in range(len(prompts)):
                for take in range(recipe["takesPerPrompt"]):
                    request, path = source(layer, index, take)
                    generate.take(request, take, key)
                    print(layer, index, take, path)

    meter = pyloudnorm.Meter(rate)
    for name, parts in recipe["mixes"].items():
        mix = np.zeros(rate//2)
        for part in parts:
            x = edit(*part)
            mix[:len(x)] += x
        mix *= 10**((-34 - meter.integrated_loudness(mix))/20)
        path = generate.TAKES / f"Foldray{name}.wav"
        sf.write(path, mix, rate, subtype="PCM_24")
        decoded, sr = sf.read(path, always_2d=True)
        issues = gate.inspect(decoded, sr, name, dict(spatial=True, phrase=True))
        print(path, round(meter.integrated_loudness(decoded), 1), gate.report(issues))
        if issues:
            sys.exit(1)


if __name__ == "__main__":
    main()
