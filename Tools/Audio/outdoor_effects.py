"""Synthesize stand-ins for the outdoor recordings listed in clips/outdoors.json.

Run with a Python that has numpy, for example Blender's own:
  /Applications/Blender.app/Contents/Resources/5.3/python/bin/python3.13 Tools/Audio/outdoor_effects.py [NAME ...]

Beds are built on a circular time axis, so they loop without a splice. Every
random stream is seeded from the clip's name. The output is reproducible and
adding a clip cannot change another. A final recording replaces a stand-in
under the same name, so pass names here once some recordings are final.
"""

import json
from pathlib import Path
import sys
import wave
import zlib

import numpy as np

HERE = Path(__file__).resolve().parent
AUDIO = HERE.parents[1] / "Assets/Heliopause/Audio"
RATE = 48000


def seeded(name):
    return np.random.default_rng(zlib.crc32(name.encode()))


def band(f, lo, hi, order=2):
    """Magnitude of a band-pass with gentle skirts."""
    f = np.maximum(f, 1e-3)
    return 1 / np.sqrt((1 + (lo / f) ** (2 * order)) * (1 + (f / hi) ** (2 * order)))


def noise(rng, n, shape):
    f = np.fft.rfftfreq(n, 1 / RATE)
    spectrum = (rng.normal(size=f.size) + 1j * rng.normal(size=f.size)) * shape(f)
    spectrum[0] = 0
    x = np.fft.irfft(spectrum, n)
    return x / (np.sqrt(np.mean(x * x)) + 1e-12)


def drift(rng, n, lo, hi, slope=1.0):
    """Zero-mean, unit-variance turbulence between two rates in hertz."""
    return noise(rng, n, lambda f: np.where((f >= lo) & (f <= hi), np.maximum(f, lo) ** -slope, 0))


def filtered(x, shape):
    return np.fft.irfft(np.fft.rfft(x) * shape(np.fft.rfftfreq(x.size, 1 / RATE)), x.size)


def moving(x, response, size=2048):
    """Filter x circularly by response(t, f), a magnitude that changes in time."""
    hop = size // 4
    assert x.size % hop == 0
    window = np.hanning(size + 1)[:-1]
    frames = np.arange(0, x.size, hop)
    at = (frames[:, None] + np.arange(size)) % x.size
    spectrum = np.fft.rfft(x[at] * window, axis=1)
    middle = ((frames + size // 2) % x.size) / x.size
    spectrum *= response(middle[:, None], np.fft.rfftfreq(size, 1 / RATE)[None, :])
    out = np.zeros(x.size)
    np.add.at(out, at, np.fft.irfft(spectrum, size, axis=1) * window)
    return out / 1.5


def track(values, t):
    """Read a circular control signal at fractions of its length."""
    return values[(np.asarray(t) * values.size).astype(int) % values.size]


def tick(rng, seconds, lo, hi, decay, attack=.0004):
    """One contact between small solid things. Broadband, short, never pitched."""
    n = round(seconds * RATE)
    t = np.arange(n) / RATE
    x = rng.normal(size=n) * np.exp(-t / decay) * np.minimum(1, t / attack)
    x = np.fft.irfft(np.fft.rfft(x, 2 * n) * band(np.fft.rfftfreq(2 * n, 1 / RATE), lo, hi), 2 * n)[:n]
    x *= np.minimum(1, (n - np.arange(n)) / (.2 * n))
    return x / (np.sqrt(np.sum(x * x)) + 1e-12)


def bubble(rng, hz, decay, rise=.12):
    """An air bubble closing under a drop rings once and climbs slightly."""
    n = round(min(.12, 6 * decay) * RATE)
    t = np.arange(n) / RATE
    x = np.sin(2 * np.pi * hz * (t + rise * t * t / (2 * decay)) + rng.uniform(0, 6.28))
    x *= np.exp(-t / decay) * np.minimum(1, t / .0006)
    return x / (np.sqrt(np.sum(x * x)) + 1e-12)


def shower(rng, n, rate, kernels, level=None, spread=.8):
    """Scatter grains at random instants on a circle. level(t) sets their local density."""
    total = np.zeros(n)
    count = rng.poisson(rate * n / RATE)
    when = rng.random(count)
    size = rng.lognormal(0, spread, count)
    if level is not None:
        keep = rng.random(count) < track(level, when) / level.max()
        when, size = when[keep], size[keep]
    kind = rng.integers(len(kernels), size=when.size)
    for k, kernel in enumerate(kernels):
        train = np.zeros(n)
        chosen = kind == k
        np.add.at(train, (when[chosen] * n).astype(int),
                  size[chosen] * rng.choice((-1, 1), chosen.sum()))
        total += np.fft.irfft(np.fft.rfft(train) * np.fft.rfft(kernel, n), n)
    return total / (np.sqrt(np.mean(total * total)) + 1e-12)


def gusts(rng, n, depth, slow=.05, fast=1.6):
    """Wind speed over its mean, with most energy in slow eddies.

    Keep the depth shallow. The game raises and lowers each bed with the gust
    that reaches its source, and a second swell in the clip would contradict it.
    """
    v = np.exp(depth * drift(rng, n, slow, fast, .85))
    return v / v.mean()


def length(seconds):
    return round(seconds * RATE / 512) * 512


# ---- wind -------------------------------------------------------------

def air(rng, seconds):
    """Turbulent wind in open country, with nothing for it to move."""
    n = length(seconds)
    speed = gusts(rng, n, .20)
    sides = []
    for side in range(2):
        v = np.roll(speed, side * round(.19 * RATE)) * gusts(rng, n, .10, .3, 4)
        low = noise(rng, n, lambda f: band(f, 32, 105, 1.5)) * v
        mid = noise(rng, n, lambda f: band(f, 95, 420, 1.0)) * v ** 1.6
        high = noise(rng, n, lambda f: band(f, 340, 1500, .8) * np.maximum(f, 300) ** -.5) * v ** 2.5
        sides.append(low + .62 * mid + .20 * high)
    return np.stack(sides, 1)


def rock_wind(rng, seconds):
    """Air drawn over joints and hollows. Broad cavities swell and wander."""
    n = length(seconds)
    speed = gusts(rng, n, .17)
    centres = [(rng.uniform(.8, 1.2) * hz, .14 * drift(rng, n, .05, .5), width)
               for hz, width in ((96, .30), (171, .24), (287, .20), (438, .22))]
    sides = []
    for side in range(2):
        v = np.roll(speed, side * round(.13 * RATE))
        source = noise(rng, n, lambda f: np.maximum(f, 40) ** -.55)

        def cavities(t, f):
            total = .05 * band(f, 60, 700, 1)
            for i, (hz, wander, width) in enumerate(centres):
                c = hz * np.exp(track(wander, t + .003 * side * i)) * track(v, t) ** .16
                total = total + np.exp(-.5 * (np.log(np.maximum(f, 1) / c) / width) ** 2) / (1 + .55 * i)
            return total
        body = moving(source, cavities) * v ** 1.8
        hush = noise(rng, n, lambda f: band(f, 380, 2400, .8)) * v ** 2.4
        sides.append(body / np.std(body) + .10 * hush)
    return np.stack(sides, 1)


def whistle(rng, seconds):
    """Edge tones in a strong wind, breaking up with each lull. Noise-driven, so no steady note."""
    n = length(seconds)
    v = gusts(rng, n, .26, .07, 2.4)
    total = np.zeros((n, 2))
    for hz, pan, width in ((520, .3, .055), (905, .72, .05), (1370, .45, .06), (2150, .6, .08)):
        wander = .13 * drift(rng, n, .06, .9)
        gate = np.maximum(0, v * np.exp(.35 * drift(rng, n, .1, 1.4)) - .55) ** 1.4
        tone = moving(noise(rng, n, lambda f: band(f, 200, 6000, 1)), lambda t, f:
                      np.exp(-.5 * (np.log(np.maximum(f, 1) / (hz * np.exp(track(wander, t)))) / width) ** 2))
        tone = tone / np.std(tone) * gate / (hz / 520) ** .6
        total += tone[:, None] * np.sqrt([1 - pan, pan])
    breath = np.stack([noise(rng, n, lambda f: band(f, 420, 3400, 1)) for _ in range(2)], 1)
    return total + .24 * breath * v[:, None] ** 1.8


# ---- plants -----------------------------------------------------------

def foliage(rng, n, v, rate, lo, hi, decay, grit, wash, power=2.2):
    """Many leaves touching. Rate and brightness follow the gust, as they do in a tree."""
    kernels = [tick(rng, min(.09, 9 * decay), lo * rng.uniform(.75, 1.4), hi * rng.uniform(.6, 1.15),
                    decay * rng.uniform(.6, 1.6)) for _ in range(20)]
    contact = shower(rng, n, rate, kernels, v ** power, .7)
    hiss = moving(noise(rng, n, lambda f: band(f, lo * .8, hi, 1.2)), lambda t, f:
                  band(f, lo * .6, .42 * hi * track(v, t) ** .9, 1))
    return grit * contact * v ** .7 + wash * hiss / np.std(hiss) * v ** power


def canopy(rng, seconds, kind):
    n = length(seconds)
    v = gusts(rng, n, .15, .06, 1.2)
    if kind == "frond":    # Tidewillow. Long soft curtains brushing past each other.
        x = foliage(rng, n, v, 1500, 700, 5200, .0065, .55, .75)
        x += .16 * noise(rng, n, lambda f: band(f, 180, 620, 1.5)) * v ** 1.6
    elif kind == "blade":  # Glass Mangrove. Heavy paddle leaves slapping in tiers.
        x = foliage(rng, n, v, 420, 420, 3900, .0125, .9, .40)
        x += .30 * shower(rng, n, 26, [tick(rng, .11, 210, 1500, .02) for _ in range(12)], v ** 3)
    else:                  # Cairn Pine. Needles do not clap. They sough.
        x = moving(noise(rng, n, lambda f: np.maximum(f, 200) ** -.35), lambda t, f:
                   np.exp(-.5 * (np.log(np.maximum(f, 1) / (1050 * track(v, t) ** .75)) / .62) ** 2)
                   + .16 * band(f, 2400, 7600, 1))
        x = x / np.std(x) * v ** 2 + .10 * shower(rng, n, 1100, [tick(rng, .02, 2600, 9500, .0018)
                                                                 for _ in range(12)], v ** 2)
    return x


def grass(rng, seconds, dry):
    n = length(seconds)
    speed = gusts(rng, n, .13, .07, 1.8)
    sides = []
    for side in range(2):
        v = np.roll(speed, side * round(.11 * RATE)) * gusts(rng, n, .08, .3, 3)
        x = foliage(rng, n, v, 700, 1500, 9200, .0032, .85, .42, 2.4) if dry else \
            foliage(rng, n, v, 1900, 1900, 8200, .0048, .36, .82, 1.9)
        if dry:
            x += .22 * shower(rng, n, 30, [tick(rng, .05, 620, 2700, .009) for _ in range(8)], v ** 2.6)
        sides.append(x)
    return np.stack(sides, 1)


# ---- loose ground -------------------------------------------------------

def streaming(rng, seconds, snow):
    """Grains running along the ground in ribbons. Snow is softer and duller than sand."""
    n = length(seconds)
    speed = gusts(rng, n, .19, .1, 3)
    lo, hi = (900, 5200) if snow else (2400, 12500)
    sides = []
    for side in range(2):
        v = np.roll(speed, side * round(.08 * RATE)) * gusts(rng, n, .13, .5, 6)
        hiss = noise(rng, n, lambda f: band(f, lo, hi, 1.3)) * v ** 2.2
        grains = shower(rng, n, 1200 if snow else 3200,
                        [tick(rng, .008, lo * 1.1, hi, .0012 if snow else .0007) for _ in range(16)], v ** 2.4, 1)
        sides.append(hiss + (.28 if snow else .62) * grains + .22 * noise(rng, n, lambda f: band(f, 130, 520, 1)) * v)
    return np.stack(sides, 1)


# ---- water --------------------------------------------------------------

def surf(rng, seconds):
    """Four uneven breakers, each with a wash draining over stone into the next."""
    n = length(seconds)
    t = np.arange(n) / RATE
    x = .30 * noise(rng, n, lambda f: band(f, 90, 1800, .8) * np.maximum(f, 90) ** -.3)
    for i in range(4):
        at = (i + .22 + rng.uniform(-.13, .13)) * seconds / 4
        size = rng.uniform(.55, 1)
        since = (t - at + seconds / 2) % seconds - seconds / 2
        gather = np.exp(-.5 * (np.minimum(since, 0) / 1.0) ** 2) * np.exp(-np.maximum(since, 0) / .8)
        face = np.clip((since + .35) / .9, 0, 1)
        crash = face * face * (3 - 2 * face) * np.exp(-np.maximum(since - .3, 0) / 1.3)
        wash = np.clip((since - .1) / 1.6, 0, 1) ** 1.5 * np.exp(-np.maximum(since - 1.2, 0) / 1.7)
        x += size * (.50 * gather * noise(rng, n, lambda f: band(f, 48, 240, 1.2))
                     + 1.05 * crash * noise(rng, n, lambda f: band(f, 170, 3000, .8) * np.maximum(f, 170) ** -.2)
                     + .42 * wash * noise(rng, n, lambda f: band(f, 1300, 8500, .9))
                     + .15 * wash * shower(rng, n, 420, [bubble(rng, hz, .006) for hz in rng.uniform(700, 4200, 24)]))
    return x


def lapping(rng, seconds):
    """Small water turning over between stones a pace or two away."""
    n = length(seconds)
    rise = .5 * np.maximum(0, drift(rng, n, .25, 1.6, .4)) + .28
    bubbles = [bubble(rng, hz, rng.uniform(.008, .022)) for hz in np.exp(rng.uniform(np.log(260), np.log(1900), 40))]
    slap = [tick(rng, .12, 240, 1700, .024, .004) for _ in range(10)]
    return (.62 * shower(rng, n, 150, bubbles, rise, .9) + .6 * shower(rng, n, 9, slap, rise ** 1.5, .5)
            + .42 * rise * noise(rng, n, lambda f: band(f, 500, 4200, .9)))


def submerged(rng, seconds):
    n = length(seconds)
    v = gusts(rng, n, .16, .06, .6)
    bubbles = [bubble(rng, hz, .016) for hz in rng.uniform(320, 1300, 24)]
    rare = np.maximum(0, drift(rng, n, .1, .9, .5)) ** 3 + .01
    return np.stack([noise(rng, n, lambda f: band(f, 34, 130, 1.4)) * v
                     + .25 * noise(rng, n, lambda f: band(f, 130, 520, 1.2)) * v
                     + .10 * shower(rng, n, 14, bubbles, rare) for _ in range(2)], 1)


# ---- rain ----------------------------------------------------------------

def rain(rng, seconds, kind):
    n = length(seconds)
    even = gusts(rng, n, .09, .1, 1.5)
    sides = []
    for _ in range(2):
        if kind == "helmet":   # A hard shell a few centimetres from the ears.
            clicks = [tick(rng, .03, rng.uniform(700, 1500), rng.uniform(2600, 5200), rng.uniform(.0022, .0048))
                      for _ in range(24)]
            dull = [tick(rng, .05, 170, 640, .009) for _ in range(10)]
            x = shower(rng, n, 85, clicks, even, .85) + .45 * shower(rng, n, 34, dull, even)
            x += .12 * noise(rng, n, lambda f: band(f, 500, 3200, 1))
        elif kind == "leaf":
            pats = [tick(rng, .05, rng.uniform(420, 900), rng.uniform(2300, 5200), rng.uniform(.005, .011))
                    for _ in range(24)]
            x = shower(rng, n, 210, pats, even, .75) + .50 * noise(rng, n, lambda f: band(f, 900, 6200, 1))
        elif kind == "soil":
            thuds = [tick(rng, .05, rng.uniform(130, 260), rng.uniform(850, 1700), rng.uniform(.006, .013))
                     for _ in range(24)]
            x = shower(rng, n, 230, thuds, even, .7) + .42 * noise(rng, n, lambda f: band(f, 320, 2600, .9))
        elif kind == "rock":
            splats = [tick(rng, .03, rng.uniform(1100, 2300), rng.uniform(6500, 11000), rng.uniform(.002, .006))
                      for _ in range(24)]
            x = shower(rng, n, 330, splats, even, .8) + .55 * noise(rng, n, lambda f: band(f, 1500, 9500, 1))
        else:
            plinks = [bubble(rng, hz, rng.uniform(.0025, .008))
                      for hz in np.exp(rng.uniform(np.log(900), np.log(10500), 60))]
            x = shower(rng, n, 420, plinks, even, .9) + .85 * noise(rng, n, lambda f: band(f, 1300, 8000, 1))
        sides.append(x)
    return np.stack(sides, 1)


# ---- one-shots -------------------------------------------------------------

def still(rng, seconds):
    n = round(seconds * RATE)
    return np.zeros(n), np.arange(n) / RATE


def lay(x, at, piece, gain):
    i = round(at * RATE)
    piece = piece[:max(0, x.size - i)]
    x[i:i + piece.size] += gain * piece


def burst(rng, n, lo, hi, order=1.2):
    return noise(rng, n, lambda f: band(f, lo, hi, order))


def swell(t, rise, fall, at=0):
    s = np.maximum(0, t - at)
    return (1 - np.exp(-s / rise)) * np.exp(-s / fall)


def thump(rng, n, t, hz, decay):
    """Weight arriving. A falling pressure pulse with no sustained note."""
    phase = 2 * np.pi * hz * (t - .35 * decay * (1 - np.exp(-t / decay)))
    return np.sin(phase) * np.exp(-t / decay) * np.minimum(1, t / .003) + \
        .5 * burst(rng, n, 40, 2.6 * hz) * np.exp(-t / (.8 * decay))


def crunch(rng, x, at, span, count, lo, hi, decay, gain, skew=1.6):
    """Grains yielding under a load, most of them early in the roll of the boot."""
    for when in at + span * rng.random(count) ** skew:
        lay(x, when, tick(rng, min(.06, 8 * decay), lo * rng.uniform(.7, 1.5), hi * rng.uniform(.6, 1.1),
                          decay * rng.uniform(.6, 1.6)), gain * rng.lognormal(0, .55))


def boot(rng, surface):
    x, t = still(rng, .46)
    n = x.size
    roll = rng.uniform(.105, .135)
    if surface == "Soil":
        x += .85 * thump(rng, n, t, rng.uniform(62, 78), .042)
        x += .34 * burst(rng, n, 170, 1300) * swell(t, .004, .045)
        crunch(rng, x, .004, .17, 60, 420, 3000, .004, 2.2)
        x += .16 * burst(rng, n, 240, 1900) * swell(t, .012, .05, roll)
    elif surface == "Mud":
        x += .8 * thump(rng, n, t, rng.uniform(56, 68), .05)
        centre = rng.uniform(.9, 1.15)
        x += .55 * burst(rng, n, 150, 900 * centre) * swell(t, .009, .06)
        for i in range(16):
            lay(x, .02 + .28 * rng.random(), bubble(rng, rng.uniform(210, 950), rng.uniform(.006, .02), .5),
                5 * rng.uniform(.3, 1))
        x += .40 * burst(rng, n, 420, 2300 * centre) * swell(t, .02, .045, roll + .05)
    elif surface == "Rock":
        lay(x, .001, tick(rng, .05, 900, 4600, .0045), 11)
        lay(x, .003, tick(rng, .09, 210, 1100, .012), 11)
        x += .5 * thump(rng, n, t, rng.uniform(96, 118), .022)
        lay(x, roll, tick(rng, .05, 600, 3300, .006), 5)
        crunch(rng, x, .01, .19, 16, 2100, 8800, .0018, 1.6)
    elif surface == "Snow":
        x += .55 * thump(rng, n, t, rng.uniform(58, 70), .05)
        crunch(rng, x, .002, .25, 170, 700, 4200, .0042, 1.9, 1.15)
        squeak = moving(noise(rng, length(.6), lambda f: band(f, 400, 3000, 1)), lambda u, f:
                        np.exp(-.5 * (np.log(np.maximum(f, 1) / (820 + 700 * u)) / .11) ** 2), 1024)[:n]
        x += .20 * squeak / np.std(squeak) * swell(t, .03, .06, .03)
    else:
        x += .55 * thump(rng, n, t, rng.uniform(66, 82), .035)
        x += .95 * burst(rng, n, 330, 5200, .9) * swell(t, .006, .055)
        x += .35 * burst(rng, n, 1800, 9000) * swell(t, .03, .08, .04)
        for i in range(34):
            lay(x, .03 + .36 * rng.random() ** 1.3, bubble(rng, np.exp(rng.uniform(6.2, 8.3)), rng.uniform(.003, .012)),
                3.4 * rng.uniform(.2, 1))
    return x


def scuff(rng, surface):
    x, t = still(rng, .30)
    n = x.size
    sweep = np.sin(np.pi * np.clip(t / rng.uniform(.17, .25), 0, 1)) ** 1.5
    lo, hi = {"Loose": (650, 5600), "Grass": (1700, 8200), "Hard": (1100, 7200),
              "Snow": (700, 4000), "Wet": (380, 4300)}[surface]
    x += burst(rng, n, lo, hi) * sweep * (1 + .35 * drift(rng, n, 18, 90, .3))
    if surface in ("Loose", "Snow"):
        crunch(rng, x, .01, .22, 60 if surface == "Loose" else 110, lo, hi, .0025, 3.2, 1)
    if surface == "Wet":
        for i in range(16):
            lay(x, .02 + .24 * rng.random(), bubble(rng, rng.uniform(500, 2600), .007), 5 * rng.random())
    return x


def suit(rng):
    """Layered pressure fabric at the hip and knee, heard from inside it."""
    x, t = still(rng, .52)
    n = x.size
    for at, gain in ((rng.uniform(.01, .05), 1), (rng.uniform(.19, .27), .62)):
        width = rng.uniform(.10, .16)
        fold = np.sin(np.pi * np.clip((t - at) / width, 0, 1)) ** 1.3
        x += gain * fold * burst(rng, n, 420, 3600) * (1 + .5 * drift(rng, n, 14, 70, .3))
        crunch(rng, x, at, width, 14, 900, 4800, .003, 2.6 * gain, 1)
    if rng.random() < .5:
        lay(x, rng.uniform(.12, .3), tick(rng, .04, 1500, 5200, .004), 2.6)
    return x


def tread(rng, surface):
    """A quarter tonne of grazer setting down one foot."""
    x, t = still(rng, .55)
    n = x.size
    if surface == "Soft":
        x += 1.1 * thump(rng, n, t, rng.uniform(42, 56), .07) + .34 * burst(rng, n, 120, 900) * swell(t, .006, .06)
        crunch(rng, x, .01, .2, 40, 500, 3000, .005, 1.6)
    elif surface == "Hard":
        x += .7 * thump(rng, n, t, rng.uniform(66, 84), .04)
        lay(x, .002, tick(rng, .08, 420, 2400, .010), 15)
        lay(x, .002 + rng.uniform(.018, .034), tick(rng, .06, 600, 3000, .007), 8)
        crunch(rng, x, .02, .2, 18, 1200, 6000, .0025, 2)
    elif surface == "Wet":
        x += .9 * thump(rng, n, t, rng.uniform(44, 56), .06) + .7 * burst(rng, n, 240, 3000, .9) * swell(t, .008, .07)
        for i in range(24):
            lay(x, .03 + .35 * rng.random(), bubble(rng, np.exp(rng.uniform(5.6, 7.7)), rng.uniform(.005, .018)),
                4 * rng.random())
    elif surface == "Snow":
        x += .9 * thump(rng, n, t, rng.uniform(40, 52), .07)
        crunch(rng, x, .004, .3, 190, 480, 2900, .0055, 1.9, 1.1)
    else:  # A hunter's pad. Almost all weight, very little contact noise.
        x += thump(rng, n, t, rng.uniform(48, 62), .055) + .16 * burst(rng, n, 260, 1500) * swell(t, .014, .05)
        crunch(rng, x, .02, .14, 12, 900, 4200, .003, .7)
    return x


def ice(rng):
    """A kilometre of sheet ice letting go far away. High frequencies arrive first."""
    x, t = still(rng, 5)
    n = x.size
    for i in range(rng.integers(2, 5)):
        at = rng.uniform(.05, 1.9)
        hz, fall, last = rng.uniform(150, 260), rng.uniform(.35, .6), rng.uniform(.5, 1.1)
        s = np.maximum(0, t - at)
        phase = 2 * np.pi * np.cumsum(hz * (1 - fall * (1 - np.exp(-s / last))) *
                                      (1 + .03 * drift(rng, n, 3, 30, .4))) / RATE
        slip = np.maximum(0, 1 + .9 * drift(rng, n, 9, 60, .3))
        x += swell(t, .05, last * .7, at) * slip * (np.sin(phase) + .4 * np.sin(2.31 * phase)) * rng.uniform(.4, 1)
    for i in range(rng.integers(1, 4)):
        at = rng.uniform(.05, 1.6)
        s = np.maximum(0, t - at)
        zing = np.sin(2 * np.pi * (320 * s + 460 * .06 * (1 - np.exp(-s / .06)) * 6))
        x += rng.uniform(.4, .9) * swell(t, .001, .10, at) * (zing + .5 * burst(rng, n, 300, 2600))
    tail = rng.normal(size=round(2.6 * RATE)) * np.exp(-np.arange(round(2.6 * RATE)) / (.62 * RATE))
    size = 2 * n
    wet = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(tail, size), size)[:n]
    x = .5 * x / np.std(x) + .85 * wet / np.std(wet)
    return np.pad(filtered(np.pad(x, (0, n)), lambda f: band(f, 60, 1100, 1))[:n], 0)


# ---- further takes of the recorded calls --------------------------------

def recorded(name):
    with wave.open(str(AUDIO / f"Resources/Fauna/{name}.wav")) as source:
        x = np.frombuffer(source.readframes(source.getnframes()), "<i2").astype(float) / 32768
        x = x.reshape(-1, source.getnchannels()).mean(1)
        return x, source.getframerate()


def retake(rng, name):
    """The same animal calling again, phrased differently. Returns the take and the peak that matches its loudness."""
    x, rate = recorded(name)
    if name.endswith("Graze"):
        # Feeding is a chain of separate bites. Cut in its quietest gaps and
        # play the bites in another order.
        loud = np.convolve(np.abs(x), np.ones(rate // 25) / (rate // 25), "same")
        marks = [0]
        for k in range(1, 5):
            centre = k * x.size // 5
            reach = x.size // 14
            marks.append(centre - reach + int(np.argmin(loud[centre - reach:centre + reach])))
        marks.append(x.size)
        pieces = [x[a:b] for a, b in zip(marks, marks[1:])]
        fade = rate // 100
        joined = np.zeros(x.size + fade)
        at = 0
        for k in rng.permutation(len(pieces)):
            piece = pieces[k].copy()
            ramp = np.linspace(0, 1, min(fade, piece.size // 2))
            piece[:ramp.size] *= ramp
            piece[piece.size - ramp.size:] *= ramp[::-1]
            joined[at:at + piece.size] += piece
            at += piece.size
        x = joined[:x.size]
    n = x.size
    # A slow pitch contour with its own mean moves every formant together,
    # which reads as effort. Stay within about a tone and a half.
    points = np.interp(np.linspace(0, 5, n), np.arange(6), rng.normal(0, .035, 6))
    pace = np.exp(rng.choice((-1, 1)) * rng.uniform(.035, .10) + points)
    at = np.cumsum(pace)
    size = round(n * RATE / rate / pace.mean())
    source = np.interp(np.linspace(0, n - 1, size), np.arange(n), at / at[-1] * (n - 1))
    y = np.interp(source, np.arange(n), x)
    tilt = rng.uniform(-.28, .28)
    y = filtered(np.pad(y, (0, y.size)), lambda f: (np.maximum(f, 80) / 1000) ** tilt)[:y.size]
    return y, 20 * np.log10(min(.89, np.abs(y).max() * np.std(x) / np.std(y)))


CALLS = ("Rest", "Graze", "Care", "Alarm")
RECIPES = {
    "Resources/Storm/Air": lambda r, s: air(r, s),
    "Resources/Outdoors/RockWind": lambda r, s: rock_wind(r, s),
    "Resources/Outdoors/Whistle": lambda r, s: whistle(r, s),
    "Resources/Outdoors/CanopyFrond": lambda r, s: canopy(r, s, "frond"),
    "Resources/Outdoors/CanopyBlade": lambda r, s: canopy(r, s, "blade"),
    "Resources/Outdoors/CanopyNeedle": lambda r, s: canopy(r, s, "needle"),
    "Resources/Outdoors/Sedge": lambda r, s: grass(r, s, False),
    "Resources/Outdoors/Reed": lambda r, s: grass(r, s, True),
    "Resources/Outdoors/Sand": lambda r, s: streaming(r, s, False),
    "Resources/Outdoors/Snow": lambda r, s: streaming(r, s, True),
    "Resources/Outdoors/Surf": lambda r, s: surf(r, s),
    "Resources/Outdoors/Lapping": lambda r, s: lapping(r, s),
    "Resources/Outdoors/Submerged": lambda r, s: submerged(r, s),
    "Resources/Outdoors/RainHelmet": lambda r, s: rain(r, s, "helmet"),
    "Resources/Outdoors/RainLeaf": lambda r, s: rain(r, s, "leaf"),
    "Resources/Outdoors/RainSoil": lambda r, s: rain(r, s, "soil"),
    "Resources/Outdoors/RainRock": lambda r, s: rain(r, s, "rock"),
    "Resources/Outdoors/RainWater": lambda r, s: rain(r, s, "water"),
    "Resources/Outdoors/Ice": lambda r, s: ice(r),
    "Resources/Footsteps/Suit": lambda r, s: suit(r),
    **{"Resources/Footsteps/" + k: lambda r, s, k=k: boot(r, k)
       for k in ("Soil", "Mud", "Rock", "Snow", "Shallow")},
    **{"Resources/Footsteps/Scuff" + k: lambda r, s, k=k: scuff(r, k) for k in ("Loose", "Grass", "Hard", "Snow", "Wet")},
    **{"Resources/Fauna/Tread" + k: lambda r, s, k=k: tread(r, k) for k in ("Soft", "Hard", "Wet", "Snow")},
    "Resources/Fauna/Pad": lambda r, s: tread(r, "Pad"),
}


def finish(name, x, loop, peak):
    x = x if x.ndim == 2 else x[:, None]
    x = x - x.mean(0)
    # Round off rare coincidences of grains, so one spike does not set the
    # loudness of a whole clip.
    limit = (5 if loop else 9) * np.sqrt(np.mean(x * x))
    x = np.tanh(x / limit) * limit
    if not loop:
        lead, tail = round(.0012 * RATE), round(.03 * RATE)
        x = x.copy()
        x[:lead] *= np.linspace(0, 1, lead)[:, None]
        x[-tail:] *= np.cos(np.linspace(0, np.pi / 2, tail))[:, None] ** 2
        # The edges taper towards zero, so remove what they left of the mean
        # with the same taper instead of a step.
        w = np.hanning(x.shape[0])[:, None]
        x -= w * x.sum(0) / w.sum()
    x = x * 10 ** (peak / 20) / np.abs(x).max()
    if loop:
        step = np.abs(np.diff(x, axis=0))
        assert np.all(np.abs(x[0] - x[-1]) <= step.max(0)), f"{name} does not close"
    assert abs(x.mean()) < 1e-4, f"{name} has an offset"
    data = np.round(x * 32767).astype("<i2")
    path = AUDIO / (name + ".wav")
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as target:
        target.setparams((data.shape[1], 2, RATE, 0, "NONE", "NONE"))
        target.writeframes(data.tobytes())


def main(wanted):
    for clip in json.loads((HERE / "clips/outdoors.json").read_text()):
        name = clip["file"].removesuffix(".wav")
        for take in range(1, clip["variants"] + 1):
            full = name + (str(take) if clip["variants"] > 1 else "")
            stem = Path(full).name
            if wanted and stem not in wanted:
                continue
            if name in RECIPES:
                assert not clip["loop"] or clip["seconds"] >= 12
                x, peak = RECIPES[name](seeded(full), clip["seconds"]), clip["peakDb"]
            elif stem[:-1].endswith(CALLS):
                x, peak = retake(seeded(full), stem[:-1])
            else:
                continue  # Already a recording. The manifest only asks for a better one.
            finish(full, x, clip["loop"], peak)
            print(full, x.shape)


if __name__ == "__main__":
    main(set(sys.argv[1:]))
