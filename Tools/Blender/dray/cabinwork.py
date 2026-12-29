"""Metalwork the rooms share: rolled posts and girts, and kick plates. All of it lies on a wall frame."""
from fitout import *


class Cabinwork(Fitout):
    def rolled(self, at, a, b1, b2, c=0.0, mat="hrib", w=.050, h=.014, flat=False, pitch=.42):
        """A hat section bolted to a plate, which keeps it from drumming. It stands along b, or lies along a when flat."""
        k = self.k; P = lambda u, v, d: at(v, u, d) if flat else at(u, v, d)
        prof = [(-w, -.002), (-w, .0035), (-w * .62, .0035), (-w * .42, h), (w * .42, h), (w * .62, .0035), (w, .0035), (w, -.002)]
        with k.on(tier=1, r=.0015): k.loft([[P(a + x, b, c + d) for x, d in prof] for b in (b1, b2)], mat)
        n = max(1, round((b2 - b1 - .08) / pitch)); q = [(a + s * w * .81, b) for s in (-1, 1) for b in seams(b1 + .04, b2 - .04, n)]
        at.bolts([p[::-1] for p in q] if flat else q, c + .0035, .006)

    def kick(self, at, a1, a2, b1, b2, c=0.0, mat="hsteel", t=.005):
        """Steel where boots and wheels strike, its upper edge folded back to the wall."""
        k = self.k
        with k.on(tier=1, r=.0015): k.loft([[at(a, b, c + d) for b, d in ((b1, -.002), (b1, t), (b2 - .008, t), (b2, 0), (b2, -.002))] for a in (a1, a2)], mat)
        n = max(1, round((a2 - a1) / .45)); at.bolts([(a, b2 - .026) for a in seams(a1 + .03, a2 - .03, n)], c + t, .006)
