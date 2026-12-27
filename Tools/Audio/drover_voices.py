"""Give the Drover its own quiet voice out of the trike's recordings. Blender supplies numpy and the codecs:

    Blender -b --factory-startup -P Tools/Audio/drover_voices.py

The Drover has four slower hubs and more rubber on the ground. Every loop is slowed on its own circle, laid over
itself out of step and softened, so it still joins without a seam. Levels are set against the trike's clip.
"""
from pathlib import Path
import sys

import aud
import numpy as np

sys.path.insert(0, str(Path(__file__).parent))
from master import AUDIO, RATE, install, levelled, loudness  # noqa: E402

# New clip, source, speed, upper edge in hertz, step between the two layers, level against the source in decibels.
VOICES = (
    ("DroverMotor", "TrikeMotor.ogg", .78, 1500, .37, -4), ("DroverLoad", "TrikeLoad.ogg", .72, 1100, .41, -4),
    ("DroverWhine", "TrikeWhine.ogg", .62, 2400, .29, -9), ("DroverStart", "TrikeStart.wav", .86, 2600, 0, -5),
    ("DroverStop", "TrikeStop.wav", .86, 2600, 0, -5), ("DroverTyreDeck", "TyreDeck.ogg", .88, 3000, .43, -3),
    ("DroverTyreRock", "TyreRock.ogg", .90, 3800, .31, -3), ("DroverTyreSoil", "TyreSoil.ogg", .90, 3200, .47, -2),
)


def turn(x, speed, edge):
    """Slow a loop and take the top off in one pass over its spectrum. Nothing outside the circle is read."""
    spectrum = np.fft.rfft(x, axis=0)
    size = round(len(x) / speed)
    out = np.zeros((size // 2 + 1, x.shape[1]), complex)
    out[:len(spectrum)] = spectrum[:len(out)]
    hertz = np.arange(len(out)) * RATE / size
    out *= (1 / np.sqrt(1 + (hertz / edge) ** 4) / (1 + (28 / np.maximum(hertz, 1e-3)) ** 4))[:, None]
    return np.fft.irfft(out, size, axis=0) * size / len(x)


for name, source, speed, edge, step, level in VOICES:
    sound = aud.Sound.file(str(AUDIO / "Resources/Flight" / source))
    assert sound.specs[0] == RATE, source
    x = np.array(sound.data(), np.float64).reshape(-1, sound.specs[1])[:, :1]
    y = turn(x, speed, edge)
    if step:
        y = y + .8 * np.roll(y, int(step * len(y)), axis=0)
    else:
        # A single event ends in silence, not at its own start.
        y[-960:] *= np.linspace(1, 0, 960)[:, None]
    y = levelled(y, loudness(x) * 10 ** (level / 20), .8)
    install({}, "Resources/Flight/" + name, y)
    seam, usual = abs(y[0] - y[-1]).max(), np.abs(np.diff(y, axis=0)).max()
    print(f"VOICE {name} {len(y) / RATE:.2f} s, {20 * np.log10(loudness(y) / loudness(x)):+.1f} dB on {source}, "
          f"seam {seam:.4f} beside a largest step of {usual:.4f}")
