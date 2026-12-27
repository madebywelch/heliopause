"""Synthesise stand-ins for the ship, trike and suit recordings.

clips/ship.json describes every recording. This renders a stand-in for each
entry with a recipe below, so the mix can run before final recordings exist.
Running it again overwrites them. Requires numpy. Name files to render a few.

    python3 Tools/Audio/ship_voices.py [name ...]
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
LOOP = 13  # Long enough to hide the seam, short enough for the repository.
TAU = 2 * np.pi


class Synth:
    """Everything is circular over n samples, so a loop has no seam."""

    def __init__(self, name, seconds):
        self.rng = np.random.default_rng(zlib.crc32(name.encode()))
        self.n = round(seconds * RATE)
        self.t = np.arange(self.n) / RATE
        self.hz = np.fft.rfftfreq(self.n, 1 / RATE)

    def noise(self, *curve):
        """Gaussian noise with unit RMS along a (Hz, dB) curve."""
        f, db = np.array(curve, float).T
        gain = 10 ** (np.interp(np.log(np.maximum(self.hz, 1)), np.log(f), db) / 20)
        gain[self.hz < 12] = 0
        return self.unit(np.fft.irfft(np.fft.rfft(self.rng.standard_normal(self.n)) * gain, self.n))

    @staticmethod
    def unit(x):
        return x / max(1e-9, np.sqrt(np.mean(x * x)))

    def drift(self, hz, depth):
        """A slow random gain around one, repeating only with the loop."""
        spectrum = np.fft.rfft(self.rng.standard_normal(self.n)) * np.exp(-(self.hz / hz) ** 2)
        spectrum[0] = 0
        return np.exp(depth * self.unit(np.fft.irfft(spectrum, self.n)))

    def line(self, hz, width=.6, gain=1):
        """A machine tone. Real shafts wander, so it is a narrow band."""
        # Two slow quadrature noises give the line its finite width.
        a, b = (np.log(self.drift(width, 1)) for _ in range(2))
        cycles = round(hz * self.n / RATE)
        phase = TAU * cycles * np.arange(self.n) / self.n + self.rng.uniform(0, TAU)
        # A slow wander must stay shallow or the hum seems to cut out.
        depth = min(.5, .12 + .06 * width)
        return gain * ((1 - .5 * depth + depth * a) * np.cos(phase) + depth * b * np.sin(phase))

    def filter(self, x, *curve):
        f, db = np.array(curve, float).T
        gain = 10 ** (np.interp(np.log(np.maximum(self.hz, 1)), np.log(f), db) / 20)
        return np.fft.irfft(np.fft.rfft(x) * gain, self.n)

    def ring(self, modes, length, bright=1):
        """One struck object. modes is (Hz, decay seconds, gain)."""
        t = np.arange(round(length * RATE)) / RATE
        out = np.zeros(len(t))
        for hz, decay, gain in modes:
            hz *= self.rng.uniform(.985, 1.015)
            out += gain * np.sin(TAU * hz * t + self.rng.uniform(0, .5)) * np.exp(-t / decay)
        tip = self.rng.standard_normal(len(t)) * np.exp(-t / (.0011 / bright))
        return (out + .35 * tip) * np.minimum(1, t / .0003)

    def add(self, out, x, at, gain=1):
        """Mix a strike in, wrapping at the end so loops stay seamless."""
        i = (round(at * RATE) + np.arange(len(x))) % self.n
        np.add.at(out, i, gain * x)

    def scatter(self, rate, make, spread=1.0, kinds=24):
        """Random strikes at a mean rate. Sizes follow a long tail."""
        out = np.zeros(self.n)
        bank = [make() for _ in range(kinds)]
        for _ in range(self.rng.poisson(rate * self.n / RATE)):
            size = np.exp(spread * self.rng.standard_normal())
            self.add(out, bank[self.rng.integers(kinds)], self.rng.uniform(0, self.n / RATE), min(size, 6))
        return self.unit(out)

    def swell(self, *points):
        """A smooth envelope through (seconds, level)."""
        t, v = np.array(points, float).T
        x = np.interp(self.t, t, v)
        k = np.hanning(961)
        return np.convolve(np.pad(x, 480, "edge"), k / k.sum(), "valid")[:self.n]


def pick(name, *options):
    """The take number at the end of a name selects its variation."""
    return options[(int(name[-1]) - 1) % len(options)] if name[-1].isdigit() else options[0]


def recording(name):
    with wave.open(str(AUDIO / (name + ".wav"))) as source:
        data = np.frombuffer(source.readframes(source.getnframes()), "<i2") / 32768
        return data.reshape(-1, source.getnchannels()).mean(1), source.getframerate()


def varied(name, seconds, origin, speed, tilt, cloth=0):
    """Another take from the game's own recording: speed, balance and timing."""
    s = Synth(name, seconds)
    x, rate = recording(origin)
    position = np.arange(int(len(x) / speed * RATE / rate)) * speed * rate / RATE
    # Timing inside the action drifts by a few hundredths, as hands do.
    sway = .012 * rate * np.sin(TAU * position / len(x) * s.rng.uniform(.6, 1.1)) ** 2
    y = np.interp(position + sway, np.arange(len(x)), x)[:s.n]
    out = np.zeros(s.n)
    out[:len(y)] = y
    out = s.filter(out, (40, 0), (400, 0), (3000, tilt), (16000, 1.5 * tilt))
    if cloth:
        rub = s.noise((200, -12), (900, 0), (4000, -6), (14000, -30)) * s.drift(9, .7)
        out += cloth * np.sqrt(np.mean(out ** 2)) * rub * s.swell((0, 0), (.12, 1), (.6 * seconds, .5), (seconds, 0))
    return out * s.swell((0, 1), (seconds - .04, 1), (seconds, 0))


# Compartment beds, left and right decorrelated.

def room(s, name):
    def side():
        if name == "RoomDeck":
            return s.noise((20, -8), (90, 0), (300, -7), (1200, -17), (3500, -19), (9000, -34), (20000, -60)) + .10 * s.line(2310, 14)
        if name == "RoomCabin":
            return s.noise((20, -6), (70, 0), (180, -4), (500, -17), (1500, -34), (6000, -58), (20000, -80))
        if name == "RoomWet":
            hollow = s.noise((60, -20), (165, -3), (185, 2), (240, -9), (330, 0), (420, -11), (690, -7), (1200, -18), (4000, -31), (20000, -70))
            return hollow * s.drift(.5, .08)
        if name == "RoomEngineering":
            fluid = s.noise((25, -8), (60, 0), (140, -2), (420, -7), (1400, -13), (5000, -27), (20000, -60))
            return fluid * s.drift(2.5, .09) + .5 * s.line(59, 1.2) + .3 * s.line(118, 1.8) + .12 * s.line(237, 2.6)
        drone = s.noise((18, -4), (43, 3), (52, -3), (61, 2), (95, -4), (190, -12), (600, -22), (900, -21), (1500, -27), (5000, -48), (20000, -80))
        return drone * s.drift(.25, .12)
    return np.stack([side(), side()], 1)


def vent(s, name):
    if name == "VentSupply":
        x = s.noise((60, -26), (160, -8), (320, 0), (900, -3), (2200, -9), (6000, -21), (14000, -38), (20000, -55))
        return x * s.drift(1.6, .10) * s.drift(14, .06)
    x = s.noise((60, -24), (240, -4), (380, 1), (520, -6), (1500, -10), (1900, -4), (2300, -12), (7000, -28), (20000, -60))
    return x * s.drift(3, .14)


def fridge(s, name):
    hum = sum(s.line(hz, .5, g) for hz, g in ((49, 1), (98, .8), (147, .34), (196, .22), (294, .10)))
    trickle = s.scatter(3, lambda: s.ring([(s.rng.uniform(350, 1100), .018, 1)], .08, .3), .5)
    return hum * s.drift(.4, .05) + .55 * s.noise((60, -4), (200, 0), (600, -10), (2500, -30), (20000, -70)) + .10 * trickle * s.drift(.3, .9)


def electronics(s, name):
    air = s.noise((150, -24), (700, -8), (2200, 0), (4500, -3), (9000, -14), (20000, -40))
    fans = s.line(436, 5, .16) + s.line(457, 5, .13) + s.line(1310, 12, .10)
    return air * s.drift(5, .06) + fans + .07 * s.line(7650, 40) * s.drift(2, .5)


def ballast(s, name):
    buzz = sum(s.line(100 * k, .35 + .1 * k, 1 / k ** .8) for k in (1, 2, 3, 4, 6, 8))
    return buzz * s.drift(.7, .10) + 1.1 * s.noise((100, -16), (1500, -6), (4000, 0), (9000, -10), (20000, -40))


def reactor(s, name):
    tones = sum(s.line(hz, w, g) for hz, w, g in ((37, .8, 1), (39.4, .6, .7), (55, .9, .8), (74, 1.3, .45), (111, 2, .30), (166, 3, .14), (483, 12, .05)))
    steam = s.noise((25, -3), (60, 0), (150, -6), (500, -16), (2500, -28), (9000, -46), (20000, -70))
    return tones * s.drift(.35, .12) + 1.1 * steam * s.drift(1.4, .08)


def pump(s, name):
    flow = s.noise((60, -14), (180, -3), (500, 0), (1300, -4), (3200, -13), (9000, -30), (20000, -60))
    throb = s.line(93, 2.2, .5) + s.line(186, 3.5, .30) + s.line(279, 5, .14)
    return flow * s.drift(6, .13) * s.drift(.8, .06) + throb


def tap(s, name):
    def bubble():
        t = np.arange(round(.05 * RATE)) / RATE
        hz = np.exp(s.rng.uniform(np.log(450), np.log(3600)))
        return np.sin(TAU * hz * (t + 2.2 * t * t)) * np.exp(-t * hz / 14) * np.minimum(1, t / .0008)
    spray = s.noise((150, -26), (700, -8), (2500, 0), (6000, -2), (11000, -9), (20000, -30))
    basin = s.noise((180, -14), (420, 0), (560, -8), (1100, -14), (20000, -60))
    return .8 * spray * s.drift(9, .10) + 1.0 * s.scatter(150, bubble, .7, 60) + .30 * basin * s.drift(4, .25)


def rain(s, name):
    if name == "RainGlass":
        def drop():
            low = s.rng.uniform(280, 520)
            return s.ring([(low, .012, 1), (low * 2.7, .007, .55), (s.rng.uniform(1700, 3900), .004, .30)], .06, .7)
        bed = s.noise((90, -16), (400, -3), (1500, 0), (4000, -7), (9000, -20), (20000, -45))
        return s.scatter(230, drop, .75, 60) + .62 * bed * s.drift(1.1, .12)

    def drop():
        low = s.rng.uniform(150, 330)
        return s.ring([(low, .038, 1), (low * 2.32, .024, .6), (low * 4.1, .013, .35), (s.rng.uniform(1500, 2600), .006, .16)], .16, .8)
    bed = s.noise((50, -9), (130, 0), (420, -3), (1500, -10), (4000, -19), (20000, -50))
    return s.scatter(170, drop, .7, 60) + .7 * bed * s.drift(1.1, .12)


def idle(s, name):
    rotor = sum(s.line(hz, w, g) for hz, w, g in ((213, 1.6, 1), (331, 2.1, .6), (428, 3, .5), (647, 4, .40), (1263, 9, .30), (1911, 16, .17), (3040, 28, .08)))
    air = s.noise((60, -14), (300, -4), (1200, 0), (3500, -4), (9000, -16), (20000, -45))
    return rotor * s.drift(1.2, .09) + 1.4 * air * s.drift(3, .07)


def intake(s, name):
    rush = s.noise((40, -16), (140, -4), (420, -2), (860, 3), (1200, -1), (2600, -6), (7000, -17), (20000, -45))
    return rush * s.drift(2, .10) * s.drift(17, .12)


def combustion(s, name):
    roar = s.noise((16, -5), (45, 0), (110, 0), (260, -5), (700, -12), (2000, -20), (6000, -32), (20000, -60))
    # Shock crackle: steep one-sided steps inside the turbulence.
    crack = s.scatter(70, lambda: s.filter_step(), .8, 40)
    return roar * s.drift(11, .20) * s.drift(1.5, .10) + .34 * crack * s.drift(5, .5)


def frame(s, name):
    deep = s.noise((14, -14), (28, 0), (33, 5), (40, -2), (48, 4), (58, -3), (69, 2), (104, -2), (170, -13), (420, -26), (2000, -52), (20000, -80))
    shake = s.noise((150, -30), (420, -4), (640, 0), (800, -8), (2200, -26), (20000, -70))
    return deep * s.drift(3.5, .16) + .15 * shake * s.drift(9, .7)


def _step(self):
    t = np.arange(round(.02 * RATE)) / RATE
    x = np.exp(-t / self.rng.uniform(.0008, .003)) - .35 * np.exp(-t / .006)
    return x * np.minimum(1, t / .0002)


Synth.filter_step = _step


# Structure.

def tick(s, name):
    out = np.zeros(s.n)
    dull, count = pick(name, (.3, 1), (0, 1), (.2, 2), (1.1, 1), (.15, 1), (.5, 1))
    pitch = pick(name, 1, 1.45, 1.1, .62, 1.2, .8)
    long = pick(name, 1, .8, .9, .8, 2.0, .7)
    for k in range(count):
        modes = [(hz * pitch, d * long, g) for hz, d, g in ((1480, .030, .7), (2350, .022, 1), (3910, .013, .6), (5630, .008, .35), (7420, .005, .2))]
        s.add(out, s.ring(modes, .4), .02 + k * .115, 1 - .45 * k)
        s.add(out, s.ring([(236 * pitch, .026, dull), (391 * pitch, .017, .6 * dull)], .3, .5), .02 + k * .115)
    return out


def creak(s, name):
    """Stick and slip. Each release rings the panel, faster as it lets go."""
    out = np.zeros(s.n)
    base, length, fast = pick(name, (118, 1.9, 60), (205, 1.1, 95), (92, 2.4, 48), (150, 1.7, 75), (176, .9, 120))
    gaps = pick(name, 0, 0, 0, 1, 0)
    at = .06
    while at < .06 + length:
        u = (at - .06) / length
        rate = fast * (.55 + .9 * np.sin(np.pi * u) ** 1.4) * s.rng.uniform(.55, 1.5)
        level = np.sin(np.pi * min(1, u * 1.02)) ** .8 * s.rng.uniform(.35, 1)
        if not (gaps and .42 < u < .60):
            bend = 1 + .16 * np.sin(np.pi * u)
            modes = [(base * bend, .030, 1), (base * 2.41 * bend, .020, .8), (base * 4.3 * bend, .012, .55), (base * 7.9, .007, .30), (base * 13, .004, .13)]
            s.add(out, s.ring(modes, .15, .5), at, level)
        at += 1 / rate
    return out + .06 * np.max(np.abs(out)) * s.noise((60, -6), (200, 0), (700, -12), (3000, -30), (20000, -60)) * s.swell((0, 0), (.2, 1), (length, 1), (length + .3, 0))


def thunk(s, out, at, hz, gain=1, ring=1):
    s.add(out, s.ring([(hz, .075, 1), (hz * 1.63, .052, .7), (hz * 2.74, .04 * ring, .5), (hz * 5.1, .028 * ring, .3), (hz * 9.7, .016 * ring, .16)], .8, .8), at, gain)


def settle(s, name):
    out = np.zeros(s.n)
    hiss, first = pick(name, (1.5, 1), (2.3, .65), (1.2, 1.35))
    gas = s.noise((200, -16), (900, -3), (2600, 0), (6000, -6), (14000, -22), (20000, -40))
    out += .30 * gas * s.drift(7, .16) * s.swell((0, 0), (.09, 1), (.5 * hiss, .55), (hiss, .1), (hiss + .7, 0))
    for at, hz, g in ((.05, 62, first), (.34, 74, .6), (.95, 55, .42), (1.7, 81, .22)):
        thunk(s, out, at + s.rng.uniform(-.03, .06), hz, 1.3 * g, .8)
    grind = s.noise((90, -8), (260, 0), (800, -7), (2400, -16), (20000, -60)) * s.drift(26, .6)
    return out + .26 * grind * s.swell((0, 0), (.1, 1), (.7, .4), (1.4, 0))


def latch(s, name):
    out = np.zeros(s.n)
    hz, gap = pick(name, (128, .05), (141, .10), (103, .06))
    s.add(out, s.ring([(hz * 6.3, .02, 1), (hz * 11, .012, .6)], .2), .02, .5)
    thunk(s, out, .02 + gap, hz, 1.2, 1.4)
    return out


def thruster(s, name):
    hold, level, low = pick(name, (.12, 1, 74), (.25, 1, 66), (.10, .9, 82), (.16, .7, 58))
    out = np.zeros(s.n)
    s.add(out, s.ring([(1750, .007, .8), (3120, .005, .6), (610, .014, .6)], .1), .01, 1.1 if name.endswith("3") else .7)
    gas = s.noise((40, -8), (110, 0), (420, -4), (1500, -9), (5000, -19), (20000, -45))
    out += .8 * level * gas * s.swell((0, 0), (.022, 1), (hold, .75), (hold + .09, .08), (hold + .3, 0))
    s.add(out, s.ring([(low, .085, 1), (low * 2.1, .05, .5)], .6, .2), .015, 1.3 * level)
    return out


# Doors, stairs and ramp.

def drive(s, *points, hz=130, air=.5):
    """An electric or hydraulic actuator following a speed profile."""
    speed = s.swell(*points)
    phase = TAU * np.cumsum(speed * hz * s.drift(5, .012)) / RATE
    gear = sum(g * np.sin(k * phase + s.rng.uniform(0, TAU)) for k, g in ((1, .6), (2.02, .35), (5.03, .30), (7.96, .16), (11.1, .08)))
    whir = s.noise((90, -12), (320, 0), (1100, -4), (3200, -13), (20000, -50)) * s.drift(18, .25)
    return speed * (.55 * gear + air * whir)


def leaf(s, name):
    opening = "Open" in name
    slow = pick(name, 1, 1.12, 1)
    seal = pick(name, .5, .45, .85)
    run = .80 * slow
    out = drive(s, (0, 0), (.05, 0), (.17, 1), (run - .16, .92), (run, .06), (run + .06, 0), hz=pick(name, 122, 108, 128), air=.62)
    gas = s.noise((300, -14), (1400, -2), (3600, 0), (8000, -8), (20000, -36))
    rollers = s.scatter(42, lambda: s.ring([(420, .012, 1), (980, .007, .5)], .06, .5), .5)
    out += .16 * rollers * s.swell((0, 0), (.16, 1), (run - .1, .9), (run, 0))
    if opening:
        out += 1.1 * seal * gas * s.swell((0, 0), (.02, 1), (.10, .3), (.24, 0))
        thunk(s, out, run, 118, .9, .35)
    else:
        thunk(s, out, run, 104, 1.6, .45)
        s.add(out, s.ring([(1320, .014, 1), (2480, .008, .6)], .1), run + .055, .55)
        out += .7 * seal * gas * s.swell((0, 0), (run, 0), (run + .02, 1), (run + .16, 0))
    return out


def ramp(s, name):
    up = name == "RampUp"
    stroke = (0, 0), (.12, 0), (.45, .75), (2.2, 1), (3.7, .9), (4.35, .3), (4.55, 0)
    pump_line = drive(s, *stroke, hz=64 if up else 55, air=.9)
    slab = s.noise((22, -4), (48, 0), (130, -3), (380, -12), (1200, -26), (20000, -70)) * s.drift(4, .22)
    scrape = s.noise((180, -10), (560, 0), (1500, -3), (3600, -10), (20000, -45)) * s.drift(30, .7)
    slides = ((.35, 0), (.6, 1), (1.9, .8), (2.2, 0)) if up else ((2.2, 0), (2.5, .9), (3.9, .7), (4.2, 0))
    out = pump_line + 1.2 * slab * s.swell(*stroke) + .32 * scrape * s.swell((0, 0), *slides)
    for i in range(4):
        thunk(s, out, (.42 if up else 2.35) + .43 * i, 88 + 9 * i, .8, .9)
    if not up:
        thunk(s, out, .06, 96, 1.5, 1.2)
    return out


def lock(s, name):
    out = np.zeros(s.n)
    gap, hz = pick(name, (.13, 74), (.24, 78), (.15, 61))
    thunk(s, out, .02, hz * 1.15, 1, 1.6)
    thunk(s, out, .02 + gap, hz, 1.35, 1.9)
    return out + .02 * s.noise((60, -3), (180, 0), (900, -16), (20000, -70)) * s.swell((0, 0), (.05, 1), (.9, 0), (1.6, 0))


def thud(s, name):
    """A tonne of plate settling on earth. No ring, since the ground holds it."""
    hz, give = pick(name, (41, .16), (36, .21), (45, .13))
    out = np.zeros(s.n)
    drop = np.exp(-s.t / give) * np.minimum(1, s.t / .006)
    # The pitch sinks as the ground gives way and the load spreads.
    out += np.sin(TAU * np.cumsum(hz * (1 + .55 * np.exp(-s.t / .035))) / RATE) * drop
    press = s.noise((30, -4), (70, 0), (190, -5), (520, -17), (1600, -34), (20000, -80))
    out += .30 * press * s.swell((0, 0), (.012, 1), (.10, .55), (.42, .12), (.9, 0))
    return out


def stairs(s, name):
    out = drive(s, (0, 0), (.04, 0), (.2, 1), (1.25, .95), (1.5, .1), (1.6, 0), hz=171 if name == "StairsOut" else 184, air=.7)
    for i in range(5):
        at = .28 + .24 * i + s.rng.uniform(-.03, .03)
        s.add(out, s.ring([(640, .03, 1), (1470, .02, .7), (2710, .012, .4), (240, .03, .7)], .25), at, s.rng.uniform(.35, .7))
    if name == "StairsOut":
        out += .8 * s.scatter(1, lambda: s.ring([(150, .03, 1)], .2, 2), .1) * s.swell((0, 0), (1.45, 0), (1.5, .6), (1.6, 0))
    thunk(s, out, 1.52, 132, 1.3, .8)
    return out


def locker(s, name):
    opening = "Open" in name
    run = pick(name, .34, .24, .38)
    start = .05 if opening else .02
    rollers = s.noise((120, -12), (340, 0), (1200, -5), (3400, -10), (12000, -26), (20000, -45)) * s.drift(40, .35)
    out = .24 * rollers * s.swell((0, 0), (start, 0), (start + .05, 1), (start + run, .55), (start + run + .05, 0))
    click = [(1850, .008, 1), (3260, .005, .7), (760, .014, .8)]
    at = .02 if opening else start + run + .02
    s.add(out, s.ring(click, .1), at, .9 * pick(name, 1, 1.25, .75))
    s.add(out, s.ring([(168, .03, 1), (410, .02, .6), (930, .010, .3)], .25, .4), start + run, pick(name, .8, 1.2, .6))
    if opening and name.endswith("3"):
        for k in range(3):
            s.add(out, s.ring([(2300 + 700 * k, .02, .6)], .1), .40 + .05 * k, .2)
    return out


def cargo_set(s, name):
    out = np.zeros(s.n)
    double, hz = pick(name, (0, 84), (.11, 92), (.03, 68))
    thunk(s, out, .03, hz, .8 if double > .05 else 1.4, .5)
    if double:
        thunk(s, out, .03 + double, hz * .92, 1.4, .6)
    s.add(out, s.noise((60, -4), (200, 0), (900, -9), (4000, -24), (20000, -50))[:9600] * np.exp(-np.arange(9600) / 1900), .03, .4)
    for k in range(2):
        s.add(out, s.ring([(870, .03, 1), (1930, .02, .6), (3180, .010, .3)], .2), .30 + .07 * k, .30 - .13 * k)
    return out


def cargo_latch(s, name):
    out = np.zeros(s.n)
    step, late = pick(name, (.034, .20), (.05, .24), (.034, .36))
    teeth = [(2100, .006, 1), (3700, .004, .7), (980, .010, .5)]
    for clamp in range(2):
        start = .03 + clamp * late
        for k in range(4):
            s.add(out, s.ring(teeth, .06), start + step * k, .28 + .05 * k)
        s.add(out, s.ring([(340, .035, 1), (910, .03, .8), (1880, .022, .5), (3400, .012, .3)], .3), start + 4.4 * step, 1.1)
    return out


def flush(s, name):
    roar = s.noise((60, -10), (190, 0), (520, 2), (1300, -1), (3600, -7), (9000, -19), (20000, -45)) * s.drift(16, .16)
    out = roar * s.swell((0, 0), (.05, .1), (.11, 1), (.5, .82), (1.9, .74), (2.15, .1), (2.6, .02), (3, 0))
    thunk(s, out, .05, 180, 2, .5)
    thunk(s, out, 2.13, 150, 2.6, .5)
    return out


# Trike.

def whine(s, name):
    lines = ((830, 5, .5), (1247, 8, .8), (1664, 11, .5), (2493, 16, .45), (3780, 30, .18), (5010, 45, .12))
    x = sum(s.line(hz, w, g) for hz, w, g in lines) * s.drift(2.2, .16)
    return x + .8 * s.noise((200, -20), (900, -5), (2200, 0), (6000, -9), (20000, -42)) * s.drift(6, .08)


def tyre(s, name):
    if name == "TyreDeck":
        low = s.noise((30, -8), (80, 0), (190, -1), (420, -10), (1300, -21), (5000, -38), (20000, -70))
        tread = s.scatter(95, lambda: s.ring([(s.rng.uniform(170, 310), .012, 1), (s.rng.uniform(600, 900), .006, .4)], .06, .4), .5, 40)
        return low * s.drift(9, .18) + .6 * tread
    if name == "TyreRock":
        def grain():
            hz = np.exp(s.rng.uniform(np.log(700), np.log(5200)))
            return s.ring([(hz, .0035, 1), (hz * 1.7, .002, .6)], .03, 1.6)
        stones = s.scatter(620, grain, .9, 90) * s.drift(13, .35)
        load = s.noise((40, -6), (110, 0), (300, -6), (1100, -14), (4000, -21), (20000, -50))
        return stones + .75 * load * s.drift(8, .25)
    press = s.noise((40, -6), (120, 0), (320, -5), (900, -12), (3000, -19), (9000, -29), (20000, -55)) * s.drift(8, .22)
    brush = s.noise((900, -18), (2600, 0), (5500, -4), (11000, -16), (20000, -40)) * s.drift(15, .55)
    return press + .20 * brush


def knock(s, name):
    out = np.zeros(s.n)
    hz, g, double = pick(name, (112, 1, 0), (138, .7, 0), (120, .8, .085), (88, 1.3, 0))
    for k in range(2 if double else 1):
        s.add(out, s.ring([(hz, .034, 1), (hz * 2.3, .020, .7), (hz * 4.9, .012, .35), (1240, .010, .18)], .3, .5), .01 + k * double, g * (1 - .2 * k))
    rattle = s.noise((500, -14), (1300, 0), (2700, -4), (6000, -16), (20000, -45)) * s.drift(45, .8)
    return out + .10 * rattle * s.swell((0, 0), (.02, 1), (.16, .3), (.34, 0))


# Suit.

def breath(s, name):
    drawn = name.startswith("Inhale")
    effort = name[6:-1]
    seconds = s.n / RATE
    depth = pick(name, 1, .92, 1.05)
    # The mouth and mask shape the same turbulent air. A breath in is
    # brighter because it accelerates over the lips and the valve seat.
    if drawn:
        curve = [(120, -30), (330, -9), (520, -13), (950, -3), (1450, -9), (2050, 0), (2900, -7), (3700, -3), (5600, -10), (9000, -21), (20000, -50)]
    else:
        curve = [(90, -26), (260, -7), (460, 0), (700, -7), (1150, -3), (1700, -11), (2500, -9), (3600, -16), (6500, -25), (20000, -58)]
    if effort == "Strain":
        curve = [(f, g + (4 if 1500 < f < 3200 else -3 if f < 500 else 0)) for f, g in curve]
    air = s.noise(*curve)
    flutter = {"Rest": .05, "Work": .10, "Hard": .22, "Strain": .45}[effort]
    air *= s.drift({"Rest": 9, "Work": 14, "Hard": 27, "Strain": 15}[effort], flutter)
    air += .35 * s.noise((90, -14), (300, 0), (380, 1), (520, -9), (1400, -26), (20000, -70)) * s.drift(6, .2)
    attack = {"Rest": .34, "Work": .24, "Hard": .15, "Strain": .28}[effort] * seconds
    end = seconds * .93 * depth if depth < 1 else seconds * .93
    peak = attack if drawn else .55 * attack
    shape = s.swell((0, 0), (.4 * peak, .45), (peak, 1), (.62 * end, .78 if drawn else .55), (.86 * end, .28 if drawn else .16), (end, 0), (seconds, 0))
    if effort == "Strain" and name[-1] == "2":
        shape *= 1 - .75 * s.swell((0, 0), (.42 * seconds, 0), (.48 * seconds, 1), (.56 * seconds, 0), (seconds, 0))
    out = air * shape
    if effort == "Strain" and drawn:
        seat = s.scatter(38, lambda: s.ring([(1450, .005, 1), (2900, .003, .5)], .03, 1), .5)
        out += .20 * seat * shape
    return out


def regulator(s, name):
    x = s.noise((200, -22), (600, -12), (1800, -4), (4200, 0), (7500, -2), (12000, -10), (20000, -32))
    return x * s.drift(11, .07) + .16 * s.noise((150, -10), (420, 0), (800, -10), (20000, -70))


def fabric(s, name):
    length, bearing = pick(name, (.44, .2), (.30, .2), (.50, .6), (.42, .1))
    rub = s.noise((200, -16), (700, -3), (1800, 0), (4200, -7), (9000, -20), (20000, -45))
    weave = s.scatter(260, lambda: s.ring([(s.rng.uniform(900, 3200), .0025, 1)], .02, 1), .8, 40)
    shape = s.swell((0, 0), (.02, 0), (.09, 1), (.4 * length, .45), (.62 * length, .75), (length, .05), (length + .1, 0))
    slide = s.noise((200, -8), (460, 0), (1000, -9), (20000, -55)) * s.drift(20, .4)
    return (rub * s.drift(24, .5) + .55 * weave + bearing * slide) * shape


RECIPES = {
    "Room": room, "Vent": vent, "Fridge": fridge, "Electronics": electronics, "Ballast": ballast,
    "ReactorCore": reactor, "CoolantPump": pump, "TapWater": tap, "Rain": rain, "DriveIdle": idle,
    "DriveIntake": intake, "DriveCombustion": combustion, "DriveFrame": frame, "HullTick": tick,
    "HullCreak": creak, "GearSettle": settle, "GearLatch": latch, "Thruster": thruster, "Leaf": leaf,
    "RampLock": lock, "RampThud": thud, "Ramp": ramp, "Stairs": stairs, "Locker": locker, "CargoSet": cargo_set,
    "CargoLatch": cargo_latch, "Flush": flush, "TrikeWhine": whine, "Tyre": tyre, "TrikeKnock": knock,
    "Inhale": breath, "Exhale": breath, "Regulator": regulator, "Fabric": fabric,
}

# Further takes of cues the game already has recordings for.
VARIED = {"HatchOpen": 0, "HatchClose": 0, "Chair": .5, "Bunk": .35, "Panel": 0, "Release": 0, "Relay": 0, "Lift": 0}


def render(entry):
    path = Path(entry["file"])
    name = path.stem
    # Only paths this system introduced. The other entries replace
    # recordings that already exist and are left alone.
    if path.parts[:2] not in (("Resources", "Ship"), ("Resources", "Suit")) and \
            not name.startswith(("TrikeWhine", "Tyre", "TrikeKnock")):
        return None
    seconds = min(LOOP, entry["seconds"]) if entry["loop"] else entry["seconds"]
    family = name.rstrip("0123456789")
    if family in VARIED:
        x = varied(name, seconds, family, pick("2" if name[-1] == "2" else "1", 1.045, .94), -2.5 if name[-1] == "2" else 1.5, VARIED[family])
    else:
        key = max((k for k in RECIPES if name.startswith(k)), key=len)
        x = RECIPES[key](Synth(name, seconds), name)
    x = x.reshape(len(x), -1)
    assert x.shape[1] == entry["channels"], name
    # Take out drift below hearing. Subtracting a mean would leave an offset
    # in the silence after a strike.
    below = np.clip((np.fft.rfftfreq(len(x), 1 / RATE) - 8) / 14, 0, 1)
    x = np.fft.irfft(np.fft.rfft(x, axis=0) * below[:, None], len(x), axis=0)
    if not entry["loop"]:
        edge = min(480, len(x) // 8)
        x[-edge:] *= np.linspace(1, 0, edge)[:, None]
        x[:48] *= np.linspace(0, 1, 48)[:, None]
    # Round off rare peaks before scaling, so one drop cannot set the level.
    knee = 4.2 * np.sqrt(np.mean(x * x)) if entry["loop"] else np.abs(x).max()
    if entry["loop"]:
        x = np.tanh(x / knee)
        x -= x.mean(0)
    x = x * 10 ** (entry["peakDb"] / 20) / np.abs(x).max()
    data = np.round(x * 32767).astype("<i2")
    target = AUDIO / path
    target.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(target), "wb") as out:
        out.setnchannels(entry["channels"])
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes(data.tobytes())
    rms = 20 * np.log10(np.sqrt(np.mean(x * x)))
    centroid = np.sum(np.fft.rfftfreq(len(x), 1 / RATE) * (p := np.abs(np.fft.rfft(x[:, 0])) ** 2)) / p.sum()
    return f"{name:20} {seconds:5.1f} s  rms {rms:6.1f}  peak {entry['peakDb']:4}  centre {centroid:6.0f} Hz"


if __name__ == "__main__":
    only = set(sys.argv[1:])
    for item in json.loads((HERE / "clips/ship.json").read_text()):
        if only and Path(item["file"]).stem not in only:
            continue
        line = render(item)
        if line:
            print(line, flush=True)
