"""Synthesise the two calls of the Stonepips beside the other animal clips.

A thin whistle that falls means danger from the sky. Single chirps, which the
game strings together, mean something on foot. Both stay under 3 kHz and start
softly, because a player hears them for hours. Needs nothing but Python.

    python3 Tools/Audio/colony_whistles.py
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


def call(name, seconds, pitch, level, breath, seed, tail=.10):
    """pitch and level run over the call from 0 to 1. breath is the share of air in the tone."""
    rng = random.Random(seed)
    n = int((seconds + tail) * RATE)
    phase, low, band, drift, out = 0, 0, 0, 0, []
    for i in range(n):
        t = i / RATE
        u = min(1, t / seconds)
        drift += (rng.gauss(0, 1) - drift) * .0009
        hz = pitch(u) * (1 + .22 * drift)
        phase += 2 * math.pi * hz / RATE
        # Air through the same gap: noise in a narrow band that follows the pitch.
        f = 2 * math.sin(math.pi * min(.24, hz / RATE))
        low += f * band
        band += f * (rng.gauss(0, 1) - low - .16 * band)
        tone = math.sin(phase) + .17 * math.sin(2 * phase + .4) + .045 * math.sin(3 * phase + 1.1)
        gain = level(u) * smooth(0, .018, t) * (1 - smooth(seconds - .03, seconds + tail, t))
        out.append(gain * (tone * (1 - breath) + .55 * breath * band))
    # A little of the open air behind it.
    for delay, share in ((.037, .13), (.071, .08), (.113, .045)):
        k = int(delay * RATE)
        for i in range(n - 1, k - 1, -1):
            out[i] += share * out[i - k]
    peak = max(abs(v) for v in out)
    with wave.open(str(OUT / (name + '.wav')), 'wb') as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(b''.join(struct.pack('<h', int(v / peak * 23000)) for v in out))
    print(name, f'{n / RATE:.2f} s')


for take, (seconds, high, deep) in enumerate(((.78, 2650, 1420), (.96, 2480, 1310), (.66, 2790, 1560)), 1):
    call('StonepipSky' + (str(take) if take > 1 else ''), seconds,
         lambda u: high * (deep / high) ** (smooth(.08, 1, u) ** .8) * (1 + .010 * math.sin(38 * u)),
         lambda u: (.45 + .55 * smooth(0, .22, u)) * (1 - .55 * u), .16, take)
for take, (seconds, high, deep) in enumerate(((.085, 2150, 1500), (.070, 2280, 1620), (.105, 2040, 1380)), 1):
    call('StonepipGround' + (str(take) if take > 1 else ''), seconds,
         lambda u: deep + (high - deep) * math.sin(math.pi * min(1, .28 + .72 * u)) ** .8,
         lambda u: math.sin(math.pi * min(1, .12 + .88 * u)) ** .7, .22, 10 + take, .06)
