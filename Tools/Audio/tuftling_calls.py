"""Synthesise the alarm of the Tuftling beside the other animal clips.

Two short rising yelps and a longer one, thin and a little hoarse, from a throat
the size of a thumb. The pitch jumps up at once and sags, which tells it from the
whistles of the Stonepips. Needs nothing but Python.

    python3 Tools/Audio/tuftling_calls.py
"""
import math
from pathlib import Path
import random
import struct
import wave

OUT = Path(__file__).resolve().parents[2] / 'Assets/Heliopause/Audio/Resources/Fauna'
RATE = 48000


def smooth(a, b, x):
    t = min(1, max(0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def note(out, start, seconds, low, high, end, loud, rng):
    """One yelp: up from low to high in the first fifth, then down to end."""
    phase, band, bass, rough = rng.random() * 6, 0, 0, 0
    for i in range(int(seconds * RATE)):
        t = i / RATE
        u = t / seconds
        rough += (rng.gauss(0, 1) - rough) * .02
        hz = low * (high / low) ** smooth(0, .2, u) * (end / high) ** (smooth(.25, 1, u) ** 1.3)
        hz *= 1 + .012 * math.sin(2 * math.pi * 31 * t) + .05 * rough
        phase += 2 * math.pi * hz / RATE
        f = 2 * math.sin(math.pi * hz / RATE)
        bass += f * band
        band += f * (rng.gauss(0, 1) - bass - .22 * band)
        # The hoarse part: the folds beat against each other at the height of the yelp.
        beat = 1 - .38 * smooth(.1, .3, u) * (1 - smooth(.6, .9, u)) * (.5 + .5 * math.sin(2 * math.pi * 118 * t))
        tone = math.sin(phase + .55 * math.sin(phase)) + .20 * math.sin(2 * phase + .7) + .07 * math.sin(3 * phase)
        gain = loud * smooth(0, .007, t) * (1 - smooth(.55, 1, u)) * beat
        out[int(start * RATE) + i] += gain * (tone + .10 * band)


for take, (pitch, gaps) in enumerate(((1, (.105, .215)), (1.05, (.098, .204)), (.95, (.104, .210))), 1):
    rng = random.Random(40 + take)
    out = [0.0] * int(.62 * RATE)
    note(out, 0, .085, 1750 * pitch, 2650 * pitch, 2250 * pitch, .72, rng)
    note(out, gaps[0], .085, 1800 * pitch, 2800 * pitch, 2300 * pitch, .85, rng)
    note(out, gaps[1], .23, 1850 * pitch, 3150 * pitch, 2050 * pitch, 1, rng)
    for delay, share in ((.031, .10), (.067, .06)):
        k = int(delay * RATE)
        for i in range(len(out) - 1, k - 1, -1):
            out[i] += share * out[i - k]
    peak = max(abs(v) for v in out)
    with wave.open(str(OUT / f'TuftlingAlarm{take}.wav'), 'wb') as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(b''.join(struct.pack('<h', int(v / peak * 21000)) for v in out))
