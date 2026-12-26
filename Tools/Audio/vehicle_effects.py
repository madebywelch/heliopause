"""Render machinery and dry-break connector effects from the game's own recordings."""

from array import array
from functools import lru_cache
from math import exp, pi, sin, sqrt, tanh, tau
from pathlib import Path
import sys
import wave

ROOT = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Audio"
OUT = ROOT / "Resources/Flight"
RATE = 44100


@lru_cache(None)
def recording(name):
    with wave.open(str(ROOT / (name + ".wav"))) as source:
        assert source.getsampwidth() == 2
        data = array("h", source.readframes(source.getnframes()))
        if sys.byteorder != "little":
            data.byteswap()
        channels = source.getnchannels()
        samples = [sum(data[i:i + channels]) / (channels * 32768)
                   for i in range(0, len(data), channels)]
        return samples, source.getframerate()


def layer(name, length, offset=0, speed=1, high=45, low=8500, fade=.004, tail=.04):
    samples, sr = recording(name)
    fast, slow = (1 - exp(-tau * hz / RATE) for hz in (low, high))
    a = b = 0
    result = []
    for i in range(round(RATE * length)):
        t = i / RATE
        pos = sr * (offset + t * speed)
        j = int(pos)
        sample = samples[j] + (samples[j+1] - samples[j]) * (pos-j)
        a += fast * (sample - a)
        b += slow * (a - b)
        result.append((a-b)*min(1, t/fade, (length-t)/tail))
    return result


def rotor(length, start, end):
    # Rotor imbalance, twin motor slip and a higher reduction-gear mesh.
    out = []
    phase = 0
    for i in range(round(length * RATE)):
        t = i / RATE
        progress = t / length
        hz = start + (end-start) * progress * (2-progress)
        phase += tau * hz * (1 + .01*sin(tau*5.7*t)) / RATE
        mesh = 9*phase + .32*sin(phase)
        out.append((sin(phase) + .36*sin(2*phase) + .22*sin(3*phase)
                    + .14*sin(mesh) + .085*sin(mesh*1.012))
                   * min(1, t/.02, (length-t)/.12))
    return out


def render(name, duration, layers, loop=False):
    # Gain-match each recording by RMS before mixing. Overlap the loop's
    # pre-roll into its tail so pitch changes never expose a hard splice.
    x = [0.] * round(duration * RATE)
    for delay, gain, samples in layers:
        energy = sqrt(sum(v*v for v in samples) / len(samples))
        pos = round(delay*RATE)
        assert pos + len(samples) <= len(x)
        for i, v in enumerate(samples):
            x[pos+i] += v * gain / energy
    if loop:
        n = round(.4 * RATE)
        for i in range(n):
            k = .5 * pi * i / n
            x[-n+i] = x[-n+i]*sin(pi/2-k) + x[i]*sin(k)
        x = x[n:]
    x = [tanh(v) for v in x]
    peak = max(map(abs, x))
    out = array("h", (round(v * 23000 / peak) for v in x))
    if loop:
        # Place the boundary at a low-energy section, with a natural
        # adjacent-sample step across the wrap.
        k = min(range(1, RATE//10), key=lambda j: abs(out[j])+abs(out[j-1]))
        out = out[k:] + out[:k]
        assert abs(out[0]-out[-1]) < 150
    else:
        assert abs(out[0]) < 10 and abs(out[-1]) < 10
    assert max(map(abs, out[:RATE//50])) > 1500
    if sys.byteorder != "little":
        out.byteswap()
    with wave.open(str(OUT / (name + ".wav")), "wb") as target:
        target.setparams((1, 2, RATE, 0, "NONE", "NONE"))
        target.writeframes(out.tobytes())


def main():
    bay = "Resources/Flight/BayRattle"
    pump = "Resources/Flight/Compressor"
    air = "Resources/Flight/ThermalVent"
    seal = "Resources/Flight/Sealed"
    render("OxygenLock", .46, [
        (0, .20, layer("Relay", .105, .001, 1.32, 300, 9800, .0006, .015)),
        (.053, .13, layer(seal, .29, .021, 1.18, 95, 6800)),
        (.077, .068, layer(air, .36, 2, 1.4, 1900, 9800, .008, .24)),
    ])
    render("OxygenRelease", .60, [
        (0, .18, layer("Release", .142, .012, .93, 150, 8500, .001, .02)),
        (.021, .13, layer(air, .54, .83, .92, 970, 11300, .009, .43)),
        (.115, .11, layer("Relay", .15, 0, .82, 460, 6200)),
    ])
    render("TrikeStart", .82, [
        (0, .16, layer("Relay", .146, 0, .88, 130, 4000, .001)),
        (.038, .11, layer(pump, .74, 1.84, 1.8, 95, 4700, .015, .44)),
        (.045, .14, rotor(.6, 37, 92)),
    ])
    render("TrikeStop", .98, [
        (0, .15, layer("Release", .18, .01, .73, 100, 3400, .001)),
        (0, .14, rotor(.68, 96, 29)),
        (.08, .08, layer(bay, .87, .58, 1.3, 175, 2700, .03, .46)),
        (.50, .07, layer(seal, .36, .02, .81, 150, 4500)),
    ])
    render("TrikeMotor", 4.4, [
        (0, .115, rotor(4.4, 91, 91)),
        (0, .10, layer(pump, 4.4, .4, 1.14, 75, 2950)),
        (0, .09, layer(bay, 4.4, 1.1, 1.31, 40, 750)),
    ], loop=True)
    render("TrikeLoad", 3.8, [
        (0, .135, layer("Turbine", 3.8, 1.68, 1.9, 175, 3650)),
        (0, .08, layer(air, 3.8, .17, 1.74, 330, 5200)),
        (0, .07, rotor(3.8, 138, 138)),
    ], loop=True)
    render("DriveCrank", 1.18, [
        (0, .22, layer("Relay", .21, 0, .61, 60, 4200, .0006, .04)),
        (.014, .14, layer(bay, .75, .94, .82, 39, 1300, .007, .42)),
        (.053, .14, rotor(.95, 24, 79)),
        (.14, .12, layer("Ignition", .99, .3, 1.22, 85, 3100, .08, .38)),
    ])


if __name__ == "__main__":
    main()
