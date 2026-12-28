"""Where the glass of each screen is. The model draws no picture, the game puts its live instruments there."""
from shell import *

FACES = []


def _face(page):
    def put(part, c, u, v, w, h): FACES.append(dict(page=page, body=part.ride, center=V(c), right=V(u).normalized(), up=V(v).normalized(), width=w, height=h))
    return put


scan, well, tanks = (_face(q) for q in ("scan", "well", "tanks"))
