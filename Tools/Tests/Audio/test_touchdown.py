"""Touchdown level and tone for three grounds and three speeds. Run with python3."""
from math import log10, sqrt
import re
import unittest

from test_first_hour import source


def clamp(x):
    return min(1, max(0, x))


def lerp(a, b, t):
    return a + (b - a) * clamp(t)


def inverse(a, b, x):
    return clamp((x - a) / (b - a))


CODE = source("ShipAcoustics")


def formula(name):
    """The shipped one-line C# expression itself, so the two cannot drift."""
    args, body = re.search(rf"static float {name}\(([^)]*)\) => (.+);", CODE).groups()
    body = re.sub(r"(?<=[\d.])f\b", "", body)
    for old, new in (("Mathf.InverseLerp", "inverse"), ("Mathf.Lerp", "lerp"),
                     ("Mathf.Sqrt", "sqrt"), ("Mathf.Pow", "pow")):
        body = body.replace(old, new)
    names = ",".join(a.split()[1] for a in args.split(","))
    return eval(f"lambda {names}: {body}", dict(inverse=inverse, lerp=lerp, sqrt=sqrt, pow=pow))


force, knock, stir, ring, bright = map(formula, ("Force", "Knock", "Stir", "Ring", "Bright"))
# Bear of GroundBed in metres for each tonne on a square metre.
GROUNDS = {"dry sand": .019, "gravel": .0014, "rock": 0}
SPEEDS = (.5, 1.8, 4)


class Touchdown(unittest.TestCase):
    def test_cases(self):
        table = {}
        for name, bear in GROUNDS.items():
            firm = inverse(.012, 0, bear)
            for speed in SPEEDS:
                f = force(speed)
                level, tone = 20*log10(knock(f, firm)), bright(f, firm)
                table[name, speed] = level, tone
                if __name__ == "__main__":
                    print(f"{name:9} {speed:3} m/s  knock {level:6.1f} dB  ground {20*log10(stir(f)):6.1f} dB"
                          f"  pitch {ring(f, firm):.2f}  below {tone:5.0f} Hz")
        for name in GROUNDS:
            for slow, fast in zip(SPEEDS, SPEEDS[1:]):
                self.assertGreater(table[name, fast][0], table[name, slow][0] + 2)
                self.assertGreater(table[name, fast][1], table[name, slow][1])
        for speed in SPEEDS:
            sand, gravel, rock = (table[name, speed] for name in GROUNDS)
            self.assertGreater(rock[0], sand[0] + 3)
            self.assertGreater(gravel[1], 4 * sand[1])
            self.assertGreater(rock[1], 1.2 * gravel[1])

    def test_extremes(self):
        for speed in (0, 6, 100):
            self.assertTrue(0 < knock(force(speed), 1) <= .5)


if __name__ == "__main__":
    unittest.main()
