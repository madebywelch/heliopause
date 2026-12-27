"""Render the four dry cracks of a stem that breaks under a bumper."""

from array import array
from math import exp, pi, sin, tanh, tau
from pathlib import Path
from random import Random
import wave

OUT = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Audio/Resources/Flight"
RATE = 44100


def snap(seed):
    rng = Random(seed)
    length = round(RATE * rng.uniform(.24, .34))
    x = [0.] * length
    # Fibres part one after another. One of them carries most of the break.
    main = rng.uniform(.018, .05)
    times = sorted([main] + [main + rng.uniform(-.015, .10) for _ in range(rng.randint(5, 8))])
    for t in times:
        loud = 1 if t == main else rng.uniform(.08, .38)
        start = round(RATE * max(.004, t))
        body, ring = rng.uniform(260, 420), rng.uniform(1300, 2600)
        decay, phase = rng.uniform(.006, .014), rng.uniform(0, tau)
        low = high = 0.
        for i in range(min(length - start, round(RATE * .09))):
            s = i / RATE
            noise = rng.uniform(-1, 1)
            low += .42 * (noise - low)
            high += .05 * (low - high)
            x[start + i] += loud * min(1, s / .0006) * (
                (low - high) * exp(-s / decay) + .34 * sin(tau * ring * s + phase) * exp(-s / (.4 * decay))
                + .5 * sin(tau * body * s) * exp(-s / .016))
    # A short tear of leaves behind it.
    low = high = 0.
    for i in range(length):
        s = i / length
        noise = rng.uniform(-1, 1)
        low += .30 * (noise - low)
        high += .11 * (low - high)
        x[i] += .16 * (low - high) * sin(pi * s) ** 2 * (.5 + .5 * sin(tau * 31 * s + seed))
    # The snow and grass takes leave a third of full scale free as well.
    peak = max(map(abs, x))
    edge = round(.01 * RATE)
    return array("h", (round(21000 * tanh(1.3 * v / peak) / tanh(1.3) * min(1, i / 40, (length - 1 - i) / edge))
                       for i, v in enumerate(x)))


for take in range(1, 5):
    with wave.open(str(OUT / f"StemSnap{take}.wav"), "wb") as target:
        target.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        target.writeframes(snap(take).tobytes())
