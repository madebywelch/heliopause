"""Two small voices, drawn sample by sample. Run python3 Tools/Audio/wing_voices.py

GalekiteCall is one long whistle that falls and frays, heard once in a while from
far up. FerndiverBark is a single soft cough from cover. Both are kept low and
without hard edges, because the player will hear them for hours.
"""
import math
import random
import struct
import wave
from pathlib import Path

RATE = 44100
OUT = Path(__file__).resolve().parents[2] / 'Assets/Heliopause/Audio/Resources/Fauna'


def ease(a, b, x):
    t = min(1, max(0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


class Band:
    """Noise through one resonance."""

    def __init__(self, seed):
        self.random, self.a, self.b = random.Random(seed), 0, 0

    def __call__(self, hertz, width):
        r = math.exp(-math.pi * width / RATE)
        x = self.random.gauss(0, 1) * (1 - r)
        y = x + 2 * r * math.cos(2 * math.pi * hertz / RATE) * self.a - r * r * self.b
        self.a, self.b = y, self.a
        return y


def kite(seconds=2.6):
    air, rough, phase, out = Band(3), random.Random(8), 0, []
    drift = 0
    for i in range(int(RATE * seconds)):
        t = i / RATE
        drift += (rough.gauss(0, 1) - drift) * .0016
        # Up a little, then a long fall that slows as the breath runs out.
        hertz = 1180 + 260 * ease(0, .22, t) - 720 * ease(.25, 2.3, t) ** .8
        hertz *= 1 + .012 * math.sin(2 * math.pi * 6.1 * t) * ease(.5, 1.4, t) + .05 * drift
        phase += 2 * math.pi * hertz / RATE
        body = math.sin(phase) + .22 * math.sin(2 * phase + .6) + .07 * math.sin(3 * phase)
        flutter = 1 - .30 * ease(1.0, 2.2, t) * (.5 + .5 * math.sin(2 * math.pi * 23 * t))
        level = ease(0, .16, t) * (1 - ease(1.2, seconds, t)) ** 1.3 * flutter
        out.append(level * (.40 * body + 1.6 * air(hertz, 160 + 240 * ease(.4, 2, t))))
    # A cliff face answers late and dull.
    wet, dull = list(out) + [0] * RATE, 0
    for delay, share in ((.31, .20), (.47, .13), (.83, .06)):
        k = int(delay * RATE)
        for i, x in enumerate(out):
            dull += (x - dull) * .12
            if i + k < len(wet):
                wet[i + k] += share * dull
    return wet


def bark(seconds=.42):
    throat, breath, phase, out = Band(5), Band(6), 0, []
    for i in range(int(RATE * seconds)):
        t = i / RATE
        hertz = 205 - 90 * ease(0, .16, t)
        phase += 2 * math.pi * hertz / RATE
        level = ease(0, .014, t) * math.exp(-t / .060)
        voice = sum(math.sin(k * phase) / k ** 1.35 for k in range(1, 9))
        out.append(level * (.5 * voice + 2.2 * throat(620, 260)) + .5 * ease(.03, .09, t) * math.exp(-t / .11) * breath(1500, 900))
    return out


def save(name, sound, peak):
    top = max(abs(x) for x in sound)
    with wave.open(str(OUT / f'{name}.wav'), 'wb') as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(b''.join(struct.pack('<h', int(32767 * peak * x / top)) for x in sound))


if __name__ == '__main__':
    save('GalekiteCall', kite(), .55)
    save('FerndiverBark', bark(), .60)
